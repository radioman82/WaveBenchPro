using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace WaveBenchPro;

/// <summary>
/// One playable musical track extracted from a Standard MIDI File, carrying both its
/// synthesized preview audio and its note events so a VST3 instrument can be assigned later.
/// </summary>
public sealed record MidiRenderedTrack(
    string Name,
    int Channel,
    int Program,
    double Bpm,
    IReadOnlyList<MidiNoteEvent> Notes,
    string CustomNotesJson,
    float[] Samples,
    int Channels,
    int SampleRate,
    double? DetectedBpm = null);

/// <summary>
/// Renders Standard MIDI Files (.mid / .midi, SMF Format 0 and 1) into stereo PCM audio
/// so WaveBench Pro can open, inspect, edit, play back, and import MIDI files directly.
/// </summary>
public static class MidiAudioRenderer
{
    public const int DefaultSampleRate = 44100;
    public const int DefaultChannels = 2;
    private const double MaxDurationSeconds = 1800.0; // Safety cap: 30 minutes
    private const double TailSeconds = 0.5;

    private readonly record struct RawMidiNote(
        int TrackIndex,
        int Channel,
        int Program,
        int Pitch,
        float Velocity,
        long StartTick,
        long EndTick);

    private readonly record struct TempoSegment(
        long StartTick,
        double StartSeconds,
        double SecondsPerTick);

    public static bool IsMidiFile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        var ext = Path.GetExtension(path);
        return string.Equals(ext, ".mid", StringComparison.OrdinalIgnoreCase)
            || string.Equals(ext, ".midi", StringComparison.OrdinalIgnoreCase);
    }

    public static float[] RenderFile(string path, out int channels, out int sampleRate, int targetSampleRate = DefaultSampleRate)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (targetSampleRate < 8000) throw new ArgumentOutOfRangeException(nameof(targetSampleRate));

        var bytes = File.ReadAllBytes(path);
        return RenderBytes(bytes, out channels, out sampleRate, targetSampleRate);
    }

    public static IReadOnlyList<MidiRenderedTrack> RenderTracks(string path, int targetSampleRate = DefaultSampleRate)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (targetSampleRate < 8000) throw new ArgumentOutOfRangeException(nameof(targetSampleRate));

        var bytes = File.ReadAllBytes(path);
        var baseName = Path.GetFileNameWithoutExtension(path);
        return RenderTracksBytes(bytes, baseName, targetSampleRate);
    }

    public static IReadOnlyList<MidiRenderedTrack> RenderTracksBytes(byte[] bytes, string? fallbackName = null, int targetSampleRate = DefaultSampleRate)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        if (targetSampleRate < 8000) throw new ArgumentOutOfRangeException(nameof(targetSampleRate));

        var (notes, tempoMap, trackNames, initialBpm, detectedBpm) = ParseMidi(bytes);
        if (notes.Count == 0)
            throw new InvalidDataException("Die MIDI-Datei enthält keine spielbaren Noten.");

        // Group notes by (TrackIndex, Channel) so SMF Format 0 (multi-channel single track)
        // and SMF Format 1 (separate tracks) both split cleanly into individual instrument lanes.
        var groups = notes
            .GroupBy(n => (n.TrackIndex, n.Channel))
            .OrderBy(g => g.Key.TrackIndex)
            .ThenBy(g => g.Key.Channel)
            .ToList();

        var results = new List<MidiRenderedTrack>(groups.Count);
        var baseTitle = string.IsNullOrWhiteSpace(fallbackName) ? "MIDI" : fallbackName.Trim();

        for (int i = 0; i < groups.Count; i++)
        {
            var group = groups[i];
            var resolved = new List<(RawMidiNote Note, double StartSec, double EndSec)>();
            var midiEvents = new List<MidiNoteEvent>();
            double maxEndSec = 0.0;

            foreach (var note in group)
            {
                var startSec = TicksToSeconds(note.StartTick, tempoMap);
                var endSec = TicksToSeconds(note.EndTick, tempoMap);
                if (startSec >= MaxDurationSeconds) continue;
                endSec = Math.Min(MaxDurationSeconds, Math.Max(startSec + 0.02, endSec));
                resolved.Add((note, startSec, endSec));
                midiEvents.Add(new MidiNoteEvent(note.Pitch, note.Velocity, startSec, endSec - startSec));
                if (endSec > maxEndSec) maxEndSec = endSec;
            }

            if (resolved.Count == 0 || maxEndSec <= 0.0) continue;

            midiEvents.Sort((a, b) => a.StartSeconds.CompareTo(b.StartSeconds));
            var totalSeconds = Math.Min(MaxDurationSeconds, maxEndSec + TailSeconds);
            var totalFrames = Math.Max(1, (int)Math.Ceiling(totalSeconds * targetSampleRate));
            var buffer = new float[totalFrames * DefaultChannels];

            foreach (var (note, startSec, endSec) in resolved)
            {
                if (note.Channel == 9)
                    SynthesizePercussion(buffer, totalFrames, targetSampleRate, note, startSec);
                else
                    SynthesizeTonalNote(buffer, totalFrames, targetSampleRate, note, startSec, endSec);
            }

            NormalizePeak(buffer, targetPeak: 0.891f);

            trackNames.TryGetValue(group.Key.TrackIndex, out var rawTrackName);
            string trackName;
            if (!string.IsNullOrWhiteSpace(rawTrackName))
            {
                var sameTrackChannels = groups.Count(g => g.Key.TrackIndex == group.Key.TrackIndex);
                trackName = sameTrackChannels > 1
                    ? $"{rawTrackName.Trim()} (Ch {group.Key.Channel + 1})"
                    : rawTrackName.Trim();
            }
            else if (groups.Count == 1)
            {
                trackName = baseTitle;
            }
            else
            {
                trackName = group.Key.Channel == 9
                    ? $"{baseTitle} – Drums"
                    : $"{baseTitle} – Spur {i + 1}";
            }

            var first = resolved[0].Note;
            var jsonNotes = JsonSerializer.Serialize(midiEvents);
            results.Add(new MidiRenderedTrack(
                trackName,
                group.Key.Channel,
                first.Program,
                initialBpm,
                midiEvents,
                jsonNotes,
                buffer,
                DefaultChannels,
                targetSampleRate,
                detectedBpm));
        }

        if (results.Count == 0)
            throw new InvalidDataException("Die MIDI-Datei enthält keine spielbaren Noten.");

        return results;
    }

    public static float[] RenderBytes(byte[] bytes, out int channels, out int sampleRate, int targetSampleRate = DefaultSampleRate)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        if (targetSampleRate < 8000) throw new ArgumentOutOfRangeException(nameof(targetSampleRate));

        channels = DefaultChannels;
        sampleRate = targetSampleRate;

        var (notes, tempoMap, _, _, _) = ParseMidi(bytes);
        if (notes.Count == 0)
            throw new InvalidDataException("Die MIDI-Datei enthält keine spielbaren Noten.");

        double maxEndSec = 0.0;
        var resolved = new List<(RawMidiNote Note, double StartSec, double EndSec)>(notes.Count);
        foreach (var note in notes)
        {
            var startSec = TicksToSeconds(note.StartTick, tempoMap);
            var endSec = TicksToSeconds(note.EndTick, tempoMap);
            if (startSec >= MaxDurationSeconds) continue;
            endSec = Math.Min(MaxDurationSeconds, Math.Max(startSec + 0.02, endSec));
            resolved.Add((note, startSec, endSec));
            if (endSec > maxEndSec) maxEndSec = endSec;
        }

        if (resolved.Count == 0 || maxEndSec <= 0.0)
            throw new InvalidDataException("Die MIDI-Datei enthält keine spielbaren Noten.");

        var totalSeconds = Math.Min(MaxDurationSeconds, maxEndSec + TailSeconds);
        var totalFrames = Math.Max(1, (int)Math.Ceiling(totalSeconds * sampleRate));
        var buffer = new float[totalFrames * channels];

        foreach (var (note, startSec, endSec) in resolved)
        {
            if (note.Channel == 9)
                SynthesizePercussion(buffer, totalFrames, sampleRate, note, startSec);
            else
                SynthesizeTonalNote(buffer, totalFrames, sampleRate, note, startSec, endSec);
        }

        NormalizePeak(buffer, targetPeak: 0.891f); // -1.0 dBFS
        return buffer;
    }

    private static (List<RawMidiNote> Notes, List<TempoSegment> TempoMap, Dictionary<int, string> TrackNames, double InitialBpm, double? DetectedBpm) ParseMidi(byte[] bytes)
    {
        if (bytes.Length < 14 || Encoding.ASCII.GetString(bytes, 0, 4) != "MThd")
            throw new InvalidDataException("Ungültiger MIDI-Header (MThd erwartet).");

        var headerLen = ReadBe32(bytes, 4);
        var trackCount = ReadBe16(bytes, 10);
        var division = ReadBe16(bytes, 12);
        if ((division & 0x8000) != 0)
            throw new NotSupportedException("SMPTE-MIDI-Timing wird nicht unterstützt.");
        int ppqn = Math.Max(1, (int)division);

        int pos = 8 + (int)headerLen;
        var tempoEvents = new List<(long Tick, int MicrosecondsPerQuarter)> { (0L, 500_000) };
        bool hasExplicitTempo = false;
        var trackNames = new Dictionary<int, string>();
        var notes = new List<RawMidiNote>();

        for (int trackIdx = 0; trackIdx < trackCount && pos + 8 <= bytes.Length; trackIdx++)
        {
            var chunkId = Encoding.ASCII.GetString(bytes, pos, 4);
            var chunkLen = (int)ReadBe32(bytes, pos + 4);
            pos += 8;
            if (chunkLen < 0 || pos + chunkLen > bytes.Length) break;
            if (chunkId != "MTrk")
            {
                pos += chunkLen;
                continue;
            }

            var end = pos + chunkLen;
            long tick = 0;
            byte runningStatus = 0;
            var channelPrograms = new int[16];
            var active = new Dictionary<(int Channel, int Pitch), Queue<(long StartTick, float Velocity, int Program)>>();

            while (pos < end)
            {
                tick += ReadVlq(bytes, ref pos, end);
                if (pos >= end) break;

                byte status = bytes[pos];
                if (status < 0x80)
                {
                    if (runningStatus == 0)
                        throw new InvalidDataException("Ungültiger MIDI Running-Status.");
                    status = runningStatus;
                }
                else
                {
                    pos++;
                    if (status < 0xF0) runningStatus = status;
                }

                if (status == 0xFF) // Meta event
                {
                    if (pos >= end) break;
                    var metaType = bytes[pos++];
                    var len = (int)ReadVlq(bytes, ref pos, end);
                    if (metaType == 0x51 && len == 3 && pos + 3 <= end)
                    {
                        var us = (bytes[pos] << 16) | (bytes[pos + 1] << 8) | bytes[pos + 2];
                        if (us > 0)
                        {
                            tempoEvents.Add((tick, us));
                            hasExplicitTempo = true;
                        }
                    }
                    else if (metaType == 0x03 && len > 0 && pos + len <= end && !trackNames.ContainsKey(trackIdx))
                    {
                        var name = Encoding.UTF8.GetString(bytes, pos, len).Trim();
                        if (!string.IsNullOrWhiteSpace(name))
                            trackNames[trackIdx] = name;
                    }
                    pos = Math.Min(end, pos + Math.Max(0, len));
                }
                else if (status == 0xF0 || status == 0xF7) // SysEx
                {
                    var len = (int)ReadVlq(bytes, ref pos, end);
                    pos = Math.Min(end, pos + Math.Max(0, len));
                }
                else
                {
                    var cmd = status & 0xF0;
                    var ch = status & 0x0F;
                    if (cmd == 0xC0) // Program Change
                    {
                        if (pos >= end) break;
                        channelPrograms[ch] = bytes[pos++] & 0x7F;
                    }
                    else if (cmd == 0xD0) // Channel Pressure
                    {
                        pos = Math.Min(end, pos + 1);
                    }
                    else
                    {
                        if (pos + 1 >= end) break;
                        var d1 = bytes[pos++];
                        var d2 = bytes[pos++];
                        if (cmd == 0x90 && d2 > 0)
                        {
                            var key = (ch, (int)d1);
                            if (!active.TryGetValue(key, out var queue))
                            {
                                queue = new Queue<(long, float, int)>();
                                active[key] = queue;
                            }
                            queue.Enqueue((tick, d2 / 127.0f, channelPrograms[ch]));
                        }
                        else if (cmd == 0x80 || (cmd == 0x90 && d2 == 0))
                        {
                            var key = (ch, (int)d1);
                            if (active.TryGetValue(key, out var queue) && queue.Count > 0)
                            {
                                var started = queue.Dequeue();
                                var endTick = Math.Max(started.StartTick + 1, tick);
                                notes.Add(new RawMidiNote(trackIdx, ch, started.Program, d1, started.Velocity, started.StartTick, endTick));
                            }
                        }
                    }
                }
            }

            // Close any dangling NoteOn events with a default quarter-note duration
            foreach (var kv in active)
            {
                while (kv.Value.Count > 0)
                {
                    var started = kv.Value.Dequeue();
                    notes.Add(new RawMidiNote(trackIdx, kv.Key.Channel, started.Program, kv.Key.Pitch, started.Velocity, started.StartTick, started.StartTick + ppqn));
                }
            }

            pos = end;
        }

        var tempoMap = BuildTempoMap(tempoEvents, ppqn);
        var initialUs = tempoEvents.Where(e => e.Tick == 0).Select(e => e.MicrosecondsPerQuarter).LastOrDefault(500_000);
        var initialBpm = initialUs > 0 ? Math.Round(60_000_000.0 / initialUs, 2) : 120.0;
        double? detectedBpm = null;
        if (hasExplicitTempo)
        {
            var firstExplicitUs = tempoEvents.Skip(1).OrderBy(e => e.Tick).First().MicrosecondsPerQuarter;
            detectedBpm = Math.Round(60_000_000.0 / firstExplicitUs, 2);
        }
        return (notes, tempoMap, trackNames, initialBpm, detectedBpm);
    }

    private static List<TempoSegment> BuildTempoMap(List<(long Tick, int MicrosecondsPerQuarter)> tempoEvents, int ppqn)
    {
        // Keep the last tempo event at any given tick
        var collapsed = tempoEvents
            .GroupBy(e => e.Tick)
            .OrderBy(g => g.Key)
            .Select(g => (Tick: g.Key, UsPerQuarter: g.Last().MicrosecondsPerQuarter))
            .ToList();

        var segments = new List<TempoSegment>(collapsed.Count);
        double elapsedSec = 0.0;
        long prevTick = 0;
        double prevSecPerTick = 0.5 / ppqn;

        for (int i = 0; i < collapsed.Count; i++)
        {
            var (tick, us) = collapsed[i];
            if (i > 0)
                elapsedSec += (tick - prevTick) * prevSecPerTick;
            var secPerTick = (us / 1_000_000.0) / ppqn;
            segments.Add(new TempoSegment(tick, elapsedSec, secPerTick));
            prevTick = tick;
            prevSecPerTick = secPerTick;
        }

        return segments;
    }

    private static double TicksToSeconds(long tick, List<TempoSegment> tempoMap)
    {
        int lo = 0, hi = tempoMap.Count - 1;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) >> 1;
            if (tempoMap[mid].StartTick <= tick) lo = mid;
            else hi = mid - 1;
        }
        var seg = tempoMap[lo];
        return seg.StartSeconds + (tick - seg.StartTick) * seg.SecondsPerTick;
    }

    private static void SynthesizeTonalNote(float[] buffer, int totalFrames, int sampleRate, RawMidiNote note, double startSec, double endSec)
    {
        var durSec = Math.Max(0.025, endSec - startSec);
        int startFrame = Math.Clamp((int)Math.Round(startSec * sampleRate), 0, totalFrames);
        int noteFrames = Math.Min(totalFrames - startFrame, (int)Math.Ceiling((durSec + 0.08) * sampleRate));
        if (noteFrames <= 0) return;

        double freq = 440.0 * Math.Pow(2.0, (note.Pitch - 69) / 12.0);
        int prog = note.Program;

        // Classify GM program family for clear separation between melody, chords, and bass
        bool isBass = prog is >= 32 and <= 39 || (note.Channel > 0 && note.Pitch < 48);
        bool isPadOrEp = prog is (>= 4 and <= 7) or (>= 48 and <= 55) or (>= 88 and <= 95) || (note.Channel == 1 && prog == 0);

        float gain = note.Velocity * (isPadOrEp ? 0.16f : isBass ? 0.24f : 0.28f);
        double pan = isBass ? 0.5 : (0.5 + Math.Clamp(((note.Pitch - 60) / 36.0) * 0.18, -0.22, 0.22));
        float gainL = gain * (float)(1.0 - pan * 0.5);
        float gainR = gain * (float)(0.5 + pan * 0.5);

        int attackFrames = Math.Max(1, Math.Min(noteFrames / 3, (int)((isPadOrEp ? 0.020 : 0.010) * sampleRate)));
        int releaseFrames = Math.Max(1, Math.Min(noteFrames / 2, (int)((isPadOrEp ? 0.075 : 0.045) * sampleRate)));
        int releaseStart = Math.Max(attackFrames, noteFrames - releaseFrames);
        double decayRate = isBass ? 2.4 : isPadOrEp ? 1.1 : 0.65;

        double invSr = 1.0 / sampleRate;
        double twoPi = 2.0 * Math.PI;
        double fL = freq * (isBass ? 1.0 : 0.9988);
        double fR = freq * (isBass ? 1.0 : 1.0012);

        for (int i = 0; i < noteFrames; i++)
        {
            double t = i * invSr;
            float env = (float)Math.Exp(-decayRate * t);
            if (i < attackFrames)
                env *= i / (float)attackFrames;
            else if (i >= releaseStart)
                env *= (noteFrames - i) / (float)Math.Max(1, noteFrames - releaseStart);

            double pL = twoPi * fL * t;
            double pR = twoPi * fR * t;
            double sL, sR;

            if (isBass)
            {
                sL = 0.72 * Math.Sin(pL) + 0.22 * Math.Sin(2.0 * pL) + 0.06 * Math.Sin(3.0 * pL);
                sR = sL;
            }
            else if (isPadOrEp)
            {
                double overtoneDecay = Math.Exp(-3.0 * t);
                sL = 0.70 * Math.Sin(pL) + 0.22 * Math.Sin(2.0 * pL) * overtoneDecay + 0.08 * Math.Sin(3.0 * pL) * overtoneDecay;
                sR = 0.70 * Math.Sin(pR) + 0.22 * Math.Sin(2.0 * pR) * overtoneDecay + 0.08 * Math.Sin(3.0 * pR) * overtoneDecay;
            }
            else
            {
                // Bright lead / piano timbre
                sL = 0.56 * Math.Sin(pL) + 0.27 * Math.Sin(2.0 * pL) + 0.12 * Math.Sin(3.0 * pL) + 0.05 * Math.Sin(4.0 * pL);
                sR = 0.56 * Math.Sin(pR) + 0.27 * Math.Sin(2.0 * pR) + 0.12 * Math.Sin(3.0 * pR) + 0.05 * Math.Sin(4.0 * pR);
            }

            int idx = (startFrame + i) * 2;
            buffer[idx] += (float)sL * env * gainL;
            buffer[idx + 1] += (float)sR * env * gainR;
        }
    }

    private static void SynthesizePercussion(float[] buffer, int totalFrames, int sampleRate, RawMidiNote note, double startSec)
    {
        int startFrame = Math.Clamp((int)Math.Round(startSec * sampleRate), 0, totalFrames);
        double durSec = note.Pitch is 46 or 49 or 51 ? 0.35 : 0.18;
        int frames = Math.Min(totalFrames - startFrame, (int)Math.Ceiling(durSec * sampleRate));
        if (frames <= 0) return;

        float gain = note.Velocity * 0.35f;
        double invSr = 1.0 / sampleRate;
        uint rng = (uint)(note.Pitch * 2654435761u ^ (uint)startFrame);
        double phase = 0.0;

        for (int i = 0; i < frames; i++)
        {
            double t = i * invSr;
            rng = rng * 1664525u + 1013904223u;
            float noise = ((rng >> 9) / (float)(1 << 23)) * 2.0f - 1.0f;

            float sample;
            if (note.Pitch is 35 or 36) // Kick
            {
                double f = 45.0 + 95.0 * Math.Exp(-38.0 * t);
                phase += 2.0 * Math.PI * f * invSr;
                sample = (float)(Math.Sin(phase) * Math.Exp(-14.0 * t));
            }
            else if (note.Pitch is 38 or 40) // Snare
            {
                double body = Math.Sin(2.0 * Math.PI * 185.0 * t) * Math.Exp(-24.0 * t);
                sample = (float)(0.45 * body + 0.55 * noise * Math.Exp(-18.0 * t));
            }
            else if (note.Pitch is 42 or 44 or 46 or 49 or 51) // Hi-Hat / Cymbal
            {
                double decay = note.Pitch is 42 or 44 ? 45.0 : 10.0;
                sample = (float)(noise * Math.Exp(-decay * t)) * 0.5f;
            }
            else // General tom / percussion
            {
                double f = 90.0 + (note.Pitch % 24) * 14.0;
                sample = (float)(Math.Sin(2.0 * Math.PI * f * t) * Math.Exp(-20.0 * t));
            }

            int idx = (startFrame + i) * 2;
            buffer[idx] += sample * gain;
            buffer[idx + 1] += sample * gain;
        }
    }

    private static void NormalizePeak(float[] buffer, float targetPeak)
    {
        float peak = 0.0f;
        for (int i = 0; i < buffer.Length; i++)
        {
            float a = MathF.Abs(buffer[i]);
            if (a > peak) peak = a;
        }
        if (peak <= 1e-6f) return;

        float scale = targetPeak / peak;
        for (int i = 0; i < buffer.Length; i++)
            buffer[i] *= scale;
    }

    private static ushort ReadBe16(byte[] b, int p) => (ushort)((b[p] << 8) | b[p + 1]);
    private static uint ReadBe32(byte[] b, int p) => (uint)((b[p] << 24) | (b[p + 1] << 16) | (b[p + 2] << 8) | b[p + 3]);

    private static uint ReadVlq(byte[] b, ref int pos, int end)
    {
        uint val = 0;
        for (int i = 0; i < 4 && pos < end; i++)
        {
            var bt = b[pos++];
            val = (val << 7) | (uint)(bt & 0x7F);
            if ((bt & 0x80) == 0) break;
        }
        return val;
    }
}
