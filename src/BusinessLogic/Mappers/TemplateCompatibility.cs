using BusinessLogic.Enums;
using BusinessLogic.Models;
using BusinessLogic.Records;

namespace BusinessLogic.Mappers;

public enum TemplateCompatibility
{
    Incompatible,
    Partial,
    Exact
}

public static class TemplateCompatibilityMatcher
{
    public static TemplateCompatibility Compare(SourceDescription source, ImportProfileForJoinResultDto rules)
    {
        if (source.Format != rules.ImportSourceType || rules.Profile.Mappings.Count == 0)
        {
            return TemplateCompatibility.Incompatible;
        }

        var fields = source.Fields.ToDictionary(field => field.Path, StringComparer.Ordinal);
        var compatible = 0;
        var exact = 0;
        foreach (var mapping in rules.Profile.Mappings)
        {
            if (!fields.TryGetValue(mapping.SourceField, out var field))
            {
                continue;
            }

            if (field.Type is not null && field.Type == mapping.SourceType)
            {
                exact++;
                compatible++;
            }
            else if (field.Type is null || mapping.SourceType is null ||
                (field.Type == FieldDataType.Integer && mapping.SourceType == FieldDataType.Decimal) ||
                (field.Type == FieldDataType.String && mapping.SourceType is not (FieldDataType.Array or FieldDataType.Object)))
            {
                compatible++;
            }
        }

        return exact == rules.Profile.Mappings.Count ? TemplateCompatibility.Exact :
            compatible > 0 ? TemplateCompatibility.Partial : TemplateCompatibility.Incompatible;
    }
}
