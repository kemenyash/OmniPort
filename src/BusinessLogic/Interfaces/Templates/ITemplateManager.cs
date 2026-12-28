using BusinessLogic.Records;

namespace BusinessLogic.Interfaces
{
    public interface ITemplateManager
    {
        Task<IReadOnlyList<TemplateSummaryDto>> GetBasicTemplatesSummary();
        Task<BasicTemplateDto?> GetBasicTemplate(int templateId);
        Task<int> CreateBasicTemplate(CreateBasicTemplateDto dto);
        Task<bool> UpdateBasicTemplate(UpdateBasicTemplateDto dto);
        Task<bool> DeleteBasicTemplate(int templateId);

        Task<IReadOnlyList<JoinedTemplateSummaryDto>> GetJoinedTemplates();
        Task<MappingTemplateDto?> GetMappingTemplate(int mappingTemplateId);
        Task<int> CreateMappingTemplate(CreateMappingTemplateDto dto);
        Task<int> DuplicateMappingTemplate(int templateId, string name);
        Task<bool> UpdateMappingTemplate(UpdateMappingTemplateDto dto);
        Task<bool> DeleteMappingTemplate(int mappingTemplateId);

        Task<IReadOnlyList<UrlConversionHistoryDto>> GetUrlConversionHistory();
        Task AddFileConversion(FileConversionHistoryDto dto);
        Task AddUrlConversion(UrlConversionHistoryDto dto);

        Task<IReadOnlyList<WatchedUrlDto>> GetWatchedUrls();
        Task<int> AddWatchedUrl(string url, int intervalMinutes, int mappingTemplateId);
    }
}
