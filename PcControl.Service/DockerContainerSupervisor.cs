using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace PcControl.Service;

public enum DockerContainerStatus
{
    Missing,
    Running,
    Busy,
    Started
}

// Operates only on an existing container. Never starts Docker Desktop,
// creates containers, pulls images, or changes the application's preferences.
public sealed class DockerContainerSupervisor(HttpClient client, string containerName)
{
    public async Task<DockerContainerStatus> EnsureStartedAsync(CancellationToken cancellationToken)
    {
        using var ping = await client.GetAsync("/_ping", cancellationToken);
        ping.EnsureSuccessStatusCode();
        var path = "/containers/" + Uri.EscapeDataString(containerName);
        using var response = await client.GetAsync(path + "/json", cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return DockerContainerStatus.Missing;
        }

        response.EnsureSuccessStatusCode();
        var container = await response.Content.ReadFromJsonAsync<ContainerInfo>(cancellationToken);
        var state = container?.State?.Status;
        if (state == "running") return DockerContainerStatus.Running;
        // Do not unpause, recreate dead containers, or interrupt restarts.
        if (state is not ("created" or "exited")) return DockerContainerStatus.Busy;

        using var start = await client.PostAsync(path + "/start", null, cancellationToken);
        // 304 means Docker's restart policy already started it in the meantime.
        if (start.StatusCode == HttpStatusCode.NotModified) return DockerContainerStatus.Running;
        start.EnsureSuccessStatusCode();
        return DockerContainerStatus.Started;
    }

    private sealed record ContainerInfo([property: JsonPropertyName("State")] ContainerState? State);
    private sealed record ContainerState([property: JsonPropertyName("Status")] string? Status);
}
