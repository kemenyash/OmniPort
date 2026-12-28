using BusinessLogic.Interfaces;
using BusinessLogic.Enums;
using BusinessLogic.Records;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace Infrastructure.Persistence;

public sealed class WatchCheckStore : IWatchCheckStore
{
    private readonly OmniPortDataContext database;

    public WatchCheckStore(OmniPortDataContext database)
    {
        this.database = database;
    }
    public async Task<bool> SetVersionAsync(int watchId, int versionId, CancellationToken cancellationToken = default)
    {
        var updated = await database.UrlFileGetting.Where(watch => watch.Id == watchId &&
                database.MappingVersions.Any(version => version.Id == versionId && version.MappingTemplateId == watch.MappingTemplateId))
            .ExecuteUpdateAsync(update => update
                .SetProperty(watch => watch.LastCheckedAtUtc, watch => watch.MappingVersionId == versionId ? watch.LastCheckedAtUtc : null)
                .SetProperty(watch => watch.LastCheckStatus, watch => watch.MappingVersionId == versionId ? watch.LastCheckStatus : null)
                .SetProperty(watch => watch.MappingVersionId, (int?)versionId), cancellationToken);
        return updated == 1;
    }

    public async Task SetIntervalAsync(int watchId, int intervalMinutes, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(intervalMinutes, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(intervalMinutes, 1440);
        await database.UrlFileGetting.Where(watch => watch.Id == watchId)
            .ExecuteUpdateAsync(update => update.SetProperty(watch => watch.CheckIntervalMinutes, intervalMinutes), cancellationToken);
    }

    public async Task SetPausedAsync(int watchId, bool isPaused, CancellationToken cancellationToken = default)
    {
        await database.UrlFileGetting.Where(watch => watch.Id == watchId)
            .ExecuteUpdateAsync(update => update.SetProperty(watch => watch.IsPaused, isPaused), cancellationToken);
    }

    public async Task RecordAsync(int watchId, DateTime checkedAtUtc, WatchCheckStatus status,
        CancellationToken cancellationToken, WatchCheckIssue? issue = null, int? versionId = null, bool manual = false)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var code = status.ToString();
        var count = await database.UrlFileGetting.Where(watch => watch.Id == watchId)
            .ExecuteUpdateAsync(update => update
                .SetProperty(watch => watch.LastCheckedAtUtc, (DateTime?)checkedAtUtc)
                .SetProperty(watch => watch.LastCheckStatus, code), cancellationToken);
        if (count == 0) return;
        database.WatchChecks.Add(new WatchCheckData
        {
            WatchId = watchId, CheckedAtUtc = checkedAtUtc, Status = status, Reason = issue?.Reason,
            FieldsJson = issue is { Fields.Count: > 0 } ? JsonSerializer.Serialize(issue.Fields) : null,
            VersionId = versionId, Manual = manual
        });
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<WatchCheckEntry>> GetRecentAsync(int watchId, CancellationToken cancellationToken = default)
    {
        var rows = await database.WatchChecks.AsNoTracking().Where(check => check.WatchId == watchId)
            .OrderByDescending(check => check.CheckedAtUtc).ThenByDescending(check => check.Id)
            .Take(50).ToListAsync(cancellationToken);
        return rows.Select(check => new WatchCheckEntry(check.CheckedAtUtc, check.Status,
            check.Reason is { } reason ? new WatchCheckIssue(reason, check.FieldsJson is { } json
                ? JsonSerializer.Deserialize<string[]>(json) ?? [] : []) : null,
            check.VersionId, check.Manual)).ToArray();
    }
}
