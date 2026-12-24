using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using WaveBench.Mcp;
using WaveBenchPro.Mcp;
using Xunit;

namespace WaveBenchPro.Tests;

public sealed class PresetCatalogTests : IDisposable
{
    private readonly string _tempDir;

    public PresetCatalogTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "wb_preset_catalog_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { }
    }

    [Fact]
    public void SyncFromFolders_DiscoversNewPresetsAndPreservesExistingMetadata()
    {
        var schlagerDir = Path.Combine(_tempDir, "Schlager");
        var drumsDir = Path.Combine(schlagerDir, "Drums");
        var bassDir = Path.Combine(schlagerDir, "Bass");
        Directory.CreateDirectory(drumsDir);
        Directory.CreateDirectory(bassDir);

        File.WriteAllBytes(Path.Combine(drumsDir, "Discofox_Kit_01.vstpreset"), [1, 2, 3]);
        File.WriteAllBytes(Path.Combine(bassDir, "Octave_Saw_Bass.vstpreset"), [4, 5, 6]);

        var catalogPath = Path.Combine(schlagerDir, "preset_catalog.json");
        var initial = new CuratedPresetCatalog("1.0",
        [
            new CuratedPresetEntry(
                Id: "drums_discofox_01",
                Name: "Discofox Kit 01",
                Category: "drums",
                PluginName: "MT Power DrumKit",
                VstPresetPath: "Schlager/Drums/Discofox_Kit_01.vstpreset",
                Character: "druckvoller 4/4 Schlager-Beat, klare Snare",
                NoteMap: new Dictionary<string, int>
                {
                    ["kick"] = 36,
                    ["snare"] = 38,
                    ["clap"] = 39,
                    ["hihat_closed"] = 42,
                    ["hihat_open"] = 46,
                    ["crash"] = 49
                })
        ]);
        PresetCatalogStore.Save(initial, catalogPath);

        var synced = PresetCatalogStore.SyncFromFolders(schlagerDir, catalogPath);

        Assert.Equal(2, synced.Presets.Count);
        var drums = PresetCatalogStore.FindById(synced, "drums_discofox_01");
        Assert.NotNull(drums);
        Assert.Equal("MT Power DrumKit", drums!.PluginName);
        Assert.Equal("druckvoller 4/4 Schlager-Beat, klare Snare", drums.Character);
        Assert.NotNull(drums.NoteMap);
        Assert.Equal(36, drums.NoteMap!["kick"]);
        Assert.Equal(49, drums.NoteMap["crash"]);

        var bass = Assert.Single(PresetCatalogStore.FilterByCategory(synced, "bass"));
        Assert.Equal("Schlager/Bass/Octave_Saw_Bass.vstpreset", bass.VstPresetPath);
        Assert.Equal("Octave Saw Bass", bass.Name);
    }

    [Fact]
    public void BuildJobsFromCatalog_RoutesPresetsToCategorySpecificPatterns()
    {
        var catalog = new CuratedPresetCatalog("1.0",
        [
            new CuratedPresetEntry("drums_01", "Discofox Kit", "drums", "DrumPlugin", "Schlager/Drums/Kit.vstpreset"),
            new CuratedPresetEntry("bass_01", "Octave Bass", "bass", "Vital", "Schlager/Bass/Octave.vstpreset")
        ]);

        var jobs = SampleFactory.BuildJobsFromCatalog(
            catalog,
            new SampleFactoryBatchRequest(Buckets: ["Drums", "Bass"], Bpm: 124.0),
            presetsBaseDirectory: _tempDir);

        Assert.Equal(2, jobs.Count);
        Assert.Equal("Drums", jobs[0].Bucket);
        Assert.Equal(SampleRoleMatrix.GetSpec("Drums").DefaultPattern, jobs[0].Pattern);
        Assert.Equal("Bass", jobs[1].Bucket);
        Assert.Equal(SampleRoleMatrix.GetSpec("Bass").DefaultPattern, jobs[1].Pattern);
    }

    [Fact]
    public async Task ListCuratedPresets_ViaMcp_ReturnsDrumsWithNoteMap()
    {
        var schlagerDir = Path.Combine(_tempDir, "Schlager");
        var catalogPath = Path.Combine(schlagerDir, "preset_catalog.json");
        PresetCatalogStore.Save(new CuratedPresetCatalog("1.0",
        [
            new CuratedPresetEntry(
                Id: "drums_discofox_01",
                Name: "Discofox Kit 01",
                Category: "drums",
                PluginName: "MT Power DrumKit",
                VstPresetPath: "Schlager/Drums/Discofox_Kit_01.vstpreset",
                Character: "druckvoller 4/4 Schlager-Beat",
                NoteMap: new Dictionary<string, int> { ["kick"] = 36, ["snare"] = 38 }),
            new CuratedPresetEntry(
                Id: "bass_octave_saw",
                Name: "80s Octave Saw Bass",
                Category: "bass",
                PluginName: "Vital",
                VstPresetPath: "Schlager/Bass/Octave_Saw_Bass.vstpreset",
                Character: "kurz, druckvoll")
        ]), catalogPath);

        using var server = new McpServer();
        var request = new JsonRpcRequest
        {
            Id = "1",
            Method = "tools/call",
            Params = JsonSerializer.SerializeToElement(new
            {
                name = "list_curated_presets",
                arguments = new { category = "drums", catalog_path = catalogPath }
            })
        };

        var response = await server.HandleRequest(request);
        var wire = JsonDocument.Parse(JsonSerializer.Serialize(response, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
        var text = wire.RootElement.GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString()!;
        using var payload = JsonDocument.Parse(text);

        Assert.Equal(1, payload.RootElement.GetProperty("total").GetInt32());
        var preset = payload.RootElement.GetProperty("presets")[0];
        Assert.Equal("drums_discofox_01", preset.GetProperty("id").GetString());
        Assert.Equal(36, preset.GetProperty("note_map").GetProperty("kick").GetInt32());
        Assert.Equal(38, preset.GetProperty("note_map").GetProperty("snare").GetInt32());
    }

    [Fact]
    public void BuildChordAllKeysJobs_Produces24MajorAndMinorChords()
    {
        var jobs = SampleFactory.BuildChordAllKeysJobs("Jup-8 V4", "cls-1", "Pad", 120.0, bars: 1, programName: "WarmPad");

        Assert.Equal(24, jobs.Count);
        Assert.Contains(jobs, j => j.Key == "C" && j.Notes!.Count == 3 && j.Notes[1].Pitch - j.Notes[0].Pitch == 4);
        Assert.Contains(jobs, j => j.Key == "Cm" && j.Notes!.Count == 3 && j.Notes[1].Pitch - j.Notes[0].Pitch == 3);
        Assert.Equal(24, jobs.Select(j => j.OutputFileName).Distinct().Count());
    }

    [Fact]
    public void BuildOneShotAllNotesJobs_ProducesChromaticOneShotsWithDistinctNames()
    {
        var jobs = SampleFactory.BuildOneShotAllNotesJobs("Jup-8 V4", "cls-1", "Bass", 120.0, programName: "SubBass", startMidi: 36, endMidi: 47);

        Assert.Equal(12, jobs.Count);
        Assert.Equal("C2", jobs[0].Key);
        Assert.Equal("B2", jobs[11].Key);
        Assert.All(jobs, j => Assert.Single(j.Notes!));
        Assert.Equal(12, jobs.Select(j => j.OutputFileName).Distinct().Count());
    }
}
