using System;
using System.IO;
using System.Linq;
using WaveBenchPro;
using Xunit;

namespace WaveBenchProTests;

public sealed class SampleFactoryMatcherTests
{
    [Fact]
    public void RankCandidatesAppliesExactScoringAndDisqualifiers()
    {
        var slot = new StyleSlotBlueprint
        {
            Role = "pad",
            Label = "Warme Fläche",
            RenderProfile = new StyleRenderProfile { Mode = "unique_chords", BaseMidi = 48, ChordTypes = ["maj", "min", "dim"] },
            MatchRules = new StyleMatchRules
            {
                Types = ["Pad"],
                PreferredSynths = ["Jun-6 V", "Jup-8 V4"],
                BoostKeywords = ["80s", "warm", "pwm"],
                BlockKeywords = ["glitch", "chord mode"]
            }
        };

        var catalog = new[]
        {
            // Type(+40) + #1 Synth(+35) + 80s(+10) + warm(+10) + pwm(+10) = 105
            new CatalogPresetRecord { Id = "p1", Instrument = "Jun-6 V", PresetName = "80s PWM Pad", Type = "Pad", Genres = "Warm", RecommendedMode = "unique_chords", ReadyToRender = true },
            // Type(+40) + #2 Synth(+30) + warm(+10) = 80
            new CatalogPresetRecord { Id = "p2", Instrument = "Jup-8 V4", PresetName = "Warm Lush", Type = "Pad", RecommendedMode = "unique_chords", ReadyToRender = true },
            // Blocked by "chord mode" in comment
            new CatalogPresetRecord { Id = "p3", Instrument = "Jun-6 V", PresetName = "80s Pad", Type = "Pad", Comment = "uses chord mode", RecommendedMode = "unique_chords", ReadyToRender = true },
            // Blocked because mono/single_notes in unique_chords slot
            new CatalogPresetRecord { Id = "p4", Instrument = "Jun-6 V", PresetName = "Warm Bass", Type = "Pad", RecommendedMode = "single_notes", ReadyToRender = true },
            // Blocked by recommended_mode = skip
            new CatalogPresetRecord { Id = "p5", Instrument = "Jun-6 V", PresetName = "Warm Drum", Type = "Drums", RecommendedMode = "skip", ReadyToRender = true },
            // Blocked by block_keyword in preset name
            new CatalogPresetRecord { Id = "p6", Instrument = "Jun-6 V", PresetName = "Glitch Warm Pad", Type = "Pad", RecommendedMode = "unique_chords", ReadyToRender = true }
        };

        var ranked = SampleFactoryMatcher.RankCandidates(slot, catalog);
        Assert.Equal(2, ranked.Count);
        Assert.Equal("p1", ranked[0].PresetId);
        Assert.Equal(105, ranked[0].Score);
        Assert.Equal("p2", ranked[1].PresetId);
        Assert.Equal(80, ranked[1].Score);
    }

    [Fact]
    public void BuildOrUpdateManifestFlagsNewSuggestionWithoutOverwritingLockedSlot()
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
                    RenderProfile = new StyleRenderProfile { Mode = "unique_chords", BaseMidi = 48 },
                    MatchRules = new StyleMatchRules { Types = ["Pad"], PreferredSynths = ["Jun-6 V"], BoostKeywords = ["80s", "warm"] }
                }
            ]
        };

        var initial = new[]
        {
            new CatalogPresetRecord { Id = "old", Instrument = "DX7 V", PresetName = "Warm Pad", Type = "Pad", RecommendedMode = "unique_chords", ReadyToRender = true }
        };
        var manifest = SampleFactoryMatcher.BuildOrUpdateManifest(bp, initial);
        manifest.Slots[0].UserLocked = true;

        var expanded = new[]
        {
            initial[0],
            new CatalogPresetRecord { Id = "new_best", Instrument = "Jun-6 V", PresetName = "80s Warm Pad", Type = "Pad", RecommendedMode = "unique_chords", ReadyToRender = true }
        };
        var updated = SampleFactoryMatcher.BuildOrUpdateManifest(bp, expanded, manifest);
        Assert.Equal("old", updated.Slots[0].Selected!.PresetId);
        Assert.True(updated.Slots[0].HasBetterSuggestion);
        Assert.Equal("new_best", updated.Slots[0].Suggested!.PresetId);
    }

    [Fact]
    public void PoolRelativeDirAndRenderJobsSupportReuseOctavesAndChordTypes()
    {
        var padProfile = new StyleRenderProfile { Mode = "unique_chords", BaseMidi = 48, ChordTypes = ["maj", "min", "dim"] };
        var dirA = SampleFactoryWorkspace.BuildPoolRelativeDir("Jun-6 V", "80s PWM Pad", padProfile);
        var dirB = SampleFactoryWorkspace.BuildPoolRelativeDir("Jun-6 V", "80s PWM Pad", padProfile);
        Assert.Equal(dirA, dirB);
        Assert.Equal(Path.Combine("Jun-6 V", "80s PWM Pad", "unique_chords_C3"), dirA);
        Assert.Equal(36, SampleFactoryWorkspace.BuildExpectedRenderJobs(padProfile).Count);

        var epProfile = new StyleRenderProfile { Mode = "unique_chords", BaseMidi = 60, ChordTypes = ["maj", "min", "dim", "maj7", "min7"] };
        Assert.Equal(60, SampleFactoryWorkspace.BuildExpectedRenderJobs(epProfile).Count);

        var bassProfile = new StyleRenderProfile { Mode = "single_notes", BaseMidi = 36, Octaves = 2 };
        var bassJobs = SampleFactoryWorkspace.BuildExpectedRenderJobs(bassProfile);
        Assert.Equal(24, bassJobs.Count);
        Assert.Equal("C2", bassJobs[0].Key);
        Assert.Equal("B3", bassJobs[^1].Key);
    }
}
