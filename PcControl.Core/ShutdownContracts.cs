namespace PcControl.Core;

public sealed record ShutdownResult(
    bool Accepted,
    int DelaySeconds,
    string Message);

public interface IShutdownController
{
    Task<ShutdownResult> RequestAsync(
        int delaySeconds,
        bool confirmed,
        CancellationToken cancellationToken = default);

    Task<ShutdownResult> CancelAsync(CancellationToken cancellationToken = default);
}
