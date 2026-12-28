using Infrastructure;
using BusinessLogic.Enums;
using BusinessLogic.Models;
using BusinessLogic.Interfaces;
using BusinessLogic.Utilities;
using Infrastructure.Persistence;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace OmniPort.Tests;

public sealed class MigrationTests
{
    [Fact]
    public async Task Upgrade_preserves_existing_history_and_allows_runs_without_template()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        await connection.OpenAsync();
        await using var database = new OmniPortDataContext(
            new DbContextOptionsBuilder<OmniPortDataContext>().UseSqlite(connection).Options);
        await database.GetService<IMigrator>().MigrateAsync("20250917183530_Initial");
        await database.Database.ExecuteSqlRawAsync("""
            INSERT INTO basic_templates (id, name, source_type) VALUES (1, 'Source', 3), (2, 'Target', 2);
            INSERT INTO template_mapping (id, name, source_template_id, target_template_id) VALUES (7, 'Existing', 1, 2);
            INSERT INTO file_conversion_history (id, converted_at, file_name, output_url, mapping_template_id)
            VALUES (9, '2025-01-01', 'old.csv', '/exports/old.json', 7);
            INSERT INTO url_conversion_history (id, converted_at, input_url, output_url, mapping_template_id)
            VALUES (10, '2025-01-01', 'https://example.test/data', '/exports/url.json', 7);
            INSERT INTO url_file_getting (id, url, check_interval_min, mapping_template_id)
            VALUES (11, 'https://example.test/data', 5, 7);
            """);
        await database.Database.MigrateAsync();
        Assert.Equal("Existing", (await database.FileConversionHistory.FindAsync(9))?.MappingTemplateName);
        Assert.Equal("/exports/url.json", (await database.UrlConversionHistory.FindAsync(10))?.OutputUrl);
        Assert.Equal("Existing", (await database.UrlConversionHistory.FindAsync(10))?.MappingTemplateName);
        Assert.False((await database.UrlFileGetting.FindAsync(11))!.IsPaused);
        var history = new ConversionHistoryReader(database);
        var firstPage = await history.ReadAsync("existing", null, 0, 1);
        var secondPage = await history.ReadAsync("existing", null, 1, 1);
        Assert.True(firstPage.HasNext);
        Assert.False(secondPage.HasNext);
        Assert.False(Assert.Single(firstPage.Items).IsUrl);
        Assert.True(Assert.Single(secondPage.Items).IsUrl);
        Assert.True(Assert.Single((await history.ReadAsync("", true, 0, 10)).Items).IsUrl);
        database.FileConversionHistory.Add(new FileConversionHistoryData
        {
            ConvertedAt = DateTime.UtcNow, FileName = "Клієнти.csv", OutputUrl = "/exports/customers.json"
        });
        await database.SaveChangesAsync();
        Assert.Equal("Клієнти.csv", Assert.Single((await history.ReadAsync("КЛІЄНТИ", false, 0, 10)).Items).Source);

        database.FileConversionHistory.Add(new FileConversionHistoryData
        {
            ConvertedAt = DateTime.UtcNow, FileName = "draft.csv", OutputUrl = "/exports/draft.json"
        });
        await database.SaveChangesAsync();
        await database.MappingTemplates.Where(template => template.Id == 7).ExecuteDeleteAsync();
        database.ChangeTracker.Clear();

        var original = await database.FileConversionHistory.FindAsync(9);
        Assert.Equal("Existing", original?.MappingTemplateName);
        Assert.Null(original?.MappingTemplateId);
        Assert.Equal(3, await database.FileConversionHistory.CountAsync());
    }

    [Fact]
    public async Task Sample_template_persists_both_structures_and_resolves_saved_rules()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        await connection.OpenAsync();
        await using var database = new OmniPortDataContext(
            new DbContextOptionsBuilder<OmniPortDataContext>().UseSqlite(connection).Options);
        await database.Database.MigrateAsync();
        var transformations = new TransformationManager(database, NullLogger<TransformationManager>.Instance);
        var versions = new MappingVersionStore(database, transformations);
        var manager = new TemplateManager(database, NullLogger<TemplateManager>.Instance, versions);
        var writer = new SampleTemplateWriter(database, manager);
        var source = new SourceDescription(SourceType.CSV, 1, [new("CustomerId", FieldDataType.String, "42")], []);
        var target = new SourceDescription(SourceType.JSON, 1, [new("Code", FieldDataType.Integer, 999)], []);
        var id = await writer.SaveAsync("Customer import", source, target,
            [new("Code", FieldDataType.Integer, "CustomerId")]);

        var rules = await new TransformationManager(database, NullLogger<TransformationManager>.Instance)
            .GetImportProfileForJoin(id);
        Assert.Equal(SourceType.CSV, rules.ImportSourceType);
        Assert.Equal(SourceType.JSON, rules.ConvertSourceType);
        Assert.Equal("CustomerId", Assert.Single(rules.Profile.Mappings).SourceField);
        Assert.Equal("Code", rules.Profile.Mappings[0].TargetField);
        Assert.Equal(2, await database.BasicTemplates.CountAsync());

        var watchId = await manager.AddWatchedUrl("https://example.test/feed.csv", 5, id);
        var pinnedId = (await database.UrlFileGetting.FindAsync(watchId))!.MappingVersionId;
        Assert.NotNull(pinnedId);
        var original = (await manager.GetMappingTemplate(id))!;
        Assert.True(await manager.UpdateMappingTemplate(new(id, original.Name, original.SourceTemplateId,
            original.TargetTemplateId, [])));
        var revisionList = await versions.ListAsync(id);
        Assert.Equal(2, revisionList.Count);
        Assert.Equal(1, revisionList.Single(version => version.Id == pinnedId).ActiveWatches);
        var versionStore = new WatchCheckStore(database);
        Assert.True(await versionStore.SetVersionAsync(watchId, revisionList.First().Id));
        Assert.Equal(revisionList.First().Id, Assert.Single(await manager.GetWatchedUrls()).MappingVersionId);
        Assert.Equal("CustomerId", Assert.Single((await versions.ReadAsync(pinnedId!.Value)).Profile.Mappings).SourceField);
        Assert.False(await manager.DeleteMappingTemplate(id));
        Assert.False(await manager.DeleteBasicTemplate(original.SourceTemplateId));
        var now = DateTime.UtcNow;
        var checkpoints = new WatchCheckStore(database);
        await checkpoints.RecordAsync(watchId, now, WatchCheckStatus.Unchanged, CancellationToken.None);
        await checkpoints.RecordAsync(watchId, now, WatchCheckStatus.Failed, CancellationToken.None,
            new(WatchCheckReason.MissingFields, ["CustomerId"]), pinnedId, manual: true);
        var checks = await checkpoints.GetRecentAsync(watchId);
        Assert.Equal(2, checks.Count);
        Assert.Equal(WatchCheckReason.MissingFields, checks[0].Issue?.Reason);
        Assert.Equal("CustomerId", Assert.Single(checks[0].Issue!.Fields));
        Assert.Equal(pinnedId, checks[0].VersionId);
        Assert.True(checks[0].Manual);
        var watch = Assert.Single(await manager.GetWatchedUrls());
        Assert.Equal("Failed", watch.LastCheckStatus);
        Assert.False(WatchSchedule.IsDue(watch, now.AddMinutes(4)));
        Assert.True(WatchSchedule.IsDue(watch, now.AddMinutes(5)));
        await checkpoints.SetPausedAsync(watchId, true);
        Assert.False(WatchSchedule.IsDue(Assert.Single(await manager.GetWatchedUrls()), now.AddDays(1)));
        await checkpoints.SetPausedAsync(watchId, false);
        Assert.True(WatchSchedule.IsDue(Assert.Single(await manager.GetWatchedUrls()), now.AddDays(1)));
        var duplicate = (await manager.GetMappingTemplate(await manager.DuplicateMappingTemplate(id, "Copy")))!;
        Assert.False(await versionStore.SetVersionAsync(watchId, Assert.Single(await versions.ListAsync(duplicate.Id)).Id));
        Assert.NotEqual(original.SourceTemplateId, duplicate.SourceTemplateId);
        Assert.NotEqual(original.TargetTemplateId, duplicate.TargetTemplateId);
    }
}
