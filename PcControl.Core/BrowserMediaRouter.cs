namespace PcControl.Core;

// A browser session identifies the application, not a tab. Once routed to the
// extension, failures must never fall back to an unrelated Windows session.
public sealed class BrowserMediaRouter(IMediaController system, Func<bool> isBrowserTarget,
    Func<string, CancellationToken, Task<MediaCommandResult>> sendToBrowser)
{
    public Task<MediaCommandResult> SendAsync(string? command, CancellationToken token = default)
    {
        var normalized = MediaCommands.Normalize(command);
        if (normalized is null) return Task.FromResult(new MediaCommandResult(false, "invalid_command", "Unknown media command."));
        return normalized is MediaCommands.EpisodeNext or MediaCommands.EpisodePrevious || isBrowserTarget()
            ? sendToBrowser(normalized, token) : system.SendAsync(normalized, token);
    }

    public static bool IsChromiumApp(string? applicationId) => applicationId is not null &&
        (applicationId.Equals("MSEdge", StringComparison.OrdinalIgnoreCase) ||
         applicationId.Equals("Chrome", StringComparison.OrdinalIgnoreCase) ||
         applicationId.Contains("msedge.exe", StringComparison.OrdinalIgnoreCase) ||
         applicationId.Contains("chrome.exe", StringComparison.OrdinalIgnoreCase) ||
         applicationId.StartsWith("Microsoft.MicrosoftEdge", StringComparison.OrdinalIgnoreCase) ||
         applicationId.StartsWith("Chrome.", StringComparison.OrdinalIgnoreCase));
}
