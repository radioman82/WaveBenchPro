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
        private object ToolScanSamples(JsonElement args)
        {
            var dir = args.GetProperty("directory").GetString() ?? throw new ArgumentException("directory fehlt");
            var filter = args.TryGetProperty("filter", out var f) ? f.GetString() ?? "*.wav" : "*.wav";
            var recursive = !args.TryGetProperty("recursive", out var r) || r.GetBoolean();

            if (!Directory.Exists(dir)) throw new DirectoryNotFoundException($"Verzeichnis nicht gefunden: {dir}");

            var files = Directory.EnumerateFiles(dir, filter, recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly);
            var result = new List<object>();

            double refBpm = _currentProject?.Bpm ?? 120.0;

            foreach (var file in files)
            {
                try
                {
                    using var doc = AudioDocument.Load(file);
                    var fileName = Path.GetFileName(file);
                    var bpmMatch = System.Text.RegularExpressions.Regex.Match(fileName, @"(\d{2,3})\s*bpm", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                    double? detectedBpm = bpmMatch.Success && double.TryParse(bpmMatch.Groups[1].Value, out var bVal) ? bVal : null;

                    double activeBpm = detectedBpm ?? refBpm;
                    double secPerBar = 240.0 / activeBpm;
                    double bars = Math.Round(doc.Duration.TotalSeconds / secPerBar, 2);

                    result.Add(new
                    {
                        name = fileName,
                        path = Path.GetFullPath(file),
                        duration_seconds = Math.Round(doc.Duration.TotalSeconds, 3),
                        detected_bpm = detectedBpm,
                        length_bars = bars,
                        sample_rate = doc.SampleRate,
                        channels = doc.Channels
                    });
                }
                catch (Exception ex) { DiagnosticsLog.TraceCatch(ex, "McpServer.ScanSamples.SkipInvalidFile"); }
            }

            return McpContent(JsonSerializer.Serialize(new { count = result.Count, current_project_bpm = _currentProject?.Bpm, files = result }, _jsonOptions));
        }

        private object ToolCreateProject(JsonElement args)
        {
            var name = args.GetProperty("name").GetString() ?? "Unbenannt";
            var bpm = args.TryGetProperty("bpm", out var b) ? b.GetDouble() : 120.0;
            var sampleRate = args.TryGetProperty("sample_rate", out var s) ? s.GetInt32() : 44100;

            _currentProject = MultitrackProject.Restore(sampleRate, bpm, name);
            _hasPrivateProject = true;
            foreach (var doc in _loadedDocuments.Values) doc.Dispose();
            _loadedDocuments.Clear();

            return McpContent($"Projekt '{name}' erstellt (BPM: {bpm}, SampleRate: {sampleRate}, ID: {_currentProject.Id})");
        }

        private async Task<object> SharedProjectMutationAsync(Func<object> mutation)
        {
            if (_projectSession is null || _hasPrivateProject)
                return mutation();
            return await _projectSession.InvokeOnSessionAsync(async () =>
            {
                if (!await _projectSession.PrepareSharedEditAsync())
                    throw new InvalidOperationException("Project is not ready for editing yet.");
                _currentProject = _projectSession.CurrentProject;
                var result = mutation();
                _projectSession.RefreshSharedEdit(Array.Empty<AudioDocument>());
                return result;
            });
        }

        private ProjectWorkspace MutationWorkspace()
        {
            EnsureProject();
            var workspace = _projectSession != null && !_hasPrivateProject
                ? _projectSession.SharedWorkspace : _clipWorkspace;
            if (!ReferenceEquals(workspace.Project, _currentProject)) workspace.SetProject(_currentProject!);
            return workspace;
        }

        private object ToolAddTrack(JsonElement args)
        {
            EnsureProject();

            var name = args.GetProperty("name").GetString() ?? "Spur";
            var gain = args.TryGetProperty("gain", out var g) ? g.GetDouble() : 1.0;
            var pan = args.TryGetProperty("pan", out var p) ? p.GetDouble() : 0.0;

            var workspace = MutationWorkspace();
            workspace.ExecuteProject(new("add_track", Payload: new ProjectWorkspace.AddTrackPayload(name, gain, pan)));
            var track = workspace.Project.Tracks[^1];

            return McpContent(new { track_id = track.Id.ToString(), name = track.Name });
        }

        private async Task<object> ToolAddClip(JsonElement args)
        {
            EnsureProject();

            var trackIdStr = args.GetProperty("track_id").GetString() ?? throw new ArgumentException("track_id fehlt");
            var audioPath = args.GetProperty("audio_path").GetString() ?? throw new ArgumentException("audio_path fehlt");
            audioPath = await new SampleLibrary(_librarySettings ?? AppSettings.Load().SampleLibrary ?? new()).PreparePathAsync(audioPath);
            var startBar = args.GetProperty("start_bar").GetDouble();
            var durationScaleProvided = args.TryGetProperty("duration_scale", out var ds);
            var durationScale = durationScaleProvided ? ds.GetDouble() : 1.0;
            var autoBpmSync = !args.TryGetProperty("auto_bpm_sync", out var abs) || abs.GetBoolean();

            var trackGuid = Guid.Parse(trackIdStr);
            if (!_currentProject!.Tracks.Any(t => t.Id == trackGuid))
                throw new KeyNotFoundException($"Spur mit ID {trackIdStr} nicht gefunden.");

            if (!File.Exists(audioPath)) throw new FileNotFoundException($"Audiodatei nicht gefunden: {audioPath}", audioPath);

            if (!_loadedDocuments.TryGetValue(audioPath, out var doc))
            {
                doc = await Task.Run(() => AudioDocument.Load(audioPath));
                _loadedDocuments[audioPath] = doc;
            }

            return await SharedProjectMutationAsync(() =>
            {
                var workspace = MutationWorkspace();
                var track = workspace.Project.Tracks.FirstOrDefault(t => t.Id == trackGuid)
                    ?? throw new KeyNotFoundException($"Spur mit ID {trackIdStr} nicht gefunden.");
                var fileName = Path.GetFileName(audioPath);
                var bpmMatch = System.Text.RegularExpressions.Regex.Match(fileName, @"(\d{2,3})\s*bpm", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                double? sampleBpm = bpmMatch.Success && double.TryParse(bpmMatch.Groups[1].Value, out var sVal) ? sVal : null;

                // Auto-stretch: Wenn autoBpmSync aktiv ist und duration_scale nicht manuell übergeben wurde:
                if (autoBpmSync && !durationScaleProvided && sampleBpm.HasValue && _currentProject.Bpm > 0)
                {
                    durationScale = sampleBpm.Value / _currentProject.Bpm;
                }

                // start_bar is 1-based; convert directly to frames (4/4) to preserve sub-bar accuracy.
                double beat = (startBar - 1.0) * 4.0;
                long startFrame = (long)Math.Round(Math.Max(0.0, beat) * workspace.Project.FramesPerBeat);
                workspace.ExecuteProject(new("place_clip", track.Id,
                    Payload: new ProjectWorkspace.PlaceClipPayload(doc, startFrame, DurationScale: durationScale)));

                var clip = track.Clips.Last();

                if (ReferenceEquals(workspace, _projectSession?.SharedWorkspace))
                    _projectSession!.AddDocument(doc);

                double effectiveSeconds = doc.Duration.TotalSeconds * durationScale;
                double secondsPerBar = 240.0 / _currentProject.Bpm;
                double clipBars = effectiveSeconds / secondsPerBar;
                double endBar = Math.Round(startBar + clipBars, 2);
                double nextSeamlessBar = Math.Round(startBar + Math.Round(clipBars), 2);

                return McpContent(new
                {
                    clip_id = clip.Id.ToString(),
                    track_id = track.Id.ToString(),
                    file = fileName,
                    start_bar = startBar,
                    start_frame = clip.StartFrame,
                    duration_bars = Math.Round(clipBars, 2),
                    end_bar = endBar,
                    next_bar_for_loop = nextSeamlessBar,
                    duration_scale = Math.Round(durationScale, 4),
                    synced_from_bpm = sampleBpm,
                    target_bpm = _currentProject.Bpm,
                    note = $"Clip spans bar {startBar} to {endBar}. Place the next clip at bar {nextSeamlessBar} for seamless playback."
                });
            });
        }

        private object ToolSetTrackEffects(JsonElement args)
        {
            EnsureProject();

            var trackIdStr = args.GetProperty("track_id").GetString() ?? throw new ArgumentException("track_id fehlt");
            var effectsJson = args.GetProperty("effects");

            var trackGuid = Guid.Parse(trackIdStr);
            var track = _currentProject!.Tracks.FirstOrDefault(t => t.Id == trackGuid)
                ?? throw new KeyNotFoundException($"Spur {trackIdStr} nicht gefunden.");

            var slots = ParseEffectSlots(effectsJson);
            bool? bypass = args.TryGetProperty("bypass_chain", out var bc) && bc.ValueKind is JsonValueKind.True or JsonValueKind.False
                ? bc.GetBoolean() : null;
            MutationWorkspace().ExecuteProject(new("set_track_effects", track.Id,
                Payload: new ProjectWorkspace.SetTrackEffectsPayload(slots, bypass)));

            return McpContent(new { track_id = track.Id.ToString(), effect_count = slots.Count, bypass_chain = track.EffectsBypassed });
        }

        private object ToolSetMasterEffects(JsonElement args)
        {
            EnsureProject();
            var slots = args.TryGetProperty("effects", out var effectsJson) && effectsJson.ValueKind == JsonValueKind.Array
                ? ParseEffectSlots(effectsJson) : _currentProject!.MasterEffects.ToList();
            var bypass = args.TryGetProperty("bypass_chain", out var bc) && bc.ValueKind is JsonValueKind.True or JsonValueKind.False
                ? bc.GetBoolean() : _currentProject!.MasterEffectsBypassed;
            MutationWorkspace().ExecuteProject(new("set_master_effects",
                Payload: new ProjectWorkspace.SetMasterEffectsPayload(slots, bypass)));

            return McpContent(new
            {
                master_effect_count = _currentProject!.MasterEffects.Length,
                bypass_chain = _currentProject.MasterEffectsBypassed
            });
        }

        private static List<TrackEffectSlot> ParseEffectSlots(JsonElement effectsJson)
        {
            var slots = new List<TrackEffectSlot>();
            foreach (var eff in effectsJson.EnumerateArray())
            {
                var enabled = !eff.TryGetProperty("enabled", out var en) || en.GetBoolean();
                var vstName = eff.TryGetProperty("vst_effect", out var ve) ? ve.GetString() : null;
                if (!string.IsNullOrWhiteSpace(vstName))
                {
                    var fxCatalog = LoadOrScanEffects();
                    var vstDesc = fxCatalog.FirstOrDefault(i =>
                        i.Name.Contains(vstName, StringComparison.OrdinalIgnoreCase) ||
                        i.DisplayName.Contains(vstName, StringComparison.OrdinalIgnoreCase))
                        ?? throw new FileNotFoundException($"Kein VST3-Effekt gefunden, der zu '{vstName}' passt.");
                    slots.Add(new TrackEffectSlot(Guid.NewGuid(), NativeEffectKind.Gain, new EffectSettings(), enabled, vstDesc));
                    continue;
                }

                var kindStr = eff.TryGetProperty("kind", out var kEl) ? kEl.GetString() ?? "Gain" : "Gain";
                var kind = Enum.Parse<NativeEffectKind>(kindStr, ignoreCase: true);

                var settings = new EffectSettings();
                if (eff.TryGetProperty("settings", out var s))
                {
                    settings = new EffectSettings
                    {
                        GainDb = s.TryGetProperty("gain_db", out var g) ? g.GetDouble() : settings.GainDb,
                        Frequency = s.TryGetProperty("frequency", out var fq) ? fq.GetDouble() : settings.Frequency,
                        Q = s.TryGetProperty("q", out var q) ? q.GetDouble() : settings.Q,
                        ThresholdDb = s.TryGetProperty("threshold_db", out var t) ? t.GetDouble() : settings.ThresholdDb,
                        Ratio = s.TryGetProperty("ratio", out var ra) ? ra.GetDouble() : settings.Ratio,
                        AttackMs = s.TryGetProperty("attack_ms", out var a) ? a.GetDouble() : settings.AttackMs,
                        ReleaseMs = s.TryGetProperty("release_ms", out var rel) ? rel.GetDouble() : settings.ReleaseMs,
                        MakeupDb = s.TryGetProperty("makeup_db", out var m) ? m.GetDouble() : settings.MakeupDb
                    };
                }

                slots.Add(new TrackEffectSlot(Guid.NewGuid(), kind, settings, enabled));
            }
            return slots;
        }

        private async Task<object> ToolSaveProject(JsonElement args)
        {
            EnsureProject();

            var path = args.GetProperty("file_path").GetString() ?? throw new ArgumentException("file_path fehlt");
            var portable = args.TryGetProperty("portable", out var p) && p.GetBoolean();

            var mode = portable ? ProjectSaveMode.Portable : ProjectSaveMode.Reference;
            if (_projectSession != null && !_hasPrivateProject)
            {
                await _projectSession.InvokeOnSessionAsync(async () =>
                {
                    if (!await _projectSession.PrepareSharedEditAsync())
                        throw new InvalidOperationException("Project is not ready for saving yet.");
                    await _projectSession.SharedWorkspace.SaveAsync(path, mode, CancellationToken.None);
                    _currentProject = _projectSession.CurrentProject;
                    _projectSession.RefreshSharedEdit(Array.Empty<AudioDocument>());
                    return true;
                });
            }
            else
                await MutationWorkspace().SaveAsync(path, mode, CancellationToken.None);

            var fullPath = Path.GetFullPath(path);
            var activeGuiLock = _projectSession == null
                ? ProjectFileGuard.ReadActiveOtherLock(fullPath)
                : null;
            var guiLockWarning = activeGuiLock is null
                ? null
                : $"Project appears open in another WaveBench process (PID {activeGuiLock.Pid}, mode '{activeGuiLock.Mode}'). Reload it there before editing further.";

            return McpContent(new { file_path = fullPath, portable = portable, gui_lock_warning = guiLockWarning });
        }

        private async Task<object> ToolRenderMixdown(JsonElement args)
        {
            EnsureProject();
            var mediaIssues = ProjectStorage.ValidateProjectMedia(_currentProject!);
            if (mediaIssues.Count > 0)
            {
                var details = string.Join("; ", mediaIssues.Take(5).Select(i => $"Spur '{i.TrackName}' Clip {i.ClipIndex} ({i.ClipName}): {i.Reason}"));
                throw new InvalidOperationException($"Export wegen Medienfehlern gestoppt: {details}");
            }

            var outputPath = args.GetProperty("output_path").GetString() ?? throw new ArgumentException("output_path fehlt");
            var dir = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            var startTime = DateTime.UtcNow;

            var sampleRate = _currentProject!.SampleRate;
            var snapshot = _currentProject.Snapshot();
            string? onlyTrackName = args.TryGetProperty("only_track_name", out var otn) && !string.IsNullOrWhiteSpace(otn.GetString())
                ? otn.GetString()!.Trim()
                : null;
            if (onlyTrackName is not null)
            {
                var needles = onlyTrackName.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                var matchedAny = false;
                foreach (var track in snapshot.Tracks)
                {
                    var isMatch = needles.Any(n => track.Name.Contains(n, StringComparison.OrdinalIgnoreCase));
                    track.Muted = !isMatch;
                    if (isMatch) matchedAny = true;
                }
                if (!matchedAny)
                    throw new KeyNotFoundException($"No track matching only_track_name '{onlyTrackName}' found in project.");
            }
            var audioSeconds = snapshot.Tracks.Count == 0
                ? 0.0
                : snapshot.Tracks.Max(t => t.Clips.Count == 0 ? 0.0 : t.Clips.Max(c => (c.StartFrame + c.SourceFrameCount * c.DurationScale * sampleRate / c.Source.SampleRate) / (double)sampleRate));

            await Task.Run(() => BlockMixdownRenderer.WriteWave(snapshot, outputPath, CancellationToken.None));

            // Optional invisible style mastering pass (skipped for isolated stems unless explicitly requested).
            double? targetLufs = args.TryGetProperty("target_lufs", out var tl) && tl.ValueKind == JsonValueKind.Number
                ? tl.GetDouble()
                : (onlyTrackName is null ? _activeStyleMixProfile?.TargetLufs : null);
            double ceilingDb = args.TryGetProperty("limiter_ceiling_db", out var lc) && lc.ValueKind == JsonValueKind.Number
                ? lc.GetDouble()
                : _activeStyleMixProfile?.LimiterCeilingDb ?? -1.0;

            double? lufsBefore = null, lufsAfter = null, peakAfterDb = null;
            if (targetLufs.HasValue)
            {
                await Task.Run(() =>
                {
                    using var mixDoc = AudioDocument.Load(outputPath);
                    var samples = (float[])mixDoc.Samples.Clone();
                    var (b, a, p) = StyleMixDsp.MasterToLufs(samples, mixDoc.SampleRate, targetLufs.Value, ceilingDb);
                    lufsBefore = b;
                    lufsAfter = a;
                    peakAfterDb = p;
                    var tmp = Path.Combine(Path.GetTempPath(), $"wb_master_{Guid.NewGuid():N}.tmp.wav");
                    try
                    {
                        using var outDoc = AudioDocument.FromSamples(samples, mixDoc.Channels, mixDoc.SampleRate, Path.GetFileName(outputPath));
                        outDoc.SaveAsWave(tmp);
                        File.Move(tmp, outputPath, overwrite: true);
                    }
                    finally
                    {
                        if (File.Exists(tmp)) try { File.Delete(tmp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                    }
                });
            }

            var renderSeconds = (DateTime.UtcNow - startTime).TotalSeconds;
            var fileSize = new FileInfo(outputPath).Length;

            return McpContent(new
            {
                file_path = Path.GetFullPath(outputPath),
                duration_seconds = Math.Round(audioSeconds, 3),
                render_seconds = Math.Round(renderSeconds, 3),
                file_size_bytes = fileSize,
                sample_rate = sampleRate,
                format = "WAV 32-bit float stereo",
                lufs_before = lufsBefore,
                lufs_after = lufsAfter,
                peak_dbfs_after = peakAfterDb
            });
        }

        private object ToolPlayProject(JsonElement args)
        {
            EnsureProject();
            var action = args.TryGetProperty("action", out var a) ? a.GetString() ?? "play" : "play";
            if (_projectSession != null)
            {
                if (action.Equals("stop", StringComparison.OrdinalIgnoreCase))
                    _projectSession.Stop();
                else
                    _projectSession.Play();
                return McpContent($"Playback '{action}' ausgefuehrt.");
            }
            return McpContent("Playback nur im GUI-Vordergrund-Modus verfuegbar.");
        }

        private async Task<object> ToolGetProjectSummaryAsync()
        {
            if (_projectSession is null || _hasPrivateProject) return ToolGetProjectSummary();
            return await _projectSession.InvokeOnSessionAsync(() =>
            {
                _currentProject = _projectSession.CurrentProject;
                return ToolGetProjectSummary();
            });
        }

        private object ToolGetProjectSummary()
        {
            if (_currentProject == null)
                return McpContent(new { message = "Kein aktives Projekt." });

            var p = _currentProject;
            var summary = new
            {
                project_id = p.Id.ToString(),
                name = p.Name,
                bpm = p.Bpm,
                sample_rate = p.SampleRate,
                timeline_frames = p.TimelineFrames,
                duration_seconds = Math.Round(p.TimelineFrames / (double)p.SampleRate, 3),
                track_count = p.Tracks.Count,
                tracks = p.Tracks.Select(t => new
                {
                    id = t.Id.ToString(),
                    name = t.Name,
                    gain = t.Gain,
                    pan = t.Pan,
                    muted = t.Muted,
                    solo = t.Solo,
                    clip_count = t.Clips.Count,
                    effects = t.Effects.Select(e => new { kind = e.Kind.ToString(), enabled = e.Enabled }),
                    clips = t.Clips.Select(c => new
                    {
                        id = c.Id.ToString(),
                        file = Path.GetFileName(c.Source.DisplayName),
                        path = c.Source.SourcePath,
                        start_frame = c.StartFrame,
                        start_bar = Math.Round(c.StartFrame / p.FramesPerBeat / 4.0 + 1.0, 3),
                        duration_scale = c.DurationScale
                    })
                })
            };

            return McpContent(JsonSerializer.Serialize(summary, _jsonOptions));
        }

        private void PushCheckpoint(string label)
        {
            if (_currentProject == null) return;
            _checkpoints.Add((label, DateTime.UtcNow, _currentProject.Snapshot()));
            if (_checkpoints.Count > 20) _checkpoints.RemoveAt(0);
        }

        private async Task<object> ToolOpenProject(JsonElement args)
        {
            var path = args.GetProperty("path").GetString() ?? throw new ArgumentException("path fehlt");
            if (!File.Exists(path)) throw new FileNotFoundException($"Projektdatei nicht gefunden: {path}");

            var loaded = await ProjectStorage.LoadReferenceAsync(path, CancellationToken.None).ConfigureAwait(false);
            foreach (var doc in _loadedDocuments.Values) doc.Dispose();
            _loadedDocuments.Clear();
            foreach (var doc in loaded.Documents)
            {
                if (!string.IsNullOrWhiteSpace(doc.SourcePath)) _loadedDocuments[doc.SourcePath] = doc;
                else _loadedDocuments[Guid.NewGuid().ToString("N")] = doc;
            }
            _currentProject = loaded.Project;
            _hasPrivateProject = true;
            _checkpoints.Clear();

            return McpContent(new
            {
                status = "ok",
                name = _currentProject.Name,
                bpm = _currentProject.Bpm,
                sample_rate = _currentProject.SampleRate,
                tracks = _currentProject.Tracks.Count,
                warnings = loaded.Warnings
            });
        }

        private async Task<object> ToolApplyMidiToTemplateAsync(JsonElement args)
        {
            var templatePath = args.GetProperty("template_project_path").GetString()
                ?? throw new ArgumentException("template_project_path fehlt");
            var midiPath = args.GetProperty("midi_path").GetString()
                ?? throw new ArgumentException("midi_path fehlt");
            var outputPath = args.GetProperty("output_project_path").GetString()
                ?? throw new ArgumentException("output_project_path fehlt");

            var fullTemplate = Path.GetFullPath(templatePath);
            var fullMidi = Path.GetFullPath(midiPath);
            var fullOutput = Path.GetFullPath(outputPath);

            if (!File.Exists(fullTemplate))
                throw new FileNotFoundException($"Vorlagen-Projekt nicht gefunden: {fullTemplate}", fullTemplate);
            if (!File.Exists(fullMidi))
                throw new FileNotFoundException($"MIDI-Datei nicht gefunden: {fullMidi}", fullMidi);
            if (string.Equals(fullTemplate, fullOutput, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("output_project_path darf nicht mit template_project_path identisch sein (die Vorlage wird niemals überschrieben).");

            var loaded = await ProjectStorage.LoadReferenceAsync(fullTemplate, CancellationToken.None).ConfigureAwait(false);
            var plan = await MidiTemplateImporter.PrepareAsync(
                loaded.Project,
                fullMidi,
                (track, notes, bpm, sr) => MidiTemplateImporter.RenderTrackWithExistingVstAsync(track, notes, bpm, sr, CancellationToken.None),
                CancellationToken.None).ConfigureAwait(false);

            MidiTemplateImporter.ApplyToProject(loaded.Project, plan);

            var outName = Path.GetFileNameWithoutExtension(fullOutput);
            if (!string.IsNullOrWhiteSpace(outName))
                loaded.Project.Name = outName;

            var outDir = Path.GetDirectoryName(fullOutput);
            if (!string.IsNullOrEmpty(outDir)) Directory.CreateDirectory(outDir);
            await ProjectStorage.SaveAsync(fullOutput, loaded.Project, ProjectSaveMode.Reference, CancellationToken.None).ConfigureAwait(false);

            // Keep the new project open in the MCP session
            foreach (var doc in _loadedDocuments.Values) doc.Dispose();
            _loadedDocuments.Clear();
            foreach (var doc in loaded.Documents)
            {
                if (!string.IsNullOrWhiteSpace(doc.SourcePath)) _loadedDocuments[doc.SourcePath] = doc;
                else _loadedDocuments[Guid.NewGuid().ToString("N")] = doc;
            }
            foreach (var item in plan.MatchedTracks)
                _loadedDocuments[Guid.NewGuid().ToString("N")] = item.RenderedAudio;

            _currentProject = loaded.Project;
            _hasPrivateProject = true;
            _checkpoints.Clear();

            var warnings = loaded.Warnings
                .Concat(plan.MatchedTracks.Where(m => !string.IsNullOrWhiteSpace(m.RenderWarning)).Select(m => m.RenderWarning!))
                .ToList();

            return McpContent(new
            {
                status = "ok",
                template_project_path = fullTemplate,
                midi_path = fullMidi,
                output_project_path = fullOutput,
                project_name = _currentProject.Name,
                bpm = _currentProject.Bpm,
                detected_midi_bpm = plan.DetectedBpm,
                sample_rate = _currentProject.SampleRate,
                matched_tracks = plan.MatchedTracks.Select(m => new
                {
                    track_id = m.TrackId.ToString(),
                    track_name = m.TrackName,
                    midi_track_name = m.MidiTrackName,
                    note_count = m.NoteCount,
                    rendered_with_vst = m.RenderedWithVst,
                    render_engine = m.RenderEngine,
                    peak_level = Math.Round(m.PeakLevel, 4),
                    is_silent = m.IsSilent,
                    warning = m.RenderWarning
                }),
                ignored_midi_tracks = plan.IgnoredMidiTracks,
                unmatched_project_tracks = plan.UnmatchedProjectTracks,
                diagnostics = plan.DiagnosticLines,
                warnings
            });
        }

        private object ToolExpandAbcToMidi(JsonElement args)
        {
            var abcPath = args.GetProperty("abc_path").GetString()
                ?? throw new ArgumentException("abc_path fehlt");
            var outputMidiPath = args.GetProperty("output_midi_path").GetString()
                ?? throw new ArgumentException("output_midi_path fehlt");
            var style = args.TryGetProperty("style", out var s) ? s.GetString() : ArrangementExpander.StyleSchlagerUptempo;

            var fullAbc = Path.GetFullPath(abcPath);
            var fullOut = Path.GetFullPath(outputMidiPath);
            if (!File.Exists(fullAbc))
                throw new FileNotFoundException($"ABC-Datei nicht gefunden: {fullAbc}", fullAbc);

            var song = AbcSongParser.ParseFile(fullAbc);
            var arrangement = ArrangementExpander.Expand(song, style);
            SmfType1Writer.Write(fullOut, arrangement);

            return McpContent(new
            {
                status = "ok",
                abc_path = fullAbc,
                output_midi_path = fullOut,
                title = arrangement.Title,
                bpm = arrangement.Bpm,
                bars = song.Bars.Count,
                style = arrangement.Style,
                ppqn = arrangement.Ppqn,
                tracks = arrangement.Tracks.Select(t => new
                {
                    name = t.Name,
                    channel = t.Channel + 1,
                    note_count = t.Notes.Count
                })
            });
        }
    }
}