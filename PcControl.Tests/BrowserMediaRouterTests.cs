using PcControl.Core;

namespace PcControl.Tests;

public class BrowserMediaRouterTests
{
    [Theory]
    [InlineData("play")]
    [InlineData("pause")]
    [InlineData("play-pause")]
    [InlineData("next")]
    [InlineData("previous")]
    [InlineData("forward-30")]
    [InlineData("backward-30")]
    public async Task EnabledWindowsControlNeverAccessesBrowser(string command)
    {
        var session = new Session { Supported = [command] };
        var router = CreateRouter(session, (_, _) => throw new Exception("Browser must not be called."));
        Assert.True((await router.SendAsync(command)).Accepted);
        Assert.Equal(new[] { command }, session.Commands);
    }

    [Theory]
    [InlineData("episode-next", "next")]
    [InlineData("episode-previous", "previous")]
    public async Task EpisodesUseEnabledWindowsTrackControl(string command, string systemCommand)
    {
        var session = new Session { Supported = [systemCommand] };
        var router = CreateRouter(session, (_, _) => throw new Exception("Browser must not be called."));
        Assert.True((await router.SendAsync(command)).Accepted);
        Assert.Equal(new[] { systemCommand }, session.Commands);
    }

    [Theory]
    [InlineData("play")]
    [InlineData("pause")]
    [InlineData("play-pause")]
    [InlineData("next")]
    [InlineData("previous")]
    [InlineData("forward-30")]
    [InlineData("backward-30")]
    [InlineData("episode-next")]
    [InlineData("episode-previous")]
    public async Task DisabledWindowsControlUsesBrowserWithoutAttemptingSystemExecution(string command)
    {
        // Having pause/play support must not suppress the episode fallback.
        var supported = command.StartsWith("episode-") ? new[] { "pause", "play" } : Array.Empty<string>();
        var session = new Session { Supported = supported };
        var browserCalls = new List<string>();
        var router = CreateRouter(session, (c, _) => {
            Assert.Empty(session.Commands);
            browserCalls.Add(c);
            return Task.FromResult(new MediaCommandResult(true, null, "Browser command."));
        });
        Assert.True((await router.SendAsync(command)).Accepted);
        Assert.Equal(new[] { command }, browserCalls);
        Assert.Empty(session.Commands);
    }

    [Theory]
    [InlineData("pause")]
    [InlineData("episode-next")]
    public async Task NoWindowsSessionUsesActiveBrowserTab(string command)
    {
        var browserCalls = new List<string>();
        var router = CreateRouter(null, (c, _) => {
            browserCalls.Add(c);
            return Task.FromResult(new MediaCommandResult(true, null, "Browser command."));
        });
        Assert.True((await router.SendAsync(command)).Accepted);
        Assert.Equal(new[] { command }, browserCalls);
    }

    [Theory]
    [InlineData("pause")]
    [InlineData("episode-next")]
    public async Task WindowsRejectionIsNeverRetriedInBrowser(string command)
    {
        var session = new Session { Accepted = false };
        var router = CreateRouter(session, (_, _) => throw new Exception("Would execute twice."));
        Assert.Equal("rejected", (await router.SendAsync(command)).Error);
        Assert.Single(session.Commands);
    }

    [Fact]
    public async Task WindowsExceptionIsNeverRetriedInBrowser()
    {
        var session = new Session { OnExecute = () => throw new TimeoutException("Unknown execution outcome.") };
        var router = CreateRouter(session, (_, _) => throw new Exception("Would execute twice."));
        await Assert.ThrowsAsync<TimeoutException>(() => router.SendAsync("next"));
        Assert.Single(session.Commands);
    }

    [Fact]
    public async Task FailedBrowserFallbackDoesNotReplayInWindows()
    {
        var session = new Session { Supported = [] };
        var browserCalls = 0;
        var router = CreateRouter(session, (_, _) => {
            browserCalls++;
            return Task.FromResult(new MediaCommandResult(false, "browser_unavailable", "Disconnected."));
        });
        Assert.Equal("browser_unavailable", (await router.SendAsync("next")).Error);
        Assert.Empty(session.Commands);
        Assert.Equal(1, browserCalls);
    }

    [Theory]
    [InlineData("backward-15")]
    [InlineData("forward-100")]
    public async Task VariableSeekRetainsSecondsWhenWindowsCannotSeek(string command)
    {
        var session = new Session { Supported = ["play", "pause"] };
        var browserCalls = new List<string>();
        var router = CreateRouter(session, (c, _) => {
            browserCalls.Add(c);
            return Task.FromResult(new MediaCommandResult(true, null, "Browser seek."));
        });
        Assert.True((await router.SendAsync(command)).Accepted);
        Assert.Empty(session.Commands);
        Assert.Equal(new[] { command }, browserCalls);
    }

    [Theory]
    [InlineData("ru.yandex.desktop.music")]
    [InlineData("MSEdge")]
    public async Task SystemSupportDeterminesRoutingForDesktopAndBrowserPlayers(string applicationId)
    {
        var session = new Session { ApplicationId = applicationId };
        var router = CreateRouter(session, (_, _) => throw new Exception("Browser must not be called."));
        Assert.True((await router.SendAsync("pause")).Accepted);
        Assert.Equal(new[] { "pause" }, session.Commands);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("stop")]
    [InlineData("shutdown")]
    public async Task InvalidCommandNeverAccessesAnyPlayer(string? command)
    {
        var system = new ActiveMediaController(_ => throw new Exception("Must not resolve a player."));
        var router = new BrowserMediaRouter(system, (_, _) => throw new Exception("Must not access browser."));
        Assert.Equal("invalid_command", (await router.SendAsync(command)).Error);
    }

    private static BrowserMediaRouter CreateRouter(Session? session,
        Func<string, CancellationToken, Task<MediaCommandResult>> sendToBrowser) =>
        new(new ActiveMediaController(_ => Task.FromResult<IMediaSession?>(session)), sendToBrowser);

    private sealed class Session : IMediaSession
    {
        public string ApplicationId { get; init; } = "test-player";
        public IReadOnlyList<string> Supported { get; init; } = MediaCommands.All;
        public bool Accepted { get; init; } = true;
        public Func<bool>? OnExecute { get; init; }
        public List<string> Commands { get; } = [];
        public Task<MediaStatus> GetStatusAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new MediaStatus(true, ApplicationId, "Test track", null, "playing", Supported));
        public Task<bool> ExecuteAsync(string command, CancellationToken cancellationToken) {
            Commands.Add(command);
            return Task.FromResult(OnExecute?.Invoke() ?? Accepted);
        }
    }
}
