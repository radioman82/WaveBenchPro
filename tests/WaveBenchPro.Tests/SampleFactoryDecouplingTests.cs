using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using FluentAssertions;
using NAudio.Vst3;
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

    [Fact]
    public void CreateExternalPresetCandidate_ValidatesExtensionAndBuildsLockedSlotCandidate()
    {
        var tmpDir = Path.Combine(Path.GetTempPath(), $"wb-ext-preset-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmpDir);
        try
        {
            var instrument = new Vst3InstrumentDescriptor("TestSynth", "Vendor", @"C:\VST3\TestSynth.vst3",
                new Vst3ClassInfo("C1", "TestSynth", "Audio Module Class", "Instrument", "Vendor", "1.0.0", "VST 3.7"), "Instrument");
            var presetPath = Path.Combine(tmpDir, "MyEuroLead.vstpreset");
            File.WriteAllBytes(presetPath, [1, 2, 3, 4]);

            var candidate = SampleFactoryMatcher.CreateExternalPresetCandidate(instrument, presetPath, "lead");
            candidate.Source.Should().Be("external_file");
            candidate.PresetName.Should().Be("MyEuroLead");
            candidate.Instrument.Should().Be("TestSynth");
            candidate.LocalPresetPath.Should().Be(Path.GetFullPath(presetPath));
            candidate.PresetId.Should().StartWith("ext:");

            var badExt = Path.Combine(tmpDir, "wrong.txt");
            File.WriteAllText(badExt, "nope");
            Action badExtCall = () => SampleFactoryMatcher.CreateExternalPresetCandidate(instrument, badExt, "lead");
            badExtCall.Should().Throw<ArgumentException>();

            Action missingCall = () => SampleFactoryMatcher.CreateExternalPresetCandidate(instrument, Path.Combine(tmpDir, "missing.vstpreset"), "lead");
            missingCall.Should().Throw<FileNotFoundException>();
        }
        finally
        {
            Directory.Delete(tmpDir, recursive: true);
        }
    }

    [Fact]
    public void ApplySlotRegisterOverride_UpdatesEffectiveProfilePoolDirAndLocksSlot()
    {
        var bp = new StyleBlueprint
        {
            StyleId = "test_style",
            DisplayName = "Test",
            Slots =
            [
                new StyleSlotBlueprint
                {
                    Role = "pad",
                    Label = "Pad",
                    RenderProfile = new StyleRenderProfile { Mode = "unique_chords", BaseMidi = 48, HoldSec = 1.5, TotalSec = 2.5 }
                }
            ]
        };
        var manifest = new StyleManifest
        {
            StyleId = "test_style",
            Slots =
            [
                new StyleManifestSlot
                {
                    Role = "pad",
                    Label = "Pad",
                    Mode = "unique_chords",
                    Selected = new SlotCandidate { Instrument = "Jun-6 V", PresetName = "DrumKit" }
                }
            ]
        };

        SampleFactoryMatcher.ApplySlotRegisterOverride(bp, manifest, "pad", 24);

        var slot = manifest.Slots[0];
        slot.BaseMidiOverride.Should().Be(24);
        slot.UserLocked.Should().BeTrue();
        slot.PoolRelativeDir.Should().Contain("C1");
        SampleFactoryMatcher.FormatRegisterLabel(24).Should().Be("C1");
        SampleFactoryMatcher.ResolveEffectiveProfile(bp.Slots[0].RenderProfile, slot.BaseMidiOverride).BaseMidi.Should().Be(24);
        bp.Slots[0].RenderProfile.BaseMidi.Should().Be(48, "blueprint profile itself must remain immutable");
    }
}
