using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Vst3;

namespace WaveBenchPro.Mcp;

internal sealed record MidiTrackRenderResult(
    bool Success,
    int ExitCode,
    string OutWavPath,
    double DurationSec,
    double PeakDb,
    string? Error);

/// <summary>
/// Process-isolated single-pass MIDI track renderer (--vst-midi-track):
/// - 1 short-lived child process per track/VST3 (prevents 0xC0000005 multi-plugin crashes)
/// - buffer_size=512, reset=False, START_PAD=0.05s, full cc_events support
/// - exact loop_exact length: total_beats * (60 / bpm) with 15 ms end fade-out
/// - optional StyleMixDsp (HPF, beat-synced sidechain ducking, stereo delay, reverb)
/// </summary>
internal static class VstMidiTrackRunner
{
    public const double StartPadSeconds = 0.05;
    public const double FadeOutMs = 15.0;
    public const int AccessViolationExitCodeSigned = -1073741819;

    public static async Task<MidiTrackRenderResult> RenderAsync(
        MidiTrackRenderJob job,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(job);
        if (string.IsNullOrWhiteSpace(job.OutWavPath))
            throw new ArgumentException("out_wav_path fehlt.");

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(job.OutWavPath))!);
        var jobPath = Path.Combine(Path.GetTempPath(), $"wb_mt_{Guid.NewGuid():N}.json");
        var resPath = jobPath + ".result.json";

        var procPath = Environment.ProcessPath;
        var isTestHost = string.IsNullOrWhiteSpace(procPath)
            || procPath.EndsWith("testhost.exe", StringComparison.OrdinalIgnoreCase)
            || procPath.EndsWith("dotnet.exe", StringComparison.OrdinalIgnoreCase);

        try
        {
            await File.WriteAllTextAsync(jobPath, JsonSerializer.Serialize(job, SampleFactoryWorkspace.JsonOptions), cancellationToken).ConfigureAwait(false);
            if (isTestHost)
            {
                var code = ExecuteMidiTrackFile(jobPath);
                if (File.Exists(resPath))
                {
                    var parsed = JsonSerializer.Deserialize<MidiTrackRenderResult>(await File.ReadAllTextAsync(resPath, CancellationToken.None).ConfigureAwait(false), SampleFactoryWorkspace.JsonOptions);
                    if (parsed is not null) return parsed;
                }
                return new MidiTrackRenderResult(code == 0, code, job.OutWavPath, 0, -120, code == 0 ? null : "Render fehlgeschlagen.");
            }

            if (string.IsNullOrWhiteSpace(procPath) || !File.Exists(procPath))
                return new MidiTrackRenderResult(false, 1, job.OutWavPath, 0, -120, "WaveBenchPro.exe Pfad nicht gefunden.");

            double secPerBeat = 60.0 / Math.Clamp(job.Bpm > 0 ? job.Bpm : 120.0, 30.0, 300.0);
            int timeoutSec = Math.Max(120, (int)Math.Ceiling(job.TotalBeats * secPerBeat * 3.0) + 60);

            var psi = new ProcessStartInfo
            {
                FileName = procPath,
                Arguments = $"--vst-midi-track \"{jobPath}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            using var proc = Process.Start(psi) ?? throw new InvalidOperationException("MIDI-Track-Worker konnte nicht gestartet werden.");
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeSpan.FromSeconds(timeoutSec));

            var stdoutTask = proc.StandardOutput.ReadToEndAsync(cts.Token);
            var stderrTask = proc.StandardError.ReadToEndAsync(cts.Token);

            try
            {
                await proc.WaitForExitAsync(cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try { proc.Kill(entireProcessTree: true); } catch (Exception killEx) { AppDialog.TraceCatch(killEx, "VstMidiTrackRunner.RenderAsync.Kill"); }
                if (cancellationToken.IsCancellationRequested) throw;
                return new MidiTrackRenderResult(false, -1, job.OutWavPath, 0, -120, $"Zeitlimit ({timeoutSec}s) überschritten.");
            }

            try { await Task.WhenAll(stdoutTask, stderrTask).WaitAsync(TimeSpan.FromSeconds(2), CancellationToken.None).ConfigureAwait(false); } catch (Exception drainEx) { AppDialog.TraceCatch(drainEx, "VstMidiTrackRunner.RenderAsync.DrainStreams"); }

            if (proc.ExitCode == AccessViolationExitCodeSigned)
                return new MidiTrackRenderResult(false, proc.ExitCode, job.OutWavPath, 0, -120,
                    $"Plugin-Absturz im isolierten Renderer (0xC0000005) bei '{job.Instrument}'.");

            if (File.Exists(resPath))
            {
                var parsed = JsonSerializer.Deserialize<MidiTrackRenderResult>(await File.ReadAllTextAsync(resPath, CancellationToken.None).ConfigureAwait(false), SampleFactoryWorkspace.JsonOptions);
                if (parsed is not null) return parsed;
            }
            return new MidiTrackRenderResult(false, proc.ExitCode, job.OutWavPath, 0, -120, $"Worker beendet mit ExitCode {proc.ExitCode}.");
        }
        finally
        {
            if (File.Exists(jobPath)) try { File.Delete(jobPath); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            if (File.Exists(resPath)) try { File.Delete(resPath); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private static void EmitEvent(object payload)
    {
        Console.Out.WriteLine("SF_EVENT:" + JsonSerializer.Serialize(payload));
        Console.Out.Flush();
    }

    /// <summary>Child-process entry point for --vst-midi-track.</summary>
    public static int ExecuteMidiTrackFile(string jobPath)
    {
        var resPath = jobPath + ".result.json";
        MidiTrackRenderResult result;
        try
        {
            var job = JsonSerializer.Deserialize<MidiTrackRenderJob>(File.ReadAllText(jobPath), SampleFactoryWorkspace.JsonOptions)
                ?? throw new InvalidDataException("Ungültige MIDI-Track-Job-Datei.");

            int sr = job.SampleRate > 0 ? job.SampleRate : 44100;
            int bs = job.BufferSize > 0 ? job.BufferSize : 512;
            double bpm = Math.Clamp(job.Bpm > 0 ? job.Bpm : 120.0, 30.0, 300.0);
            double totalBeats = Math.Max(0.25, job.TotalBeats);
            double secPerBeat = 60.0 / bpm;
            double tailSec = job.LoopExact ? 0.0 : Math.Max(0.0, job.TailSec);
            double renderSec = totalBeats * secPerBeat + tailSec;

            EmitEvent(new { @event = "loading_plugin", instrument = job.Instrument, vst3_path = job.Vst3Path });
            var module = Vst3ModulePool.GetOrLoad(job.Vst3Path);
            var classInfo = Vst3EffectCatalog.ResolveClassInfo(module, job.ClassId);
            using var plugin = module.CreatePlugin(classInfo, sr, bs);

            if (!string.IsNullOrWhiteSpace(job.PresetPath) && File.Exists(job.PresetPath))
            {
                if (job.PresetPath.EndsWith(".vstpreset", StringComparison.OrdinalIgnoreCase))
                {
                    plugin.LoadPreset(job.PresetPath);
                }
                else
                {
                    var rawBytes = File.ReadAllBytes(job.PresetPath);
                    plugin.LoadState(Vst3MultiOutRenderer.EncodeState(rawBytes, rawBytes));
                }
                Vst3OfflineRenderer.WarmupPlugin(plugin, sr, blocks: 3);
            }

            EmitEvent(new { @event = "rendering", instrument = job.Instrument, render_sec = Math.Round(renderSec, 3) });
            var raw = RenderSinglePassWithCc(plugin, sr, bpm, renderSec, job.Notes, job.CcEvents);

            // Trim START_PAD and enforce exact loop_exact sample length.
            int trimStartFrames = (int)Math.Round(StartPadSeconds * sr);
            int targetFrames = job.LoopExact
                ? Math.Max(16, (int)Math.Round(totalBeats * secPerBeat * sr))
                : Math.Max(16, (raw.Length / 2) - trimStartFrames);

            var trimmed = new float[targetFrames * 2];
            int availFrames = Math.Max(0, (raw.Length / 2) - trimStartFrames);
            int copyFrames = Math.Min(targetFrames, availFrames);
            if (copyFrames > 0)
                Array.Copy(raw, trimStartFrames * 2, trimmed, 0, copyFrames * 2);

            // Normalize raw synth output before DSP mix stage (if peak > 1e-4).
            float rawPeak = MeasurePeak(trimmed);
            if (rawPeak > 1e-4f && job.NormalizeDb.HasValue && double.IsFinite(job.NormalizeDb.Value))
            {
                float normGain = (float)Math.Pow(10.0, job.NormalizeDb.Value / 20.0) / rawPeak;
                for (int i = 0; i < trimmed.Length; i++)
                    trimmed[i] *= normGain;
            }

            // Apply invisible style mix DSP (HPF, synced delay, reverb, beat-sidechain ducking).
            if (job.RoleMix is not null)
                StyleMixDsp.ApplyRoleMixDsp(trimmed, sr, bpm, job.RoleMix);

            // Final peak normalize (prevents clipping after delay/reverb sum) + 15 ms end fade-out.
            float postPeak = MeasurePeak(trimmed);
            if (postPeak > 1e-4f && job.NormalizeDb.HasValue && double.IsFinite(job.NormalizeDb.Value))
            {
                float gain = (float)Math.Pow(10.0, job.NormalizeDb.Value / 20.0) / postPeak;
                for (int i = 0; i < trimmed.Length; i++)
                    trimmed[i] *= gain;
                postPeak = (float)Math.Pow(10.0, job.NormalizeDb.Value / 20.0);
            }

            int fadeFrames = Math.Min((int)Math.Round(FadeOutMs * sr / 1000.0), targetFrames / 4);
            if (fadeFrames > 1)
            {
                int start = targetFrames - fadeFrames;
                for (int f = 0; f < fadeFrames; f++)
                {
                    float g = 1.0f - (f / (float)(fadeFrames - 1));
                    trimmed[(start + f) * 2] *= g;
                    trimmed[(start + f) * 2 + 1] *= g;
                }
            }

            var outFull = Path.GetFullPath(job.OutWavPath);
            Directory.CreateDirectory(Path.GetDirectoryName(outFull)!);
            var tmpWav = Path.Combine(Path.GetTempPath(), $"wb_mt_{Guid.NewGuid():N}.tmp.wav");
            try
            {
                using var outDoc = AudioDocument.FromSamples(trimmed, 2, sr, Path.GetFileName(outFull));
                outDoc.SaveAsWave(tmpWav);
                File.Move(tmpWav, outFull, overwrite: true);
            }
            finally
            {
                if (File.Exists(tmpWav)) try { File.Delete(tmpWav); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }

            double durSec = Math.Round(targetFrames / (double)sr, 4);
            double peakDb = postPeak > 1e-9f ? Math.Round(20.0 * Math.Log10(postPeak), 2) : -120.0;
            EmitEvent(new { @event = "track_done", out_wav_path = outFull, duration_sec = durSec, peak_db = peakDb });
            result = new MidiTrackRenderResult(true, 0, outFull, durSec, peakDb, null);
        }
        catch (Exception ex)
        {
            EmitEvent(new { @event = "error", message = ex.Message });
            result = new MidiTrackRenderResult(false, 1, "", 0, -120, ex.Message);
        }

        File.WriteAllText(resPath, JsonSerializer.Serialize(result, SampleFactoryWorkspace.JsonOptions));
        return result.Success ? 0 : 1;
    }

    private static float[] RenderSinglePassWithCc(
        Vst3Plugin plugin,
        int sampleRate,
        double bpm,
        double renderSeconds,
        IReadOnlyList<MidiTrackNoteEvent> notes,
        IReadOnlyList<MidiTrackCcEvent>? ccEvents)
    {
        double secPerBeat = 60.0 / bpm;
        int totalFrames = (int)Math.Round((StartPadSeconds + renderSeconds) * sampleRate);
        var buffer = new float[totalFrames * 2];

        // Event list ordered by frame; order priority: 0=note_off, 1=cc, 2=note_on.
        var events = new List<(long Frame, int Priority, int Kind, int Data1, float Data2)>();
        foreach (var n in notes)
        {
            long onFrame = (long)Math.Round((StartPadSeconds + Math.Max(0.0, n.StartBeat) * secPerBeat) * sampleRate);
            long offFrame = (long)Math.Round((StartPadSeconds + (Math.Max(0.0, n.StartBeat) + Math.Max(0.02, n.DurationBeats)) * secPerBeat) * sampleRate);
            float vel = Math.Clamp(n.Velocity / 127.0f, 0.01f, 1.0f);
            int pitch = Math.Clamp(n.Pitch, 0, 127);
            events.Add((onFrame, 2, 2, pitch, vel));
            events.Add((Math.Max(onFrame + 1, offFrame), 0, 0, pitch, 0f));
        }
        if (ccEvents is not null)
        {
            foreach (var cc in ccEvents)
            {
                long frame = (long)Math.Round((StartPadSeconds + Math.Max(0.0, cc.Beat) * secPerBeat) * sampleRate);
                float val = Math.Clamp(cc.Value / 127.0f, 0.0f, 1.0f);
                events.Add((frame, 1, 1, Math.Clamp(cc.Cc, 0, 127), val));
            }
        }
        events.Sort((a, b) => a.Frame != b.Frame ? a.Frame.CompareTo(b.Frame) : a.Priority.CompareTo(b.Priority));

        // Reset transport ONCE at the very start (NEVER between notes — reset=False!).
        Vst3OfflineRenderer.ResetPluginForRender(plugin, bpm);
        var midiInst = new Vst3MidiInstrument(plugin);
        var block = new float[512]; // 256 stereo frames (matches Arturia buffer_size=512 requirement)

        int eventIdx = 0;
        int currentFrame = 0;
        while (currentFrame < totalFrames)
        {
            while (eventIdx < events.Count && events[eventIdx].Frame <= currentFrame)
            {
                var ev = events[eventIdx++];
                if (ev.Kind == 0) plugin.SendNoteOff(ev.Data1, 0f, 0);
                else if (ev.Kind == 1 && plugin.SupportsMidiControllers) plugin.SendControlChange(ev.Data1, ev.Data2, 0);
                else if (ev.Kind == 2) plugin.SendNoteOn(ev.Data1, ev.Data2, 0);
            }

            int framesToRead = Math.Min(block.Length / 2, totalFrames - currentFrame);
            int samplesRead = midiInst.Read(block.AsSpan(0, framesToRead * 2));
            if (samplesRead <= 0) break;
            Array.Copy(block, 0, buffer, currentFrame * 2, samplesRead);
            currentFrame += samplesRead / 2;
        }
        plugin.AllNotesOff();
        return buffer;
    }

    private static float MeasurePeak(float[] buf)
    {
        float peak = 0f;
        for (int i = 0; i < buf.Length; i++)
        {
            float a = MathF.Abs(buf[i]);
            if (a > peak) peak = a;
        }
        return peak;
    }
}
