using System.Net;
using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using BusinessLogic.Enums;
using BusinessLogic.Interfaces;
using BusinessLogic.Mappers;
using BusinessLogic.Models;
using BusinessLogic.Records;
using Infrastructure.Parsers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Presentation;
using Presentation.Services;
using Web.Bootstrap;
using Xunit.Abstractions;

namespace OmniPort.Tests;

public sealed class ConversionTests : IAsyncLifetime
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("omniport-tests-");
    private readonly WebApplication app;
    private readonly TransformationExecutor executor;
    private readonly Profiles profiles = new();
    private readonly ITestOutputHelper diagnostics;

    public ConversionTests(ITestOutputHelper diagnostics)
    {
        this.diagnostics = diagnostics;
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { WebRootPath = root.FullName });
        builder.Logging.ClearProviders();
        builder.Services.AddSingleton<IAppSyncContext, AppSyncContext>();
        builder.Services.AddSingleton<IImportParserFactory, ImportParserFactory>();
        builder.Services.AddSingleton<ITransformationManager>(profiles);
        builder.Services.AddSingleton<IRemoteSourceClient, LoopbackSourceClient>();
        builder.Services.AddOptions<UploadLimits>();
        app = builder.Build();
        executor = ActivatorUtilities.CreateInstance<TransformationExecutor>(app.Services);
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await app.DisposeAsync();
        root.Delete(recursive: true);
    }

    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);
    private string Export(string link) => Path.Join(root.FullName, link.TrimStart('/'));

    [Theory]
    [InlineData(SourceType.CSV, "csv")]
    [InlineData(SourceType.JSON, "json")]
    [InlineData(SourceType.XML, "xml")]
    [InlineData(SourceType.Excel, "xlsx")]
    public async Task Upload_maps_customer_records_in_order(SourceType format, string extension)
    {
        profiles.Source = format;
        var link = await executor.TransformUploadedFile(7, Fixture($"customer-source.{extension}"), ".JSON");
        Assert.StartsWith("/exports/", link);
        Assert.EndsWith(".json", link);
        AssertCustomers(link);
    }

    [Fact]
    public async Task Preview_matches_export_and_does_not_create_files()
    {
        var source = Path.Combine(root.FullName, "preview.csv");
        await File.WriteAllTextAsync(source, "CustomerId\n" + string.Join('\n', Enumerable.Range(1, 12)));

        var prepared = await executor.PrepareUpload(7, source, "json");
        var preview = JsonNode.Parse(executor.Preview(prepared))!.AsArray();
        Assert.False(Directory.Exists(Path.Combine(root.FullName, "exports")));
        Assert.Equal(10, preview.Count);

        await File.WriteAllTextAsync(source, "CustomerId\n999");
        var link = await executor.Execute(prepared);
        var exported = JsonNode.Parse(await File.ReadAllTextAsync(Export(link)))!.AsArray();
        Assert.Equal(12, exported.Count);
        for (var index = 0; index < preview.Count; index++)
        {
            Assert.True(JsonNode.DeepEquals(exported[index], preview[index]));
        }
    }

    [Fact]
    public async Task Cancelling_url_body_read_stops_preparation()
    {
        var headersSent = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        app.MapGet("/slow.csv", async (HttpContext context) =>
        {
            await context.Response.WriteAsync("CustomerId\n");
            await context.Response.Body.FlushAsync();
            headersSent.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, context.RequestAborted);
        });
        app.Urls.Add("http://127.0.0.1:0");
        await app.StartAsync();
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var preparation = executor.PrepareUrl(7, app.Urls.Single() + "/slow.csv", "json", cancellation.Token);
        await headersSent.Task.WaitAsync(cancellation.Token);
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => preparation);
        Assert.False(Directory.Exists(Path.Combine(root.FullName, "exports")));
    }

    [Fact]
    public async Task Draft_executes_without_loading_a_saved_template()
    {
        using var source = new MemoryStream("CustomerId\n42"u8.ToArray());
        var draft = new TransformationDraft(SourceType.CSV, new ImportProfile
        {
            Mappings =
            [
                new() { SourceField = "CustomerId", TargetField = "Code", TargetType = FieldDataType.Integer }
            ]
        }, "json");

        var prepared = await executor.PrepareDraft(source, "draft", draft);
        Assert.Equal(SourceType.CSV, prepared.Source.Format);
        Assert.Equal(1, prepared.Source.RecordCount);
        Assert.Equal("CustomerId", Assert.Single(prepared.Source.Fields).Path);
        Assert.Equal(42, JsonNode.Parse(executor.Preview(prepared))![0]!["Code"]!.GetValue<int>());
        var output = await executor.Execute(prepared);
        Assert.Equal(42, JsonNode.Parse(await File.ReadAllTextAsync(Export(output)))![0]!["Code"]!.GetValue<int>());
    }

    [Fact]
    public async Task Nested_sample_preserves_objects_and_copies_whole_arrays()
    {
        using var source = new MemoryStream("""[{"customer":{"name":"Anna"},"tags":["x","y"]}]"""u8.ToArray());
        using var target = new MemoryStream("""[{"contact":{"displayName":"Example"},"labels":["sample"]}]"""u8.ToArray());
        var reader = new TransformationRowMapper(new ImportParserFactory());
        var input = await reader.ReadSampleAsync(source, SourceType.JSON, CancellationToken.None);
        var structure = await reader.AnalyzeAsync(target, SourceType.JSON, CancellationToken.None);
        Assert.Contains(input.Description.Fields, item => item.Path == "customer.name");
        var draft = SampleMapping.ToDraft(input.Description, "json",
            [new("contact.displayName", FieldDataType.String, "customer.name"), new("labels", FieldDataType.Array, "tags")]);
        var prepared = executor.PrepareSample(input, "nested", draft);
        var preview = JsonNode.Parse(executor.Preview(prepared))!;
        Assert.Equal("Anna", preview[0]!["contact"]!["displayName"]!.GetValue<string>());
        Assert.Equal("y", preview[0]!["labels"]![1]!.GetValue<string>());
        Assert.Contains(structure.Fields, item => item.Path == "contact.displayName");
    }

    [Fact]
    public async Task Two_samples_map_source_records_and_ignore_target_sample_values()
    {
        using var source = new MemoryStream("client_code,email\n42,source@example.test"u8.ToArray());
        using var target = new MemoryStream("""[{"clientCode":999,"email":"sample@example.test"}]"""u8.ToArray());
        var reader = new TransformationRowMapper(new ImportParserFactory());
        var input = await reader.ReadSampleAsync(source, SourceType.CSV, CancellationToken.None);
        var structure = await reader.AnalyzeAsync(target, SourceType.JSON, CancellationToken.None);
        var suggestions = SampleMapping.Suggest(input.Description, structure);
        Assert.Equal("client_code", suggestions[0].SourcePath);
        var draft = SampleMapping.ToDraft(input.Description, "json", suggestions);
        var prepared = executor.PrepareSample(input, "two-samples", draft);
        var preview = JsonNode.Parse(executor.Preview(prepared))!;
        Assert.Equal(42, preview[0]!["clientCode"]!.GetValue<int>());
        Assert.Equal("source@example.test", preview[0]!["email"]!.GetValue<string>());
        Assert.False(Directory.Exists(Path.Combine(root.FullName, "exports")));
    }

    [Theory]
    [InlineData(SourceType.CSV, "csv")]
    [InlineData(SourceType.JSON, "json")]
    public async Task Large_input_spills_past_the_default_threshold_and_exports_from_one_preparation(
        SourceType format, string extension)
    {
        const int recordCount = 36_000;
        profiles.Source = format;
        var source = Path.Combine(root.FullName, $"large.{extension}");
        await using (var file = File.CreateText(source))
        {
            await file.WriteLineAsync(format == SourceType.CSV ? "CustomerId,Payload" : "[");
            var payload = new string('x', 1024);
            for (var id = 1; id <= recordCount; id++)
            {
                await file.WriteLineAsync(format == SourceType.CSV
                    ? $"{id},{payload}"
                    : $"{{\"CustomerId\":{id},\"Payload\":\"{payload}\"}}{(id == recordCount ? "" : ",")}");
            }
            if (format == SourceType.JSON) await file.WriteLineAsync("]");
        }

        var length = new FileInfo(source).Length;
        Assert.True(length > 32L * 1024 * 1024);
        var elapsed = Stopwatch.StartNew();
        var prepared = await executor.PrepareUpload(7, source, "json");
        Assert.Equal(recordCount, prepared.Source.RecordCount);
        Assert.Equal(10, JsonNode.Parse(executor.Preview(prepared))!.AsArray().Count);
        Assert.False(Directory.Exists(Path.Combine(root.FullName, "exports")));
        var previewElapsed = elapsed.Elapsed;
        File.Delete(source);

        var output = await executor.Execute(prepared);
        var result = JsonNode.Parse(await File.ReadAllTextAsync(Export(output)))!.AsArray();
        Assert.Equal(recordCount, result.Count);
        Assert.Equal(1, result[0]!["ClientCode"]!.GetValue<int>());
        Assert.Equal(recordCount, result[^1]!["ClientCode"]!.GetValue<int>());
        using var process = Process.GetCurrentProcess();
        diagnostics.WriteLine("Format {0}, input bytes {1}, records {2}, preview ms {3}, preview plus verified export ms {4}, peak process working set bytes {5}",
            format, length, recordCount, previewElapsed.TotalMilliseconds, elapsed.Elapsed.TotalMilliseconds,
            process.PeakWorkingSet64);
    }

    [Fact]
    public async Task Oversized_upload_does_not_publish_a_partial_export()
    {
        var limits = app.Services.GetRequiredService<IOptionsMonitor<UploadLimits>>().CurrentValue;
        limits.MaxUploadBytes = 64 * 1024;
        limits.InMemoryThresholdBytes = 1024;
        using var source = new MemoryStream(new byte[limits.MaxUploadBytes + 1]);
        await Assert.ThrowsAsync<InvalidOperationException>(() => executor.TransformUploadedFile(7, source, "json"));
        Assert.False(Directory.Exists(Path.Combine(root.FullName, "exports")));
    }

    [Fact]
    public async Task Parallel_exports_with_same_base_name_keep_independent_results()
    {
        var exports = await Task.WhenAll(Enumerable.Range(1, 12).Select(value =>
            executor.SaveTransformed([new Dictionary<string, object?> { ["value"] = value }], "json", "same-name")));
        Assert.Equal(exports.Length, exports.Distinct().Count());
        for (var index = 0; index < exports.Length; index++)
        {
            var stored = JsonNode.Parse(await File.ReadAllTextAsync(Export(exports[index])));
            Assert.Equal(index + 1, stored![0]!["value"]!.GetValue<int>());
        }
    }

    private void AssertCustomers(string link)
    {
        var actual = JsonNode.Parse(File.ReadAllText(Export(link)))!.AsArray();
        var expected = JsonNode.Parse(File.ReadAllText(Fixture("customer-target.json")))!.AsArray();
        Assert.NotEmpty(expected);
        Assert.Equal(expected.Count, actual.Count);
        for (var i = 0; i < expected.Count; i++)
        {
            foreach (var key in new[] { "ClientCode", "DisplayName", "EmailAddress", "Enabled", "CreditLimit", "RegionCode" })
                Assert.True(JsonNode.DeepEquals(expected[i]![key], actual[i]![key]), $"Row {i}, {key}: {actual[i]}");
            Assert.Equal(6, actual[i]!.AsObject().Count);
        }
    }

    [Theory]
    [InlineData("csv")]
    [InlineData("xml")]
    [InlineData("xlsx")]
    public async Task Export_preserves_special_characters_and_current_format_fallback(string extension)
    {
        const string value = "Київ, \"А & Б\"";
        var link = await executor.SaveTransformed([new Dictionary<string, object?> { ["City"] = value }], extension, "cities");
        var output = await File.ReadAllTextAsync(Export(link));
        switch (extension)
        {
            case "csv":
                Assert.EndsWith(".csv", link);
                Assert.Equal("City\n\"Київ, \"\"А & Б\"\"\"", output.TrimEnd().ReplaceLineEndings("\n"));
                break;
            case "xml":
                Assert.EndsWith(".xml", link);
                var field = XDocument.Parse(output).Root!.Element("row")!.Element("field")!;
                Assert.Equal("City", field.Attribute("name")!.Value);
                Assert.Equal(value, field.Value);
                break;
            case "xlsx": // Characterization only. Replace when an Excel writer is implemented.
                Assert.EndsWith(".json", link);
                Assert.Equal(value, JsonNode.Parse(output)![0]!["City"]!.GetValue<string>());
                break;
        }
    }

    [Fact]
    public async Task Latest_selects_newest_matching_success_and_survives_failed_download()
    {
        var unavailable = false;
        app.MapGet("/input.csv", () => unavailable
            ? Results.StatusCode(503)
            : Results.File(Fixture("customer-source.csv"), "text/csv"));
        app.MapOmniPortWatchEndpoints();
        app.Urls.Add("http://127.0.0.1:0");
        await app.StartAsync();
        using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
            { BaseAddress = new Uri(app.Urls.Single()) };
        var url = new Uri(client.BaseAddress, "input.csv").AbsoluteUri;
        var state = app.Services.GetRequiredService<IAppSyncContext>();
        // Seed only the in-memory read model. The production endpoint reads these collections.
        var watches = Assert.IsAssignableFrom<ICollection<WatchedUrlDto>>(state.WatchedUrls);
        var history = Assert.IsAssignableFrom<ICollection<UrlConversionHistoryDto>>(state.UrlConversions);
        const string latest = "/watch/42/latest";
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(latest)).StatusCode);
        watches.Add(new(42, url, 5, 7, "Customers"));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(latest)).StatusCode);
        var link = await executor.TransformFromUrl(7, url, "json");
        AssertCustomers(link);
        var now = DateTime.UtcNow;
        history.Add(new(1, now.AddMinutes(1), url, "/other-template", 8, "Other"));
        history.Add(new(2, now.AddMinutes(2), url + "?other", "/other-url", 7, "Customers"));
        history.Add(new(3, now, url, link, 7, "Customers"));
        history.Add(new(4, now.AddMinutes(-1), url, "/old", 7, "Customers"));
        async Task CheckRedirect()
        {
            using var response = await client.GetAsync(latest);
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Assert.Equal(link, response.Headers.Location?.OriginalString);
        }
        await CheckRedirect();
        unavailable = true;
        var failure = await Assert.ThrowsAsync<HttpRequestException>(() => executor.TransformFromUrl(7, url, "json"));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, failure.StatusCode);
        await CheckRedirect();
        AssertCustomers(link);
    }

    private sealed class LoopbackSourceClient : IRemoteSourceClient, IDisposable
    {
        private readonly HttpClient client = new();

        public Task<HttpResponseMessage> OpenAsync(Uri address, CancellationToken cancellationToken) =>
            client.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

        public void Dispose() => client.Dispose();
    }

    private sealed class Profiles : ITransformationManager
    {
        public SourceType Source { get; set; } = SourceType.CSV;

        public Task<ImportProfileForJoinResultDto> GetImportProfileForJoin(int mappingTemplateId)
        {
            Assert.Equal(7, mappingTemplateId);
            var profile = new ImportProfile
            {
                Mappings =
                [
                    new() { SourceField = "CustomerId", TargetField = "ClientCode", TargetType = FieldDataType.Integer },
                    new() { SourceField = "FullName", TargetField = "DisplayName" },
                    new() { SourceField = "Email", TargetField = "EmailAddress" },
                    new() { SourceField = "IsActive", TargetField = "Enabled", TargetType = FieldDataType.Boolean },
                    new() { SourceField = "BalanceUsd", TargetField = "CreditLimit", TargetType = FieldDataType.Decimal },
                    new() { SourceField = "CountryCode", TargetField = "RegionCode" }
                ]
            };
            return Task.FromResult(new ImportProfileForJoinResultDto(profile, Source, SourceType.JSON));
        }
    }
}
