using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using BusinessLogic.Enums;
using BusinessLogic.Interfaces;
using BusinessLogic.Mappers;
using BusinessLogic.Models;
using Presentation.Services;
using Presentation.Telemetry;

using System.Text;
using System.Text.Json;
using System.Xml;
using Microsoft.Extensions.Logging;

public class TransformationExecutor : ITransformationExecutionService
{
    private readonly IOptionsMonitor<UploadLimits> uploadLimitsMonitor;
    private readonly TransformationRowMapper rowMapper;
    private readonly ITransformationManager transformationManager;
    private readonly IRemoteSourceClient remoteSourceClient;
    private readonly IWebHostEnvironment webHostEnvironment;
    private readonly ILogger<TransformationExecutor> logger;

    public TransformationExecutor(
        IOptionsMonitor<UploadLimits> uploadLimitsMonitor,
        IImportParserFactory importParserFactory,
        ITransformationManager transformationManager,
        IRemoteSourceClient remoteSourceClient,
        IWebHostEnvironment webHostEnvironment,
        ILogger<TransformationExecutor> logger)
    {
        this.uploadLimitsMonitor = uploadLimitsMonitor;
        rowMapper = new TransformationRowMapper(importParserFactory);
        this.transformationManager = transformationManager;
        this.remoteSourceClient = remoteSourceClient;
        this.webHostEnvironment = webHostEnvironment;
        this.logger = logger;
    }

    public async Task<string> TransformUploadedFile(int templateId, object file, string outputExtension)
    {
        using var activity = OmniPortTelemetry.ActivitySource.StartActivity("TransformUploadedFile");
        activity?.SetTag("template.id", templateId);
        activity?.SetTag("output.extension", outputExtension);

        try
        {
            logger.LogInformation("Starting uploaded file transformation for template {TemplateId}", templateId);
            var outputUrl = await Execute(await PrepareUpload(templateId, file, outputExtension));
            logger.LogInformation(
                "Uploaded file transformation completed for template {TemplateId}; output {OutputUrl}",
                templateId,
                outputUrl);

            return outputUrl;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Uploaded file transformation failed for template {TemplateId}", templateId);
            throw;
        }
    }

    public async Task<string> TransformFromUrl(int templateId, string url, string outputExtension,
        CancellationToken cancellationToken = default)
    {
        using var activity = OmniPortTelemetry.ActivitySource.StartActivity("TransformFromUrl");
        activity?.SetTag("template.id", templateId);
        activity?.SetTag("output.extension", outputExtension);

        try
        {
            logger.LogInformation("Starting URL transformation for template {TemplateId}", templateId);
            var prepared = await PrepareUrl(templateId, url, outputExtension, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            var outputUrl = await Execute(prepared);
            logger.LogInformation(
                "URL transformation completed for template {TemplateId}; output {OutputUrl}",
                templateId,
                outputUrl);

            return outputUrl;
        }
        catch (Exception exception)
        {
            logger.LogError("URL transformation failed for template {TemplateId} ({ErrorType})", templateId, exception.GetType().Name);
            throw;
        }
    }


    public async Task<PreparedTransformation> PrepareUpload(int templateId, object file, string outputExtension)
    {
        var join = await transformationManager.GetImportProfileForJoin(templateId);
        using var source = await ResolveStream(file, join.ImportSourceType);
        var fileName = GetBaseNameFromUpload(file) ?? $"template-{templateId}";
        return await PrepareDraft(source, fileName, new(join.ImportSourceType, join.Profile, outputExtension));
    }

    public async Task<PreparedTransformation> PrepareUrl(int templateId, string url, string outputExtension,
        CancellationToken cancellationToken = default)
    {
        var join = await transformationManager.GetImportProfileForJoin(templateId);
        return await PrepareUrl(new(join.ImportSourceType, join.Profile, outputExtension), url, cancellationToken);
    }

    public async Task<PreparedTransformation> PrepareUrl(TransformationDraft draft, string url,
        CancellationToken cancellationToken = default)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromMinutes(2));
        using var source = await OpenHttpStreamWithCap(url, draft.SourceFormat, deadline.Token);
        const string fileName = "remote";
        return await PrepareDraft(source, fileName, draft, deadline.Token);
    }

    public async Task<PreparedTransformation> PrepareDraft(Stream source, string baseName, TransformationDraft draft,
        CancellationToken cancellationToken = default)
    {
        var (rows, description) = await rowMapper.MapAsync(source, draft.SourceFormat, draft.Profile,
            cancellationToken: cancellationToken);
        return new PreparedTransformation(rows, NormalizeOutputExtension(draft.OutputExtension), baseName, description);
    }

    public string Preview(PreparedTransformation prepared) =>
        Serialize(prepared.Rows.Take(10), prepared.OutputExtension);

    public async Task<SourceDescription> AnalyzeUpload(object file, SourceType format, CancellationToken cancellationToken)
    {
        using var source = await ResolveStream(file, format);
        return await rowMapper.AnalyzeAsync(source, format, cancellationToken);
    }

    public async Task<TransformationSample> ReadSample(object file, SourceType format, CancellationToken cancellationToken)
    {
        using var source = await ResolveStream(file, format);
        return await rowMapper.ReadSampleAsync(source, format, cancellationToken);
    }

    public PreparedTransformation PrepareSample(TransformationSample sample, string baseName, TransformationDraft draft)
    {
        if (sample.Description.Format != draft.SourceFormat)
        {
            throw new ArgumentException("The source format differs from the draft.", nameof(draft));
        }
        var (rows, source) = TransformationRowMapper.MapRows(sample.Rows, draft.SourceFormat, draft.Profile,
            CancellationToken.None);
        return new(rows, NormalizeOutputExtension(draft.OutputExtension), baseName, source);
    }

    public async Task<SourceDescription> AnalyzeUrl(string url, SourceType format, CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromMinutes(2));
        using var source = await OpenHttpStreamWithCap(url, format, deadline.Token);
        return await rowMapper.AnalyzeAsync(source, format, deadline.Token);
    }

    public Task<string> Execute(PreparedTransformation prepared) =>
        SaveTransformed(prepared.Rows, prepared.OutputExtension, prepared.BaseName);

    public async Task<string> SaveTransformed(
        IEnumerable<IDictionary<string, object?>> rows,
        string outputExtension,
        string baseFileName)
    {
        var safeOutputExtension = NormalizeOutputExtension(outputExtension);

        var exportsDirectoryPath = Path.Combine(webHostEnvironment.WebRootPath ?? "wwwroot", "exports");
        Directory.CreateDirectory(exportsDirectoryPath);

        var outputFileName = $"{MakeSafeFileName(baseFileName)}-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}.{safeOutputExtension}";
        var outputFilePath = Path.Combine(exportsDirectoryPath, outputFileName);

        await File.WriteAllTextAsync(outputFilePath, Serialize(rows, safeOutputExtension), Encoding.UTF8);

        logger.LogDebug("Saved transformed export {OutputFilePath}", outputFilePath);
        return $"/exports/{outputFileName}";
    }

    private static string Serialize(IEnumerable<IDictionary<string, object?>> rows, string extension) =>
        extension switch
        {
            "csv" => ToCsv(rows),
            "xml" => ToXml(rows),
            _ => ToJson(rows)
        };

    private static string NormalizeOutputExtension(string outputExtension)
    {
        var safeExtension = (outputExtension ?? "json").Trim('.').ToLowerInvariant();

        if (safeExtension != "csv" && safeExtension != "json" && safeExtension != "xml")
        {
            safeExtension = "json";
        }

        return safeExtension;
    }

    private async Task<Stream> ResolveStream(object file, SourceType importSourceType)
    {
        var uploadLimits = uploadLimitsMonitor.CurrentValue;
        var maxAllowedBytes = uploadLimits.GetMaxFor(importSourceType);
        var inMemoryThresholdBytes = uploadLimits.InMemoryThresholdBytes;

        switch (file)
        {
            case IBrowserFile browserFile:
                {
                    if (browserFile.Size > maxAllowedBytes)
                    {
                        logger.LogWarning(
                            "Upload {FileName} rejected: {FileSize} bytes exceeds {MaxAllowedBytes}",
                            browserFile.Name,
                            browserFile.Size,
                            maxAllowedBytes);
                        throw new InvalidOperationException(
                            $"File {browserFile.Name} exceeds the maximum size of {maxAllowedBytes} bytes.");
                    }

                    using var sourceStream = browserFile.OpenReadStream(maxAllowedSize: maxAllowedBytes);
                    return await CopyToCapped(sourceStream, maxAllowedBytes, inMemoryThresholdBytes);
                }

            case IFormFile formFile:
                {
                    if (formFile.Length > maxAllowedBytes)
                    {
                        logger.LogWarning(
                            "Form upload {FileName} rejected: {FileSize} bytes exceeds {MaxAllowedBytes}",
                            formFile.FileName,
                            formFile.Length,
                            maxAllowedBytes);
                        throw new InvalidOperationException(
                            $"File {formFile.FileName} exceeds the maximum size of {maxAllowedBytes} bytes.");
                    }

                    using var sourceStream = formFile.OpenReadStream();
                    return await CopyToCapped(sourceStream, maxAllowedBytes, inMemoryThresholdBytes);
                }

            case Stream inputStream:
                {
                    return await CopyToCapped(inputStream, maxAllowedBytes, inMemoryThresholdBytes);
                }

            case string filePath when File.Exists(filePath):
                {
                    var fileInfo = new FileInfo(filePath);

                    if (fileInfo.Length > maxAllowedBytes)
                    {
                        logger.LogWarning(
                            "File {FileName} rejected: {FileSize} bytes exceeds {MaxAllowedBytes}",
                            fileInfo.Name,
                            fileInfo.Length,
                            maxAllowedBytes);
                        throw new InvalidOperationException(
                            $"File {fileInfo.Name} exceeds the maximum size of {maxAllowedBytes} bytes.");
                    }

                    using var fileStream = new FileStream(
                        filePath,
                        FileMode.Open,
                        FileAccess.Read,
                        FileShare.Read,
                        4096,
                        useAsync: true);

                    return await CopyToCapped(fileStream, maxAllowedBytes, inMemoryThresholdBytes);
                }

            default:
                {
                    logger.LogWarning("Unsupported upload object type {UploadType}", file?.GetType().FullName);
                    throw new NotSupportedException($"Unsupported upload type: {file?.GetType().FullName}");
                }
        }
    }

    private async Task<Stream> OpenHttpStreamWithCap(
        string url,
        SourceType importSourceType,
        CancellationToken cancellationToken = default)
    {
        var uploadLimits = uploadLimitsMonitor.CurrentValue;
        var maxAllowedBytes = uploadLimits.GetMaxFor(importSourceType);
        var inMemoryThresholdBytes = uploadLimits.InMemoryThresholdBytes;

        using var initialResponse = await remoteSourceClient.OpenAsync(new Uri(url), cancellationToken);

        initialResponse.EnsureSuccessStatusCode();


        var responseContentType = initialResponse.Content.Headers.ContentType?.MediaType ?? string.Empty;

        await using var initialResponseStream = await initialResponse.Content.ReadAsStreamAsync(cancellationToken);

        var cappedStream = await CopyToCapped(initialResponseStream, maxAllowedBytes, inMemoryThresholdBytes, cancellationToken);
        var seekableStream = await EnsureSeekableAtZero(cappedStream);

        if (importSourceType == SourceType.Excel && !LooksLikeZip(seekableStream))
        {
            await using var htmlStream = seekableStream;
            var htmlHead = await PeekText(seekableStream, 512 * 1024, cancellationToken);

            if (IsHtml(responseContentType, htmlHead))
            {
                var baseUri = new Uri(url, UriKind.Absolute);

                if (TryExtractXlsxHref(htmlHead, baseUri, out var directUri))
                {
                    using var fileResponse = await remoteSourceClient.OpenAsync(directUri, cancellationToken);

                    fileResponse.EnsureSuccessStatusCode();

                    await using var fileResponseStream = await fileResponse.Content.ReadAsStreamAsync(cancellationToken);

                    var cappedFileStream = await CopyToCapped(fileResponseStream, maxAllowedBytes, inMemoryThresholdBytes, cancellationToken);
                    var seekableFileStream = await EnsureSeekableAtZero(cappedFileStream);

                    if (!LooksLikeZip(seekableFileStream))
                    {
                        await using var invalidFileStream = seekableFileStream;
                        var responseHeadPreview = await PeekText(seekableFileStream, 1024, cancellationToken);
                        logger.LogWarning("Direct XLSX link {DirectUri} did not return a valid XLSX/ZIP", directUri);

                        throw new InvalidOperationException(
                            $"Direct link did not return XLSX/ZIP. Content-Type: '{fileResponse.Content.Headers.ContentType?.MediaType}'. Head: {responseHeadPreview}");
                    }

                    return seekableFileStream;
                }
            }

            throw new InvalidOperationException("The remote resource is not an XLSX file.");
        }

        return seekableStream;
    }

    private static bool IsHtml(string contentType, string head)
    {
        if (contentType.Contains("html", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (head.StartsWith("<!DOCTYPE html", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (head.Contains("<html", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return false;
    }

    // === Helpers ===

    private static bool TryExtractXlsxHref(string html, Uri baseUri, out Uri directUri)
    {
        directUri = null!;

        var index = IndexOfXlsxHref(html, out var href);
        if (index < 0)
        {
            return false;
        }

        if (!Uri.TryCreate(baseUri, href, out var absoluteUri))
        {
            return false;
        }

        directUri = absoluteUri;
        return true;
    }

    private static int IndexOfXlsxHref(string html, out string href)
    {
        href = string.Empty;

        var lower = html.ToLowerInvariant();
        var key = "href";
        var position = 0;

        while ((position = lower.IndexOf(key, position, StringComparison.Ordinal)) >= 0)
        {
            var equalsIndex = lower.IndexOf('=', position + key.Length);
            if (equalsIndex < 0)
            {
                position += key.Length;
                continue;
            }

            var i = equalsIndex + 1;
            while (i < html.Length && char.IsWhiteSpace(html[i]))
            {
                i++;
            }

            if (i >= html.Length)
            {
                break;
            }

            var quote = html[i];
            string candidate;

            if (quote == '"' || quote == '\'')
            {
                i++;
                var j = html.IndexOf(quote, i);
                if (j < 0)
                {
                    break;
                }

                candidate = html.Substring(i, j - i);
                position = j + 1;
            }
            else
            {
                var j = i;

                while (j < html.Length && !char.IsWhiteSpace(html[j]) && html[j] != '>')
                {
                    j++;
                }

                candidate = html.Substring(i, j - i);
                position = j;
            }

            if (candidate.Contains(".xlsx", StringComparison.OrdinalIgnoreCase))
            {
                href = candidate.Trim();
                return position;
            }
        }

        return -1;
    }

    private static async Task<Stream> CopyToCapped(
        Stream source, long maxBytes, long inMemoryThresholdBytes, CancellationToken cancellationToken = default)
    {
        Stream destination = new MemoryStream();
        var buffer = new byte[81920];
        long total = 0;
        try
        {
            int count;
            while ((count = await source.ReadAsync(buffer, cancellationToken)) != 0)
            {
                total += count;
                if (total > maxBytes)
                {
                    throw new InvalidOperationException($"The input stream exceeded the limit of {maxBytes} bytes.");
                }

                if (destination is MemoryStream memory && total > inMemoryThresholdBytes)
                {
                    var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
                    destination = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None,
                        buffer.Length, FileOptions.Asynchronous | FileOptions.DeleteOnClose);
                    using (memory)
                    {
                        memory.Position = 0;
                        await memory.CopyToAsync(destination, cancellationToken);
                    }
                }

                await destination.WriteAsync(buffer.AsMemory(0, count), cancellationToken);
            }

            destination.Position = 0;
            return destination;
        }
        catch
        {
            await destination.DisposeAsync();
            throw;
        }
    }

    private static async Task<Stream> EnsureSeekableAtZero(Stream stream)
    {
        if (stream.CanSeek)
        {
            stream.Position = 0;
            return stream;
        }

        var memoryStream = new MemoryStream();

        await stream.CopyToAsync(memoryStream);

        memoryStream.Position = 0;
        stream.Dispose();

        return memoryStream;
    }

    private static bool LooksLikeZip(Stream stream)
    {
        if (!stream.CanSeek)
        {
            return false;
        }

        var position = stream.Position;

        Span<byte> magic = stackalloc byte[4];
        var bytesRead = stream.Read(magic);

        stream.Position = position;

        return bytesRead == 4 &&
               magic[0] == (byte)'P' &&
               magic[1] == (byte)'K' &&
               magic[2] == 3 &&
               magic[3] == 4;
    }

    private static async Task<string> PeekText(Stream stream, int maxBytes, CancellationToken cancellationToken)
    {
        if (!stream.CanSeek)
        {
            return "(non-seekable)";
        }

        var position = stream.Position;
        var toRead = (int)Math.Min(maxBytes, stream.Length - stream.Position);

        var buffer = new byte[toRead];
        var bytesRead = await stream.ReadAsync(buffer.AsMemory(0, toRead), cancellationToken);

        stream.Position = position;

        try
        {
            return Encoding.UTF8.GetString(buffer, 0, bytesRead).Replace("\0", "").Trim();
        }
        catch
        {
            return "(binary or non-UTF8)";
        }
    }

    private static string? GetBaseNameFromUpload(object file)
    {
        if (file is IBrowserFile browserFile)
        {
            return Path.GetFileNameWithoutExtension(browserFile.Name);
        }

        return null;
    }

    private static string MakeSafeFileName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "export";
        }

        var safeName = name;

        foreach (var invalidCharacter in Path.GetInvalidFileNameChars())
        {
            safeName = safeName.Replace(invalidCharacter, '_');
        }

        safeName = safeName.Trim('.');

        if (string.IsNullOrWhiteSpace(safeName))
        {
            return "export";
        }

        return safeName;
    }

    private static string ToJson(IEnumerable<IDictionary<string, object?>> rows)
    {
        var jsonSerializerOptions = new JsonSerializerOptions
        {
            WriteIndented = true
        };

        return JsonSerializer.Serialize(rows, jsonSerializerOptions);
    }

    private static string ToCsv(IEnumerable<IDictionary<string, object?>> rows)
    {
        var rowList = rows.ToList();

        if (rowList.Count == 0)
        {
            return string.Empty;
        }

        var headers = rowList.SelectMany(row => row.Keys).Distinct(StringComparer.Ordinal).ToList();

        var stringBuilder = new StringBuilder();
        stringBuilder.AppendLine(string.Join(",", headers.Select(EscapeCsvValue)));

        foreach (var row in rowList)
        {
            var line = string.Join(
                ",",
                headers.Select(header =>
                    EscapeCsvValue(row.TryGetValue(header, out var value) ? value : null)));

            stringBuilder.AppendLine(line);
        }

        return stringBuilder.ToString();
    }

    private static string EscapeCsvValue(object? value)
    {
        var text = Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;

        var needsQuotes = text.Contains(',') || text.Contains('"') || text.Contains('\n') || text.Contains('\r');

        text = text.Replace("\"", "\"\"");

        if (needsQuotes)
        {
            return $"\"{text}\"";
        }

        return text;
    }

    private static string ToXml(IEnumerable<IDictionary<string, object?>> rows)
    {
        var xmlWriterSettings = new XmlWriterSettings
        {
            Indent = true,
            Encoding = Encoding.UTF8,
            OmitXmlDeclaration = false
        };

        using var stringWriter = new StringWriter();
        using var xmlWriter = XmlWriter.Create(stringWriter, xmlWriterSettings);

        xmlWriter.WriteStartDocument();
        xmlWriter.WriteStartElement("rows");

        foreach (var row in rows)
        {
            xmlWriter.WriteStartElement("row");

            foreach (var keyValuePair in row)
            {
                xmlWriter.WriteStartElement("field");
                xmlWriter.WriteAttributeString("name", keyValuePair.Key);

                if (keyValuePair.Value is not null)
                {
                    xmlWriter.WriteString(keyValuePair.Value.ToString());
                }

                xmlWriter.WriteEndElement();
            }

            xmlWriter.WriteEndElement();
        }

        xmlWriter.WriteEndElement();
        xmlWriter.WriteEndDocument();
        xmlWriter.Flush();

        return stringWriter.ToString();
    }
}
