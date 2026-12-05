namespace PcControl.Core;

public sealed record AudioDeviceInfo(
    string Id,
    string Name,
    bool IsDefault,
    string? Alias = null);

public sealed record AudioStatus(
    IReadOnlyList<AudioDeviceInfo> Devices,
    string? CurrentDeviceId,
    int VolumePercent,
    bool IsMuted);

public interface IAudioController
{
    AudioStatus GetStatus();
    void SetVolume(int volumePercent);
    void SetMute(bool isMuted);
    void SetDefaultDevice(string deviceId);
}
