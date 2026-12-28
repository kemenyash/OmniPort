using Microsoft.AspNetCore.Components.Forms;
using BusinessLogic.Interfaces;
using BusinessLogic.Enums;
using BusinessLogic.Mappers;
using BusinessLogic.Models;
using BusinessLogic.Records;
using BusinessLogic.Utilities;
using Presentation.Models;

namespace Presentation.ViewModels.Pages
{
    public class TransformationViewModel
    {
        private readonly IAppSyncContext syncContext;
        private readonly ITransformationExecutionService executor;
        private readonly ITransformationManager transformationManager;

        private object? uploadObject;
        private string? uploadFileName;
        private (int Template, UploadMode Mode, object? File, string? Url) previewInput;
        private string? previewContent;
        private PreparedTransformation? prepared;
        private DateTimeOffset preparedUntil;
        private CancellationTokenSource? urlRead;
        public bool CanCancelUrlRead => urlRead is not null;
        public void CancelUrlRead() => urlRead?.Cancel();
        private SourceDescription? analyzedSource;
        public SourceDescription? SourceDescription => previewInput == CurrentPreviewInput
            ? HasPreparedInput ? prepared?.Source : analyzedSource : null;
        public IReadOnlyList<TemplateSuggestion> Suggestions => SourceDescription is null ? [] : templateSuggestions;
        public bool CanAnalyze => InputMode == UploadMode.Upload ? uploadObject is not null : !string.IsNullOrWhiteSpace(FormModel.FileUrl);
        private IReadOnlyList<TemplateSuggestion> templateSuggestions = [];
        public sealed record TemplateSuggestion(int Id, string Name, TemplateCompatibility Compatibility);

        public event Action? Changed;

        public UploadMode InputMode { get; private set; }
        public bool IsBusy { get; private set; }
        public string? ErrorMessage { get; private set; }
        public string? SuccessMessage { get; private set; }
        public string? LastOutputLink { get; private set; }
        public string? PreviewContent => HasPreparedInput ? previewContent : null;
        private bool HasPreparedInput => prepared is not null && previewInput == CurrentPreviewInput
            && preparedUntil > DateTimeOffset.UtcNow;
        private (int Template, UploadMode Mode, object? File, string? Url) CurrentPreviewInput =>
            (FormModel.SelectedMappingTemplateId, InputMode, uploadObject, FormModel.FileUrl);
        public bool CanRun => CanRunTransformation();
        public bool CanAddToWatchlist => CanAddToWatchListFromForm();

        public TransformationRunForm FormModel { get; private set; }
        public List<JoinedTemplateSummaryDto> JoinedTemplates { get; private set; }
        public List<WatchedUrlDto> WatchedUrls { get; private set; }
        public void SelectHistoryTemplate(int templateId)
        {
            if (JoinedTemplates.Exists(template => template.Id == templateId))
            {
                FormModel.SelectedMappingTemplateId = templateId;
                InvalidatePreview();
            }
        }

        public TransformationViewModel(IAppSyncContext syncContext, ITransformationExecutionService executor,
            ITransformationManager transformationManager)
        {
            this.syncContext = syncContext;
            this.executor = executor;
            this.transformationManager = transformationManager;

            InputMode = UploadMode.Upload;
            FormModel = new TransformationRunForm();
            JoinedTemplates = new List<JoinedTemplateSummaryDto>();
            WatchedUrls = new List<WatchedUrlDto>();
        }

        public async Task InitializeAsync()
        {
            if (!syncContext.JoinedTemplates.Any())
            {
                await syncContext.Initialize();
            }

            BindFromSyncContext();
            syncContext.Changed += OnSyncChanged;

            if (FormModel.SelectedMappingTemplateId == 0 && JoinedTemplates.Any())
            {
                FormModel.SelectedMappingTemplateId = JoinedTemplates.First().Id;
            }

            Changed?.Invoke();
        }

        public void SetMode(UploadMode mode)
        {
            if (InputMode != mode)
            {
                InvalidatePreview();
            }

            InputMode = mode;
            ErrorMessage = null;
            SuccessMessage = null;
            Changed?.Invoke();
        }

        public void SetUploadedFile(IBrowserFile file)
        {
            InvalidatePreview();
            uploadFileName = file.Name;
            uploadObject = file;
            FormModel.UploadedFileName = file.Name;
            ErrorMessage = null;
            SuccessMessage = null;
            Changed?.Invoke();
        }

        public async Task RunTransformation()
        {
            if (IsBusy)
            {
                return;
            }

            IsBusy = true;
            using var read = BeginUrlRead(InputMode);
            ErrorMessage = null;
            SuccessMessage = null;
            LastOutputLink = null;
            Changed?.Invoke();

            try
            {
                if (FormModel.SelectedMappingTemplateId == 0)
                {
                    throw new InvalidOperationException("Select a transformation template first.");
                }

                var input = CurrentPreviewInput;
                var template = JoinedTemplates.First(candidate => candidate.Id == input.Template);
                var extension = FileToFormatConverter.ToExtension(template.OutputFormat);
                var snapshot = HasPreparedInput ? prepared! : input.Mode == UploadMode.Upload
                    ? await executor.PrepareUpload(input.Template, input.File!, extension)
                    : await executor.PrepareUrl(input.Template, input.Url!, extension, read?.Token ?? CancellationToken.None);
                if (input != CurrentPreviewInput) return;
                if (snapshot.Source.MissingMappedFields.Count > 0)
                {
                    previewInput = input;
                    analyzedSource = snapshot.Source;
                    prepared = null;
                    previewContent = null;
                    ErrorMessage = "MissingSourceFields";
                    return;
                }

                var sourceName = uploadFileName;
                var outputUrl = await executor.Execute(snapshot);
                InvalidatePreview();
                if (input.Mode == UploadMode.Upload)
                {
                    await syncContext.AddFileConversion(new(0, DateTime.UtcNow,
                        sourceName!, outputUrl, input.Template, ""));
                }
                else
                {
                    await syncContext.AddUrlConversion(new(0, DateTime.UtcNow,
                        input.Url!, outputUrl, input.Template, ""));
                }

                await ReloadWatched();
                BindFromSyncContext();
                LastOutputLink = outputUrl;
                SuccessMessage = "Transformation completed.";
            }
            catch (OperationCanceledException) when (read?.IsCancellationRequested == true)
            {
                ErrorMessage = null;
            }
            catch (Exception exception)
            {
                ErrorMessage = exception is HttpRequestException ? "ConversionSourceUnavailable" : "ConversionError";
            }
            finally
            {
                urlRead = null;
                IsBusy = false;
                Changed?.Invoke();
            }
        }

        public async Task PreviewAsync()
        {
            if (IsBusy || !CanRun)
            {
                return;
            }

            var input = CurrentPreviewInput;
            var template = JoinedTemplates.Find(candidate => candidate.Id == input.Template);
            if (template is null)
            {
                ErrorMessage = "ConversionError";
                return;
            }

            IsBusy = true;
            ErrorMessage = null;
            InvalidatePreview();
            using var read = BeginUrlRead(input.Mode);
            try
            {
                var extension = FileToFormatConverter.ToExtension(template.OutputFormat);
                var snapshot = input.Mode == UploadMode.Upload
                    ? await executor.PrepareUpload(input.Template, input.File!, extension)
                    : await executor.PrepareUrl(input.Template, input.Url!, extension, read!.Token);
                var suggestions = await FindTemplates(snapshot.Source, read?.Token ?? CancellationToken.None);
                if (input != CurrentPreviewInput)
                {
                    return;
                }

                prepared = snapshot;
                previewInput = input;
                preparedUntil = DateTimeOffset.UtcNow.AddMinutes(5);
                previewContent = executor.Preview(snapshot);
                templateSuggestions = suggestions;
            }
            catch (OperationCanceledException) when (read?.IsCancellationRequested == true)
            {
                InvalidatePreview();
            }
            catch (Exception exception)
            {
                ErrorMessage = exception is HttpRequestException ? "ConversionSourceUnavailable" : "ConversionError";
            }
            finally
            {
                urlRead = null;
                IsBusy = false;
            }
        }

        public async Task AnalyzeSourceAsync()
        {
            if (IsBusy || !CanAnalyze) return;
            var input = CurrentPreviewInput;
            var path = input.Mode == UploadMode.Upload ? uploadFileName
                : Uri.TryCreate(input.Url, UriKind.Absolute, out var address) ? address.AbsolutePath : null;
            var format = Path.GetExtension(path)?.ToLowerInvariant() switch
            {
                ".csv" => SourceType.CSV,
                ".json" => SourceType.JSON,
                ".xml" => SourceType.XML,
                ".xls" or ".xlsx" => SourceType.Excel,
                _ => SourceType.Unknown
            };
            if (format == SourceType.Unknown)
            {
                ErrorMessage = "UnknownSourceFormat";
                return;
            }

            IsBusy = true;
            ErrorMessage = null;
            InvalidatePreview();
            using var read = BeginUrlRead(input.Mode);
            var token = read?.Token ?? CancellationToken.None;
            try
            {
                var source = input.Mode == UploadMode.Upload
                    ? await executor.AnalyzeUpload(input.File!, format, token)
                    : await executor.AnalyzeUrl(input.Url!, format, token);
                var matches = await FindTemplates(source, token);
                if (input != CurrentPreviewInput) return;
                analyzedSource = source;
                templateSuggestions = matches;
                previewInput = input;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                InvalidatePreview();
            }
            catch (Exception exception)
            {
                ErrorMessage = exception is HttpRequestException ? "ConversionSourceUnavailable" : "ConversionError";
            }
            finally
            {
                urlRead = null;
                IsBusy = false;
            }
        }

        private async Task<IReadOnlyList<TemplateSuggestion>> FindTemplates(SourceDescription source, CancellationToken token)
        {
            var suggestions = new List<TemplateSuggestion>();
            foreach (var candidate in JoinedTemplates)
            {
                token.ThrowIfCancellationRequested();
                var rules = await transformationManager.GetImportProfileForJoin(candidate.Id);
                suggestions.Add(new(candidate.Id, candidate.FullName, TemplateCompatibilityMatcher.Compare(source, rules)));
            }

            return suggestions.OrderByDescending(candidate => candidate.Compatibility)
                .ThenBy(candidate => candidate.Name, StringComparer.CurrentCulture).ToArray();
        }

        public async Task AddToWatchlistFromForm()
        {
            int templateId = FormModel.SelectedMappingTemplateId;
            string url = (FormModel.FileUrl ?? string.Empty).Trim();
            int interval = FormModel.IntervalMinutes.GetValueOrDefault(15);

            if (templateId == 0 || string.IsNullOrWhiteSpace(url) || interval <= 0)
            {
                return;
            }

            IsBusy = true;
            ErrorMessage = null;
            Changed?.Invoke();

            try
            {
                await AddToWatchlist(url, interval, templateId);
                await ReloadWatched();
                BindFromSyncContext();
            }
            catch (Exception)
            {
                ErrorMessage = "AutomationSaveFailed";
            }
            finally
            {
                IsBusy = false;
                Changed?.Invoke();
            }
        }

        private Task AddToWatchlist(string url, int intervalMinutes, int mappingTemplateId)
        {
            if (string.IsNullOrWhiteSpace(url) || intervalMinutes <= 0)
            {
                return Task.CompletedTask;
            }

            return syncContext.AddWatchedUrl(new AddWatchedUrlDto(url, intervalMinutes, mappingTemplateId));
        }

        private Task ReloadWatched()
        {
            return syncContext.RefreshAll();
        }

        private void OnSyncChanged()
        {
            BindFromSyncContext();
            Changed?.Invoke();
        }

        private void BindFromSyncContext()
        {
            JoinedTemplates = syncContext.JoinedTemplates.ToList();
            WatchedUrls = syncContext.WatchedUrls.ToList();
        }

        private bool CanAddToWatchListFromForm()
        {
            return InputMode == UploadMode.Url
                && FormModel.SelectedMappingTemplateId != 0
                && !string.IsNullOrWhiteSpace(FormModel.FileUrl)
                && (FormModel.IntervalMinutes.HasValue && FormModel.IntervalMinutes.Value > 0);
        }

        private CancellationTokenSource? BeginUrlRead(UploadMode mode) =>
            urlRead = mode == UploadMode.Url && !HasPreparedInput ? new CancellationTokenSource() : null;

        public void InvalidatePreview()
        {
            prepared = null;
            previewContent = null;
            previewInput = default;
            templateSuggestions = [];
            analyzedSource = null;
        }

        private bool CanRunTransformation()
        {
            return FormModel.SelectedMappingTemplateId != 0
                && (InputMode == UploadMode.Upload
                    ? uploadObject is not null && !string.IsNullOrWhiteSpace(FormModel.UploadedFileName)
                    : !string.IsNullOrWhiteSpace(FormModel.FileUrl));
        }
    }
}
