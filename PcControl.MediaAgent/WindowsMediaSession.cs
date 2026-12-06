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
        _ => throw new ArgumentOutOfRangeException(nameof(command))
    };
}
