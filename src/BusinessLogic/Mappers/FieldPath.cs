namespace BusinessLogic.Mappers;

public static class FieldPath
{
    public static bool TryRead(IDictionary<string, object?> row, string path, out object? value)
    {
        if (row.TryGetValue(path, out value)) return true;
        var segments = path.Split('.');
        IDictionary<string, object?> current = row;
        for (var index = 0; index < segments.Length; index++)
        {
            if (!current.TryGetValue(segments[index], out value)) return false;
            if (index == segments.Length - 1) return true;
            if (value is not IDictionary<string, object?> child) return false;
            current = child;
        }

        return false;
    }

    public static void Write(IDictionary<string, object?> row, string path, object? value)
    {
        var segments = path.Split('.');
        var current = row;
        for (var index = 0; index < segments.Length - 1; index++)
        {
            if (!current.TryGetValue(segments[index], out var child))
            {
                child = new Dictionary<string, object?>(StringComparer.Ordinal);
                current.Add(segments[index], child);
            }

            current = child as IDictionary<string, object?>
                ?? throw new InvalidOperationException("Mapping targets overlap.");
        }

        current.Add(segments[^1], value);
    }
}
