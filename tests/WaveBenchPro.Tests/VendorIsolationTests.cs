using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using FluentAssertions;
using Xunit;

namespace WaveBenchPro.Tests;

public sealed class VendorIsolationTests
{
    private static string RepoRoot =>
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    [Fact]
    public void CoreDirectories_ContainNoHardcodedVendorNames()
    {
        var vendorNames = new Regex(@"\b(arturia|wavestation|dexed|halion|cmi|emulator)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        var coreDirs = new[] { "Audio", "Vst", "Project" };

        var violations = coreDirs
            .SelectMany(d => Directory.GetFiles(Path.Combine(RepoRoot, d), "*.cs", SearchOption.AllDirectories))
            .SelectMany(f => File.ReadAllLines(f)
                .Select((line, idx) => new { File = Path.GetRelativePath(RepoRoot, f), Line = idx + 1, Text = line })
                .Where(x => vendorNames.IsMatch(x.Text)))
            .ToList();

        violations.Should().BeEmpty(
            "vendor-specific logic and plugin names belong under Vendors/ adapters, not in Audio/, Vst/, or Project/");
    }

    [Fact]
    public void VendorAdapters_ExistUnderVendorsDirectory()
    {
        File.Exists(Path.Combine(RepoRoot, "Vendors", "VendorRegistry.cs")).Should().BeTrue();
        File.Exists(Path.Combine(RepoRoot, "Vendors", "Arturia", "ArturiaDrumAdapter.cs")).Should().BeTrue();
        File.Exists(Path.Combine(RepoRoot, "Vendors", "Arturia", "ArturiaCatalogProvider.cs")).Should().BeTrue();
        File.Exists(Path.Combine(RepoRoot, "Vendors", "Arturia", "ArturiaCsvPresetCatalogProvider.cs")).Should().BeTrue();
    }
}
