using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using FluentAssertions;
using Xunit;

namespace WaveBenchPro.Tests;

public sealed class LocalizationTests
{
    private static string RepoRoot =>
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    [Fact]
    public void ResxFiles_HaveIdenticalKeySets_AndNonEmptyValues()
    {
        var deDoc = XDocument.Load(Path.Combine(RepoRoot, "Resources", "Strings.resx"));
        var enDoc = XDocument.Load(Path.Combine(RepoRoot, "Resources", "Strings.en.resx"));

        var deKeys = deDoc.Root!.Elements("data")
            .ToDictionary(e => e.Attribute("name")!.Value, e => e.Element("value")?.Value ?? string.Empty);
        var enKeys = enDoc.Root!.Elements("data")
            .ToDictionary(e => e.Attribute("name")!.Value, e => e.Element("value")?.Value ?? string.Empty);

        deKeys.Keys.Should().BeEquivalentTo(enKeys.Keys, "Strings.resx and Strings.en.resx must stay in parity");
        deKeys.Where(kv => string.IsNullOrEmpty(kv.Value)).Should().BeEmpty();
        enKeys.Where(kv => string.IsNullOrEmpty(kv.Value)).Should().BeEmpty();
    }

    [Fact]
    public void AppCodebase_HasNoInlineLocalizationCalls_OrMenuHeadersEnDictionary()
    {
        var appDirs = new[] { "Audio", "Mcp", "Project", "Ui", "Vst" };
        var csFiles = Directory.GetFiles(RepoRoot, "*.cs", SearchOption.TopDirectoryOnly)
            .Concat(appDirs.SelectMany(d => Directory.GetFiles(Path.Combine(RepoRoot, d), "*.cs", SearchOption.AllDirectories)))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                     && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase));

        var violations = csFiles
            .SelectMany(f => File.ReadAllLines(f)
                .Select((line, idx) => new { File = Path.GetRelativePath(RepoRoot, f), Line = idx + 1, Text = line })
                .Where(x => !x.Text.TrimStart().StartsWith("//", StringComparison.Ordinal)
                         && (Regex.IsMatch(x.Text, @"\bUiLocalization\.T\s*\(") || x.Text.Contains("MenuHeadersEn", StringComparison.Ordinal))))
            .ToList();

        violations.Should().BeEmpty("all UI strings must be loaded from .resx via UiLocalization.GetResource/Format");
    }
}
