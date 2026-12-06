using System.IO.Pipes;
using Microsoft.Extensions.Options;

namespace PcControl.Service;

public sealed class DockerContainerWorker(
    IOptions<DockerContainerOptions> options,
    ILogger<DockerContainerWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        if (!settings.Enabled || !OperatingSystem.IsWindows()) return;
        // Waiting for Docker must never block the PC API or Named Pipe startup.
        await Task.Yield();
        using var handler = new SocketsHttpHandler
        {
            ConnectCallback = async (_, cancellationToken) =>
            {
                var pipe = new NamedPipeClientStream(".", settings.EnginePipeName,
                    PipeDirection.InOut, PipeOptions.Asynchronous);
                try
                {
                    await pipe.ConnectAsync(cancellationToken);
                    return pipe;
                }
                catch
                {
                    await pipe.DisposeAsync();
                    throw;
                }
            },
            UseProxy = false,
            PooledConnectionLifetime = TimeSpan.FromMinutes(1)
        };
        using var client = new HttpClient(handler) { BaseAddress = new Uri("http://docker"), Timeout = TimeSpan.FromSeconds(3) };
        var supervisor = new DockerContainerSupervisor(client, settings.ContainerName);
        string? previous = null;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var status = await supervisor.EnsureStartedAsync(stoppingToken);
                if (status.ToString() != previous)
                {
                    if (status == DockerContainerStatus.Missing)
                        logger.LogWarning("Docker is ready, but container {Container} does not exist. No container was created.", settings.ContainerName);
                    else
                        logger.LogInformation("Docker container {Container}: {Status}.", settings.ContainerName, status);
                }
                previous = status.ToString();
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception exception) when (exception is HttpRequestException or IOException or OperationCanceledException or UnauthorizedAccessException or System.Text.Json.JsonException)
            {
                if (previous != "waiting")
                    logger.LogInformation("Waiting for Docker Engine on pipe {Pipe}. Docker Desktop is not started by PcControl. ({Reason})",
                        settings.EnginePipeName, exception.GetType().Name);
                previous = "waiting";
            }

            try { await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }
}
