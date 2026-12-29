using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;

namespace WaveBenchPro;

/// <summary>
/// Vendor-neutral intermediate job schema (JSONL v1) separating format-specific scanner adapters
/// (e.g. vendor databases, multi-sound plugins, generic .vstpreset) from the vendor-blind renderer orchestrator.
/// </summary>
public sealed class NeutralDrumPresetJob
{
    [JsonPropertyName("schema_version")] public int SchemaVersion { get; set; } = 1;
    [JsonPropertyName("plugin_id")] public string PluginId { get; set; } = "";
    [JsonPropertyName("vendor")] public string Vendor { get; set; } = "";
    [JsonPropertyName("plugin_name")] public string PluginName { get; set; } = "";
    [JsonPropertyName("vst3_path")] public string Vst3Path { get; set; } = "";
    [JsonPropertyName("class_id")] public string ClassId { get; set; } = "";
    [JsonPropertyName("preset_name")] public string PresetName { get; set; } = "";
    [JsonPropertyName("preset_ref_type")] public string PresetRefType { get; set; } = "file"; // file | program_index | vstpreset
    [JsonPropertyName("preset_ref")] public string PresetRef { get; set; } = "";
    [JsonPropertyName("strategy")] public string Strategy { get; set; } = "manual_review"; // single_one_shot | key_scan_kit | loop_tempo_sync | manual_review | skip
    [JsonPropertyName("trigger_note")] public int TriggerNote { get; set; } = 60; // Default C3
    [JsonPropertyName("midi_start")] public int MidiStart { get; set; } = 24; // C1
    [JsonPropertyName("midi_end")] public int MidiEnd { get; set; } = 96; // C7
    [JsonPropertyName("exclude_above_midi")] public int? ExcludeAboveMidi { get; set; }
    [JsonPropertyName("slot_sec")] public double SlotSec { get; set; } = 2.5;
    [JsonPropertyName("suggested_category")] public string SuggestedCategory { get; set; } = "perc";
    [JsonPropertyName("batch_group")] public string BatchGroup { get; set; } = "other";
    [JsonPropertyName("tags")] public List<string> Tags { get; set; } = new();
    [JsonPropertyName("notes")] public string Notes { get; set; } = "";
    [JsonPropertyName("config_hash")] public string ConfigHash { get; set; } = "";

    public string ComputeConfigHash(int sampleRate, double maxDurationSec)
    {
        var raw = $"{PluginId}|{PresetRefType}|{PresetRef}|{Strategy}|{TriggerNote}|{MidiStart}|{MidiEnd}|{ExcludeAboveMidi}|{sampleRate}|{maxDurationSec:0.##}";
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(raw));
        return Convert.ToHexString(bytes)[..16].ToLowerInvariant();
    }
}

public sealed class DrumExtractionManifest
{
    [JsonPropertyName("schema_version")] public int SchemaVersion { get; set; } = 1;
    [JsonPropertyName("updated_utc")] public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
    [JsonPropertyName("entries")] public Dictionary<string, DrumExtractionManifestEntry> Entries { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class DrumExtractionManifestEntry
{
    [JsonPropertyName("sample_id")] public string SampleId { get; set; } = "";
    [JsonPropertyName("plugin_id")] public string PluginId { get; set; } = "";
    [JsonPropertyName("plugin_name")] public string PluginName { get; set; } = "";
    [JsonPropertyName("preset_name")] public string PresetName { get; set; } = "";
    [JsonPropertyName("strategy")] public string Strategy { get; set; } = "";
    [JsonPropertyName("category")] public string Category { get; set; } = "";
    [JsonPropertyName("relative_path")] public string RelativePath { get; set; } = "";
    [JsonPropertyName("config_hash")] public string ConfigHash { get; set; } = "";
    [JsonPropertyName("status")] public string Status { get; set; } = "ok"; // ok | missing | failed | quarantined
    [JsonPropertyName("available")] public bool Available { get; set; } = true;
    [JsonPropertyName("duration_ms")] public int DurationMs { get; set; }
    [JsonPropertyName("peak_db")] public double PeakDb { get; set; }
    [JsonPropertyName("tags")] public List<string> Tags { get; set; } = new();
    [JsonPropertyName("error")] public string? Error { get; set; }
    [JsonPropertyName("updated_utc")] public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
}

public sealed class DrumQuarantineFile
{
    [JsonPropertyName("entries")] public Dictionary<string, DrumQuarantineEntry> Entries { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class DrumQuarantineEntry
{
    [JsonPropertyName("plugin_id")] public string PluginId { get; set; } = "";
    [JsonPropertyName("preset_ref")] public string PresetRef { get; set; } = "";
    [JsonPropertyName("reason")] public string Reason { get; set; } = "";
    [JsonPropertyName("timestamp_utc")] public DateTime TimestampUtc { get; set; } = DateTime.UtcNow;
}

public sealed record DrumExtractionSummary(
    int TotalJobs,
    int Ok,
    int SkippedIdempotent,
    int SkippedStrategy,
    int Missing,
    int Failed,
    int Quarantined,
    string ManifestPath,
    string LogPath);