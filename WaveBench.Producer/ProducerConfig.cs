using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WaveBench.Producer;

public sealed record PlannerConfig
{
    [JsonPropertyName("protocol")]
    public string Protocol { get; init; } = "openai-compatible";

    [JsonPropertyName("base_url")]
    public string BaseUrl { get; init; } = "http://127.0.0.1:11434/v1";

    [JsonPropertyName("model")]
    public string Model { get; init; } = string.Empty;

    [JsonPropertyName("fallback_models")]
    public IReadOnlyList<string> FallbackModels { get; init; } = Array.Empty<string>();

    /// <summary>Name of environment variable holding the API key (never store plaintext keys in JSON).</summary>
    [JsonPropertyName("api_key_env")]
    public string? ApiKeyEnv { get; init; }

    /// <summary>Optional path to a Windows DPAPI-protected key file (CurrentUser scope).</summary>
    [JsonPropertyName("api_key_dpapi_file")]
    public string? ApiKeyDpapiFile { get; init; }

    /// <summary>Explicit opt-in required for non-loopback endpoints.</summary>
    [JsonPropertyName("allow_remote_endpoint")]
    public bool AllowRemoteEndpoint { get; init; }
}

public sealed record AudioAnalyzerSelectionConfig
{
    [JsonPropertyName("enabled")]
    public bool Enabled { get; init; }

    [JsonPropertyName("manifest_path")]
    public string? ManifestPath { get; init; }

    [JsonPropertyName("commercial_only")]
    public bool CommercialOnly { get; init; } = true;
}

public sealed record LoopPolicyConfig
{
    [JsonPropertyName("core_bars")]
    public int CoreBars { get; init; } = 8;

    [JsonPropertyName("max_iterations")]
    public int MaxIterations { get; init; } = 4;

    [JsonPropertyName("stagnation_limit")]
    public int StagnationLimit { get; init; } = 2;

    [JsonPropertyName("target_genre")]
    public string? TargetGenre { get; init; }

    [JsonPropertyName("target_bpm")]
    public double? TargetBpm { get; init; }

    [JsonPropertyName("target_key")]
    public string? TargetKey { get; init; }

    [JsonPropertyName("max_grid_drift_ms")]
    public double? MaxGridDriftMs { get; init; } = 35.0;

    [JsonPropertyName("stage2_final_audit_only")]
    public bool Stage2FinalAuditOnly { get; init; }
}

public sealed record ProducerConfig
{
    [JsonPropertyName("planner")]
    public PlannerConfig Planner { get; init; } = new();

    [JsonPropertyName("audio_analyzer")]
    public AudioAnalyzerSelectionConfig AudioAnalyzer { get; init; } = new();

    [JsonPropertyName("loop")]
    public LoopPolicyConfig Loop { get; init; } = new();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static ProducerConfig Load(string path)
    {
        var json = File.ReadAllText(path, Encoding.UTF8);
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.TryGetProperty("planner", out var plannerEl) &&
            plannerEl.ValueKind == JsonValueKind.Object &&
            plannerEl.TryGetProperty("api_key", out _))
        {
            throw new InvalidDataException("Plaintext 'planner.api_key' is disallowed. Use 'api_key_env' or 'api_key_dpapi_file'.");
        }
        return JsonSerializer.Deserialize<ProducerConfig>(json, JsonOptions)
            ?? throw new InvalidDataException($"Invalid producer config: {path}");
    }

    public void Save(string path)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(path, JsonSerializer.Serialize(this, JsonOptions), Encoding.UTF8);
    }

    public static void Validate(ProducerConfig config)
    {
        if (!string.Equals(config.Planner.Protocol, "openai-compatible", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Unsupported planner protocol '{config.Planner.Protocol}'. Use 'openai-compatible'.");

        if (string.IsNullOrWhiteSpace(config.Planner.BaseUrl) || !Uri.TryCreate(config.Planner.BaseUrl, UriKind.Absolute, out var uri))
            throw new InvalidOperationException("Valid planner.base_url is required.");

        if (!uri.IsLoopback && !config.Planner.AllowRemoteEndpoint)
            throw new InvalidOperationException("Non-loopback planner.base_url requires planner.allow_remote_endpoint=true.");

        if (string.IsNullOrWhiteSpace(config.Planner.Model))
            throw new InvalidOperationException("planner.model is required.");

        if (config.Loop.CoreBars <= 0 || config.Loop.MaxIterations <= 0 || config.Loop.StagnationLimit <= 0)
            throw new InvalidOperationException("Loop policy counts (core_bars, max_iterations, stagnation_limit) must be > 0.");
    }

    public static bool IsRemoteEndpoint(PlannerConfig planner) =>
        Uri.TryCreate(planner.BaseUrl, UriKind.Absolute, out var uri) && !uri.IsLoopback;

    public static string? ResolveApiKey(PlannerConfig planner)
    {
        if (!string.IsNullOrWhiteSpace(planner.ApiKeyEnv))
        {
            var val = Environment.GetEnvironmentVariable(planner.ApiKeyEnv.Trim());
            if (!string.IsNullOrWhiteSpace(val)) return val.Trim();
        }
        if (!string.IsNullOrWhiteSpace(planner.ApiKeyDpapiFile) && File.Exists(planner.ApiKeyDpapiFile))
        {
            var protectedBytes = File.ReadAllBytes(planner.ApiKeyDpapiFile);
            return UnprotectDpapiCurrentUser(protectedBytes).Trim();
        }
        return null;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int cbData;
        public IntPtr pbData;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptUnprotectData(
        ref DataBlob pDataIn,
        IntPtr ppszDataDescr,
        IntPtr pOptionalEntropy,
        IntPtr pvReserved,
        IntPtr pPromptStruct,
        int dwFlags,
        out DataBlob pDataOut);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr hMem);

    private static string UnprotectDpapiCurrentUser(byte[] encrypted)
    {
        var inHandle = GCHandle.Alloc(encrypted, GCHandleType.Pinned);
        DataBlob outBlob = default;
        try
        {
            var inBlob = new DataBlob { cbData = encrypted.Length, pbData = inHandle.AddrOfPinnedObject() };
            if (!CryptUnprotectData(ref inBlob, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, out outBlob))
                throw new InvalidOperationException($"DPAPI CryptUnprotectData failed (Win32 error {Marshal.GetLastWin32Error()}).");
            var clear = new byte[outBlob.cbData];
            Marshal.Copy(outBlob.pbData, clear, 0, outBlob.cbData);
            return Encoding.UTF8.GetString(clear);
        }
        finally
        {
            inHandle.Free();
            if (outBlob.pbData != IntPtr.Zero) LocalFree(outBlob.pbData);
        }
    }
}