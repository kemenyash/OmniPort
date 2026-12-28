using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using BusinessLogic.Enums;
using Infrastructure.Parsers;
using Presentation;
using Web.Localization;

namespace OmniPort.Tests;

public sealed class ArchitectureTests
{
    internal static readonly string SourceRoot = typeof(ArchitectureTests).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "SourceRoot").Value!;

    private static readonly Type[] Layers =
        [typeof(SourceType), typeof(ImportParserFactory), typeof(AppSyncContext), typeof(AppLocalizer)];

    [Fact]
    public void Project_and_assembly_dependencies_point_inward_except_known_debt()
    {
        var allowed = new Dictionary<string, string[]>
        {
            ["BusinessLogic"] = [],
            ["Infrastructure"] = ["BusinessLogic"],
            ["Presentation"] = ["BusinessLogic"],
            ["Web"] = ["BusinessLogic", "Infrastructure", "Presentation"]
        };
        foreach (var layer in Layers)
        {
            var assembly = layer.Assembly;
            var name = assembly.GetName().Name!;
            var project = XDocument.Load(Path.Combine(SourceRoot, name, name + ".csproj"));
            var projects = project.Descendants("ProjectReference")
                .Select(e => Path.GetFileNameWithoutExtension(e.Attribute("Include")!.Value.Replace('\\', '/')));
            var references = assembly.GetReferencedAssemblies().Select(a => a.Name!).ToArray();
            foreach (var dependency in projects.Concat(references.Where(allowed.ContainsKey)))
                Assert.Contains(dependency, allowed[name]);

            var dependencies = project.Descendants()
                .Where(e => e.Name.LocalName is "PackageReference" or "FrameworkReference" or "Reference")
                .Select(e => e.Attribute("Include")?.Value ?? "").Concat(references).Distinct();
            if (name == "BusinessLogic")
                Assert.DoesNotContain(dependencies, d => d.StartsWith("Microsoft.AspNetCore") ||
                    d.StartsWith("Microsoft.EntityFrameworkCore") || d.StartsWith("Microsoft.JSInterop"));
            if (name == "Presentation")
                Assert.DoesNotContain(dependencies, d => d.StartsWith("Microsoft.EntityFrameworkCore"));
        }
    }

    [Fact]
    public void UI_does_not_use_storage_types()
    {
        var forbidden = new Regex(@"\b(Infrastructure|Microsoft\.EntityFrameworkCore|OmniPortDataContext|DbContext|DbSet)\b");
        var violations = new[] { "Presentation", "Web/Pages" }
            .SelectMany(folder => Directory.EnumerateFiles(Path.Combine(SourceRoot, folder), "*", SearchOption.AllDirectories))
            .Where(path => Path.GetExtension(path) is ".cs" or ".razor")
            .Select(path => Path.GetRelativePath(SourceRoot, path).Replace('\\', '/'))
            .Where(path => !path.Split('/').Any(part => part is "obj" or "bin"))
            .Where(path => forbidden.IsMatch(File.ReadAllText(Path.Combine(SourceRoot, path))))
            .Order(StringComparer.Ordinal);
        Assert.Empty(violations);
    }
}
