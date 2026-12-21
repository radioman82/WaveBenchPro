using System;
using System.Collections.Generic;
using System.Linq;

namespace WellenEditor;

public sealed record SampleRoleSpec(
    string Bucket,
    InstrumentPattern DefaultPattern,
    IReadOnlyList<InstrumentPattern> AllowedPatterns,
    string DefaultRegister,
    IReadOnlyList<string> AllowedRegisters,
    int DefaultBars,
    bool IsLoopRole);

public sealed record ResolvedRolePlan(
    string Bucket,
    InstrumentPattern Pattern,
    string Register,
    int Bars,
    bool IsLoopRole,
    double ExpectedDurationSeconds);

/// <summary>
/// Data-driven mapping from canonical sample buckets to supported patterns, registers, and bar counts.
/// </summary>
public static class SampleRoleMatrix
{
    private static readonly Dictionary<string, SampleRoleSpec> Specs = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Bass"] = new(
            "Bass",
            InstrumentPattern.Bassline120Bpm,
            [
                InstrumentPattern.Bassline120Bpm,
                InstrumentPattern.BassSequencer1451,
                InstrumentPattern.HouseBass124Bpm,
                InstrumentPattern.AcidBass130Bpm,
                InstrumentPattern.WalkingBass110Bpm,
                InstrumentPattern.Sub808Bass,
                InstrumentPattern.NoteC2Bass,
                InstrumentPattern.NoteC3Mid
            ],
            "C2",
            ["C1", "C2", "C3"],
            2,
            IsLoopRole: true),
        ["Pad"] = new(
            "Pad",
            InstrumentPattern.ChordCMajor,
            [
                InstrumentPattern.ChordCMajor,
                InstrumentPattern.ChordAMinor,
                InstrumentPattern.ChordProgressionPop,
                InstrumentPattern.ChordProgressionRetro,
                InstrumentPattern.ChordProgressionSoul,
                InstrumentPattern.NoteC3Mid,
                InstrumentPattern.NoteC4High
            ],
            "C4",
            ["C3", "C4"],
            2,
            IsLoopRole: true),
        ["Keys"] = new(
            "Keys",
            InstrumentPattern.ChordProgressionPop,
            [
                InstrumentPattern.ChordProgressionPop,
                InstrumentPattern.ChordProgressionRetro,
                InstrumentPattern.ChordProgressionJazz,
                InstrumentPattern.ChordProgressionSoul,
                InstrumentPattern.EdmSawStabs,
                InstrumentPattern.ChordCMajor,
                InstrumentPattern.ChordAMinor,
                InstrumentPattern.NoteC3Mid
            ],
            "C4",
            ["C3", "C4"],
            2,
            IsLoopRole: true),
        ["Lead"] = new(
            "Lead",
            InstrumentPattern.LeadHookline120Bpm,
            [
                InstrumentPattern.LeadHookline120Bpm,
                InstrumentPattern.PentatonicRiff,
                InstrumentPattern.NoteC4High,
                InstrumentPattern.NoteC5Lead
            ],
            "C4",
            ["C4", "C5"],
            2,
            IsLoopRole: true),
        ["Pluck"] = new(
            "Pluck",
            InstrumentPattern.PluckMelody120Bpm,
            [
                InstrumentPattern.PluckMelody120Bpm,
                InstrumentPattern.Arpeggio120Bpm,
                InstrumentPattern.TranceArp136Bpm,
                InstrumentPattern.NoteC3Mid,
                InstrumentPattern.NoteC4High
            ],
            "C4",
            ["C3", "C4", "C5"],
            2,
            IsLoopRole: true),
        ["Drums"] = new(
            "Drums",
            InstrumentPattern.NoteC3Mid,
            [
                InstrumentPattern.NoteC3Mid,
                InstrumentPattern.DrumKick4x4,
                InstrumentPattern.DrumSnare8ths,
                InstrumentPattern.DrumHiHat16ths,
                InstrumentPattern.DrumItalo120Bpm,
                InstrumentPattern.DrumHouse124Bpm,
                InstrumentPattern.DrumTechno130Bpm,
                InstrumentPattern.DrumHipHop90Bpm
            ],
            "C3",
            ["C3"],
            1,
            IsLoopRole: false)
    };

    public static IReadOnlyCollection<string> SupportedBuckets => Specs.Keys;

    public static SampleRoleSpec GetSpec(string bucket)
    {
        if (string.IsNullOrWhiteSpace(bucket) || !Specs.TryGetValue(bucket.Trim(), out var spec))
            throw new ArgumentException($"Unbekannter Sample-Eimer: '{bucket}'. Erlaubt: {string.Join(", ", Specs.Keys)}.", nameof(bucket));
        return spec;
    }

    public static ResolvedRolePlan Resolve(
        string bucket,
        double bpm,
        InstrumentPattern? requestedPattern = null,
        string? requestedRegister = null,
        int? requestedBars = null)
    {
        var spec = GetSpec(bucket);
        var pattern = requestedPattern ?? spec.DefaultPattern;
        if (!spec.AllowedPatterns.Contains(pattern))
            throw new ArgumentException($"Pattern '{pattern}' ist für Eimer '{spec.Bucket}' nicht zulässig.");

        var register = string.IsNullOrWhiteSpace(requestedRegister) ? spec.DefaultRegister : requestedRegister.Trim().ToUpperInvariant();
        if (!spec.AllowedRegisters.Contains(register, StringComparer.OrdinalIgnoreCase))
            register = spec.DefaultRegister;

        var bars = requestedBars is > 0 ? Math.Clamp(requestedBars.Value, 1, 8) : spec.DefaultBars;
        var clampedBpm = Math.Clamp(bpm, 30, 300);
        var expectedDurationSeconds = bars * 4.0 * (60.0 / clampedBpm);

        return new ResolvedRolePlan(spec.Bucket, pattern, register, bars, spec.IsLoopRole, expectedDurationSeconds);
    }

    public static (string Bucket, InstrumentPattern? PreferredPattern) InferPresetHint(
        string? programName,
        string? vendorFolder,
        string measuredBucket)
    {
        var combined = $"{programName} {vendorFolder}".ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(combined))
            return (measuredBucket, null);

        if (ContainsAny(combined, "kick", "base drum", "bassdrum", "snare", "hihat", "hi-hat", "hi hat", "hat", "clap", "drum", "perc", "tom", "cymbal", "rim"))
            return ("Drums", InstrumentPattern.NoteC3Mid);
        if (ContainsAny(combined, "arp"))
            return ("Pluck", InstrumentPattern.Arpeggio120Bpm);
        if (ContainsAny(combined, "bass", "sub", "808"))
            return ("Bass", InstrumentPattern.Bassline120Bpm);
        if (ContainsAny(combined, "lead", "brass"))
            return ("Lead", InstrumentPattern.LeadHookline120Bpm);
        if (ContainsAny(combined, "pad", "string", "choir"))
            return ("Pad", InstrumentPattern.ChordCMajor);

        return (measuredBucket, null);
    }

    private static bool ContainsAny(string text, params string[] tokens)
    {
        foreach (var t in tokens)
            if (text.Contains(t, StringComparison.Ordinal)) return true;
        return false;
    }
}
