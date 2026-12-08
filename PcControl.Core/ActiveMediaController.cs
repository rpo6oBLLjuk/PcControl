namespace PcControl.Core;

// Resolve the current session for each command, after entering the queue.
// Explicit play/pause must never become a toggle or affect a different player.
public sealed class ActiveMediaController(
    Func<CancellationToken, Task<IMediaSession?>> getCurrentSession) : IMediaController
{
    private readonly SemaphoreSlim _commands = new(1, 1);

    public async Task<MediaStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        var session = await getCurrentSession(cancellationToken);
        return session is null ? MediaStatus.Empty : await session.GetStatusAsync(cancellationToken);
    }

    public async Task<MediaCommandResult> SendAsync(string? command, CancellationToken cancellationToken = default)
    {
        var normalized = MediaCommands.Normalize(command);
        if (normalized is null)
            return new(false, "invalid_command", "Unknown media command.");
        if (MediaCommands.TryGetSeek(normalized, out _, out var seconds) && seconds == 0)
            return new(true, null, "Zero-second seek; playback was not changed.");

        await _commands.WaitAsync(cancellationToken);
        try
        {
            var session = await getCurrentSession(cancellationToken);
            if (session is null)
                return new(false, "no_session", "Windows has no current media session.", MediaStatus.Empty);

            var status = await session.GetStatusAsync(cancellationToken);
            if (!status.SupportedCommands.Contains(MediaCommands.Capability(normalized)))
                return new(false, "unsupported", "The current player does not support this command.", status);

            var accepted = await session.ExecuteAsync(normalized, cancellationToken);
            return new(accepted, accepted ? null : "rejected",
                accepted ? "Media command accepted by the current player." : "The current player rejected the command.",
                await session.GetStatusAsync(cancellationToken));
        }
        finally { _commands.Release(); }
    }
}
