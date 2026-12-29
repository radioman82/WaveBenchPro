using System;
using System.IO;
using System.Text.Json;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using WaveBenchPro;
using NAudio.Vst3;
using WaveBenchPro.Mcp;

namespace WaveBench.Mcp
{
    public partial class McpServer
    {
        private static (string[] RoleHints, bool SupportsDrumsOrPercussion) ClassifyInstrumentRoles(Vst3InstrumentDescriptor i)
        {
            var text = $"{i.Name} {i.SubCategories}".ToLowerInvariant();
            var roles = new List<string>();
            bool hasDrums = text.Contains("drum") || text.Contains("perc") || text.Contains("kit") ||
                            text.Contains("808") || text.Contains("909") || text.Contains("beat") ||
                            text.Contains("rhythm") || text.Contains("groove") || text.Contains("sampler");
            if (hasDrums) roles.Add("Drums/Percussion");
            if (text.Contains("sampler") || text.Contains("multi") || text.Contains("workstation") || text.Contains("rompler") || text.Contains("lab"))
            {
                roles.Add("Multi/Workstation");
                hasDrums = true;
            }
            if (text.Contains("piano") || text.Contains("organ") || text.Contains("wurli") || text.Contains("clav") || text.Contains("stage") || text.Contains("b-3") || text.Contains("vox") || text.Contains("farfisa"))
                roles.Add("Keys");
            if (text.Contains("bass") || text.Contains("mini") || text.Contains("303") || text.Contains("sub"))
                roles.Add("Bass/Lead");
            if (text.Contains("pad") || text.Contains("solina") || text.Contains("string") || text.Contains("mellotron") || text.Contains("jup") || text.Contains("prophet") || text.Contains("matrix") || text.Contains("cs-80"))
                roles.Add("Pad/PolySynth");
            if (text.Contains("synth") || roles.Count == 0)
                roles.Add("Synth");
            return (roles.Distinct(StringComparer.OrdinalIgnoreCase).ToArray(), hasDrums);
        }

        private static IReadOnlyList<Vst3InstrumentDescriptor> LoadOrScanInstruments(bool forceScan = false)
        {
            if (!forceScan)
            {
                var cached = Vst3InstrumentCatalog.LoadCache();
                if (cached.Count > 0) return cached;
            }
            var scanned = Vst3InstrumentCatalog.Scan();
            if (scanned.Count > 0) Vst3InstrumentCatalog.SaveCache(scanned);
            return scanned;
        }

        private static IReadOnlyList<Vst3EffectDescriptor> LoadOrScanEffects(bool forceScan = false)
        {
            if (!forceScan)
            {
                var cached = Vst3EffectCatalog.LoadCache();
                if (cached.Count > 0) return cached;
            }
            var scanned = Vst3EffectCatalog.Scan();
            if (scanned.Count > 0) Vst3EffectCatalog.SaveCache(scanned);
            return scanned;
        }

        private static string[] ClassifyEffectRoles(Vst3EffectDescriptor fx)
        {
            var roles = new List<string>();
            var text = $"{fx.Name} {fx.SubCategories}".ToLowerInvariant();
            if (text.Contains("reverb") || text.Contains("hall") || text.Contains("plate") || text.Contains("room")) roles.Add("Reverb");
            if (text.Contains("delay") || text.Contains("echo")) roles.Add("Delay");
            if (text.Contains("dynamics") || text.Contains("comp") || text.Contains("limit") || text.Contains("gate")) roles.Add("Dynamics");
            if (text.Contains("eq") || text.Contains("equal") || text.Contains("filter")) roles.Add("EQ/Filter");
            if (text.Contains("modulation") || text.Contains("chorus") || text.Contains("flang") || text.Contains("phas") || text.Contains("tremolo")) roles.Add("Modulation");
            if (text.Contains("distortion") || text.Contains("saturat") || text.Contains("overdrive") || text.Contains("drive")) roles.Add("Distortion/Saturation");
            if (text.Contains("spatial") || text.Contains("stereo") || text.Contains("widener")) roles.Add("Spatial/Stereo");
            if (roles.Count == 0) roles.Add("GeneralFX");
            return roles.ToArray();
        }

        private object ToolListInstruments(JsonElement args)
        {
            var filter = args.TryGetProperty("filter", out var f) ? f.GetString() : null;
            var roleFilter = args.TryGetProperty("role", out var rf) ? rf.GetString() : null;
            var cached = LoadOrScanInstruments();
            if (!string.IsNullOrWhiteSpace(filter))
            {
                cached = cached.Where(i => i.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                                           i.Vendor.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                                           i.DisplayName.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();
            }

            var items = cached.Select(i =>
            {
                var (roles, hasDrums) = ClassifyInstrumentRoles(i);
                return new
                {
                    name = i.Name,
                    vendor = i.Vendor,
                    displayName = i.DisplayName,
                    path = i.Path,
                    classId = i.ClassInfo.ClassId,
                    subCategories = i.SubCategories,
                    role_hints = roles,
                    supports_drums_or_percussion = hasDrums
                };
            }).Where(item => string.IsNullOrWhiteSpace(roleFilter) ||
                             item.role_hints.Any(r => r.Contains(roleFilter, StringComparison.OrdinalIgnoreCase))).ToList();

            return McpContent(new
            {
                message = $"Katalog enthaelt {items.Count} VST3-Instrument(e).",
                count = items.Count,
                instruments = items
            });
        }

        private async Task<object> ToolGetInstrumentDetails(JsonElement args)
        {
            var instName = args.GetProperty("instrument_name").GetString() ?? throw new ArgumentException("instrument_name fehlt");
            var paramFilter = args.TryGetProperty("parameter_filter", out var pf) ? pf.GetString() : null;
            int maxParams = args.TryGetProperty("max_parameters", out var mp) ? Math.Clamp(mp.GetInt32(), 1, 256) : 64;

            var cached = LoadOrScanInstruments();
            var descriptor = cached.FirstOrDefault(i => i.Name.Contains(instName, StringComparison.OrdinalIgnoreCase) ||
                                                        i.DisplayName.Contains(instName, StringComparison.OrdinalIgnoreCase))
                ?? throw new FileNotFoundException($"Kein VST3-Instrument gefunden, das zu '{instName}' passt.");

            var (roles, hasDrums) = ClassifyInstrumentRoles(descriptor);
            var jobResult = await VstJobRunner.RunAsync(new VstJobRequest
            {
                Kind = "inspect_instrument",
                PluginPath = descriptor.Path,
                ClassId = descriptor.ClassInfo.ClassId,
                PluginName = descriptor.Name,
                Vendor = descriptor.Vendor,
                SubCategories = descriptor.SubCategories,
                RoleHints = roles,
                HasDrums = hasDrums,
                ParameterFilter = paramFilter,
                MaxParameters = maxParams
            }, timeoutMs: 15000);

            if (!jobResult.Success)
            {
                var discoveredPresets = VstAudioProbe.DiscoverPresets(descriptor.Name, descriptor.Vendor);
                return McpContent(new
                {
                    name = descriptor.Name,
                    vendor = descriptor.Vendor,
                    subCategories = descriptor.SubCategories,
                    role_hints = roles,
                    supports_drums_or_percussion = hasDrums,
                    loadable = false,
                    probe_warning = jobResult.Error ?? $"Inspection of '{descriptor.Name}' failed. Please choose a different instrument from list_instruments.",
                    vstpresets = discoveredPresets.Select(p => new { p.Name, p.Category, p.Path }).ToArray()
                });
            }

            var parsed = JsonSerializer.Deserialize<JsonElement>(jobResult.ResultJson ?? "{}");
            return McpContent(parsed);
        }

        private async Task<object> ToolRenderInstrumentClip(JsonElement args)
        {
            EnsureProject();

            var targetTrackIdStr = args.TryGetProperty("track_id", out var tidEl) ? tidEl.GetString() : null;
            MultitrackTrack? targetTrack = null;
            if (!string.IsNullOrWhiteSpace(targetTrackIdStr))
            {
                if (Guid.TryParse(targetTrackIdStr, out var tidGuid))
                    targetTrack = _currentProject!.Tracks.FirstOrDefault(t => t.Id == tidGuid);
                targetTrack ??= _currentProject!.Tracks.FirstOrDefault(t => string.Equals(t.Name, targetTrackIdStr, StringComparison.OrdinalIgnoreCase))
                    ?? throw new KeyNotFoundException($"Zielspur '{targetTrackIdStr}' nicht gefunden.");
            }

            var instName = args.TryGetProperty("instrument_name", out var inEl) ? inEl.GetString() : null;
            Vst3InstrumentDescriptor? descriptor = null;
            if (!string.IsNullOrWhiteSpace(instName))
            {
                var cached = LoadOrScanInstruments();
                descriptor = cached.FirstOrDefault(i => i.Name.Contains(instName, StringComparison.OrdinalIgnoreCase) ||
                                                        i.DisplayName.Contains(instName, StringComparison.OrdinalIgnoreCase));
                if (descriptor == null)
                {
                    throw new FileNotFoundException($"Kein VST3-Instrument gefunden, das zu '{instName}' passt. Im Cache vorhanden: {(cached.Count == 0 ? "Keine Instrumente gescannt" : string.Join(", ", cached.Select(i => i.Name)))}");
                }
            }
            else if (targetTrack?.Instrument is not null)
            {
                descriptor = targetTrack.Instrument;
            }
            else
            {
                throw new ArgumentException("instrument_name fehlt (oder track_id ohne geladenes Instrument).");
            }

            var patternStr = args.TryGetProperty("pattern", out var p) ? p.GetString() : null;
            var hasCustomNotes = args.TryGetProperty("notes", out var notesElem) && notesElem.ValueKind == JsonValueKind.Array && notesElem.GetArrayLength() > 0;

            double bpm = args.TryGetProperty("bpm", out var b) ? b.GetDouble() : (_currentProject!.Bpm > 0 ? _currentProject.Bpm : 120.0);
            if (bpm < 30 || bpm > 300) bpm = 120.0;
            double secondsPerBeat = 60.0 / bpm;

            int sampleRate = _currentProject!.SampleRate > 0 ? _currentProject.SampleRate : 44100;

            var presetPath = args.TryGetProperty("preset_path", out var pp) ? pp.GetString() : null;
            int? programIndex = args.TryGetProperty("program_index", out var pi) && pi.ValueKind == JsonValueKind.Number ? pi.GetInt32() : null;
            var programName = args.TryGetProperty("program_name", out var pn) ? pn.GetString() : null;

            var paramSettings = new List<(uint? Id, string? Name, double Value)>();
            if (args.TryGetProperty("parameters", out var parms) && parms.ValueKind == JsonValueKind.Array)
            {
                foreach (var pe in parms.EnumerateArray())
                {
                    double val = Math.Clamp(pe.GetProperty("value").GetDouble(), 0.0, 1.0);
                    uint? id = pe.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.Number ? idEl.GetUInt32() : null;
                    string? pname = pe.TryGetProperty("name", out var nameEl) ? nameEl.GetString() : null;
                    paramSettings.Add((id, pname, val));
                }
            }

            List<MidiNoteEvent>? customNoteList = null;
            double maxEndSeconds = 0;
            if (hasCustomNotes)
            {
                customNoteList = new List<MidiNoteEvent>();
                foreach (var n in notesElem.EnumerateArray())
                {
                    int pitch = n.GetProperty("pitch").GetInt32();
                    float vel = n.TryGetProperty("velocity", out var v) ? (float)v.GetDouble() : 0.8f;
                    double startBeat = n.GetProperty("start_beat").GetDouble();
                    double durBeats = n.TryGetProperty("duration_beats", out var d) ? d.GetDouble() : 1.0;
                    double startSec = startBeat * secondsPerBeat;
                    double durSec = durBeats * secondsPerBeat;
                    customNoteList.Add(new MidiNoteEvent(pitch, vel, startSec, durSec));
                    if (startSec + durSec > maxEndSeconds) maxEndSeconds = startSec + durSec;
                }
            }

            string outPath = args.TryGetProperty("output_wav_path", out var op) && !string.IsNullOrWhiteSpace(op.GetString())
                ? op.GetString()!
                : Path.Combine(Path.GetTempPath(), $"wavebench_{descriptor.Name}_{Guid.NewGuid():N}.wav");

            var jobRequest = new VstJobRequest
            {
                Kind = "render_instrument_clip",
                PluginPath = descriptor.Path,
                ClassId = descriptor.ClassInfo.ClassId,
                PluginName = descriptor.Name,
                Vendor = descriptor.Vendor,
                SampleRate = sampleRate,
                Bpm = bpm,
                Pattern = patternStr,
                Notes = customNoteList?.Select(n => new VstJobNote
                {
                    Pitch = n.Pitch,
                    Velocity = n.Velocity,
                    StartSec = n.StartSeconds,
                    DurSec = n.DurationSeconds
                }).ToList(),
                PresetPath = presetPath,
                PresetState = string.IsNullOrWhiteSpace(presetPath) ? targetTrack?.InstrumentState : null,
                ProgramIndex = programIndex,
                ProgramName = programName,
                Parameters = paramSettings.Select(ps => new VstJobParam
                {
                    Id = ps.Id,
                    Name = ps.Name,
                    Value = ps.Value
                }).ToList(),
                OutputWavPath = outPath
            };

            var jobResult = await VstJobRunner.RunAsync(jobRequest, timeoutMs: 120000);
            if (!jobResult.Success)
                throw new InvalidOperationException(jobResult.Error ?? $"VST3 rendering failed for '{descriptor.Name}'.");

            var patternName = jobResult.PatternName ?? "CustomMIDI";
            var programWarning = jobResult.ProgramWarning;
            var doc = AudioDocument.Load(outPath);
            _loadedDocuments[outPath] = doc;

            bool insert = !args.TryGetProperty("insert_into_project", out var ins) || ins.GetBoolean();
            string? clipId = null;
            string? trackId = null;

            if (insert)
            {
                double startBar = args.TryGetProperty("start_bar", out var sb) ? sb.GetDouble() : 1.0;
                double beat = (Math.Max(1.0, startBar) - 1.0) * 4.0;
                InstrumentPattern? parsedPattern = null;
                if (Enum.TryParse<InstrumentPattern>(patternName, out var parsedPat))
                    parsedPattern = parsedPat;
                else if (args.TryGetProperty("notes", out _))
                    parsedPattern = InstrumentPattern.CustomNotes;
                string? customNotes = args.TryGetProperty("notes", out var rawNotes) && rawNotes.ValueKind == JsonValueKind.Array
                    ? rawNotes.GetRawText()
                    : null;
                string? desiredName = targetTrack is null
                    ? (args.TryGetProperty("track_name", out var tn) && !string.IsNullOrWhiteSpace(tn.GetString())
                        ? tn.GetString()!
                        : $"{descriptor.Name} ({patternName})")
                    : null;

                await SharedProjectMutationAsync(() =>
                {
                    var workspace = MutationWorkspace();
                    var startFrame = (long)Math.Round(Math.Max(0.0, beat) * workspace.Project.FramesPerBeat);
                    workspace.ExecuteProject(new("place_clip", targetTrack?.Id,
                        Payload: new ProjectWorkspace.PlaceClipPayload(
                            doc,
                            startFrame,
                            Instrument: descriptor,
                            InstrumentBpm: bpm,
                            InstrumentPattern: parsedPattern,
                            InstrumentCustomNotes: customNotes,
                            TrackName: desiredName)));
                    var track = targetTrack is { } existing
                        ? workspace.Project.Tracks.First(t => t.Id == existing.Id)
                        : workspace.Project.Tracks[^1];
                    trackId = track.Id.ToString();
                    clipId = track.Clips.LastOrDefault()?.Id.ToString();
                    if (ReferenceEquals(workspace, _projectSession?.SharedWorkspace))
                        _projectSession!.AddDocument(doc);
                    return true;
                }).ConfigureAwait(false);
            }

            return McpContent(new
            {
                message = $"VST3-Instrument '{descriptor.DisplayName}' erfolgreich gerendert (Muster: {patternName}).",
                instrument = descriptor.DisplayName,
                pattern = patternName,
                audio_path = outPath,
                duration_seconds = Math.Round(doc.FrameCount / (double)sampleRate, 2),
                inserted_into_project = insert,
                track_id = trackId,
                clip_id = clipId,
                program_warning = programWarning
            });
        }
    }
}