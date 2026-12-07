using PcControl.Core;

namespace PcControl.Tests;

public class MonitorControllerTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RepeatedRequestsAreIdempotent(bool enabled)
    {
        var backend = new Backend { Enabled = enabled };
        var controller = new PcControl.Core.MonitorController(backend);
        Assert.True((await controller.SetEnabledAsync(enabled)).Accepted);
        Assert.Equal(0, backend.Changes);
    }

    [Fact]
    public async Task ButtonStateFollowsActualDisplayPathAndCanSwitchBack()
    {
        var backend = new Backend();
        var controller = new PcControl.Core.MonitorController(backend);
        Assert.True((await controller.SetEnabledAsync(false)).Accepted);
        Assert.False((await controller.GetStatusAsync()).IsEnabled);
        Assert.True((await controller.SetEnabledAsync(true)).Accepted);
        Assert.True((await controller.GetStatusAsync()).IsEnabled);
        Assert.Equal(2, backend.Changes);
        backend.Enabled = false; // A change made through Windows.
        Assert.False((await controller.GetStatusAsync()).IsEnabled);
    }

    [Fact]
    public async Task MissingMonitorNeverChangesTopology()
    {
        var backend = new Backend { Available = false };
        var result = await new PcControl.Core.MonitorController(backend).SetEnabledAsync(false);
        Assert.False(result.Accepted);
        Assert.Equal("monitor_unavailable", result.Error);
        Assert.Equal(0, backend.Changes);
    }

    [Fact]
    public async Task BackendRejectionNeverPretendsTheMonitorWasDisabled()
    {
        var backend = new Backend { Fail = true };
        var controller = new PcControl.Core.MonitorController(backend);
        var result = await controller.SetEnabledAsync(false);
        Assert.False(result.Accepted);
        Assert.Equal("monitor_error", result.Error);
        Assert.True((await controller.GetStatusAsync()).IsEnabled);
    }

    private sealed class Backend : IMonitorBackend
    {
        public bool Enabled = true, Available = true, Fail;
        public int Changes;
        public MonitorStatus GetStatus() => new(Available, Enabled, "Test monitor", "test-path");
        public void SetEnabled(bool enabled)
        {
            if (Fail) throw new InvalidOperationException("Unsafe display change refused.");
            Enabled = enabled;
            Changes++;
        }
    }
}
