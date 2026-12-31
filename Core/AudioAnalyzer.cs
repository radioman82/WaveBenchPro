using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace WaveBenchPro;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AudioAnalyzerRunnerKind
{
    Disabled,
    OpenAiHttp,
    CliProcess,
    PythonJsonl
}

public sealed record AudioAnalyzerManifest
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("display_name")]
    public string DisplayName { get; init; } = string.Empty;

    [JsonPropertyName("hf_repo_id")]
    public string? HfRepoId { get; init; }

    [JsonPropertyName("revision")]
    public string? Revision { get; init; }

    [JsonPropertyName("license")]
    public string License { get; init; } = "unknown";

    [JsonPropertyName("runner")]
    public AudioAnalyzerRunnerKind Runner { get; init; } = AudioAnalyzerRunnerKind.Disabled;

    [JsonPropertyName("capabilities")]
    public IReadOnlyList<string> Capabilities { get; init; } = Array.Empty<string>();

    [JsonPropertyName("max_duration_s")]
    public double? MaxDurationSec { get; init; }

    [JsonPropertyName("sample_rate_hz")]
    public int? SampleRateHz { get; init; }

    [JsonPropertyName("requires_mmproj")]
    public bool RequiresMmproj { get; init; }

    /// <summary>Defaults to false. Untrusted remote Python code from Hugging Face repos is blocked unless explicitly enabled.</summary>
    [JsonPropertyName("trust_remote_code")]
    public bool TrustRemoteCode { get; init; }

    [JsonPropertyName("allow_remote_endpoint")]
    public bool AllowRemoteEndpoint { get; init; }

    [JsonPropertyName("endpoint_url")]
    public string? EndpointUrl { get; init; }

    [JsonPropertyName("executable_path")]
    public string? ExecutablePath { get; init; }

    [JsonPropertyName("model_path")]
    public string? ModelPath { get; init; }

    [JsonPropertyName("mmproj_path")]
    public string? MmprojPath { get; init; }

    [JsonPropertyName("model_name")]
    public string? ModelName { get; init; }

    [JsonPropertyName("args_template")]
    public IReadOnlyList<string>? ArgsTemplate { get; init; }

    [JsonPropertyName("limitations")]
    public IReadOnlyList<string>? Limitations { get; init; }

    [JsonIgnore]
    public bool IsNonCommercial =>
        License.Contains("noncommercial", StringComparison.OrdinalIgnoreCase) ||
        License.Contains("non-commercial", StringComparison.OrdinalIgnoreCase) ||
        License.Contains("oneway", StringComparison.OrdinalIgnoreCase);

    [JsonIgnore]
    public bool HasPinnedRevision =>
        !string.IsNullOrWhiteSpace(Revision) &&
        !string.Equals(Revision.Trim(), "main", StringComparison.OrdinalIgnoreCase) &&
        !string.Equals(Revision.Trim(), "master", StringComparison.OrdinalIgnoreCase);
}

public sealed record AudioAnalyzerObservation(
    string Topic,
    string Text,
    double? Confidence = null,
    double? StartSec = null,
    double? EndSec = null,
    string? SuggestedAction = null);

public sealed record AudioAnalyzerRequest(
    string AudioPath,
    string? Prompt = null,
    string Mode = "master",
    string? TargetGenre = null,
    double? TargetBpm = null,
    string? TargetKey = null,
    string? ExpectedRole = null,
    IReadOnlyList<string>? RequiredTags = null,
    IReadOnlyList<string>? ForbiddenTags = null,
    string? DspSummaryJson = null);

public sealed record AudioAnalyzerResponse(
    bool Available,
    string AnalyzerId,
    string? ModelId,
    IReadOnlyList<string> CapabilitiesUsed,
    IReadOnlyList<AudioAnalyzerObservation> Observations,
    IReadOnlyList<string> Limitations,
    string? RawText = null,
    string? Reason = null)
{
    public static AudioAnalyzerResponse Unavailable(
        string analyzerId,
        string reason,
        IReadOnlyList<string>? limitations = null) =>
        new(
            Available: false,
            AnalyzerId: analyzerId,
            ModelId: null,
            CapabilitiesUsed: Array.Empty<string>(),
            Observations: Array.Empty<AudioAnalyzerObservation>(),
            Limitations: limitations ?? new[] { reason },
            Reason: reason);
}

public sealed record AudioAnalyzerManifestStatus(
    AudioAnalyzerManifest Manifest,
    bool IsReady,
    IReadOnlyList<string> Warnings,
    string? ReadinessReason);

public interface IAudioAnalyzer
{
    string Id { get; }
    AudioAnalyzerManifest Manifest { get; }
    Task<AudioAnalyzerResponse> AnalyzeAsync(AudioAnalyzerRequest request, CancellationToken cancellationToken = default);
}

/// <summary>Loads and validates user-provided audio analyzer manifests (never downloads weights automatically).</summary>
public static class AudioAnalyzerManifestLoader
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public static string DefaultDirectory =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WaveBenchPro",
            "audio_models");

    public static IReadOnlyList<AudioAnalyzerManifestStatus> LoadAll(string? directoryOverride = null, bool allowTrustRemoteCode = false)
    {
        var dir = string.IsNullOrWhiteSpace(directoryOverride) ? DefaultDirectory : directoryOverride;
        if (!Directory.Exists(dir)) return Array.Empty<AudioAnalyzerManifestStatus>();

        var results = new List<AudioAnalyzerManifestStatus>();
        foreach (var file in Directory.GetFiles(dir, "*.json", SearchOption.TopDirectoryOnly).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var json = File.ReadAllText(file);
                var manifest = JsonSerializer.Deserialize<AudioAnalyzerManifest>(json, JsonOptions);
                if (manifest is null) continue;
                results.Add(Validate(manifest, allowTrustRemoteCode));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                DiagnosticsLog.TraceCatch(ex, $"AudioAnalyzerManifestLoader.LoadAll:{Path.GetFileName(file)}");
            }
        }
        return results;
    }

    public static AudioAnalyzerManifestStatus Validate(AudioAnalyzerManifest manifest, bool allowTrustRemoteCode = false)
    {
        var warnings = new List<string>();
        if (string.IsNullOrWhiteSpace(manifest.Id))
            return new(manifest, false, warnings, "Manifest 'id' is required.");

        if (manifest.TrustRemoteCode && !allowTrustRemoteCode)
            return new(manifest, false, warnings, "Blocked because trust_remote_code=true is disallowed by default.");

        if (!string.IsNullOrWhiteSpace(manifest.HfRepoId) && !manifest.HasPinnedRevision)
            warnings.Add($"Hugging Face revision is not pinned for '{manifest.HfRepoId}'. Pin a commit hash for reproducibility.");

        if (manifest.IsNonCommercial)
            warnings.Add($"License '{manifest.License}' is non-commercial. Do not redistribute weights with WaveBench Pro.");

        return manifest.Runner switch
        {
            AudioAnalyzerRunnerKind.Disabled =>
                new(manifest, false, warnings, "Analyzer runner is disabled."),

            AudioAnalyzerRunnerKind.OpenAiHttp => ValidateOpenAiHttp(manifest, warnings),

            AudioAnalyzerRunnerKind.CliProcess => ValidateCliProcess(manifest, warnings),

            AudioAnalyzerRunnerKind.PythonJsonl =>
                new(manifest, true, warnings, null),

            _ => new(manifest, false, warnings, $"Unsupported runner '{manifest.Runner}'.")
        };
    }

    private static AudioAnalyzerManifestStatus ValidateOpenAiHttp(AudioAnalyzerManifest m, List<string> warnings)
    {
        if (string.IsNullOrWhiteSpace(m.EndpointUrl) || !Uri.TryCreate(m.EndpointUrl, UriKind.Absolute, out var uri))
            return new(m, false, warnings, "Valid 'endpoint_url' is required for openai-http runner.");

        if (!uri.IsLoopback && !m.AllowRemoteEndpoint)
            return new(m, false, warnings, "Non-loopback endpoint_url blocked unless allow_remote_endpoint=true is explicitly set.");

        return new(m, true, warnings, null);
    }

    private static AudioAnalyzerManifestStatus ValidateCliProcess(AudioAnalyzerManifest m, List<string> warnings)
    {
        if (string.IsNullOrWhiteSpace(m.ExecutablePath))
            return new(m, false, warnings, "'executable_path' is required for cli-process runner.");

        if (!File.Exists(m.ExecutablePath))
            return new(m, false, warnings, $"Executable not found: {m.ExecutablePath}");

        if (!string.IsNullOrWhiteSpace(m.ModelPath) && !File.Exists(m.ModelPath))
            return new(m, false, warnings, $"Model file not found: {m.ModelPath}");

        if (m.RequiresMmproj && (string.IsNullOrWhiteSpace(m.MmprojPath) || !File.Exists(m.MmprojPath)))
            return new(m, false, warnings, "This model requires an existing 'mmproj_path' file.");

        return new(m, true, warnings, null);
    }
}