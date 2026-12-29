using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using FluentAssertions;
using Xunit;

namespace WaveBenchPro.Tests;

[Collection("SampleFactoryEnv")]
public sealed class SampleFactoryCatalogScannerTests : IDisposable
{
    private readonly string tempDir;
    private readonly string? previousEnv;

    public SampleFactoryCatalogScannerTests()
    {
        tempDir = Path.Combine(Path.GetTempPath(), $"wb-catalog-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        previousEnv = Environment.GetEnvironmentVariable("WAVEBENCH_SAMPLE_FACTORY_DIR");
        Environment.SetEnvironmentVariable("WAVEBENCH_SAMPLE_FACTORY_DIR", tempDir);
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("WAVEBENCH_SAMPLE_FACTORY_DIR", previousEnv);
        try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    [Fact]
    public void ParseCharField_ExtractsKeyValuePairsAndNormalizesPipes()
    {
        var parsed = SampleFactoryCatalogScanner.ParseCharField("Styles, Classic|Warm; Genres, Synthpop|80s; Invalid");
        parsed.Should().ContainKey("Styles").WhoseValue.Should().Be("Classic, Warm");
        parsed.Should().ContainKey("Genres").WhoseValue.Should().Be("Synthpop, 80s");
        parsed.Should().HaveCount(2);
    }

    [Theory]
    [InlineData("Jun-6 V", "Drums", "", "skip")]
    [InlineData("Jun-6 V", "Sound Effects", "", "skip")]
    [InlineData("Mini V4", "Pad", "", "single_notes")]
    [InlineData("Jun-6 V", "Bass", "", "single_notes")]
    [InlineData("Jun-6 V", "Pad", "Uses Chord Mode", "single_notes")]
    [InlineData("Jun-6 V", "Pad", "Warm classic pad", "unique_chords")]
    public void RecommendMode_MatchesCatalogRules(string instrument, string type, string comment, string expected)
    {
        SampleFactoryCatalogScanner.RecommendMode(instrument, type, comment).Should().Be(expected);
    }

    [Fact]
    public void ScanVst3Files_FindsFileAndBundleLeavesWithoutRecursingIntoBundles()
    {
        var vstRoot = Path.Combine(tempDir, "VST3");
        var bundleDir = Path.Combine(vstRoot, "Vendor", "MySynth.vst3");
        Directory.CreateDirectory(Path.Combine(bundleDir, "Contents", "x86_64-win"));
        File.WriteAllText(Path.Combine(bundleDir, "Contents", "x86_64-win", "Nested.vst3"), "ignored");
        var singleFile = Path.Combine(vstRoot, "SingleFX.vst3");
        File.WriteAllText(singleFile, "dll");

        var found = SampleFactoryCatalogScanner.ScanVst3Files(vstRoot);
        found.Should().ContainKey("MySynth");
        found.Should().ContainKey("SingleFX");
        found.Should().NotContainKey("Nested");
    }

    [Fact]
    public async Task RunDeltaScanAsync_IndexesStandardVstPresetsAndCachesUnchangedScan()
    {
        var vstRoot = Path.Combine(tempDir, "VST3");
        var presetRoot = Path.Combine(tempDir, "Presets");
        var synthBundle = Path.Combine(vstRoot, "Jun-6 V.vst3");
        Directory.CreateDirectory(synthBundle);
        var presetDir = Path.Combine(presetRoot, "Jun-6 V", "Factory");
        Directory.CreateDirectory(presetDir);
        File.WriteAllBytes(Path.Combine(presetDir, "Warm Pad.vstpreset"), new byte[] { 1, 2, 3 });

        var snapshotPath = SampleFactoryWorkspace.CatalogSnapshotPath;
        var first = await SampleFactoryCatalogScanner.RunDeltaScanAsync(
            snapshotPath,
            force: false,
            vst3Root: vstRoot,
            arturiaDbPath: Path.Combine(tempDir, "missing.db3"),
            arturiaPresetsRoot: Path.Combine(tempDir, "missing_arturia"),
            standardRoots: [presetRoot]);

        first.Changed.Should().BeTrue();
        first.TotalPresets.Should().Be(1);
        first.ReadyPresets.Should().Be(1);
        File.Exists(snapshotPath).Should().BeTrue();

        var loaded = SampleFactoryWorkspace.LoadCatalogSnapshot();
        loaded.Should().ContainSingle();
        loaded[0].Instrument.Should().Be("Jun-6 V");
        loaded[0].PresetName.Should().Be("Warm Pad");
        loaded[0].Bank.Should().Be("Factory");
        loaded[0].Source.Should().Be("vstpreset");

        var second = await SampleFactoryCatalogScanner.RunDeltaScanAsync(
            snapshotPath,
            force: false,
            vst3Root: vstRoot,
            arturiaDbPath: Path.Combine(tempDir, "missing.db3"),
            arturiaPresetsRoot: Path.Combine(tempDir, "missing_arturia"),
            standardRoots: [presetRoot]);

        second.Changed.Should().BeFalse();
        second.TotalPresets.Should().Be(1);
    }

    [Fact]
    public void ComputeFingerprint_ChangesWhenVst3MtimeChanges()
    {
        var map1 = new Dictionary<string, SampleFactoryCatalogScanner.Vst3Entry>(StringComparer.OrdinalIgnoreCase)
        {
            ["Synth"] = new("Synth", @"C:\VST3\Synth.vst3", 100.0)
        };
        var map2 = new Dictionary<string, SampleFactoryCatalogScanner.Vst3Entry>(StringComparer.OrdinalIgnoreCase)
        {
            ["Synth"] = new("Synth", @"C:\VST3\Synth.vst3", 200.0)
        };

        var fp1 = SampleFactoryCatalogScanner.ComputeFingerprint(map1, 1.0, Array.Empty<string>());
        var fp2 = SampleFactoryCatalogScanner.ComputeFingerprint(map2, 1.0, Array.Empty<string>());
        fp1.Should().NotBe(fp2);
    }
}
