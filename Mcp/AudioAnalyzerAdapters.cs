using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace WaveBenchPro;

/// <summary>
/// Adapter for local OpenAI-compatible audio-capable HTTP endpoints (e.g. llama-server with Gemma 4 or Qwen2.5-Omni).
/// Refuses non-loopback hosts unless manifest.AllowRemoteEndpoint is explicitly true.
/// </summary>
internal sealed class OpenAiHttpAudioAnalyzer : IAudioAnalyzer, IDisposable
{
    private readonly HttpClient _http;
    private readonly bool _ownsClient;

    public OpenAiHttpAudioAnalyzer(AudioAnalyzerManifest manifest, HttpMessageHandler? handler = null)
    {
        Manifest = manifest ?? throw new ArgumentNullException(nameof(manifest));
        Id = manifest.Id;
        _ownsClient = handler is null;
        _http = handler is null
            ? new HttpClient { Timeout = TimeSpan.FromSeconds(120) }
            : new HttpClient(handler, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(120) };
    }

    public string Id { get; }
    public AudioAnalyzerManifest Manifest { get; }

    public async Task<AudioAnalyzerResponse> AnalyzeAsync(AudioAnalyzerRequest request, CancellationToken cancellationToken = default)
    {
        var validation = AudioAnalyzerManifestLoader.Validate(Manifest);
        if (!validation.IsReady)
            return AudioAnalyzerResponse.Unavailable(Id, validation.ReadinessReason ?? "Manifest is not ready.", BuildLimitations());

        bool textOnly = Manifest.Capabilities.Contains("json_critique_only", StringComparer.OrdinalIgnoreCase) || Manifest.SampleRateHz == 0;
        byte[]? audioBytes = null;
        if (!textOnly)
        {
            if (!File.Exists(request.AudioPath))
                return AudioAnalyzerResponse.Unavailable(Id, $"Audio file not found: {request.AudioPath}", BuildLimitations());

            try
            {
                audioBytes = await File.ReadAllBytesAsync(request.AudioPath, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return AudioAnalyzerResponse.Unavailable(Id, $"Failed to read audio: {ex.Message}", BuildLimitations());
            }
        }
        else if (string.IsNullOrWhiteSpace(request.DspSummaryJson))
        {
            return AudioAnalyzerResponse.Unavailable(Id, "Text-only JSON critique mode requires 'DspSummaryJson'.", BuildLimitations());
        }

        var endpoint = Manifest.EndpointUrl!.TrimEnd('/');
        if (!endpoint.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
            endpoint += "/chat/completions";

        var prompt = AudioAnalyzerPromptBuilder.BuildGroundedPrompt(request, Manifest);
        object messageContent = textOnly
            ? prompt
            : new object[]
            {
                new { type = "text", text = prompt },
                new
                {
                    type = "input_audio",
                    input_audio = new
                    {
                        data = Convert.ToBase64String(audioBytes!),
                        format = Path.GetExtension(request.AudioPath).TrimStart('.').ToLowerInvariant() is { Length: > 0 } ext ? ext : "wav"
                    }
                }
            };
        var payload = new
        {
            model = string.IsNullOrWhiteSpace(Manifest.ModelName) ? Manifest.Id : Manifest.ModelName,
            temperature = 0.2,
            messages = new object[]
            {
                new
                {
                    role = "user",
                    content = messageContent
                }
            }
        };

        try
        {
            using var content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
            using var response = await _http.PostAsync(endpoint, content, cancellationToken).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return AudioAnalyzerResponse.Unavailable(Id, $"HTTP {(int)response.StatusCode}: {Truncate(body, 240)}", BuildLimitations());

            using var doc = JsonDocument.Parse(body);
            var text = doc.RootElement
                .GetProperty("choices")[0]
                .GetProperty("message")
                .GetProperty("content")
                .GetString() ?? string.Empty;

            return AudioAnalyzerOutputParser.Parse(Id, Manifest.ModelName ?? Manifest.HfRepoId ?? Manifest.Id, Manifest.Capabilities, text, BuildLimitations());
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException)
        {
            return AudioAnalyzerResponse.Unavailable(Id, $"Audio analyzer HTTP error: {ex.Message}", BuildLimitations());
        }
    }

    public void Dispose()
    {
        if (_ownsClient) _http.Dispose();
    }

    private IReadOnlyList<string> BuildLimitations()
    {
        var list = new List<string>(Manifest.Limitations ?? Array.Empty<string>());
        if (Manifest.Capabilities.Contains("json_critique_only", StringComparer.OrdinalIgnoreCase) || Manifest.SampleRateHz == 0)
            list.Add("Text-only grounded critique over Stage-1 JSON measurements (no raw audio waveform sent).");
        if (Manifest.MaxDurationSec is > 0)
            list.Add($"Max audio duration: {Manifest.MaxDurationSec:0.#} s.");
        if (Manifest.SampleRateHz is > 0)
            list.Add($"Internal encoder sample rate: {Manifest.SampleRateHz} Hz (does not measure true peak, stereo width, or ultrasonic air).");
        if (Manifest.LicenseTier != AudioModelLicenseTier.PermissiveOsi)
            list.Add($"License tier {Manifest.LicenseTier}: {Manifest.License}.");
        if (list.Count == 0)
            list.Add("Model judgment is heuristic and must be verified against C# DSP measurements.");
        return list.Distinct(StringComparer.Ordinal).ToList();
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max] + "...";
}

/// <summary>
/// Adapter for local CLI audio-LLM binaries (e.g. audio.cpp with Music Flamingo / Audio Flamingo 3).
/// Uses ProcessStartInfo.ArgumentList (no shell invocation).
/// </summary>
internal sealed class CliAudioAnalyzer : IAudioAnalyzer
{
    private const int DefaultTimeoutSeconds = 180;

    public CliAudioAnalyzer(AudioAnalyzerManifest manifest)
    {
        Manifest = manifest ?? throw new ArgumentNullException(nameof(manifest));
        Id = manifest.Id;
    }

    public string Id { get; }
    public AudioAnalyzerManifest Manifest { get; }

    public async Task<AudioAnalyzerResponse> AnalyzeAsync(AudioAnalyzerRequest request, CancellationToken cancellationToken = default)
    {
        var limitations = BuildLimitations();
        var validation = AudioAnalyzerManifestLoader.Validate(Manifest);
        if (!validation.IsReady)
            return AudioAnalyzerResponse.Unavailable(Id, validation.ReadinessReason ?? "CLI analyzer manifest is not ready.", limitations);

        if (!File.Exists(request.AudioPath))
            return AudioAnalyzerResponse.Unavailable(Id, $"Audio file not found: {request.AudioPath}", limitations);

        var prompt = AudioAnalyzerPromptBuilder.BuildGroundedPrompt(request, Manifest);

        var template = Manifest.ArgsTemplate is { Count: > 0 }
            ? Manifest.ArgsTemplate
            : new[] { "--model", "{model}", "--audio", "{audio}", "--prompt", "{prompt}" };

        var psi = new ProcessStartInfo(Manifest.ExecutablePath!)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        foreach (var rawArg in template)
        {
            if (rawArg.Contains("{mmproj}", StringComparison.Ordinal) && string.IsNullOrWhiteSpace(Manifest.MmprojPath))
                continue;
            var resolved = rawArg
                .Replace("{model}", Manifest.ModelPath ?? string.Empty, StringComparison.Ordinal)
                .Replace("{mmproj}", Manifest.MmprojPath ?? string.Empty, StringComparison.Ordinal)
                .Replace("{audio}", request.AudioPath, StringComparison.Ordinal)
                .Replace("{prompt}", prompt, StringComparison.Ordinal);
            psi.ArgumentList.Add(resolved);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(DefaultTimeoutSeconds));

        try
        {
            using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start CLI audio analyzer.");
            var stdoutTask = proc.StandardOutput.ReadToEndAsync(timeout.Token);
            var stderrTask = proc.StandardError.ReadToEndAsync(timeout.Token);
            await proc.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            var stdout = await stdoutTask.ConfigureAwait(false);
            var stderr = await stderrTask.ConfigureAwait(false);

            if (proc.ExitCode != 0)
                return AudioAnalyzerResponse.Unavailable(Id, $"CLI exited with code {proc.ExitCode}: {stderr.Trim()}", limitations);

            return AudioAnalyzerOutputParser.Parse(Id, Manifest.ModelName ?? Manifest.HfRepoId ?? Manifest.Id, Manifest.Capabilities, stdout, limitations);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return AudioAnalyzerResponse.Unavailable(Id, $"CLI audio analyzer timed out after {DefaultTimeoutSeconds}s.", limitations);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return AudioAnalyzerResponse.Unavailable(Id, $"CLI audio analyzer error: {ex.Message}", limitations);
        }
    }

    private IReadOnlyList<string> BuildLimitations()
    {
        var list = new List<string>(Manifest.Limitations ?? Array.Empty<string>());
        if (Manifest.SampleRateHz is > 0)
            list.Add($"Internal encoder sample rate: {Manifest.SampleRateHz} Hz (does not measure true peak, stereo width, or ultrasonic air).");
        if (Manifest.LicenseTier != AudioModelLicenseTier.PermissiveOsi)
            list.Add($"License tier {Manifest.LicenseTier} ({Manifest.License}): user-supplied weights only.");
        if (list.Count == 0)
            list.Add("CLI model output is heuristic and must be paired with C# DSP measurements.");
        return list.Distinct(StringComparer.Ordinal).ToList();
    }
}

internal static class AudioAnalyzerPromptBuilder
{
    public static string BuildGroundedPrompt(AudioAnalyzerRequest req, AudioAnalyzerManifest manifest)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Analyze this rendered audio critically and reply as JSON with fields: observations (array of {topic, text, confidence, start_sec, end_sec, suggested_action}) and limitations (array of strings).");
        sb.AppendLine("GROUNDING RULE: Treat the measured Stage-1 DSP/MIR JSON facts as authoritative ground truth. Do NOT guess, estimate, or contradict measured frequencies, pitch/cent detuning, BPM/timing drift, stereo phase, or clipping without citing the provided JSON.");
        if (!string.IsNullOrWhiteSpace(req.Mode)) sb.AppendLine($"Mode: {req.Mode}");
        if (!string.IsNullOrWhiteSpace(req.TargetGenre)) sb.AppendLine($"Target genre: {req.TargetGenre}");
        if (req.TargetBpm is > 0) sb.AppendLine($"Target BPM: {req.TargetBpm:0.##}");
        if (!string.IsNullOrWhiteSpace(req.TargetKey)) sb.AppendLine($"Target key: {req.TargetKey}");
        if (!string.IsNullOrWhiteSpace(req.ExpectedRole)) sb.AppendLine($"Expected role: {req.ExpectedRole}");
        if (!string.IsNullOrWhiteSpace(req.DspSummaryJson)) sb.AppendLine($"Measured DSP facts: {req.DspSummaryJson}");
        if (!string.IsNullOrWhiteSpace(req.Prompt)) sb.AppendLine($"Question: {req.Prompt}");
        if (manifest.SampleRateHz is > 0 and <= 16000)
            sb.AppendLine("Note: Encoder is limited to 16 kHz mono (8 kHz Nyquist). Rely strictly on measured DSP facts for clipping, stereo width, L/R sub-bass phase, and frequencies above 8 kHz.");
        return sb.ToString();
    }
}

/// <summary>Wraps the existing local CLAP JSONL sidecar worker behind <see cref="IAudioAnalyzer"/>.</summary>
internal sealed class ClapAudioAnalyzerAdapter : IAudioAnalyzer
{
    private readonly AudioCriticRunner _runner;

    public ClapAudioAnalyzerAdapter(AudioCriticRunner runner, AudioAnalyzerManifest? manifest = null)
    {
        _runner = runner ?? throw new ArgumentNullException(nameof(runner));
        Manifest = manifest ?? new AudioAnalyzerManifest
        {
            Id = "clap-local",
            DisplayName = "CLAP Zero-Shot Tagger & Embedder",
            HfRepoId = runner.ModelId,
            License = "cc0-1.0 / apache-2.0 (model dependent)",
            Runner = AudioAnalyzerRunnerKind.PythonJsonl,
            Capabilities = new[] { "tagging", "embedding" },
            Limitations = new[]
            {
                "Semantic tagging and embeddings only; does not evaluate melody, harmony, or exact mix levels."
            }
        };
        Id = Manifest.Id;
    }

    public string Id { get; }
    public AudioAnalyzerManifest Manifest { get; }

    public async Task<AudioAnalyzerResponse> AnalyzeAsync(AudioAnalyzerRequest request, CancellationToken cancellationToken = default)
    {
        var limitations = Manifest.Limitations ?? new[]
        {
            "Semantic tagging and embeddings only; does not evaluate melody, harmony, or exact mix levels."
        };
        var res = await _runner.ScoreAsync(request.AudioPath, request.RequiredTags, request.ForbiddenTags, cancellationToken).ConfigureAwait(false);
        if (!res.Available)
            return AudioAnalyzerResponse.Unavailable(Id, res.Reason ?? "CLAP worker unavailable.", limitations);

        var obs = res.TopMatches
            .Select(m => new AudioAnalyzerObservation("tag", m.Tag, Confidence: Math.Round(m.Score, 3)))
            .ToList();
        foreach (var hit in res.ForbiddenHits)
            obs.Add(new AudioAnalyzerObservation("forbidden_tag", hit, SuggestedAction: "Swap sample/preset toward target style."));

        return new AudioAnalyzerResponse(
            Available: true,
            AnalyzerId: Id,
            ModelId: res.Model,
            CapabilitiesUsed: new[] { "tagging" },
            Observations: obs,
            Limitations: limitations);
    }
}

internal static class AudioAnalyzerOutputParser
{
    public static AudioAnalyzerResponse Parse(
        string analyzerId,
        string? modelId,
        IReadOnlyList<string> capabilities,
        string rawText,
        IReadOnlyList<string> baseLimitations)
    {
        var trimmed = rawText.Trim();
        var limitations = new List<string>(baseLimitations);
        var obs = new List<AudioAnalyzerObservation>();

        // Extract JSON object if wrapped in markdown fences or prose.
        string? candidate = ExtractJsonObject(trimmed);
        if (candidate is not null)
        {
            try
            {
                using var doc = JsonDocument.Parse(candidate);
                var root = doc.RootElement;
                if (root.TryGetProperty("observations", out var obsArr) && obsArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in obsArr.EnumerateArray())
                    {
                        var topic = item.TryGetProperty("topic", out var tEl) ? tEl.GetString() ?? "note" : "note";
                        var text = item.TryGetProperty("text", out var xEl) ? xEl.GetString() ?? string.Empty : string.Empty;
                        double? conf = item.TryGetProperty("confidence", out var cEl) ? ParseConfidence(cEl) : null;
                        double? s = item.TryGetProperty("start_sec", out var sEl) && sEl.ValueKind == JsonValueKind.Number ? sEl.GetDouble() : null;
                        double? e = item.TryGetProperty("end_sec", out var eEl) && eEl.ValueKind == JsonValueKind.Number ? eEl.GetDouble() : null;
                        string? act = item.TryGetProperty("suggested_action", out var aEl) ? aEl.GetString() : null;
                        if (!string.IsNullOrWhiteSpace(text))
                            obs.Add(new AudioAnalyzerObservation(topic, text, conf, s, e, act));
                    }
                }
                if (root.TryGetProperty("limitations", out var limArr) && limArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in limArr.EnumerateArray())
                        if (item.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(item.GetString()))
                            limitations.Add(item.GetString()!.Trim());
                }
            }
            catch (JsonException)
            {
                // Fall back to wrapping raw text below.
            }
        }

        if (obs.Count == 0 && !string.IsNullOrWhiteSpace(trimmed))
        {
            obs.Add(new AudioAnalyzerObservation("raw_feedback", trimmed, Confidence: null));
            limitations.Add("Model output was unstructured text rather than schema-validated JSON.");
        }

        return new AudioAnalyzerResponse(
            Available: true,
            AnalyzerId: analyzerId,
            ModelId: modelId,
            CapabilitiesUsed: capabilities.Count > 0 ? capabilities : new[] { "audio_qa" },
            Observations: obs,
            Limitations: limitations.Distinct(StringComparer.Ordinal).ToList(),
            RawText: trimmed);
    }

    private static double? ParseConfidence(JsonElement el)
    {
        if (el.ValueKind == JsonValueKind.Number && el.TryGetDouble(out var num) && double.IsFinite(num))
            return Math.Clamp(num, 0.0, 1.0);

        if (el.ValueKind == JsonValueKind.String)
        {
            var raw = el.GetString()?.Trim().ToLowerInvariant();
            if (double.TryParse(raw, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var parsed) && double.IsFinite(parsed))
                return Math.Clamp(parsed, 0.0, 1.0);
            return raw switch
            {
                "very high" or "high" => 0.85,
                "medium" or "moderate" => 0.55,
                "low" or "very low" => 0.25,
                _ => null
            };
        }
        return null;
    }

    private static string? ExtractJsonObject(string text)
    {
        int start = text.IndexOf('{');
        int end = text.LastIndexOf('}');
        if (start < 0 || end <= start) return null;
        return text[start..(end + 1)];
    }
}