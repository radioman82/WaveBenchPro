using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace WaveBenchPro;

/// <summary>
/// Writes a deterministic Standard MIDI File (SMF Format 1, 480 PPQ) with an explicit
/// Track 0 tempo map (SetTempo + TimeSignature) and named multi-channel instrument tracks.
/// </summary>
public static class SmfType1Writer
{
    public static void Write(string path, ExpandedArrangement arrangement)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(arrangement);

        var bytes = Serialize(arrangement);
        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllBytes(path, bytes);
    }

    public static byte[] Serialize(ExpandedArrangement arrangement)
    {
        ArgumentNullException.ThrowIfNull(arrangement);

        var tracks = new List<byte[]>(1 + arrangement.Tracks.Count)
        {
            BuildTempoTrack(arrangement)
        };

        foreach (var track in arrangement.Tracks)
            tracks.Add(BuildInstrumentTrack(track));

        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms, Encoding.ASCII, leaveOpen: true);

        // MThd header
        bw.Write(Encoding.ASCII.GetBytes("MThd"));
        WriteBe32(bw, 6);
        WriteBe16(bw, 1); // SMF Format 1 (multi-track synchronous)
        WriteBe16(bw, (ushort)tracks.Count);
        WriteBe16(bw, (ushort)arrangement.Ppqn);

        foreach (var trk in tracks)
        {
            bw.Write(Encoding.ASCII.GetBytes("MTrk"));
            WriteBe32(bw, (uint)trk.Length);
            bw.Write(trk);
        }

        bw.Flush();
        return ms.ToArray();
    }

    private static byte[] BuildTempoTrack(ExpandedArrangement arrangement)
    {
        var events = new List<(long Tick, int Order, byte[] Data)>();

        if (!string.IsNullOrWhiteSpace(arrangement.Title))
        {
            var titleBytes = Encoding.UTF8.GetBytes(arrangement.Title.Trim());
            var meta = new byte[2 + VlqLength((uint)titleBytes.Length) + titleBytes.Length];
            using var tmp = new MemoryStream();
            tmp.WriteByte(0xFF);
            tmp.WriteByte(0x03);
            WriteVlq(tmp, (uint)titleBytes.Length);
            tmp.Write(titleBytes, 0, titleBytes.Length);
            events.Add((0, 0, tmp.ToArray()));
        }

        // Time Signature Meta Event (0xFF 0x58 0x04 nn dd cc bb)
        byte dd = arrangement.BeatUnit switch
        {
            1 => 0,
            2 => 1,
            4 => 2,
            8 => 3,
            16 => 4,
            _ => 2
        };
        events.Add((0, 1, [0xFF, 0x58, 0x04, (byte)Math.Clamp(arrangement.BeatsPerBar, 1, 32), dd, 24, 8]));

        // Explicit SetTempo Meta Event (0xFF 0x51 0x03 tttttt)
        int usPerQuarter = Math.Clamp((int)Math.Round(60_000_000.0 / Math.Clamp(arrangement.Bpm, 30.0, 300.0)), 100_000, 2_000_000);
        events.Add((0, 2, [0xFF, 0x51, 0x03, (byte)((usPerQuarter >> 16) & 0xFF), (byte)((usPerQuarter >> 8) & 0xFF), (byte)(usPerQuarter & 0xFF)]));

        return EncodeTrackEvents(events);
    }

    private static byte[] BuildInstrumentTrack(SmfTrackData track)
    {
        var events = new List<(long Tick, int Order, byte[] Data)>(track.Notes.Count * 2 + 2);
        int ch = Math.Clamp(track.Channel, 0, 15);

        // Track Name Meta Event (0xFF 0x03) — exact name for MidiTemplateImporter matching!
        var nameBytes = Encoding.UTF8.GetBytes(track.Name);
        using (var tmp = new MemoryStream())
        {
            tmp.WriteByte(0xFF);
            tmp.WriteByte(0x03);
            WriteVlq(tmp, (uint)nameBytes.Length);
            tmp.Write(nameBytes, 0, nameBytes.Length);
            events.Add((0, 0, tmp.ToArray()));
        }

        // Program Change for non-drum channels
        if (ch != 9)
            events.Add((0, 1, [(byte)(0xC0 | ch), (byte)Math.Clamp(track.Program, 0, 127)]));

        foreach (var note in track.Notes)
        {
            byte pitch = (byte)Math.Clamp(note.Pitch, 0, 127);
            byte vel = (byte)Math.Clamp(note.Velocity, 1, 127);
            long start = Math.Max(0L, note.StartTick);
            long end = start + Math.Max(1L, note.DurationTicks);

            // Order: NoteOff (2) before NoteOn (3) at identical ticks to guarantee zero overlap
            events.Add((start, 3, [(byte)(0x90 | ch), pitch, vel]));
            events.Add((end, 2, [(byte)(0x80 | ch), pitch, 0x00]));
        }

        return EncodeTrackEvents(events);
    }

    private static byte[] EncodeTrackEvents(List<(long Tick, int Order, byte[] Data)> events)
    {
        events.Sort((a, b) =>
        {
            int cmp = a.Tick.CompareTo(b.Tick);
            return cmp != 0 ? cmp : a.Order.CompareTo(b.Order);
        });

        using var ms = new MemoryStream();
        long lastTick = 0;
        foreach (var (tick, _, data) in events)
        {
            long delta = Math.Max(0L, tick - lastTick);
            WriteVlq(ms, (uint)delta);
            ms.Write(data, 0, data.Length);
            lastTick = tick;
        }

        // End of Track (0xFF 0x2F 0x00)
        WriteVlq(ms, 0);
        ms.Write([0xFF, 0x2F, 0x00], 0, 3);
        return ms.ToArray();
    }

    private static void WriteBe16(BinaryWriter bw, ushort v) { bw.Write((byte)(v >> 8)); bw.Write((byte)(v & 0xFF)); }
    private static void WriteBe32(BinaryWriter bw, uint v) { bw.Write((byte)(v >> 24)); bw.Write((byte)((v >> 16) & 0xFF)); bw.Write((byte)((v >> 8) & 0xFF)); bw.Write((byte)(v & 0xFF)); }

    private static int VlqLength(uint value)
    {
        int count = 1;
        while ((value >>= 7) > 0) count++;
        return count;
    }

    private static void WriteVlq(Stream s, uint value)
    {
        Span<byte> buf = stackalloc byte[5];
        int count = 0;
        buf[count++] = (byte)(value & 0x7F);
        while ((value >>= 7) > 0) buf[count++] = (byte)((value & 0x7F) | 0x80);
        for (int i = count - 1; i >= 0; i--) s.WriteByte(buf[i]);
    }
}
