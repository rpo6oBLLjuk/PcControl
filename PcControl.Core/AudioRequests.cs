namespace PcControl.Core;

public sealed record SetVolumeRequest(int VolumePercent);
public sealed record SetMuteRequest(bool IsMuted);
public sealed record SetAudioDeviceRequest(string Alias);
public sealed record ShutdownRequest(int DelaySeconds = 0, bool Confirm = false);
