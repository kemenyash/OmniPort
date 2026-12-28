using System.Text;
using BusinessLogic.Enums;
using BusinessLogic.Mappers;
using Infrastructure.Parsers;

namespace OmniPort.Tests;

public sealed class QuickConversionTests
{
    private static readonly TransformationRowMapper Reader = new(new ImportParserFactory());

    [Fact]
    public async Task Delimited_utf8_sample_preserves_empty_cells_unicode_and_literal_numbers()
    {
        var text = "code;name;date;empty\r\n00123;\"Київ; Україна\";2026-01-03;\r\n";
        using var stream = new MemoryStream(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(text)).ToArray());
        var sample = await Reader.ReadSampleAsync(stream, SourceType.CSV, CancellationToken.None);
        var row = Assert.Single(sample.Rows);
        Assert.Equal("00123", row["code"]);
        Assert.Equal("Київ; Україна", row["name"]);
        Assert.Equal("2026-01-03", row["date"]);
        Assert.Equal("", row["empty"]);
    }

    [Theory]
    [InlineData(SourceType.JSON, """[{"id":"outer","items":[{"sku":"01"},{"sku":"02"}]}]""")]
    [InlineData(SourceType.XML, """<root><record><id>outer</id><items><sku>01</sku></items><items><sku>02</sku></items></record></root>""")]
    public async Task Selected_array_becomes_rows_and_nested_input_requires_an_explicit_choice(SourceType format, string input)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(input));
        var sample = await Reader.ReadSampleAsync(stream, format, CancellationToken.None);
        Assert.Throws<InvalidOperationException>(() => QuickTableProjection.ToCsvRows(sample, null));
        var rows = QuickTableProjection.ToCsvRows(sample, "items");
        Assert.Equal(new object?[] { "01", "02" }, rows.Select(row => row["sku"]));
        Assert.All(rows, row => Assert.DoesNotContain("id", row.Keys));
    }

    [Fact]
    public async Task Flattening_refuses_colliding_paths()
    {
        using var stream = new MemoryStream("""[{"person.name":"one","person":{"name":"two"}}]"""u8.ToArray());
        var sample = await Reader.ReadSampleAsync(stream, SourceType.JSON, CancellationToken.None);
        Assert.Throws<InvalidOperationException>(() => QuickTableProjection.ToCsvRows(sample, null));
    }

    [Fact]
    public async Task Json_dates_stay_literal_for_quick_conversion()
    {
        using var stream = new MemoryStream("""[{"created":"2025-01-03T04:05:06+02:00"}]"""u8.ToArray());
        var sample = await Reader.ReadSampleAsync(stream, SourceType.JSON, CancellationToken.None);
        Assert.Equal("2025-01-03T04:05:06+02:00", Assert.Single(sample.Rows)["created"]);
    }
}
