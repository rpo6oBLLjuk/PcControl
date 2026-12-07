using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text.Json;
using PcControl.Core;

namespace PcControl.MediaAgent;

// Adapted from the supplied monitor-off.ps1 / monitor-on.ps1. We deliberately
// remove the target's Windows display path instead of using DDC hard power-off.
public sealed class WindowsMonitorBackend(string deviceMatch, string stateFile) : IMonitorBackend
{
    private const uint AllPaths = 1, ActivePaths = 2, Active = 1;
    private const uint ApplyFlags = 0x20 | 0x80 | 0x400;
    private const uint ValidateFlags = 0x20 | 0x40 | 0x400;
    private static readonly int PathSize = Marshal.SizeOf<DisplayPath>();
    private static readonly int ModeSize = Marshal.SizeOf<DisplayMode>();

    public MonitorStatus GetStatus()
    {
        var active = Query(ActivePaths);
        var found = FindTarget(active);
        if (found is not null) return Status(active, found);
        // Only enumerate inactive routes when the target is not active.
        var all = Query(AllPaths);
        found = FindTarget(all);
        return found is null ? new(false, false, null, null) : Status(all, found);
    }

    public void SetEnabled(bool enabled)
    {
        var current = Query(AllPaths);
        var target = FindTarget(current) ?? throw new InvalidOperationException("The configured monitor was not found.");
        var indices = TargetIndices(current, target).ToArray();
        var isActive = indices.Any(i => (current.Paths[i].Flags & Active) != 0);
        if (isActive == enabled) return;
        if (enabled) Restore(current, target);
        else Deactivate(current, target, indices);
    }

    private void Deactivate(Configuration current, string target, int[] indices)
    {
        var affected = indices.Where(i => (current.Paths[i].Flags & Active) != 0).ToHashSet();
        if (!current.Paths.Where((p, i) => !affected.Contains(i)).Any(p => (p.Flags & Active) != 0))
            throw new InvalidOperationException("Refusing to disable the last active monitor.");
        var paths = (DisplayPath[])current.Paths.Clone();
        foreach (var index in affected) paths[index].Flags &= ~Active;
        var disabled = current with { Paths = paths };
        Apply(disabled, validateOnly: true);
        // Save before changing topology. Repeated Off is handled above and must
        // never overwrite this enabled configuration with a disabled snapshot.
        var saved = new SavedConfiguration(1, target, PathSize, ModeSize,
            ToBytes(current.Paths), ToBytes(current.Modes), ActiveTargets(current).ToArray());
        Directory.CreateDirectory(Path.GetDirectoryName(stateFile)!);
        var temporary = stateFile + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(saved));
        File.Move(temporary, stateFile, overwrite: true);
        Apply(disabled, validateOnly: false);
    }

    private void Restore(Configuration current, string target)
    {
        if (!File.Exists(stateFile))
            throw new InvalidOperationException("No saved monitor layout. Enable the monitor in Windows once, then use PcControl to switch it off and on.");
        var saved = JsonSerializer.Deserialize<SavedConfiguration>(File.ReadAllText(stateFile));
        if (saved is null || saved.Version != 1 || !string.Equals(saved.Target, target, StringComparison.OrdinalIgnoreCase) ||
            saved.PathSize != PathSize || saved.ModeSize != ModeSize || saved.Paths is null || saved.Modes is null || saved.ActiveTargets is null)
            throw new InvalidOperationException("The saved monitor layout does not match the connected display.");
        var restored = new Configuration(FromBytes<DisplayPath>(saved.Paths, 1024), FromBytes<DisplayMode>(saved.Modes, 4096));
        var connected = current.Paths.Select(p => TargetKey(p)).ToHashSet();
        if (saved.ActiveTargets.Any(key => !connected.Contains(key)))
            throw new InvalidOperationException("Display connections changed. Enable the target monitor in Windows to establish a new layout.");
        var targetKeys = TargetIndices(current, target).Select(i => TargetKey(current.Paths[i])).ToHashSet();
        var expectedOthers = saved.ActiveTargets.Where(key => !targetKeys.Contains(key)).ToHashSet();
        if (!expectedOthers.SetEquals(ActiveTargets(current)))
            throw new InvalidOperationException("Other active monitors changed. Restore the target in Windows to avoid overwriting another display configuration.");
        if (!TargetIndices(restored, target).Any(i => (restored.Paths[i].Flags & Active) != 0))
            throw new InvalidOperationException("The saved monitor layout does not enable the requested monitor.");
        Apply(restored, validateOnly: true);
        Apply(restored, validateOnly: false);
        // Keep the snapshot until a later Off replaces it; a delayed driver
        // activation can then be retried without losing the saved layout.
    }

    private static string TargetKey(DisplayPath p) => $"{p.Target.Adapter.High}:{p.Target.Adapter.Low}:{p.Target.Id}";
    private static IEnumerable<string> ActiveTargets(Configuration configuration) =>
        configuration.Paths.Where(p => (p.Flags & Active) != 0).Select(TargetKey).Distinct();

    private string? FindTarget(Configuration configuration)
    {
        if (string.IsNullOrWhiteSpace(deviceMatch)) throw new InvalidOperationException("Monitor DeviceMatch must not be empty.");
        var targets = configuration.Paths.Where(p => p.Target.Available != 0 || (p.Flags & Active) != 0)
            .Select(TargetName).Where(n => n is not null &&
                (n.Value.Path.Contains(deviceMatch, StringComparison.OrdinalIgnoreCase) || n.Value.Name.Contains(deviceMatch, StringComparison.OrdinalIgnoreCase)))
            .Select(n => n!.Value.Path).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (targets.Length > 1) throw new InvalidOperationException("More than one monitor matches DeviceMatch. Configure the exact display device path.");
        return targets.SingleOrDefault();
    }

    private static IEnumerable<int> TargetIndices(Configuration c, string target) =>
        Enumerable.Range(0, c.Paths.Length).Where(i => string.Equals(TargetName(c.Paths[i])?.Path, target, StringComparison.OrdinalIgnoreCase));

    private static MonitorStatus Status(Configuration c, string target)
    {
        var paths = TargetIndices(c, target).Select(i => c.Paths[i]).ToArray();
        var name = paths.Select(TargetName).FirstOrDefault(n => n is not null)?.Name;
        return new(true, paths.Any(p => (p.Flags & Active) != 0), name, target);
    }

    private static (string Name, string Path)? TargetName(DisplayPath path)
    {
        var name = new TargetDeviceName { Header = new DeviceInfoHeader {
            Type = 2, Size = (uint)Marshal.SizeOf<TargetDeviceName>(), Adapter = path.Target.Adapter, Id = path.Target.Id } };
        if (DisplayConfigGetDeviceInfo(ref name) != 0 || string.IsNullOrEmpty(name.DevicePath)) return null;
        return (name.FriendlyName ?? "", name.DevicePath);
    }

    private static Configuration Query(uint flags)
    {
        // Display hotplug can change the required buffer sizes between calls.
        for (var attempt = 0; attempt < 4; attempt++)
        {
            Check(GetDisplayConfigBufferSizes(flags, out var pathCount, out var modeCount));
            if (pathCount > 1024 || modeCount > 4096) throw new InvalidOperationException("Unexpected display configuration size.");
            var paths = new DisplayPath[Math.Max(1, pathCount)];
            var modes = new DisplayMode[Math.Max(1, modeCount)];
            var rc = QueryDisplayConfig(flags, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero);
            if (rc == 122) continue;
            Check(rc);
            return new(paths.Take((int)pathCount).ToArray(), modes.Take((int)modeCount).ToArray());
        }
        throw new InvalidOperationException("Display configuration is changing. Retry the monitor command.");
    }

    private static void Apply(Configuration config, bool validateOnly) =>
        Check(SetDisplayConfig((uint)config.Paths.Length, config.Paths, (uint)config.Modes.Length, config.Modes,
            validateOnly ? ValidateFlags : ApplyFlags));
    private static void Check(int rc) { if (rc != 0) throw new Win32Exception(rc, $"Windows display configuration failed ({rc})."); }
    private static byte[] ToBytes<T>(T[] items) where T : unmanaged => MemoryMarshal.AsBytes(items.AsSpan()).ToArray();
    private static T[] FromBytes<T>(byte[] bytes, int maxCount) where T : unmanaged
    {
        var size = Marshal.SizeOf<T>();
        if (bytes.Length % size != 0 || bytes.Length / size > maxCount) throw new InvalidOperationException("Invalid saved display configuration.");
        return MemoryMarshal.Cast<byte, T>(bytes).ToArray();
    }

    private sealed record Configuration(DisplayPath[] Paths, DisplayMode[] Modes);
    private sealed record SavedConfiguration(int Version, string Target, int PathSize, int ModeSize, byte[] Paths, byte[] Modes, string[] ActiveTargets);
    [StructLayout(LayoutKind.Sequential)] private struct Luid { public uint Low; public int High; }
    [StructLayout(LayoutKind.Sequential)] private struct Source { public Luid Adapter; public uint Id, ModeIndex, Status; }
    [StructLayout(LayoutKind.Sequential)] private struct Rational { public uint Numerator, Denominator; }
    [StructLayout(LayoutKind.Sequential)] private struct Target {
        public Luid Adapter; public uint Id, ModeIndex, Technology, Rotation, Scaling; public Rational RefreshRate;
        public uint ScanLine; public int Available; public uint Status;
    }
    [StructLayout(LayoutKind.Sequential)] private struct DisplayPath { public Source Source; public Target Target; public uint Flags; }
    [StructLayout(LayoutKind.Explicit, Size = 64)] private struct DisplayMode {
        [FieldOffset(0)] public uint Type; [FieldOffset(4)] public uint Id; [FieldOffset(8)] public Luid Adapter;
    }
    [StructLayout(LayoutKind.Sequential)] private struct DeviceInfoHeader { public uint Type, Size; public Luid Adapter; public uint Id; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] private struct TargetDeviceName {
        public DeviceInfoHeader Header; public uint Flags, Technology; public ushort Manufacturer, Product; public uint Connector;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string FriendlyName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DevicePath;
    }
    [DllImport("user32.dll")] private static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [DllImport("user32.dll")] private static extern int QueryDisplayConfig(uint flags, ref uint pathCount, [Out] DisplayPath[] paths, ref uint modeCount, [Out] DisplayMode[] modes, IntPtr topology);
    [DllImport("user32.dll")] private static extern int SetDisplayConfig(uint pathCount, [In] DisplayPath[] paths, uint modeCount, [In] DisplayMode[] modes, uint flags);
    [DllImport("user32.dll")] private static extern int DisplayConfigGetDeviceInfo(ref TargetDeviceName name);
}
