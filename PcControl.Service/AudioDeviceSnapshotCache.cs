using PcControl.Core;

namespace PcControl.Service;

// Cache expensive endpoint metadata, never the current device, volume or mute.
public sealed class AudioDeviceSnapshotCache(TimeProvider timeProvider, TimeSpan lifetime)
{
    private readonly object _gate = new();
    private IReadOnlyList<AudioDeviceInfo>? _snapshot;
    private long _updatedAt;

    public IReadOnlyList<AudioDeviceInfo> GetOrRefresh(Func<IReadOnlyList<AudioDeviceInfo>> discover)
    {
        lock (_gate)
        {
            if (_snapshot is not null && timeProvider.GetElapsedTime(_updatedAt) < lifetime)
            {
                return _snapshot;
            }

            var snapshot = discover();
            _snapshot = snapshot;
            _updatedAt = timeProvider.GetTimestamp();
            return snapshot;
        }
    }
}
