using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Vst3;

namespace WaveBenchPro.Mcp;

internal static partial class VstJobRunner
{
    private static string BuildPresetCacheKey(VstJobRequest job)
    {
        if (!string.IsNullOrWhiteSpace(job.RawPresetPath))
            return $"raw:{job.RawPresetPath}";
        if (!string.IsNullOrWhiteSpace(job.PresetPath))
            return $"vstpreset:{job.PresetPath}";
        if (job.PresetState is { Length: > 0 })
            return $"state:{Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(job.PresetState))}";
        if (job.ProgramIndex.HasValue)
            return $"prog:{job.ProgramIndex.Value}";
        return "default";
    }

    private static void ApplyJobPreset(Vst3Plugin plugin, VstJobRequest job, int jobRate)
    {
        if (!string.IsNullOrWhiteSpace(job.RawPresetPath))
        {
            if (!File.Exists(job.RawPresetPath))
                throw new FileNotFoundException($"Preset-Datei nicht gefunden: {job.RawPresetPath}");
            var rawBytes = File.ReadAllBytes(job.RawPresetPath);
            var v3st = Vst3MultiOutRenderer.EncodeState(rawBytes, rawBytes);
            plugin.LoadState(v3st);
            Vst3OfflineRenderer.WarmupPlugin(plugin, jobRate, blocks: 3);
        }
        else if (job.PresetState is { Length: > 0 })
        {
            plugin.LoadState(job.PresetState);
            Vst3OfflineRenderer.WarmupPlugin(plugin, jobRate, blocks: 3);
        }
        else if (!string.IsNullOrWhiteSpace(job.PresetPath))
        {
            if (!File.Exists(job.PresetPath))
                throw new FileNotFoundException($"Preset-Datei nicht gefunden: {job.PresetPath}");
            plugin.LoadPreset(job.PresetPath);
            Vst3OfflineRenderer.WarmupPlugin(plugin, jobRate, blocks: 3);
        }
        else if (job.ProgramIndex.HasValue)
        {
            plugin.SendProgramChange(job.ProgramIndex.Value, 0);
            Vst3OfflineRenderer.WarmupPlugin(plugin, jobRate, blocks: 3);
        }
    }

    private static Task<VstBatchJobResult> ExecuteBatchInProcessAsync(
        VstBatchJobRequest batch,
        Action<int, int, string>? onProgress = null,
        CancellationToken cancellationToken = default)
    {
        var tcs = new TaskCompletionSource<VstBatchJobResult>();
        var sta = new Thread(() =>
        {
            var results = new List<VstJobResult>(batch.Jobs.Count);
            Vst3Plugin? plugin = null;
            int loadedSampleRate = -1;
            string? loadedPresetKey = null;
            try
            {
                var module = Vst3ModulePool.GetOrLoad(batch.PluginPath);
                var classInfo = Vst3EffectCatalog.ResolveClassInfo(module, batch.ClassId);
                int total = batch.Jobs.Count;

                for (int i = 0; i < total; i++)
                {
                    if (cancellationToken.IsCancellationRequested) break;
                    var job = batch.Jobs[i];
                    var displayLabel = !string.IsNullOrWhiteSpace(job.OutputWavPath)
                        ? Path.GetFileName(job.OutputWavPath)
                        : $"{job.PluginName} #{i + 1}";

                    EmitProgress(onProgress, i, total, displayLabel);

                    try
                    {
                        if (string.IsNullOrWhiteSpace(job.OutputWavPath))
                            throw new ArgumentException("OutputWavPath fehlt.");

                        var finalPath = Path.GetFullPath(job.OutputWavPath);
                        if (job.SkipExisting && File.Exists(finalPath))
                        {
                            results.Add(new VstJobResult { Success = true, Skipped = true, PatternName = "skipped" });
                            EmitProgress(onProgress, i + 1, total, $"Skipped: {displayLabel}");
                            continue;
                        }

                        var jobRate = job.SampleRate > 0 ? job.SampleRate : batch.SampleRate;
                        // Reuse ONE plugin instance per instrument (buffer size 512 maximizes VST3 compatibility).
                        if (plugin is null || loadedSampleRate != jobRate)
                        {
                            plugin?.Dispose();
                            plugin = module.CreatePlugin(classInfo, jobRate, 512);
                            loadedSampleRate = jobRate;
                            loadedPresetKey = null;
                        }

                        var presetKey = BuildPresetCacheKey(job);
                        bool presetChanged = !string.Equals(loadedPresetKey, presetKey, StringComparison.Ordinal);
                        if (presetChanged)
                        {
                            ApplyJobPreset(plugin, job, jobRate);
                            loadedPresetKey = presetKey;
                        }
                        else
                        {
                            Vst3OfflineRenderer.FlushAndResetPlugin(plugin, jobRate, silenceSeconds: 0.25, bpm: job.Bpm);
                        }

                        Vst3OfflineRenderer.ResetPluginForRender(plugin, job.Bpm);

                        var pat = Enum.TryParse<InstrumentPattern>(job.Pattern, true, out var parsedPat)
                            ? parsedPat
                            : InstrumentPattern.NoteC3Mid;
                        float[] rendered;
                        if (job.Notes is { Count: > 0 })
                        {
                            var jobNotes = job.Notes.Select(n => new MidiNoteEvent(n.Pitch, n.Velocity, n.StartSec, n.DurSec)).ToList();
                            var dur = job.TotalDurationSeconds is > 0
                                ? (float)job.TotalDurationSeconds.Value
                                : (float)(job.Notes.Max(n => n.StartSec + n.DurSec) + 0.5);
                            rendered = job.SeamlessLoop
                                ? Vst3OfflineRenderer.RenderSeamlessLoopNotes(plugin, jobRate, jobNotes, dur)
                                : Vst3OfflineRenderer.RenderInstrumentNotes(plugin, jobRate, jobNotes, dur, normalize: !job.ApplyPostProcess);
                        }
                        else
                        {
                            rendered = Vst3OfflineRenderer.RenderInstrumentPattern(plugin, jobRate, pat, job.Bpm);
                        }

                        float measuredPeak = 0f;
                        for (int s = 0; s < rendered.Length; s++)
                        {
                            float abs = MathF.Abs(rendered[s]);
                            if (abs > measuredPeak) measuredPeak = abs;
                        }

                        // Async-loading sampler plugins may need extra settle time
                        // right after LoadState before their waveform is ready; retry once if silent.
                        if (presetChanged && measuredPeak < MathF.Max(1e-4f, job.SilencePeakThreshold) && job.Notes is { Count: > 0 } && !job.SeamlessLoop)
                        {
                            Thread.Sleep(180);
                            Vst3OfflineRenderer.WarmupPlugin(plugin, jobRate, blocks: 10);
                            Vst3OfflineRenderer.ResetPluginForRender(plugin, job.Bpm);
                            var retryNotes = job.Notes.Select(n => new MidiNoteEvent(n.Pitch, n.Velocity, n.StartSec, n.DurSec)).ToList();
                            var retryDur = job.TotalDurationSeconds is > 0
                                ? (float)job.TotalDurationSeconds.Value
                                : (float)(job.Notes.Max(n => n.StartSec + n.DurSec) + 0.5);
                            rendered = Vst3OfflineRenderer.RenderInstrumentNotes(plugin, jobRate, retryNotes, retryDur, normalize: !job.ApplyPostProcess);
                            measuredPeak = 0f;
                            for (int s = 0; s < rendered.Length; s++)
                            {
                                float abs = MathF.Abs(rendered[s]);
                                if (abs > measuredPeak) measuredPeak = abs;
                            }
                        }

                        if (job.ApplyPostProcess)
                        {
                            var (processed, peak) = VstPresetCatalog.PostProcessRenderedAudio(
                                rendered, jobRate, job.StartPadSeconds, job.NormalizeDb, job.FadeOutMs, job.SilencePeakThreshold);
                            measuredPeak = peak;
                            if (processed is null)
                            {
                                results.Add(new VstJobResult { Success = true, Silent = true, Peak = peak, PatternName = "silent" });
                                EmitProgress(onProgress, i + 1, total, $"Stille: {displayLabel}");
                                continue;
                            }
                            rendered = processed;
                        }

                        Directory.CreateDirectory(Path.GetDirectoryName(finalPath)!);
                        var tempWav = Path.Combine(Path.GetTempPath(), $"wb_sf_{Guid.NewGuid():N}.tmp.wav");
                        int frameCount;
                        try
                        {
                            using var outDoc = AudioDocument.FromSamples(rendered, 2, jobRate);
                            frameCount = outDoc.FrameCount;
                            outDoc.SaveAsWave(tempWav);
                            File.Move(tempWav, finalPath, overwrite: true);
                        }
                        finally
                        {
                            if (File.Exists(tempWav)) try { File.Delete(tempWav); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                        }

                        results.Add(new VstJobResult { Success = true, PatternName = pat.ToString(), FrameCount = frameCount, Peak = measuredPeak });
                        EmitProgress(onProgress, i + 1, total, displayLabel);
                    }
                    catch (Exception ex)
                    {
                        // Reset plugin instance on error so a bad preset never corrupts subsequent jobs.
                        try { plugin?.Dispose(); } catch (Exception disposeEx) { DiagnosticsLog.TraceCatch(disposeEx, "VstJobRunner.ExecuteBatchFile.ResetPlugin"); }
                        plugin = null;
                        loadedPresetKey = null;
                        results.Add(new VstJobResult { Success = false, Error = ex.Message });
                        EmitProgress(onProgress, i + 1, total, $"Fehler: {displayLabel}");
                    }
                }

                tcs.SetResult(new VstBatchJobResult { Success = true, Results = results });
            }
            catch (Exception ex)
            {
                tcs.SetResult(new VstBatchJobResult { Success = false, Error = ex.Message, Results = results });
            }
            finally
            {
                try { plugin?.Dispose(); } catch (Exception disposeEx) { DiagnosticsLog.TraceCatch(disposeEx, "VstJobRunner.ExecuteBatchFile.DisposePlugin"); }
            }
        });
        sta.SetApartmentState(ApartmentState.STA);
        sta.Start();
        return tcs.Task;
    }
}