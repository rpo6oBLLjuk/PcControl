using System.ComponentModel;
using System.Diagnostics;
using PcControl.Core;

namespace PcControl.Service;

public sealed class ShutdownController(ILogger<ShutdownController> logger) : IShutdownController
{
    private const int MaximumDelaySeconds = 24 * 60 * 60;

    public async Task<ShutdownResult> RequestAsync(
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

        var result = await RunShutdownProcessAsync(
            ["/s", "/t", delaySeconds.ToString(System.Globalization.CultureInfo.InvariantCulture), "/d", "p:0:0", "/c", $"PcControl shutdown in {delaySeconds} seconds"],
            cancellationToken);

        if (result.ExitCode != 0)
        {
            logger.LogError("Windows shutdown command failed with exit code {ExitCode}: {Error}", result.ExitCode, result.Error);
            return new ShutdownResult(false, delaySeconds, "Windows rejected the shutdown request.");
        }

        logger.LogWarning("Windows shutdown scheduled with delay {DelaySeconds} seconds.", delaySeconds);
        return new ShutdownResult(true, delaySeconds, delaySeconds == 0
            ? "Windows shutdown started."
            : $"Windows shutdown scheduled in {delaySeconds} seconds.");
    }

    public async Task<ShutdownResult> CancelAsync(CancellationToken cancellationToken = default)
    {
        var result = await RunShutdownProcessAsync(["/a"], cancellationToken);
        if (result.ExitCode != 0)
        {
            logger.LogInformation("Windows shutdown cancellation was rejected: {Error}", result.Error);
            return new ShutdownResult(false, 0, "There is no active scheduled shutdown to cancel.");
        }

        logger.LogInformation("Scheduled Windows shutdown cancelled.");
        return new ShutdownResult(true, 0, "Scheduled Windows shutdown cancelled.");
    }

    private static async Task<ProcessResult> RunShutdownProcessAsync(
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
        return new ProcessResult(process.ExitCode, await errorTask);
    }

    private sealed record ProcessResult(int ExitCode, string Error);
}
