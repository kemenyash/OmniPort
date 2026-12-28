using BusinessLogic.Enums;

namespace BusinessLogic.Records;

public sealed record WatchCheckOutcome(WatchCheckStatus Status, WatchCheckIssue? Issue = null);
