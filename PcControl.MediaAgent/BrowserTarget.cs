using System.Diagnostics;
using System.Runtime.InteropServices;

namespace PcControl.MediaAgent;

internal static class BrowserTarget
{
    public static bool IsForegroundChromium()
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out var processId);
        if (processId == 0) return false;
        try
        {
            using var process = Process.GetProcessById((int)processId);
            return process.ProcessName.Equals("msedge", StringComparison.OrdinalIgnoreCase) ||
                   process.ProcessName.Equals("chrome", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return false; }
    }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
}
