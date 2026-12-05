namespace PcControl.Tests;

public class ComputerStatusProviderTests
{
    [Fact]
    public void GetStatus_ReturnsCurrentMachineInformation()
    {
        var provider = new PcControl.Service.ComputerStatusProvider();

        var status = provider.GetStatus();

        Assert.Equal(Environment.MachineName, status.MachineName);
        Assert.False(string.IsNullOrWhiteSpace(status.OperatingSystem));
        Assert.True(status.IsServiceRunning);
        Assert.True(status.ReportedAtUtc <= DateTimeOffset.UtcNow);
    }

    [Fact]
    public void StatusCommand_IsExplicitlyDefined()
    {
        Assert.Equal("status", PcControl.Core.PipeContracts.StatusCommand);
    }
}
