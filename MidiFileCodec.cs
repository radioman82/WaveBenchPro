using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace WellenEditor;

/// <summary>
/// Lightweight Standard MIDI File (SMF Format 0/1) reader and writer for VSTi sequences.
/// </summary>
public static class MidiFileCodec
{
    public static void Write(string path, IReadOnlyList<MidiNoteEvent> notes, double bpm = 120.0, int ppqn = 480)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(notes);
        if (bpm <= 0) throw new ArgumentOutOfRangeException(nameof(bpm));
        if (ppqn <= 0) throw new ArgumentOutOfRangeException(nameof(ppqn));

        var events = new List<(long Tick, byte[] Data)>();
        var usPerQuarter = (int)Math.Round(60_000_000.0 / bpm);
        events.Add((0, [(byte)0xFF, 0x51, 0x03, (byte)((usPerQuarter >> 16) & 0xFF), (byte)((usPerQuarter >> 8) & 0xFF), (byte)(usPerQuarter & 0xFF)]));

        foreach (var note in notes)
        {
            var pitch = (byte)Math.Clamp(note.Pitch, 0, 127);
            var vel = (byte)Math.Clamp((int)Math.Round(note.Velocity * 127.0), 1, 127);
            var beatsPerSecond = bpm / 60.0;
            var startTick = Math.Max(0L, (long)Math.Round(note.StartSeconds * beatsPerSecond * ppqn));
            var endTick = Math.Max(startTick + 1, (long)Math.Round((note.StartSeconds + Math.Max(0.01, note.DurationSeconds)) * beatsPerSecond * ppqn));
            events.Add((startTick, [0x90, pitch, vel]));
            events.Add((endTick, [0x80, pitch, 0x00]));
        }

        events.Sort((a, b) => a.Tick.CompareTo(b.Tick));

        using var trackMs = new MemoryStream();
        long lastTick = 0;
        foreach (var ev in events)
        {
            WriteVlq(trackMs, (uint)(ev.Tick - lastTick));
            trackMs.Write(ev.Data, 0, ev.Data.Length);
            lastTick = ev.Tick;
        }
        WriteVlq(trackMs, 0);
        trackMs.Write([0xFF, 0x2F, 0x00], 0, 3);
        var trackBytes = trackMs.ToArray();

        using var fs = File.Create(path);
        using var bw = new BinaryWriter(fs, Encoding.ASCII, leaveOpen: false);
        bw.Write(Encoding.ASCII.GetBytes("MThd"));
        WriteBe32(bw, 6);
        WriteBe16(bw, 0); // Format 0
        WriteBe16(bw, 1); // 1 track
        WriteBe16(bw, (ushort)ppqn);

        bw.Write(Encoding.ASCII.GetBytes("MTrk"));
        WriteBe32(bw, (uint)trackBytes.Length);
        bw.Write(trackBytes);
    }

    public static (IReadOnlyList<MidiNoteEvent> Notes, double Bpm) Read(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var bytes = File.ReadAllBytes(path);
        return Parse(bytes);
    }

    public static (IReadOnlyList<MidiNoteEvent> Notes, double Bpm) Parse(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        if (bytes.Length < 14 || Encoding.ASCII.GetString(bytes, 0, 4) != "MThd")
            throw new InvalidDataException("Ungültiger MIDI-Header (MThd erwartet).");

        var headerLen = ReadBe32(bytes, 4);
        var trackCount = ReadBe16(bytes, 10);
        var division = ReadBe16(bytes, 12);
        if ((division & 0x8000) != 0) throw new NotSupportedException("SMPTE-MIDI-Timing wird nicht unterstützt.");
        int ppqn = Math.Max(1, (int)division);

        int pos = 8 + (int)headerLen;
        double bpm = 120.0;
        var notes = new List<MidiNoteEvent>();

        for (int t = 0; t < trackCount && pos + 8 <= bytes.Length; t++)
        {
            var chunkId = Encoding.ASCII.GetString(bytes, pos, 4);
            var chunkLen = (int)ReadBe32(bytes, pos + 4);
            pos += 8;
            if (pos + chunkLen > bytes.Length) break;
            if (chunkId != "MTrk") { pos += chunkLen; continue; }

            var end = pos + chunkLen;
            long tick = 0;
            byte runningStatus = 0;
            var active = new Dictionary<(int Channel, int Pitch), (long StartTick, float Velocity)>();

            while (pos < end)
            {
                tick += ReadVlq(bytes, ref pos, end);
                if (pos >= end) break;

                byte status = bytes[pos];
                if (status < 0x80)
                {
                    if (runningStatus == 0) throw new InvalidDataException("Ungültiger MIDI Running-Status.");
                    status = runningStatus;
                }
                else
                {
                    pos++;
                    if (status < 0xF0) runningStatus = status;
                }

                if (status == 0xFF) // Meta
                {
                    if (pos >= end) break;
                    var metaType = bytes[pos++];
                    var len = (int)ReadVlq(bytes, ref pos, end);
                    if (metaType == 0x51 && len == 3 && pos + 3 <= end)
                    {
                        var us = (bytes[pos] << 16) | (bytes[pos + 1] << 8) | bytes[pos + 2];
                        if (us > 0) bpm = 60_000_000.0 / us;
                    }
                    pos += len;
                }
                else if (status == 0xF0 || status == 0xF7) // SysEx
                {
                    var len = (int)ReadVlq(bytes, ref pos, end);
                    pos += len;
                }
                else
                {
                    var cmd = status & 0xF0;
                    var ch = status & 0x0F;
                    if (cmd == 0xC0 || cmd == 0xD0)
                    {
                        pos += 1;
                    }
                    else
                    {
                        if (pos + 1 >= end) break;
                        var d1 = bytes[pos++];
                        var d2 = bytes[pos++];
                        if (cmd == 0x90 && d2 > 0)
                        {
                            active[(ch, d1)] = (tick, d2 / 127.0f);
                        }
                        else if (cmd == 0x80 || (cmd == 0x90 && d2 == 0))
                        {
                            if (active.Remove((ch, d1), out var start))
                            {
                                var secPerTick = 60.0 / (bpm * ppqn);
                                var startSec = start.StartTick * secPerTick;
                                var durSec = Math.Max(0.02, (tick - start.StartTick) * secPerTick);
                                notes.Add(new MidiNoteEvent(d1, start.Velocity, startSec, durSec));
                            }
                        }
                    }
                }
            }

            foreach (var kv in active)
            {
                notes.Add(new MidiNoteEvent(kv.Key.Pitch, kv.Value.Velocity, kv.Value.StartTick * (60.0 / (bpm * ppqn)), 0.5));
            }
            pos = end;
        }

        notes.Sort((a, b) => a.StartSeconds.CompareTo(b.StartSeconds));
        return (notes, bpm);
    }

    private static void WriteBe16(BinaryWriter bw, ushort v) { bw.Write((byte)(v >> 8)); bw.Write((byte)(v & 0xFF)); }
    private static void WriteBe32(BinaryWriter bw, uint v) { bw.Write((byte)(v >> 24)); bw.Write((byte)((v >> 16) & 0xFF)); bw.Write((byte)((v >> 8) & 0xFF)); bw.Write((byte)(v & 0xFF)); }
    private static ushort ReadBe16(byte[] b, int p) => (ushort)((b[p] << 8) | b[p + 1]);
    private static uint ReadBe32(byte[] b, int p) => (uint)((b[p] << 24) | (b[p + 1] << 16) | (b[p + 2] << 8) | b[p + 3]);

    private static void WriteVlq(Stream s, uint value)
    {
        Span<byte> buf = stackalloc byte[5];
        int count = 0;
        buf[count++] = (byte)(value & 0x7F);
        while ((value >>= 7) > 0) buf[count++] = (byte)((value & 0x7F) | 0x80);
        for (int i = count - 1; i >= 0; i--) s.WriteByte(buf[i]);
    }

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
