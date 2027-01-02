using System;
using System.Collections.Generic;
using System.Linq;

namespace WaveBenchPro;

public sealed record SmfNote(
    int Pitch,
    int Velocity,
    long StartTick,
    long DurationTicks);

public sealed record SmfTrackData(
    string Name,
    int Channel,
    int Program,
    IReadOnlyList<SmfNote> Notes);

public sealed record ExpandedArrangement(
    string Title,
    double Bpm,
    int BeatsPerBar,
    int BeatUnit,
    int Ppqn,
    string Style,
    IReadOnlyList<SmfTrackData> Tracks);

public sealed record ExpanderDrumMap(
    int Kick = 36,
    int Snare = 38,
    int Clap = 39,
    int ClosedHat = 42,
    int OpenHat = 46,
    int Crash = 49);

/// <summary>
/// Deterministic 5-track arrangement expander (Drums, Bass, Chords, Pad, Lead)
/// for WaveBenchPro template projects. Zero external dependencies, zero AI, 100% reproducible.
/// </summary>
public static class ArrangementExpander
{
    public const string StyleSchlagerUptempo = "schlager_uptempo";
    public const string StyleEurodance90s = "eurodance_90s";

    public static ExpandedArrangement Expand(
        AbcSong song,
        string? style = StyleSchlagerUptempo,
        ExpanderDrumMap? drumMap = null)
    {
        ArgumentNullException.ThrowIfNull(song);
        var normalizedStyle = NormalizeStyle(style);
        var drums = drumMap ?? new ExpanderDrumMap();
        var isEurodance = normalizedStyle == StyleEurodance90s;

        long ppq = song.Ppqn;
        long q = ppq;       // quarter = 480
        long e = ppq / 2;   // eighth  = 240
        long s = ppq / 4;   // sixteenth = 120

        var drumNotes = new List<SmfNote>();
        var bassNotes = new List<SmfNote>();
        var chordNotes = new List<SmfNote>();
        var padNotes = new List<SmfNote>();

        int[]? prevChordVoicing = null;
        int[]? prevPadVoicing = null;

        for (int b = 0; b < song.Bars.Count; b++)
        {
            var bar = song.Bars[b];
            var nextBar = (b + 1 < song.Bars.Count) ? song.Bars[b + 1] : null;
            var sec = bar.Section;
            bool isLastBarOfSection = bar.SectionBarIndex == bar.SectionTotalBars - 1;
            bool isFirstBarOfSection = bar.SectionBarIndex == 0;
            bool isPreChorus = sec is AbcSectionKind.PreChorus1 or AbcSectionKind.PreChorus2;
            bool isChorus = sec is AbcSectionKind.Chorus1 or AbcSectionKind.Chorus2 or AbcSectionKind.ChorusMod or AbcSectionKind.Chorus;
            bool isBridge = sec == AbcSectionKind.Bridge;
            bool isOutro = sec == AbcSectionKind.Outro;
            bool isOutroFinalBar = isOutro && isLastBarOfSection;
            bool isBridgeBuildBar = isBridge && bar.SectionBarIndex >= Math.Max(0, bar.SectionTotalBars - 2);
            bool isBridgeQuietBar = isBridge && !isBridgeBuildBar;

            long t0 = bar.StartTick;

            // ==================================================================
            // 1. DRUMS (Channel 9 / MIDI Ch 10)
            // ==================================================================
            if (isOutroFinalBar)
            {
                drumNotes.Add(new SmfNote(drums.Crash, 108, t0, q * 2));
                drumNotes.Add(new SmfNote(drums.Kick, 106, t0, e));
            }
            else if (isPreChorus && isLastBarOfSection)
            {
                // Pre-Chorus last bar: Snare-roll buildup (eighths -> sixteenths with crescendo) + 1-beat hole on beat 4
                drumNotes.Add(new SmfNote(drums.Kick, 102, t0, e));
                drumNotes.Add(new SmfNote(drums.Kick, 98, t0 + q, e));
                drumNotes.Add(new SmfNote(drums.Kick, 104, t0 + 2 * q, e));

                // Beats 1-2: eighths
                drumNotes.Add(new SmfNote(drums.Snare, 72, t0, e / 2));
                drumNotes.Add(new SmfNote(drums.Snare, 78, t0 + e, e / 2));
                drumNotes.Add(new SmfNote(drums.Snare, 84, t0 + q, e / 2));
                drumNotes.Add(new SmfNote(drums.Snare, 90, t0 + q + e, e / 2));
                // Beat 3: sixteenths crescendo
                drumNotes.Add(new SmfNote(drums.Snare, 96, t0 + 2 * q, s / 2));
                drumNotes.Add(new SmfNote(drums.Snare, 102, t0 + 2 * q + s, s / 2));
                drumNotes.Add(new SmfNote(drums.Snare, 108, t0 + 2 * q + 2 * s, s / 2));
                drumNotes.Add(new SmfNote(drums.Snare, 114, t0 + 2 * q + 3 * s, s / 2));
                // Beat 4: intentional 1-beat dropout (hole) right before Chorus!
            }
            else if (isBridgeBuildBar)
            {
                // Bridge last 2 bars: Snare-roll crescendo towards CHORUS_MOD
                bool isFinalBridgeBar = isLastBarOfSection;
                if (!isFinalBridgeBar)
                {
                    // Bar N-1: rising quarter/eighth snare + gentle kick
                    int[] vels = [62, 68, 74, 80, 84, 88, 92, 96];
                    for (int i = 0; i < 8; i++)
                        drumNotes.Add(new SmfNote(drums.Snare, vels[i], t0 + i * e, s));
                    drumNotes.Add(new SmfNote(drums.Kick, 90, t0, e));
                    drumNotes.Add(new SmfNote(drums.Kick, 94, t0 + 2 * q, e));
                }
                else
                {
                    // Bar N: sixteenths crescendo on beats 1-3, 1-beat breath before CHORUS_MOD
                    for (int i = 0; i < 12; i++)
                    {
                        int vel = Math.Clamp(82 + i * 3, 70, 118);
                        drumNotes.Add(new SmfNote(drums.Snare, vel, t0 + i * s, s / 2));
                    }
                    drumNotes.Add(new SmfNote(drums.Clap, 112, t0 + 2 * q + 2 * s, s));
                }
            }
            else if (!isBridgeQuietBar)
            {
                // Crash on bar 1 of INTRO, CHORUS1/2/MOD, POSTCHORUS1
                if (isFirstBarOfSection && (sec is AbcSectionKind.Intro or AbcSectionKind.PostChorus1 || isChorus))
                    drumNotes.Add(new SmfNote(drums.Crash, isChorus ? 108 : 96, t0, q * 2));

                // 4-on-the-floor Kick with subtle musical velocity accents
                int kickBase = isChorus || sec is AbcSectionKind.PostChorus1 or AbcSectionKind.Outro
                    ? (isEurodance ? 112 : 106)
                    : (sec == AbcSectionKind.Verse1 ? 92 : 98);
                int[] kickAccents = [4, -4, 0, -2];
                for (int beat = 0; beat < song.BeatsPerBar; beat++)
                    drumNotes.Add(new SmfNote(drums.Kick, Math.Clamp(kickBase + kickAccents[beat % 4], 60, 122), t0 + beat * q, e));

                if (sec == AbcSectionKind.Intro)
                {
                    // Subtle offbeat hats
                    for (int beat = 0; beat < song.BeatsPerBar; beat++)
                        drumNotes.Add(new SmfNote(drums.ClosedHat, beat % 2 == 0 ? 68 : 62, t0 + beat * q + e, s));
                }
                else if (sec == AbcSectionKind.Verse2)
                {
                    // Verse 2: Closed + Open Hi-Hat groove + light clap on 2 & 4
                    for (int beat = 0; beat < song.BeatsPerBar; beat++)
                    {
                        drumNotes.Add(new SmfNote(drums.ClosedHat, 66, t0 + beat * q, s));
                        bool open = (beat == 1 || beat == 3);
                        drumNotes.Add(new SmfNote(open ? drums.OpenHat : drums.ClosedHat, open ? 76 : 70, t0 + beat * q + e, open ? e - 20 : s));
                    }
                    drumNotes.Add(new SmfNote(drums.Clap, 78, t0 + q, e));
                    drumNotes.Add(new SmfNote(drums.Clap, 82, t0 + 3 * q, e));
                }
                else if (isPreChorus)
                {
                    // Rising drive
                    for (int beat = 0; beat < song.BeatsPerBar; beat++)
                    {
                        drumNotes.Add(new SmfNote(drums.ClosedHat, 72, t0 + beat * q, s));
                        drumNotes.Add(new SmfNote(drums.OpenHat, 82, t0 + beat * q + e, e - 20));
                    }
                    drumNotes.Add(new SmfNote(drums.Snare, 88, t0 + q, e));
                    drumNotes.Add(new SmfNote(drums.Clap, 84, t0 + q, e));
                    drumNotes.Add(new SmfNote(drums.Snare, 92, t0 + 3 * q, e));
                    drumNotes.Add(new SmfNote(drums.Clap, 88, t0 + 3 * q, e));
                }
                else if (isChorus || sec is AbcSectionKind.PostChorus1 or AbcSectionKind.Outro)
                {
                    // Full Discofox / 90s Eurodance groove
                    int snareVel = isEurodance ? 106 : 100;
                    int clapVel = isEurodance ? 102 : 92;
                    int openHatVel = isEurodance ? 90 : 84;

                    for (int beat = 0; beat < song.BeatsPerBar; beat++)
                    {
                        drumNotes.Add(new SmfNote(drums.ClosedHat, 64, t0 + beat * q, s));
                        drumNotes.Add(new SmfNote(drums.OpenHat, beat % 2 == 0 ? openHatVel : openHatVel - 5, t0 + beat * q + e, e - 20));
                    }
                    drumNotes.Add(new SmfNote(drums.Snare, snareVel, t0 + q, e));
                    drumNotes.Add(new SmfNote(drums.Clap, clapVel, t0 + q, e));
                    drumNotes.Add(new SmfNote(drums.Snare, snareVel + 4, t0 + 3 * q, e));
                    drumNotes.Add(new SmfNote(drums.Clap, clapVel + 4, t0 + 3 * q, e));

                    // Small turnaround fill on every 8th bar inside Chorus
                    if ((bar.SectionBarIndex + 1) % 8 == 0 && !isLastBarOfSection)
                    {
                        drumNotes.Add(new SmfNote(drums.Snare, 86, t0 + 3 * q + e, s));
                        drumNotes.Add(new SmfNote(drums.Snare, 96, t0 + 3 * q + e + s, s));
                    }
                }
            }

            // ==================================================================
            // 2. BASS (Channel 0 / MIDI Ch 1, strictly monophonic, Octave 2 = MIDI 36..47)
            // ==================================================================
            if (!isBridgeQuietBar)
            {
                for (int cIdx = 0; cIdx < bar.Chords.Count; cIdx++)
                {
                    var ce = bar.Chords[cIdx];
                    int bassMidi = 36 + ce.Chord.BassPitchClass; // C2..B2
                    var nextChord = (cIdx + 1 < bar.Chords.Count)
                        ? bar.Chords[cIdx + 1].Chord
                        : nextBar?.Chords.FirstOrDefault()?.Chord;

                    if (isOutroFinalBar)
                    {
                        bassNotes.Add(new SmfNote(bassMidi, 96, ce.StartTick, Math.Max(q, ce.DurationTicks - 40)));
                        continue;
                    }

                    // Respect 1-beat hole on beat 4 of PreChorus last bar and Bridge final bar
                    long activeEnd = ((isPreChorus || isBridgeBuildBar) && isLastBarOfSection)
                        ? Math.Min(ce.StartTick + ce.DurationTicks, t0 + 3 * q)
                        : ce.StartTick + ce.DurationTicks;

                    if (isChorus || sec is AbcSectionKind.PostChorus1 or AbcSectionKind.Outro || isPreChorus)
                    {
                        int baseVel = isChorus ? (isEurodance ? 104 : 98) : 90;
                        // Driving offbeat bass (on every "and"), plus passing approach note on 4-and before chord change
                        for (long pos = ce.StartTick; pos < activeEnd; pos += q)
                        {
                            long offbeat = pos + e;
                            if (offbeat >= activeEnd) break;

                            bool isLastOffbeatBeforeChange = (offbeat + e >= activeEnd)
                                && nextChord is not null
                                && nextChord.BassPitchClass != ce.Chord.BassPitchClass
                                && !((isPreChorus || isBridgeBuildBar) && isLastBarOfSection);

                            if (isEurodance)
                            {
                                // Eurodance octave pulse: low on beat (short muted), high octave on offbeat
                                int lowVel = Math.Clamp(baseVel - 12, 60, 115);
                                bassNotes.Add(new SmfNote(bassMidi, lowVel, pos, s - 15));
                                int offPitch = isLastOffbeatBeforeChange ? ComputeApproachNote(bassMidi, 36 + nextChord!.BassPitchClass) : bassMidi + 12;
                                bassNotes.Add(new SmfNote(offPitch, baseVel, offbeat, e - 25));
                            }
                            else
                            {
                                // Classic Schlager Uptempo / Discofox offbeat bass
                                int pitch = isLastOffbeatBeforeChange
                                    ? ComputeApproachNote(bassMidi, 36 + nextChord!.BassPitchClass)
                                    : bassMidi;
                                int vel = isLastOffbeatBeforeChange ? baseVel - 6 : baseVel + (((pos - t0) / q) % 2 == 0 ? 3 : -3);
                                bassNotes.Add(new SmfNote(pitch, Math.Clamp(vel, 65, 115), offbeat, e - 25));
                            }
                        }
                    }
                    else if (sec is AbcSectionKind.Verse1 or AbcSectionKind.Verse2 or AbcSectionKind.Intro)
                    {
                        // Calmer offbeat bass
                        int baseVel = sec == AbcSectionKind.Verse1 ? 82 : 88;
                        for (long pos = ce.StartTick; pos < activeEnd; pos += q)
                        {
                            long offbeat = pos + e;
                            if (offbeat >= activeEnd) break;
                            bassNotes.Add(new SmfNote(bassMidi, baseVel + (((pos - t0) / q) % 2 == 0 ? 3 : -3), offbeat, e - 30));
                        }
                    }
                }
            }

            // ==================================================================
            // 3. CHORDS (Channel 1 / MIDI Ch 2, C3..C5 [48..72] with voice leading)
            // ==================================================================
            foreach (var ce in bar.Chords)
            {
                var voicing = VoiceLeadChord(ce.Chord, prevChordVoicing, minMidi: 48, maxMidi: 72);
                prevChordVoicing = voicing;

                if (isOutroFinalBar || isBridgeQuietBar)
                {
                    // Sustained whole/half chord
                    int vel = isBridgeQuietBar ? 70 : 86;
                    foreach (int p in voicing)
                        chordNotes.Add(new SmfNote(p, vel, ce.StartTick, Math.Max(e, ce.DurationTicks - 30)));
                    continue;
                }

                long activeEnd = ((isPreChorus || isBridgeBuildBar) && isLastBarOfSection)
                    ? Math.Min(ce.StartTick + ce.DurationTicks, t0 + 3 * q)
                    : ce.StartTick + ce.DurationTicks;

                if (isChorus || sec is AbcSectionKind.PostChorus1 or AbcSectionKind.Outro)
                {
                    // Rhythmic Discofox / Eurodance chord stabs (syncopated 8th/quarter groove)
                    long[] patternOffsets = isEurodance
                        ? [0, e + q, 2 * q + e, 3 * q + e]      // Eurodance syncopated stabs
                        : [0, q + e, 2 * q + e, 3 * q];         // Schlager Discofox push
                    int[] patternVels = [88, 78, 84, 76];
                    long stabDur = isEurodance ? e - 30 : e + (s / 2);

                    for (int i = 0; i < patternOffsets.Length; i++)
                    {
                        long st = ce.StartTick + patternOffsets[i];
                        if (st >= activeEnd) break;
                        long dur = Math.Min(stabDur, activeEnd - st - 15);
                        if (dur < 30) continue;
                        foreach (int p in voicing)
                            chordNotes.Add(new SmfNote(p, patternVels[i], st, dur));
                    }
                }
                else if (isPreChorus || isBridgeBuildBar)
                {
                    // Pushing quarter-note chords
                    for (long st = ce.StartTick; st < activeEnd; st += q)
                    {
                        long dur = Math.Min(q - 40, activeEnd - st - 15);
                        if (dur < 30) continue;
                        int vel = 76 + (int)(((st - t0) / q) * 3);
                        foreach (int p in voicing)
                            chordNotes.Add(new SmfNote(p, vel, st, dur));
                    }
                }
                else
                {
                    // Intro / Verse1 / Verse2: calm half-note chords
                    for (long st = ce.StartTick; st < activeEnd; st += 2 * q)
                    {
                        long dur = Math.Min(2 * q - 40, activeEnd - st - 15);
                        if (dur < 30) continue;
                        int vel = sec == AbcSectionKind.Verse1 ? 70 : 76;
                        foreach (int p in voicing)
                            chordNotes.Add(new SmfNote(p, vel, st, dur));
                    }
                }
            }

            // ==================================================================
            // 4. PAD (Channel 2 / MIDI Ch 3, smooth sustained pads; OFF in Verse1/Verse2/Intro!)
            // ==================================================================
            bool padActive = isPreChorus || isChorus || sec is AbcSectionKind.PostChorus1 or AbcSectionKind.Bridge or AbcSectionKind.Outro;
            if (padActive)
            {
                int padVel = sec switch
                {
                    AbcSectionKind.PreChorus1 or AbcSectionKind.PreChorus2 => 68,
                    AbcSectionKind.Bridge => 74,
                    AbcSectionKind.ChorusMod => 84,
                    _ => 78
                };

                foreach (var ce in bar.Chords)
                {
                    var voicing = VoiceLeadChord(ce.Chord, prevPadVoicing, minMidi: 52, maxMidi: 76);
                    prevPadVoicing = voicing;

                    long activeEnd = (isPreChorus && isLastBarOfSection)
                        ? Math.Min(ce.StartTick + ce.DurationTicks, t0 + 3 * q)
                        : ce.StartTick + ce.DurationTicks;
                    long dur = activeEnd - ce.StartTick - 20;
                    if (dur < 60) continue;

                    foreach (int p in voicing)
                        padNotes.Add(new SmfNote(p, padVel, ce.StartTick, dur));
                }
            }
        }

        // ======================================================================
        // 5. LEAD (Channel 3 / MIDI Ch 4, strictly monophonic, ~92% gate on consecutive notes)
        // ======================================================================
        var leadNotes = BuildMonophonicLead(song.MergedMelodyNotes, song.Ppqn);

        // Enforce strict monophony on Bass as well
        var monoBass = EnforceStrictMonophony(bassNotes, minGapTicks: 15);

        // All melodic instrument tracks use Channel 0 (MIDI Channel 1) so single-instrument
        // VST3 plugins never stay silent on channels 2-4; Drums uses GM Channel 9 (MIDI Ch 10).
        var tracks = new List<SmfTrackData>(5)
        {
            new("Drums",  9, 0,  drumNotes),
            new("Bass",   0, 38, monoBass),   // GM 38: Synth Bass 1 (MIDI Ch 1)
            new("Chords", 0, 4,  chordNotes), // GM 4: Electric Piano 1 (MIDI Ch 1)
            new("Pad",    0, 89, padNotes),   // GM 89: Warm Pad (MIDI Ch 1)
            new("Lead",   0, 81, leadNotes),  // GM 81: Saw Lead (MIDI Ch 1)
        };

        return new ExpandedArrangement(song.Title, song.Bpm, song.BeatsPerBar, song.BeatUnit, song.Ppqn, normalizedStyle, tracks);
    }

    private static List<SmfNote> BuildMonophonicLead(IReadOnlyList<AbcNoteEvent> mergedMelody, int ppqn)
    {
        var ordered = mergedMelody.OrderBy(n => n.StartTick).ToList();
        var result = new List<SmfNote>(ordered.Count);

        for (int i = 0; i < ordered.Count; i++)
        {
            var note = ordered[i];
            int baseVel = note.Section switch
            {
                AbcSectionKind.Verse1 => 88,
                AbcSectionKind.Verse2 => 92,
                AbcSectionKind.PreChorus1 or AbcSectionKind.PreChorus2 => 96,
                AbcSectionKind.Chorus1 or AbcSectionKind.Chorus2 or AbcSectionKind.Chorus => 105,
                AbcSectionKind.ChorusMod => 110,
                AbcSectionKind.PostChorus1 => 102,
                AbcSectionKind.Bridge => 90,
                AbcSectionKind.Intro => 94,
                AbcSectionKind.Outro => 98,
                _ => 100
            };

            // Slight musical accent on downbeats/phrase starts
            long beatPos = note.StartTick % (ppqn * 4);
            int accent = beatPos == 0 ? 4 : (beatPos == ppqn * 2 ? 2 : -2);
            int vel = Math.Clamp(baseVel + accent, 60, 120);

            long dur = note.DurationTicks;
            if (i + 1 < ordered.Count)
            {
                long nextStart = ordered[i + 1].StartTick;
                if (note.StartTick + dur >= nextStart)
                {
                    // Consecutive note: trim to ~92% (with at least 10 ticks gap) so monophonic synths articulate cleanly
                    long maxSpan = Math.Max(1L, nextStart - note.StartTick);
                    long gated = (long)Math.Round(maxSpan * 0.92);
                    dur = Math.Max(1L, Math.Min(gated, maxSpan - Math.Min(10L, maxSpan - 1)));
                }
            }

            result.Add(new SmfNote(note.MidiPitch, vel, note.StartTick, dur));
        }

        return EnforceStrictMonophony(result, minGapTicks: 10);
    }

    private static List<SmfNote> EnforceStrictMonophony(List<SmfNote> input, long minGapTicks)
    {
        if (input.Count <= 1) return input;
        var sorted = input.OrderBy(n => n.StartTick).ThenBy(n => n.Pitch).ToList();
        var clean = new List<SmfNote>(sorted.Count);

        for (int i = 0; i < sorted.Count; i++)
        {
            var cur = sorted[i];
            // Drop simultaneous duplicate start tick (keep last/higher pitch)
            if (i + 1 < sorted.Count && sorted[i + 1].StartTick == cur.StartTick)
                continue;

            long dur = cur.DurationTicks;
            if (i + 1 < sorted.Count)
            {
                long nextStart = sorted[i + 1].StartTick;
                long maxAllowed = nextStart - cur.StartTick - minGapTicks;
                if (maxAllowed < 1) maxAllowed = Math.Max(1L, nextStart - cur.StartTick - 1);
                if (dur > maxAllowed) dur = maxAllowed;
            }
            if (dur > 0)
                clean.Add(cur with { DurationTicks = dur });
        }

        return clean;
    }

    private static int ComputeApproachNote(int currentBassMidi, int nextBassMidi)
    {
        // Stepwise diatonic/chromatic approach note 1-2 semitones towards the next chord root
        int diff = nextBassMidi - currentBassMidi;
        if (Math.Abs(diff) <= 2) return currentBassMidi;
        int approach = diff > 0 ? nextBassMidi - 2 : nextBassMidi + 2;
        return Math.Clamp(approach, 36, 52);
    }

    private static int[] VoiceLeadChord(AbcChordSymbol chord, int[]? prevVoicing, int minMidi, int maxMidi)
    {
        // Use up to 3-4 triad/7th pitch classes
        var pcs = chord.Intervals.Select(iv => (chord.RootPitchClass + iv) % 12).Distinct().ToArray();
        double targetCenter = prevVoicing is { Length: > 0 } ? prevVoicing.Average() : (minMidi + maxMidi) * 0.5;

        int[]? bestVoicing = null;
        double bestCost = double.MaxValue;

        // Generate all compact inversions within [minMidi, maxMidi]
        for (int inversion = 0; inversion < pcs.Length; inversion++)
        {
            for (int baseOctave = 3; baseOctave <= 5; baseOctave++)
            {
                var candidate = new int[pcs.Length];
                int prevNote = -1;
                bool valid = true;

                for (int i = 0; i < pcs.Length; i++)
                {
                    int pc = pcs[(inversion + i) % pcs.Length];
                    int midi = baseOctave * 12 + pc;
                    while (midi <= prevNote) midi += 12;
                    if (midi < minMidi || midi > maxMidi) { valid = false; break; }
                    candidate[i] = midi;
                    prevNote = midi;
                }

                if (!valid) continue;

                double cost;
                if (prevVoicing is { Length: > 0 })
                {
                    // Voice-leading distance: average nearest-tone movement + center proximity
                    double move = candidate.Average(n => prevVoicing.Min(p => Math.Abs(n - p)));
                    double centerDrift = Math.Abs(candidate.Average() - targetCenter) * 0.35;
                    cost = move + centerDrift;
                }
                else
                {
                    cost = Math.Abs(candidate.Average() - targetCenter);
                }

                if (cost < bestCost)
                {
                    bestCost = cost;
                    bestVoicing = candidate;
                }
            }
        }

        if (bestVoicing is not null) return bestVoicing;

        // Fallback: root position starting around minMidi
        return pcs.Select((pc, idx) => Math.Clamp(minMidi + pc + (idx > 0 && pc < pcs[0] ? 12 : 0), minMidi, maxMidi))
                  .OrderBy(n => n).ToArray();
    }

    public static string NormalizeStyle(string? style)
    {
        var s = (style ?? StyleSchlagerUptempo).Trim().ToLowerInvariant();
        return s switch
        {
            "eurodance_90s" or "eurodance" or "90s_eurodance" => StyleEurodance90s,
            _ => StyleSchlagerUptempo
        };
    }
}
