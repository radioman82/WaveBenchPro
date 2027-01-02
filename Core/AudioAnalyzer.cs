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

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AudioModelLicenseTier
{
    Unknown,
    PermissiveOsi,
    AttributionPermissive,
    RestrictedSourceAvailable,
    WeakCopyleft,
    StrongCopyleft,
    NonCommercial,
    ProprietaryApi
}

/// <summary>Classifies declared model/sidecar licenses using conservative ordering so restrictive clauses are never masked.</summary>
public static class AudioModelLicenseClassifier
{
    public static AudioModelLicenseTier Classify(string? license)
    {
        if (string.IsNullOrWhiteSpace(license))
            return AudioModelLicenseTier.Unknown;

        var norm = license.Trim().ToLowerInvariant();
        if (norm is "unknown" or "unspecified" or "tbd" or "none")
            return AudioModelLicenseTier.Unknown;

        // 1. Non-commercial restrictions must be checked before CC-BY / MIT substrings.
        if (norm.Contains("noncommercial", StringComparison.Ordinal) ||
            norm.Contains("non-commercial", StringComparison.Ordinal) ||
            norm.Contains("oneway", StringComparison.Ordinal) ||
            norm.Contains("by-nc", StringComparison.Ordinal) ||
            norm.Contains("by nc", StringComparison.Ordinal) ||
            norm.Contains("nc-sa", StringComparison.Ordinal) ||
            norm.Contains("nc-nd", StringComparison.Ordinal))
        {
            return AudioModelLicenseTier.NonCommercial;
        }

        // 2. Source-available / non-OSI behavioral or no-derivative restrictions must precede plain MIT / CC-BY.
        if (norm.Contains("mitnc", StringComparison.Ordinal) ||
            norm.Contains("no capture", StringComparison.Ordinal) ||
            norm.Contains("no claude", StringComparison.Ordinal) ||
            norm.Contains("source-available", StringComparison.Ordinal) ||
            norm.Contains("openrail", StringComparison.Ordinal) ||
            norm.Contains("rail", StringComparison.Ordinal))
        {
            return AudioModelLicenseTier.RestrictedSourceAvailable;
        }

        // 3. Weak copyleft (LGPL / MPL) must be checked before strong copyleft (GPL).
        if (norm.Contains("lgpl", StringComparison.Ordinal) ||
            norm.Contains("mpl", StringComparison.Ordinal))
        {
            return AudioModelLicenseTier.WeakCopyleft;
        }

        // 4. Strong copyleft (AGPL / GPL).
        if (norm.Contains("agpl", StringComparison.Ordinal) ||
            norm.Contains("gpl", StringComparison.Ordinal))
        {
            return AudioModelLicenseTier.StrongCopyleft;
        }

        // 5. Creative Commons Attribution (already filtered for NC above).
        if (norm.Contains("cc-by", StringComparison.Ordinal) ||
            norm.Contains("cc by", StringComparison.Ordinal))
        {
            if (norm.Contains("-nd", StringComparison.Ordinal) || norm.Contains(" nd", StringComparison.Ordinal))
                return AudioModelLicenseTier.RestrictedSourceAvailable;
            return AudioModelLicenseTier.AttributionPermissive;
        }

        // 6. Proprietary API terms (BYOK remote endpoints).
        if (norm.Contains("proprietary", StringComparison.Ordinal) ||
            norm.Contains("commercial-api", StringComparison.Ordinal) ||
            norm.Contains("api-terms", StringComparison.Ordinal))
        {
            return AudioModelLicenseTier.ProprietaryApi;
        }

        // 7. Standard permissive OSI licenses.
        if (norm.Contains("mit", StringComparison.Ordinal) ||
            norm.Contains("apache-2.0", StringComparison.Ordinal) ||
            norm.Contains("apache 2.0", StringComparison.Ordinal) ||
            norm.Contains("bsd", StringComparison.Ordinal) ||
            norm.Contains("isc", StringComparison.Ordinal) ||
            norm.Contains("cc0", StringComparison.Ordinal) ||
            norm.Contains("unlicense", StringComparison.Ordinal))
        {
            return AudioModelLicenseTier.PermissiveOsi;
        }

        return AudioModelLicenseTier.Unknown;
    }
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
    public AudioModelLicenseTier LicenseTier => AudioModelLicenseClassifier.Classify(License);

    [JsonIgnore]
    public bool IsNonCommercial => LicenseTier == AudioModelLicenseTier.NonCommercial;

    [JsonIgnore]
    public bool IsCommerciallyCleared => LicenseTier is
        AudioModelLicenseTier.PermissiveOsi or
        AudioModelLicenseTier.AttributionPermissive or
        AudioModelLicenseTier.ProprietaryApi;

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

    public static IReadOnlyList<AudioAnalyzerManifestStatus> LoadAll(string? directoryOverride = null, bool allowTrustRemoteCode = false, bool commercialOnly = false)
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
                results.Add(Validate(manifest, allowTrustRemoteCode, commercialOnly));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                DiagnosticsLog.TraceCatch(ex, $"AudioAnalyzerManifestLoader.LoadAll:{Path.GetFileName(file)}");
            }
        }
        return results;
    }

    public static AudioAnalyzerManifestStatus Validate(AudioAnalyzerManifest manifest, bool allowTrustRemoteCode = false, bool commercialOnly = false)
    {
        var warnings = new List<string>();
        if (string.IsNullOrWhiteSpace(manifest.Id))
            return new(manifest, false, warnings, "Manifest 'id' is required.");

        if (manifest.TrustRemoteCode && !allowTrustRemoteCode)
            return new(manifest, false, warnings, "Blocked because trust_remote_code=true is disallowed by default.");

        if (!string.IsNullOrWhiteSpace(manifest.HfRepoId) && !manifest.HasPinnedRevision)
            warnings.Add($"Hugging Face revision is not pinned for '{manifest.HfRepoId}'. Pin a commit hash for reproducibility.");

        switch (manifest.LicenseTier)
        {
            case AudioModelLicenseTier.NonCommercial:
                warnings.Add($"License '{manifest.License}' is non-commercial. Do not redistribute weights with WaveBench Pro.");
                break;
            case AudioModelLicenseTier.RestrictedSourceAvailable:
                warnings.Add($"License '{manifest.License}' is restricted source-available (non-OSI). Excluded from the default WaveBench Pro stack.");
                break;
            case AudioModelLicenseTier.WeakCopyleft:
                warnings.Add($"License '{manifest.License}' is weak copyleft (LGPL/MPL). Use only as an isolated user-installed sidecar; do not link or bundle in the default MIT stack.");
                break;
            case AudioModelLicenseTier.StrongCopyleft:
                warnings.Add($"License '{manifest.License}' is strong copyleft (GPL/AGPL). Excluded from MIT commercial distribution.");
                break;
            case AudioModelLicenseTier.AttributionPermissive:
                warnings.Add($"License '{manifest.License}' permits commercial use with attribution (non-OSI data/model license).");
                break;
            case AudioModelLicenseTier.Unknown:
                warnings.Add($"License '{manifest.License}' is unknown or unverified. Treat as not cleared for redistribution.");
                break;
        }

        if (commercialOnly && !manifest.IsCommerciallyCleared)
            return new(manifest, false, warnings, $"Blocked by commercial-only license policy: license '{manifest.License}' classified as {manifest.LicenseTier}.");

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