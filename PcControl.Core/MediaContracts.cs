namespace PcControl.Core;

public static class MediaCommands
{
    public const string Next = "next";
    public const string Previous = "previous";
    public const string Pause = "pause";
    public const string Play = "play";
    public const string PlayPause = "play-pause";
    public const string Forward30 = "forward-30";
    public const string Backward30 = "backward-30";
    public const string EpisodeNext = "episode-next";
    public const string EpisodePrevious = "episode-previous";

    public static IReadOnlyList<string> All { get; } =
        Array.AsReadOnly(new[] { Next, Previous, Pause, Play, PlayPause, Forward30, Backward30, EpisodeNext, EpisodePrevious });

    public static string? Normalize(string? command)
    {
        var normalized = command?.Trim().ToLowerInvariant();
        return All.Contains(normalized) ? normalized : null;
    }
}

public sealed record MediaStatus(
    bool HasSession,
    string? ApplicationId,
    string? Title,
    string? Artist,
    string PlaybackStatus,
    IReadOnlyList<string> SupportedCommands)
{
    public static MediaStatus Empty { get; } = new(false, null, null, null, "none", []);
}

public sealed record MediaCommandRequest(string? Command);
public sealed record MediaCommandResult(bool Accepted, string? Error, string Message, MediaStatus? Status = null);

public interface IMediaController
{
    Task<MediaStatus> GetStatusAsync(CancellationToken cancellationToken = default);
    Task<MediaCommandResult> SendAsync(string? command, CancellationToken cancellationToken = default);
}

public interface IMediaSession
{
    Task<MediaStatus> GetStatusAsync(CancellationToken cancellationToken);
    Task<bool> ExecuteAsync(string command, CancellationToken cancellationToken);
}

public static class MediaAgentContracts
{
    public const string StatusCommand = "status";
    public static string PipeName(int sessionId) => $"PcControl.Media.{sessionId}";
}
