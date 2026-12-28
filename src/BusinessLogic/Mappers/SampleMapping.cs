using BusinessLogic.Enums;
using BusinessLogic.Models;

namespace BusinessLogic.Mappers;

public static class SampleMapping
{
    public static IReadOnlyList<SampleFieldMapping> Suggest(SourceDescription source, SourceDescription target)
    {
        return target.Fields.Select(field =>
        {
            var candidates = source.Fields.Where(candidate =>
                Normalize(candidate.Path) == Normalize(field.Path) && CanMap(candidate, field)).ToArray();
            return new SampleFieldMapping(field.Path, field.Type ?? FieldDataType.String,
                candidates.Length == 1 ? candidates[0].Path : null);
        }).ToArray();
    }

    public static TransformationDraft ToDraft(SourceDescription source, string outputExtension,
        IEnumerable<SampleFieldMapping> mappings)
    {
        var fields = source.Fields.ToDictionary(field => field.Path, StringComparer.Ordinal);
        var entries = mappings.Where(mapping => mapping.SourcePath is not null).ToArray();
        if (entries.Length == 0 || entries.Any(mapping => !fields.ContainsKey(mapping.SourcePath!)))
        {
            throw new ArgumentException("At least one valid field mapping is required.", nameof(mappings));
        }

        var profile = new ImportProfile
        {
            NestedOutput = outputExtension == "json" && entries.Any(mapping => mapping.TargetPath.Contains('.')),
            Mappings = entries.Select(mapping => new FieldMapping
            {
                SourceField = mapping.SourcePath!,
                SourceType = fields[mapping.SourcePath!].Type,
                TargetField = mapping.TargetPath,
                TargetType = mapping.TargetType
            }).ToList()
        };
        return new TransformationDraft(source.Format, profile, outputExtension);
    }

    private static bool CanMap(SourceField source, SourceField target) =>
        source.Type == FieldDataType.Array || target.Type == FieldDataType.Array
            ? source.Type == target.Type
            :
        (source.Type == target.Type || source.Type is null or FieldDataType.String ||
         target.Type is null or FieldDataType.String ||
         (source.Type == FieldDataType.Integer && target.Type == FieldDataType.Decimal));

    private static string Normalize(string path) => new(path.Where(char.IsLetterOrDigit)
        .Select(char.ToUpperInvariant).ToArray());
}
