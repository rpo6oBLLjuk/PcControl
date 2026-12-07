using PcControl.Core;

namespace PcControl.Tests;

public class BrowserMediaRouterTests
{
    [Theory]
    [InlineData("episode-next")]
    [InlineData("episode-previous")]
    public async Task EpisodesAlwaysUseActiveTabWithoutReplayingInSystem(string command)
    {
        var system = new SystemController();
        var calls = new List<string>();
        var router = new BrowserMediaRouter(system, () => false, (c, _) => {
            calls.Add(c); return Task.FromResult(new MediaCommandResult(false, "media_action_not_found", "No matching action."));
        });
        Assert.False((await router.SendAsync(command)).Accepted);
        Assert.Equal(new[] { command }, calls);
        Assert.Equal(0, system.Calls);
    }

    [Theory]
    [InlineData("play")]
    [InlineData("pause")]
    [InlineData("play-pause")]
    [InlineData("next")]
    [InlineData("previous")]
    [InlineData("forward-30")]
    [InlineData("backward-30")]
    public async Task BrowserCommandsDoNotUseStaleSystemSessionEvenWhenExtensionIsUnavailable(string command)
    {
        var system = new SystemController();
        var router = new BrowserMediaRouter(system, () => true,
            (_, _) => Task.FromResult(new MediaCommandResult(false, "browser_unavailable", "Disconnected.")));
        Assert.Equal("browser_unavailable", (await router.SendAsync(command)).Error);
        Assert.Equal(0, system.Calls);
    }

    [Fact]
    public async Task DesktopMusicStillUsesSystemController()
    {
        var system = new SystemController();
        var router = new BrowserMediaRouter(system, () => false, (_, _) => throw new Exception("Browser must not be called."));
        Assert.True((await router.SendAsync("pause")).Accepted);
        Assert.Equal(1, system.Calls);
    }

    [Theory]
    [InlineData("MSEdge", true)]
    [InlineData("chrome.exe", true)]
    [InlineData("Chrome.ABC123", true)]
    [InlineData("ru.yandex.desktop.music", false)]
    [InlineData(null, false)]
    public void RecognizesBrowserSource(string? source, bool expected) => Assert.Equal(expected, BrowserMediaRouter.IsChromiumApp(source));

    private sealed class SystemController : IMediaController
    {
        public int Calls;
        public Task<MediaStatus> GetStatusAsync(CancellationToken cancellationToken = default) => Task.FromResult(MediaStatus.Empty);
        public Task<MediaCommandResult> SendAsync(string? command, CancellationToken cancellationToken = default) {
            Calls++; return Task.FromResult(new MediaCommandResult(true, null, "System command."));
        }
    }
}
