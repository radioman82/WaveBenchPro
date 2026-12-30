using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace WaveBenchPro;

public sealed class StyleBlueprint
{
    [JsonPropertyName("style_id")] public string StyleId { get; set; } = "";
    [JsonPropertyName("display_name")] public string DisplayName { get; set; } = "";
    [JsonPropertyName("default_bpm")] public double DefaultBpm { get; set; } = 120;
    [JsonPropertyName("time_signature")] public string TimeSignature { get; set; } = "4/4";
    [JsonPropertyName("arrangement_hint")] public string ArrangementHint { get; set; } = "";
    [JsonPropertyName("slots")] public List<StyleSlotBlueprint> Slots { get; set; } = new();
    [JsonPropertyName("mix_profile")] public StyleMixProfile? MixProfile { get; set; }
}

public sealed class StyleMixProfile
{
    [JsonPropertyName("target_lufs")] public double TargetLufs { get; set; } = -13.0;
    [JsonPropertyName("limiter_ceiling_db")] public double LimiterCeilingDb { get; set; } = -1.0;
    [JsonPropertyName("role_defaults")] public Dictionary<string, StyleRoleMixDefaults> RoleDefaults { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class StyleRoleMixDefaults
{
    [JsonPropertyName("gain_db")] public double? GainDb { get; set; }
    [JsonPropertyName("hpf_hz")] public double? HpfHz { get; set; }
    [JsonPropertyName("sidechain_duck_db")] public double? SidechainDuckDb { get; set; }
    [JsonPropertyName("sidechain_release_ms")] public double? SidechainReleaseMs { get; set; }
    [JsonPropertyName("delay_sync")] public string? DelaySync { get; set; }
    [JsonPropertyName("delay_mix")] public double? DelayMix { get; set; }
    [JsonPropertyName("reverb_mix")] public double? ReverbMix { get; set; }
}

public sealed class MidiTrackNoteEvent
{
    [JsonPropertyName("pitch")] public int Pitch { get; set; }
    [JsonPropertyName("start_beat")] public double StartBeat { get; set; }
    [JsonPropertyName("duration_beats")] public double DurationBeats { get; set; }
    [JsonPropertyName("velocity")] public int Velocity { get; set; } = 100;
}

public sealed class MidiTrackCcEvent
{
    [JsonPropertyName("cc")] public int Cc { get; set; }
    [JsonPropertyName("beat")] public double Beat { get; set; }
    [JsonPropertyName("value")] public int Value { get; set; }
}

public sealed class MidiTrackRenderJob
{
    [JsonPropertyName("vst3_path")] public string Vst3Path { get; set; } = "";
    [JsonPropertyName("class_id")] public string ClassId { get; set; } = "";
    [JsonPropertyName("instrument")] public string Instrument { get; set; } = "";
    [JsonPropertyName("preset_name")] public string PresetName { get; set; } = "";
    [JsonPropertyName("preset_path")] public string PresetPath { get; set; } = "";
    [JsonPropertyName("out_wav_path")] public string OutWavPath { get; set; } = "";
    [JsonPropertyName("bpm")] public double Bpm { get; set; } = 120.0;
    [JsonPropertyName("total_beats")] public double TotalBeats { get; set; } = 32.0;
    [JsonPropertyName("sample_rate")] public int SampleRate { get; set; } = 44100;
    [JsonPropertyName("buffer_size")] public int BufferSize { get; set; } = 512;
    [JsonPropertyName("loop_exact")] public bool LoopExact { get; set; } = true;
    [JsonPropertyName("tail_sec")] public double TailSec { get; set; } = 0.0;
    [JsonPropertyName("normalize_db")] public double? NormalizeDb { get; set; } = -1.0;
    [JsonPropertyName("notes")] public List<MidiTrackNoteEvent> Notes { get; set; } = new();
    [JsonPropertyName("cc_events")] public List<MidiTrackCcEvent> CcEvents { get; set; } = new();
    [JsonPropertyName("role_mix")] public StyleRoleMixDefaults? RoleMix { get; set; }
}

public sealed class StyleSlotBlueprint
{
    [JsonPropertyName("role")] public string Role { get; set; } = "";
    [JsonPropertyName("label")] public string Label { get; set; } = "";
    [JsonPropertyName("count")] public int Count { get; set; } = 1;
    [JsonPropertyName("render_profile")] public StyleRenderProfile RenderProfile { get; set; } = new();
    [JsonPropertyName("match_rules")] public StyleMatchRules MatchRules { get; set; } = new();
}

public sealed class StyleRenderProfile
{
    [JsonPropertyName("mode")] public string Mode { get; set; } = "unique_chords";
    [JsonPropertyName("base_midi")] public int BaseMidi { get; set; } = 48;
    [JsonPropertyName("octaves")] public int Octaves { get; set; } = 1;
    [JsonPropertyName("hold_sec")] public double HoldSec { get; set; } = 2.0;
    [JsonPropertyName("total_sec")] public double TotalSec { get; set; } = 3.5;
    [JsonPropertyName("chord_types")] public List<string>? ChordTypes { get; set; }
}

public sealed class StyleMatchRules
{
    [JsonPropertyName("types")] public List<string> Types { get; set; } = new();
    [JsonPropertyName("preferred_synths")] public List<string> PreferredSynths { get; set; } = new();
    [JsonPropertyName("boost_keywords")] public List<string> BoostKeywords { get; set; } = new();
    [JsonPropertyName("block_keywords")] public List<string> BlockKeywords { get; set; } = new();
}

public sealed class CatalogPresetRecord
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("instrument")] public string Instrument { get; set; } = "";
    [JsonPropertyName("preset_name")] public string PresetName { get; set; } = "";
    [JsonPropertyName("type")] public string Type { get; set; } = "";
    [JsonPropertyName("subtype")] public string Subtype { get; set; } = "";
    [JsonPropertyName("styles")] public string Styles { get; set; } = "";
    [JsonPropertyName("genres")] public string Genres { get; set; } = "";
    [JsonPropertyName("characteristics")] public string Characteristics { get; set; } = "";
    [JsonPropertyName("bank")] public string Bank { get; set; } = "";
    [JsonPropertyName("comment")] public string Comment { get; set; } = "";
    [JsonPropertyName("recommended_mode")] public string RecommendedMode { get; set; } = "unique_chords";
    [JsonPropertyName("ready_to_render")] public bool ReadyToRender { get; set; }
    [JsonPropertyName("vst3_path")] public string Vst3Path { get; set; } = "";
    [JsonPropertyName("local_preset_path")] public string LocalPresetPath { get; set; } = "";
    [JsonPropertyName("vst3_mtime")] public double Vst3Mtime { get; set; }
    [JsonPropertyName("source")] public string Source { get; set; } = "generic";
}

public sealed class StyleManifest
{
    [JsonPropertyName("style_id")] public string StyleId { get; set; } = "";
    [JsonPropertyName("display_name")] public string DisplayName { get; set; } = "";
    [JsonPropertyName("default_bpm")] public double DefaultBpm { get; set; } = 120;
    [JsonPropertyName("updated_utc")] public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
    [JsonPropertyName("slots")] public List<StyleManifestSlot> Slots { get; set; } = new();
    [JsonPropertyName("drums")] public ManifestDrumRef? Drums { get; set; }
}

public sealed class StyleManifestSlot
{
    [JsonPropertyName("role")] public string Role { get; set; } = "";
    [JsonPropertyName("label")] public string Label { get; set; } = "";
    [JsonPropertyName("disabled")] public bool Disabled { get; set; }
    [JsonPropertyName("selected")] public SlotCandidate? Selected { get; set; }
    [JsonPropertyName("pool_relative_dir")] public string? PoolRelativeDir { get; set; }
    [JsonPropertyName("mode")] public string Mode { get; set; } = "unique_chords";
    [JsonPropertyName("base_midi_override")] public int? BaseMidiOverride { get; set; }
    [JsonPropertyName("user_locked")] public bool UserLocked { get; set; }
    [JsonPropertyName("has_better_suggestion")] public bool HasBetterSuggestion { get; set; }
    [JsonPropertyName("suggested")] public SlotCandidate? Suggested { get; set; }
    [JsonPropertyName("alternatives")] public List<SlotCandidate> Alternatives { get; set; } = new();
}

public sealed class SlotCandidate
{
    [JsonPropertyName("preset_id")] public string PresetId { get; set; } = "";
    [JsonPropertyName("instrument")] public string Instrument { get; set; } = "";
    [JsonPropertyName("preset_name")] public string PresetName { get; set; } = "";
    [JsonPropertyName("type")] public string Type { get; set; } = "";
    [JsonPropertyName("subtype")] public string Subtype { get; set; } = "";
    [JsonPropertyName("bank")] public string Bank { get; set; } = "";
    [JsonPropertyName("comment")] public string Comment { get; set; } = "";
    [JsonPropertyName("recommended_mode")] public string RecommendedMode { get; set; } = "";
    [JsonPropertyName("vst3_path")] public string Vst3Path { get; set; } = "";
    [JsonPropertyName("local_preset_path")] public string LocalPresetPath { get; set; } = "";
    [JsonPropertyName("source")] public string Source { get; set; } = "generic";
    [JsonPropertyName("score")] public int Score { get; set; }
}

public sealed class PresetIndexFile
{
    [JsonPropertyName("instrument")] public string Instrument { get; set; } = "";
    [JsonPropertyName("preset_name")] public string PresetName { get; set; } = "";
    [JsonPropertyName("mode")] public string Mode { get; set; } = "";
    [JsonPropertyName("base_midi")] public int BaseMidi { get; set; }
    [JsonPropertyName("octaves")] public int Octaves { get; set; } = 1;
    [JsonPropertyName("sample_rate")] public int SampleRate { get; set; } = 44100;
    [JsonPropertyName("created_utc")] public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    [JsonPropertyName("entries")] public Dictionary<string, string> Entries { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed record CatalogScanResult(bool Changed, int TotalPresets, int ReadyPresets, string Message, double ElapsedSeconds);

public sealed record StyleRenderProgress(
    string EventType,
    string Instrument,
    string PresetName,
    string Role,
    int Completed,
    int Total,
    string Message);