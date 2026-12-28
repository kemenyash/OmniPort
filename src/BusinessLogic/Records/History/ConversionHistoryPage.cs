namespace BusinessLogic.Records;

public sealed record ConversionHistoryPage(IReadOnlyList<ConversionHistoryItem> Items, bool HasNext);
