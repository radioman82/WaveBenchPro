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
    public void ResxFiles_HaveNoHashKeys()
    {
        var hashKeyPattern = new Regex(@"_[0-9a-f]{8}$", RegexOptions.Compiled);
        var deDoc = XDocument.Load(Path.Combine(RepoRoot, "Resources", "Strings.resx"));
        var enDoc = XDocument.Load(Path.Combine(RepoRoot, "Resources", "Strings.en.resx"));

        var hashKeys = deDoc.Root!.Elements("data")
            .Concat(enDoc.Root!.Elements("data"))
            .Select(e => e.Attribute("name")!.Value)
            .Where(k => hashKeyPattern.IsMatch(k))
            .Distinct()
            .ToList();

        hashKeys.Should().BeEmpty("all .resx keys must use semantic names instead of hash suffixes");
    }

    [Fact]
    public void AppCodebase_HasNoInlineLocalizationCalls_OrMenuHeadersEnDictionary()
    {
        var appDirs = new[] { "Audio", "Mcp", "Project", "Ui", "Vst" };
        var csFiles = Directory.GetFiles(RepoRoot, "*.cs", SearchOption.TopDirectoryOnly)
            .Concat(appDirs.SelectMany(d => Directory.GetFiles(Path.Combine(RepoRoot, d), "*.cs", SearchOption.AllDirectories)))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                     && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase));

        var hardcodedUiUmlaut = new Regex(@"\b(?:Content|Header|Title|ToolTip|Text)\s*=\s*\$?""[^""]*[äöüÄÖÜß]", RegexOptions.Compiled);
        var hardcodedCommonGermanUi = new Regex(@"\b(?:Content|Header|Title|ToolTip|Text)\s*=\s*\$?""[^""]*(?:\b(?:Abbrechen|Wiedergabe|Aufnahme|Projektdatei|Mixdown erstellen|Umbenennen|Kopieren|Ausschneiden|Clipfarbe|Originaltempo|Noch nicht gescannt|Loop-Bereich|Ganzer Song)\b|\b(?:Ende|Dauer):)", RegexOptions.Compiled);
        var hardcodedDialogUmlaut = new Regex(@"\b(?:MessageBox\.Show|AppDialog\.Show\w*|PromptClipValue)\s*\([^;]*[äöüÄÖÜß]", RegexOptions.Compiled);
        var inlineIsEnglishTernary = new Regex(@"UiLocalization\.IsEnglish\s*\?\s*\$?""(?!de""|en"")", RegexOptions.Compiled);
        var legacyHelper = new Regex(@"\b(?:UiLocalization\.T\s*\(|ApplyControl\s*\(|TranslateStatusText\b|TranslateDynamicStatusText\b|StatusPrefixesEn\b|HookStatusTranslation\b|MenuHeadersEn\b|static\s+string\s+T\s*\()", RegexOptions.Compiled);

        var violations = csFiles
            .SelectMany(f => File.ReadAllLines(f)
                .Select((line, idx) => new { File = Path.GetRelativePath(RepoRoot, f), Line = idx + 1, Text = line })
                .Where(x => !x.Text.TrimStart().StartsWith("//", StringComparison.Ordinal)
                         && (legacyHelper.IsMatch(x.Text) || hardcodedUiUmlaut.IsMatch(x.Text) || hardcodedCommonGermanUi.IsMatch(x.Text) || hardcodedDialogUmlaut.IsMatch(x.Text) || inlineIsEnglishTernary.IsMatch(x.Text))))
            .ToList();

        var multilineViolations = csFiles
            .SelectMany(f =>
            {
                var content = File.ReadAllText(f);
                return inlineIsEnglishTernary.Matches(content)
                    .Cast<Match>()
                    .Select(m => new
                    {
                        File = Path.GetRelativePath(RepoRoot, f),
                        Line = content.Take(m.Index).Count(c => c == '\n') + 1,
                        Text = Regex.Replace(m.Value, @"\s+", " ")
                    });
            })
            .ToList();

        violations.Concat(multilineViolations).Should().BeEmpty("all UI strings must be loaded from .resx via UiLocalization.GetResource/Format with no legacy heuristic helpers");
    }

    [Fact]
    public void McpCodebase_HasNoGermanUmlautLiterals_OrGermanToolDescriptions()
    {
        var mcpFiles = Directory.GetFiles(Path.Combine(RepoRoot, "Mcp"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                     && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase));

        var germanUmlautLiteral = new Regex(@"""[^""]*[äöüÄÖÜß][^""]*""", RegexOptions.Compiled);
        var germanDescription = new Regex(@"\bdescription\s*=\s*\$?""[^""]*(?:Standard:|\b(?:für|und|oder|nicht|Taktposition|Spur|Datei|Pfad|Optionaler|Optionales)\b)", RegexOptions.Compiled);

        var violations = mcpFiles
            .SelectMany(f => File.ReadAllLines(f)
                .Select((line, idx) => new { File = Path.GetRelativePath(RepoRoot, f), Line = idx + 1, Text = line })
                .Where(x => !x.Text.TrimStart().StartsWith("//", StringComparison.Ordinal)
                         && (germanUmlautLiteral.IsMatch(x.Text) || germanDescription.IsMatch(x.Text))))
            .ToList();

        violations.Should().BeEmpty("all MCP tool descriptions and error strings must be written in English for international AI clients");
    }

    [Theory]
    [InlineData("description = \"Optionaler Filter\"")]
    [InlineData("var x = UiLocalization.IsEnglish ? \"Yes\" : \"Ja\";")]
    public void LocalizationGuardPatterns_DetectViolations(string snippet)
    {
        var inlineIsEnglishTernary = new Regex(@"UiLocalization\.IsEnglish\s*\?\s*\$?""(?!de""|en"")", RegexOptions.Compiled);
        var germanDescription = new Regex(@"\bdescription\s*=\s*\$?""[^""]*(?:Standard:|\b(?:für|und|oder|nicht|Taktposition|Spur|Datei|Pfad|Optionaler|Optionales)\b)", RegexOptions.Compiled);
        (inlineIsEnglishTernary.IsMatch(snippet) || germanDescription.IsMatch(snippet)).Should().BeTrue();
    }
}
