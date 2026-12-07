using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using PcControl.Core;

namespace PcControl.Service;

public sealed class PipeServer(
    IComputerStatusProvider statusProvider,
    IAudioController audioController,
    IShutdownController shutdownController,
    IMediaController mediaController,
    IMonitorController monitorController,
    ILogger<PipeServer> logger) : BackgroundService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var pipe = CreatePipe();
                await pipe.WaitForConnectionAsync(stoppingToken);

                using var reader = new StreamReader(
                    pipe,
                    Encoding.UTF8,
                    detectEncodingFromByteOrderMarks: false,
                    bufferSize: 1024,
                    leaveOpen: true);
                await using var writer = new StreamWriter(
                    pipe,
                    new UTF8Encoding(false),
                    1024,
                    leaveOpen: true)
                {
                    AutoFlush = true
                };
                var line = await reader.ReadLineAsync(stoppingToken);
                var request = line is null ? null : JsonSerializer.Deserialize<PipeRequest>(line, JsonOptions);

                if (request?.Command.Equals(PipeContracts.StatusCommand, StringComparison.OrdinalIgnoreCase) == true)
                {
                    await writer.WriteLineAsync(JsonSerializer.Serialize(statusProvider.GetStatus(), JsonOptions));
                }
                else if (request?.Command.Equals(PipeContracts.AudioStatusCommand, StringComparison.OrdinalIgnoreCase) == true)
                {
                    await writer.WriteLineAsync(JsonSerializer.Serialize(audioController.GetStatus(), JsonOptions));
                }
                else if (request?.Command.Equals(PipeContracts.SetVolumeCommand, StringComparison.OrdinalIgnoreCase) == true)
                {
                    if (request.VolumePercent is null)
                    {
                        throw new ArgumentException("VolumePercent is required.");
                    }

                    audioController.SetVolume(request.VolumePercent.Value);
                    await writer.WriteLineAsync(JsonSerializer.Serialize(audioController.GetStatus(), JsonOptions));
                }
                else if (request?.Command.Equals(PipeContracts.SetMuteCommand, StringComparison.OrdinalIgnoreCase) == true)
                {
                    if (request.IsMuted is null)
                    {
                        throw new ArgumentException("IsMuted is required.");
                    }

                    audioController.SetMute(request.IsMuted.Value);
                    await writer.WriteLineAsync(JsonSerializer.Serialize(audioController.GetStatus(), JsonOptions));
                }
                else if (request?.Command.Equals(PipeContracts.SetDefaultDeviceCommand, StringComparison.OrdinalIgnoreCase) == true)
                {
                    audioController.SetDefaultDevice(request.DeviceId ?? string.Empty);
                    await writer.WriteLineAsync(JsonSerializer.Serialize(audioController.GetStatus(), JsonOptions));
                }
                else if (request?.Command.Equals(PipeContracts.ShutdownCommand, StringComparison.OrdinalIgnoreCase) == true)
                {
                    var result = await shutdownController.RequestAsync(
                        request.DelaySeconds ?? 0,
                        request.Confirm == true,
                        stoppingToken);
                    await writer.WriteLineAsync(JsonSerializer.Serialize(result, JsonOptions));
                }
                else if (request?.Command.Equals(PipeContracts.CancelShutdownCommand, StringComparison.OrdinalIgnoreCase) == true)
                {
                    var result = await shutdownController.CancelAsync(stoppingToken);
                    await writer.WriteLineAsync(JsonSerializer.Serialize(result, JsonOptions));
                }
                else if (request?.Command.Equals(PipeContracts.MonitorStatusCommand, StringComparison.OrdinalIgnoreCase) == true)
                {
                    try { await writer.WriteLineAsync(JsonSerializer.Serialize(await monitorController.GetStatusAsync(stoppingToken), JsonOptions)); }
                    catch (InvalidOperationException) { await writer.WriteLineAsync(JsonSerializer.Serialize(new MonitorStatus(false, false, null, null), JsonOptions)); }
                }
                else if (request?.Command.Equals(PipeContracts.SetMonitorCommand, StringComparison.OrdinalIgnoreCase) == true)
                {
                    var result = request.MonitorEnabled is { } enabled
                        ? await monitorController.SetEnabledAsync(enabled, stoppingToken)
                        : new MonitorCommandResult(false, "invalid_command", "MonitorEnabled is required.");
                    await writer.WriteLineAsync(JsonSerializer.Serialize(result, JsonOptions));
                }
                else if (request?.Command.Equals(PipeContracts.MediaStatusCommand, StringComparison.OrdinalIgnoreCase) == true)
                {
                    await writer.WriteLineAsync(JsonSerializer.Serialize(await mediaController.GetStatusAsync(stoppingToken), JsonOptions));
                }
                else if (request?.Command.Equals(PipeContracts.MediaCommand, StringComparison.OrdinalIgnoreCase) == true)
                {
                    await writer.WriteLineAsync(JsonSerializer.Serialize(await mediaController.SendAsync(request.MediaAction, stoppingToken), JsonOptions));
                }
                else
                {
                    await writer.WriteLineAsync(JsonSerializer.Serialize(new { error = "Unsupported command." }, JsonOptions));
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Named Pipe request failed.");
            }
        }
    }

    private static NamedPipeServerStream CreatePipe()
    {
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            PipeAccessRights.FullControl,
            AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null),
            PipeAccessRights.ReadWrite,
            AccessControlType.Allow));

        return NamedPipeServerStreamAcl.Create(
            PipeContracts.PipeName,
            PipeDirection.InOut,
            1,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous,
            0,
            0,
            security);
    }
}
