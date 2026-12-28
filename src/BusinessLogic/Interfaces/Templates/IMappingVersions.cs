using BusinessLogic.Records;

namespace BusinessLogic.Interfaces;

public interface IMappingVersions
{
    Task<IReadOnlyList<MappingVersionSummary>> ListAsync(int templateId);
    Task<ImportProfileForJoinResultDto> ReadAsync(int versionId);
    Task PinExistingAsync();
}

