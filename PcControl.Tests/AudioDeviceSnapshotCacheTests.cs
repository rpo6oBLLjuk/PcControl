using PcControl.Core;
using PcControl.Service;

namespace PcControl.Tests;

public class AudioDeviceSnapshotCacheTests
{
    [Fact]
    public void ReusesMetadataUntilExpiryThenDiscoversDeviceChanges()
    {
        var time = new ManualTimeProvider();
        var cache = new AudioDeviceSnapshotCache(time, TimeSpan.FromSeconds(5));
        var calls = 0;
        IReadOnlyList<AudioDeviceInfo> Discover() =>
            [new AudioDeviceInfo((++calls).ToString(), "Output", false)];

        var original = cache.GetOrRefresh(Discover);
        time.Advance(TimeSpan.FromSeconds(4));
        Assert.Same(original, cache.GetOrRefresh(Discover));
        Assert.Equal(1, calls);
        time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal("2", cache.GetOrRefresh(Discover)[0].Id);
        Assert.Equal(2, calls);
    }

    [Fact]
    public void FailedRefreshDoesNotCacheFailureOrExtendExpiry()
    {
        var time = new ManualTimeProvider();
        var cache = new AudioDeviceSnapshotCache(time, TimeSpan.FromSeconds(5));
        cache.GetOrRefresh(() => [new AudioDeviceInfo("old", "Output", false)]);
        time.Advance(TimeSpan.FromSeconds(5));
        Assert.Throws<InvalidOperationException>(() => cache.GetOrRefresh(
            () => throw new InvalidOperationException("Not ready")));
        Assert.Equal("new", cache.GetOrRefresh(
            () => [new AudioDeviceInfo("new", "Output", false)])[0].Id);
    }

    [Fact]
    public async Task ConcurrentRequestsShareOneMetadataDiscovery()
    {
        var cache = new AudioDeviceSnapshotCache(TimeProvider.System, TimeSpan.FromMinutes(1));
        var calls = 0;
        var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(() =>
            cache.GetOrRefresh(() =>
            {
                Interlocked.Increment(ref calls);
                return [new AudioDeviceInfo("one", "Output", false)];
            }))));
        Assert.Equal(1, calls);
        Assert.All(results, item => Assert.Same(results[0], item));
    }

    private sealed class ManualTimeProvider : TimeProvider
    {
        private long _timestamp;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => _timestamp;
        public void Advance(TimeSpan duration) => _timestamp += duration.Ticks;
    }
}
