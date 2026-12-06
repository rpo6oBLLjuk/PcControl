using System.ComponentModel;
using System.Diagnostics;
using PcControl.Core;

namespace PcControl.Service;

public sealed class ShutdownController : IShutdownController
{
    private readonly ILogger<ShutdownController> logger;
    private readonly ShutdownScheduleState state;
    private readonly Func<IEnumerable<string>, CancellationToken, Task<ShutdownProcessResult>> run;
    private readonly SemaphoreSlim gate = new(1, 1);

    public ShutdownController(ILogger<ShutdownController> logger, ShutdownScheduleState state)
        : this(logger, state, RunShutdownProcessAsync) { }

    public ShutdownController(ILogger<ShutdownController> logger, ShutdownScheduleState state,
        Func<IEnumerable<string>, CancellationToken, Task<ShutdownProcessResult>> run)
    {
        this.logger = logger;
        this.state = state;
        this.run = run;
    }

    public async Task<ShutdownResult> RequestAsync(int delaySeconds, bool confirmed, CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken);
        try { return await RequestCoreAsync(delaySeconds, confirmed, cancellationToken); }
        finally { gate.Release(); }
    }

    public async Task<ShutdownResult> CancelAsync(CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken);
        try { return await CancelCoreAsync(cancellationToken); }
        finally { gate.Release(); }
    }

    private const int MaximumDelaySeconds = 24 * 60 * 60;

    private async Task<ShutdownResult> RequestCoreAsync(
        int delaySeconds,
        bool confirmed,
        CancellationToken cancellationToken = default)
    {
        if (!confirmed)
        {
            return new ShutdownResult(false, delaySeconds, "Shutdown confirmation is required.");
        }

        if (delaySeconds is < 0 or > MaximumDelaySeconds)
        {
            return new ShutdownResult(false, delaySeconds, $"Delay must be between 0 and {MaximumDelaySeconds} seconds.");
        }

        var result = await run(
            ["/s", "/t", delaySeconds.ToString(System.Globalization.CultureInfo.InvariantCulture), "/d", "p:0:0", "/c", $"PcControl shutdown in {delaySeconds} seconds"],
            cancellationToken);

        if (result.ExitCode != 0)
        {
            logger.LogError("Windows shutdown command failed with exit code {ExitCode}: {Error}", result.ExitCode, result.Error);
            return new ShutdownResult(false, delaySeconds, "Windows rejected the shutdown request.");
        }

        SetState(DateTimeOffset.UtcNow.AddSeconds(delaySeconds));
        logger.LogWarning("Windows shutdown scheduled with delay {DelaySeconds} seconds.", delaySeconds);
        return new ShutdownResult(true, delaySeconds, delaySeconds == 0
            ? "Windows shutdown started."
            : $"Windows shutdown scheduled in {delaySeconds} seconds.");
    }

    private async Task<ShutdownResult> CancelCoreAsync(CancellationToken cancellationToken)
    {
        var result = await run(["/a"], cancellationToken);
        if (result.ExitCode != 0)
        {
            if (result.ExitCode == 1116) SetState(null);
            logger.LogInformation("Windows shutdown cancellation was rejected: {Error}", result.Error);
            return new ShutdownResult(false, 0, "There is no active scheduled shutdown to cancel.");
        }

        SetState(null);
        logger.LogInformation("Scheduled Windows shutdown cancelled.");
        return new ShutdownResult(true, 0, "Scheduled Windows shutdown cancelled.");
    }

    private void SetState(DateTimeOffset? scheduledAtUtc)
    {
        try { state.Set(scheduledAtUtc); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogError(exception, "Could not persist shutdown status; current in-memory state remains available.");
        }
    }

    private static async Task<ShutdownProcessResult> RunShutdownProcessAsync(
        IEnumerable<string> arguments,
        CancellationToken cancellationToken)
    {
        var executable = Path.Combine(Environment.SystemDirectory, "shutdown.exe");
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = executable,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true
            }
        };

        foreach (var argument in arguments)
        {
            process.StartInfo.ArgumentList.Add(argument);
        }

        if (!process.Start())
        {
            throw new Win32Exception("Unable to start Windows shutdown utility.");
        }

        var errorTask = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        return new ShutdownProcessResult(process.ExitCode, await errorTask);
    }

}

public sealed record ShutdownProcessResult(int ExitCode, string Error);
