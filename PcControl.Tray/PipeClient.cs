using System.IO.Pipes;
using System.Text.Json;
using System.Text;
using PcControl.Core;

namespace PcControl.Tray;

public sealed class PipeClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public Task<MonitorStatus> GetMonitorStatusAsync(CancellationToken cancellationToken = default) =>
        SendAsync<MonitorStatus>(new PipeRequest(PipeContracts.MonitorStatusCommand), cancellationToken);

    public Task<MonitorCommandResult> SetMonitorAsync(bool enabled, CancellationToken cancellationToken = default) =>
        SendAsync<MonitorCommandResult>(new PipeRequest(PipeContracts.SetMonitorCommand, MonitorEnabled: enabled), cancellationToken);

    public Task<MediaCommandResult> SendMediaAsync(string command, CancellationToken cancellationToken = default) =>
        SendAsync<MediaCommandResult>(new PipeRequest(PipeContracts.MediaCommand, MediaAction: command), cancellationToken);

    public Task<MediaStatus> GetMediaStatusAsync(CancellationToken cancellationToken = default) =>
        SendAsync<MediaStatus>(new PipeRequest(PipeContracts.MediaStatusCommand), cancellationToken);

    public async Task<ComputerStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        return await SendAsync<ComputerStatus>(
            new PipeRequest(PipeContracts.StatusCommand), cancellationToken);
    }

    public async Task<AudioStatus> SetMuteAsync(bool isMuted, CancellationToken cancellationToken = default)
    {
        return await SendAsync<AudioStatus>(
            new PipeRequest(PipeContracts.SetMuteCommand, IsMuted: isMuted), cancellationToken);
    }

    public async Task<AudioStatus> GetAudioStatusAsync(CancellationToken cancellationToken = default)
    {
        return await SendAsync<AudioStatus>(
            new PipeRequest(PipeContracts.AudioStatusCommand), cancellationToken);
    }

    public async Task<AudioStatus> SetVolumeAsync(int volumePercent, CancellationToken cancellationToken = default)
    {
        return await SendAsync<AudioStatus>(
            new PipeRequest(PipeContracts.SetVolumeCommand, VolumePercent: volumePercent), cancellationToken);
    }

    public async Task<AudioStatus> SetDefaultDeviceAsync(string deviceId, CancellationToken cancellationToken = default)
    {
        return await SendAsync<AudioStatus>(
            new PipeRequest(PipeContracts.SetDefaultDeviceCommand, DeviceId: deviceId), cancellationToken);
    }

    public async Task<ShutdownResult> RequestShutdownAsync(int delaySeconds, CancellationToken cancellationToken = default)
    {
        return await SendAsync<ShutdownResult>(
            new PipeRequest(PipeContracts.ShutdownCommand, DelaySeconds: delaySeconds, Confirm: true), cancellationToken);
    }

    public async Task<ShutdownResult> CancelShutdownAsync(CancellationToken cancellationToken = default)
    {
        return await SendAsync<ShutdownResult>(
            new PipeRequest(PipeContracts.CancelShutdownCommand), cancellationToken);
    }

    private static async Task<T> SendAsync<T>(PipeRequest request, CancellationToken cancellationToken)
    {
        await using var pipe = new NamedPipeClientStream(
            ".",
            PipeContracts.PipeName,
            PipeDirection.InOut,
            PipeOptions.Asynchronous);

        await pipe.ConnectAsync(2000, cancellationToken);
        await using var writer = new StreamWriter(
            pipe,
            new UTF8Encoding(false),
            1024,
            leaveOpen: true)
        {
            AutoFlush = true
        };
        using var reader = new StreamReader(
            pipe,
            Encoding.UTF8,
            detectEncodingFromByteOrderMarks: false,
            bufferSize: 1024,
            leaveOpen: true);

        await writer.WriteLineAsync(JsonSerializer.Serialize(request, JsonOptions));
        var response = await reader.ReadLineAsync(cancellationToken)
            ?? throw new InvalidOperationException("Service returned an empty response.");
        return JsonSerializer.Deserialize<T>(response, JsonOptions)
            ?? throw new InvalidOperationException("Service returned an invalid response.");
    }
}
