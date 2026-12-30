using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using FluentAssertions;
using WaveBench.Mcp;
using Xunit;

namespace WaveBenchPro.Tests;

public sealed class DocConsistencyTests
{
    private static string RepoRoot =>
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    [Fact]
    public void DocumentedMcpToolCounts_MatchRegisteredTools()
    {
        var toolCount = McpServer.GetRegisteredToolCount();
        toolCount.Should().BeGreaterThan(0);

        var checks = new[]
        {
            ("docs/McpTools.md", $"({toolCount} Tools)"),
            ("docs/McpTools.md", $"**{toolCount}** MCP tools"),
            ("docs/McpTools.md", $"exposes **{toolCount}** JSON-RPC"),
            ("docs/SampleLibrary.md", $"**{toolCount} tools total**"),
            ("docs/UserGuide.md", $"full {toolCount}-tool reference"),
            ("docs/UserGuide-de.md", $"Liste der {toolCount} Werkzeuge")
        };

        foreach (var (relPath, expected) in checks)
        {
            var text = File.ReadAllText(Path.Combine(RepoRoot, relPath));
            text.Should().Contain(expected, $"{relPath} must stay synchronized with McpServer.GetRegisteredToolCount() ({toolCount})");
        }
    }

    [Fact]
    public void McpServerWindow_DoesNotHardcodeToolCount()
    {
        var hardcoded = new Regex(@"\b\d+\s+(tools|Werkzeuge)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        foreach (var relPath in new[] { "McpServerWindow.xaml", "McpServerWindow.xaml.cs" })
        {
            var text = File.ReadAllText(Path.Combine(RepoRoot, relPath));
            hardcoded.IsMatch(text).Should().BeFalse(
                $"{relPath} must render the live tool count via McpServer.GetRegisteredToolCount() and .resx instead of hardcoding a number");
        }
    }

    [Fact]
    public void VersionInDirectoryBuildProps_MatchesAppManifest()
    {
        var props = XDocument.Load(Path.Combine(RepoRoot, "Directory.Build.props"));
        var version = props.Descendants("Version").Select(e => e.Value.Trim()).FirstOrDefault(v => v.Length > 0);
        version.Should().NotBeNullOrWhiteSpace();

        var manifest = XDocument.Load(Path.Combine(RepoRoot, "app.manifest"));
        var manifestVersion = manifest.Descendants()
            .FirstOrDefault(e => e.Name.LocalName == "assemblyIdentity")
            ?.Attribute("version")?.Value;

        manifestVersion.Should().Be($"{version}.0",
            "app.manifest assemblyIdentity version must stay synchronized with Directory.Build.props <Version>");
    }

    [Fact]
    public void EnglishPolicyDocsAndMusicSkills_ContainNoGermanUmlauts()
    {
        var umlaut = new Regex(@"[äöüÄÖÜß]", RegexOptions.Compiled);
        var files = Directory.GetFiles(Path.Combine(RepoRoot, "skills", "music"), "*.md")
            .Append(Path.Combine(RepoRoot, "docs", "Vst3ThreadVerification.md"))
            .ToArray();

        files.Should().NotBeEmpty();

        var violations = files
            .Where(f => umlaut.IsMatch(File.ReadAllText(f)))
            .Select(f => Path.GetRelativePath(RepoRoot, f))
            .ToList();

        violations.Should().BeEmpty(
            "CONTRIBUTING.md requires English for primary docs and skills/music/*.md");
    }
}
