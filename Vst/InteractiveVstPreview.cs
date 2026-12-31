using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using NAudio.Midi;
using NAudio.Wave;

namespace WaveBenchPro;

/// <summary>
/// Echtzeit-Live-Vorschau für VST3-Instrumente direkt im Audio-Thread (MMCSS "Pro Audio"):
/// Vermeidet DispatcherTimer-Jitter, UI-Repaint-Aussetzer und doppelte Ringpuffer-Latenz.
/// MIDI-Callbacks legen Events lock-frei in die Queue; das Rendering erfolgt in feinen 256-Sample-Blöcken.
/// </summary>
internal sealed class InteractiveVstPreview : ISampleProvider, IWaveProvider, IHardwareReadyWaveProvider, IDisposable
{
    private const int SubBlockFrames = 128;
    private readonly IMidiInstrument instrument;
    private LiveMidiInstrument live;
    private readonly object renderGate;
    private readonly object recordGate = new();
    private readonly List<MidiNoteEvent> recordedNotes = new();
    private readonly Dictionary<int, (double StartSec, float Velocity)> activeRecordNotes = new();
    private readonly Stopwatch recordWatch = new();
    private long firstNoteTicks = -1;
    private volatile bool isRecordingMidi;
    private volatile bool disposed;
    private MidiIn? input;
    private int? inputDevice;
    private readonly float[] renderBuffer;
    private readonly int inputChannels;
    private LiveInstrumentTake? audioTake;
    private long recordFrames;
    private bool useAudioClock;
    private Exception? lastError;
    private float currentVolume = 1;
    private float monitorLeft = 1, monitorRight = 1;
    // Written by the UI thread, read on the RT audio thread in Read: volatile
    // backing fields give cross-thread visibility without locking the RT path.
    private volatile MultitrackTrack? monitorTrack;
    private volatile MultitrackProject? monitorProject;
    private volatile float volume = 1;
    internal MultitrackTrack? MonitorTrack { get => monitorTrack; set => monitorTrack = value; }
    internal MultitrackProject? MonitorProject { get => monitorProject; set => monitorProject = value; }

    public bool IsRecordingMidi => isRecordingMidi;

    public WaveFormat WaveFormat { get; }
    internal Exception? LastError => Volatile.Read(ref lastError);
    public bool HardwareReady => true;
    public float Volume { get => volume; set => volume = value; }
    public event Action<Exception>? Failed;

    public InteractiveVstPreview(IMidiInstrument instrument, Dispatcher _, object? renderGateOverride = null)
    {
        this.instrument = instrument;
        live = new LiveMidiInstrument(instrument);
        // Externe Gate (z. B. VstPluginAccess.SyncGate): alle Zugriffspfade auf
        // dieselbe Plugin-Instanz teilen dann genau einen gegenseitigen Ausschluss.
        renderGate = renderGateOverride ?? new object();
        inputChannels = instrument.WaveFormat.Channels;
        renderBuffer = new float[SubBlockFrames * inputChannels];
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(instrument.WaveFormat.SampleRate, 2);
    }

    public void SetInput(int? device)
    {
        if (inputDevice == device && (input is not null || !device.HasValue)) return;
        if (input is not null)
        {
            input.MessageReceived -= OnMidi;
            try { input.Stop(); } finally { input.Dispose(); input = null; inputDevice = null; }
        }
        Panic();
        if (device.HasValue)
        {
            var next = new MidiIn(device.Value);
            try { next.MessageReceived += OnMidi; next.Start(); input = next; inputDevice = device; }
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
        Volatile.Read(ref live).Send(message);
        if (isRecordingMidi) RecordMidiEvent(message);
    }

    public void StartMidiRecording(bool anchorToFirstNote = true, bool audioClock = false)
    {
        lock (recordGate)
        {
            recordedNotes.Clear();
            activeRecordNotes.Clear();
            recordWatch.Restart();
            useAudioClock = audioClock;
            Interlocked.Exchange(ref recordFrames, 0);
            firstNoteTicks = anchorToFirstNote ? -1 : Stopwatch.GetTimestamp();
            isRecordingMidi = true;
        }
    }

    public IReadOnlyList<MidiNoteEvent> StopMidiRecording()
    {
        lock (recordGate)
        {
            isRecordingMidi = false;
            var nowSec = useAudioClock ? Interlocked.Read(ref recordFrames) / (double)WaveFormat.SampleRate : firstNoteTicks >= 0
                ? (Stopwatch.GetTimestamp() - firstNoteTicks) / (double)Stopwatch.Frequency
                : 0.0;
            foreach (var kv in activeRecordNotes)
            {
                var dur = Math.Max(useAudioClock ? 1d / WaveFormat.SampleRate : 0.05, nowSec - kv.Value.StartSec);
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
                var startSec = useAudioClock ? Interlocked.Read(ref recordFrames) / (double)WaveFormat.SampleRate
                    : Math.Max(0.0, (nowTicks - firstNoteTicks) / (double)Stopwatch.Frequency);
                var vel = Math.Clamp(note.Velocity / 127f, 0.05f, 1.0f);
                if (activeRecordNotes.TryGetValue(pitch, out var previous))
                    recordedNotes.Add(new MidiNoteEvent(pitch, previous.Velocity, previous.StartSec,
                        Math.Max(useAudioClock ? 1d / WaveFormat.SampleRate : 0.05, startSec - previous.StartSec)));
                activeRecordNotes[pitch] = (startSec, vel);
            }
            else if (note.CommandCode == MidiCommandCode.NoteOff || (note.CommandCode == MidiCommandCode.NoteOn && note.Velocity == 0))
            {
                if (firstNoteTicks < 0 || !activeRecordNotes.Remove(pitch, out var started)) return;
                var now = useAudioClock ? Interlocked.Read(ref recordFrames) / (double)WaveFormat.SampleRate
                    : (nowTicks - firstNoteTicks) / (double)Stopwatch.Frequency;
                var endSec = Math.Max(started.StartSec + (useAudioClock ? 1d / WaveFormat.SampleRate : 0.05), now);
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
            // LiveMidiInstrument.AllSoundOff only queues CC120. Instruments may
            // ignore that controller, and old queued note-ons can restart notes.
            // Discard the old event queue and use the instrument's real panic
            // under the same gate as rendering/native state operations.
            Interlocked.Exchange(ref live, new LiveMidiInstrument(instrument));
            for (var channel = 1; channel <= 16; channel++)
                instrument.ProcessMidiEvent(new ControlChangeEvent(0, channel, (MidiController)64, 0));
            instrument.AllSoundOff();
        }
    }

    internal void StartAudioRecording(LiveInstrumentTake take)
    {
        lock (renderGate)
        {
            if (audioTake is not null) throw new InvalidOperationException("Eine Liveaufnahme läuft bereits.");
            StartMidiRecording(anchorToFirstNote: false, audioClock: true);
            audioTake = take;
        }
    }

    internal LiveInstrumentTake? DetachAudioRecording()
    {
        lock (renderGate) { var take = audioTake; audioTake = null; return take; }
    }

    internal T WithRenderGate<T>(Func<T> action) { lock (renderGate) return action(); }

    internal void Pump()
    {
        if (disposed) return;
        lock (renderGate)
        {
            if (disposed) return;
            live.Read(renderBuffer);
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
                var offset = 0;
                while (offset + 1 < buffer.Length)
                {
                    var frames = Math.Min(SubBlockFrames, (buffer.Length - offset) / 2);
                    var raw = renderBuffer.AsSpan(0, frames * inputChannels);
                    var read = live.Read(raw);
                    if (read < raw.Length) raw[Math.Max(0, read)..].Clear();
                    var slice = buffer.Slice(offset, frames * 2);
                    var targetVolume = float.IsFinite(Volume) ? Math.Clamp(Volume, 0, 3) : 1;
                    var step = 1f / Math.Max(1, WaveFormat.SampleRate / 200); // 5 ms, no abrupt UI gain jumps.
                    for (var frame = 0; frame < frames; frame++)
                    {
                        currentVolume += Math.Clamp(targetVolume - currentVolume, -step, step);
                        var left = raw[frame * inputChannels] * currentVolume;
                        var right = raw[frame * inputChannels + (inputChannels > 1 ? 1 : 0)] * currentVolume;
                        slice[frame * 2] = float.IsFinite(left) ? left : 0;
                        slice[frame * 2 + 1] = float.IsFinite(right) ? right : 0;
                    }
                    audioTake?.Append(slice);
                    var leftGain = 1f; var rightGain = 1f;
                    if (MonitorTrack is { } track)
                    {
                        var anySolo = false;
                        if (MonitorProject is { } project)
                            for (var index = 0; index < project.Tracks.Count; index++) anySolo |= project.Tracks[index].Solo;
                        var gain = track.Muted || anySolo && !track.Solo ? 0 : (float)track.Gain;
                        var pan = (float)track.Pan;
                        leftGain = gain * (pan > 0 ? 1 - pan : 1);
                        rightGain = gain * (pan < 0 ? 1 + pan : 1);
                    }
                    for (var frame = 0; frame < frames; frame++)
                    {
                        monitorLeft += Math.Clamp(leftGain - monitorLeft, -step, step);
                        monitorRight += Math.Clamp(rightGain - monitorRight, -step, step);
                        slice[frame * 2] *= monitorLeft; slice[frame * 2 + 1] *= monitorRight;
                    }
                    if (isRecordingMidi) Interlocked.Add(ref recordFrames, frames);
                    offset += frames * 2;
                }
                if (offset < buffer.Length) buffer[offset..].Clear();
            }
        }
        catch (Exception ex)
        {
            buffer.Clear();
            Volatile.Write(ref lastError, ex);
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
        try { SetInput(null); } catch (Exception ex) { DiagnosticsLog.TraceCatch(ex, "InteractiveVstPreview.Dispose.SetInput"); }
        lock (renderGate)
        {
            try { instrument.AllSoundOff(); }
            finally { (instrument as IDisposable)?.Dispose(); }
        }
    }
}