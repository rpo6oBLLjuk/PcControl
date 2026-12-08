using System.Globalization;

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
    public const string Forward = "forward";
    public const string Backward = "backward";
    public const string EpisodeNext = "episode-next";
    public const string EpisodePrevious = "episode-previous";

    public static IReadOnlyList<string> All { get; } =
        Array.AsReadOnly(new[] { Next, Previous, Pause, Play, PlayPause, Forward30, Backward30, EpisodeNext, EpisodePrevious });

    public static string? Normalize(string? command)
    {
        var normalized = command?.Trim().ToLowerInvariant();
        if (All.Contains(normalized)) return normalized;
        return TryGetSeek(normalized, out var direction, out var seconds) ? $"{direction}-{seconds}" : null;
    }

    // Parameters travel as a single validated command through the existing
    // ordered pipes, so their value cannot be lost or mixed with another call.
    public static string? Normalize(string? command, int? seconds)
    {
        var direction = command?.Trim().ToLowerInvariant();
        if (direction is Forward or Backward)
            return seconds is >= 0 and <= 100 ? $"{direction}-{seconds.Value}" : null;
        return seconds is null ? Normalize(command) : null;
    }

    public static bool TryGetSeek(string? command, out string direction, out int seconds)
    {
        direction = "";
        seconds = 0;
        if (command is null) return false;
        var separator = command.IndexOf('-');
        if (separator < 0) return false;
        var prefix = command[..separator];
        var value = command.AsSpan(separator + 1);
        if (prefix is not (Forward or Backward) || value.IsEmpty ||
            !int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out seconds) || seconds is < 0 or > 100)
            return false;
        direction = prefix;
        return true;
    }

    public static string Capability(string command) => TryGetSeek(command, out var direction, out _)
        ? direction == Backward ? Backward30 : Forward30 : command;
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

public sealed record MediaCommandRequest(string? Command, int? Seconds = null);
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
