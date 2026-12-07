using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using PcControl.Core;

namespace PcControl.Service;

public sealed class MediaController : IMediaController
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly SemaphoreSlim _requests = new(1, 1);

    public Task<MediaStatus> GetStatusAsync(CancellationToken cancellationToken = default) =>
        SendToAgentAsync<MediaStatus>(MediaAgentContracts.StatusCommand, cancellationToken);

    public async Task<MediaCommandResult> SendAsync(string? command, CancellationToken cancellationToken = default)
    {
        var normalized = MediaCommands.Normalize(command);
        if (normalized is null)
            return new(false, "invalid_command", "Use next, previous, pause, play or play-pause.");
        try { return await SendToAgentAsync<MediaCommandResult>(normalized, cancellationToken); }
        catch (InvalidOperationException exception)
        {
            return new(false, "agent_unavailable", exception.Message);
        }
    }

    internal async Task<T> SendToAgentAsync<T>(string command, CancellationToken cancellationToken)
    {
        // One ordered request stream also prevents status polling from competing
        // with rapid commands for the interactive agent's single pipe instance.
        await _requests.WaitAsync(cancellationToken);
        try
        {
            var sessionId = Environment.UserInteractive ? Process.GetCurrentProcess().SessionId : GetConsoleSessionId();
            if (sessionId < 1) throw new InvalidOperationException("No interactive Windows user is logged in.");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(command.StartsWith("monitor-", StringComparison.Ordinal) ? 20 : 10));
            try
            {
                await using var pipe = new NamedPipeClientStream(".", MediaAgentContracts.PipeName(sessionId),
                    PipeDirection.InOut, PipeOptions.Asynchronous);
                await pipe.ConnectAsync(2000, timeout.Token);
                using var reader = new StreamReader(pipe, Encoding.UTF8, false, 1024, leaveOpen: true);
                await using var writer = new StreamWriter(pipe, new UTF8Encoding(false), 1024, leaveOpen: true) { AutoFlush = true };
                await writer.WriteLineAsync(command.AsMemory(), timeout.Token);
                var response = await reader.ReadLineAsync(timeout.Token)
                    ?? throw new IOException("Empty media agent response.");
                // Status failures use the same explicit error envelope as commands.
                using var document = JsonDocument.Parse(response);
                if (document.RootElement.TryGetProperty("error", out _))
                {
                    if (typeof(T) == typeof(MediaStatus) || typeof(T) == typeof(MonitorStatus))
                        throw new InvalidOperationException(document.RootElement.GetProperty("message").GetString());
                }
                return JsonSerializer.Deserialize<T>(response, JsonOptions)
                    ?? throw new IOException("Invalid media agent response.");
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception exception) when (exception is IOException or TimeoutException or OperationCanceledException or UnauthorizedAccessException or JsonException)
            {
                throw new InvalidOperationException("The media agent is unavailable in the active Windows session.", exception);
            }
        }
        finally { _requests.Release(); }
    }

    private static int GetConsoleSessionId()
    {
        var id = WTSGetActiveConsoleSessionId();
        return id == uint.MaxValue ? -1 : checked((int)id);
    }

    [DllImport("kernel32.dll")]
    private static extern uint WTSGetActiveConsoleSessionId();
}
