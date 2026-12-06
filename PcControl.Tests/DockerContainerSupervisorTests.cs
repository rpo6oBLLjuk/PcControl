using System.Net;
using System.Text;
using PcControl.Service;

namespace PcControl.Tests;

public class DockerContainerSupervisorTests
{
    [Theory]
    [InlineData("running", false, DockerContainerStatus.Running)]
    [InlineData("exited", true, DockerContainerStatus.Started)]
    [InlineData("created", true, DockerContainerStatus.Started)]
    [InlineData("paused", false, DockerContainerStatus.Busy)]
    [InlineData("restarting", false, DockerContainerStatus.Busy)]
    [InlineData("dead", false, DockerContainerStatus.Busy)]
    public async Task StartsOnlyStoppedContainers(string state, bool shouldStart, DockerContainerStatus expected)
    {
        using var handler = new EngineHandler(state);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("http://docker") };
        var status = await new DockerContainerSupervisor(client, "homeassistant").EnsureStartedAsync(default);
        Assert.Equal(expected, status);
        Assert.Equal(shouldStart ? 1 : 0, handler.Starts);
        Assert.Equal(new[] { "/_ping", "/containers/homeassistant/json" }, handler.Paths.Take(2));
    }

    [Fact]
    public async Task MissingContainerIsNotCreated()
    {
        using var handler = new EngineHandler(null);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("http://docker") };
        Assert.Equal(DockerContainerStatus.Missing,
            await new DockerContainerSupervisor(client, "homeassistant").EnsureStartedAsync(default));
        Assert.Equal(0, handler.Starts);
    }

    [Fact]
    public async Task UnavailableDockerDoesNotAttemptContainerStart()
    {
        using var handler = new EngineHandler("exited") { Available = false };
        using var client = new HttpClient(handler) { BaseAddress = new Uri("http://docker") };
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            new DockerContainerSupervisor(client, "homeassistant").EnsureStartedAsync(default));
        Assert.Single(handler.Paths);
        Assert.Equal(0, handler.Starts);
    }

    [Fact]
    public async Task HandlesAutomaticStartRace()
    {
        using var handler = new EngineHandler("exited") { StartCode = HttpStatusCode.NotModified };
        using var client = new HttpClient(handler) { BaseAddress = new Uri("http://docker") };
        Assert.Equal(DockerContainerStatus.Running,
            await new DockerContainerSupervisor(client, "homeassistant").EnsureStartedAsync(default));
    }

    private sealed class EngineHandler(string? state) : HttpMessageHandler
    {
        public bool Available { get; init; } = true;
        public HttpStatusCode StartCode { get; init; } = HttpStatusCode.NoContent;
        public int Starts { get; private set; }
        public List<string> Paths { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            Paths.Add(path);
            if (!Available) throw new HttpRequestException("Engine unavailable");
            if (path == "/_ping") return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
            if (request.Method == HttpMethod.Post && path == "/containers/homeassistant/start")
            {
                Starts++;
                return Task.FromResult(new HttpResponseMessage(StartCode));
            }
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("/containers/homeassistant/json", path);
            return Task.FromResult(state is null ? new HttpResponseMessage(HttpStatusCode.NotFound) :
                new HttpResponseMessage(HttpStatusCode.OK)
                { Content = new StringContent("{\"State\":{\"Status\":\"" + state + "\"}}", Encoding.UTF8, "application/json") });
        }
    }
}
