using BusinessLogic.Enums;
using BusinessLogic.Interfaces;
using BusinessLogic.Models;
using BusinessLogic.Records;

namespace Infrastructure.Persistence;

public sealed class SampleTemplateWriter : ISampleTemplateWriter
{
    private readonly OmniPortDataContext database;
    private readonly ITemplateManager templates;

    public SampleTemplateWriter(OmniPortDataContext database, ITemplateManager templates)
    {
        this.database = database;
        this.templates = templates;
    }
    public async Task<int> SaveAsync(string name, SourceDescription source, SourceDescription target,
        IReadOnlyList<SampleFieldMapping> mappings)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        await using var transaction = await database.Database.BeginTransactionAsync();
        var input = await templates.CreateBasicTemplate(new(source.Format + " → " + name, source.Format,
            BuildFields(source.Fields)));
        var output = await templates.CreateBasicTemplate(new(name + " → " + target.Format, target.Format,
            BuildFields(target.Fields)));
        var id = await templates.CreateMappingTemplate(new(name, input, output,
            mappings.Where(mapping => mapping.SourcePath is not null)
                .Select(mapping => new MappingEntryDto(mapping.TargetPath, mapping.SourcePath)).ToArray(),
            target.Format == SourceType.JSON && target.Fields.Any(field => field.Path.Contains('.'))));
        await transaction.CommitAsync();
        return id;
    }

    private static IReadOnlyList<CreateTemplateFieldDto> BuildFields(IEnumerable<SourceField> fields) =>
        fields.GroupBy(field => field.Path.Split('.', 2)[0], StringComparer.Ordinal)
            .Select(group =>
            {
                var direct = group.FirstOrDefault(field => field.Path == group.Key);
                if (direct is not null)
                {
                    if (group.Count() != 1) throw new ArgumentException("Source paths overlap.", nameof(fields));
                    return new CreateTemplateFieldDto(group.Key, direct.Type ?? FieldDataType.String, null, [], []);
                }

                return new CreateTemplateFieldDto(group.Key, FieldDataType.Object, null,
                    BuildFields(group.Select(field => field with { Path = field.Path[(group.Key.Length + 1)..] })), []);
            }).ToArray();
}
