using BusinessLogic.Enums;

namespace BusinessLogic.Records;

public sealed record WatchCheckEntry(DateTime CheckedAtUtc, WatchCheckStatus Status,
    WatchCheckIssue? Issue, int? VersionId, bool Manual);
