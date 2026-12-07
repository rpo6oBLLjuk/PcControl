using PcControl.Core;

namespace PcControl.Service;

// Share the existing serialized interactive-agent connection with media control.
public sealed class MonitorController(MediaController agent) : IMonitorController
{
    public Task<MonitorStatus> GetStatusAsync(CancellationToken cancellationToken = default) =>
        agent.SendToAgentAsync<MonitorStatus>(MonitorAgentCommands.Status, cancellationToken);

    public async Task<MonitorCommandResult> SetEnabledAsync(bool enabled, CancellationToken cancellationToken = default)
    {
        try { return await agent.SendToAgentAsync<MonitorCommandResult>(enabled ? MonitorAgentCommands.On : MonitorAgentCommands.Off, cancellationToken); }
        catch (InvalidOperationException error) { return new(false, "agent_unavailable", error.Message); }
    }
}
