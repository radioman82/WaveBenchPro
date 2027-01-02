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
            var compareBand = args.TryGetProperty("compare_band", out var bandEl) && !string.IsNullOrWhiteSpace(bandEl.GetString())
                ? bandEl.GetString()!.Trim().ToLowerInvariant()
                : "low_end";
            if (compareBand is not ("low_end" or "lead_masking" or "vocal_masking"))
                throw new ArgumentException($"Unsupported compare_band '{compareBand}'. Use low_end, lead_masking, or vocal_masking.");
            double? minAir = args.TryGetProperty("min_air_8_20khz_ratio", out var airEl) && airEl.ValueKind == JsonValueKind.Number
                ? airEl.GetDouble()
                : null;
            double? maxDetuneCents = args.TryGetProperty("max_pitch_detune_cents", out var detEl) && detEl.ValueKind == JsonValueKind.Number
                ? detEl.GetDouble()
                : null;
            bool checkScaleFit = args.TryGetProperty("check_scale_fit", out var scaleEl) && scaleEl.ValueKind == JsonValueKind.True;
            var requiredTags = ReadStringList(args, "required_tags");
            var forbiddenTags = ReadStringList(args, "forbidden_tags");
            bool enableAudioLlm = args.TryGetProperty("enable_audio_llm", out var llmEl) && llmEl.ValueKind == JsonValueKind.True;

            var request = new AudioCriticRequest(
                mode,
                expectedRole,
                targetGenre,
                targetBpm,
                requiredTags,
                forbiddenTags,
                enableAudioLlm,
                targetKey,
                MinAir8To20kHzRatio: minAir,
                MaxPitchDetuneCents: maxDetuneCents,
                CheckScaleFit: checkScaleFit);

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
                    return AudioCritic.AnalyzeDsp(doc.Samples, doc.Channels, doc.SampleRate, targetBpm, targetKey);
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
            StemMaskingResult? stemMasking = null;
            if (!string.IsNullOrWhiteSpace(compareStemPath) && File.Exists(compareStemPath))
            {
                try
                {
                    if (compareBand == "low_end")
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
                    else
                    {
                        var (bandName, minHz, maxHz) = compareBand == "lead_masking"
                            ? ("lead_presence_2_3khz", 2000.0, 3000.0)
                            : ("vocal_presence_1_4khz", 1000.0, 4000.0);
                        stemMasking = await Task.Run(() =>
                        {
                            using var docA = AudioDocument.Load(audioPath);
                            using var docB = AudioDocument.Load(compareStemPath);
                            docA.EnsureMaterialized();
                            docB.EnsureMaterialized();
                            return AudioCritic.AnalyzeStemMasking(docA.Samples, docA.Channels, docB.Samples, docB.Channels, docA.SampleRate, bandName, minHz, maxHz);
                        }).ConfigureAwait(false);
                    }
                }
                catch (Exception ex)
                {
                    DiagnosticsLog.TraceCatch(ex, "McpServer.CritiqueAudio.Masking");
                }
            }

            return McpContent(FormatCriticResponse(report, masking, stemMasking));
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
                    license = "MIT",
                    capabilities = new[]
                    {
                        "hygiene", "lufs", "true_peak_dbtp", "stereo_correlation", "mid_side_ratio",
                        "subbass_phase_corr", "spectral_bands", "air_8_20khz", "four_on_the_floor",
                        "key_chroma", "yin_pitch_detune", "scale_fit", "grid_drift",
                        "section_lufs_delta", "low_end_masking", "stem_masking"
                    }
                },
                clap_stage2 = new
                {
                    available = clapAvailable,
                    model_id = _audioCriticRunner.ModelId,
                    license = "Apache-2.0",
                    sample_rate_hz = 32000,
                    capabilities = new[] { "tagging", "embedding", "reference_compare" },
                    limitations = new[] { "32 kHz mono semantic tagging/embeddings (16 kHz Nyquist); does not measure stereo phase, true peak, or mix artifacts." }
                },
                audio_models_dir = AudioAnalyzerManifestLoader.DefaultDirectory,
                configured_models = manifests.Select(m => new
                {
                    id = m.Manifest.Id,
                    display_name = m.Manifest.DisplayName,
                    hf_repo_id = m.Manifest.HfRepoId,
                    revision = m.Manifest.Revision,
                    license = m.Manifest.License,
                    license_tier = m.Manifest.LicenseTier.ToString(),
                    commercially_cleared = m.Manifest.IsCommerciallyCleared,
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

        private static object FormatCriticResponse(AudioCriticReport r, LowEndMaskingResult? masking = null, StemMaskingResult? stemMasking = null) => new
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
                true_peak_dbtp = r.Dsp.TruePeakDbtp,
                rms_dbfs = r.Dsp.RmsDbfs,
                lufs = r.Dsp.Lufs,
                stereo_correlation = r.Dsp.StereoCorrelation,
                mid_side_ratio = r.Dsp.MidSideRatio,
                subbass_phase_corr = r.Dsp.SubBassPhaseCorrelation,
                subbass_side_ratio = r.Dsp.SubBassSideRatio,
                clipping = r.Dsp.Clipping,
                has_nan_or_inf = r.Dsp.HasNanOrInf,
                is_silent = r.Dsp.IsSilent,
                tail_cut = r.Dsp.TailCut,
                estimated_bpm = r.Dsp.EstimatedBpm,
                four_on_the_floor_score = r.Dsp.FourOnTheFloorScore,
                spectral_centroid_hz = r.Dsp.SpectralCentroidHz,
                estimated_key = r.Dsp.EstimatedKey,
                key_confidence = r.Dsp.KeyConfidence,
                fundamental_hz = r.Dsp.FundamentalHz,
                pitch_detune_cents = r.Dsp.PitchDetuneCents,
                estimated_pitch_note = r.Dsp.EstimatedPitchNote,
                pitch_confidence = r.Dsp.PitchConfidence,
                out_of_key_pitch_ratio = r.Dsp.OutOfKeyPitchRatio,
                grid_drift_ms = r.Dsp.GridDriftMs,
                section_lufs_delta_db = r.Dsp.SectionLufsDeltaDb,
                band_energy_ratio = new
                {
                    sub_20_120hz = r.Dsp.BandEnergyRatio.Sub20To120Hz,
                    mid_250_2000hz = r.Dsp.BandEnergyRatio.Mid250To2000Hz,
                    high_6000_16000hz = r.Dsp.BandEnergyRatio.High6000To16000Hz,
                    air_8000_20000hz = r.Dsp.BandEnergyRatio.Air8000To20000Hz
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
            stem_masking = stemMasking is null ? null : new
            {
                band_name = stemMasking.BandName,
                min_hz = stemMasking.MinHz,
                max_hz = stemMasking.MaxHz,
                primary_rms_db = stemMasking.PrimaryRmsDb,
                competing_rms_db = stemMasking.CompetingRmsDb,
                overlap_ratio = stemMasking.OverlapRatio,
                masking_margin_db = stemMasking.MaskingMarginDb,
                is_masking = stemMasking.IsMasking,
                summary = stemMasking.Summary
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