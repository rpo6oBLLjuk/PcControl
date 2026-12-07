using PcControl.Core;

namespace PcControl.Tests;

public class MediaSeekTests
{
    [Theory]
    [InlineData(10, 0, 40)]
    [InlineData(10, 5, 45)]
    [InlineData(90, 0, 100)]
    public void ForwardClampsAndAccountsForElapsedPlayback(int position, int elapsed, int expected) =>
        Assert.Equal(TimeSpan.FromSeconds(expected), MediaSeek.Target(MediaCommands.Forward30,
            TimeSpan.FromSeconds(position), TimeSpan.Zero, TimeSpan.FromSeconds(100),
            TimeSpan.Zero, TimeSpan.FromSeconds(100), TimeSpan.FromSeconds(elapsed), 1));

    [Fact]
    public void RemovedEndCommandIsRejected()
    {
        Assert.Null(MediaSeek.Target("seek-end", TimeSpan.Zero, TimeSpan.Zero,
            TimeSpan.FromSeconds(100), TimeSpan.Zero, TimeSpan.FromSeconds(80), TimeSpan.Zero, 1));
        Assert.Null(MediaCommands.Normalize("seek-end"));
    }

    [Theory]
    [InlineData(60, 0, 1, 30)]
    [InlineData(60, 5, 1, 35)]
    [InlineData(60, 5, 2, 40)]
    [InlineData(10, 0, 1, 0)]
    public void BackwardClampsAtStartAndAccountsForElapsedTime(int position, int elapsed, double rate, int expected) =>
        Assert.Equal(TimeSpan.FromSeconds(expected), MediaSeek.Target(MediaCommands.Backward30,
            TimeSpan.FromSeconds(position), TimeSpan.Zero, TimeSpan.FromSeconds(100), TimeSpan.Zero,
            TimeSpan.FromSeconds(100), TimeSpan.FromSeconds(elapsed), rate));

    [Fact]
    public void BackwardRespectsSeekWindowStart() =>
        Assert.Equal(TimeSpan.FromSeconds(20), MediaSeek.Target(MediaCommands.Backward30,
            TimeSpan.FromSeconds(40), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(100),
            TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(100), TimeSpan.Zero, 1));

    [Fact]
    public void UnknownDurationIsNotSeekable() => Assert.Null(MediaSeek.Target(MediaCommands.Forward30,
        TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero, 1));
}
