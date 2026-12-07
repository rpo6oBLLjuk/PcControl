namespace PcControl.Core;

public static class PipeContracts
{
    public const string PipeName = "PcControl.Service";
    public const string StatusCommand = "status";
    public const string AudioStatusCommand = "audio-status";
    public const string SetVolumeCommand = "set-volume";
    public const string SetMuteCommand = "set-mute";
    public const string SetDefaultDeviceCommand = "set-default-device";
    public const string ShutdownCommand = "shutdown";
    public const string CancelShutdownCommand = "cancel-shutdown";
    public const string MediaStatusCommand = "media-status";
    public const string MediaCommand = "media-command";
    public const string MonitorStatusCommand = "monitor-status";
    public const string SetMonitorCommand = "set-monitor";
}

public sealed record PipeRequest(
    string Command,
    string? DeviceId = null,
    int? VolumePercent = null,
    bool? IsMuted = null,
    int? DelaySeconds = null,
    bool? Confirm = null,
    string? MediaAction = null,
    bool? MonitorEnabled = null);
