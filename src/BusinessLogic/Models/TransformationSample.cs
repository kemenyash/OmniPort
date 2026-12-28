using BusinessLogic.Enums;

namespace BusinessLogic.Models;

public sealed record TransformationSample(SourceDescription Description,
    IReadOnlyList<IDictionary<string, object?>> Rows);

public sealed record SampleFieldMapping(string TargetPath, FieldDataType TargetType, string? SourcePath);
