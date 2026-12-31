using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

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

internal static partial class VstJobRunner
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
                try { proc.Kill(entireProcessTree: true); } catch (Exception killEx) { DiagnosticsLog.TraceCatch(killEx, "VstJobRunner.RunAsync.Kill"); }
                if (cancellationToken.IsCancellationRequested)
                    throw;
                return new VstJobResult { Success = false, Error = $"VST3 plugin '{request.PluginName}' timed out after {timeoutMs / 1000}s." };
            }

            if (File.Exists(resPath))
            {
                var parsed = JsonSerializer.Deserialize<VstJobResult>(File.ReadAllText(resPath));
                if (parsed is not null) return parsed;
            }

            return new VstJobResult
            {
                Success = false,
                Error = $"VST3 plugin '{request.PluginName}' crashed in isolated worker (ExitCode {proc.ExitCode}). The MCP server continues running."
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
                ?? throw new InvalidDataException("Invalid VST job file.");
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
            return new VstBatchJobResult { Success = false, Error = "Could not resolve WaveBenchPro.exe path for worker batch." };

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
                catch (Exception ex) { DiagnosticsLog.TraceCatch(ex, "VstJobRunner.RunBatchAsync.ReadStdout"); }
            }, CancellationToken.None);

            var stderrTask = Task.Run(async () =>
            {
                try { await proc.StandardError.ReadToEndAsync(linkedCts.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) { }
                catch (Exception ex) { DiagnosticsLog.TraceCatch(ex, "VstJobRunner.RunBatchAsync.ReadStderr"); }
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
                        try { proc.Kill(entireProcessTree: true); } catch (Exception killEx) { DiagnosticsLog.TraceCatch(killEx, "VstJobRunner.Watchdog.Kill"); }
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
                try { proc.Kill(entireProcessTree: true); } catch (Exception killEx) { DiagnosticsLog.TraceCatch(killEx, "VstJobRunner.RunBatchAsync.CancelKill"); }
                linkedCts.Cancel();
                throw;
            }

            linkedCts.Cancel();
            bool timedOut = await watchdogTask.ConfigureAwait(false);
            try { await Task.WhenAll(stdoutTask, stderrTask).WaitAsync(TimeSpan.FromSeconds(2), CancellationToken.None).ConfigureAwait(false); } catch (Exception drainEx) { DiagnosticsLog.TraceCatch(drainEx, "VstJobRunner.RunBatchAsync.DrainStreams"); }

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
                Error = $"VST3 batch '{batch.PluginName}' crashed in isolated worker (ExitCode {proc.ExitCode})."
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
                ?? throw new InvalidDataException("Invalid VST batch file.");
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
}