using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Linq;
using WaveBenchPro;
using NAudio.Vst3;
using WaveBenchPro.Mcp;

namespace WaveBench.Mcp
{
    public partial class McpServer
    {
        private object ToolUpdateTrack(JsonElement args)
        {
            EnsureProject();
            var idx = args.GetProperty("track_index").GetInt32();
            if (idx < 0 || idx >= _currentProject!.Tracks.Count)
                throw new ArgumentOutOfRangeException(nameof(args), "track_index out of range");

            var track = _currentProject.Tracks[idx];
            var name = args.TryGetProperty("name", out var n) ? n.GetString() : null;
            double? gain = args.TryGetProperty("gain_db", out var gdb) ? Math.Clamp(Math.Pow(10.0, gdb.GetDouble() / 20.0), 0.0, 4.0)
                : args.TryGetProperty("gain", out var g) ? Math.Clamp(g.GetDouble(), 0.0, 4.0) : null;
            double? pan = args.TryGetProperty("pan", out var p) ? Math.Clamp(p.GetDouble(), -1.0, 1.0) : null;
            bool? muted = args.TryGetProperty("muted", out var m) ? m.GetBoolean() : null;
            bool? solo = args.TryGetProperty("solo", out var s) ? s.GetBoolean() : null;
            MutationWorkspace().ExecuteProject(new("set_track_props", track.Id,
                Payload: new ProjectWorkspace.SetTrackPropsPayload(name, gain, pan, muted, solo)));

            return McpContent(new
            {
                status = "ok",
                track_index = idx,
                name = track.Name,
                gain = Math.Round(track.Gain, 4),
                pan = Math.Round(track.Pan, 4),
                muted = track.Muted,
                solo = track.Solo
            });
        }

        private async Task<object> ToolEditClipAsync(JsonElement args)
        {
            if (_projectSession is null || _hasPrivateProject)
                return ToolEditClip(args);
            return await _projectSession.InvokeOnSessionAsync(async () =>
            {
                if (!await _projectSession.PrepareSharedEditAsync()) throw new InvalidOperationException("Project is not ready for editing yet.");
                _currentProject = _projectSession.CurrentProject;
                return ToolEditClip(args);
            });
        }

        private object ToolEditClip(JsonElement args)
        {
            EnsureProject();
            var trackIdx = args.GetProperty("track_index").GetInt32();
            if (trackIdx < 0 || trackIdx >= _currentProject!.Tracks.Count)
                throw new ArgumentOutOfRangeException(nameof(args), "track_index out of range");
            var track = _currentProject.Tracks[trackIdx];
            if (track.Clips.Count == 0) throw new InvalidOperationException("Spur enthaelt keine Clips.");

            var clipIdx = args.TryGetProperty("clip_index", out var ci) ? ci.GetInt32() : 0;
            if (args.TryGetProperty("clip_id", out var cid))
            {
                if (!Guid.TryParse(cid.GetString(), out var guid)) throw new ArgumentException("clip_id is not a valid clip ID.");
                clipIdx = track.Clips.FindIndex(c => c.Id == guid);
                if (clipIdx < 0) throw new KeyNotFoundException($"Clip {guid} nicht gefunden.");
            }
            if (clipIdx < 0 || clipIdx >= track.Clips.Count)
                throw new ArgumentOutOfRangeException(nameof(args), "clip_index out of range");

            var action = args.GetProperty("action").GetString()?.ToLowerInvariant()
                ?? throw new ArgumentException("action fehlt");
            var clip = track.Clips[clipIdx];
            var framesPerBar = _currentProject.FramesPerBeat * 4.0;
            long Position(string frameKey, string barKey, double? defaultBar = null)
            {
                if (args.TryGetProperty(frameKey, out var frame)) return frame.GetInt64();
                var bar = args.TryGetProperty(barKey, out var value) ? value.GetDouble() : defaultBar ?? throw new ArgumentException(barKey + " fehlt");
                if (!double.IsFinite(bar) || bar < 1) throw new ArgumentOutOfRangeException(barKey);
                return checked((long)Math.Round((bar - 1) * framesPerBar));
            }
            double? Number(string key) => args.TryGetProperty(key, out var value) ? value.GetDouble() : null;
            AudioDocument? replacement = null;
            if (action == "replace")
            {
                var path = args.GetProperty("audio_path").GetString() ?? throw new ArgumentException("audio_path fehlt");
                if (!_loadedDocuments.TryGetValue(path, out replacement)) _loadedDocuments[path] = replacement = AudioDocument.Load(path);
            }
            long? targetFrame = action switch
            {
                "move" => Position("start_frame", "start_bar"),
                "split" => Position("split_frame", "split_bar"),
                "duplicate" when args.TryGetProperty("start_frame", out _) || args.TryGetProperty("start_bar", out _) => Position("start_frame", "start_bar"),
                _ => null
            };
            var workspace = MutationWorkspace();
            if (!ReferenceEquals(workspace.Project, _currentProject)) workspace.SetProject(_currentProject);
            var before = _currentProject.Snapshot();
            var result = workspace.Execute(new(action, track.Id, clip.Id, targetFrame, Number("duration_scale"), replacement,
                Number("gain_db"), Number("fade_in_ms"), Number("fade_out_ms"),
                args.TryGetProperty("source_offset_frames", out var sourceOffset) ? sourceOffset.GetInt64() : null,
                args.TryGetProperty("source_length_frames", out var sourceLength) ? sourceLength.GetInt64() : null));
            _checkpoints.Add(($"edit_clip[{trackIdx}:{clipIdx}:{action}]", DateTime.UtcNow, before));
            if (!ReferenceEquals(workspace, _projectSession?.SharedWorkspace))
                foreach (var document in result.Documents) _loadedDocuments[Guid.NewGuid().ToString("N")] = document;
            else
            {
                var adopted = result.Documents.Concat(replacement is null ? Array.Empty<AudioDocument>() : new[] { replacement }).ToArray();
                foreach (var key in _loadedDocuments.Where(pair => adopted.Contains(pair.Value)).Select(pair => pair.Key).ToArray()) _loadedDocuments.Remove(key);
                _projectSession!.RefreshSharedEdit(adopted);
            }
            return McpContent(new
            {
                status = "ok",
                action,
                track_index = trackIdx,
                clip_count = track.Clips.Count,
                operation = new
                {
                    result.OperationId,
                    result.ProjectId,
                    result.TrackId,
                    result.ClipId,
                    result.SourceVersion,
                    result.ResultVersion,
                    result.Scope,
                    result.Status,
                    frame = targetFrame,
                    duration_scale = Number("duration_scale")
                }
            });
        }

        private async Task<object> ToolCheckpointProjectAsync(JsonElement args)
        {
            if (_projectSession is null || _hasPrivateProject)
                return ToolCheckpointProject(args);
            return await _projectSession.InvokeOnSessionAsync(async () =>
            {
                if (!await _projectSession.PrepareSharedEditAsync()) throw new InvalidOperationException("Project is not ready for undo yet.");
                _currentProject = _projectSession.CurrentProject;
                var result = ToolCheckpointProject(args);
                _projectSession.RefreshSharedEdit(Array.Empty<AudioDocument>());
                return result;
            });
        }

        private object ToolCheckpointProject(JsonElement args)
        {
            EnsureProject();
            var workspace = MutationWorkspace();
            var action = args.GetProperty("action").GetString()?.ToLowerInvariant() ?? "list";
            switch (action)
            {
                case "save":
                    {
                        var label = args.TryGetProperty("label", out var l) ? l.GetString() ?? "manual" : "manual";
                        PushCheckpoint(label);
                        return McpContent(new { status = "ok", saved = label, count = _checkpoints.Count });
                    }
                case "undo":
                    {
                        if (ReferenceEquals(workspace.Project, _currentProject) && workspace.CanUndo)
                        {
                            workspace.Undo(); _currentProject = workspace.Project;
                            if (_checkpoints.Count > 0 && _checkpoints[^1].Label.StartsWith("edit_clip[", StringComparison.Ordinal))
                                _checkpoints.RemoveAt(_checkpoints.Count - 1);
                            return McpContent(new { status = "ok", restored = "project_undo", remaining_checkpoints = _checkpoints.Count });
                        }
                        if (_checkpoints.Count == 0) throw new InvalidOperationException("Kein Checkpoint vorhanden.");
                        var last = _checkpoints[^1];
                        _checkpoints.RemoveAt(_checkpoints.Count - 1);
                        if (last.Label.StartsWith("edit_clip[", StringComparison.Ordinal) && ReferenceEquals(workspace.Project, _currentProject) && workspace.CanUndo)
                        { workspace.Undo(); _currentProject = workspace.Project; }
                        else { _currentProject = last.Snapshot; workspace.SetProject(_currentProject); }
                        return McpContent(new { status = "ok", restored = last.Label, remaining_checkpoints = _checkpoints.Count });
                    }
                case "redo":
                    {
                        if (!ReferenceEquals(workspace.Project, _currentProject) || !workspace.CanRedo)
                            throw new InvalidOperationException("Kein Clip-Projektschritt zum Wiederholen.");
                        workspace.Redo(); _currentProject = workspace.Project;
                        return McpContent(new { status = "ok", restored = "redo" });
                    }
                case "list":
                    return McpContent(new
                    {
                        count = _checkpoints.Count,
                        checkpoints = _checkpoints.Select((c, i) => new { index = i, label = c.Label, timestamp_utc = c.TimestampUtc })
                    });
                default:
                    throw new ArgumentException($"Unbekannte Checkpoint-Aktion: {action}");
            }
        }

        private AudioAnalysisResult AnalyzeTarget(JsonElement args)
        {
            var target = args.TryGetProperty("target", out var t) ? t.GetString()?.ToLowerInvariant() ?? "mixdown" : "mixdown";
            if (target == "file")
            {
                var path = args.GetProperty("path").GetString() ?? throw new ArgumentException("path fehlt");
                using var doc = AudioDocument.Load(path);
                return AudioAnalysis.Analyze(doc);
            }

            EnsureProject();
            if (target == "track")
            {
                var idx = args.GetProperty("track_index").GetInt32();
                if (idx < 0 || idx >= _currentProject!.Tracks.Count)
                    throw new ArgumentOutOfRangeException(nameof(args), "track_index out of range");
                var isolated = _currentProject.IsolateTrack(_currentProject.Tracks[idx]);
                return AnalyzeProjectStreaming(isolated);
            }

            return AnalyzeProjectStreaming(_currentProject!);
        }

        private static AudioAnalysisResult AnalyzeProjectStreaming(MultitrackProject project)
        {
            var tempWav = Path.Combine(Path.GetTempPath(), $"wavebench_analyze_{Guid.NewGuid():N}.wav");
            try
            {
                BlockMixdownRenderer.WriteWave(project.Snapshot(), tempWav, CancellationToken.None);
                using var doc = AudioDocument.Load(tempWav);
                return AudioAnalysis.Analyze(doc);
            }
            finally
            {
                try { if (File.Exists(tempWav)) File.Delete(tempWav); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }

        private object ToolAnalyzeAudio(JsonElement args) => McpContent(AnalyzeTarget(args));

        private async Task<object> ToolImportMidi(JsonElement args)
        {
            var path = args.GetProperty("path").GetString() ?? throw new ArgumentException("path fehlt");
            if (!File.Exists(path)) throw new FileNotFoundException($"MIDI-Datei nicht gefunden: {path}");

            var (notes, bpm) = MidiFileCodec.Read(path);
            if (!args.TryGetProperty("instrument_name", out var instProp) || string.IsNullOrWhiteSpace(instProp.GetString()))
            {
                return McpContent(new { status = "ok", bpm = Math.Round(bpm, 2), note_count = notes.Count, notes = notes.Take(64) });
            }

            var instrumentName = instProp.GetString()!;
            var catalog = Vst3InstrumentCatalog.LoadCache();
            if (catalog.Count == 0) catalog = Vst3InstrumentCatalog.Scan();
            var descriptor = catalog.FirstOrDefault(i => i.Name.Contains(instrumentName, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException($"VST3-Instrument nicht gefunden: {instrumentName}");

            EnsureProject();
            var startBar = args.TryGetProperty("start_bar", out var sb) ? sb.GetDouble() : 1.0;
            var trackName = args.TryGetProperty("track_name", out var tn) ? tn.GetString() : Path.GetFileNameWithoutExtension(path);
            var outPath = Path.Combine(Path.GetTempPath(), $"WaveBench_Midi_{Guid.NewGuid():N}.wav");

            var renderedSamples = await Task.Run(() =>
            {
                var module = Vst3ModulePool.GetOrLoad(descriptor.Path);
                var classInfo = Vst3EffectCatalog.ResolveClassInfo(module, descriptor.ClassInfo.ClassId);
                using var plugin = module.CreatePlugin(classInfo, _currentProject!.SampleRate, 512);
                var totalSec = (float)(notes.Count > 0 ? notes.Max(n => n.StartSeconds + n.DurationSeconds) + 1.0 : 2.0);
                return Vst3OfflineRenderer.RenderInstrumentNotes(plugin, _currentProject.SampleRate, notes, totalSec);
            }).ConfigureAwait(false);
            using var doc = AudioDocument.FromSamples(renderedSamples, 2, _currentProject!.SampleRate, Path.GetFileName(outPath));
            doc.SaveAsWave(outPath);
            var loaded = AudioDocument.Load(outPath);
            _loadedDocuments[outPath] = loaded;

            string? createdTrackId = null;
            await SharedProjectMutationAsync(() =>
            {
                var workspace = MutationWorkspace();
                var startFrame = Math.Max(0, (long)Math.Round(Math.Max(0, startBar - 1.0) * workspace.Project.FramesPerBeat * 4.0));
                workspace.ExecuteProject(new("place_clip", null,
                    Payload: new ProjectWorkspace.PlaceClipPayload(
                        loaded,
                        startFrame,
                        Instrument: descriptor,
                        InstrumentBpm: bpm,
                        InstrumentCustomNotes: JsonSerializer.Serialize(notes, _jsonOptions),
                        TrackName: trackName ?? descriptor.DisplayName)));
                var created = workspace.Project.Tracks[^1];
                createdTrackId = created.Id.ToString();
                if (ReferenceEquals(workspace, _projectSession?.SharedWorkspace))
                    _projectSession!.AddDocument(loaded);
                return true;
            }).ConfigureAwait(false);

            return McpContent(new { status = "ok", track_id = createdTrackId, audio_path = outPath, bpm = Math.Round(bpm, 2), note_count = notes.Count });
        }

        private object ToolExportMidi(JsonElement args)
        {
            var path = args.GetProperty("path").GetString() ?? throw new ArgumentException("path fehlt");
            var bpm = args.TryGetProperty("bpm", out var b) ? b.GetDouble() : (_currentProject?.Bpm ?? 120.0);
            IReadOnlyList<MidiNoteEvent> notes = Array.Empty<MidiNoteEvent>();

            if (args.TryGetProperty("track_index", out var ti))
            {
                EnsureProject();
                var idx = ti.GetInt32();
                var track = _currentProject!.Tracks[idx];
                if (!string.IsNullOrWhiteSpace(track.InstrumentCustomNotes))
                    notes = JsonSerializer.Deserialize<List<MidiNoteEvent>>(track.InstrumentCustomNotes, _jsonOptions) ?? new();
            }
            if (notes.Count == 0)
            {
                var beat = 60.0 / bpm;
                notes = [new MidiNoteEvent(36, 0.9f, 0, beat), new MidiNoteEvent(48, 0.85f, beat, beat)];
            }

            MidiFileCodec.Write(path, notes, bpm);
            return McpContent(new { status = "ok", path = Path.GetFullPath(path), bpm, note_count = notes.Count });
        }

        private object ToolSmartEditAudio(JsonElement args)
        {
            var path = args.GetProperty("path").GetString() ?? throw new ArgumentException("path fehlt");
            var op = args.GetProperty("operation").GetString()?.ToLowerInvariant() ?? throw new ArgumentException("operation fehlt");
            using var doc = AudioDocument.Load(path);
            doc.EnsureMaterialized();
            var samples = (float[])doc.Samples.Clone();

            switch (op)
            {
                case "detect_silence":
                    {
                        var threshold = args.TryGetProperty("threshold_db", out var th) ? th.GetDouble() : -45.0;
                        var regions = SmartAudioEditor.DetectSilenceRegions(samples, doc.Channels, doc.SampleRate, threshold);
                        return McpContent(new { status = "ok", count = regions.Count, regions });
                    }
                case "detect_transients":
                    {
                        var sens = args.TryGetProperty("sensitivity", out var s) ? s.GetDouble() : 0.35;
                        var transients = SmartAudioEditor.DetectTransients(samples, doc.Channels, doc.SampleRate, sens);
                        return McpContent(new { status = "ok", count = transients.Count, frames = transients });
                    }
                case "auto_slice":
                    {
                        var sens = args.TryGetProperty("sensitivity", out var s) ? s.GetDouble() : 0.35;
                        var outDir = args.TryGetProperty("output_path", out var opath) ? opath.GetString() : Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileNameWithoutExtension(path) + "_slices");
                        Directory.CreateDirectory(outDir!);
                        var slices = SmartAudioEditor.SliceAtTransients(samples, doc.Channels, doc.SampleRate, sens);
                        var written = new List<string>();
                        foreach (var slice in slices)
                        {
                            using var sdoc = AudioDocument.FromSamples(slice.Samples, doc.Channels, doc.SampleRate, $"slice_{slice.Index:D3}.wav");
                            var target = Path.Combine(outDir!, $"slice_{slice.Index:D3}.wav");
                            sdoc.SaveAsWave(target);
                            written.Add(target);
                        }
                        return McpContent(new { status = "ok", slice_count = slices.Count, files = written });
                    }
                case "crossfade_loop":
                    {
                        var cfMs = args.TryGetProperty("crossfade_ms", out var cf) ? cf.GetDouble() : 25.0;
                        var outPath = args.TryGetProperty("output_path", out var opath) ? opath.GetString()! : Path.ChangeExtension(path, null) + "_loop.wav";
                        var looped = SmartAudioEditor.CreateCrossfadeLoop(samples, doc.Channels, (int)(doc.SampleRate * cfMs / 1000.0));
                        using var ldoc = AudioDocument.FromSamples(looped, doc.Channels, doc.SampleRate, Path.GetFileName(outPath));
                        ldoc.SaveAsWave(outPath);
                        return McpContent(new { status = "ok", output_path = outPath });
                    }
                case "normalize":
                    {
                        var targetDb = args.TryGetProperty("target_peak_db", out var tp) ? tp.GetDouble() : -1.0;
                        var outPath = args.TryGetProperty("output_path", out var opath) ? opath.GetString()! : Path.ChangeExtension(path, null) + "_norm.wav";
                        SmartAudioEditor.NormalizeToPeakDb(samples, targetDb);
                        using var ndoc = AudioDocument.FromSamples(samples, doc.Channels, doc.SampleRate, Path.GetFileName(outPath));
                        ndoc.SaveAsWave(outPath);
                        return McpContent(new { status = "ok", output_path = outPath, target_peak_db = targetDb });
                    }
                case "analyze_loop":
                    {
                        double? manualBpm = args.TryGetProperty("bpm", out var bp) ? bp.GetDouble() : null;
                        long? manualDownbeat = args.TryGetProperty("downbeat_frame", out var db) ? db.GetInt64() : null;
                        var beatsPerBar = args.TryGetProperty("beats_per_bar", out var bpb) ? bpb.GetInt32() : 4;
                        var result = LoopAnalyzer.Analyze(samples, doc.Channels, doc.SampleRate, manualBpm, manualDownbeat, beatsPerBar);
                        return McpContent(new
                        {
                            status = "ok",
                            category = result.Category.ToString(),
                            bpm = result.Bpm,
                            tempo_confidence = result.TempoConfidence,
                            alternative_bpms = result.AlternativeBpms,
                            beats_per_bar = result.BeatsPerBar,
                            downbeat_frame = result.DownbeatFrame,
                            downbeat_ms = result.DownbeatFrame * 1000.0 / doc.SampleRate,
                            phase_confidence = result.PhaseConfidence,
                            estimated_key = result.EstimatedKey,
                            key_confidence = result.KeyConfidence,
                            validation_status = result.ValidationStatus.ToString(),
                            candidates = result.Candidates,
                            notes = result.Notes
                        });
                    }
                case "extract_loops":
                    {
                        var bars = args.TryGetProperty("bars", out var br) ? br.GetInt32() : 4;
                        double? manualBpm = args.TryGetProperty("bpm", out var bp) ? bp.GetDouble() : null;
                        long? manualDownbeat = args.TryGetProperty("downbeat_frame", out var db) ? db.GetInt64() : null;
                        double? targetBpm = args.TryGetProperty("target_bpm", out var tb) ? tb.GetDouble() : null;
                        var beatsPerBar = args.TryGetProperty("beats_per_bar", out var bpb) ? bpb.GetInt32() : 4;
                        var fadeMs = args.TryGetProperty("crossfade_ms", out var cf) ? cf.GetDouble() : 4.0;
                        var outDir = args.TryGetProperty("output_path", out var opath) ? opath.GetString() : null;

                        var loops = LoopAnalyzer.ExtractAndValidateAllLoops(
                            samples, doc.Channels, doc.SampleRate, bars, manualBpm, manualDownbeat, targetBpm, beatsPerBar, fadeMs);
                        var first = loops[0];

                        var savedPaths = new List<string>();
                        if (!string.IsNullOrWhiteSpace(outDir))
                        {
                            if (outDir.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
                            {
                                using var outDoc = AudioDocument.FromSamples(first.StereoSamples, first.Channels, first.SampleRate, Path.GetFileName(outDir));
                                outDoc.SaveAsWave(outDir, 24);
                                savedPaths.Add(outDir);
                            }
                            else
                            {
                                Directory.CreateDirectory(outDir);
                                var baseName = Path.GetFileNameWithoutExtension(path);
                                for (var i = 0; i < loops.Count; i++)
                                {
                                    var lp = loops[i];
                                    var p = Path.Combine(outDir, $"{baseName}_{lp.TargetBpm:0.##}bpm_{bars}bars_L{i + 1:00}.wav");
                                    using var outDoc = AudioDocument.FromSamples(lp.StereoSamples, lp.Channels, lp.SampleRate, Path.GetFileName(p));
                                    outDoc.SaveAsWave(p, 24);
                                    savedPaths.Add(p);
                                }
                            }
                        }

                        return McpContent(new
                        {
                            status = "ok",
                            loop_count = loops.Count,
                            validated_count = loops.Count(l => l.Validation.Status == LoopValidationStatus.Validated),
                            output_path = savedPaths.FirstOrDefault(),
                            output_paths = savedPaths,
                            bars = first.BarCount,
                            source_bpm = first.SourceBpm,
                            target_bpm = first.TargetBpm,
                            downbeat_frame = first.DownbeatFrame,
                            expected_frames = first.ExpectedFrames,
                            validation = new
                            {
                                status = first.Validation.Status.ToString(),
                                actual_frames = first.Validation.ActualFrames,
                                expected_frames = first.Validation.ExpectedFrames,
                                drift_32_reps_frames = first.Validation.MaxDriftOver32RepsFrames,
                                max_boundary_jump = first.Validation.MaxBoundaryJump,
                                clipping_samples = first.Validation.ClippingSamples,
                                tempo_confidence = first.Validation.TempoConfidence,
                                phase_confidence = first.Validation.PhaseConfidence,
                                issues = first.Validation.Issues
                            },
                            loops = loops.Select((l, idx) => new
                            {
                                index = idx + 1,
                                downbeat_frame = l.DownbeatFrame,
                                validation_status = l.Validation.Status.ToString(),
                                drift_32_reps_frames = l.Validation.MaxDriftOver32RepsFrames,
                                output_path = idx < savedPaths.Count ? savedPaths[idx] : null
                            })
                        });
                    }
                case "validate_loop":
                    {
                        var bars = args.TryGetProperty("bars", out var br) ? br.GetInt32() : 4;
                        var beatsPerBar = args.TryGetProperty("beats_per_bar", out var bpb) ? bpb.GetInt32() : 4;
                        var analysis = LoopAnalyzer.Analyze(samples, doc.Channels, doc.SampleRate,
                            args.TryGetProperty("bpm", out var bp) ? bp.GetDouble() : null,
                            null, beatsPerBar);
                        var bpm = analysis.Bpm ?? throw new ArgumentException("BPM konnte nicht bestimmt werden; bitte bpm angeben.");
                        var report = LoopAnalyzer.ValidateLoopBuffer(samples, doc.Channels, doc.SampleRate, bpm, beatsPerBar, bars,
                            analysis.TempoConfidence, analysis.PhaseConfidence);
                        return McpContent(new
                        {
                            status = "ok",
                            bpm,
                            bars,
                            validation = new
                            {
                                status = report.Status.ToString(),
                                actual_frames = report.ActualFrames,
                                expected_frames = report.ExpectedFrames,
                                drift_32_reps_frames = report.MaxDriftOver32RepsFrames,
                                max_boundary_jump = report.MaxBoundaryJump,
                                clipping_samples = report.ClippingSamples,
                                tempo_confidence = report.TempoConfidence,
                                phase_confidence = report.PhaseConfidence,
                                issues = report.Issues
                            }
                        });
                    }
                default:
                    throw new ArgumentException($"Unbekannte Operation: {op}");
            }
        }

        private async Task<object> ToolSampleFactoryBatch(JsonElement args)
        {
            var action = args.GetProperty("action").GetString()?.ToLowerInvariant() ?? throw new ArgumentException("action fehlt");
            if (action == "inventory")
            {
                var forceReprobe = args.TryGetProperty("force_reprobe", out var fr) && fr.GetBoolean();
                var inv = forceReprobe
                    ? await PresetInventoryScanner.ScanAsync(forceReprobe: true).ConfigureAwait(false)
                    : PresetInventoryStore.Load();
                return McpContent(new
                {
                    status = "ok",
                    schema_version = inv.SchemaVersion,
                    generated_utc = inv.GeneratedUtc,
                    instrument_count = inv.Instruments.Count,
                    entry_count = inv.Instruments.Sum(i => i.Entries.Count),
                    instruments = inv.Instruments.Select(i => new
                    {
                        i.InstrumentName,
                        i.Status,
                        i.ProgramChangeEffective,
                        i.PresetFileOnly,
                        i.ErrorMessage,
                        entry_count = i.Entries.Count,
                        buckets = i.Entries.Select(e => e.Bucket).Where(b => !string.IsNullOrWhiteSpace(b)).Distinct().ToArray()
                    })
                });
            }

            var dir = args.TryGetProperty("output_directory", out var od) ? od.GetString() : null;
            if (string.IsNullOrWhiteSpace(dir)) throw new ArgumentException("output_directory fehlt");
            var overwrite = args.TryGetProperty("overwrite", out var ov) && ov.GetBoolean();
            var useLibrary = args.TryGetProperty("use_library", out var ul) && ul.GetBoolean();
            var library = new SampleLibrary(_librarySettings ?? AppSettings.Load().SampleLibrary ?? new());
            if (useLibrary && action != "filter")
            {
                if (!Directory.Exists(library.LocalRoot)) throw new DirectoryNotFoundException("ROOT_UNAVAILABLE");
                dir = SampleLibrary.SafePath(library.LocalRoot, "Generated/" + DateTime.Now.ToString("yyyy-MM-dd_HHmmss"));
            }

            if (action == "filter")
            {
                var style = args.TryGetProperty("style", out var st) ? st.GetString() : null;
                var role = args.TryGetProperty("role", out var rl) ? rl.GetString() : null;
                var bucket = args.TryGetProperty("bucket", out var bk) ? bk.GetString() : null;
                var register = args.TryGetProperty("register", out var rg) ? rg.GetString() : null;
                int? bars = args.TryGetProperty("bars", out var br) && br.TryGetInt32(out var brVal) ? brVal : null;
                var text = args.TryGetProperty("text", out var tx) ? tx.GetString() : null;
                int? limit = args.TryGetProperty("limit", out var lm) && lm.TryGetInt32(out var lmVal) ? lmVal : null;
                int? randomSeed = args.TryGetProperty("random_seed", out var rs) && rs.TryGetInt32(out var rsVal) ? rsVal : null;
                double? minBpm = args.TryGetProperty("min_bpm", out var mb) ? mb.GetDouble() : null;
                double? maxBpm = args.TryGetProperty("max_bpm", out var xb) ? xb.GetDouble() : null;
                var key = args.TryGetProperty("key", out var ky) ? ky.GetString() : null;
                var validatedOnly = args.TryGetProperty("validated_only", out var vo) && vo.GetBoolean();
                var matches = SampleFactory.FilterLibrary(dir, style, role, minBpm, maxBpm, key, validatedOnly, bucket, register, bars, text, limit, randomSeed);
                return McpContent(new { status = "ok", count = matches.Count, entries = matches });
            }

            var jobs = new List<SampleFactoryJob>();
            if (args.TryGetProperty("jobs", out var jobsArr) && jobsArr.ValueKind == JsonValueKind.Array)
            {
                var idx = 0;
                foreach (var j in jobsArr.EnumerateArray())
                {
                    idx++;
                    var id = j.TryGetProperty("id", out var idP) ? idP.GetString() ?? $"job_{idx}" : $"job_{idx}";
                    var inst = j.GetProperty("instrument_name").GetString()!;
                    var fileName = j.GetProperty("output_file_name").GetString()!;
                    var role = j.TryGetProperty("role", out var rP) ? rP.GetString() ?? "synth" : "synth";
                    var style = j.TryGetProperty("style", out var sP) ? sP.GetString() ?? "generic" : "generic";
                    var bpm = j.TryGetProperty("bpm", out var bP) ? bP.GetDouble() : 120.0;
                    var key = j.TryGetProperty("key", out var kP) ? kP.GetString() : null;
                    InstrumentPattern? pat = j.TryGetProperty("pattern", out var pP) && Enum.TryParse<InstrumentPattern>(pP.GetString(), out var parsed) ? parsed : null;
                    int? presetIndex = j.TryGetProperty("preset_index", out var piP) && piP.TryGetInt32(out var piVal) ? piVal : null;
                    string? presetPath = j.TryGetProperty("preset_path", out var ppP) ? ppP.GetString() : null;
                    string? programName = j.TryGetProperty("program_name", out var pnP) ? pnP.GetString() : null;
                    string? bucket = j.TryGetProperty("bucket", out var bkP) ? bkP.GetString() : null;
                    string? register = j.TryGetProperty("register", out var rgP) ? rgP.GetString() : null;
                    int? bars = j.TryGetProperty("bars", out var brP) && brP.TryGetInt32(out var brVal) ? brVal : null;
                    jobs.Add(new SampleFactoryJob(id, inst, fileName, role, style, bpm, key, pat,
                        PresetIndex: presetIndex, PresetPath: presetPath, ProgramName: programName, Bucket: bucket, Register: register, Bars: bars));
                }
            }

            if (action == "plan")
            {
                var plan = SampleFactory.BuildPlan(dir, jobs, overwrite);
                return McpContent(new { status = "ok", plan });
            }
            if (action == "execute")
            {
                var report = await SampleFactory.ExecuteBatchWithReportAsync(dir, jobs, overwrite).ConfigureAwait(false);
                var stored = new List<LibrarySaveResult>();
                if (useLibrary && report.Accepted.Count > 0)
                    stored.AddRange(await library.SaveBatchAsync(dir, report.Accepted).ConfigureAwait(false));
                return McpContent(new
                {
                    status = "ok",
                    rendered_count = report.Accepted.Count,
                    rejected_count = report.Rejected.Count,
                    skipped_existing = report.SkippedExisting,
                    rejection_report_path = report.RejectionReportPath,
                    entries = report.Accepted,
                    library_results = stored
                });
            }
            throw new ArgumentException($"Unbekannte Aktion: {action}");
        }

        private object ToolSearchSamples(JsonElement args)
        {
            var dir = args.GetProperty("directory").GetString() ?? throw new ArgumentException("directory fehlt");
            var bucket = args.TryGetProperty("bucket", out var bk) ? bk.GetString() : null;
            var role = args.TryGetProperty("role", out var rl) ? rl.GetString() : null;
            var style = args.TryGetProperty("style", out var st) ? st.GetString() : null;
            var key = args.TryGetProperty("key", out var ky) ? ky.GetString() : null;
            var register = args.TryGetProperty("register", out var rg) ? rg.GetString() : null;
            int? bars = args.TryGetProperty("bars", out var br) && br.TryGetInt32(out var brVal) ? brVal : null;
            double? minBpm = args.TryGetProperty("min_bpm", out var mb) ? mb.GetDouble() : null;
            double? maxBpm = args.TryGetProperty("max_bpm", out var xb) ? xb.GetDouble() : null;
            var text = args.TryGetProperty("text", out var tx) ? tx.GetString() : null;
            var validatedOnly = args.TryGetProperty("validated_only", out var vo) && vo.GetBoolean();
            int? limit = args.TryGetProperty("limit", out var lm) && lm.TryGetInt32(out var lmVal) ? lmVal : 25;
            int? randomSeed = args.TryGetProperty("random_seed", out var rs) && rs.TryGetInt32(out var rsVal) ? rsVal : null;

            var hits = SampleFactory.SearchLibrary(dir, bucket, role, style, minBpm, maxBpm, key, register, bars, text, validatedOnly, limit, randomSeed);
            return McpContent(new { status = "ok", count = hits.Count, results = hits });
        }

        private object ToolGetMusicSkill(JsonElement args)
        {
            var skill = args.TryGetProperty("skill", out var s) ? s.GetString() ?? "list" : "list";
            var baseDir = Path.Combine(AppContext.BaseDirectory, "skills", "music");
            if (!Directory.Exists(baseDir))
                baseDir = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "skills", "music"));

            if (!Directory.Exists(baseDir))
                throw new DirectoryNotFoundException("Verzeichnis skills/music nicht gefunden.");

            if (skill.Equals("list", StringComparison.OrdinalIgnoreCase))
            {
                var files = Directory.GetFiles(baseDir, "*.md")
                    .Select(Path.GetFileNameWithoutExtension)
                    .Where(n => !string.Equals(n, "README", StringComparison.OrdinalIgnoreCase))
                    .ToArray();
                return McpContent(new { status = "ok", skills = files });
            }

            var safeName = Path.GetFileNameWithoutExtension(skill);
            var skillPath = Path.Combine(baseDir, safeName + ".md");
            if (!File.Exists(skillPath)) throw new FileNotFoundException($"Skill nicht gefunden: {safeName}");
            return McpContent(new { status = "ok", skill = safeName, markdown = File.ReadAllText(skillPath) });
        }

        private object ToolEvaluateMixQuality(JsonElement args)
        {
            var metrics = AnalyzeTarget(args);
            var genre = args.TryGetProperty("genre", out var g) ? g.GetString() ?? "Italo-Disco" : "Italo-Disco";
            var iteration = args.TryGetProperty("iteration", out var it) ? it.GetInt32() : 1;
            var assessment = CreativeQualityControl.Evaluate(metrics, genre, iteration);
            return McpContent(assessment);
        }

        private void EnsureProject()
        {
            if (!_hasPrivateProject && _projectSession != null)
            {
                _currentProject = _projectSession.CurrentProject;
            }
            if (_currentProject == null)
                throw new InvalidOperationException("Kein aktives Projekt. Bitte zuerst 'create_project' aufrufen.");
        }

        private static object McpContent(object payload)
        {
            var text = payload is string s ? s : JsonSerializer.Serialize(payload, new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                WriteIndented = true
            });
            return new
            {
                content = new[] { new { type = "text", text = text } }
            };
        }

        private static bool IsNotification(object? id)
        {
            if (id is null) return true;
            if (id is JsonElement elem)
            {
                return elem.ValueKind == JsonValueKind.Null || elem.ValueKind == JsonValueKind.Undefined;
            }
            if (id is string s) return string.IsNullOrEmpty(s);
            return false;
        }

        private JsonRpcResponse CreateErrorResponse(object? id, int code, string message)
        {
            return new JsonRpcResponse
            {
                Id = id,
                Error = new JsonRpcError { Code = code, Message = message }
            };
        }

        private async Task<object> ToolAuditionInstrumentPresets(JsonElement args)
        {
            var instName = args.GetProperty("instrument_name").GetString() ?? throw new ArgumentException("instrument_name fehlt");
            var cached = LoadOrScanInstruments();
            var descriptor = cached.FirstOrDefault(i => i.Name.Contains(instName, StringComparison.OrdinalIgnoreCase) ||
                                                        i.DisplayName.Contains(instName, StringComparison.OrdinalIgnoreCase))
                ?? throw new FileNotFoundException($"Kein VST3-Instrument gefunden, das zu '{instName}' passt.");

            var startIndex = args.TryGetProperty("start_index", out var si) && si.ValueKind == JsonValueKind.Number ? si.GetInt32() : 0;
            var maxPrograms = args.TryGetProperty("max_programs", out var mp) && mp.ValueKind == JsonValueKind.Number ? mp.GetInt32() : 16;
            var includePresets = !args.TryGetProperty("include_vstpresets", out var ip) || ip.GetBoolean();
            var sampleRate = _currentProject?.SampleRate > 0 ? _currentProject.SampleRate : 48000;

            var jobResult = await VstJobRunner.RunAsync(new VstJobRequest
            {
                Kind = "audition_instrument",
                PluginPath = descriptor.Path,
                ClassId = descriptor.ClassInfo.ClassId,
                PluginName = descriptor.Name,
                Vendor = descriptor.Vendor,
                SampleRate = sampleRate,
                StartIndex = startIndex,
                MaxPrograms = maxPrograms,
                IncludePresets = includePresets
            });

            if (!jobResult.Success)
            {
                return McpContent(new
                {
                    instrument = descriptor.Name,
                    loadable = false,
                    probe_warning = jobResult.Error ?? $"Auditioning failed for '{descriptor.Name}'. Please choose a different instrument.",
                    probed_programs = Array.Empty<object>(),
                    probed_vstpresets = Array.Empty<object>()
                });
            }

            var parsed = JsonSerializer.Deserialize<JsonElement>(jobResult.ResultJson ?? "{}");
            return McpContent(parsed);
        }

        private object ToolListVstEffects(JsonElement args)
        {
            var filter = args.TryGetProperty("filter", out var f) ? f.GetString() : null;
            var category = args.TryGetProperty("category", out var c) ? c.GetString() : null;
            var scan = args.TryGetProperty("scan", out var sc) && sc.ValueKind == JsonValueKind.True;

            var cached = LoadOrScanEffects(scan);
            if (!string.IsNullOrWhiteSpace(filter))
            {
                cached = cached.Where(i => i.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                                           i.Vendor.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                                           i.DisplayName.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();
            }

            var items = cached.Select(fx =>
            {
                var roles = ClassifyEffectRoles(fx);
                var presets = VstAudioProbe.DiscoverPresets(fx.Name, fx.Vendor, maxResults: 10);
                return new
                {
                    name = fx.Name,
                    vendor = fx.Vendor,
                    displayName = fx.DisplayName,
                    subCategories = fx.SubCategories,
                    role_hints = roles,
                    vstpreset_count = presets.Count,
                    vstpresets_sample = presets.Select(p => new { p.Name, p.Category, p.Path }).ToArray()
                };
            }).Where(item => string.IsNullOrWhiteSpace(category) ||
                             item.role_hints.Any(r => r.Contains(category, StringComparison.OrdinalIgnoreCase))).ToList();

            return McpContent(new
            {
                message = $"Katalog enthaelt {items.Count} VST3-Effekt(e).",
                count = items.Count,
                effects = items
            });
        }

        private async Task<object> ToolAuditionEffect(JsonElement args)
        {
            var effectName = args.GetProperty("effect_name").GetString() ?? throw new ArgumentException("effect_name fehlt");
            var presetPath = args.TryGetProperty("preset_path", out var pp) ? pp.GetString() : null;
            var cached = LoadOrScanEffects();
            var descriptor = cached.FirstOrDefault(i => i.Name.Contains(effectName, StringComparison.OrdinalIgnoreCase) ||
                                                        i.DisplayName.Contains(effectName, StringComparison.OrdinalIgnoreCase))
                ?? throw new FileNotFoundException($"Kein VST3-Effekt gefunden, der zu '{effectName}' passt.");

            var sampleRate = _currentProject?.SampleRate > 0 ? _currentProject.SampleRate : 48000;
            var jobResult = await VstJobRunner.RunAsync(new VstJobRequest
            {
                Kind = "audition_effect",
                PluginPath = descriptor.Path,
                ClassId = descriptor.ClassInfo.ClassId,
                PluginName = descriptor.Name,
                Vendor = descriptor.Vendor,
                SampleRate = sampleRate,
                PresetPath = presetPath
            });

            if (!jobResult.Success)
            {
                return McpContent(new
                {
                    effect = descriptor.Name,
                    loadable = false,
                    probe_warning = jobResult.Error ?? $"Effect auditioning failed for '{descriptor.Name}'. Please choose a different effect."
                });
            }

            var parsed = JsonSerializer.Deserialize<JsonElement>(jobResult.ResultJson ?? "{}");
            return McpContent(parsed);
        }

        private object ToolGetTrackMidiNotes(JsonElement args)
        {
            EnsureProject();
            var project = _currentProject!;
            var trackQuery = args.GetProperty("track").GetString() ?? throw new ArgumentException("track fehlt");
            int? startBar = args.TryGetProperty("start_bar", out var sb) && sb.ValueKind == JsonValueKind.Number ? sb.GetInt32() : null;
            int? endBar = args.TryGetProperty("end_bar", out var eb) && eb.ValueKind == JsonValueKind.Number ? eb.GetInt32() : null;
            double quantizeBeats = args.TryGetProperty("quantize_beats", out var qb) && qb.ValueKind == JsonValueKind.Number ? qb.GetDouble() : 0.25;

            MultitrackTrack? track = null;
            if (Guid.TryParse(trackQuery, out var trackGuid))
                track = project.Tracks.FirstOrDefault(t => t.Id == trackGuid);

            track ??= project.Tracks.FirstOrDefault(t => string.Equals(t.Name, trackQuery, StringComparison.OrdinalIgnoreCase))
                   ?? project.Tracks.FirstOrDefault(t => t.Name.Contains(trackQuery, StringComparison.OrdinalIgnoreCase));

            if (track is null)
            {
                var midiTrackNames = project.Tracks
                    .Where(t => t.IsInstrumentTrack || !string.IsNullOrWhiteSpace(t.InstrumentCustomNotes))
                    .Select(t => $"'{t.Name}'")
                    .ToArray();
                var available = midiTrackNames.Length > 0
                    ? string.Join(", ", midiTrackNames)
                    : "keine MIDI-Spuren vorhanden";
                throw new KeyNotFoundException($"Track '{trackQuery}' not found. Available MIDI tracks: {available}");
            }

            var noteBpm = track.InstrumentBpm ?? project.Bpm;
            var effectiveBpm = noteBpm > 0 ? noteBpm : 120.0;
            IReadOnlyList<MidiBeatNote> notes;

            if (!string.IsNullOrWhiteSpace(track.InstrumentCustomNotes))
            {
                notes = MidiTrackAnalyzer.ParseTrackNotes(track.InstrumentCustomNotes, effectiveBpm);
            }
            else if (track.InstrumentPattern is { } pat && pat != InstrumentPattern.CustomNotes)
            {
                var beatSec = 60.0 / effectiveBpm;
                var patNotes = Vst3OfflineRenderer.GetPatternNotes(pat, effectiveBpm, out _);
                notes = patNotes
                    .Select(n => new MidiBeatNote(n.Pitch, n.StartSeconds / beatSec, n.DurationSeconds / beatSec))
                    .ToList();
            }
            else
            {
                notes = Array.Empty<MidiBeatNote>();
            }

            var analysis = MidiTrackAnalyzer.Analyze(track.Name, project.Bpm, notes, startBar, endBar, quantizeBeats);
            return McpContent(analysis);
        }

        private object ToolListCuratedPresets(JsonElement args)
        {
            var category = args.TryGetProperty("category", out var catEl) ? catEl.GetString() : null;
            var catalogPath = args.TryGetProperty("catalog_path", out var cpEl) ? cpEl.GetString() : null;

            var catalog = File.Exists(string.IsNullOrWhiteSpace(catalogPath) ? PresetCatalogStore.DefaultCatalogPath : catalogPath)
                ? PresetCatalogStore.Load(catalogPath)
                : (Directory.Exists(PresetCatalogStore.DefaultSchlagerDirectory)
                    ? PresetCatalogStore.SyncFromFolders(catalogPath: catalogPath)
                    : new CuratedPresetCatalog("1.0", Array.Empty<CuratedPresetEntry>()));

            var filtered = PresetCatalogStore.FilterByCategory(catalog, category);
            var compact = filtered.Select(p => new
            {
                id = p.Id,
                name = p.Name,
                category = p.Category,
                plugin_name = p.PluginName,
                character = p.Character,
                note_map = p.NoteMap
            }).ToArray();

            return McpContent(new
            {
                version = catalog.Version,
                total = compact.Length,
                presets = compact
            });
        }

        private async Task<object> ToolLoadVstPresetAsync(JsonElement args)
        {
            EnsureProject();
            var project = _currentProject!;

            var trackQuery = args.GetProperty("track_id").GetString() ?? throw new ArgumentException("track_id fehlt");
            var presetId = args.GetProperty("preset_id").GetString() ?? throw new ArgumentException("preset_id fehlt");
            var catalogPath = args.TryGetProperty("catalog_path", out var cpEl) ? cpEl.GetString() : null;
            var presetsBaseDir = args.TryGetProperty("presets_base_dir", out var pbEl) ? pbEl.GetString() : null;

            MultitrackTrack? track = null;
            if (Guid.TryParse(trackQuery, out var tidGuid))
                track = project.Tracks.FirstOrDefault(t => t.Id == tidGuid);
            track ??= project.Tracks.FirstOrDefault(t => string.Equals(t.Name, trackQuery, StringComparison.OrdinalIgnoreCase))
                   ?? throw new KeyNotFoundException($"Spur '{trackQuery}' nicht gefunden.");

            var catalog = PresetCatalogStore.Load(catalogPath);
            var entry = PresetCatalogStore.FindById(catalog, presetId)
                ?? throw new KeyNotFoundException($"Preset '{presetId}' not found in preset_catalog.json. Available: {(catalog.Presets.Count == 0 ? "none" : string.Join(", ", catalog.Presets.Select(p => p.Id)))}");

            var presetFilePath = PresetCatalogStore.ResolvePresetFilePath(entry, presetsBaseDir);
            if (!File.Exists(presetFilePath))
                throw new FileNotFoundException($"Preset-Datei nicht gefunden: {presetFilePath}", presetFilePath);

            if (string.IsNullOrWhiteSpace(entry.PluginName))
                throw new InvalidOperationException($"Preset '{entry.Id}' does not have a valid plugin_name in preset_catalog.json.");

            var instruments = LoadOrScanInstruments();
            var descriptor = instruments.FirstOrDefault(i =>
                string.Equals(i.Name, entry.PluginName, StringComparison.OrdinalIgnoreCase) ||
                i.Name.Contains(entry.PluginName, StringComparison.OrdinalIgnoreCase) ||
                i.DisplayName.Contains(entry.PluginName, StringComparison.OrdinalIgnoreCase));
            if (descriptor is null)
            {
                throw new FileNotFoundException($"VST3 instrument '{entry.PluginName}' for preset '{entry.Id}' not found. Installed: {string.Join(", ", instruments.Select(i => i.Name))}");
            }

            var sampleRate = project.SampleRate > 0 ? project.SampleRate : 44100;
            var jobResult = await VstJobRunner.RunAsync(new VstJobRequest
            {
                Kind = "load_vst_preset",
                PluginPath = descriptor.Path,
                ClassId = descriptor.ClassInfo.ClassId,
                PluginName = descriptor.Name,
                Vendor = descriptor.Vendor,
                SampleRate = sampleRate,
                PresetPath = presetFilePath
            }, timeoutMs: 60000).ConfigureAwait(false);

            if (!jobResult.Success)
                throw new InvalidOperationException(jobResult.Error ?? $"Failed to load preset '{entry.Id}'.");

            byte[]? stateBytes = null;
            if (!string.IsNullOrWhiteSpace(jobResult.ResultJson))
            {
                using var doc = JsonDocument.Parse(jobResult.ResultJson);
                if (doc.RootElement.TryGetProperty("state_base64", out var b64El) && b64El.ValueKind == JsonValueKind.String)
                {
                    var b64 = b64El.GetString();
                    if (!string.IsNullOrWhiteSpace(b64))
                        stateBytes = Convert.FromBase64String(b64);
                }
            }

            await SharedProjectMutationAsync(() =>
            {
                var workspace = MutationWorkspace();
                workspace.ExecuteProject(new("apply_instrument_preset", track.Id,
                    Payload: new ProjectWorkspace.ApplyInstrumentPresetPayload(descriptor, stateBytes, project.Bpm)));
                return true;
            }).ConfigureAwait(false);

            return McpContent(new
            {
                status = "ok",
                track_id = track.Id.ToString(),
                track_name = track.Name,
                preset_id = entry.Id,
                preset_name = entry.Name,
                category = entry.Category,
                plugin_name = descriptor.Name,
                state_bytes = stateBytes?.Length ?? 0,
                note_map = entry.NoteMap
            });
        }
    }
}