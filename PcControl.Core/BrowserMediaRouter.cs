namespace PcControl.Core;

// ActiveMediaController checks the current Windows session inside its queue.
// Only no_session/unsupported are returned before an execution attempt.
public sealed class BrowserMediaRouter(IMediaController system,
    Func<string, CancellationToken, Task<MediaCommandResult>> sendToBrowser)
{
    public async Task<MediaCommandResult> SendAsync(string? command, CancellationToken token = default)
    {
        var normalized = MediaCommands.Normalize(command);
        if (normalized is null) return new(false, "invalid_command", "Unknown media command.");
        var systemCommand = normalized switch
        {
            MediaCommands.EpisodeNext => MediaCommands.Next,
            MediaCommands.EpisodePrevious => MediaCommands.Previous,
            _ => normalized
        };
        var result = await system.SendAsync(systemCommand, token);
        // Never replay a rejected, timed-out or failed execution in the browser.
        return !result.Accepted && result.Error is "no_session" or "unsupported"
            ? await sendToBrowser(normalized, token) : result;
    }
}
