using System.Runtime.InteropServices;
using PcControl.Core;

namespace PcControl.Service;

public sealed class ComputerStatusProvider : IComputerStatusProvider
{
    public ComputerStatus GetStatus() => new(
        Environment.MachineName,
        RuntimeInformation.OSDescription,
        true,
        DateTimeOffset.UtcNow);
}
