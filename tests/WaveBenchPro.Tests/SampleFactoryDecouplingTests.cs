using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using FluentAssertions;
using Xunit;

namespace WaveBenchPro.Tests;

public sealed class SampleFactoryDecouplingTests
{
    private static string RepoRoot =>
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    [Fact]
    public void AudioSampleFactoryFiles_HaveNoWpfOrUiLayerDependencies()
    {
        var audioDir = Path.Combine(RepoRoot, "Audio");
        var files = Directory.GetFiles(audioDir, "*.cs", SearchOption.TopDirectoryOnly)
            .Where(f =>
            {
                var name = Path.GetFileName(f);
                return name.StartsWith("SampleFactory", StringComparison.OrdinalIgnoreCase)
                       || name.Equals("SampleRoleMatrix.cs", StringComparison.OrdinalIgnoreCase)
                       || name.Equals("StyleMixDsp.cs", StringComparison.OrdinalIgnoreCase);
            })
            .ToList();

        files.Should().NotBeEmpty();

        var forbidden = new Regex(
            @"\b(System\.Windows|MessageBox|Dispatcher|Window\b|UserControl|UiLocalization|AppDialog)\b",
            RegexOptions.Compiled);

        var violations = files
            .SelectMany(f => File.ReadAllLines(f)
                .Select((line, idx) => new { File = Path.GetRelativePath(RepoRoot, f), Line = idx + 1, Text = line })
                .Where(x => !x.Text.TrimStart().StartsWith("//", StringComparison.Ordinal)
                         && forbidden.IsMatch(x.Text)))
            .ToList();

        violations.Should().BeEmpty(
            "Audio/SampleFactory*.cs, SampleRoleMatrix.cs, and StyleMixDsp.cs must stay decoupled from WPF/UI layers");
    }

    [Fact]
    public void StyleMixDsp_ApplyRoleMixAndMaster_IsDeterministicWithSeededInput()
    {
        const int sampleRate = 44100;
        const int frames = sampleRate; // 1 second stereo
        var rng = new Random(42);
        var inputA = new float[frames * 2];
        for (var i = 0; i < inputA.Length; i++)
            inputA[i] = (float)(Math.Sin(2.0 * Math.PI * 110.0 * (i / 2) / sampleRate) * 0.4 + (rng.NextDouble() - 0.5) * 0.05);
        var inputB = (float[])inputA.Clone();

        var roleDefaults = new StyleRoleMixDefaults
        {
            GainDb = -3.0,
            HpfHz = 60.0,
            SidechainDuckDb = 4.0,
            SidechainReleaseMs = 150.0,
            DelaySync = "1/8",
            DelayMix = 0.15,
            ReverbMix = 0.12
        };

        StyleMixDsp.ApplyRoleMixDsp(inputA, sampleRate, 130.0, roleDefaults);
        StyleMixDsp.ApplyRoleMixDsp(inputB, sampleRate, 130.0, roleDefaults);
        inputA.Should().Equal(inputB, "DSP processing must be deterministic for identical seeded inputs");

        var masterA = (float[])inputA.Clone();
        var (lufsBefore, lufsAfter, peakAfter) = StyleMixDsp.MasterToLufs(masterA, sampleRate, targetLufs: -13.0, ceilingDb: -1.0);
        peakAfter.Should().BeLessThanOrEqualTo(-0.99);
        double.IsFinite(lufsBefore).Should().BeTrue();
        double.IsFinite(lufsAfter).Should().BeTrue();
    }
}
