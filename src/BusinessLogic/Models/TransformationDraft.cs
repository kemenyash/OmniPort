using BusinessLogic.Enums;

namespace BusinessLogic.Models;

public sealed record TransformationDraft(SourceType SourceFormat, ImportProfile Profile, string OutputExtension);

public sealed record PreparedTransformation(
    IReadOnlyList<IDictionary<string, object?>> Rows,
    string OutputExtension,
    string BaseName,
    SourceDescription Source);

public sealed record SourceDescription(SourceType Format, int RecordCount, IReadOnlyList<SourceField> Fields,
    IReadOnlyList<string> MissingMappedFields);

public sealed record SourceField(string Path, FieldDataType? Type, object? Example);
