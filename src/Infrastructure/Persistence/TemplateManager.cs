using Microsoft.EntityFrameworkCore;
using BusinessLogic.Interfaces;
using BusinessLogic.Records;


using Microsoft.Extensions.Logging;

namespace Infrastructure.Persistence
{
    public class TemplateManager : ITemplateManager
    {
        private readonly OmniPortDataContext omniPortDataContext;
        private readonly TemplateManagerHelpers templateManagerHelpers;
        private readonly ILogger<TemplateManager> logger;
        private readonly MappingVersionStore versions;

        public TemplateManager(
            OmniPortDataContext omniPortDataContext,
            ILogger<TemplateManager> logger,
            MappingVersionStore versions)
        {
            this.omniPortDataContext = omniPortDataContext;
            this.logger = logger;
            this.versions = versions;
            templateManagerHelpers = new TemplateManagerHelpers(omniPortDataContext);
        }

        public async Task<IReadOnlyList<TemplateSummaryDto>> GetBasicTemplatesSummary()
        {
            var basicTemplates = await omniPortDataContext.BasicTemplates
                .AsNoTracking()
                .Select(template => new TemplateSummaryDto(
                    template.Id,
                    template.Name,
                    template.SourceType,
                    template.Fields.Count(field =>
                        field.ParentFieldId == null &&
                        !field.IsArrayItem)))
                .ToListAsync();

            logger.LogDebug("Loaded {TemplateCount} basic template summaries", basicTemplates.Count);
            return basicTemplates;
        }

        public async Task<BasicTemplateDto?> GetBasicTemplate(int templateId)
        {
            var basicTemplateEntity = await omniPortDataContext.BasicTemplates
                .AsNoTracking()
                .FirstOrDefaultAsync(templateEntity => templateEntity.Id == templateId);

            if (basicTemplateEntity is null)
            {
                logger.LogWarning("Basic template {TemplateId} was not found", templateId);
                return null;
            }

            var allFieldEntities = await omniPortDataContext.Fields
                .AsNoTracking()
                .Where(fieldEntity => fieldEntity.TemplateSourceId == templateId)
                .ToListAsync();

            var rootFieldEntities = allFieldEntities
                .Where(fieldEntity => fieldEntity.ParentFieldId == null && !fieldEntity.IsArrayItem)
                .ToList();

            var childrenByParentFieldId = allFieldEntities
                .Where(fieldEntity => fieldEntity.ParentFieldId.HasValue)
                .GroupBy(fieldEntity => fieldEntity.ParentFieldId!.Value)
                .ToDictionary(group => group.Key, group => group.ToList());

            var templateFieldDtos = rootFieldEntities
                .Select(rootFieldEntity => ConvertFieldToDto(rootFieldEntity, childrenByParentFieldId))
                .ToList();

            return new BasicTemplateDto(
                Id: basicTemplateEntity.Id,
                Name: basicTemplateEntity.Name,
                SourceType: basicTemplateEntity.SourceType,
                Fields: templateFieldDtos
            );
        }

        public async Task<int> CreateBasicTemplate(CreateBasicTemplateDto createBasicTemplateDto)
        {
            var basicTemplateEntity = new BasicTemplateData
            {
                Name = createBasicTemplateDto.Name,
                SourceType = createBasicTemplateDto.SourceType
            };

            omniPortDataContext.BasicTemplates.Add(basicTemplateEntity);
            await omniPortDataContext.SaveChangesAsync();
            logger.LogInformation(
                "Created basic template {TemplateId} named {TemplateName}",
                basicTemplateEntity.Id,
                basicTemplateEntity.Name);

            foreach (var createTemplateFieldDto in createBasicTemplateDto.Fields)
            {
                templateManagerHelpers.AddFieldRecursive(
                    basicTemplateEntity.Id,
                    parentId: null,
                    isArrayItem: false,
                    fieldDto: createTemplateFieldDto);
            }

            await omniPortDataContext.SaveChangesAsync();
            return basicTemplateEntity.Id;
        }

        public async Task<bool> UpdateBasicTemplate(UpdateBasicTemplateDto updateBasicTemplateDto)
        {
            var existingTemplateEntity = await omniPortDataContext.BasicTemplates
                .Include(template => template.Fields)
                .FirstOrDefaultAsync(template => template.Id == updateBasicTemplateDto.Id);

            if (existingTemplateEntity is null)
            {
                logger.LogWarning("Cannot update missing basic template {TemplateId}", updateBasicTemplateDto.Id);
                return false;
            }

            await using var transaction = await omniPortDataContext.Database.BeginTransactionAsync();
            await versions.PinExistingAsync();
            var affected = await omniPortDataContext.MappingTemplates.Where(mapping =>
                    mapping.SourceTemplateId == updateBasicTemplateDto.Id || mapping.TargetTemplateId == updateBasicTemplateDto.Id)
                .Select(mapping => mapping.Id).ToListAsync();
            existingTemplateEntity.Name = updateBasicTemplateDto.Name;
            existingTemplateEntity.SourceType = updateBasicTemplateDto.SourceType;

            var existingRootFieldEntities = existingTemplateEntity.Fields
                .Where(fieldEntity => fieldEntity.ParentFieldId == null && !fieldEntity.IsArrayItem)
                .ToList();

            templateManagerHelpers.UpsertChildren(
                templateId: existingTemplateEntity.Id,
                parentId: null,
                isArrayItem: false,
                incomingFields: updateBasicTemplateDto.Fields,
                existingSiblingFields: existingRootFieldEntities
            );

            await omniPortDataContext.SaveChangesAsync();
            foreach (var id in affected) await versions.CaptureAsync(id);
            await transaction.CommitAsync();
            logger.LogInformation("Updated basic template {TemplateId}", updateBasicTemplateDto.Id);
            return true;
        }

        public async Task<bool> DeleteBasicTemplate(int templateId)
        {
            var templateEntity = await omniPortDataContext.BasicTemplates.FindAsync(templateId);

            if (templateEntity is null)
            {
                logger.LogWarning("Cannot delete missing basic template {TemplateId}", templateId);
                return false;
            }

            if (await omniPortDataContext.UrlFileGetting.AnyAsync(watch =>
                watch.MappingTemplate.SourceTemplateId == templateId || watch.MappingTemplate.TargetTemplateId == templateId))
            {
                return false;
            }

            omniPortDataContext.BasicTemplates.Remove(templateEntity);
            await omniPortDataContext.SaveChangesAsync();
            logger.LogInformation("Deleted basic template {TemplateId}", templateId);
            return true;
        }

        public async Task<IReadOnlyList<JoinedTemplateSummaryDto>> GetJoinedTemplates()
        {
            var joinedTemplates = await omniPortDataContext.MappingTemplates
                .AsNoTracking()
                .Select(mapping => new JoinedTemplateSummaryDto(
                    mapping.Id,
                    mapping.SourceTemplate.Name,
                    mapping.TargetTemplate.Name,
                    mapping.TargetTemplate.SourceType))
                .ToListAsync();

            logger.LogDebug("Loaded {JoinedTemplateCount} transformation templates", joinedTemplates.Count);
            return joinedTemplates;
        }

        public async Task<MappingTemplateDto?> GetMappingTemplate(int mappingTemplateId)
        {
            var mappingTemplateEntity = await omniPortDataContext.MappingTemplates
                .AsNoTracking()
                .Include(mapping => mapping.SourceTemplate)
                .Include(mapping => mapping.TargetTemplate)
                .Include(mapping => mapping.MappingFields).ThenInclude(mappingField => mappingField.SourceField)
                .Include(mapping => mapping.MappingFields).ThenInclude(mappingField => mappingField.TargetField)
                .FirstOrDefaultAsync(mapping => mapping.Id == mappingTemplateId);

            if (mappingTemplateEntity is null)
            {
                logger.LogWarning("Mapping template {MappingTemplateId} was not found", mappingTemplateId);
                return null;
            }

            return ConvertMappingTemplateToDto(mappingTemplateEntity);
        }

        public async Task<int> CreateMappingTemplate(CreateMappingTemplateDto createMappingTemplateDto)
        {
            await using var transaction = omniPortDataContext.Database.CurrentTransaction is null
                ? await omniPortDataContext.Database.BeginTransactionAsync() : null;
            var mappingTemplateEntity = new MappingTemplateData
            {
                Name = createMappingTemplateDto.Name,
                NestedOutput = createMappingTemplateDto.NestedOutput,
                SourceTemplateId = createMappingTemplateDto.SourceTemplateId,
                TargetTemplateId = createMappingTemplateDto.TargetTemplateId
            };

            omniPortDataContext.MappingTemplates.Add(mappingTemplateEntity);
            await omniPortDataContext.SaveChangesAsync();

            await templateManagerHelpers.RebuildMappingFieldsFromPaths(
                mappingTemplateEntity.Id,
                createMappingTemplateDto.SourceTemplateId,
                createMappingTemplateDto.TargetTemplateId,
                createMappingTemplateDto.Mappings
            );
            await versions.CaptureAsync(mappingTemplateEntity.Id);
            if (transaction is not null) await transaction.CommitAsync();

            logger.LogInformation(
                "Created mapping template {MappingTemplateId} named {MappingTemplateName}",
                mappingTemplateEntity.Id,
                mappingTemplateEntity.Name);
            return mappingTemplateEntity.Id;
        }

        public async Task<int> DuplicateMappingTemplate(int templateId, string name)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            await using var transaction = await omniPortDataContext.Database.BeginTransactionAsync();
            var mapping = await GetMappingTemplate(templateId) ?? throw new InvalidOperationException("Template missing.");
            var version = await versions.ReadAsync(await versions.CaptureAsync(templateId));
            var source = await GetBasicTemplate(mapping.SourceTemplateId) ?? throw new InvalidOperationException("Structure missing.");
            var target = await GetBasicTemplate(mapping.TargetTemplateId) ?? throw new InvalidOperationException("Structure missing.");
            var sourceId = await CreateBasicTemplate(new(name + " · " + source.Name, source.SourceType,
                source.Fields.Select(CloneField).ToArray()));
            var targetId = await CreateBasicTemplate(new(name + " · " + target.Name, target.SourceType,
                target.Fields.Select(CloneField).ToArray()));
            var duplicateId = await CreateMappingTemplate(new(name, sourceId, targetId,
                version.Profile.Mappings.Select(rule => new MappingEntryDto(rule.TargetField, rule.SourceField)).ToArray(),
                version.Profile.NestedOutput));
            await transaction.CommitAsync();
            return duplicateId;
        }

        private static CreateTemplateFieldDto CloneField(TemplateFieldDto field) =>
            new(field.Name, field.Type, field.ItemType,
                field.Children.Select(CloneField).ToArray(), field.ChildrenItems.Select(CloneField).ToArray());

        public async Task<bool> UpdateMappingTemplate(UpdateMappingTemplateDto updateMappingTemplateDto)
        {
            var existingMappingTemplateEntity = await omniPortDataContext.MappingTemplates
                .Include(mapping => mapping.MappingFields)
                .FirstOrDefaultAsync(mapping => mapping.Id == updateMappingTemplateDto.Id);

            if (existingMappingTemplateEntity is null)
            {
                logger.LogWarning("Cannot update missing mapping template {MappingTemplateId}", updateMappingTemplateDto.Id);
                return false;
            }

            await using var transaction = await omniPortDataContext.Database.BeginTransactionAsync();
            await versions.PinExistingAsync();
            await versions.CaptureAsync(existingMappingTemplateEntity.Id);
            existingMappingTemplateEntity.Name = updateMappingTemplateDto.Name;
            existingMappingTemplateEntity.SourceTemplateId = updateMappingTemplateDto.SourceTemplateId;
            existingMappingTemplateEntity.TargetTemplateId = updateMappingTemplateDto.TargetTemplateId;

            omniPortDataContext.MappingFields.RemoveRange(existingMappingTemplateEntity.MappingFields);
            await omniPortDataContext.SaveChangesAsync();

            await templateManagerHelpers.RebuildMappingFieldsFromPaths(
                existingMappingTemplateEntity.Id,
                updateMappingTemplateDto.SourceTemplateId,
                updateMappingTemplateDto.TargetTemplateId,
                updateMappingTemplateDto.Mappings
            );
            await versions.CaptureAsync(existingMappingTemplateEntity.Id);
            await transaction.CommitAsync();

            logger.LogInformation("Updated mapping template {MappingTemplateId}", updateMappingTemplateDto.Id);
            return true;
        }

        public async Task<bool> DeleteMappingTemplate(int mappingTemplateId)
        {
            var mappingTemplateEntity = await omniPortDataContext.MappingTemplates.FindAsync(mappingTemplateId);

            if (mappingTemplateEntity is null)
            {
                logger.LogWarning("Cannot delete missing mapping template {MappingTemplateId}", mappingTemplateId);
                return false;
            }

            if (await omniPortDataContext.UrlFileGetting.AnyAsync(watch => watch.MappingTemplateId == mappingTemplateId))
            {
                return false;
            }

            omniPortDataContext.MappingTemplates.Remove(mappingTemplateEntity);
            await omniPortDataContext.SaveChangesAsync();
            logger.LogInformation("Deleted mapping template {MappingTemplateId}", mappingTemplateId);
            return true;
        }

        public async Task<IReadOnlyList<UrlConversionHistoryDto>> GetUrlConversionHistory()
        {
            var urlConversionHistoryItems = await omniPortDataContext.UrlConversionHistory
                .AsNoTracking()
                .Select(history => new UrlConversionHistoryDto(
                    history.Id,
                    history.ConvertedAt,
                    history.InputUrl,
                    history.OutputUrl,
                    history.MappingTemplateId,
                    history.MappingTemplateName ?? (history.MappingTemplate != null ? history.MappingTemplate.Name : string.Empty),
                    history.MappingVersionId))
                .ToListAsync();

            return urlConversionHistoryItems;
        }

        private Task<string?> GetHistoryTemplateName(int? templateId, string name)
        {
            if (!string.IsNullOrWhiteSpace(name) || templateId is null)
            {
                return Task.FromResult<string?>(string.IsNullOrWhiteSpace(name) ? null : name);
            }

            return omniPortDataContext.MappingTemplates.Where(template => template.Id == templateId)
                .Select(template => (string?)template.Name).SingleOrDefaultAsync();
        }
        public async Task AddUrlConversion(UrlConversionHistoryDto urlConversionHistoryDto)
        {
            var urlConversionHistoryEntity = new UrlConversionHistoryData
            {
                ConvertedAt = urlConversionHistoryDto.ConvertedAt,
                InputUrl = urlConversionHistoryDto.InputUrl,
                OutputUrl = urlConversionHistoryDto.OutputLink,
                MappingTemplateId = urlConversionHistoryDto.MappingTemplateId,
                MappingVersionId = urlConversionHistoryDto.MappingVersionId,
                MappingTemplateName = await GetHistoryTemplateName(urlConversionHistoryDto.MappingTemplateId, urlConversionHistoryDto.MappingTemplateName)
            };

            omniPortDataContext.UrlConversionHistory.Add(urlConversionHistoryEntity);
            await omniPortDataContext.SaveChangesAsync();
            logger.LogInformation(
                "Recorded URL conversion for mapping {MappingTemplateId}; output {OutputLink}",
                urlConversionHistoryDto.MappingTemplateId,
                urlConversionHistoryDto.OutputLink);
        }

        public async Task AddFileConversion(FileConversionHistoryDto fileConversionHistoryDto)
        {
            var fileConversionHistoryEntity = new FileConversionHistoryData
            {
                ConvertedAt = fileConversionHistoryDto.ConvertedAt,
                FileName = fileConversionHistoryDto.FileName,
                OutputUrl = fileConversionHistoryDto.OutputLink,
                MappingTemplateId = fileConversionHistoryDto.MappingTemplateId,
                MappingTemplateName = await GetHistoryTemplateName(fileConversionHistoryDto.MappingTemplateId, fileConversionHistoryDto.MappingTemplateName)
            };

            omniPortDataContext.FileConversionHistory.Add(fileConversionHistoryEntity);
            await omniPortDataContext.SaveChangesAsync();
            logger.LogInformation(
                "Recorded file conversion for mapping {MappingTemplateId}; file {FileName}; output {OutputLink}",
                fileConversionHistoryDto.MappingTemplateId,
                fileConversionHistoryDto.FileName,
                fileConversionHistoryDto.OutputLink);
        }

        public async Task<IReadOnlyList<WatchedUrlDto>> GetWatchedUrls()
        {
            var watchedUrls = await omniPortDataContext.UrlFileGetting
                .AsNoTracking()
                .Select(watchedUrl => new WatchedUrlDto(
                    watchedUrl.Id,
                    watchedUrl.Url,
                    watchedUrl.CheckIntervalMinutes,
                    watchedUrl.MappingTemplateId,
                    watchedUrl.MappingTemplate.Name,
                    watchedUrl.MappingVersionId,
                    watchedUrl.LastCheckedAtUtc,
                    watchedUrl.LastCheckStatus,
                    watchedUrl.IsPaused))
                .ToListAsync();

            return watchedUrls;
        }

        public async Task<int> AddWatchedUrl(string url, int intervalMinutes, int mappingTemplateId)
        {
            await using var transaction = await omniPortDataContext.Database.BeginTransactionAsync();
            var existingWatchedUrlEntity = await omniPortDataContext.UrlFileGetting
                .FirstOrDefaultAsync(watchedUrlEntity =>
                    watchedUrlEntity.Url == url &&
                    watchedUrlEntity.MappingTemplateId == mappingTemplateId);

            if (existingWatchedUrlEntity is not null)
            {
                existingWatchedUrlEntity.CheckIntervalMinutes = intervalMinutes;
                existingWatchedUrlEntity.MappingVersionId ??= await versions.CaptureAsync(mappingTemplateId);
                await omniPortDataContext.SaveChangesAsync();
                await transaction.CommitAsync();
                logger.LogInformation(
                    "Updated watched URL {WatchedUrlId} interval to {IntervalMinutes} minutes",
                    existingWatchedUrlEntity.Id,
                    intervalMinutes);
                return existingWatchedUrlEntity.Id;
            }

            var watchedUrlEntityToCreate = new UrlFileGettingData
            {
                Url = url,
                CheckIntervalMinutes = intervalMinutes,
                MappingTemplateId = mappingTemplateId,
                MappingVersionId = await versions.CaptureAsync(mappingTemplateId)
            };

            omniPortDataContext.UrlFileGetting.Add(watchedUrlEntityToCreate);
            await omniPortDataContext.SaveChangesAsync();
            await transaction.CommitAsync();
            logger.LogInformation(
                "Added watched URL {WatchedUrlId} for mapping {MappingTemplateId}",
                watchedUrlEntityToCreate.Id,
                mappingTemplateId);
            return watchedUrlEntityToCreate.Id;
        }

        private static TemplateFieldDto ConvertFieldToDto(FieldData field,
            Dictionary<int, List<FieldData>> childrenByParentFieldId)
        {
            var children = childrenByParentFieldId.GetValueOrDefault(field.Id) ?? [];
            return new TemplateFieldDto(
                field.Id, field.Name, field.Type, field.ItemType,
                children.Where(child => !child.IsArrayItem).Select(child => ConvertFieldToDto(child, childrenByParentFieldId)).ToArray(),
                children.Where(child => child.IsArrayItem).Select(child => ConvertFieldToDto(child, childrenByParentFieldId)).ToArray());
        }

        private static MappingTemplateDto ConvertMappingTemplateToDto(MappingTemplateData mappingTemplateEntity)
        {
            var mappingFieldDtos = mappingTemplateEntity.MappingFields
                .Select(mappingField => new MappingFieldDto(
                    mappingField.Id,
                    mappingField.SourceFieldId,
                    mappingField.SourceField.Name,
                    mappingField.SourceField.Type,
                    mappingField.TargetFieldId,
                    mappingField.TargetField.Name,
                    mappingField.TargetField.Type))
                .ToList();

            return new MappingTemplateDto(
                mappingTemplateEntity.Id,
                mappingTemplateEntity.Name,
                mappingTemplateEntity.SourceTemplateId,
                mappingTemplateEntity.SourceTemplate.Name,
                mappingTemplateEntity.TargetTemplateId,
                mappingTemplateEntity.TargetTemplate.Name,
                mappingFieldDtos);
        }
    }
}
