using BusinessLogic.Models;
using BusinessLogic.Enums;

namespace BusinessLogic.Interfaces
{
    public interface ITransformationExecutionService
    {
        Task<string> TransformUploadedFile(int templateId, object file, string outputExtension);
        Task<string> TransformFromUrl(int templateId, string url, string outputExtension,
            CancellationToken cancellationToken = default);
        Task<PreparedTransformation> PrepareUpload(int templateId, object file, string outputExtension);
        Task<PreparedTransformation> PrepareUrl(int templateId, string url, string outputExtension,
            CancellationToken cancellationToken = default);
        Task<PreparedTransformation> PrepareUrl(TransformationDraft draft, string url,
            CancellationToken cancellationToken = default);
        Task<PreparedTransformation> PrepareDraft(Stream source, string baseName, TransformationDraft draft,
            CancellationToken cancellationToken = default);
        Task<SourceDescription> AnalyzeUpload(object file, SourceType format, CancellationToken cancellationToken);
        Task<SourceDescription> AnalyzeUrl(string url, SourceType format, CancellationToken cancellationToken);
        Task<TransformationSample> ReadSample(object file, SourceType format, CancellationToken cancellationToken);
        PreparedTransformation PrepareSample(TransformationSample sample, string baseName, TransformationDraft draft);
        string Preview(PreparedTransformation prepared);
        Task<string> Execute(PreparedTransformation prepared);
        Task<string> SaveTransformed(IEnumerable<IDictionary<string, object?>> rows, string outputExtension, string baseName);

    }
}
