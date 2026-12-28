using System.Net;
using BusinessLogic.Enums;
using BusinessLogic.Mappers;
using BusinessLogic.Models;
using BusinessLogic.Records;
using Infrastructure.Sources;

namespace OmniPort.Tests;

public sealed class SourcePolicyTests
{
    [Theory]
    [InlineData("127.0.0.1", false)]
    [InlineData("::1", false)]
    [InlineData("::ffff:192.168.1.20", false)]
    [InlineData("169.254.169.254", false)]
    [InlineData("100.64.0.1", false)]
    [InlineData("8.8.8.8", true)]
    [InlineData("2606:4700:4700::1111", true)]
    public void Only_public_network_addresses_are_eligible(string ip, bool allowed) =>
        Assert.Equal(allowed, PublicRemoteSourceClient.IsPublicAddress(IPAddress.Parse(ip)));

    [Theory]
    [InlineData("http://127.0.0.1")]
    [InlineData("file:///local.csv")]
    [InlineData("https://user:password@example.test/")]
    [InlineData("http://example.test:8080/")]
    public async Task Rejected_addresses_fail_without_exposing_the_url(string address)
    {
        using var client = new PublicRemoteSourceClient();
        var exception = await Assert.ThrowsAsync<HttpRequestException>(
            () => client.OpenAsync(new Uri(address), CancellationToken.None));
        Assert.DoesNotContain(address, exception.Message);
    }

    [Theory]
    [InlineData(SourceType.CSV, "id", FieldDataType.Integer, TemplateCompatibility.Exact)]
    [InlineData(SourceType.CSV, "id", FieldDataType.String, TemplateCompatibility.Partial)]
    [InlineData(SourceType.CSV, "other", FieldDataType.Integer, TemplateCompatibility.Incompatible)]
    [InlineData(SourceType.XML, "id", FieldDataType.Integer, TemplateCompatibility.Incompatible)]
    public void Matching_checks_format_paths_and_types(SourceType format, string path, FieldDataType type,
        TemplateCompatibility expected)
    {
        var source = new SourceDescription(format, 1, [new(path, type, 1)], []);
        var rules = new ImportProfileForJoinResultDto(new ImportProfile
        {
            Mappings = [new() { SourceField = "id", SourceType = FieldDataType.Integer, TargetField = "id" }]
        }, SourceType.CSV, SourceType.JSON);
        Assert.Equal(expected, TemplateCompatibilityMatcher.Compare(source, rules));
    }
}
