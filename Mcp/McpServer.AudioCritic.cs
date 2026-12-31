using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WaveBenchPro;

namespace WaveBench.Mcp
{
    public partial class McpServer
    {
        private readonly AudioCriticRunner _audioCriticRunner = new();

        private async Task<object> ToolCritiqueAudioAsync(JsonElement args)
        {
            if (!args.TryGetProperty("audio_path", out var pathEl) || string.IsNullOrWhiteSpace(pathEl.GetString()))
                throw new ArgumentException("audio_path is required.");

            var audioPath = pathEl.GetString()!;
            if (!File.Exists(audioPath))
                return McpCriticError($"Audio file not found: {audioPath}");

            var mode = args.TryGetProperty("mode", out var modeEl) && !string.IsNullOrWhiteSpace(modeEl.GetString())
                ? modeEl.GetString()!.Trim().ToLowerInvariant()
                : "master";
            if (mode is not ("oneshot" or "drums_stem" or "music_stem" or "master"))
                throw new ArgumentException($"Unsupported mode '{mode}'. Use oneshot, drums_stem, music_stem, or master.");

            var expectedRole = args.TryGetProperty("expected_role", out var roleEl) ? roleEl.GetString() : null;
            var targetGenre = args.TryGetProperty("target_genre", out var genreEl) ? genreEl.GetString() : null;
            var targetKey = args.TryGetProperty("target_key", out var keyEl) ? keyEl.GetString() : null;
            double? targetBpm = args.TryGetProperty("target_bpm", out var bpmEl) && bpmEl.ValueKind == JsonValueKind.Number
                ? bpmEl.GetDouble()
                : null;
            var compareStemPath = args.TryGetProperty("compare_stem_path", out var cmpEl) ? cmpEl.GetString() : null;
            var requiredTags = ReadStringList(args, "required_tags");
            var forbiddenTags = ReadStringList(args, "forbidden_tags");
            bool enableAudioLlm = args.TryGetProperty("enable_audio_llm", out var llmEl) && llmEl.ValueKind == JsonValueKind.True;

            var request = new AudioCriticRequest(mode, expectedRole, targetGenre, targetBpm, requiredTags, forbiddenTags, enableAudioLlm, targetKey);

            string fileHash;
            try
            {
                fileHash = await Task.Run(() => AudioCritic.ComputeFileSha256(audioPath)).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                return McpCriticError($"Failed to read audio file '{audioPath}': {ex.Message}");
            }

            var cacheKey = AudioCritic.ComputeCacheKey(fileHash, request, _audioCriticRunner.ModelId);
            var cachePath = Path.Combine(AudioCriticRunner.DefaultCacheDirectory, $"{cacheKey}.json");
            var cached = AudioCritic.TryLoadCacheEntry(cachePath);
            if (cached is not null)
                return McpContent(FormatCriticResponse(cached));

            AudioCriticDspResult dsp;
            try
            {
                dsp = await Task.Run(() =>
                {
                    using var doc = AudioDocument.Load(audioPath);
                    doc.EnsureMaterialized();
                    return AudioCritic.AnalyzeDsp(doc.Samples, doc.Channels, doc.SampleRate, targetBpm);
                }).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                return McpCriticError($"Failed to decode audio file '{audioPath}': {ex.Message}");
            }

            var clap = await _audioCriticRunner.ScoreAsync(audioPath, requiredTags, forbiddenTags, CancellationToken.None).ConfigureAwait(false);
            var report = AudioCritic.BuildReport(dsp, request, clap);

            // Cache only when CLAP ran or no tags were requested so installing CLAP later produces fresh semantic results.
            if (clap.Available || (requiredTags.Count == 0 && forbiddenTags.Count == 0))
            {
                try { AudioCritic.SaveCacheEntry(cachePath, report); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }

            LowEndMaskingResult? masking = null;
            if (!string.IsNullOrWhiteSpace(compareStemPath) && File.Exists(compareStemPath))
            {
                try
                {
                    masking = await Task.Run(() =>
                    {
                        using var docA = AudioDocument.Load(audioPath);
                        using var docB = AudioDocument.Load(compareStemPath);
                        docA.EnsureMaterialized();
                        docB.EnsureMaterialized();
                        return AudioCritic.AnalyzeLowEndMasking(docA.Samples, docA.Channels, docB.Samples, docB.Channels, docA.SampleRate);
                    }).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    DiagnosticsLog.TraceCatch(ex, "McpServer.CritiqueAudio.Masking");
                }
            }

            return McpContent(FormatCriticResponse(report, masking));
        }

        private object ToolGetAudioAnalyzerStatus()
        {
            var manifests = AudioAnalyzerManifestLoader.LoadAll();
            var clapAvailable = File.Exists(AudioCriticRunner.DefaultVenvPython);
            return McpContent(new
            {
                dsp_stage1 = new
                {
                    available = true,
                    capabilities = new[] { "hygiene", "lufs", "spectral_bands", "four_on_the_floor", "key_chroma", "grid_drift", "section_lufs_delta", "low_end_masking" }
                },
                clap_stage2 = new
                {
                    available = clapAvailable,
                    model_id = _audioCriticRunner.ModelId,
                    capabilities = new[] { "tagging", "embedding" },
                    limitations = new[] { "Semantic tagging and embeddings only; does not analyze harmony, melody, or exact mix levels." }
                },
                audio_models_dir = AudioAnalyzerManifestLoader.DefaultDirectory,
                configured_models = manifests.Select(m => new
                {
                    id = m.Manifest.Id,
                    display_name = m.Manifest.DisplayName,
                    hf_repo_id = m.Manifest.HfRepoId,
                    revision = m.Manifest.Revision,
                    license = m.Manifest.License,
                    is_non_commercial = m.Manifest.IsNonCommercial,
                    runner = m.Manifest.Runner.ToString(),
                    capabilities = m.Manifest.Capabilities,
                    ready = m.IsReady,
                    readiness_reason = m.ReadinessReason,
                    warnings = m.Warnings,
                    limitations = m.Manifest.Limitations
                })
            });
        }

        private static IReadOnlyList<string> ReadStringList(JsonElement args, string propertyName)
        {
            if (!args.TryGetProperty(propertyName, out var el) || el.ValueKind != JsonValueKind.Array)
                return Array.Empty<string>();
            return el.EnumerateArray()
                .Where(x => x.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(x.GetString()))
                .Select(x => x.GetString()!.Trim())
                .ToArray();
        }

        private static object FormatCriticResponse(AudioCriticReport r, LowEndMaskingResult? masking = null) => new
        {
            pass = r.Pass,
            confidence = r.Confidence,
            mode = r.Mode,
            expected_role = r.ExpectedRole,
            target_genre = r.TargetGenre,
            cache_hit = r.CacheHit,
            dsp = new
            {
                duration_sec = r.Dsp.DurationSec,
                sample_rate = r.Dsp.SampleRate,
                peak_dbfs = r.Dsp.PeakDbfs,
                rms_dbfs = r.Dsp.RmsDbfs,
                lufs = r.Dsp.Lufs,
                clipping = r.Dsp.Clipping,
                has_nan_or_inf = r.Dsp.HasNanOrInf,
                is_silent = r.Dsp.IsSilent,
                tail_cut = r.Dsp.TailCut,
                estimated_bpm = r.Dsp.EstimatedBpm,
                four_on_the_floor_score = r.Dsp.FourOnTheFloorScore,
                spectral_centroid_hz = r.Dsp.SpectralCentroidHz,
                estimated_key = r.Dsp.EstimatedKey,
                key_confidence = r.Dsp.KeyConfidence,
                grid_drift_ms = r.Dsp.GridDriftMs,
                section_lufs_delta_db = r.Dsp.SectionLufsDeltaDb,
                band_energy_ratio = new
                {
                    sub_20_120hz = r.Dsp.BandEnergyRatio.Sub20To120Hz,
                    mid_250_2000hz = r.Dsp.BandEnergyRatio.Mid250To2000Hz,
                    high_6000_16000hz = r.Dsp.BandEnergyRatio.High6000To16000Hz
                }
            },
            low_end_masking = masking is null ? null : new
            {
                kick_60_120_rms_db = masking.Kick60To120RmsDb,
                bass_60_120_rms_db = masking.Bass60To120RmsDb,
                overlap_ratio = masking.OverlapRatio,
                phase_correlation = masking.PhaseCorrelation,
                is_masking = masking.IsMasking,
                summary = masking.Summary
            },
            clap = new
            {
                available = r.Clap.Available,
                model = r.Clap.Model,
                device = r.Clap.Device,
                top_matches = r.Clap.TopMatches.Select(m => new { tag = m.Tag, score = m.Score }),
                forbidden_hits = r.Clap.ForbiddenHits,
                required_avg = r.Clap.RequiredScoreAvg,
                forbidden_avg = r.Clap.ForbiddenScoreAvg,
                reason = r.Clap.Reason,
                setup_hint = r.Clap.SetupHint
            },
            issues = r.Issues,
            suggested_actions = r.SuggestedActions,
            audio_llm_enabled = r.AudioLlmEnabled,
            audio_llm_note = r.AudioLlmNote,
            max_fix_iterations = 3
        };

        private static object McpCriticError(string message) => McpContent(new
        {
            pass = false,
            confidence = 1.0,
            error = message,
            issues = new[] { message },
            suggested_actions = new[] { "Verify the audio file path and ensure the file is a valid WAV/MP3/FLAC/OGG/Opus recording." }
        });
    }
}