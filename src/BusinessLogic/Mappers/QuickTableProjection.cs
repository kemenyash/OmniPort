using BusinessLogic.Enums;
using BusinessLogic.Models;

namespace BusinessLogic.Mappers;

public static class QuickTableProjection
{
    public static IReadOnlyList<IDictionary<string, object?>> ToCsvRows(TransformationSample sample, string? arrayPath)
    {
        if (arrayPath is not null && !sample.Description.Fields.Any(field =>
                field.Path == arrayPath && field.Type == FieldDataType.Array))
        {
            throw new ArgumentException("Select an existing array.", nameof(arrayPath));
        }

        var rows = new List<IDictionary<string, object?>>();
        foreach (var record in sample.Rows)
        {
            if (arrayPath is null)
            {
                rows.Add(Flatten(record));
                continue;
            }

            if (!FieldPath.TryRead(record, arrayPath, out var collection) || collection is null) continue;
            IEnumerable<object?> items = collection is IEnumerable<object?> array &&
                collection is not IDictionary<string, object?> ? array
                : sample.Description.Format == SourceType.XML ? [collection]
                : throw new InvalidOperationException("The selected field is not an array in every record.");
            foreach (var item in items)
            {
                rows.Add(item is IDictionary<string, object?> nested
                    ? Flatten(nested) : Flatten(new Dictionary<string, object?> { ["Value"] = item }));
            }
        }
        return rows;
    }

    private static IDictionary<string, object?> Flatten(IDictionary<string, object?> values)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        Add(values, "");
        return result;

        void Add(IDictionary<string, object?> source, string prefix)
        {
            foreach (var (key, value) in source)
            {
                var path = prefix + key;
                if (value is IDictionary<string, object?> nested && nested.Count > 0)
                {
                    Add(nested, path + ".");
                }
                else if (value is IDictionary<string, object?> or IEnumerable<object?>)
                {
                    throw new InvalidOperationException("The projection would lose structure.");
                }
                else if (!result.TryAdd(path, value))
                {
                    throw new InvalidOperationException("Flattened paths collide.");
                }
            }
        }
    }
}
