namespace PcControl.Core;

public static class MediaSeek
{
    public static TimeSpan? Target(string command, TimeSpan position, TimeSpan start, TimeSpan end,
        TimeSpan minSeek, TimeSpan maxSeek, TimeSpan elapsed, double rate)
    {
        var minimum = Math.Max(start.Ticks, minSeek.Ticks);
        var maximum = Math.Min(end.Ticks, maxSeek.Ticks);
        if (end <= start || maximum <= minimum) return null;
        if (!MediaCommands.TryGetSeek(command, out var direction, out var seconds)) return null;
        if (!double.IsFinite(rate)) return null;
        var current = position.Ticks + Math.Max(0, elapsed.Ticks) * rate;
        var offset = TimeSpan.FromSeconds(direction == MediaCommands.Backward ? -seconds : seconds).Ticks;
        return TimeSpan.FromTicks((long)Math.Clamp(current + offset, minimum, maximum));
    }
}
