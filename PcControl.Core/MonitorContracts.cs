namespace PcControl.Core;

public sealed record MonitorStatus(bool IsAvailable, bool IsEnabled, string? Name, string? DevicePath);
public sealed record SetMonitorRequest(bool? IsEnabled);
public sealed record MonitorCommandResult(bool Accepted, string? Error, string Message, MonitorStatus? Status = null);

public interface IMonitorController
{
    Task<MonitorStatus> GetStatusAsync(CancellationToken cancellationToken = default);
    Task<MonitorCommandResult> SetEnabledAsync(bool enabled, CancellationToken cancellationToken = default);
}

public interface IMonitorBackend
{
    MonitorStatus GetStatus();
    void SetEnabled(bool enabled);
}

// All changes resolve actual Windows state, never a remembered UI toggle.
public sealed class MonitorController(IMonitorBackend backend) : IMonitorController
{
    private readonly SemaphoreSlim gate = new(1, 1);

    public async Task<MonitorStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken);
        try { return backend.GetStatus(); }
        finally { gate.Release(); }
    }

    public async Task<MonitorCommandResult> SetEnabledAsync(bool enabled, CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            var before = backend.GetStatus();
            if (!before.IsAvailable)
                return new(false, "monitor_unavailable", "The configured monitor is not connected.", before);
            if (before.IsEnabled == enabled)
                return new(true, null, "The monitor is already in the requested state.", before);
            backend.SetEnabled(enabled);
            var deadline = DateTime.UtcNow.AddSeconds(4);
            do
            {
                var actual = backend.GetStatus();
                if (actual.IsAvailable && actual.IsEnabled == enabled)
                    return new(true, null, "Windows confirmed the monitor display path state.", actual);
                await Task.Delay(150, cancellationToken);
            } while (DateTime.UtcNow < deadline);
            return new(false, "not_applied", "Windows did not confirm the requested monitor state.", backend.GetStatus());
        }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            return new(false, "monitor_error", error.Message);
        }
        finally { gate.Release(); }
    }
}

public static class MonitorAgentCommands
{
    public const string Status = "monitor-status";
    public const string On = "monitor-on";
    public const string Off = "monitor-off";
}
