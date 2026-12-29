using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

using WaveBenchPro;

namespace WaveBench.Mcp
{
    public partial class McpServer
    {
        private StyleMixProfile? _activeStyleMixProfile;

        private object ToolListStyleLibraries()
        {
            SampleFactoryWorkspace.EnsureInitialized();
            var styles = SampleFactoryWorkspace.LoadStyles();
            var catalog = SampleFactoryWorkspace.LoadCatalogSnapshot();
            var result = new List<object>();

            foreach (var bp in styles)
            {
                var manifest = SampleFactoryWorkspace.LoadManifest(bp.StyleId);
                if (manifest is null && catalog.Count > 0)
                {
                    manifest = SampleFactoryMatcher.BuildOrUpdateManifest(bp, catalog);
                    SampleFactoryWorkspace.SaveManifest(manifest);
                }
                manifest ??= new StyleManifest
                {
                    StyleId = bp.StyleId,
                    DisplayName = bp.DisplayName,
                    DefaultBpm = bp.DefaultBpm,
                    Slots = bp.Slots.Select(s => new StyleManifestSlot { Role = s.Role, Label = s.Label, Mode = s.RenderProfile.Mode }).ToList()
                };

                var (ready, missing, hasSuggestions) = SampleFactoryMatcher.ComputeStyleStatus(bp, manifest);
                result.Add(new
                {
                    style_id = bp.StyleId,
                    display_name = bp.DisplayName,
                    default_bpm = bp.DefaultBpm,
                    time_signature = bp.TimeSignature,
                    arrangement_hint = bp.ArrangementHint,
                    ready = missing == 0 && ready > 0,
                    ready_slots = ready,
                    missing_slots = missing,
                    has_new_suggestions = hasSuggestions
                });
            }

            return McpContent(new { style_libraries = result, sample_pool_dir = SampleFactoryWorkspace.SamplePoolDir });
        }

        private object ToolGetStyleLibrary(JsonElement args)
        {
            var styleId = args.GetProperty("style_id").GetString() ?? throw new ArgumentException("style_id fehlt");
            SampleFactoryWorkspace.EnsureInitialized();

            var styles = SampleFactoryWorkspace.LoadStyles();
            var bp = styles.FirstOrDefault(s => string.Equals(s.StyleId, styleId, StringComparison.OrdinalIgnoreCase))
                ?? throw new KeyNotFoundException($"Stil-Bibliothek '{styleId}' nicht gefunden.");

            var manifest = SampleFactoryWorkspace.LoadManifest(bp.StyleId);
            if (manifest is null)
            {
                var catalog = SampleFactoryWorkspace.LoadCatalogSnapshot();
                manifest = SampleFactoryMatcher.BuildOrUpdateManifest(bp, catalog);
                SampleFactoryWorkspace.SaveManifest(manifest);
            }

            var bpMap = bp.Slots.ToDictionary(s => s.Role, StringComparer.OrdinalIgnoreCase);
            var roles = new List<object>();

            foreach (var slot in manifest.Slots)
            {
                if (slot.Disabled) continue;
                bpMap.TryGetValue(slot.Role, out var slotBp);
                var idx = SampleFactoryWorkspace.LoadPresetIndex(slot.PoolRelativeDir);
                var absDir = string.IsNullOrWhiteSpace(slot.PoolRelativeDir)
                    ? null
                    : SampleFactoryWorkspace.GetAbsolutePoolDir(slot.PoolRelativeDir);

                var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                if (idx is not null && absDir is not null)
                {
                    foreach (var (key, fileName) in idx.Entries)
                    {
                        var fullWav = Path.Combine(absDir, fileName);
                        if (File.Exists(fullWav))
                            files[key] = fullWav;
                    }
                }

                roles.Add(new
                {
                    role = slot.Role,
                    label = slot.Label,
                    instrument = slot.Selected?.Instrument,
                    preset_name = slot.Selected?.PresetName,
                    vst3_path = slot.Selected?.Vst3Path,
                    preset_path = slot.Selected?.LocalPresetPath,
                    supports_midi_track_render = !string.IsNullOrWhiteSpace(slot.Selected?.Vst3Path) && File.Exists(slot.Selected.Vst3Path),
                    mode = slot.Mode,
                    base_midi = slotBp?.RenderProfile.BaseMidi,
                    ready = files.Count > 0 && slotBp is not null && SampleFactoryWorkspace.IsPoolSlotReady(slot.PoolRelativeDir, slotBp.RenderProfile),
                    sample_count = files.Count,
                    samples = files
                });
            }

            // Include ALL drum kits from SamplePool/Drums/<style_id>/ (multi-kit subfolders + legacy root kit).
            var kitInfos = SampleFactoryKeyMap.ListStyleDrumKits(bp.StyleId);
            var defaultKit = kitInfos.FirstOrDefault(k => k.IsDefault) ?? kitInfos.FirstOrDefault();
            var drums = defaultKit?.Samples ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            bool drumsExperimental = defaultKit?.Experimental ?? false;
            var drumKitsPayload = kitInfos.Select(k => new
            {
                kit_id = k.KitId,
                kit_name = k.KitName,
                instrument = k.Instrument,
                is_default = k.IsDefault,
                sample_count = k.Samples.Count,
                samples = k.Samples,
                shaping = k.Shaping
            }).ToList();

            return McpContent(new
            {
                style_id = bp.StyleId,
                display_name = bp.DisplayName,
                default_bpm = bp.DefaultBpm,
                time_signature = bp.TimeSignature,
                arrangement_hint = bp.ArrangementHint,
                mix_profile = bp.MixProfile,
                roles,
                drums,
                default_drum_kit = defaultKit?.KitId,
                drum_kits = drumKitsPayload,
                drums_experimental = drumsExperimental
            });
        }

        private async Task<object> ToolRenderMidiTrackAsync(JsonElement args)
        {
            EnsureProject();
            var styleId = args.GetProperty("style_id").GetString() ?? throw new ArgumentException("style_id fehlt");
            var role = args.GetProperty("role").GetString() ?? throw new ArgumentException("role fehlt");
            var trackName = args.GetProperty("track_name").GetString() ?? role;
            var totalBeats = args.GetProperty("total_beats").GetDouble();
            bool loopExact = !args.TryGetProperty("loop_exact", out var le) || le.GetBoolean();
            bool clearExisting = !args.TryGetProperty("clear_existing", out var ce) || ce.GetBoolean();
            double? gainOverride = args.TryGetProperty("gain_db", out var gd) && gd.ValueKind == JsonValueKind.Number
                ? Math.Clamp(gd.GetDouble(), -60, 24)
                : null;
            double tailSec = args.TryGetProperty("tail_sec", out var ts) && ts.ValueKind == JsonValueKind.Number
                ? Math.Max(0.0, ts.GetDouble())
                : 0.0;

            if (!args.TryGetProperty("notes", out var notesEl) || notesEl.ValueKind != JsonValueKind.Array)
                throw new ArgumentException("notes Array fehlt");

            var notes = new List<MidiTrackNoteEvent>();
            foreach (var n in notesEl.EnumerateArray())
            {
                notes.Add(new MidiTrackNoteEvent
                {
                    Pitch = n.GetProperty("pitch").GetInt32(),
                    StartBeat = n.GetProperty("start_beat").GetDouble(),
                    DurationBeats = n.GetProperty("duration_beats").GetDouble(),
                    Velocity = n.TryGetProperty("velocity", out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : 100
                });
            }

            var ccEvents = new List<MidiTrackCcEvent>();
            if (args.TryGetProperty("cc_events", out var ccEl) && ccEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var c in ccEl.EnumerateArray())
                {
                    ccEvents.Add(new MidiTrackCcEvent
                    {
                        Cc = c.GetProperty("cc").GetInt32(),
                        Beat = c.GetProperty("beat").GetDouble(),
                        Value = c.GetProperty("value").GetInt32()
                    });
                }
            }

            SampleFactoryWorkspace.EnsureInitialized();
            var bp = SampleFactoryWorkspace.LoadStyles()
                .FirstOrDefault(s => string.Equals(s.StyleId, styleId, StringComparison.OrdinalIgnoreCase))
                ?? throw new KeyNotFoundException($"Stil '{styleId}' nicht gefunden.");

            var manifest = SampleFactoryWorkspace.LoadManifest(bp.StyleId);
            if (manifest is null)
            {
                manifest = SampleFactoryMatcher.BuildOrUpdateManifest(bp, SampleFactoryWorkspace.LoadCatalogSnapshot());
                SampleFactoryWorkspace.SaveManifest(manifest);
            }

            var slot = manifest.Slots.FirstOrDefault(s => string.Equals(s.Role, role, StringComparison.OrdinalIgnoreCase))
                ?? throw new KeyNotFoundException($"Role '{role}' not found in manifest '{styleId}'.");
            if (slot.Selected is null || string.IsNullOrWhiteSpace(slot.Selected.Vst3Path))
                throw new InvalidOperationException($"No VST3 preset is assigned for role '{role}'.");

            // Resolve ClassId from cached VST3 instrument catalog.
            var vstCatalog = Vst3InstrumentCatalog.LoadCache();
            if (vstCatalog.Count == 0) vstCatalog = Vst3InstrumentCatalog.Scan();
            var desc = vstCatalog.FirstOrDefault(d => string.Equals(d.Path, slot.Selected.Vst3Path, StringComparison.OrdinalIgnoreCase))
                ?? vstCatalog.FirstOrDefault(d => string.Equals(d.Name, slot.Selected.Instrument, StringComparison.OrdinalIgnoreCase))
                ?? throw new KeyNotFoundException($"VST3 not found in scan: {slot.Selected.Instrument}");

            // Remember active style mix profile for automatic mastering on render_mixdown.
            if (bp.MixProfile is not null)
                _activeStyleMixProfile = bp.MixProfile;

            StyleRoleMixDefaults? roleMix = null;
            bp.MixProfile?.RoleDefaults?.TryGetValue(role, out roleMix);
            double appliedGainDb = gainOverride ?? roleMix?.GainDb ?? 0.0;

            // Put rendered track WAV next to the project (or SamplePool/Tracks fallback if unsaved).
            var tracksDir = Path.Combine(SampleFactoryWorkspace.SamplePoolDir, "_RenderedTracks", SampleFactoryWorkspace.SafeSegment(_currentProject!.Name));
            Directory.CreateDirectory(tracksDir);
            var outWav = Path.Combine(tracksDir, $"{SampleFactoryWorkspace.SafeSegment(trackName)}.wav");

            var renderJob = new MidiTrackRenderJob
            {
                Vst3Path = desc.Path,
                ClassId = desc.ClassInfo.ClassId,
                Instrument = desc.Name,
                PresetName = slot.Selected.PresetName,
                PresetPath = slot.Selected.LocalPresetPath,
                OutWavPath = outWav,
                Bpm = _currentProject.Bpm > 0 ? _currentProject.Bpm : bp.DefaultBpm,
                TotalBeats = totalBeats,
                SampleRate = _currentProject.SampleRate > 0 ? _currentProject.SampleRate : 44100,
                BufferSize = 512,
                LoopExact = loopExact,
                TailSec = tailSec,
                NormalizeDb = -1.0,
                Notes = notes,
                CcEvents = ccEvents,
                RoleMix = roleMix
            };

            var renderRes = await WaveBenchPro.Mcp.VstMidiTrackRunner.RenderAsync(renderJob).ConfigureAwait(false);
            if (!renderRes.Success || !File.Exists(renderRes.OutWavPath))
                throw new InvalidOperationException(renderRes.Error ?? $"MIDI track render failed for '{trackName}'.");

            var doc = await Task.Run(() => AudioDocument.Load(renderRes.OutWavPath)).ConfigureAwait(false);
            _loadedDocuments[renderRes.OutWavPath] = doc;

            return await SharedProjectMutationAsync(() =>
            {
                var workspace = MutationWorkspace();
                var project = workspace.Project;
                var existing = project.Tracks.FirstOrDefault(t => string.Equals(t.Name, trackName, StringComparison.OrdinalIgnoreCase));
                workspace.ExecuteProject(new("place_clip", existing?.Id,
                    Payload: new ProjectWorkspace.PlaceClipPayload(
                        doc,
                        StartFrame: 0,
                        GainDb: appliedGainDb,
                        FadeOutMs: 15.0,
                        ClearExisting: existing is not null && clearExisting,
                        TrackName: trackName)));
                var track = existing is not null
                    ? workspace.Project.Tracks.First(t => t.Id == existing.Id)
                    : workspace.Project.Tracks[^1];

                if (ReferenceEquals(workspace, _projectSession?.SharedWorkspace))
                    _projectSession!.AddDocument(doc);

                return McpContent(new
                {
                    track_name = track.Name,
                    role,
                    instrument = desc.Name,
                    preset_name = slot.Selected.PresetName,
                    wav_path = renderRes.OutWavPath,
                    duration_sec = renderRes.DurationSec,
                    peak_db = renderRes.PeakDb,
                    applied_gain_db = appliedGainDb,
                    applied_role_defaults = roleMix,
                    loop_exact = loopExact
                });
            }).ConfigureAwait(false);
        }

        private async Task<object> ToolPlaceSampleClipsAsync(JsonElement args)
        {
            EnsureProject();
            var trackName = args.GetProperty("track_name").GetString() ?? throw new ArgumentException("track_name fehlt");
            if (!args.TryGetProperty("clips", out var clipsEl) || clipsEl.ValueKind != JsonValueKind.Array)
                throw new ArgumentException("clips Array fehlt");

            var parsedClips = new List<(string WavPath, double StartBeat, double? DurationBeats, double GainDb, double FadeOutMs)>();
            foreach (var c in clipsEl.EnumerateArray())
            {
                var wavPath = c.GetProperty("wav_path").GetString() ?? throw new ArgumentException("wav_path fehlt in Clip");
                if (!File.Exists(wavPath))
                    throw new FileNotFoundException($"Sample-Datei nicht gefunden: {wavPath}", wavPath);
                double startBeat = c.GetProperty("start_beat").GetDouble();
                double? durBeats = c.TryGetProperty("duration_beats", out var db) && db.ValueKind == JsonValueKind.Number ? db.GetDouble() : null;
                double gainDb = c.TryGetProperty("gain_db", out var gd) && gd.ValueKind == JsonValueKind.Number ? Math.Clamp(gd.GetDouble(), -60, 24) : 0.0;
                double fadeOutMs = c.TryGetProperty("fade_out_ms", out var fo) && fo.ValueKind == JsonValueKind.Number ? Math.Clamp(fo.GetDouble(), 0, 60000) : 20.0;
                parsedClips.Add((wavPath, Math.Max(0.0, startBeat), durBeats, gainDb, fadeOutMs));
            }

            // Preload unique audio documents off the UI thread.
            var docs = new Dictionary<string, AudioDocument>(StringComparer.OrdinalIgnoreCase);
            foreach (var path in parsedClips.Select(x => x.WavPath).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!_loadedDocuments.TryGetValue(path, out var doc))
                {
                    doc = await Task.Run(() => AudioDocument.Load(path)).ConfigureAwait(false);
                    _loadedDocuments[path] = doc;
                }
                docs[path] = doc;
            }

            return await SharedProjectMutationAsync(() =>
            {
                var workspace = MutationWorkspace();
                var project = workspace.Project;
                var existing = project.Tracks.FirstOrDefault(t => string.Equals(t.Name, trackName, StringComparison.OrdinalIgnoreCase));
                double bpm = project.Bpm > 0 ? project.Bpm : 120.0;
                double secPerBeat = 60.0 / bpm;
                var batchPayloads = new List<ProjectWorkspace.PlaceClipPayload>(parsedClips.Count);
                foreach (var (wavPath, startBeat, durBeats, gainDb, fadeOutMs) in parsedClips)
                {
                    var doc = docs[wavPath];
                    long startFrame = (long)Math.Round(Math.Max(0.0, startBeat) * project.FramesPerBeat);
                    long? srcLen = durBeats.HasValue && durBeats.Value > 0 && doc.FrameCount > 0
                        ? Math.Clamp((long)Math.Round(durBeats.Value * secPerBeat * doc.SampleRate), 1, doc.FrameCount)
                        : null;
                    batchPayloads.Add(new ProjectWorkspace.PlaceClipPayload(
                        doc,
                        startFrame,
                        GainDb: gainDb,
                        FadeOutMs: fadeOutMs,
                        SourceLengthFrames: srcLen));
                }

                workspace.ExecuteProject(new("place_clips_batch", existing?.Id,
                    Payload: new ProjectWorkspace.PlaceClipsBatchPayload(batchPayloads, TrackName: trackName)));
                var track = existing is not null
                    ? workspace.Project.Tracks.First(t => t.Id == existing.Id)
                    : workspace.Project.Tracks[^1];

                var placed = new List<object>(parsedClips.Count);
                var newClips = track.Clips.TakeLast(parsedClips.Count).ToList();
                for (var i = 0; i < parsedClips.Count; i++)
                {
                    var (wavPath, startBeat, durBeats, gainDb, fadeOutMs) = parsedClips[i];
                    placed.Add(new
                    {
                        clip_id = newClips[i].Id.ToString(),
                        file = Path.GetFileName(wavPath),
                        start_beat = startBeat,
                        duration_beats = durBeats,
                        gain_db = gainDb,
                        fade_out_ms = fadeOutMs
                    });
                }
                if (ReferenceEquals(workspace, _projectSession?.SharedWorkspace))
                {
                    foreach (var d in docs.Values)
                        _projectSession!.AddDocument(d);
                }

                return McpContent(new
                {
                    track_id = track.Id.ToString(),
                    track_name = track.Name,
                    placed_count = placed.Count,
                    clips = placed
                });
            }).ConfigureAwait(false);
        }
    }
}