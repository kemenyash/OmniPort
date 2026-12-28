using BusinessLogic.Enums;
using BusinessLogic.Records;

namespace BusinessLogic.Interfaces;

public interface IWatchCheckStore
{
    Task RecordAsync(int watchId, DateTime checkedAtUtc, WatchCheckStatus status, CancellationToken cancellationToken,
        WatchCheckIssue? issue = null, int? versionId = null, bool manual = false);
    Task<IReadOnlyList<WatchCheckEntry>> GetRecentAsync(int watchId, CancellationToken cancellationToken = default);
    Task SetPausedAsync(int watchId, bool isPaused, CancellationToken cancellationToken = default);
    Task<bool> SetVersionAsync(int watchId, int versionId, CancellationToken cancellationToken = default);
    Task SetIntervalAsync(int watchId, int intervalMinutes, CancellationToken cancellationToken = default);
}

