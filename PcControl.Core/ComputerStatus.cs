namespace PcControl.Core;

public sealed record ComputerStatus(
    string MachineName,
    string OperatingSystem,
    bool IsServiceRunning,
    DateTimeOffset ReportedAtUtc);
