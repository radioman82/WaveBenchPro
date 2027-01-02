using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace WaveBenchPro;

public enum AbcSectionKind
{
    Intro,
    Verse1,
    PreChorus1,
    Chorus1,
    PostChorus1,
    Verse2,
    PreChorus2,
    Chorus2,
    Bridge,
    ChorusMod,
    Outro,
    Chorus
}

public sealed record AbcChordSymbol(
    string Raw,
    int RootPitchClass,
    int[] Intervals,
    int BassPitchClass);

public sealed record AbcNoteEvent(
    int MidiPitch,
    long StartTick,
    long DurationTicks,
    AbcSectionKind Section);

public sealed record AbcChordEvent(
    AbcChordSymbol Chord,
    long StartTick,
    long DurationTicks,
    AbcSectionKind Section);

public sealed record AbcBar(
    int BarIndex,
    AbcSectionKind Section,
    int SectionBarIndex,
    int SectionTotalBars,
    long StartTick,
    long LengthTicks,
    IReadOnlyList<AbcChordEvent> Chords,
    IReadOnlyList<AbcNoteEvent> Notes);

public sealed record AbcSong(
    string Title,
    double Bpm,
    int BeatsPerBar,
    int BeatUnit,
    int Ppqn,
    string InitialKey,
    IReadOnlyList<AbcBar> Bars,
    IReadOnlyList<AbcNoteEvent> MergedMelodyNotes,
    IReadOnlyList<AbcChordEvent> AllChords,
    long TotalTicks);

/// <summary>
/// Deterministic parser for standardized single-voice ABC scores with chord symbols,
/// %SECTION markers, key signatures, and inline [K:...] modulations.
/// </summary>
public static class AbcSongParser
{
    public const int DefaultPpqn = 480;

    private static readonly Dictionary<string, int[]> KeySignatureSharpsFlats = new(StringComparer.OrdinalIgnoreCase)
    {
        // Order of pitch classes: C=0, D=1, E=2, F=3, G=4, A=5, B=6
        ["C"]   = [0, 0, 0, 0, 0, 0, 0],
        ["G"]   = [0, 0, 0, 1, 0, 0, 0],
        ["D"]   = [1, 0, 0, 1, 0, 0, 0],
        ["A"]   = [1, 0, 0, 1, 1, 0, 0],
        ["E"]   = [1, 1, 0, 1, 1, 0, 0],
        ["B"]   = [1, 1, 0, 1, 1, 1, 0],
        ["F#"]  = [1, 1, 1, 1, 1, 1, 0],
        ["C#"]  = [1, 1, 1, 1, 1, 1, 1],
        ["F"]   = [0, 0, 0, 0, 0, 0, -1],
        ["Bb"]  = [0, 0, -1, 0, 0, 0, -1],
        ["Eb"]  = [0, 0, -1, 0, 0, -1, -1],
        ["Ab"]  = [0, -1, -1, 0, 0, -1, -1],
        ["Db"]  = [0, -1, -1, 0, -1, -1, -1],
        ["Gb"]  = [-1, -1, -1, 0, -1, -1, -1],
        ["Cb"]  = [-1, -1, -1, -1, -1, -1, -1],
        // Natural minor keys
        ["Am"]  = [0, 0, 0, 0, 0, 0, 0],
        ["Em"]  = [0, 0, 0, 1, 0, 0, 0],
        ["Bm"]  = [1, 0, 0, 1, 0, 0, 0],
        ["F#m"] = [1, 0, 0, 1, 1, 0, 0],
        ["C#m"] = [1, 1, 0, 1, 1, 0, 0],
        ["G#m"] = [1, 1, 0, 1, 1, 1, 0],
        ["D#m"] = [1, 1, 1, 1, 1, 1, 0],
        ["A#m"] = [1, 1, 1, 1, 1, 1, 1],
        ["Dm"]  = [0, 0, 0, 0, 0, 0, -1],
        ["Gm"]  = [0, 0, -1, 0, 0, 0, -1],
        ["Cm"]  = [0, 0, -1, 0, 0, -1, -1],
        ["Fm"]  = [0, -1, -1, 0, 0, -1, -1],
        ["Bbm"] = [0, -1, -1, 0, -1, -1, -1],
        ["Ebm"] = [-1, -1, -1, 0, -1, -1, -1],
        ["Abm"] = [-1, -1, -1, -1, -1, -1, -1],
    };

    private static readonly int[] LetterToDiatonicIndex = [5, 6, 0, 1, 2, 3, 4]; // A..G -> C=0..B=6
    private static readonly int[] DiatonicBaseMidi = [60, 62, 64, 65, 67, 69, 71]; // C4..B4

    private static readonly Regex TokenRegex = new(
        @"(\[K:[^\]]+\])" +                                  // 1: inline key change
        @"|(""[^""]+"")" +                                    // 2: chord symbol
        @"|(\^{1,2}|_{1,2}|=)?([A-Ga-gzZ])([,']*)(\d*(?:/\d*)?)(-?)" + // 3..7: note/rest
        @"|(\s+)",                                            // 8: whitespace
        RegexOptions.Compiled);

    private static readonly Regex ChordRegex = new(
        @"^([A-Ga-g])([#b]?)(maj7|min7|m7|m|sus2|sus4|dim|aug|7|6|add9)?(?:/([A-Ga-g])([#b]?))?$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static AbcSong ParseFile(string path, int ppqn = DefaultPpqn)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (!File.Exists(path))
            throw new FileNotFoundException($"ABC-Datei nicht gefunden: {path}", path);
        return Parse(File.ReadAllText(path), ppqn);
    }

    public static AbcSong Parse(string abcText, int ppqn = DefaultPpqn)
    {
        ArgumentNullException.ThrowIfNull(abcText);
        if (ppqn <= 0) throw new ArgumentOutOfRangeException(nameof(ppqn));

        string title = "Untitled";
        double bpm = 120.0;
        int beatsPerBar = 4;
        int beatUnit = 4;
        double unitNoteFraction = 1.0 / 8.0; // L:1/8 default
        string initialKey = "C";
        string currentKey = "C";
        AbcSectionKind currentSection = AbcSectionKind.Chorus;
        bool inBody = false;

        var rawBars = new List<(AbcSectionKind Section, string Content, string KeyAtLineStart)>();

        foreach (var rawLine in abcText.Replace("\r\n", "\n").Split('\n'))
        {
            var line = rawLine.Trim();
            if (string.IsNullOrEmpty(line)) continue;

            if (line.StartsWith("%SECTION:", StringComparison.OrdinalIgnoreCase))
            {
                currentSection = ParseSectionKind(line[9..].Trim());
                continue;
            }
            if (line.StartsWith('%')) continue;

            // Strip inline comments (not inside quotes)
            var commentIdx = FindUnquotedComment(line);
            if (commentIdx >= 0) line = line[..commentIdx].Trim();
            if (string.IsNullOrEmpty(line)) continue;

            if (line.Length >= 2 && char.IsLetter(line[0]) && line[1] == ':')
            {
                var field = char.ToUpperInvariant(line[0]);
                var val = line[2..].Trim();
                switch (field)
                {
                    case 'T':
                        if (!string.IsNullOrWhiteSpace(val)) title = val;
                        break;
                    case 'M':
                        ParseMeter(val, out beatsPerBar, out beatUnit);
                        break;
                    case 'L':
                        unitNoteFraction = ParseFraction(val, 1.0 / 8.0);
                        break;
                    case 'Q':
                        bpm = ParseTempo(val, bpm);
                        break;
                    case 'K':
                        var normalizedKey = NormalizeKey(val);
                        if (!inBody) initialKey = normalizedKey;
                        currentKey = normalizedKey;
                        inBody = true;
                        break;
                }
                continue;
            }

            inBody = true;
            // Split music line into bars on '|' (ignoring double bars ||, |], [|)
            var barChunks = line.Split('|');
            foreach (var chunk in barChunks)
            {
                var trimmed = chunk.Trim().Trim('[', ']');
                // Re-attach inline [K:...] if it was trimmed at the start
                var clean = chunk.Trim();
                if (clean.StartsWith(']') || clean.EndsWith('['))
                    clean = clean.Trim('[', ']').Trim();
                if (string.IsNullOrWhiteSpace(clean)) continue;
                rawBars.Add((currentSection, clean, currentKey));
            }
        }

        if (rawBars.Count == 0)
            throw new InvalidDataException("Die ABC-Datei enthält keine Takte.");

        long barLengthTicks = Math.Max(1L, (long)Math.Round(beatsPerBar * (4.0 / beatUnit) * ppqn));
        double ticksPerUnit = unitNoteFraction * 4.0 * ppqn;

        // Precompute section bar counts (contiguous blocks of the same section)
        var sectionBlocks = new List<(int StartBar, int Count)>();
        for (int i = 0; i < rawBars.Count;)
        {
            int j = i + 1;
            while (j < rawBars.Count && rawBars[j].Section == rawBars[i].Section) j++;
            sectionBlocks.Add((i, j - i));
            i = j;
        }
        var barSectionPos = new (int IndexInSection, int TotalInSection)[rawBars.Count];
        foreach (var (startBar, count) in sectionBlocks)
        {
            for (int k = 0; k < count; k++)
                barSectionPos[startBar + k] = (k, count);
        }

        currentKey = initialKey;
        var parsedBars = new List<AbcBar>(rawBars.Count);
        var allChords = new List<AbcChordEvent>();
        var mergedMelody = new List<AbcNoteEvent>();
        AbcChordSymbol? lastChord = null;

        // Tie tracking across notes and barlines
        bool tieOpen = false;
        int tiePitch = -1;
        long tieStartTick = 0;
        long tieDurTicks = 0;
        AbcSectionKind tieSection = AbcSectionKind.Chorus;

        void FlushOpenTie()
        {
            if (tieOpen && tieDurTicks > 0)
                mergedMelody.Add(new AbcNoteEvent(tiePitch, tieStartTick, tieDurTicks, tieSection));
            tieOpen = false;
            tiePitch = -1;
            tieDurTicks = 0;
        }

        for (int barIdx = 0; barIdx < rawBars.Count; barIdx++)
        {
            var (section, content, _) = rawBars[barIdx];
            long barStartTick = barIdx * barLengthTicks;
            double localOffsetTicks = 0.0;

            var barAccidentals = new Dictionary<(int DiatonicIndex, int OctaveOffset), int>();
            var barRawChords = new List<(AbcChordSymbol Chord, long OffsetTicks)>();
            var barNotes = new List<AbcNoteEvent>();

            int pos = 0;
            while (pos < content.Length)
            {
                var m = TokenRegex.Match(content, pos);
                if (!m.Success)
                {
                    // Skip unrecognized single char (e.g. stray punctuation)
                    pos++;
                    continue;
                }
                pos = m.Index + m.Length;

                if (m.Groups[8].Success) continue; // whitespace

                if (m.Groups[1].Success) // [K:...]
                {
                    var keySpec = m.Groups[1].Value[3..^1].Trim();
                    currentKey = NormalizeKey(keySpec);
                    continue;
                }

                if (m.Groups[2].Success) // "Chord"
                {
                    var chordText = m.Groups[2].Value[1..^1].Trim();
                    if (TryParseChord(chordText, out var parsedChord))
                    {
                        var off = Math.Clamp((long)Math.Round(localOffsetTicks), 0, barLengthTicks);
                        barRawChords.Add((parsedChord, off));
                        lastChord = parsedChord;
                    }
                    continue;
                }

                if (m.Groups[4].Success) // Note or rest
                {
                    var accStr = m.Groups[3].Value;
                    var letterChar = m.Groups[4].Value[0];
                    var octStr = m.Groups[5].Value;
                    var lenStr = m.Groups[6].Value;
                    var isTied = m.Groups[7].Value == "-";

                    double multiplier = ParseDurationMultiplier(lenStr);
                    double rawDur = multiplier * ticksPerUnit;
                    long noteStart = barStartTick + (long)Math.Round(localOffsetTicks);
                    long remainingInBar = Math.Max(0, (barStartTick + barLengthTicks) - noteStart);
                    long noteDur = Math.Max(1L, Math.Min(remainingInBar > 0 ? remainingInBar : (long)Math.Round(rawDur), (long)Math.Round(rawDur)));

                    if (letterChar is 'z' or 'Z')
                    {
                        FlushOpenTie();
                        localOffsetTicks += rawDur;
                        continue;
                    }

                    int octaveShift = char.IsLower(letterChar) ? 1 : 0;
                    foreach (char c in octStr)
                    {
                        if (c == '\'') octaveShift++;
                        else if (c == ',') octaveShift--;
                    }

                    int upperIdx = char.ToUpperInvariant(letterChar) - 'A';
                    int diatonic = LetterToDiatonicIndex[upperIdx];
                    int accOffset;
                    if (!string.IsNullOrEmpty(accStr))
                    {
                        accOffset = accStr switch
                        {
                            "^" => 1,
                            "^^" => 2,
                            "_" => -1,
                            "__" => -2,
                            "=" => 0,
                            _ => 0
                        };
                        barAccidentals[(diatonic, octaveShift)] = accOffset;
                    }
                    else if (barAccidentals.TryGetValue((diatonic, octaveShift), out var prevBarAcc))
                    {
                        accOffset = prevBarAcc;
                    }
                    else
                    {
                        accOffset = GetKeyAccidental(currentKey, diatonic);
                    }

                    int midiPitch = Math.Clamp(DiatonicBaseMidi[diatonic] + (octaveShift * 12) + accOffset, 0, 127);
                    barNotes.Add(new AbcNoteEvent(midiPitch, noteStart, noteDur, section));

                    if (tieOpen && tiePitch == midiPitch)
                    {
                        tieDurTicks += noteDur;
                        if (!isTied) FlushOpenTie();
                    }
                    else
                    {
                        FlushOpenTie();
                        if (isTied)
                        {
                            tieOpen = true;
                            tiePitch = midiPitch;
                            tieStartTick = noteStart;
                            tieDurTicks = noteDur;
                            tieSection = section;
                        }
                        else
                        {
                            mergedMelody.Add(new AbcNoteEvent(midiPitch, noteStart, noteDur, section));
                        }
                    }

                    localOffsetTicks += rawDur;
                }
            }

            // Build chord events for this bar (carry forward last chord if bar had none)
            var barChords = new List<AbcChordEvent>();
            if (barRawChords.Count == 0 && lastChord is not null)
            {
                barChords.Add(new AbcChordEvent(lastChord, barStartTick, barLengthTicks, section));
            }
            else
            {
                for (int c = 0; c < barRawChords.Count; c++)
                {
                    var (chord, off) = barRawChords[c];
                    long cStart = barStartTick + off;
                    long cEnd = (c + 1 < barRawChords.Count)
                        ? barStartTick + barRawChords[c + 1].OffsetTicks
                        : barStartTick + barLengthTicks;
                    long cDur = Math.Max(1L, cEnd - cStart);
                    barChords.Add(new AbcChordEvent(chord, cStart, cDur, section));
                }
            }
            allChords.AddRange(barChords);

            var (secBarIdx, secTotal) = barSectionPos[barIdx];
            parsedBars.Add(new AbcBar(barIdx, section, secBarIdx, secTotal, barStartTick, barLengthTicks, barChords, barNotes));
        }

        FlushOpenTie();

        long totalTicks = parsedBars.Count * barLengthTicks;
        return new AbcSong(title, bpm, beatsPerBar, beatUnit, ppqn, initialKey, parsedBars, mergedMelody, allChords, totalTicks);
    }

    public static bool TryParseChord(string raw, out AbcChordSymbol chord)
    {
        chord = null!;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        var m = ChordRegex.Match(raw.Trim());
        if (!m.Success) return false;

        int root = ParsePitchClass(m.Groups[1].Value[0], m.Groups[2].Value);
        var quality = m.Groups[3].Value.ToLowerInvariant();
        int[] intervals = quality switch
        {
            "" => [0, 4, 7],
            "m" => [0, 3, 7],
            "7" => [0, 4, 7, 10],
            "maj7" => [0, 4, 7, 11],
            "m7" or "min7" => [0, 3, 7, 10],
            "sus2" => [0, 2, 7],
            "sus4" => [0, 5, 7],
            "dim" => [0, 3, 6],
            "aug" => [0, 4, 8],
            "6" => [0, 4, 7, 9],
            "add9" => [0, 4, 7, 14],
            _ => [0, 4, 7]
        };

        int bass = m.Groups[4].Success
            ? ParsePitchClass(m.Groups[4].Value[0], m.Groups[5].Value)
            : root;

        chord = new AbcChordSymbol(raw.Trim(), root, intervals, bass);
        return true;
    }

    private static int ParsePitchClass(char letter, string acc)
    {
        int upperIdx = char.ToUpperInvariant(letter) - 'A';
        int diatonic = LetterToDiatonicIndex[upperIdx];
        int pc = DiatonicBaseMidi[diatonic] - 60;
        if (acc == "#") pc += 1;
        else if (acc == "b") pc -= 1;
        return ((pc % 12) + 12) % 12;
    }

    private static AbcSectionKind ParseSectionKind(string name)
    {
        var norm = name.Trim().ToUpperInvariant().Replace(" ", "").Replace("-", "").Replace("_", "");
        return norm switch
        {
            "INTRO" => AbcSectionKind.Intro,
            "VERSE1" or "VERSE" or "STROPHE1" => AbcSectionKind.Verse1,
            "PRECHORUS1" or "PRECHORUS" => AbcSectionKind.PreChorus1,
            "CHORUS1" or "REFRAIN1" => AbcSectionKind.Chorus1,
            "POSTCHORUS1" or "POSTCHORUS" => AbcSectionKind.PostChorus1,
            "VERSE2" or "STROPHE2" => AbcSectionKind.Verse2,
            "PRECHORUS2" => AbcSectionKind.PreChorus2,
            "CHORUS2" or "REFRAIN2" => AbcSectionKind.Chorus2,
            "BRIDGE" => AbcSectionKind.Bridge,
            "CHORUSMOD" or "FINALCHORUS" or "SCHLUSSREFRAIN" => AbcSectionKind.ChorusMod,
            "OUTRO" => AbcSectionKind.Outro,
            _ => AbcSectionKind.Chorus
        };
    }

    private static string NormalizeKey(string rawKey)
    {
        if (string.IsNullOrWhiteSpace(rawKey)) return "C";
        var token = rawKey.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0].Trim();
        if (token.EndsWith("maj", StringComparison.OrdinalIgnoreCase)) token = token[..^3];
        else if (token.EndsWith("minor", StringComparison.OrdinalIgnoreCase)) token = token[..^5] + "m";
        else if (token.EndsWith("min", StringComparison.OrdinalIgnoreCase)) token = token[..^3] + "m";
        return KeySignatureSharpsFlats.ContainsKey(token) ? token : "C";
    }

    private static int GetKeyAccidental(string key, int diatonicIndex)
    {
        return KeySignatureSharpsFlats.TryGetValue(key, out var map) ? map[diatonicIndex] : 0;
    }

    private static void ParseMeter(string val, out int beatsPerBar, out int beatUnit)
    {
        beatsPerBar = 4;
        beatUnit = 4;
        if (string.Equals(val, "C", StringComparison.OrdinalIgnoreCase)) return;
        if (string.Equals(val, "C|", StringComparison.OrdinalIgnoreCase)) { beatsPerBar = 2; beatUnit = 2; return; }
        var parts = val.Split('/');
        if (parts.Length == 2 && int.TryParse(parts[0].Trim(), out int num) && int.TryParse(parts[1].Trim(), out int den) && num > 0 && den > 0)
        {
            beatsPerBar = num;
            beatUnit = den;
        }
    }

    private static double ParseFraction(string val, double fallback)
    {
        var parts = val.Split('/');
        if (parts.Length == 2 &&
            double.TryParse(parts[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double num) &&
            double.TryParse(parts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double den) &&
            num > 0 && den > 0)
            return num / den;
        return fallback;
    }

    private static double ParseTempo(string val, double fallback)
    {
        var eqIdx = val.IndexOf('=');
        var rhs = eqIdx >= 0 ? val[(eqIdx + 1)..].Trim() : val.Trim();
        var firstToken = rhs.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        if (double.TryParse(firstToken, NumberStyles.Float, CultureInfo.InvariantCulture, out double bpm) && bpm is >= 30 and <= 300)
            return bpm;
        return fallback;
    }

    private static double ParseDurationMultiplier(string lenStr)
    {
        if (string.IsNullOrEmpty(lenStr)) return 1.0;
        var slashIdx = lenStr.IndexOf('/');
        if (slashIdx < 0)
            return double.TryParse(lenStr, NumberStyles.Float, CultureInfo.InvariantCulture, out double n) && n > 0 ? n : 1.0;

        var numStr = lenStr[..slashIdx];
        var denStr = lenStr[(slashIdx + 1)..];
        double num = string.IsNullOrEmpty(numStr) ? 1.0
            : (double.TryParse(numStr, NumberStyles.Float, CultureInfo.InvariantCulture, out double nv) && nv > 0 ? nv : 1.0);
        double den = string.IsNullOrEmpty(denStr) ? 2.0
            : (double.TryParse(denStr, NumberStyles.Float, CultureInfo.InvariantCulture, out double dv) && dv > 0 ? dv : 2.0);
        return num / den;
    }

    private static int FindUnquotedComment(string line)
    {
        bool inQuotes = false;
        for (int i = 0; i < line.Length; i++)
        {
            if (line[i] == '"') inQuotes = !inQuotes;
            else if (line[i] == '%' && !inQuotes) return i;
        }
        return -1;
    }
}
