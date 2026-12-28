using BusinessLogic.Enums;

namespace BusinessLogic.Records;

public sealed record WatchCheckIssue(WatchCheckReason Reason, IReadOnlyList<string> Fields);
