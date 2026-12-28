using BusinessLogic.Records;

namespace BusinessLogic.Utilities;

public static class WatchSchedule
{
    public static bool IsDue(WatchedUrlDto watch, DateTime nowUtc) =>
        !watch.IsPaused && (watch.LastCheckedAtUtc is not { } previous ||
            nowUtc - previous >= TimeSpan.FromMinutes(watch.IntervalMinutes));
}
