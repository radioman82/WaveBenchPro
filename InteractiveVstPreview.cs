using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using NAudio.Midi;
using NAudio.Wave;

namespace WellenEditor;

/// <summary>
/// Echtzeit-Live-Vorschau für VST3-Instrumente direkt im Audio-Thread (MMCSS "Pro Audio"):
/// Vermeidet DispatcherTimer-Jitter, UI-Repaint-Aussetzer und doppelte Ringpuffer-Latenz.
/// MIDI-Callbacks legen Events lock-frei in die Queue; das Rendering erfolgt in feinen 256-Sample-Blöcken.
/// </summary>
internal sealed class InteractiveVstPreview : ISampleProvider, IWaveProvider, IHardwareReadyWaveProvider, IDisposable
{
    private const int SubBlockFloats = 1024;
    private readonly IMidiInstrument instrument;
    private readonly LiveMidiInstrument live;
    private readonly object renderGate = new();
    private readonly object recordGate = new();
    private readonly List<MidiNoteEvent> recordedNotes = new();
    private readonly Dictionary<int, (double StartSec, float Velocity)> activeRecordNotes = new();
    private readonly Stopwatch recordWatch = new();
    private long firstNoteTicks = -1;
    private volatile bool isRecordingMidi;
    private volatile bool disposed;
    private MidiIn? input;

    public bool IsRecordingMidi => isRecordingMidi;

    public WaveFormat WaveFormat => instrument.WaveFormat;
    public bool HardwareReady => true;
    public float Volume { get; set; } = 1;
    public event Action<Exception>? Failed;

    public InteractiveVstPreview(IMidiInstrument instrument, Dispatcher _)
    {
        this.instrument = instrument;
        live = new LiveMidiInstrument(instrument);
    }

    public void SetInput(int? device)
    {
        if (input is not null)
        {
            input.MessageReceived -= OnMidi;
            try { input.Stop(); } finally { input.Dispose(); input = null; }
        }
        Panic();
        if (device.HasValue)
        {
            var next = new MidiIn(device.Value);
            try { next.MessageReceived += OnMidi; next.Start(); input = next; }
            catch { next.MessageReceived -= OnMidi; next.Dispose(); throw; }
        }
    }

    private void OnMidi(object? sender, MidiInMessageEventArgs e)
    {
        SendMidi(e.MidiEvent);
    }

    internal void SendMidi(MidiEvent? message)
    {
        if (disposed || message is null) return;
        live.Send(message);
        if (isRecordingMidi) RecordMidiEvent(message);
    }

    public void StartMidiRecording(bool anchorToFirstNote = true)
    {
        lock (recordGate)
        {
            recordedNotes.Clear();
            activeRecordNotes.Clear();
            recordWatch.Restart();
            firstNoteTicks = anchorToFirstNote ? -1 : Stopwatch.GetTimestamp();
            isRecordingMidi = true;
        }
    }

    public IReadOnlyList<MidiNoteEvent> StopMidiRecording()
    {
        lock (recordGate)
        {
            isRecordingMidi = false;
            var nowSec = firstNoteTicks >= 0
                ? (Stopwatch.GetTimestamp() - firstNoteTicks) / (double)Stopwatch.Frequency
                : 0.0;
            foreach (var kv in activeRecordNotes)
            {
                var dur = Math.Max(0.05, nowSec - kv.Value.StartSec);
                recordedNotes.Add(new MidiNoteEvent(kv.Key, kv.Value.Velocity, kv.Value.StartSec, dur));
            }
            activeRecordNotes.Clear();
            recordedNotes.Sort((a, b) => a.StartSeconds.CompareTo(b.StartSeconds));
            return recordedNotes.ToArray();
        }
    }

    private void RecordMidiEvent(MidiEvent message)
    {
        if (message is not NoteEvent note) return;
        var nowTicks = Stopwatch.GetTimestamp();
        lock (recordGate)
        {
            if (!isRecordingMidi) return;
            var pitch = Math.Clamp(note.NoteNumber, 0, 127);
            var isNoteOn = note.CommandCode == MidiCommandCode.NoteOn && note.Velocity > 0;
            if (isNoteOn)
            {
                if (firstNoteTicks < 0) firstNoteTicks = nowTicks;
                var startSec = Math.Max(0.0, (nowTicks - firstNoteTicks) / (double)Stopwatch.Frequency);
                var vel = Math.Clamp(note.Velocity / 127f, 0.05f, 1.0f);
                activeRecordNotes[pitch] = (startSec, vel);
            }
            else if (note.CommandCode == MidiCommandCode.NoteOff || (note.CommandCode == MidiCommandCode.NoteOn && note.Velocity == 0))
            {
                if (firstNoteTicks < 0 || !activeRecordNotes.Remove(pitch, out var started)) return;
                var endSec = Math.Max(started.StartSec + 0.05, (nowTicks - firstNoteTicks) / (double)Stopwatch.Frequency);
                recordedNotes.Add(new MidiNoteEvent(pitch, started.Velocity, started.StartSec, endSec - started.StartSec));
            }
        }
    }

    public void Panic()
    {
        if (disposed) return;
        lock (renderGate)
        {
            if (disposed) return;
            live.AllSoundOff();
        }
    }

    internal void Pump()
    {
        if (disposed) return;
        lock (renderGate)
        {
            if (disposed) return;
            Span<float> scratch = stackalloc float[SubBlockFloats];
            live.Read(scratch);
        }
    }

    public int Read(Span<float> buffer)
    {
        if (disposed)
        {
            buffer.Clear();
            return buffer.Length;
        }
        try
        {
            lock (renderGate)
            {
                if (disposed)
                {
                    buffer.Clear();
                    return buffer.Length;
                }
                var vol = Math.Clamp(Volume, 0, 3);
                var offset = 0;
                while (offset < buffer.Length)
                {
                    var len = Math.Min(SubBlockFloats, buffer.Length - offset);
                    var slice = buffer.Slice(offset, len);
                    var read = live.Read(slice);
                    if (read < len)
                        slice.Slice(Math.Max(0, read)).Clear();
                    for (var i = 0; i < len; i++)
                    {
                        var value = slice[i] * vol;
                        slice[i] = float.IsFinite(value) ? Math.Clamp(value, -0.95f, 0.95f) : 0;
                    }
                    offset += len;
                }
            }
        }
        catch (Exception ex)
        {
            buffer.Clear();
            Failed?.Invoke(ex);
        }
        return buffer.Length;
    }

    public int Read(float[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public int Read(Span<byte> buffer) => Read(MemoryMarshal.Cast<byte, float>(buffer)) * sizeof(float);

    public int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        try { SetInput(null); } catch { }
        lock (renderGate)
        {
            try { instrument.AllSoundOff(); }
            finally { (instrument as IDisposable)?.Dispose(); }
        }
    }
}
