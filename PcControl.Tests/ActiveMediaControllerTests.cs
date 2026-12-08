using PcControl.Core;

namespace PcControl.Tests;

public class ActiveMediaControllerTests
{
    [Fact]
    public async Task NoSessionReturnsClearFailureWithoutSendingKeys()
    {
        var controller = new ActiveMediaController(_ => Task.FromResult<IMediaSession?>(null));
        Assert.False((await controller.GetStatusAsync()).HasSession);
        var result = await controller.SendAsync(MediaCommands.Next);
        Assert.False(result.Accepted);
        Assert.Equal("no_session", result.Error);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("shutdown")]
    [InlineData("stop")]
    [InlineData(" STOP ")]
    public async Task InvalidCommandsNeverAccessPlayer(string? command)
    {
        var controller = new ActiveMediaController(_ => throw new Exception("Must not resolve a player"));
        Assert.Equal("invalid_command", (await controller.SendAsync(command)).Error);
    }

    [Theory]
    [InlineData(" PAUSE ", MediaCommands.Pause)]
    [InlineData("PLAY", MediaCommands.Play)]
    [InlineData("next", MediaCommands.Next)]
    [InlineData("previous", MediaCommands.Previous)]
    [InlineData("play-pause", MediaCommands.PlayPause)]
    [InlineData("forward-30", MediaCommands.Forward30)]
    [InlineData(" BACKWARD-30 ", MediaCommands.Backward30)]
    public async Task SendsTheExactRequestedActionToCurrentSession(string command, string expected)
    {
        var session = new Session();
        var controller = new ActiveMediaController(_ => Task.FromResult<IMediaSession?>(session));
        Assert.True((await controller.SendAsync(command)).Accepted);
        Assert.Equal(new[] { expected }, session.Commands);
    }

    [Fact]
    public async Task UnsupportedActionIsNotReplacedWithToggleOrAnotherPlayer()
    {
        var session = new Session { Supported = [MediaCommands.PlayPause] };
        var controller = new ActiveMediaController(_ => Task.FromResult<IMediaSession?>(session));
        Assert.Equal("unsupported", (await controller.SendAsync(MediaCommands.Pause)).Error);
        Assert.Empty(session.Commands);
    }

    [Theory]
    [InlineData("backward-15", "backward-30")]
    [InlineData("forward-100", "forward-30")]
    public async Task VariableSeekUsesSystemSeekCapabilityAndRetainsExactSeconds(string command, string capability)
    {
        var session = new Session { Supported = [capability] };
        var controller = new ActiveMediaController(_ => Task.FromResult<IMediaSession?>(session));
        Assert.True((await controller.SendAsync(command)).Accepted);
        Assert.Equal(new[] { command }, session.Commands);
    }

    [Theory]
    [InlineData("backward-0")]
    [InlineData("forward-0")]
    public async Task ZeroSecondsDoesNotAccessOrMoveAnyPlayer(string command)
    {
        var controller = new ActiveMediaController(_ => throw new Exception("Zero must not access playback."));
        Assert.True((await controller.SendAsync(command)).Accepted);
    }

    [Fact]
    public void StopIsNotAdvertised()
    {
        Assert.DoesNotContain("stop", MediaCommands.All);
    }

    [Fact]
    public async Task ReturnsPlayerRejection()
    {
        var session = new Session { Accepted = false };
        var controller = new ActiveMediaController(_ => Task.FromResult<IMediaSession?>(session));
        var result = await controller.SendAsync(MediaCommands.Next);
        Assert.False(result.Accepted);
        Assert.Equal("rejected", result.Error);
    }

    [Fact]
    public async Task RapidCommandsAreOrderedAndResolveCurrentPlayerWhenExecuted()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = new Session { OnCommand = async _ => { started.SetResult(); await release.Task; } };
        var second = new Session();
        Session current = first;
        var controller = new ActiveMediaController(_ => Task.FromResult<IMediaSession?>(current));
        var a = controller.SendAsync(MediaCommands.Next);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var b = controller.SendAsync(MediaCommands.Pause);
        var c = controller.SendAsync(MediaCommands.Play);
        current = second;
        release.SetResult();
        Assert.All(await Task.WhenAll(a, b, c), result => Assert.True(result.Accepted));
        Assert.Equal(new[] { MediaCommands.Next }, first.Commands);
        Assert.Equal(new[] { MediaCommands.Pause, MediaCommands.Play }, second.Commands);
    }

    private sealed class Session : IMediaSession
    {
        public IReadOnlyList<string> Supported { get; init; } = MediaCommands.All;
        public bool Accepted { get; init; } = true;
        public Func<string, Task>? OnCommand { get; init; }
        public List<string> Commands { get; } = [];
        public Task<MediaStatus> GetStatusAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new MediaStatus(true, "test-player", "Test track", null, "playing", Supported));
        public async Task<bool> ExecuteAsync(string command, CancellationToken cancellationToken)
        {
            Commands.Add(command);
            if (OnCommand is not null) await OnCommand(command);
            return Accepted;
        }
    }
}
