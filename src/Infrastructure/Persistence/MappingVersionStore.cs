using System.Text.Json;
using BusinessLogic.Interfaces;
using BusinessLogic.Records;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Persistence;

public sealed class MappingVersionStore : IMappingVersions
{
    private readonly OmniPortDataContext database;
    private readonly ITransformationManager transformations;

    public MappingVersionStore(OmniPortDataContext database, ITransformationManager transformations)
    {
        this.database = database;
        this.transformations = transformations;
    }
    public async Task<IReadOnlyList<MappingVersionSummary>> ListAsync(int templateId) =>
        await database.MappingVersions.AsNoTracking().Where(version => version.MappingTemplateId == templateId)
            .OrderByDescending(version => version.VersionNumber)
            .Select(version => new MappingVersionSummary(version.Id, version.VersionNumber, version.CreatedAtUtc,
                database.UrlFileGetting.Count(watch => watch.MappingVersionId == version.Id)))
            .ToListAsync();

    public async Task<ImportProfileForJoinResultDto> ReadAsync(int versionId)
    {
        var json = await database.MappingVersions.AsNoTracking().Where(version => version.Id == versionId)
            .Select(version => version.DefinitionJson).SingleAsync();
        return JsonSerializer.Deserialize<ImportProfileForJoinResultDto>(json)
            ?? throw new InvalidOperationException("Version definition is empty.");
    }

    public async Task<int> CaptureAsync(int templateId)
    {
        var rules = await transformations.GetImportProfileForJoin(templateId);
        var json = JsonSerializer.Serialize(rules);
        var latest = await database.MappingVersions.Where(version => version.MappingTemplateId == templateId)
            .OrderByDescending(version => version.VersionNumber).FirstOrDefaultAsync();
        if (latest?.DefinitionJson == json) return latest.Id;

        var snapshot = new MappingVersionData
        {
            MappingTemplateId = templateId,
            VersionNumber = (latest?.VersionNumber ?? 0) + 1,
            DefinitionJson = json,
            CreatedAtUtc = DateTime.UtcNow
        };
        database.MappingVersions.Add(snapshot);
        await database.SaveChangesAsync();
        return snapshot.Id;
    }

    public async Task PinExistingAsync()
    {
        var ownTransaction = database.Database.CurrentTransaction is null;
        await using var transaction = ownTransaction ? await database.Database.BeginTransactionAsync() : null;
        var missingVersions = await database.MappingTemplates.Where(template =>
                !database.MappingVersions.Any(version => version.MappingTemplateId == template.Id))
            .Select(template => template.Id).ToListAsync();
        foreach (var id in missingVersions) await CaptureAsync(id);

        var unpinned = await database.UrlFileGetting.Where(watch => watch.MappingVersionId == null).ToListAsync();
        foreach (var group in unpinned.GroupBy(watch => watch.MappingTemplateId))
        {
            var versionId = await CaptureAsync(group.Key);
            foreach (var watch in group) watch.MappingVersionId = versionId;
        }

        await database.SaveChangesAsync();
        if (transaction is not null) await transaction.CommitAsync();
    }
}
