using System;
using System.IO;
using System.Linq;
using WaveBenchPro;
using Xunit;

namespace WaveBenchProTests;

public sealed class VstPresetCatalogTests
{
    private const string SampleCsv = """
        Instrument;Preset_Name;Type;Subtype;Styles;Genres;Characteristics;Bank;Recommended_Mode;Ready_To_Render;Comment;VST3_Path;Local_Preset_Path
        Jun-6 V;Warm Pad;Pad;Analog Pad;"Warm, Airy";"80s, Pop, Synthwave";Analog;Factory;unique_chords;True;"Great for ""retro"" pop";C:\VST3\Jun-6 V.vst3;C:\Presets\Jun-6 V\Warm Pad
        Acid V;Acid Bass;Bass;Bass Line;Acid;"Techno, Electro";Distorted;Factory;single_notes;True;Monophonic bassline;C:\VST3\Acid V.vst3;C:\Presets\Acid V\Acid Bass
        Jun-6 V;Kick Drum;Drums;Kick;Punchy;Techno;Dry;Factory;skip;True;Skip drums;C:\VST3\Jun-6 V.vst3;C:\Presets\Jun-6 V\Kick Drum
        """;

    [Fact]
    public void ArturiaCsvParserHandlesQuotesAndRecommendedModes()
    {
        using var reader = new StringReader(SampleCsv);
        var items = ArturiaCsvPresetCatalogProvider.ParseCsv(reader);

        Assert.Equal(3, items.Count);
        Assert.Equal("Jun-6 V", items[0].Instrument);
        Assert.Equal("Warm Pad", items[0].PresetName);
        Assert.Contains("80s", items[0].Genres);
        Assert.Contains("Pop", items[0].Genres);
        Assert.Equal(VstPresetRenderMode.UniqueChords, items[0].RecommendedMode);
        Assert.Contains("\"retro\"", items[0].Comment);
        Assert.True(items[0].IsRawStatePreset);

        Assert.Equal(VstPresetRenderMode.SingleNotes, items[1].RecommendedMode);
        Assert.Equal(VstPresetRenderMode.Skip, items[2].RecommendedMode);
    }

    [Fact]
    public void CatalogFilterMatchesGenreTypeSearchAndExcludesSkipByDefault()
    {
        using var reader = new StringReader(SampleCsv);
        var items = ArturiaCsvPresetCatalogProvider.ParseCsv(reader);

        var allDefault = VstPresetCatalog.Filter(items, new VstPresetCatalogFilter());
        Assert.Equal(2, allDefault.Count);

        var schlager = VstPresetCatalog.Filter(items, new VstPresetCatalogFilter(Genres: ["80s", "Pop"]));
        Assert.Single(schlager);
        Assert.Equal("Warm Pad", schlager[0].PresetName);

        var acid = VstPresetCatalog.Filter(items, new VstPresetCatalogFilter(SearchText: "bassline"));
        Assert.Single(acid);
        Assert.Equal("Acid Bass", acid[0].PresetName);

        var withSkip = VstPresetCatalog.Filter(items, new VstPresetCatalogFilter(IncludeSkipRecommended: true));
        Assert.Equal(3, withSkip.Count);
    }

    [Fact]
    public void BuildRenderItemsMatchesPythonScriptCountsAndCleanPaths()
    {
        using var reader = new StringReader(SampleCsv);
        var items = ArturiaCsvPresetCatalogProvider.ParseCsv(reader);

        var autoItems = VstPresetCatalog.BuildRenderItems(items, new VstCatalogRenderOptions(
            Mode: VstPresetRenderMode.Auto,
            MaxPresets: 0,
            BaseMidi: 48));

        // Warm Pad -> 36 unique chords, Acid Bass -> 12 single notes, Kick Drum -> skipped = 48 total.
        Assert.Equal(48, autoItems.Count);
        Assert.Contains(autoItems, x => x.RelativeWavPath == Path.Combine("Jun-6 V", "Warm Pad", "Warm Pad_C_maj.wav"));
        Assert.Contains(autoItems, x => x.RelativeWavPath == Path.Combine("Acid V", "Acid Bass", "Acid Bass_C.wav"));

        var scaleItems = VstPresetCatalog.BuildRenderItems([items[0]], new VstCatalogRenderOptions(
            Mode: VstPresetRenderMode.Scales,
            MaxPresets: 1));
        Assert.Equal(168, scaleItems.Count);
    }

    [Fact]
    public void BuildSampleFileNameStripsDuplicateInstrumentPrefix()
    {
        var name = SampleFactory.BuildSampleFileName("Jun-6 V", "Jun-6_V_homebass", null, "Bass", "C", 120, "Chord");
        Assert.Equal("Jun-6_V_homebass_Bass_C_120bpm_Chord.wav", name);
    }

    [Fact]
    public void PostProcessTrimsPreRollNormalizesAndFadesOut()
    {
        int sr = 44100;
        var raw = new float[sr * 2]; // 1 second stereo
        // 0.05s pre-roll silence, then 0.5 amplitude signal
        int startFrame = (int)(0.05 * sr);
        for (int f = startFrame; f < sr; f++)
        {
            raw[f * 2] = 0.5f;
            raw[f * 2 + 1] = -0.5f;
        }

        var (processed, peak) = VstPresetCatalog.PostProcessRenderedAudio(raw, sr, startPadSeconds: 0.05, normalizeDb: -1.0, fadeOutMs: 25.0);
        Assert.NotNull(processed);
        Assert.InRange(peak, 0.49f, 0.51f);
        // Trimmed ~0.048s (0.05 - 0.002 safety margin)
        int expectedFrames = sr - (int)Math.Round(0.048 * sr);
        Assert.Equal(expectedFrames, processed!.Length / 2);
        // Final sample faded to 0
        Assert.Equal(0f, processed[^1]);
        // Peak normalized to ~ -1 dBFS (~0.891)
        float maxOut = processed.Max(MathF.Abs);
        Assert.InRange(maxOut, 0.88f, 0.90f);

        var (silent, _) = VstPresetCatalog.PostProcessRenderedAudio(new float[2048], sr, 0.05, -1.0, 25.0);
        Assert.Null(silent);
    }

    [Fact]
    public void SelectBalancedByTypePicksFromEveryCategoryInsteadOfOnlyBass()
    {
        var items = new[]
        {
            new VstPresetCatalogItem("arturia-csv", "DX7 V", "Bass 1", "Bass", "", [], ["80s"], [], "Factory", VstPresetRenderMode.SingleNotes, true, "", "a", "b", true),
            new VstPresetCatalogItem("arturia-csv", "DX7 V", "Bass 2", "Bass", "", [], ["80s"], [], "Factory", VstPresetRenderMode.SingleNotes, true, "", "a", "c", true),
            new VstPresetCatalogItem("arturia-csv", "DX7 V", "Bass 3", "Bass", "", [], ["80s"], [], "Factory", VstPresetRenderMode.SingleNotes, true, "", "a", "d", true),
            new VstPresetCatalogItem("arturia-csv", "DX7 V", "Keys 1", "Keys", "", [], ["80s"], [], "Factory", VstPresetRenderMode.UniqueChords, true, "", "a", "e", true),
            new VstPresetCatalogItem("arturia-csv", "DX7 V", "Pad 1", "Pad", "", [], ["80s"], [], "Factory", VstPresetRenderMode.UniqueChords, true, "", "a", "f", true),
            new VstPresetCatalogItem("arturia-csv", "DX7 V", "Brass 1", "Brass & Winds", "", [], ["80s"], [], "Factory", VstPresetRenderMode.UniqueChords, true, "", "a", "g", true)
        };

        var balanced = VstPresetCatalog.SelectBalancedByType(items, maxPerType: 1);
        Assert.Equal(4, balanced.Count);
        Assert.Equal(1, balanced.Count(x => x.Type == "Bass"));
        Assert.Equal(1, balanced.Count(x => x.Type == "Keys"));
        Assert.Equal(1, balanced.Count(x => x.Type == "Pad"));
        Assert.Equal(1, balanced.Count(x => x.Type == "Brass & Winds"));
    }
}
