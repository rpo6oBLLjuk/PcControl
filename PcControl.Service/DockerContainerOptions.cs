namespace PcControl.Service;

public sealed class DockerContainerOptions
{
    public bool Enabled { get; set; } = true;
    public string EnginePipeName { get; set; } = "dockerDesktopLinuxEngine";
    public string ContainerName { get; set; } = "homeassistant";
}
