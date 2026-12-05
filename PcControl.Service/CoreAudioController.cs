using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using Microsoft.Extensions.Options;
using PcControl.Core;

namespace PcControl.Service;

public sealed class CoreAudioController(IOptions<ServiceOptions> options) : IAudioController
{
    private readonly IReadOnlyDictionary<string, string> _aliases = options.Value.AudioAliases;

    public AudioStatus GetStatus()
    {
        using var enumerator = new MMDeviceEnumerator();
        var devices = enumerator
            .EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active)
            .Select(device => new AudioDeviceInfo(
                device.ID,
                device.FriendlyName,
                false,
                FindAlias(device.ID, device.FriendlyName)))
            .ToList();

        string? defaultDeviceId = null;
        var volumePercent = 0;
        var isMuted = false;

        try
        {
            using var defaultDevice = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            defaultDeviceId = defaultDevice.ID;
            volumePercent = ToPercent(defaultDevice.AudioEndpointVolume.MasterVolumeLevelScalar);
            isMuted = defaultDevice.AudioEndpointVolume.Mute;
        }
        catch (COMException)
        {
        }

        devices = devices
            .Select(device => device with { IsDefault = device.Id == defaultDeviceId })
            .ToList();

        return new AudioStatus(devices, defaultDeviceId, volumePercent, isMuted);
    }

    public void SetVolume(int volumePercent)
    {
        if (volumePercent is < 0 or > 100)
        {
            throw new ArgumentOutOfRangeException(nameof(volumePercent), "Volume must be between 0 and 100.");
        }

        using var enumerator = new MMDeviceEnumerator();
        using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        device.AudioEndpointVolume.MasterVolumeLevelScalar = volumePercent / 100f;
    }

    public void SetMute(bool isMuted)
    {
        using var enumerator = new MMDeviceEnumerator();
        using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        device.AudioEndpointVolume.Mute = isMuted;
    }

    public void SetDefaultDevice(string deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
        {
            throw new ArgumentException("Audio device ID is required.", nameof(deviceId));
        }

        using var enumerator = new MMDeviceEnumerator();
        using var device = enumerator.GetDevice(deviceId);
        if (device.State != DeviceState.Active || device.DataFlow != DataFlow.Render)
        {
            throw new InvalidOperationException("The selected audio output is not active.");
        }

        var policyConfig = (IPolicyConfig)new PolicyConfigClient();
        Marshal.ThrowExceptionForHR(policyConfig.SetDefaultEndpoint(deviceId, ERole.Console));
        Marshal.ThrowExceptionForHR(policyConfig.SetDefaultEndpoint(deviceId, ERole.Multimedia));
        Marshal.ThrowExceptionForHR(policyConfig.SetDefaultEndpoint(deviceId, ERole.Communications));
        Marshal.ReleaseComObject(policyConfig);
    }

    private static int ToPercent(float scalar) =>
        Math.Clamp((int)Math.Round(scalar * 100, MidpointRounding.AwayFromZero), 0, 100);

    private string? FindAlias(string deviceId, string deviceName) =>
        _aliases.FirstOrDefault(alias =>
            deviceId.Equals(alias.Value, StringComparison.OrdinalIgnoreCase) ||
            deviceName.Contains(alias.Value, StringComparison.OrdinalIgnoreCase)).Key;

    private enum ERole
    {
        Console,
        Multimedia,
        Communications
    }

    [ComImport]
    [Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")]
    private class PolicyConfigClient
    {
    }

    [ComImport]
    [Guid("f8679f50-850a-41cf-9c72-430f290290c8")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfig
    {
        int GetMixFormat([MarshalAs(UnmanagedType.LPWStr)] string deviceId, IntPtr format);
        int GetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int defaultFormat, IntPtr format);
        int ResetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string deviceId);
        int SetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string deviceId, IntPtr endpointFormat, IntPtr mixFormat);
        int GetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string deviceId, IntPtr defaultPeriod, IntPtr minimumPeriod);
        int SetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string deviceId, IntPtr period);
        int GetShareMode([MarshalAs(UnmanagedType.LPWStr)] string deviceId, IntPtr mode);
        int SetShareMode([MarshalAs(UnmanagedType.LPWStr)] string deviceId, IntPtr mode);
        int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int store, IntPtr value);
        int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int store, IntPtr value);
        int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string deviceId, ERole role);
        int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int visible);
    }
}
