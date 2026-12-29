using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using NAudio.Vst3;

namespace WaveBenchPro.Mcp;

internal sealed record KeyMapProcessResult(bool Success, int ExitCode, string LogPath, string Message, string? OutputPath = null);

/// <summary>
/// Process-isolated runner for the experimental Key-Map / Multi-Sound Extractor:
/// - Phase 1 (--vst-capture): opens plugin editor in its own short-lived child process, saves raw_state (.state) on close.
/// - Phase 2 (--vst-keymap): single-pass continuous MIDI render (reset=False, buffer_size=512) in its own child process.
/// - Fallback (recorded_wav): slices an existing multi-note WAV without loading any VST3 plugin.
/// </summary>
internal static class VstKeyMapRunner
{
    public const int AccessViolationExitCodeSigned = -1073741819; // 0xC0000005 / 3221225477

    public static async Task<KeyMapProcessResult> CaptureStateAsync(
        KeyMapCaptureJob job,
        Action<string>? onStatus = null,
        CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(SampleFactoryKeyMap.StatesDir);
        Directory.CreateDirectory(SampleFactoryKeyMap.LogsDir);
        var logPath = Path.Combine(SampleFactoryKeyMap.LogsDir, $"keymap_capture_{DateTime.UtcNow:yyyyMMdd_HHmmss}.log");
        var jobPath = Path.Combine(Path.GetTempPath(), $"wb_km_cap_{Guid.NewGuid():N}.json");
        try
        {
            await File.WriteAllTextAsync(jobPath, JsonSerializer.Serialize(job, SampleFactoryWorkspace.JsonOptions), cancellationToken).ConfigureAwait(false);
            var (exitCode, lastEventMsg) = await RunChildAsync($"--vst-capture \"{jobPath}\"", logPath, timeoutSeconds: 600, onStatus, cancellationToken).ConfigureAwait(false);
            if (exitCode == AccessViolationExitCodeSigned)
                return new KeyMapProcessResult(false, exitCode, logPath,
                    $"Plugin crash in editor process (0xC0000005). Use 'Slice Recorded WAV' as fallback. Log: {logPath}");
            if (exitCode == 0 && File.Exists(job.StateOutPath) && new FileInfo(job.StateOutPath).Length > 0)
                return new KeyMapProcessResult(true, 0, logPath, lastEventMsg ?? "State saved.", job.StateOutPath);
            return new KeyMapProcessResult(false, exitCode, logPath, lastEventMsg ?? $"State capture failed (Exit {exitCode}). Log: {logPath}");
        }
        finally
        {
            if (File.Exists(jobPath)) try { File.Delete(jobPath); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    public static async Task<KeyMapProcessResult> ExtractKeysAsync(
        KeyMapExtractJob job,
        Action<string>? onStatus = null,
        CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(SampleFactoryKeyMap.LogsDir);
        Directory.CreateDirectory(job.OutDir);
        var logPath = Path.Combine(SampleFactoryKeyMap.LogsDir, $"keymap_{DateTime.UtcNow:yyyyMMdd_HHmmss}.log");

        // Safe fallback: zero VST3 loading!
        if (string.Equals(job.SourceType, "recorded_wav", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(job.SourceWavPath) || !File.Exists(job.SourceWavPath))
                return new KeyMapProcessResult(false, 1, logPath, "Recorded WAV file not found.");
            try
            {
                onStatus?.Invoke("Slicing recorded WAV…");
                var logLines = new List<string>();
                var raw = await Task.Run(() =>
                {
                    using var doc = AudioDocument.Load(job.SourceWavPath);
                    var stereo = doc.Channels == 2 ? doc.Samples : ToStereo(doc.Samples, doc.Channels);
                    var jobCopy = new KeyMapExtractJob
                    {
                        Experimental = true,
                        SourceType = "recorded_wav",
                        Instrument = job.Instrument,
                        KitName = job.KitName,
                        SourceWavPath = job.SourceWavPath,
                        OutDir = job.OutDir,
                        MidiStart = job.MidiStart,
                        MidiEnd = job.MidiEnd,
                        Velocities = job.Velocities,
                        SampleRate = doc.SampleRate,
                        SlotSec = job.SlotSec,
                        StartPadSec = 0.0,
                        NormalizeDb = job.NormalizeDb,
                        Overwrite = job.Overwrite
                    };
                    return SampleFactoryKeyMap.SliceAndAnalyze(stereo, jobCopy, line =>
                    {
                        lock (logLines) logLines.Add(line);
                        if (line.StartsWith("SF_EVENT:", StringComparison.Ordinal))
                            onStatus?.Invoke(FormatEventStatus(line));
                    });
                }, cancellationToken).ConfigureAwait(false);
                await File.WriteAllLinesAsync(logPath, logLines, Encoding.UTF8, CancellationToken.None).ConfigureAwait(false);
                var idxPath = Path.Combine(job.OutDir, "preset_index.json");
                return new KeyMapProcessResult(true, 0, logPath, $"Sliced {raw.Samples.Count} sounds.", idxPath);
            }
            catch (Exception ex)
            {
                await File.WriteAllTextAsync(logPath, ex.ToString(), Encoding.UTF8, CancellationToken.None).ConfigureAwait(false);
                return new KeyMapProcessResult(false, 1, logPath, $"WAV slicing failed: {ex.Message}");
            }
        }

        // Disk space check before rendering.
        int noteCount = Math.Max(1, job.MidiEnd - job.MidiStart + 1) * Math.Max(1, job.Velocities.Count);
        double totalSec = noteCount * Math.Clamp(job.SlotSec, 0.3, 15.0);
        int timeoutSec = Math.Max(180, (int)Math.Ceiling(totalSec * 2.5));

        var jobPath = Path.Combine(Path.GetTempPath(), $"wb_km_ext_{Guid.NewGuid():N}.json");
        try
        {
            await File.WriteAllTextAsync(jobPath, JsonSerializer.Serialize(job, SampleFactoryWorkspace.JsonOptions), cancellationToken).ConfigureAwait(false);
            var (exitCode, lastEventMsg) = await RunChildAsync($"--vst-keymap \"{jobPath}\"", logPath, timeoutSec, onStatus, cancellationToken).ConfigureAwait(false);
            if (exitCode == AccessViolationExitCodeSigned)
                return new KeyMapProcessResult(false, exitCode, logPath,
                    $"Plugin crash in headless renderer (0xC0000005). Use 'Slice Recorded WAV' as fallback. Log: {logPath}");
            var idxPath = Path.Combine(job.OutDir, "preset_index.json");
            if (exitCode == 0 && File.Exists(idxPath))
                return new KeyMapProcessResult(true, 0, logPath, lastEventMsg ?? "Key-Map extraction finished.", idxPath);
            return new KeyMapProcessResult(false, exitCode, logPath, lastEventMsg ?? $"Extraction failed (Exit {exitCode}). Log: {logPath}");
        }
        finally
        {
            if (File.Exists(jobPath)) try { File.Delete(jobPath); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private static async Task<(int ExitCode, string? LastMessage)> RunChildAsync(
        string arguments,
        string logPath,
        int timeoutSeconds,
        Action<string>? onStatus,
        CancellationToken cancellationToken)
    {
        var exePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
            return (1, "WaveBenchPro.exe path not found.");

        using var logWriter = new StreamWriter(logPath, append: false, Encoding.UTF8) { AutoFlush = true };
        var psi = new ProcessStartInfo
        {
            FileName = exePath,
            Arguments = arguments,
            UseShellExecute = false,
            CreateNoWindow = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to launch child worker process.");
        string? lastMsg = null;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));

        var stdoutTask = Task.Run(async () =>
        {
            try
            {
                while (await proc.StandardOutput.ReadLineAsync(cts.Token).ConfigureAwait(false) is { } line)
                {
                    await logWriter.WriteLineAsync(line).ConfigureAwait(false);
                    if (line.StartsWith("SF_EVENT:", StringComparison.Ordinal))
                    {
                        var friendly = FormatEventStatus(line);
                        lastMsg = friendly;
                        onStatus?.Invoke(friendly);
                    }
                }
            }
            catch (Exception ex) { AppDialog.TraceCatch(ex, "VstKeyMapRunner.ReadStream"); }
        }, CancellationToken.None);

        var stderrTask = Task.Run(async () =>
        {
            try
            {
                while (await proc.StandardError.ReadLineAsync(cts.Token).ConfigureAwait(false) is { } line)
                    await logWriter.WriteLineAsync("[STDERR] " + line).ConfigureAwait(false);
            }
            catch (Exception ex) { AppDialog.TraceCatch(ex, "VstKeyMapRunner.ReadStream"); }
        }, CancellationToken.None);

        try
        {
            await proc.WaitForExitAsync(cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try { proc.Kill(entireProcessTree: true); } catch (Exception killEx) { AppDialog.TraceCatch(killEx, "VstKeyMapRunner.Kill"); }
            if (cancellationToken.IsCancellationRequested)
                throw;
            return (-1, $"Timeout after {timeoutSeconds}s. Log: {logPath}");
        }

        try { await Task.WhenAll(stdoutTask, stderrTask).WaitAsync(TimeSpan.FromSeconds(2), CancellationToken.None).ConfigureAwait(false); } catch (Exception drainEx) { AppDialog.TraceCatch(drainEx, "VstKeyMapRunner.DrainStreams"); }
        return (proc.ExitCode, lastMsg);
    }

    private static string FormatEventStatus(string sfEventLine)
    {
        try
        {
            using var doc = JsonDocument.Parse(sfEventLine["SF_EVENT:".Length..]);
            var r = doc.RootElement;
            var ev = r.TryGetProperty("event", out var e) ? e.GetString() : "";
            return ev switch
            {
                "loading_plugin" => $"Loading {GetStr(r, "instrument")}…",
                "waiting_for_editor" => GetStr(r, "hint") ?? "Choose kit in editor, then close editor window.",
                "state_saved" => $"State saved ({GetInt(r, "bytes")} bytes).",
                "rendering_single_pass" => $"Rendering single-pass ({GetInt(r, "count")} keys)…",
                "slot_saved" => $"Extracted {GetStr(r, "key")} ({GetStr(r, "guess")}, {GetInt(r, "dur_ms")} ms)",
                "keymap_done" => $"Done: {GetInt(r, "saved")} sounds extracted.",
                "error" => GetStr(r, "message") ?? "Worker error",
                _ => ev ?? string.Empty
            };
        }
        catch
        {
            return sfEventLine;
        }
    }

    private static string? GetStr(JsonElement r, string prop) =>
        r.TryGetProperty(prop, out var el) ? el.GetString() : null;
    private static int GetInt(JsonElement r, string prop) =>
        r.TryGetProperty(prop, out var el) && el.TryGetInt32(out var v) ? v : 0;

    private static void EmitEvent(object payload)
    {
        Console.Out.WriteLine("SF_EVENT:" + JsonSerializer.Serialize(payload));
        Console.Out.Flush();
    }

    private static float[] ToStereo(float[] samples, int channels)
    {
        if (channels == 2) return samples;
        int frames = samples.Length / Math.Max(1, channels);
        var stereo = new float[frames * 2];
        for (int f = 0; f < frames; f++)
        {
            float v = samples[f * channels];
            stereo[f * 2] = v;
            stereo[f * 2 + 1] = channels > 1 ? samples[f * channels + 1] : v;
        }
        return stereo;
    }

    /// <summary>Child-process entry point for --vst-capture.</summary>
    public static int ExecuteCaptureFile(string jobPath)
    {
        try
        {
            var job = JsonSerializer.Deserialize<KeyMapCaptureJob>(File.ReadAllText(jobPath), SampleFactoryWorkspace.JsonOptions)
                ?? throw new InvalidDataException("Invalid capture job file.");
            EmitEvent(new { @event = "loading_plugin", instrument = job.Instrument, vst3_path = job.Vst3Path });

            var module = Vst3ModulePool.GetOrLoad(job.Vst3Path);
            var classInfo = Vst3EffectCatalog.ResolveClassInfo(module, job.ClassId);
            using var plugin = module.CreatePlugin(classInfo, 44100, 512);

            // Load existing state if present so user can tweak the kit.
            if (File.Exists(job.StateOutPath))
            {
                try { plugin.LoadState(File.ReadAllBytes(job.StateOutPath)); } catch (Exception ex) { AppDialog.TraceCatch(ex, "VstKeyMapRunner.ExecuteCapture.LoadState"); }
            }

            EmitEvent(new { @event = "waiting_for_editor", hint = "Choose kit in editor (optionally turn reverb/delay off), then close editor." });

            using var view = plugin.CreateView() ?? throw new InvalidOperationException("Plugin provides no native editor view.");
            var viewSize = view.GetSize();
            var hostWindow = new Window
            {
                Title = $"{job.Instrument} — Choose Kit & Close Window (Experimental)",
                Width = Math.Max(480, viewSize.Width + 24),
                Height = Math.Max(320, viewSize.Height + 48),
                WindowStartupLocation = WindowStartupLocation.CenterScreen
            };
            var editor = new VstEditorHost(view, 1.0);
            hostWindow.Content = editor;
            hostWindow.Closed += (_, _) => { try { editor.Dispose(); } catch (Exception ex) { AppDialog.TraceCatch(ex, "VstKeyMapRunner.ExecuteCapture.DisposeEditor"); } };
            hostWindow.ShowDialog();

            var state = plugin.SaveState();
            if (state is null || state.Length == 0)
            {
                EmitEvent(new { @event = "error", message = "Plugin returned empty state." });
                return 1;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(job.StateOutPath))!);
            File.WriteAllBytes(job.StateOutPath, state);
            EmitEvent(new { @event = "state_saved", path = job.StateOutPath, bytes = state.Length });
            return 0;
        }
        catch (Exception ex)
        {
            EmitEvent(new { @event = "error", message = ex.Message });
            return 1;
        }
    }

    /// <summary>
    /// Child-process entry point for --vst-keymap.
    /// Renders ALL keys in ONE continuous single-pass sequence (reset=False, buffer_size=512).
    /// </summary>
    public static int ExecuteExtractFile(string jobPath)
    {
        try
        {
            var job = JsonSerializer.Deserialize<KeyMapExtractJob>(File.ReadAllText(jobPath), SampleFactoryWorkspace.JsonOptions)
                ?? throw new InvalidDataException("Invalid keymap extract job file.");

            int sr = job.SampleRate > 0 ? job.SampleRate : 44100;
            int midiStart = Math.Clamp(job.MidiStart, 0, 127);
            int midiEnd = Math.Clamp(job.MidiEnd, midiStart, 127);
            var velocities = job.Velocities is { Count: > 0 } ? job.Velocities : [120];
            double slotSec = Math.Clamp(job.SlotSec, 0.3, 15.0);
            double startPad = Math.Clamp(job.StartPadSec, 0.0, 0.5);
            double holdSec = Math.Clamp(job.HoldSec, 0.05, Math.Max(0.1, slotSec - startPad - 0.1));

            EmitEvent(new { @event = "loading_plugin", instrument = job.Instrument, vst3_path = job.Vst3Path });
            var module = Vst3ModulePool.GetOrLoad(job.Vst3Path);
            var classInfo = Vst3EffectCatalog.ResolveClassInfo(module, job.ClassId);
            using var plugin = module.CreatePlugin(classInfo, sr, 512);

            if (string.Equals(job.SourceType, "state_file", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(job.StatePath) && File.Exists(job.StatePath))
            {
                plugin.LoadState(File.ReadAllBytes(job.StatePath));
                Vst3OfflineRenderer.WarmupPlugin(plugin, sr, blocks: 3);
            }
            else if (string.Equals(job.SourceType, "preset_file", StringComparison.OrdinalIgnoreCase) &&
                     !string.IsNullOrWhiteSpace(job.StatePath) && File.Exists(job.StatePath))
            {
                if (job.StatePath.EndsWith(".vstpreset", StringComparison.OrdinalIgnoreCase))
                {
                    plugin.LoadPreset(job.StatePath);
                }
                else
                {
                    var rawBytes = File.ReadAllBytes(job.StatePath);
                    plugin.LoadState(Vst3MultiOutRenderer.EncodeState(rawBytes, rawBytes));
                }
                Vst3OfflineRenderer.WarmupPlugin(plugin, sr, blocks: 3);
            }

            // Build ONE continuous MIDI sequence — NO reset between keys (avoids multi-sound VST3 0xC0000005 crashes).
            var notes = new List<MidiNoteEvent>();
            int slotIndex = 0;
            foreach (var v in velocities)
            {
                float vf = Math.Clamp(v / 127.0f, 0.05f, 1.0f);
                for (int m = midiStart; m <= midiEnd; m++)
                {
                    double t0 = slotIndex * slotSec + startPad;
                    notes.Add(new MidiNoteEvent(m, vf, t0, holdSec));
                    slotIndex++;
                }
            }
            double totalSec = slotIndex * slotSec;
            EmitEvent(new { @event = "rendering_single_pass", count = slotIndex, total_sec = Math.Round(totalSec, 1) });

            var rendered = Vst3OfflineRenderer.RenderInstrumentNotes(plugin, sr, notes, (float)totalSec, normalize: false);
            SampleFactoryKeyMap.SliceAndAnalyze(rendered, job, line =>
            {
                Console.Out.WriteLine(line);
                Console.Out.Flush();
            });
            return 0;
        }
        catch (Exception ex)
        {
            EmitEvent(new { @event = "error", message = ex.Message });
            return 1;
        }
    }
}