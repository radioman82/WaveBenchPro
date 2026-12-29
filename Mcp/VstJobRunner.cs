using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Vst3;

namespace WaveBenchPro.Mcp;

internal sealed class VstJobRequest
{
    public string Kind { get; set; } = "";
    public string PluginPath { get; set; } = "";
    public string ClassId { get; set; } = "";
    public string PluginName { get; set; } = "";
    public string Vendor { get; set; } = "";
    public int SampleRate { get; set; } = 48000;
    public double Bpm { get; set; } = 120.0;
    public string? Pattern { get; set; }
    public double? TotalDurationSeconds { get; set; }
    public bool SeamlessLoop { get; set; }
    public List<VstJobNote>? Notes { get; set; }
    public string? PresetPath { get; set; }
    public string? RawPresetPath { get; set; }
    public byte[]? PresetState { get; set; }
    public int? ProgramIndex { get; set; }
    public string? ProgramName { get; set; }
    public List<VstJobParam>? Parameters { get; set; }
    public string? OutputWavPath { get; set; }
    public bool ApplyPostProcess { get; set; }
    public double StartPadSeconds { get; set; }
    public double? NormalizeDb { get; set; }
    public double FadeOutMs { get; set; }
    public bool SkipExisting { get; set; }
    public float SilencePeakThreshold { get; set; } = 1e-3f;
    public int StartIndex { get; set; }
    public int MaxPrograms { get; set; } = 16;
    public bool IncludePresets { get; set; } = true;
    public string? ParameterFilter { get; set; }
    public int MaxParameters { get; set; } = 64;
    public string[]? RoleHints { get; set; }
    public bool HasDrums { get; set; }
    public string? SubCategories { get; set; }
}

internal sealed class VstJobNote
{
    public int Pitch { get; set; }
    public float Velocity { get; set; }
    public double StartSec { get; set; }
    public double DurSec { get; set; }
}

internal sealed class VstBatchJobRequest
{
    public string PluginPath { get; set; } = "";
    public string ClassId { get; set; } = "";
    public string PluginName { get; set; } = "";
    public int SampleRate { get; set; } = 44100;
    public List<VstJobRequest> Jobs { get; set; } = new();
}

internal sealed class VstBatchJobResult
{
    public bool Success { get; set; }
    public string? Error { get; set; }
    public List<VstJobResult> Results { get; set; } = new();
}

internal sealed class VstJobParam
{
    public uint? Id { get; set; }
    public string? Name { get; set; }
    public double Value { get; set; }
}

internal sealed class VstJobResult
{
    public bool Success { get; set; }
    public string? Error { get; set; }
    public string? PatternName { get; set; }
    public string? ProgramWarning { get; set; }
    public int FrameCount { get; set; }
    public string? ResultJson { get; set; }
    public bool Skipped { get; set; }
    public bool Silent { get; set; }
    public float Peak { get; set; }
}

internal static class VstJobRunner
{
    public static async Task<VstJobResult> RunAsync(
        VstJobRequest request,
        int timeoutMs = 60000,
        Action<int, int, string>? onProgress = null,
        CancellationToken cancellationToken = default)
    {
        var procPath = Environment.ProcessPath;
        var isTestHost = string.IsNullOrWhiteSpace(procPath)
            || procPath.EndsWith("testhost.exe", StringComparison.OrdinalIgnoreCase)
            || procPath.EndsWith("dotnet.exe", StringComparison.OrdinalIgnoreCase);

        if (isTestHost)
        {
            return await ExecuteInProcessAsync(request);
        }

        var mcpWorker = Path.Combine(AppContext.BaseDirectory, "WaveBench.Mcp.exe");
        var workerExe = File.Exists(mcpWorker) ? mcpWorker : procPath!;

        var jobId = Guid.NewGuid().ToString("N");
        var jobPath = Path.Combine(Path.GetTempPath(), $"wavebench_vst_job_{jobId}.json");
        var resPath = jobPath + ".result.json";
        try
        {
            File.WriteAllText(jobPath, JsonSerializer.Serialize(request));
            var psi = new ProcessStartInfo
            {
                FileName = workerExe,
                Arguments = $"--vst-job \"{jobPath}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using var proc = Process.Start(psi) ?? throw new InvalidOperationException("VST-Worker-Prozess konnte nicht gestartet werden.");
            // Stream stdout for live WB_PROGRESS updates and drain stderr to avoid pipe deadlocks.
            var stdoutTask = Task.Run(async () =>
            {
                while (await proc.StandardOutput.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
                {
                    if (line.StartsWith("WB_PROGRESS|", StringComparison.Ordinal))
                    {
                        var parts = line.Split('|', 4);
                        if (parts.Length == 4 &&
                            int.TryParse(parts[1], out var cur) &&
                            int.TryParse(parts[2], out var tot))
                        {
                            onProgress?.Invoke(cur, tot, parts[3]);
                        }
                    }
                }
            }, cancellationToken);
            _ = proc.StandardError.ReadToEndAsync(cancellationToken);
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(timeoutMs);
            try
            {
                var waitTask = proc.WaitForExitAsync(cts.Token);
                await waitTask.ConfigureAwait(false);
                await stdoutTask.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try { proc.Kill(entireProcessTree: true); } catch (Exception killEx) { AppDialog.TraceCatch(killEx, "VstJobRunner.RunAsync.Kill"); }
                if (cancellationToken.IsCancellationRequested)
                    throw;
                return new VstJobResult { Success = false, Error = $"VST3-Plugin '{request.PluginName}' hat das Zeitlimit ({timeoutMs / 1000}s) überschritten." };
            }

            if (File.Exists(resPath))
            {
                var parsed = JsonSerializer.Deserialize<VstJobResult>(File.ReadAllText(resPath));
                if (parsed is not null) return parsed;
            }

            return new VstJobResult
            {
                Success = false,
                Error = $"VST3-Plugin '{request.PluginName}' ist im isolierten Worker abgestürzt (ExitCode {proc.ExitCode}). Der MCP-Server läuft weiter."
            };
        }
        finally
        {
            try { if (File.Exists(jobPath)) File.Delete(jobPath); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            try { if (File.Exists(resPath)) File.Delete(resPath); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    public static int ExecuteJobFile(string jobPath)
    {
        var resPath = jobPath + ".result.json";
        VstJobResult result;
        try
        {
            var request = JsonSerializer.Deserialize<VstJobRequest>(File.ReadAllText(jobPath))
                ?? throw new InvalidDataException("Ungültige VST-Job-Datei.");
            result = ExecuteInProcessAsync(request).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            result = new VstJobResult { Success = false, Error = ex.Message };
        }

        File.WriteAllText(resPath, JsonSerializer.Serialize(result));
        return result.Success ? 0 : 1;
    }

    public static async Task<VstBatchJobResult> RunBatchAsync(
        VstBatchJobRequest batch,
        int idleTimeoutMs = 90_000,
        Action<int, int, string>? onProgress = null,
        CancellationToken cancellationToken = default)
    {
        var procPath = Environment.ProcessPath;
        var isTestHost = string.IsNullOrWhiteSpace(procPath)
            || procPath.EndsWith("testhost.exe", StringComparison.OrdinalIgnoreCase)
            || procPath.EndsWith("dotnet.exe", StringComparison.OrdinalIgnoreCase);
        if (isTestHost)
            return await ExecuteBatchInProcessAsync(batch, onProgress, cancellationToken).ConfigureAwait(false);

        if (string.IsNullOrWhiteSpace(procPath) || !File.Exists(procPath))
            return new VstBatchJobResult { Success = false, Error = "WaveBenchPro.exe konnte für Worker-Batch nicht ermittelt werden." };

        var batchPath = Path.Combine(Path.GetTempPath(), $"wb_vst_batch_{Guid.NewGuid():N}.json");
        var resPath = batchPath + ".result.json";
        try
        {
            await File.WriteAllTextAsync(batchPath, JsonSerializer.Serialize(batch), cancellationToken).ConfigureAwait(false);
            using var proc = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = procPath,
                    Arguments = $"--vst-batch \"{batchPath}\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = System.Text.Encoding.UTF8,
                    StandardErrorEncoding = System.Text.Encoding.UTF8
                }
            };
            if (!proc.Start())
                return new VstBatchJobResult { Success = false, Error = "Worker-Batch-Prozess konnte nicht gestartet werden." };

            long lastProgressTicks = Environment.TickCount64;
            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

            // Stream live WB_PROGRESS updates from stdout and drain stderr to prevent pipe deadlocks.
            var stdoutTask = Task.Run(async () =>
            {
                try
                {
                    while (await proc.StandardOutput.ReadLineAsync(linkedCts.Token).ConfigureAwait(false) is { } line)
                    {
                        Interlocked.Exchange(ref lastProgressTicks, Environment.TickCount64);
                        if (line.StartsWith("WB_PROGRESS|", StringComparison.Ordinal))
                        {
                            var parts = line.Split('|', 4);
                            if (parts.Length == 4 &&
                                int.TryParse(parts[1], out var cur) &&
                                int.TryParse(parts[2], out var tot))
                            {
                                onProgress?.Invoke(cur, tot, parts[3]);
                            }
                        }
                    }
                }
                catch (OperationCanceledException) { }
                catch (Exception ex) { AppDialog.TraceCatch(ex, "VstJobRunner.RunBatchAsync.ReadStdout"); }
            }, CancellationToken.None);

            var stderrTask = Task.Run(async () =>
            {
                try { await proc.StandardError.ReadToEndAsync(linkedCts.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) { }
                catch (Exception ex) { AppDialog.TraceCatch(ex, "VstJobRunner.RunBatchAsync.ReadStderr"); }
            }, CancellationToken.None);

            var watchdogTask = Task.Run(async () =>
            {
                while (!proc.HasExited)
                {
                    try { await Task.Delay(500, linkedCts.Token).ConfigureAwait(false); }
                    catch (OperationCanceledException) { break; }

                    var idleMs = Environment.TickCount64 - Interlocked.Read(ref lastProgressTicks);
                    if (idleTimeoutMs > 0 && idleMs > idleTimeoutMs)
                    {
                        try { proc.Kill(entireProcessTree: true); } catch (Exception killEx) { AppDialog.TraceCatch(killEx, "VstJobRunner.Watchdog.Kill"); }
                        return true;
                    }
                }
                return false;
            }, CancellationToken.None);

            try
            {
                await proc.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try { proc.Kill(entireProcessTree: true); } catch (Exception killEx) { AppDialog.TraceCatch(killEx, "VstJobRunner.RunBatchAsync.CancelKill"); }
                linkedCts.Cancel();
                throw;
            }

            linkedCts.Cancel();
            bool timedOut = await watchdogTask.ConfigureAwait(false);
            try { await Task.WhenAll(stdoutTask, stderrTask).WaitAsync(TimeSpan.FromSeconds(2), CancellationToken.None).ConfigureAwait(false); } catch (Exception drainEx) { AppDialog.TraceCatch(drainEx, "VstJobRunner.RunBatchAsync.DrainStreams"); }

            if (timedOut)
            {
                return new VstBatchJobResult
                {
                    Success = false,
                    Error = $"VST3-Batch '{batch.PluginName}' lieferte seit {idleTimeoutMs / 1000}s keinen Fortschritt (Idle-Timeout)."
                };
            }

            if (File.Exists(resPath))
            {
                var parsed = JsonSerializer.Deserialize<VstBatchJobResult>(await File.ReadAllTextAsync(resPath, CancellationToken.None).ConfigureAwait(false));
                if (parsed is not null) return parsed;
            }

            return new VstBatchJobResult
            {
                Success = false,
                Error = $"VST3-Batch '{batch.PluginName}' ist im isolierten Worker abgestürzt (ExitCode {proc.ExitCode})."
            };
        }
        finally
        {
            try { if (File.Exists(batchPath)) File.Delete(batchPath); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            try { if (File.Exists(resPath)) File.Delete(resPath); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    public static int ExecuteBatchFile(string batchPath)
    {
        var resPath = batchPath + ".result.json";
        VstBatchJobResult batchResult;
        try
        {
            var req = JsonSerializer.Deserialize<VstBatchJobRequest>(File.ReadAllText(batchPath))
                ?? throw new InvalidDataException("Ungültige VST-Batch-Datei.");
            batchResult = ExecuteBatchInProcessAsync(req).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            batchResult = new VstBatchJobResult { Success = false, Error = ex.Message };
        }

        File.WriteAllText(resPath, JsonSerializer.Serialize(batchResult));
        return batchResult.Success ? 0 : 1;
    }

    private static void EmitProgress(Action<int, int, string>? onProgress, int current, int total, string label)
    {
        var cleanLabel = (label ?? string.Empty).Replace('\r', ' ').Replace('\n', ' ').Replace('|', '/');
        onProgress?.Invoke(current, total, cleanLabel);
        Console.Out.WriteLine($"WB_PROGRESS|{current}|{total}|{cleanLabel}");
        Console.Out.Flush();
    }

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
                            EmitProgress(onProgress, i + 1, total, $"Übersprungen: {displayLabel}");
                            continue;
                        }

                        var jobRate = job.SampleRate > 0 ? job.SampleRate : batch.SampleRate;
                        // Reuse ONE plugin instance per instrument (buffer size 512 is critical for Arturia VST3s!).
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

                        // Async-loading sampler plugins (e.g. CMI V, Emulator II V) may need extra settle time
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
                        try { plugin?.Dispose(); } catch (Exception disposeEx) { AppDialog.TraceCatch(disposeEx, "VstJobRunner.ExecuteBatchFile.ResetPlugin"); }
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
                try { plugin?.Dispose(); } catch (Exception disposeEx) { AppDialog.TraceCatch(disposeEx, "VstJobRunner.ExecuteBatchFile.DisposePlugin"); }
            }
        });
        sta.SetApartmentState(ApartmentState.STA);
        sta.Start();
        return tcs.Task;
    }

    private static Task<VstJobResult> ExecuteInProcessAsync(VstJobRequest request)
    {
        var tcs = new TaskCompletionSource<VstJobResult>();
        var sta = new Thread(() =>
        {
            try
            {
                var result = request.Kind switch
                {
                    "render_instrument_clip" => ExecuteRenderInstrumentClip(request),
                    "audition_instrument" => ExecuteAuditionInstrument(request),
                    "audition_effect" => ExecuteAuditionEffect(request),
                    "inspect_instrument" => ExecuteInspectInstrument(request),
                    "inventory_instrument" => ExecuteInventoryInstrument(request),
                    "load_vst_preset" => ExecuteLoadVstPreset(request),
                    _ => new VstJobResult { Success = false, Error = $"Unbekannter VST-Job-Typ: {request.Kind}" }
                };
                tcs.SetResult(result);
            }
            catch (Exception ex)
            {
                tcs.SetResult(new VstJobResult { Success = false, Error = ex.Message });
            }
        });
        sta.SetApartmentState(ApartmentState.STA);
        sta.Start();
        return tcs.Task;
    }

    private static VstJobResult ExecuteRenderInstrumentClip(VstJobRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.OutputWavPath))
            throw new ArgumentException("OutputWavPath fehlt.");

        var customNotes = req.Notes?.Select(n => new MidiNoteEvent(n.Pitch, n.Velocity, n.StartSec, n.DurSec)).ToList();
        var maxEndSeconds = customNotes is { Count: > 0 } ? customNotes.Max(n => n.StartSeconds + n.DurationSeconds) : 0;
        var pattern = ParsePattern(req.Pattern);

        var module = Vst3ModulePool.GetOrLoad(req.PluginPath);
        var classInfo = Vst3EffectCatalog.ResolveClassInfo(module, req.ClassId);
        Vst3Plugin? plugin = null;
        try
        {
            plugin = module.CreatePlugin(classInfo, req.SampleRate, 512);
        }
        catch (Exception ex) when (Vst3MultiOutRenderer.IsMultiOutBusError(ex))
        {
            float[] multiSamples;
            string patName;
            if (customNotes is not null)
            {
                multiSamples = Vst3MultiOutRenderer.RenderNotes(req.PluginPath, req.ClassId, req.SampleRate, req.Bpm, customNotes, (float)(maxEndSeconds + 1.0));
                patName = "CustomMIDI";
            }
            else
            {
                var notes = Vst3OfflineRenderer.GetPatternNotes(pattern, req.Bpm, out var durSec);
                multiSamples = Vst3MultiOutRenderer.RenderNotes(req.PluginPath, req.ClassId, req.SampleRate, req.Bpm, notes, durSec + 1.0f);
                patName = pattern.ToString();
            }

            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(req.OutputWavPath))!);
            using var doc = AudioDocument.FromSamples(multiSamples, 2, req.SampleRate);
            doc.SaveAsWave(req.OutputWavPath);
            return new VstJobResult { Success = true, PatternName = patName, FrameCount = doc.FrameCount };
        }
        using var ownedPlugin = plugin;

        if (req.PresetState is { Length: > 0 })
        {
            plugin.LoadState(req.PresetState);
            Vst3OfflineRenderer.WarmupPlugin(plugin, req.SampleRate, blocks: 3);
        }

        if (!string.IsNullOrWhiteSpace(req.PresetPath))
        {
            if (!File.Exists(req.PresetPath)) throw new FileNotFoundException($"Preset-Datei nicht gefunden: {req.PresetPath}");
            plugin.LoadPreset(req.PresetPath);
            Vst3OfflineRenderer.WarmupPlugin(plugin, req.SampleRate, blocks: 3);
        }

        string? programWarning = null;
        if (req.ProgramIndex.HasValue)
        {
            plugin.SendProgramChange(req.ProgramIndex.Value, 0);
        }
        else if (!string.IsNullOrWhiteSpace(req.ProgramName))
        {
            var allPrograms = new List<(int Index, string Name)>();
            int? matchedIndex = null;
            foreach (var pl in plugin.ProgramLists)
            {
                for (int idx = 0; idx < pl.Programs.Count; idx++)
                {
                    var pname = pl.Programs[idx] ?? string.Empty;
                    allPrograms.Add((idx, pname));
                    if (!matchedIndex.HasValue && pname.Contains(req.ProgramName, StringComparison.OrdinalIgnoreCase))
                        matchedIndex = idx;
                }
                if (matchedIndex.HasValue) break;
            }
            if (!matchedIndex.HasValue)
            {
                var words = req.ProgramName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (words.Length > 1)
                {
                    var wordMatch = allPrograms.FirstOrDefault(p => words.All(w => p.Name.Contains(w, StringComparison.OrdinalIgnoreCase)));
                    if (!string.IsNullOrEmpty(wordMatch.Name)) matchedIndex = wordMatch.Index;
                }
            }
            bool onlyGenericPrograms = allPrograms.Count <= 1 || allPrograms.All(p =>
                string.IsNullOrWhiteSpace(p.Name) ||
                p.Name.StartsWith("ProgramChange", StringComparison.OrdinalIgnoreCase) ||
                p.Name.StartsWith("MIDI Channel", StringComparison.OrdinalIgnoreCase));
            if (matchedIndex.HasValue)
            {
                plugin.SendProgramChange(matchedIndex.Value, 0);
            }
            else if (onlyGenericPrograms)
            {
                programWarning = $"Plugin '{req.PluginName}' stellt über VST3-ProgramLists keine benannten Presets bereit (nur generische Einträge); es wurde mit dem aktuellen/Standard-Preset gerendert.";
            }
            else
            {
                var sampleNames = string.Join(", ", allPrograms.Where(p => !string.IsNullOrWhiteSpace(p.Name)).Take(25).Select(p => $"'{p.Name}'"));
                throw new KeyNotFoundException($"Kein Programm/Preset '{req.ProgramName}' in {req.PluginName} gefunden. Verfügbare Presets (Auswahl): {sampleNames}");
            }
        }

        if (req.Parameters is not null)
        {
            foreach (var ps in req.Parameters)
            {
                Vst3Parameter? targetParam = ps.Id.HasValue
                    ? plugin.Parameters.FirstOrDefault(x => x.Id == ps.Id.Value)
                    : !string.IsNullOrWhiteSpace(ps.Name)
                        ? plugin.Parameters.FirstOrDefault(x => x.Title.Contains(ps.Name, StringComparison.OrdinalIgnoreCase))
                        : null;
                if (targetParam != null && !targetParam.IsReadOnly)
                    targetParam.NormalizedValue = Math.Clamp(ps.Value, 0.0, 1.0);
            }
        }

        float[] rendered;
        string finalPattern;
        if (customNotes is not null)
        {
            var dur = req.TotalDurationSeconds is > 0
                ? (float)req.TotalDurationSeconds.Value
                : (float)(maxEndSeconds + 1.0);
            rendered = req.SeamlessLoop
                ? Vst3OfflineRenderer.RenderSeamlessLoopNotes(plugin, req.SampleRate, customNotes, dur)
                : Vst3OfflineRenderer.RenderInstrumentNotes(plugin, req.SampleRate, customNotes, dur);
            finalPattern = "CustomMIDI";
        }
        else
        {
            rendered = Vst3OfflineRenderer.RenderInstrumentPattern(plugin, req.SampleRate, pattern);
            finalPattern = pattern.ToString();
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(req.OutputWavPath))!);
        using var outDoc = AudioDocument.FromSamples(rendered, 2, req.SampleRate);
        outDoc.SaveAsWave(req.OutputWavPath);
        return new VstJobResult
        {
            Success = true,
            PatternName = finalPattern,
            ProgramWarning = programWarning,
            FrameCount = outDoc.FrameCount
        };
    }

    private static VstJobResult ExecuteLoadVstPreset(VstJobRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.PresetPath) || !File.Exists(req.PresetPath))
            throw new FileNotFoundException($"Preset-Datei nicht gefunden: {req.PresetPath}");

        var module = Vst3ModulePool.GetOrLoad(req.PluginPath);
        var classInfo = Vst3EffectCatalog.ResolveClassInfo(module, req.ClassId);
        using var plugin = module.CreatePlugin(classInfo, req.SampleRate > 0 ? req.SampleRate : 44100, 512);
        plugin.LoadPreset(req.PresetPath);
        Vst3OfflineRenderer.WarmupPlugin(plugin, req.SampleRate > 0 ? req.SampleRate : 44100, blocks: 3);
        var state = plugin.SaveState();
        var payload = new
        {
            state_base64 = state is { Length: > 0 } ? Convert.ToBase64String(state) : null,
            state_bytes = state?.Length ?? 0
        };
        return new VstJobResult { Success = true, ResultJson = JsonSerializer.Serialize(payload) };
    }

    private static VstJobResult ExecuteAuditionInstrument(VstJobRequest req)
    {
        var probeNotes = new[]
        {
            new MidiNoteEvent(48, 0.85f, 0.0, 0.25),
            new MidiNoteEvent(60, 0.85f, 0.28, 0.30)
        };
        var presets = req.IncludePresets ? VstAudioProbe.DiscoverPresets(req.PluginName, req.Vendor, maxResults: 16) : Array.Empty<DiscoveredVstPreset>();
        var module = Vst3ModulePool.GetOrLoad(req.PluginPath);
        var classInfo = Vst3EffectCatalog.ResolveClassInfo(module, req.ClassId);
        using var plugin = module.CreatePlugin(classInfo, req.SampleRate, 512);

        var totalPrograms = plugin.ProgramLists.Sum(pl => pl.Programs.Count);
        var probeCount = totalPrograms > 0
            ? Math.Clamp(req.MaxPrograms, 1, Math.Min(32, totalPrograms - Math.Max(0, req.StartIndex)))
            : 1;

        var programNames = plugin.ProgramLists.SelectMany(pl => pl.Programs).ToList();
        var programResults = new List<object>();
        var hashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < probeCount; i++)
        {
            var idx = Math.Max(0, req.StartIndex) + i;
            if (totalPrograms > 0) plugin.SendProgramChange(idx, 0);
            var samples = Vst3OfflineRenderer.RenderInstrumentNotes(plugin, req.SampleRate, probeNotes, 0.70f);
            var profile = VstAudioProbe.ClassifyInstrumentAudio(samples, req.SampleRate);
            hashes.Add(profile.AudioHash);
            programResults.Add(new
            {
                program_index = idx,
                program_name = idx < programNames.Count ? programNames[idx] : "Current",
                profile.IsSilent,
                profile.SuggestedRole,
                profile.AttackMs,
                profile.SustainRatio,
                profile.LowEnergyRatio,
                profile.HighEnergyRatio,
                profile.ZeroCrossingRate,
                profile.AudioHash
            });
        }

        var presetResults = new List<object>();
        foreach (var preset in presets)
        {
            try
            {
                plugin.LoadPreset(preset.Path);
                var samples = Vst3OfflineRenderer.RenderInstrumentNotes(plugin, req.SampleRate, probeNotes, 0.70f);
                var profile = VstAudioProbe.ClassifyInstrumentAudio(samples, req.SampleRate);
                presetResults.Add(new
                {
                    preset.Name,
                    preset.Category,
                    preset.Path,
                    profile.IsSilent,
                    profile.SuggestedRole,
                    profile.AttackMs,
                    profile.SustainRatio,
                    profile.LowEnergyRatio,
                    profile.HighEnergyRatio,
                    profile.ZeroCrossingRate
                });
            }
            catch (Exception ex)
            {
                presetResults.Add(new { preset.Name, preset.Category, preset.Path, error = ex.Message });
            }
        }

        var programChangeEffective = probeCount <= 1 || hashes.Count > 1;
        var payload = new
        {
            instrument = req.PluginName,
            program_change_effective = programChangeEffective,
            note = programChangeEffective
                ? "ProgramChange wechselt den Klang."
                : "ProgramChange liefert bei diesem Plugin identisches Audio (wird ignoriert); nutze .vstpreset-Dateien oder Parameter.",
            probed_programs = programResults,
            probed_vstpresets = presetResults
        };

        return new VstJobResult { Success = true, ResultJson = JsonSerializer.Serialize(payload) };
    }

    private static VstJobResult ExecuteInventoryInstrument(VstJobRequest req)
    {
        var pluginDir = string.IsNullOrWhiteSpace(req.PluginPath) ? null : Path.GetDirectoryName(req.PluginPath);
        var extraRoots = string.IsNullOrWhiteSpace(pluginDir) ? null : new[] { pluginDir };
        var presets = VstAudioProbe.DiscoverPresets(req.PluginName, req.Vendor, extraRoots, maxResults: int.MaxValue);

        var module = Vst3ModulePool.GetOrLoad(req.PluginPath);
        var classInfo = Vst3EffectCatalog.ResolveClassInfo(module, req.ClassId);
        using var plugin = module.CreatePlugin(classInfo, req.SampleRate, 512);

        var lists = plugin.ProgramLists
            .Select(pl => (pl.Name ?? string.Empty, (IReadOnlyList<string>)pl.Programs))
            .ToList();
        var programs = VstProgramQuery.EnumerateProgramLists(lists);
        int maxPerInst = req.MaxPrograms > 0 ? req.MaxPrograms : int.MaxValue;
        bool hasOnlyGenericPrograms = programs.Count > 1 && programs.All(p =>
            string.IsNullOrWhiteSpace(p.Name) ||
            p.Name.StartsWith("ProgramChange", StringComparison.OrdinalIgnoreCase) ||
            p.Name.StartsWith("MIDI Channel", StringComparison.OrdinalIgnoreCase));

        // Always prioritize user-saved/discovered .vstpreset files first so generic ProgramChange lists never starve them.
        var presetsToProbe = presets.Take(maxPerInst).ToList();
        int remainingBudget = maxPerInst == int.MaxValue ? int.MaxValue : Math.Max(0, maxPerInst - presetsToProbe.Count);
        var programsToProbe = hasOnlyGenericPrograms && presetsToProbe.Count > 0
            ? programs.Take(Math.Min(2, remainingBudget)).ToList()
            : hasOnlyGenericPrograms
                ? programs.Take(Math.Min(4, maxPerInst)).ToList()
                : programs.Take(remainingBudget).ToList();
        int totalToProbe = programsToProbe.Count + presetsToProbe.Count;
        int doneProbe = 0;

        static void ReportProgress(int done, int total, string label)
        {
            Console.Out.WriteLine($"WB_PROGRESS|{done}|{total}|{label}");
            Console.Out.Flush();
        }

        VstAudioProbe.RegisterProbeSummary FastProbe(Vst3Plugin targetPlugin)
        {
            var c3Audio = Vst3OfflineRenderer.RenderInstrumentNotes(
                targetPlugin, req.SampleRate, [new MidiNoteEvent(48, 0.85f, 0.0, 0.25)], 0.45f);
            var c3 = VstAudioProbe.ClassifyInstrumentAudio(c3Audio, req.SampleRate);
            if (!c3.IsSilent && c3.LowEnergyRatio <= 0.35)
                return new VstAudioProbe.RegisterProbeSummary("C3", "C3", "C3", c3);

            var c2Audio = Vst3OfflineRenderer.RenderInstrumentNotes(
                targetPlugin, req.SampleRate, [new MidiNoteEvent(36, 0.85f, 0.0, 0.25)], 0.45f);
            var c2 = VstAudioProbe.ClassifyInstrumentAudio(c2Audio, req.SampleRate);
            if (!c2.IsSilent && (c3.IsSilent || c2.Rms >= c3.Rms))
                return new VstAudioProbe.RegisterProbeSummary("C2", "C2", c3.IsSilent ? "C2" : "C3", c2);

            return new VstAudioProbe.RegisterProbeSummary("C3", c2.IsSilent ? "C3" : "C2", "C3", c3);
        }

        if (programs.Count == 0 && presets.Count == 0)
        {
            var unsupported = new PresetInventoryInstrument(
                req.ClassId,
                req.PluginName,
                req.Vendor,
                req.PluginPath,
                File.Exists(req.PluginPath) ? File.GetLastWriteTimeUtc(req.PluginPath) : DateTime.MinValue,
                string.Empty,
                "unsupported",
                ProgramChangeEffective: false,
                PresetFileOnly: false,
                ErrorMessage: "Plugin exposes neither VST3 ProgramLists nor discoverable .vstpreset files.",
                LastProbedUtc: DateTime.UtcNow,
                Entries: Array.Empty<PresetInventoryEntry>());
            return new VstJobResult { Success = true, ResultJson = JsonSerializer.Serialize(unsupported) };
        }

        var entries = new List<PresetInventoryEntry>();
        var programHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string? firstProgramHash = null;

        for (int i = 0; i < programsToProbe.Count; i++)
        {
            var prog = programsToProbe[i];
            doneProbe++;
            ReportProgress(doneProbe, totalToProbe, prog.Name);
            try
            {
                plugin.SendProgramChange(prog.GlobalIndex, 0);
                var reg = FastProbe(plugin);
                var p = reg.BestProfile;
                if (!string.IsNullOrWhiteSpace(p.AudioHash))
                {
                    programHashes.Add(p.AudioHash);
                    firstProgramHash ??= p.AudioHash;
                }

                var status = p.IsSilent ? "silent" : "ok";
                var bucket = SampleBuckets.MapProfileToBucket(p);
                entries.Add(new PresetInventoryEntry(
                    $"prog_{prog.GlobalIndex}",
                    "program",
                    prog.GlobalIndex,
                    prog.Name,
                    PresetPath: null,
                    VendorFolder: null,
                    Status: status,
                    SuggestedRole: p.SuggestedRole,
                    Bucket: bucket,
                    BestRegister: reg.BestRegister,
                    RegisterLow: reg.RegisterLow,
                    RegisterHigh: reg.RegisterHigh,
                    AttackMs: p.AttackMs,
                    SustainRatio: p.SustainRatio,
                    LowEnergyRatio: p.LowEnergyRatio,
                    HighEnergyRatio: p.HighEnergyRatio,
                    ZeroCrossingRate: p.ZeroCrossingRate,
                    Peak: p.Peak,
                    Rms: p.Rms,
                    AudioHash: p.AudioHash,
                    IsSilent: p.IsSilent,
                    ErrorMessage: null,
                    ProbedUtc: DateTime.UtcNow));
            }
            catch (Exception ex)
            {
                entries.Add(new PresetInventoryEntry(
                    $"prog_{prog.GlobalIndex}",
                    "program",
                    prog.GlobalIndex,
                    prog.Name,
                    null,
                    null,
                    "failed",
                    null,
                    null,
                    null,
                    null,
                    null,
                    0, 0, 0, 0, 0, 0, 0,
                    null,
                    false,
                    ex.Message,
                    DateTime.UtcNow));
            }
        }

        bool allGenericProgramNames = programsToProbe.Count > 1 && programsToProbe.All(p =>
            string.IsNullOrWhiteSpace(p.Name) ||
            p.Name.StartsWith("ProgramChange", StringComparison.OrdinalIgnoreCase) ||
            p.Name.StartsWith("MIDI Channel", StringComparison.OrdinalIgnoreCase));

        bool profilesNearlyIdentical = false;
        var probedProgramEntries = entries.Where(e => e.SourceKind == "program" && !e.IsSilent).ToList();
        if (allGenericProgramNames && probedProgramEntries.Count > 1)
        {
            var first = probedProgramEntries[0];
            profilesNearlyIdentical = probedProgramEntries.Skip(1).All(e =>
                Math.Abs(e.Rms - first.Rms) < 0.025f &&
                Math.Abs(e.AttackMs - first.AttackMs) < 8.0 &&
                Math.Abs(e.LowEnergyRatio - first.LowEnergyRatio) < 0.025 &&
                Math.Abs(e.HighEnergyRatio - first.HighEnergyRatio) < 0.025 &&
                Math.Abs(e.ZeroCrossingRate - first.ZeroCrossingRate) < 0.015);
        }

        bool programChangeEffective = programsToProbe.Count <= 1 || (programHashes.Count > 1 && !profilesNearlyIdentical);
        bool presetFileOnly = programsToProbe.Count > 1 && (programHashes.Count <= 1 || profilesNearlyIdentical);
        if (presetFileOnly)
        {
            bool keptFirst = false;
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].SourceKind != "program") continue;
                if (!keptFirst) { keptFirst = true; continue; }
                entries[i] = entries[i] with { Status = "duplicate-of-first" };
            }
        }

        for (int i = 0; i < presetsToProbe.Count; i++)
        {
            var preset = presetsToProbe[i];
            doneProbe++;
            ReportProgress(doneProbe, totalToProbe, preset.Name);
            try
            {
                plugin.LoadPreset(preset.Path);
                var reg = FastProbe(plugin);
                var p = reg.BestProfile;
                var status = p.IsSilent ? "silent" : "ok";
                var bucket = SampleBuckets.MapProfileToBucket(p);
                entries.Add(new PresetInventoryEntry(
                    $"preset_{i}",
                    "vstpreset",
                    ProgramIndex: null,
                    ProgramName: preset.Name,
                    PresetPath: preset.Path,
                    VendorFolder: preset.VendorFolder ?? preset.Category,
                    Status: status,
                    SuggestedRole: p.SuggestedRole,
                    Bucket: bucket,
                    BestRegister: reg.BestRegister,
                    RegisterLow: reg.RegisterLow,
                    RegisterHigh: reg.RegisterHigh,
                    AttackMs: p.AttackMs,
                    SustainRatio: p.SustainRatio,
                    LowEnergyRatio: p.LowEnergyRatio,
                    HighEnergyRatio: p.HighEnergyRatio,
                    ZeroCrossingRate: p.ZeroCrossingRate,
                    Peak: p.Peak,
                    Rms: p.Rms,
                    AudioHash: p.AudioHash,
                    IsSilent: p.IsSilent,
                    ErrorMessage: null,
                    ProbedUtc: DateTime.UtcNow));
            }
            catch (Exception ex)
            {
                entries.Add(new PresetInventoryEntry(
                    $"preset_{i}",
                    "vstpreset",
                    null,
                    preset.Name,
                    preset.Path,
                    preset.VendorFolder ?? preset.Category,
                    "failed",
                    null, null, null, null, null,
                    0, 0, 0, 0, 0, 0, 0,
                    null, false, ex.Message, DateTime.UtcNow));
            }
        }

        var instStatus = presetFileOnly ? "presetFileOnly" : "ok";
        var resultPayload = new PresetInventoryInstrument(
            req.ClassId,
            req.PluginName,
            req.Vendor,
            req.PluginPath,
            File.Exists(req.PluginPath) ? File.GetLastWriteTimeUtc(req.PluginPath) : DateTime.MinValue,
            string.Empty,
            instStatus,
            programChangeEffective,
            presetFileOnly,
            ErrorMessage: null,
            LastProbedUtc: DateTime.UtcNow,
            Entries: entries);

        return new VstJobResult { Success = true, ResultJson = JsonSerializer.Serialize(resultPayload) };
    }

    private static VstJobResult ExecuteAuditionEffect(VstJobRequest req)
    {
        var dry = VstAudioProbe.CreateEffectProbeInput(req.SampleRate);
        var module = Vst3ModulePool.GetOrLoad(req.PluginPath);
        var classInfo = Vst3EffectCatalog.ResolveClassInfo(module, req.ClassId);
        var descriptor = new Vst3EffectDescriptor(req.PluginName, req.Vendor, req.PluginPath, classInfo, classInfo.SubCategories);

        if (!string.IsNullOrWhiteSpace(req.PresetPath))
        {
            if (!File.Exists(req.PresetPath)) throw new FileNotFoundException($"Preset-Datei nicht gefunden: {req.PresetPath}");
            using var plugin = module.CreatePlugin(classInfo, req.SampleRate, 512);
            plugin.LoadPreset(req.PresetPath);
        }

        var slot = new TrackEffectSlot(Guid.NewGuid(), NativeEffectKind.Gain, new EffectSettings(), true, descriptor);
        var warnings = new List<string>();
        var wet = TrackEffectChainRenderer.Process(dry, new[] { slot }, req.SampleRate, w => warnings.Add(w), failOnVstError: true);
        var profile = VstAudioProbe.ClassifyEffectAudio(dry, wet, req.SampleRate);

        var payload = new
        {
            effect = req.PluginName,
            preset_path = req.PresetPath,
            subCategories = classInfo.SubCategories,
            warnings,
            profile
        };

        return new VstJobResult { Success = true, ResultJson = JsonSerializer.Serialize(payload) };
    }

    private static VstJobResult ExecuteInspectInstrument(VstJobRequest req)
    {
        try
        {
            var module = Vst3ModulePool.GetOrLoad(req.PluginPath);
            var classInfo = Vst3EffectCatalog.ResolveClassInfo(module, req.ClassId);
            using var plugin = module.CreatePlugin(classInfo, 44100, 512);

            var programLists = plugin.ProgramLists.Select(pl => new
            {
                id = pl.Id,
                name = pl.Name,
                program_count = pl.Programs.Count,
                programs = pl.Programs.Select((pname, idx) => new { index = idx, name = pname }).Take(128).ToArray(),
                drum_programs = pl.Programs
                    .Select((pname, idx) => new { index = idx, name = pname })
                    .Where(x => x.name.Contains("drum", StringComparison.OrdinalIgnoreCase) ||
                                x.name.Contains("kit", StringComparison.OrdinalIgnoreCase) ||
                                x.name.Contains("perc", StringComparison.OrdinalIgnoreCase) ||
                                x.name.Contains("808", StringComparison.OrdinalIgnoreCase) ||
                                x.name.Contains("909", StringComparison.OrdinalIgnoreCase))
                    .Take(32).ToArray()
            }).ToArray();

            var parameters = plugin.Parameters
                .Where(p => !p.IsHidden && !p.IsReadOnly)
                .Where(p => string.IsNullOrWhiteSpace(req.ParameterFilter) || p.Title.Contains(req.ParameterFilter, StringComparison.OrdinalIgnoreCase))
                .Take(Math.Clamp(req.MaxParameters, 1, 256))
                .Select(p => new
                {
                    id = p.Id,
                    title = p.Title,
                    units = p.Units,
                    normalized_value = Math.Round(p.NormalizedValue, 4),
                    display_value = p.DisplayValue
                }).ToArray();

            var discoveredPresets = VstAudioProbe.DiscoverPresets(req.PluginName, req.Vendor);
            var hasNamedPrograms = programLists.Any(pl => pl.programs.Any(p =>
                !string.IsNullOrWhiteSpace(p.name) &&
                !p.name.StartsWith("ProgramChange", StringComparison.OrdinalIgnoreCase) &&
                !p.name.StartsWith("MIDI Channel", StringComparison.OrdinalIgnoreCase)));

            var payload = new
            {
                name = req.PluginName,
                vendor = req.Vendor,
                subCategories = req.SubCategories ?? "",
                role_hints = req.RoleHints ?? Array.Empty<string>(),
                supports_drums_or_percussion = req.HasDrums || programLists.Any(pl => pl.drum_programs.Length > 0),
                is_instrument = plugin.IsInstrument,
                input_channels = plugin.InputChannelCount,
                output_channels = plugin.OutputChannelCount,
                supports_program_change = plugin.SupportsProgramChange,
                has_named_vst3_programs = hasNamedPrograms,
                current_program = plugin.CurrentProgram,
                program_lists = programLists,
                vstpresets = discoveredPresets.Select(p => new { p.Name, p.Category, p.Path }).ToArray(),
                total_parameters = plugin.Parameters.Count,
                parameters = parameters
            };

            return new VstJobResult { Success = true, ResultJson = JsonSerializer.Serialize(payload) };
        }
        catch (Exception ex) when (Vst3MultiOutRenderer.IsMultiOutBusError(ex))
        {
            var info = Vst3MultiOutRenderer.Inspect(req.PluginPath, req.ClassId);
            var payload = new
            {
                name = req.PluginName,
                vendor = req.Vendor,
                subCategories = req.SubCategories ?? "",
                role_hints = req.RoleHints ?? Array.Empty<string>(),
                supports_drums_or_percussion = true,
                multi_bus_fallback = true,
                audio_output_buses = info.AudioOutputBuses,
                event_input_buses = info.EventInputBuses,
                bus_names = info.BusNames
            };
            return new VstJobResult { Success = true, ResultJson = JsonSerializer.Serialize(payload) };
        }
    }

    private static InstrumentPattern ParsePattern(string? patternStr) => patternStr?.ToLowerInvariant() switch
    {
        "chordcmajor" or "chord" => InstrumentPattern.ChordCMajor,
        "chordaminor" => InstrumentPattern.ChordAMinor,
        "arpeggio" => InstrumentPattern.Arpeggio120Bpm,
        "notec2" or "bass" => InstrumentPattern.NoteC2Bass,
        "notec4" => InstrumentPattern.NoteC4High,
        "notec3" => InstrumentPattern.NoteC3Mid,
        _ => InstrumentPattern.Bassline120Bpm
    };
}