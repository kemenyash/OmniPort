using BusinessLogic.Enums;
using BusinessLogic.Interfaces;
using BusinessLogic.Models;

namespace BusinessLogic.Mappers;

public sealed class TransformationRowMapper
{
    private readonly IImportParserFactory parsers;

    public TransformationRowMapper(IImportParserFactory parsers)
    {
        this.parsers = parsers;
    }
    public async Task<(IReadOnlyList<IDictionary<string, object?>> Rows, SourceDescription Source)> MapAsync(
        Stream source,
        SourceType format,
        ImportProfile profile,
        CancellationToken cancellationToken = default)
    {
        var parser = format == SourceType.XML && profile.Mappings.Any(mapping =>
            mapping.SourceField.Contains('.') || mapping.SourceField.StartsWith('@') ||
            mapping.SourceField.StartsWith('#') || mapping.SourceType == FieldDataType.Array)
            ? parsers.CreateSample(format) : parsers.Create(format);
        var rows = await parser.ParseAsync(source, cancellationToken);
        return MapRows(rows, format, profile, cancellationToken);
    }

    public static (IReadOnlyList<IDictionary<string, object?>> Rows, SourceDescription Source) MapRows(
        IReadOnlyList<IDictionary<string, object?>> rows, SourceType format, ImportProfile profile,
        CancellationToken cancellationToken)
    {
        var result = new List<IDictionary<string, object?>>(rows.Count);
        var mapper = new ImportMapper(profile);
        foreach (var row in rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            result.Add(mapper.MapRow(row));
        }
        return (result, Describe(format, rows, profile.Mappings.Select(mapping => mapping.SourceField), cancellationToken));
    }

    public async Task<SourceDescription> AnalyzeAsync(Stream source, SourceType format, CancellationToken cancellationToken)
        => (await ReadSampleAsync(source, format, cancellationToken)).Description;

    public async Task<TransformationSample> ReadSampleAsync(Stream source, SourceType format, CancellationToken cancellationToken)
    {
        var rows = await parsers.CreateSample(format).ParseAsync(source, cancellationToken);
        return new(Describe(format, rows, [], cancellationToken), rows);
    }

    private static SourceDescription Describe(SourceType format, IReadOnlyList<IDictionary<string, object?>> rows,
        IEnumerable<string> expectedFields, CancellationToken cancellationToken)
    {
        var fields = new Dictionary<string, SourceField>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            CollectFields(row, null, fields);
        }

        var missing = expectedFields.Distinct(StringComparer.Ordinal).Where(path => !fields.ContainsKey(path)).ToArray();
        return new SourceDescription(format, rows.Count, fields.Values.ToArray(), missing);
    }

    private static void CollectFields(IDictionary<string, object?> row, string? parent,
        IDictionary<string, SourceField> fields)
    {
        foreach (var (name, value) in row)
        {
            var path = parent is null ? name : parent + "." + name;
            if (value is IDictionary<string, object?> child && child.Count > 0)
            {
                CollectFields(child, path, fields);
            }
            else if (!fields.TryGetValue(path, out var previous) || (previous.Example is null && value is not null))
            {
                fields[path] = new SourceField(path, TypeOf(value), value);
            }
        }
    }

    private static FieldDataType? TypeOf(object? value) => value switch
    {
        null => null,
        bool => FieldDataType.Boolean,
        byte or short or int or long or uint or ulong => FieldDataType.Integer,
        decimal or double or float => FieldDataType.Decimal,
        DateTime or DateTimeOffset => FieldDataType.DateTime,
        string => FieldDataType.String,
        System.Collections.IDictionary => FieldDataType.Object,
        System.Collections.IEnumerable => FieldDataType.Array,
        _ => FieldDataType.Object
    };
}
