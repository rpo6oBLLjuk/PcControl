using Microsoft.Extensions.Logging.Abstractions;
using PcControl.Service;

namespace PcControl.Tests;

public class ShutdownStateTests
{
    [Fact]
    public async Task AcceptedScheduleAndCancelUpdateStatusWithoutCallingWindows()
    {
        var state = new ShutdownScheduleState();
        var calls = new List<string>();
        var controller = new ShutdownController(NullLogger<ShutdownController>.Instance, state, (args, _) =>
        {
            calls.Add(string.Join(" ", args));
            return Task.FromResult(new ShutdownProcessResult(0, ""));
        });
        Assert.False(state.Status.IsScheduled);
        Assert.True((await controller.RequestAsync(300, true)).Accepted);
        Assert.True(state.Status.IsScheduled);
        Assert.NotNull(state.Status.ScheduledAtUtc);
        Assert.True((await controller.CancelAsync()).Accepted);
        Assert.False(state.Status.IsScheduled);
        Assert.Equal(2, calls.Count);
    }

    [Theory]
    [InlineData(5, true)]
    [InlineData(1116, false)]
    public async Task FailedCancelOnlyClearsStateWhenWindowsReportsNoSchedule(int exitCode, bool pending)
    {
        var state = new ShutdownScheduleState();
        state.Set(DateTimeOffset.UtcNow.AddMinutes(5));
        var controller = new ShutdownController(NullLogger<ShutdownController>.Instance, state,
            (_, _) => Task.FromResult(new ShutdownProcessResult(exitCode, "test")));
        Assert.False((await controller.CancelAsync()).Accepted);
        Assert.Equal(pending, state.Status.IsScheduled);
    }

    [Fact]
    public async Task RejectedRequestDoesNotInventSchedule()
    {
        var state = new ShutdownScheduleState();
        var controller = new ShutdownController(NullLogger<ShutdownController>.Instance, state,
            (_, _) => Task.FromResult(new ShutdownProcessResult(5, "denied")));
        Assert.False((await controller.RequestAsync(300, true)).Accepted);
        Assert.False(state.Status.IsScheduled);
    }

    [Fact]
    public void ScheduleSurvivesServiceRestartWithinSameBoot()
    {
        var folder = Path.Combine(Path.GetTempPath(), "pccontrol-test-" + Guid.NewGuid());
        var path = Path.Combine(folder, "state.json");
        try
        {
            var state = new ShutdownScheduleState(path);
            state.Set(DateTimeOffset.UtcNow.AddMinutes(5));
            Assert.True(new ShutdownScheduleState(path).Status.IsScheduled);
            state.Set(null);
            Assert.False(new ShutdownScheduleState(path).Status.IsScheduled);
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }
}
