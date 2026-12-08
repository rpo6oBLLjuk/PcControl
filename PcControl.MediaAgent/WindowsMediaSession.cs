using PcControl.Core;
using Windows.Media.Control;

namespace PcControl.MediaAgent;

public sealed class WindowsMediaSession(GlobalSystemMediaTransportControlsSession session) : IMediaSession
{
    public async Task<MediaStatus> GetStatusAsync(CancellationToken cancellationToken)
    {
        var playback = session.GetPlaybackInfo();
        var controls = playback.Controls;
        var supported = new List<string>();
        if (controls.IsNextEnabled) supported.Add(MediaCommands.Next);
        if (controls.IsPreviousEnabled) supported.Add(MediaCommands.Previous);
        if (controls.IsPauseEnabled) supported.Add(MediaCommands.Pause);
        if (controls.IsPlayEnabled) supported.Add(MediaCommands.Play);
        if (controls.IsPlayPauseToggleEnabled) supported.Add(MediaCommands.PlayPause);
        if (controls.IsPlaybackPositionEnabled)
        {
            var timeline = session.GetTimelineProperties();
            if (SeekTarget(MediaCommands.Forward30, timeline, playback) is not null) supported.Add(MediaCommands.Forward30);
            if (SeekTarget(MediaCommands.Backward30, timeline, playback) is not null) supported.Add(MediaCommands.Backward30);
        }
        var properties = await session.TryGetMediaPropertiesAsync().AsTask(cancellationToken);
        return new(true, session.SourceAppUserModelId, properties.Title, properties.Artist,
            playback.PlaybackStatus.ToString().ToLowerInvariant(), supported.AsReadOnly());
    }

    public Task<bool> ExecuteAsync(string command, CancellationToken cancellationToken) => command switch
    {
        MediaCommands.Next => session.TrySkipNextAsync().AsTask(cancellationToken),
        MediaCommands.Previous => session.TrySkipPreviousAsync().AsTask(cancellationToken),
        MediaCommands.Pause => session.TryPauseAsync().AsTask(cancellationToken),
        MediaCommands.Play => session.TryPlayAsync().AsTask(cancellationToken),
        MediaCommands.PlayPause => session.TryTogglePlayPauseAsync().AsTask(cancellationToken),
        _ when MediaCommands.TryGetSeek(command, out _, out _) => SeekAsync(command, cancellationToken),
        _ => throw new ArgumentOutOfRangeException(nameof(command))
    };

    private async Task<bool> SeekAsync(string command, CancellationToken cancellationToken)
    {
        var playback = session.GetPlaybackInfo();
        if (!playback.Controls.IsPlaybackPositionEnabled) return false;
        var target = SeekTarget(command, session.GetTimelineProperties(), playback);
        return target is { } position && await session.TryChangePlaybackPositionAsync(position.Ticks).AsTask(cancellationToken);
    }

    private static TimeSpan? SeekTarget(string command, GlobalSystemMediaTransportControlsSessionTimelineProperties timeline,
        GlobalSystemMediaTransportControlsSessionPlaybackInfo playback) => MediaSeek.Target(command, timeline.Position,
            timeline.StartTime, timeline.EndTime, timeline.MinSeekTime, timeline.MaxSeekTime,
            playback.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing
                ? DateTimeOffset.UtcNow - timeline.LastUpdatedTime : TimeSpan.Zero, playback.PlaybackRate ?? 1);
}
