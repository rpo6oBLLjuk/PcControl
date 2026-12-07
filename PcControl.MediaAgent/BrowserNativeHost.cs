using System.Diagnostics;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using PcControl.Core;

namespace PcControl.MediaAgent;

// Launched by Edge/Chrome, separate from the logon agent. Native Messaging
// carries browser commands over stdio, with no listening TCP/HTTP port.
public static class BrowserNativeHost
{
    public const string AllowedOrigin = "chrome-extension://fbgjbfkcfgggelkaiongecmafkjgcbgc/";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static string PipeName => "PcControl.Browser." + Process.GetCurrentProcess().SessionId;

    public static async Task RunAsync()
    {
        using var stop = new CancellationTokenSource();
        using var input = Console.OpenStandardInput();
        using var output = Console.OpenStandardOutput();
        TaskCompletionSource<MediaCommandResult>? waiting = null;
        var requestId = 0;
        var responses = Task.Run(async () =>
        {
            try
            {
                while (await NativeMessageFraming.ReadAsync(input, stop.Token) is { } bytes)
                {
                    using var message = JsonDocument.Parse(bytes);
                    if (message.RootElement.TryGetProperty("id", out var id) && id.GetInt32() == Volatile.Read(ref requestId))
                    {
                        var result = JsonSerializer.Deserialize<MediaCommandResult>(bytes, Json);
                        if (result is not null) Volatile.Read(ref waiting)?.TrySetResult(result);
                    }
                }
            }
            catch (Exception error) when (error is IOException or OperationCanceledException or JsonException or InvalidOperationException) { }
            finally { stop.Cancel(); }
        });
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User!, PipeAccessRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), PipeAccessRights.ReadWrite, AccessControlType.Allow));
        try
        {
            while (!stop.IsCancellationRequested)
            {
                await using var pipe = NamedPipeServerStreamAcl.Create(PipeName, PipeDirection.InOut, 1,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance, 0, 0, security);
                await pipe.WaitForConnectionAsync(stop.Token);
                using var requestTimeout = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
                requestTimeout.CancelAfter(TimeSpan.FromSeconds(7));
                try
                {
                    using var reader = new StreamReader(pipe, Encoding.UTF8, false, 1024, true);
                    await using var writer = new StreamWriter(pipe, new UTF8Encoding(false), 1024, true) { AutoFlush = true };
                    var command = await reader.ReadLineAsync(requestTimeout.Token);
                    MediaCommandResult result;
                    if (command is null || MediaCommands.Normalize(command) is null)
                        result = new(false, "invalid_command", "Unknown browser media command.");
                    else
                    {
                        var completion = new TaskCompletionSource<MediaCommandResult>(TaskCreationOptions.RunContinuationsAsynchronously);
                        Volatile.Write(ref waiting, completion);
                        var id = Interlocked.Increment(ref requestId);
                        var expiresAt = DateTimeOffset.UtcNow.AddSeconds(5).ToUnixTimeMilliseconds();
                        await NativeMessageFraming.WriteAsync(output, JsonSerializer.SerializeToUtf8Bytes(new { id, command, expiresAt }, Json), requestTimeout.Token);
                        try { result = await completion.Task.WaitAsync(requestTimeout.Token); }
                        catch (OperationCanceledException) when (!stop.IsCancellationRequested)
                        {
                            result = new(false, "browser_timeout", "Браузер не ответил вовремя. Команда не будет повторена автоматически.");
                        }
                        finally { Volatile.Write(ref waiting, null); }
                    }
                    await writer.WriteLineAsync(JsonSerializer.Serialize(result, Json));
                }
                catch (Exception error) when (error is IOException or OperationCanceledException) { }
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        finally { stop.Cancel(); await responses; }
    }

    public static async Task<MediaCommandResult> SendAsync(string command, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(8));
        try
        {
            await using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            await pipe.ConnectAsync(300, timeout.Token);
            using var reader = new StreamReader(pipe, Encoding.UTF8, false, 1024, true);
            await using var writer = new StreamWriter(pipe, new UTF8Encoding(false), 1024, true) { AutoFlush = true };
            await writer.WriteLineAsync(command.AsMemory(), timeout.Token);
            var response = await reader.ReadLineAsync(timeout.Token) ?? throw new IOException("Browser disconnected.");
            return JsonSerializer.Deserialize<MediaCommandResult>(response, Json) ?? throw new IOException("Invalid browser response.");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception error) when (error is IOException or TimeoutException or OperationCanceledException or JsonException)
        {
            return new(false, "browser_unavailable", "Откройте расширение PcControl в Edge/Chrome и нажмите «Переподключить PcControl».");
        }
    }
}
