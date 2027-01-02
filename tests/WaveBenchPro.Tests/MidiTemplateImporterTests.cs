using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using NAudio.Vst3;
using WaveBench.Mcp;
using WaveBenchPro;
using Xunit;

namespace WaveBenchProTests;

public sealed class MidiTemplateImporterTests
{
    private static Vst3InstrumentDescriptor FakeVst(string name, string idSuffix) =>
        new(name, "TestVendor", $@"C:\fake\{name}.vst3",
            new Vst3ClassInfo($"00000000-0000-0000-0000-{idSuffix.PadLeft(12, '0')}", name, "Audio Module Class", "Instrument|Synth", "TestVendor", "1.0", "VST 3.7"),
            "Instrument|Synth");

    private static byte[] BuildMultiTrackMidi(double? bpm, params (string Name, int Channel, int Pitch)[] tracks)
    {
        var rawTracks = new List<byte[]>();

        // Track 0: optional tempo track
        using (var t0 = new MemoryStream())
        {
            if (bpm.HasValue)
            {
                int us = (int)Math.Round(60_000_000.0 / bpm.Value);
                t0.Write([0x00, 0xFF, 0x51, 0x03, (byte)((us >> 16) & 0xFF), (byte)((us >> 8) & 0xFF), (byte)(us & 0xFF)]);
            }
            t0.Write([0x00, 0xFF, 0x2F, 0x00]);
            rawTracks.Add(t0.ToArray());
        }

        foreach (var (name, ch, pitch) in tracks)
        {
            using var trk = new MemoryStream();
            var nameBytes = Encoding.UTF8.GetBytes(name);
            trk.Write([0x00, 0xFF, 0x03, (byte)nameBytes.Length]);
            trk.Write(nameBytes);
            trk.Write([0x00, (byte)(0x90 | (ch & 0x0F)), (byte)pitch, 0x64]);
            trk.Write([0x83, 0x60, (byte)(0x80 | (ch & 0x0F)), (byte)pitch, 0x00]); // 480 ticks = 1 beat
            trk.Write([0x00, 0xFF, 0x2F, 0x00]);
            rawTracks.Add(trk.ToArray());
        }

        using var ms = new MemoryStream();
        ms.Write("MThd"u8);
        ms.Write([0x00, 0x00, 0x00, 0x06, 0x00, 0x01, 0x00, (byte)rawTracks.Count, 0x01, 0xE0]); // SMF Type 1, 480 ppqn
        foreach (var trk in rawTracks)
        {
            ms.Write("MTrk"u8);
            ms.Write([
                (byte)((trk.Length >> 24) & 0xFF),
                (byte)((trk.Length >> 16) & 0xFF),
                (byte)((trk.Length >> 8) & 0xFF),
                (byte)(trk.Length & 0xFF)
            ]);
            ms.Write(trk);
        }
        return ms.ToArray();
    }

    private static MultitrackProject BuildFiveTrackTemplate(out AudioDocument oldBassClip)
    {
        var project = MultitrackProject.Restore(44100, 110.0, "SchlagerTemplate");

        var specs = new[]
        {
            ("Drums",  1.10,  0.00, new byte[] { 1, 2, 3 }, NativeEffectKind.Compressor),
            ("Bass",   0.95, -0.10, new byte[] { 4, 5, 6 }, NativeEffectKind.HighPass),
            ("Chords", 0.80,  0.20, new byte[] { 7, 8, 9 }, NativeEffectKind.Equalizer),
            ("Pad",    0.70, -0.35, new byte[] { 10, 11 },  NativeEffectKind.LowPass),
            ("Lead",   1.25,  0.15, new byte[] { 12, 13 },  NativeEffectKind.Limiter),
        };

        oldBassClip = AudioDocument.FromSamples(new float[] { 0.1f, 0.1f, 0.1f, 0.1f }, 2, 44100);
        oldBassClip.DisplayName = "OldBass.wav";

        for (int i = 0; i < specs.Length; i++)
        {
            var (name, gain, pan, preset, fxKind) = specs[i];
            var track = project.AddEmptyTrack();
            track.Name = name;
            track.Gain = gain;
            track.Pan = pan;
            track.Instrument = FakeVst($"{name}Vst", (i + 1).ToString());
            track.InstrumentState = preset;
            track.SetEffects(new[] { new TrackEffectSlot(Guid.NewGuid(), fxKind, new EffectSettings(), true) });
            if (name == "Bass")
            {
                track.InstrumentCustomNotes = "C2 D2";
                track.SetClip(oldBassClip, 44100);
            }
        }

        return project;
    }

    [Fact]
    public async Task ImportMidiIntoExistingTracks_PreservesVstiPresetsEffectsRoutingAndUpdatesBpmSynchronously()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"wb_tpl_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var midiPath = Path.Combine(tempDir, "song.mid");
        AudioDocument? oldBassClip = null;
        try
        {
            var midiBytes = BuildMultiTrackMidi(
                bpm: 128.0,
                ("  drums  ", 9, 36),
                ("BASS", 1, 36),
                ("Chords", 2, 60),
                ("Lead", 0, 72),
                ("ExtraUnmappedTrack", 3, 64));
            await File.WriteAllBytesAsync(midiPath, midiBytes);

            var project = BuildFiveTrackTemplate(out oldBassClip);
            var workspace = new ProjectWorkspace();
            workspace.SetProject(project);

            var plan = await MidiTemplateImporter.PrepareAsync(project, midiPath);
            plan.DetectedBpm.Should().BeApproximately(128.0, 0.05);
            plan.MatchedTracks.Should().HaveCount(4);
            plan.IgnoredMidiTracks.Should().Equal("ExtraUnmappedTrack");
            plan.UnmatchedProjectTracks.Should().Equal("Pad");

            workspace.ExecuteProject(new("import_midi_into_existing_tracks",
                Payload: new ProjectWorkspace.ImportMidiIntoExistingTracksPayload(plan)));

            // BPM updated, track count unchanged (no extra track created!)
            project.Bpm.Should().BeApproximately(128.0, 0.05);
            project.Tracks.Should().HaveCount(5);

            // Verify Drums, Bass, Chords, Lead kept VSTi, preset state, effects, gain, pan, and got synced clips at frame 0
            var bass = project.Tracks.Single(t => t.Name == "Bass");
            bass.Instrument!.Name.Should().Be("BassVst");
            bass.InstrumentState.Should().Equal(new byte[] { 4, 5, 6 });
            bass.Effects.Should().ContainSingle(e => e.Kind == NativeEffectKind.HighPass && e.Enabled);
            bass.Gain.Should().Be(0.95);
            bass.Pan.Should().Be(-0.10);
            bass.Clips.Should().ContainSingle();
            bass.Clips[0].StartFrame.Should().Be(0);
            bass.Clips[0].Source.Should().NotBeSameAs(oldBassClip);
            bass.InstrumentPattern.Should().Be(InstrumentPattern.CustomNotes);
            bass.InstrumentBpm.Should().BeApproximately(128.0, 0.05);

            // Pad was unmatched and stays untouched (no clips)
            var pad = project.Tracks.Single(t => t.Name == "Pad");
            pad.Instrument!.Name.Should().Be("PadVst");
            pad.Clips.Should().BeEmpty();

            // Synchronized mixdown produces valid non-silent audio
            var mix = project.RenderMixdown();
            mix.Length.Should().BeGreaterThan(44100);
            mix.Max(MathF.Abs).Should().BeGreaterThan(0.1f);

            // Undo cleanly reverts BPM and old Bass clip
            workspace.Undo();
            workspace.Project.Bpm.Should().BeApproximately(110.0, 0.05);
            workspace.Project.Tracks.Single(t => t.Name == "Bass").Clips[0].Source.Should().BeSameAs(oldBassClip);
        }
        finally
        {
            oldBassClip?.Dispose();
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public async Task McpApplyMidiToTemplate_LoadsTemplateNeverOverwritesSavesNewProjectAndKeepsItOpen()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"wb_mcp_tpl_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var templatePath = Path.Combine(tempDir, "SchlagerTemplate.wbproj");
        var midiPath = Path.Combine(tempDir, "hit.mid");
        var outputPath = Path.Combine(tempDir, "NewHitSong.wbproj");
        AudioDocument? oldBassClip = null;
        try
        {
            var templateProject = BuildFiveTrackTemplate(out oldBassClip);
            await ProjectStorage.SaveAsync(templatePath, templateProject, ProjectSaveMode.Reference, CancellationToken.None);
            var originalTemplateBytes = await File.ReadAllBytesAsync(templatePath);

            await File.WriteAllBytesAsync(midiPath, BuildMultiTrackMidi(
                bpm: 132.0,
                ("Drums", 9, 36),
                ("Bass", 1, 40),
                ("Lead", 0, 76),
                ("IgnoredTrack", 4, 60)));

            using var server = new McpServer();

            // Reject overwriting the template itself
            var overwriteResp = await server.HandleRequest(new JsonRpcRequest
            {
                Id = 1,
                Method = "tools/call",
                Params = JsonSerializer.SerializeToElement(new
                {
                    name = "apply_midi_to_template",
                    arguments = new
                    {
                        template_project_path = templatePath,
                        midi_path = midiPath,
                        output_project_path = templatePath
                    }
                })
            });
            JsonSerializer.Serialize(overwriteResp.Result).Should().Contain("isError");

            // Apply MIDI to template -> save to new output_project_path
            var applyResp = await server.HandleRequest(new JsonRpcRequest
            {
                Id = 2,
                Method = "tools/call",
                Params = JsonSerializer.SerializeToElement(new
                {
                    name = "apply_midi_to_template",
                    arguments = new
                    {
                        template_project_path = templatePath,
                        midi_path = midiPath,
                        output_project_path = outputPath
                    }
                })
            });
            var applyJson = JsonSerializer.Serialize(applyResp.Result);
            applyJson.Should().NotContain("\"isError\":true");
            applyJson.Should().Contain("NewHitSong");
            applyJson.Should().Contain("IgnoredTrack");

            // 1. Original template file must be 100% untouched
            (await File.ReadAllBytesAsync(templatePath)).Should().Equal(originalTemplateBytes);

            // 2. Output project must exist and reload with 132 BPM, 5 tracks, preserved presets & effects
            File.Exists(outputPath).Should().BeTrue();
            var reloaded = await ProjectStorage.LoadReferenceAsync(outputPath, CancellationToken.None);
            try
            {
                reloaded.Project.Bpm.Should().BeApproximately(132.0, 0.05);
                reloaded.Project.Tracks.Should().HaveCount(5);
                var lead = reloaded.Project.Tracks.Single(t => t.Name == "Lead");
                lead.Gain.Should().Be(1.25);
                lead.Pan.Should().Be(0.15);
                lead.Effects.Should().ContainSingle(e => e.Kind == NativeEffectKind.Limiter && e.Enabled);
                lead.InstrumentState.Should().Equal(new byte[] { 12, 13 });
                lead.Clips.Should().ContainSingle();
                lead.Clips[0].StartFrame.Should().Be(0);
            }
            finally
            {
                foreach (var d in reloaded.Documents) d.Dispose();
            }

            // 3. Project must remain open in the MCP session
            var summaryResp = await server.HandleRequest(new JsonRpcRequest
            {
                Id = 3,
                Method = "tools/call",
                Params = JsonSerializer.SerializeToElement(new { name = "get_project_summary", arguments = new { } })
            });
            var summaryJson = JsonSerializer.Serialize(summaryResp.Result);
            summaryJson.Should().Contain("NewHitSong");
            summaryJson.Should().Contain("132");
        }
        finally
        {
            oldBassClip?.Dispose();
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public async Task MidiTemplateImporter_PreservesNotesAcrossChannels2To10_ReRendersOnPresetChange_AndReportsFallbackOrSilence()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"wb_diag_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var midiPath = Path.Combine(tempDir, "multichannel.mid");
        AudioDocument? oldBassClip = null;
        try
        {
            // (a) Multi-track MIDI with notes on channels 2, 3, 4, and 10 (0-based 1, 2, 3, 9)
            await File.WriteAllBytesAsync(midiPath, BuildMultiTrackMidi(
                bpm: 128.0,
                ("Drums", 9, 36),
                ("Bass", 1, 36),
                ("Chords", 2, 60),
                ("Lead", 3, 72)));

            var project = BuildFiveTrackTemplate(out oldBassClip);
            var workspace = new ProjectWorkspace();
            workspace.SetProject(project);

            // Simulated VST3 renderer whose waveform depends directly on track.InstrumentState[0]:
            // - Drums returns silence (to verify silence warning)
            // - Bass throws (to verify fallback-synth diagnostic warning)
            // - Chords & Lead render deterministic audio scaled by preset byte InstrumentState[0]
            Task<AudioDocument?> SimulatedVstRenderer(MultitrackTrack track, IReadOnlyList<MidiNoteEvent> notes, double bpm, int sr)
            {
                if (track.Name == "Drums")
                {
                    var silent = AudioDocument.FromSamples(new float[sr * 2], 2, sr);
                    silent.DisplayName = "Drums (Silent).wav";
                    return Task.FromResult<AudioDocument?>(silent);
                }
                if (track.Name == "Bass")
                {
                    throw new InvalidOperationException("Simulated VST3 crash");
                }
                float presetFactor = (track.InstrumentState is { Length: > 0 } st ? st[0] : 1) / 20.0f;
                var buf = new float[sr * 2];
                for (int i = 0; i < buf.Length; i++)
                    buf[i] = MathF.Sin(i * 0.05f) * presetFactor;
                var doc = AudioDocument.FromSamples(buf, 2, sr);
                doc.DisplayName = $"{track.Name} ({track.Instrument!.Name}).wav";
                return Task.FromResult<AudioDocument?>(doc);
            }

            var plan = await MidiTemplateImporter.PrepareAsync(project, midiPath, SimulatedVstRenderer);

            // (a) All 4 tracks (from MIDI channels 2, 3, 4, 10) received their notes without loss
            plan.MatchedTracks.Should().HaveCount(4);
            plan.MatchedTracks.All(m => m.NoteCount == 1).Should().BeTrue();

            // (c) Diagnostics explicitly report VST3 vs Fallback-Synth AND silence warning
            var drumsInfo = plan.MatchedTracks.Single(m => m.TrackName == "Drums");
            drumsInfo.RenderEngine.Should().Be("VST3: DrumsVst");
            drumsInfo.IsSilent.Should().BeTrue();
            drumsInfo.PeakLevel.Should().Be(0f);
            plan.DiagnosticLines.Should().Contain(l => l.Contains("Drums") && l.Contains("STILLE"));

            var bassInfo = plan.MatchedTracks.Single(m => m.TrackName == "Bass");
            bassInfo.RenderedWithVst.Should().BeFalse();
            bassInfo.RenderEngine.Should().Be("Interner Fallback-Synth");
            bassInfo.RenderWarning.Should().Contain("Fallback");
            plan.DiagnosticLines.Should().Contain(l => l.Contains("Bass") && l.Contains("Interner Fallback-Synth"));

            var leadInfo = plan.MatchedTracks.Single(m => m.TrackName == "Lead");
            leadInfo.RenderedWithVst.Should().BeTrue();
            leadInfo.RenderEngine.Should().Be("VST3: LeadVst");
            leadInfo.IsSilent.Should().BeFalse();

            workspace.ExecuteProject(new("import_midi_into_existing_tracks",
                Payload: new ProjectWorkspace.ImportMidiIntoExistingTracksPayload(plan)));

            // (b) Change preset (InstrumentState) on Lead and re-render from preserved MIDI notes -> audio changes!
            var leadTrack = workspace.Project.Tracks.Single(t => t.Name == "Lead");
            leadTrack.HasMidiNotes.Should().BeTrue();
            var notesBefore = leadTrack.InstrumentCustomNotes;
            var peakBefore = MidiTemplateImporter.ComputePeak(leadTrack.Clips[0].Source.Samples);

            leadTrack.InstrumentState = [18, 99]; // new preset byte (was 12)
            var parsedNotes = Vst3OfflineRenderer.ParseCustomNotes(leadTrack.InstrumentCustomNotes!, leadTrack.InstrumentBpm ?? 128.0, out _);
            var reRenderedDoc = await SimulatedVstRenderer(leadTrack, parsedNotes, 128.0, 44100);
            reRenderedDoc.Should().NotBeNull();

            workspace.ExecuteProject(new("replace_instrument", TargetId: leadTrack.Id,
                Payload: new ProjectWorkspace.AssignInstrumentPayload(leadTrack.Instrument!, reRenderedDoc, leadTrack.InstrumentState)));

            leadTrack.InstrumentCustomNotes.Should().Be(notesBefore);
            leadTrack.InstrumentState.Should().Equal(new byte[] { 18, 99 });
            var peakAfter = MidiTemplateImporter.ComputePeak(leadTrack.Clips[0].Source.Samples);
            peakAfter.Should().BeGreaterThan(peakBefore + 0.2f);
        }
        finally
        {
            oldBassClip?.Dispose();
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public async Task MidiTemplateImporter_MatchesGermanRoleAliasesWhenExactNameMissing()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"wb_alias_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var midiPath = Path.Combine(tempDir, "5_spuren.mid");
        try
        {
            await File.WriteAllBytesAsync(midiPath, BuildMultiTrackMidi(
                bpm: 128.0,
                ("Drums", 9, 36),
                ("Bass", 0, 36),
                ("Chords", 0, 60),
                ("Pad", 0, 64),
                ("Lead", 0, 72)));

            var project = MultitrackProject.Restore(44100, 120.0, "schlager_uptempo");
            foreach (var name in new[] { "drums", "synthharp", "Pad", "Bass", "leslie melodie" })
                project.AddEmptyTrack().Name = name;

            var plan = await MidiTemplateImporter.PrepareAsync(project, midiPath);
            plan.MatchedTracks.Should().HaveCount(5);
            plan.IgnoredMidiTracks.Should().BeEmpty();
            plan.MatchedTracks.Single(m => m.MidiTrackName == "Chords").TrackName.Should().Be("synthharp");
            plan.MatchedTracks.Single(m => m.MidiTrackName == "Lead").TrackName.Should().Be("leslie melodie");
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }
}
