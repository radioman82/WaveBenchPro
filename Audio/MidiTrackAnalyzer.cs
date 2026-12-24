using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WaveBenchPro;

public sealed record MidiBeatNote(int Pitch, double StartBeat, double DurationBeats);

public sealed record MidiAnalyzedNote(
    [property: JsonPropertyName("beat")] double Beat,
    [property: JsonPropertyName("note")] string Note,
    [property: JsonPropertyName("midi")] int Midi,
    [property: JsonPropertyName("len")] double Len,
    [property: JsonPropertyName("stress")] string Stress);

public sealed record MidiChordCandidate(
    [property: JsonPropertyName("chord")] string Chord,
    [property: JsonPropertyName("score")] double Score);

public sealed record MidiAnalyzedBar(
    [property: JsonPropertyName("bar")] int Bar,
    [property: JsonPropertyName("syllable_count")] int SyllableCount,
    [property: JsonPropertyName("ends_with_pause")] bool EndsWithPause,
    [property: JsonPropertyName("pitch_classes")] IReadOnlyList<string> PitchClasses,
    [property: JsonPropertyName("chord_candidates")] IReadOnlyList<MidiChordCandidate> ChordCandidates,
    [property: JsonPropertyName("notes")] IReadOnlyList<MidiAnalyzedNote> Notes);

public sealed record MidiTrackAnalysisResult(
    [property: JsonPropertyName("track_name")] string TrackName,
    [property: JsonPropertyName("bpm")] double Bpm,
    [property: JsonPropertyName("time_signature")] string TimeSignature,
    [property: JsonPropertyName("total_bars")] int TotalBars,
    [property: JsonPropertyName("bars")] IReadOnlyList<MidiAnalyzedBar> Bars);

/// <summary>
/// Pure, UI- and hardware-independent analyzer for MIDI melody tracks.
/// Quantizes notes, groups them into 4/4 bars, and computes lyricist/composer metadata.
/// </summary>
public static class MidiTrackAnalyzer
{
    private static readonly string[] PitchClassNames =
        ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];

    private sealed record ChordTemplate(string Name, int Root, int[] PitchClasses);

    private static readonly ChordTemplate[] SchlagerChords =
    [
        new("C", 0, [0, 4, 7]),
        new("Dm", 2, [2, 5, 9]),
        new("Em", 4, [4, 7, 11]),
        new("F", 5, [5, 9, 0]),
        new("G", 7, [7, 11, 2]),
        new("Am", 9, [9, 0, 4])
    ];

    public static string MidiToNoteName(int midi)
    {
        var clamped = Math.Clamp(midi, 0, 127);
        var octave = (clamped / 12) - 1;
        return $"{PitchClassNames[clamped % 12]}{octave}";
    }

    public static string MidiToPitchClass(int midi)
    {
        var clamped = Math.Clamp(midi, 0, 127);
        return PitchClassNames[clamped % 12];
    }

    public static IReadOnlyList<MidiBeatNote> ParseTrackNotes(string? customNotes, double bpm)
    {
        if (string.IsNullOrWhiteSpace(customNotes))
            return Array.Empty<MidiBeatNote>();

        var effectiveBpm = bpm > 0 && double.IsFinite(bpm) ? bpm : 120.0;
        var beatSeconds = 60.0 / effectiveBpm;
        var trimmed = customNotes.Trim();

        if (trimmed.StartsWith('['))
        {
            try
            {
                using var doc = JsonDocument.Parse(trimmed);
                if (doc.RootElement.ValueKind == JsonValueKind.Array)
                {
                    var list = new List<MidiBeatNote>();
                    foreach (var el in doc.RootElement.EnumerateArray())
                    {
                        int pitch = el.TryGetProperty("pitch", out var p1) ? p1.GetInt32()
                            : (el.TryGetProperty("Pitch", out var p2) ? p2.GetInt32() : 60);

                        double startBeat;
                        if (el.TryGetProperty("start_beat", out var sb))
                            startBeat = sb.GetDouble();
                        else if (el.TryGetProperty("StartBeat", out var sb2))
                            startBeat = sb2.GetDouble();
                        else if (el.TryGetProperty("startSeconds", out var ss1))
                            startBeat = ss1.GetDouble() / beatSeconds;
                        else if (el.TryGetProperty("StartSeconds", out var ss2))
                            startBeat = ss2.GetDouble() / beatSeconds;
                        else
                            startBeat = 0.0;

                        double durBeats;
                        if (el.TryGetProperty("duration_beats", out var db))
                            durBeats = db.GetDouble();
                        else if (el.TryGetProperty("DurationBeats", out var db2))
                            durBeats = db2.GetDouble();
                        else if (el.TryGetProperty("durationSeconds", out var ds1))
                            durBeats = ds1.GetDouble() / beatSeconds;
                        else if (el.TryGetProperty("DurationSeconds", out var ds2))
                            durBeats = ds2.GetDouble() / beatSeconds;
                        else
                            durBeats = 1.0;

                        list.Add(new MidiBeatNote(
                            Math.Clamp(pitch, 0, 127),
                            Math.Max(0.0, startBeat),
                            Math.Max(0.0, durBeats)));
                    }
                    return list;
                }
            }
            catch (JsonException)
            {
                // Fall back to text parser below
            }
        }

        var parsed = Vst3OfflineRenderer.ParseCustomNotes(trimmed, effectiveBpm, out _);
        return parsed
            .Select(n => new MidiBeatNote(n.Pitch, n.StartSeconds / beatSeconds, n.DurationSeconds / beatSeconds))
            .ToList();
    }

    public static MidiTrackAnalysisResult Analyze(
        string trackName,
        double bpm,
        IReadOnlyList<MidiBeatNote> notes,
        int? startBar = null,
        int? endBar = null,
        double quantizeBeats = 0.25)
    {
        var effectiveBpm = bpm > 0 && double.IsFinite(bpm) ? Math.Round(bpm, 2) : 120.0;
        if (notes is null || notes.Count == 0)
        {
            return new MidiTrackAnalysisResult(trackName, effectiveBpm, "4/4", 0, Array.Empty<MidiAnalyzedBar>());
        }

        bool doSnap = quantizeBeats > 0 && double.IsFinite(quantizeBeats);
        double minLen = doSnap ? quantizeBeats : 0.25;

        var grouped = new SortedDictionary<int, List<(int Pitch, double BeatInBar, double Duration)>>();

        foreach (var note in notes)
        {
            var pitch = Math.Clamp(note.Pitch, 0, 127);
            var rawStart = Math.Max(0.0, note.StartBeat);
            var rawDur = Math.Max(0.0, note.DurationBeats);

            double snappedStart = doSnap
                ? Math.Max(0.0, Math.Round(rawStart / quantizeBeats, MidpointRounding.AwayFromZero) * quantizeBeats)
                : rawStart;
            double snappedDur = doSnap
                ? Math.Max(minLen, Math.Round(rawDur / quantizeBeats, MidpointRounding.AwayFromZero) * quantizeBeats)
                : Math.Max(minLen, rawDur);

            snappedStart = Math.Round(snappedStart, 4);
            snappedDur = Math.Round(snappedDur, 4);

            int bar = (int)Math.Floor(snappedStart / 4.0) + 1;
            if (startBar.HasValue && bar < startBar.Value) continue;
            if (endBar.HasValue && bar > endBar.Value) continue;

            double beatInBar = Math.Round((snappedStart % 4.0) + 1.0, 4);

            if (!grouped.TryGetValue(bar, out var barNotes))
            {
                barNotes = new List<(int, double, double)>();
                grouped[bar] = barNotes;
            }
            barNotes.Add((pitch, beatInBar, snappedDur));
        }

        var analyzedBars = new List<MidiAnalyzedBar>(grouped.Count);
        foreach (var (barNumber, rawBarNotes) in grouped)
        {
            var ordered = rawBarNotes
                .OrderBy(n => n.BeatInBar)
                .ThenBy(n => n.Pitch)
                .ToList();

            var analyzedNotes = ordered
                .Select(n => new MidiAnalyzedNote(
                    Beat: n.BeatInBar,
                    Note: MidiToNoteName(n.Pitch),
                    Midi: n.Pitch,
                    Len: n.Duration,
                    Stress: IsStrongStress(n.BeatInBar, n.Duration) ? "strong" : "weak"))
                .ToList();

            var pitchClasses = ordered
                .Select((n, idx) => (Pc: MidiToPitchClass(n.Pitch), Index: idx))
                .GroupBy(x => x.Pc, StringComparer.Ordinal)
                .OrderByDescending(g => g.Count())
                .ThenBy(g => g.Min(x => x.Index))
                .Select(g => g.Key)
                .ToList();

            double maxEndBeat = ordered.Max(n => n.BeatInBar + n.Duration);
            bool endsWithPause = maxEndBeat <= 4.25 + 1e-6;

            var chordCandidates = ComputeChordCandidates(ordered);

            analyzedBars.Add(new MidiAnalyzedBar(
                Bar: barNumber,
                SyllableCount: analyzedNotes.Count,
                EndsWithPause: endsWithPause,
                PitchClasses: pitchClasses,
                ChordCandidates: chordCandidates,
                Notes: analyzedNotes));
        }

        return new MidiTrackAnalysisResult(
            TrackName: trackName,
            Bpm: effectiveBpm,
            TimeSignature: "4/4",
            TotalBars: analyzedBars.Count,
            Bars: analyzedBars);
    }

    private static bool IsStrongBeat(double beatInBar) =>
        Math.Abs(beatInBar - 1.0) < 0.05 || Math.Abs(beatInBar - 3.0) < 0.05;

    private static bool IsStrongStress(double beatInBar, double durationBeats) =>
        IsStrongBeat(beatInBar) || durationBeats >= 1.0;

    private static IReadOnlyList<MidiChordCandidate> ComputeChordCandidates(
        IReadOnlyList<(int Pitch, double BeatInBar, double Duration)> notes)
    {
        if (notes.Count == 0)
            return Array.Empty<MidiChordCandidate>();

        double totalWeight = 0.0;
        var weightedNotes = new List<(int Pc, double Weight)>(notes.Count);
        var presentPcs = new HashSet<int>();

        foreach (var n in notes)
        {
            int pc = ((n.Pitch % 12) + 12) % 12;
            double beatBoost = IsStrongBeat(n.BeatInBar) ? 1.5 : 1.0;
            double weight = Math.Max(0.25, n.Duration) * beatBoost;
            totalWeight += weight;
            weightedNotes.Add((pc, weight));
            presentPcs.Add(pc);
        }

        if (totalWeight <= 0.0)
            return Array.Empty<MidiChordCandidate>();

        var candidates = new List<MidiChordCandidate>();
        foreach (var chord in SchlagerChords)
        {
            double matchWeight = 0.0;
            foreach (var wn in weightedNotes)
            {
                if (Array.IndexOf(chord.PitchClasses, wn.Pc) >= 0)
                    matchWeight += wn.Weight;
            }

            double rootBonus = presentPcs.Contains(chord.Root) ? 0.05 : 0.0;
            double score = Math.Round(Math.Min(1.0, (matchWeight / totalWeight) + rootBonus), 2);
            if (score >= 0.45)
                candidates.Add(new MidiChordCandidate(chord.Name, score));
        }

        return candidates
            .OrderByDescending(c => c.Score)
            .Take(3)
            .ToList();
    }
}
