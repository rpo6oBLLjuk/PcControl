using System.Text.Json;

namespace PcControl.Service;

public sealed record ShutdownStatus(bool IsScheduled, DateTimeOffset? ScheduledAtUtc);

// Store only PcControl's accepted schedule, scoped to this Windows boot.
public sealed class ShutdownScheduleState
{
    private readonly string? _path;
    private readonly DateTimeOffset _boot = DateTimeOffset.UtcNow.AddMilliseconds(-Environment.TickCount64);
    private ShutdownStatus _status = new(false, null);

    public ShutdownScheduleState(string? path = null)
    {
        _path = path;
        if (path is null || !File.Exists(path)) return;
        try
        {
            var saved = JsonSerializer.Deserialize<SavedState>(File.ReadAllText(path));
            if (saved is not null && Math.Abs((saved.BootUtc - _boot).TotalSeconds) < 10)
                _status = saved.Status;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            // A broken status file must not prevent the PC service from starting.
        }
    }

    public ShutdownStatus Status => Volatile.Read(ref _status);

    public void Set(DateTimeOffset? scheduledAtUtc)
    {
        var status = new ShutdownStatus(scheduledAtUtc is not null, scheduledAtUtc);
        Volatile.Write(ref _status, status);
        if (_path is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var temporary = _path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(new SavedState(_boot, status)));
            File.Move(temporary, _path, overwrite: true);
        }
    }

    private sealed record SavedState(DateTimeOffset BootUtc, ShutdownStatus Status);
}
