namespace BusinessLogic.Records;

public sealed record ConversionHistoryItem(int Id, bool IsUrl, string Source, DateTime ConvertedAt,
    int? TemplateId, string Template, string OutputLink);
