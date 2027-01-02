using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace WaveBenchPro;

/// <summary>
/// Manages an optional, warm, isolated Python CLAP sidecar process for Stage-2 semantic audio tagging.
/// Gracefully returns <see cref="ClapCritiqueResult.Unavailable"/> when the venv is not installed.
/// </summary>
internal sealed class AudioCriticRunner : IDisposable
{
    public const string DefaultModelId = "laion/clap2-medium-audioxl-s1B";
    private const int RequestTimeoutSeconds = 60;
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly string? pythonOverride;
    private readonly string? scriptOverride;
    private readonly string modelId;
    private Process? worker;
    private StreamWriter? stdin;
    private StreamReader? stdout;
    private string? activeDevice;

    internal AudioCriticRunner(string? modelId = null, string? pythonPath = null, string? scriptPath = null)
    {
        this.modelId = string.IsNullOrWhiteSpace(modelId) ? DefaultModelId : modelId;
        pythonOverride = pythonPath;
        scriptOverride = scriptPath;
    }

    public string ModelId => modelId;

    public static string DefaultVenvPython =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WaveBenchPro", "AudioCritic", ".venv", "Scripts", "python.exe");

    public static string DefaultCacheDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WaveBenchPro", "AudioCritic", "cache");

    private string? ResolvePythonPath()
    {
        if (!string.IsNullOrWhiteSpace(pythonOverride) && File.Exists(pythonOverride)) return pythonOverride;
        var env = Environment.GetEnvironmentVariable("WAVEBENCH_AUDIO_CRITIC_PYTHON");
        if (!string.IsNullOrWhiteSpace(env) && File.Exists(env)) return env;
        return File.Exists(DefaultVenvPython) ? DefaultVenvPython : null;
    }

    private string? ResolveWorkerScript()
    {
        if (!string.IsNullOrWhiteSpace(scriptOverride) && File.Exists(scriptOverride)) return scriptOverride;
        var baseDir = AppContext.BaseDirectory;
        var candidates = new[]
        {
            Path.Combine(baseDir, "tools", "audio-critic", "clap_worker.py"),
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "..", "tools", "audio-critic", "clap_worker.py")),
            Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "tools", "audio-critic", "clap_worker.py"))
        };
        foreach (var path in candidates)
            if (File.Exists(path)) return path;
        return null;
    }

    public async Task<ClapCritiqueResult> ScoreAsync(
        string audioPath,
        IReadOnlyList<string>? requiredTags,
        IReadOnlyList<string>? forbiddenTags,
        CancellationToken cancellationToken = default)
    {
        var req = requiredTags ?? Array.Empty<string>();
        var forb = forbiddenTags ?? Array.Empty<string>();
        if (req.Count == 0 && forb.Count == 0)
            return ClapCritiqueResult.Unavailable("No required_tags or forbidden_tags provided.");

        var python = ResolvePythonPath();
        if (python is null)
            return ClapCritiqueResult.Unavailable(
                "Local CLAP worker venv not installed.",
                "Run scripts/Setup-AudioCritic.ps1 to enable Stage-2 semantic tagging.");

        var script = ResolveWorkerScript();
        if (script is null)
            return ClapCritiqueResult.Unavailable("CLAP worker script (tools/audio-critic/clap_worker.py) not found.");

        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(RequestTimeoutSeconds));

            var startupError = await EnsureStartedAsync(python, script, timeout.Token).ConfigureAwait(false);
            if (startupError is not null)
                return ClapCritiqueResult.Unavailable(startupError, "Run scripts/Setup-AudioCritic.ps1 to repair the CLAP environment.");

            var payload = JsonSerializer.Serialize(new
            {
                cmd = "score",
                audio_path = audioPath,
                required_tags = req,
                forbidden_tags = forb
            });
            await stdin!.WriteLineAsync(payload.AsMemory(), timeout.Token).ConfigureAwait(false);
            await stdin.FlushAsync(timeout.Token).ConfigureAwait(false);

            var reply = await stdout!.ReadLineAsync(timeout.Token).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(reply))
            {
                KillWorker();
                return ClapCritiqueResult.Unavailable("CLAP worker exited unexpectedly.");
            }

            using var doc = JsonDocument.Parse(reply);
            var root = doc.RootElement;
            if (!root.TryGetProperty("ok", out var okEl) || !okEl.GetBoolean())
            {
                var err = root.TryGetProperty("error", out var errEl) ? errEl.GetString() : "unknown worker error";
                return ClapCritiqueResult.Unavailable($"CLAP scoring failed: {err}");
            }

            var top = new List<ClapTagMatch>();
            if (root.TryGetProperty("top_matches", out var tm) && tm.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in tm.EnumerateArray())
                {
                    var tag = item.GetProperty("tag").GetString() ?? "";
                    var score = item.GetProperty("score").GetDouble();
                    top.Add(new ClapTagMatch(tag, score));
                }
            }

            var hits = new List<string>();
            if (root.TryGetProperty("forbidden_hits", out var fh) && fh.ValueKind == JsonValueKind.Array)
                foreach (var item in fh.EnumerateArray())
                    if (item.GetString() is { } s) hits.Add(s);

            double? reqAvg = root.TryGetProperty("required_avg", out var ra) && ra.ValueKind == JsonValueKind.Number ? ra.GetDouble() : null;
            double? forbAvg = root.TryGetProperty("forbidden_avg", out var fa) && fa.ValueKind == JsonValueKind.Number ? fa.GetDouble() : null;
            var device = root.TryGetProperty("device", out var dEl) ? dEl.GetString() : activeDevice;
            return new ClapCritiqueResult(true, modelId, device, top, hits, reqAvg, forbAvg);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            KillWorker();
            return ClapCritiqueResult.Unavailable($"CLAP worker timed out after {RequestTimeoutSeconds}s.");
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"[AudioCriticRunner.ScoreAsync] {ex.GetType().Name}: {ex.Message}");
            KillWorker();
            return ClapCritiqueResult.Unavailable($"CLAP worker error: {ex.Message}");
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<(bool Available, float[]? Embedding, string? Model, string? Device, string? Reason)> EmbedAsync(
        string audioPath,
        CancellationToken cancellationToken = default)
    {
        var python = ResolvePythonPath();
        if (python is null)
            return (false, null, null, null, "Local CLAP worker venv not installed.");

        var script = ResolveWorkerScript();
        if (script is null)
            return (false, null, null, null, "CLAP worker script (tools/audio-critic/clap_worker.py) not found.");

        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(RequestTimeoutSeconds));

            var startupError = await EnsureStartedAsync(python, script, timeout.Token).ConfigureAwait(false);
            if (startupError is not null)
                return (false, null, null, null, startupError);

            var payload = JsonSerializer.Serialize(new { cmd = "embed", audio_path = audioPath });
            await stdin!.WriteLineAsync(payload.AsMemory(), timeout.Token).ConfigureAwait(false);
            await stdin.FlushAsync(timeout.Token).ConfigureAwait(false);

            var reply = await stdout!.ReadLineAsync(timeout.Token).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(reply))
            {
                KillWorker();
                return (false, null, null, null, "CLAP worker exited unexpectedly.");
            }

            using var doc = JsonDocument.Parse(reply);
            var root = doc.RootElement;
            if (!root.TryGetProperty("ok", out var okEl) || !okEl.GetBoolean())
            {
                var err = root.TryGetProperty("error", out var errEl) ? errEl.GetString() : "unknown worker error";
                return (false, null, null, null, $"CLAP embedding failed: {err}");
            }

            if (!root.TryGetProperty("embedding", out var embEl) || embEl.ValueKind != JsonValueKind.Array)
                return (false, null, null, null, "CLAP worker returned no embedding array.");

            var vec = new float[embEl.GetArrayLength()];
            int i = 0;
            foreach (var v in embEl.EnumerateArray())
                vec[i++] = v.GetSingle();

            var device = root.TryGetProperty("device", out var dEl) ? dEl.GetString() : activeDevice;
            return (true, vec, modelId, device, null);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            KillWorker();
            return (false, null, null, null, $"CLAP worker timed out after {RequestTimeoutSeconds}s.");
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"[AudioCriticRunner.EmbedAsync] {ex.GetType().Name}: {ex.Message}");
            KillWorker();
            return (false, null, null, null, $"CLAP worker error: {ex.Message}");
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<(bool Available, double? CosineSimilarity, string? Model, string? Device, string? Reason)> CompareAsync(
        string audioPath,
        string referenceAudioPath,
        CancellationToken cancellationToken = default)
    {
        var python = ResolvePythonPath();
        if (python is null)
            return (false, null, null, null, "Local CLAP worker venv not installed.");

        var script = ResolveWorkerScript();
        if (script is null)
            return (false, null, null, null, "CLAP worker script (tools/audio-critic/clap_worker.py) not found.");

        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(RequestTimeoutSeconds));

            var startupError = await EnsureStartedAsync(python, script, timeout.Token).ConfigureAwait(false);
            if (startupError is not null)
                return (false, null, null, null, startupError);

            var payload = JsonSerializer.Serialize(new
            {
                cmd = "compare",
                audio_path = audioPath,
                reference_audio_path = referenceAudioPath
            });
            await stdin!.WriteLineAsync(payload.AsMemory(), timeout.Token).ConfigureAwait(false);
            await stdin.FlushAsync(timeout.Token).ConfigureAwait(false);

            var reply = await stdout!.ReadLineAsync(timeout.Token).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(reply))
            {
                KillWorker();
                return (false, null, null, null, "CLAP worker exited unexpectedly.");
            }

            using var doc = JsonDocument.Parse(reply);
            var root = doc.RootElement;
            if (!root.TryGetProperty("ok", out var okEl) || !okEl.GetBoolean())
            {
                var err = root.TryGetProperty("error", out var errEl) ? errEl.GetString() : "unknown worker error";
                return (false, null, null, null, $"CLAP compare failed: {err}");
            }

            double? sim = root.TryGetProperty("cosine_similarity", out var sEl) && sEl.ValueKind == JsonValueKind.Number
                ? sEl.GetDouble()
                : null;
            var device = root.TryGetProperty("device", out var dEl) ? dEl.GetString() : activeDevice;
            return (true, sim, modelId, device, null);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            KillWorker();
            return (false, null, null, null, $"CLAP worker timed out after {RequestTimeoutSeconds}s.");
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"[AudioCriticRunner.CompareAsync] {ex.GetType().Name}: {ex.Message}");
            KillWorker();
            return (false, null, null, null, $"CLAP worker error: {ex.Message}");
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<string?> EnsureStartedAsync(string python, string script, CancellationToken token)
    {
        if (worker is { HasExited: false } && stdin is not null && stdout is not null)
            return null;

        KillWorker();
        var psi = new ProcessStartInfo(python)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardInputEncoding = Encoding.UTF8
        };
        psi.ArgumentList.Add(script);
        psi.ArgumentList.Add("--model");
        psi.ArgumentList.Add(modelId);

        worker = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start CLAP worker process.");
        stdin = worker.StandardInput;
        stdout = worker.StandardOutput;

        var readyLine = await stdout.ReadLineAsync(token).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(readyLine))
        {
            var err = await worker.StandardError.ReadToEndAsync(token).ConfigureAwait(false);
            KillWorker();
            return string.IsNullOrWhiteSpace(err) ? "CLAP worker terminated during startup." : err.Trim();
        }

        using var doc = JsonDocument.Parse(readyLine);
        var root = doc.RootElement;
        if (root.TryGetProperty("event", out var ev) && ev.GetString() == "ready")
        {
            activeDevice = root.TryGetProperty("device", out var dEl) ? dEl.GetString() : null;
            return null;
        }

        var startupError = root.TryGetProperty("error", out var errEl) ? errEl.GetString() : "CLAP worker failed to initialize.";
        KillWorker();
        return startupError;
    }

    private void KillWorker()
    {
        try
        {
            if (worker is { HasExited: false })
                worker.Kill(entireProcessTree: true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            Trace.TraceWarning($"[AudioCriticRunner.KillWorker] {ex.Message}");
        }
        finally
        {
            stdin?.Dispose();
            stdout?.Dispose();
            worker?.Dispose();
            stdin = null;
            stdout = null;
            worker = null;
        }
    }

    public void Dispose()
    {
        KillWorker();
        gate.Dispose();
    }
}