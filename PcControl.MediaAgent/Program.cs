using System.Diagnostics;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using PcControl.Core;
using PcControl.MediaAgent;
using Windows.Media.Control;

var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
using var mutex = new Mutex(false, @"Local\PcControl.MediaAgent");
bool ownsMutex;
try { ownsMutex = mutex.WaitOne(0); }
catch (AbandonedMutexException) { ownsMutex = true; }
if (!ownsMutex) return;
try
{
    RunAsync().GetAwaiter().GetResult();
}
catch (Exception exception)
{
    var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PcControl");
    Directory.CreateDirectory(folder);
    File.WriteAllText(Path.Combine(folder, "media-agent-error.log"),
        $"{DateTimeOffset.Now:O} {exception.GetType().Name}: {exception.Message}");
    Environment.ExitCode = 1;
}
finally { mutex.ReleaseMutex(); }

async Task RunAsync()
{
    var manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
    var controller = new ActiveMediaController(_ => Task.FromResult<IMediaSession?>(
        manager.GetCurrentSession() is { } session ? new WindowsMediaSession(session) : null));
    var sessionId = Process.GetCurrentProcess().SessionId;
    var security = new PipeSecurity();
    security.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User!, PipeAccessRights.FullControl, AccessControlType.Allow));
    security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
        PipeAccessRights.ReadWrite, AccessControlType.Allow));

    while (true)
    {
        await using var pipe = NamedPipeServerStreamAcl.Create(MediaAgentContracts.PipeName(sessionId),
            PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, security);
        await pipe.WaitForConnectionAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        try
        {
            using var reader = new StreamReader(pipe, Encoding.UTF8, false, 1024, leaveOpen: true);
            await using var writer = new StreamWriter(pipe, new UTF8Encoding(false), 1024, leaveOpen: true) { AutoFlush = true };
            var command = await reader.ReadLineAsync(timeout.Token);
            object response;
            try
            {
                response = command == MediaAgentContracts.StatusCommand
                    ? await controller.GetStatusAsync(timeout.Token)
                    : await controller.SendAsync(command, timeout.Token);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                response = new MediaCommandResult(false, "player_error", "Windows could not access the current player.");
            }
            await writer.WriteLineAsync(JsonSerializer.Serialize(response, response.GetType(), json).AsMemory(), timeout.Token);
        }
        catch (Exception exception) when (exception is IOException or OperationCanceledException)
        {
            // A timed-out or disconnected client must not terminate the agent.
        }
    }
}
