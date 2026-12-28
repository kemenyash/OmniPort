using System.Reflection;
using System.Text.RegularExpressions;
using BusinessLogic.Enums;
using Microsoft.AspNetCore.Http;
using Web.Localization;

namespace OmniPort.Tests;

public sealed class LocalizationTests
{
    [Fact]
    public void Watch_diagnostics_translate_all_persisted_codes()
    {
        var keys = Enum.GetValues<WatchCheckStatus>()
            .Select(value => $"Enum.WatchCheckStatus.{value}")
            .Concat(Enum.GetValues<WatchCheckReason>()
                .Select(value => $"Enum.WatchCheckReason.{value}"));
        foreach (var resources in Resources.Values)
        {
            foreach (var key in keys) Assert.Contains(key, resources.Keys);
        }
    }

    // Inspect the original dictionaries because the public indexer masks missing translations.
    private static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Resources =
        Assert.IsAssignableFrom<IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>>(
            typeof(AppLocalizer).GetField("Resources", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null));

    [Fact]
    public void All_cultures_have_matching_nonempty_resources_and_parameters()
    {
        Assert.Contains("en", Resources.Keys);
        var original = Resources["uk"];
        Assert.NotEmpty(original);
        foreach (var (culture, translations) in Resources)
        {
            Assert.Equal(culture, AppLocalizer.NormalizeCulture(culture));
            Assert.Equal(original.Keys.Order(StringComparer.Ordinal), translations.Keys.Order(StringComparer.Ordinal));
            foreach (var (key, text) in translations)
            {
                Assert.False(string.IsNullOrWhiteSpace(text), $"{culture}: {key}");
                Assert.True(Parameters(original[key]).SequenceEqual(Parameters(text)), $"{culture}: {key}");
            }
        }

        static IEnumerable<string> Parameters(string text) =>
            Regex.Matches(text, @"(?<!\{)\{(\w+)[^{}]*\}").Select(m => m.Groups[1].Value).Order();
    }

    [Fact]
    public void Razor_literals_and_displayed_enum_members_exist_before_fallback()
    {
        var files = Directory.GetFiles(Path.Combine(ArchitectureTests.SourceRoot, "Web", "Pages"),
            "*.razor", SearchOption.AllDirectories);
        var literals = files.SelectMany(path => Regex.Matches(File.ReadAllText(path), """\bL\s*\[\s*"([^"]+)"\s*\]""")
            .Select(match => match.Groups[1].Value)).Distinct().ToArray();
        Assert.NotEmpty(literals);
        var keys = literals.Concat(Enum.GetValues<FieldDataType>().Select(t => $"Enum.FieldDataType.{t}"))
            .Concat(Enum.GetValues<SourceType>().Where(t => t != SourceType.Unknown).Select(t => $"Enum.SourceType.{t}"));
        foreach (var key in keys)
            Assert.Contains(key, Resources["uk"].Keys);
    }

    [Theory]
    [InlineData(null, "uk")]
    [InlineData("unknown", "uk")]
    [InlineData("uk", "uk")]
    [InlineData("EN", "en")]
    public void Language_cookie_and_switching_are_local_to_each_session(string? cookie, string expected)
    {
        var context = new DefaultHttpContext();
        if (cookie != null)
            context.Request.Headers.Cookie = $"omniport.lang={cookie}";
        var localizer = new AppLocalizer(new HttpContextAccessorStub(context));
        var other = new AppLocalizer(new HttpContextAccessorStub(new DefaultHttpContext()));
        Assert.Equal(expected, localizer.Culture);
        var changes = 0;
        localizer.CultureChanged += () => changes++;
        var next = expected == "uk" ? "en" : "uk";
        localizer.SetCulture(next);
        localizer.SetCulture(next);
        Assert.Equal(1, changes);
        Assert.Equal(next, localizer.Culture);
        Assert.Equal(Resources[next]["Language"], localizer["Language"]);
        Assert.Equal("uk", other.Culture);
    }

    private sealed class HttpContextAccessorStub : IHttpContextAccessor
    {
        public HttpContextAccessorStub(HttpContext context)
        {
            HttpContext = context;
        }

        public HttpContext? HttpContext { get; set; }
    }
}
