using BusinessLogic.Interfaces;
using BusinessLogic.Enums;
using BusinessLogic.Models;
using BusinessLogic.Mappers;
using BusinessLogic.Records;
using BusinessLogic.Utilities;
using System.Collections.Concurrent;

using Infrastructure.Sources;

namespace Web.Background
{
    public class WatchedHashSyncService : BackgroundService, IWatchRunner
    {
        private readonly IAppSyncContext applicationSyncContext;
        private readonly ISourceFingerprintStore sourceFingerprintStore;
        private readonly IServiceProvider rootServiceProvider;
        private readonly ILogger<WatchedHashSyncService> serviceLogger;

        private readonly TimeSpan scanPeriod;
        private readonly ConcurrentDictionary<string, SemaphoreSlim> urlLocksByEffectiveUrl;
        private readonly SemaphoreSlim parallelProcessingGate;
        private readonly ConcurrentDictionary<int, byte> activeWatches = new();

        private readonly UrlContentFetcher urlContentFetcher;
        private readonly TimeProvider timeProvider;

        public WatchedHashSyncService(
            IAppSyncContext applicationSyncContext,
            ISourceFingerprintStore sourceFingerprintStore,
            IServiceProvider rootServiceProvider,
            ILogger<WatchedHashSyncService> serviceLogger, UrlContentFetcher urlContentFetcher,
            TimeProvider timeProvider)
        {
            this.applicationSyncContext = applicationSyncContext;
            this.sourceFingerprintStore = sourceFingerprintStore;
            this.rootServiceProvider = rootServiceProvider;
            this.serviceLogger = serviceLogger;

            scanPeriod = TimeSpan.FromSeconds(20);

            urlLocksByEffectiveUrl = new ConcurrentDictionary<string, SemaphoreSlim>(StringComparer.OrdinalIgnoreCase);
            parallelProcessingGate = new SemaphoreSlim(4, 4);

            this.urlContentFetcher = urlContentFetcher;
            this.timeProvider = timeProvider;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            serviceLogger.LogInformation("Watched URL sync service is starting");
            try
            {
                await applicationSyncContext.Initialize(stoppingToken);
                serviceLogger.LogInformation("Watched URL sync service initialized app sync context");
            }
            catch (Exception exception)
            {
                serviceLogger.LogError(exception, "AppSyncContext initialization failed");
            }

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await Tick(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                }
                catch (Exception exception)
                {
                    serviceLogger.LogError(exception, "Unhandled error in watch loop");
                }

                try
                {
                    await Task.Delay(scanPeriod, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                }
            }

            serviceLogger.LogInformation("Watched URL sync service stopped");
        }

        private async Task Tick(CancellationToken cancellationToken)
        {
            var watchedUrls = applicationSyncContext.WatchedUrls;
            if (watchedUrls.Count == 0)
            {
                serviceLogger.LogDebug("No watched URLs configured");
                return;
            }

            serviceLogger.LogDebug("Scanning {WatchedUrlCount} watched URLs", watchedUrls.Count);
            var due = watchedUrls.Where(watch => WatchSchedule.IsDue(watch, timeProvider.GetUtcNow().UtcDateTime)).ToArray();
            if (due.Length == 0) return;

            await Task.WhenAll(due.Select(watch => RunWatchAsync(watch.Id, manual: false, cancellationToken)));
        }

        public Task<bool> RunNowAsync(int watchId) => RunWatchAsync(watchId, manual: true, CancellationToken.None);

        public async Task<bool> ChangeVersionAsync(int watchId, int versionId)
        {
            if (!activeWatches.TryAdd(watchId, 0)) return false;
            try
            {
                using var scope = rootServiceProvider.CreateScope();
                var store = scope.ServiceProvider.GetRequiredService<IWatchCheckStore>();
                if (!await store.SetVersionAsync(watchId, versionId)) return false;
                await applicationSyncContext.RefreshWatchedUrls();
                return true;
            }
            finally { activeWatches.TryRemove(watchId, out _); }
        }

        private async Task<bool> RunWatchAsync(int watchId, bool manual, CancellationToken cancellationToken)
        {
            if (!activeWatches.TryAdd(watchId, 0)) return false;
            try
            {
                await parallelProcessingGate.WaitAsync(cancellationToken);
                try
                {
                    var watch = applicationSyncContext.WatchedUrls.FirstOrDefault(current => current.Id == watchId);
                    if (watch is null || (!manual && !WatchSchedule.IsDue(watch, timeProvider.GetUtcNow().UtcDateTime))) return false;
                    var outcome = await ProcessUrl(watch.Url, watch.MappingTemplateId, watch.MappingVersionId, cancellationToken);
                    using var scope = rootServiceProvider.CreateScope();
                    await scope.ServiceProvider.GetRequiredService<IWatchCheckStore>()
                        .RecordAsync(watchId, timeProvider.GetUtcNow().UtcDateTime, outcome.Status, cancellationToken,
                            outcome.Issue, watch.MappingVersionId, manual);
                    await applicationSyncContext.RefreshWatchedUrls(cancellationToken);
                    return true;
                }
                finally { parallelProcessingGate.Release(); }
            }
            finally
            {
                activeWatches.TryRemove(watchId, out _);
            }
        }

        private async Task<WatchCheckOutcome> ProcessUrl(string storedUrl, int mappingTemplateId, int? versionId,
            CancellationToken cancellationToken)
        {
            var effectiveUrl = UrlWatchTagger.StripTag(storedUrl);

            var effectiveUrlLock = urlLocksByEffectiveUrl.GetOrAdd(
                effectiveUrl,
                _ => new SemaphoreSlim(1, 1));

            await effectiveUrlLock.WaitAsync(cancellationToken);

            try
            {
                serviceLogger.LogDebug(
                    "Checking watched source for mapping {MappingTemplateId}",

                    mappingTemplateId);
                var contentSnapshot = await urlContentFetcher.DownloadEffectiveContent(effectiveUrl, cancellationToken);
                if (contentSnapshot.IsEmpty)
                {
                    serviceLogger.LogDebug("Watched source for mapping {MappingId} returned no content", mappingTemplateId);
                    return Failed(WatchCheckReason.NoRecords);
                }

                var currentContentHash = Sha256HexGenerator.Compute(contentSnapshot.Bytes);

                var fingerprintKey = versionId.HasValue ? $"{effectiveUrl}\u001f{versionId}" : effectiveUrl;
                var previousContentHash = await sourceFingerprintStore.GetHash(fingerprintKey, mappingTemplateId);
                var latest = applicationSyncContext.UrlConversions.FirstOrDefault(item =>
                    item.MappingTemplateId == mappingTemplateId && item.InputUrl == storedUrl);
                if (latest is not null && latest.MappingVersionId == versionId &&
                    string.Equals(previousContentHash, currentContentHash, StringComparison.Ordinal))
                {
                    serviceLogger.LogDebug("No changes for watched mapping {MappingId}", mappingTemplateId);
                    return new(WatchCheckStatus.Unchanged);
                }

                var mappingTemplate = applicationSyncContext.JoinedTemplates.FirstOrDefault(template => template.Id == mappingTemplateId);
                if (mappingTemplate is null)
                {
                    serviceLogger.LogWarning("Watched mapping {MappingId} not found", mappingTemplateId);
                    return Failed(WatchCheckReason.ProcessingError);
                }

                using var serviceScope = rootServiceProvider.CreateScope();
                var transformationExecutionService = serviceScope.ServiceProvider.GetRequiredService<ITransformationExecutionService>();

                var rules = versionId is { } pinnedId
                    ? await serviceScope.ServiceProvider.GetRequiredService<IMappingVersions>().ReadAsync(pinnedId)
                    : await serviceScope.ServiceProvider.GetRequiredService<ITransformationManager>().GetImportProfileForJoin(mappingTemplateId);
                var draft = new TransformationDraft(rules.ImportSourceType, rules.Profile,
                    FileToFormatConverter.ToExtension(rules.ConvertSourceType));
                using var content = new MemoryStream(contentSnapshot.Bytes, writable: false);
                var prepared = await transformationExecutionService.PrepareDraft(content, "remote", draft, cancellationToken);
                if (prepared.Rows.Count == 0) return Failed(WatchCheckReason.NoRecords);
                if (prepared.Source.MissingMappedFields.Count > 0)
                    return new(WatchCheckStatus.Failed,
                        new(WatchCheckReason.MissingFields, prepared.Source.MissingMappedFields));
                cancellationToken.ThrowIfCancellationRequested();
                var outputLink = await transformationExecutionService.Execute(prepared);

                var urlConversionHistory = new UrlConversionHistoryDto(
                    Id: 0,
                    ConvertedAt: DateTime.UtcNow,
                    InputUrl: storedUrl,
                    OutputLink: outputLink,
                    MappingTemplateId: mappingTemplateId,
                    MappingTemplateName: string.Empty,
                    MappingVersionId: versionId);

                await applicationSyncContext.AddUrlConversion(urlConversionHistory, cancellationToken);

                await sourceFingerprintStore.SetHash(fingerprintKey, currentContentHash, mappingTemplateId);

                serviceLogger.LogInformation(
                    "Updated watched source for mapping {MappingTemplateId}; output {OutputLink}",
                    mappingTemplateId,
                    outputLink);
                return new(WatchCheckStatus.Updated);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                serviceLogger.LogError("Watched source for mapping {MappingId} failed ({ErrorType})", mappingTemplateId, exception.GetType().Name);
                return exception switch
                {
                    InvalidMappingFieldException invalid => Failed(WatchCheckReason.InvalidField, invalid.SourcePath),
                    HttpRequestException or OperationCanceledException => Failed(WatchCheckReason.Unavailable),
                    _ => Failed(WatchCheckReason.ProcessingError)
                };
            }
            finally
            {
                effectiveUrlLock.Release();
            }
        }

        private static WatchCheckOutcome Failed(WatchCheckReason reason, params string[] fields) =>
            new(WatchCheckStatus.Failed, new(reason, fields));
    }
}
