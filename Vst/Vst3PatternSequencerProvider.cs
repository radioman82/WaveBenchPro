using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Threading;
using NAudio.Vst3;
using NAudio.Wave;

namespace WaveBenchPro;

/// <summary>
/// Echtzeit-Midi-Sequencer-SampleProvider für VST3-Instrumente:
/// Spielt ein musikalisches Notenmuster kontinuierlich in einer Endlosschleife ab,
/// während der Benutzer live an Reglern, Tastaturen und Presets im Plugin dreht.
/// Implementiert IHardwareReadyWaveProvider für minimale Latenz ohne Vorpufferung.
/// </summary>
public sealed class Vst3PatternSequencerProvider : ISampleProvider, IHardwareReadyWaveProvider
{
    private readonly Vst3Plugin plugin;
    private readonly Vst3MidiInstrument midiInst;
    private readonly int sampleRate;
    private readonly object pluginLock;
    private readonly object ringLock = new();
    private readonly DispatcherTimer? pumpTimer;
    private readonly float[]? ringBuffer;
    private readonly float[]? pumpChunk;
    private int ringReadPos;
    private int ringWritePos;
    private int ringCount;

    private List<MidiNoteEvent> notes;
    private double bpm;
    private long loopFrames;
    private long loopPositionFrames;
    private long transportPositionFrames;
    private int nextNoteIndex;
    private readonly List<(long OffFrame, int Pitch)> activeNoteOffs = new();
    private float smoothPeak = 0.5f;
    private volatile bool stopped;

    public WaveFormat WaveFormat => midiInst.WaveFormat;
    public bool HardwareReady => true;

    private volatile float volume = 1.0f;
    public float Volume
    {
        get => volume;
        set => volume = Math.Clamp(value, 0.0f, 3.0f);
    }

    public Vst3PatternSequencerProvider(Vst3Plugin plugin, int sampleRate, IEnumerable<MidiNoteEvent> notes, float durationSeconds, Dispatcher? uiDispatcher = null, object? pluginLockOverride = null, double bpm = 120.0)
    {
        this.plugin = plugin ?? throw new ArgumentNullException(nameof(plugin));
        this.midiInst = new Vst3MidiInstrument(plugin);
        this.sampleRate = sampleRate > 0 ? sampleRate : plugin.SampleRate;
        this.bpm = bpm > 0 && double.IsFinite(bpm) ? bpm : 120.0;
        // Externes Gate (z. B. VstPluginAccess.SyncGate): teilen sich alle Pfade
        // auf dieselbe Instanz, ist genau ein gegenseitiger Ausschluss garantiert.
        pluginLock = pluginLockOverride ?? plugin;
        this.notes = notes?.OrderBy(n => n.StartSeconds).ToList() ?? new List<MidiNoteEvent>();
        this.loopFrames = Math.Max(this.sampleRate / 2, (long)(this.sampleRate * Math.Max(0.5f, durationSeconds)));
        this.loopPositionFrames = 0;
        this.transportPositionFrames = 0;
        this.nextNoteIndex = 0;

        if (uiDispatcher is not null)
        {
            ringBuffer = new float[8192 * 2];
            pumpChunk = new float[256 * 2];
            PumpRingBuffer(targetSamples: 4096 * 2);
            pumpTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(10), DispatcherPriority.Normal, (_, _) => PumpRingBuffer(), uiDispatcher);
            pumpTimer.Start();
        }
    }

    /// <summary>
    /// Ermöglicht den dynamischen Wechsel des Musters während der laufenden Wiedergabe.
    /// </summary>
    public void UpdatePattern(IEnumerable<MidiNoteEvent> newNotes, float newDurationSeconds, double? newBpm = null)
    {
        lock (pluginLock)
        {
            try { plugin.AllNotesOff(); } catch (Exception ex) { DiagnosticsLog.TraceCatch(ex, "Vst3PatternSequencerProvider.AllNotesOff"); }
            activeNoteOffs.Clear();
            notes = newNotes?.OrderBy(n => n.StartSeconds).ToList() ?? new List<MidiNoteEvent>();
            if (newBpm.HasValue && newBpm.Value > 0 && double.IsFinite(newBpm.Value))
                bpm = newBpm.Value;
            loopFrames = Math.Max(sampleRate / 2, (long)(sampleRate * Math.Max(0.5f, newDurationSeconds)));
            loopPositionFrames = 0;
            transportPositionFrames = 0;
            nextNoteIndex = 0;
            smoothPeak = 0.5f;
        }
        if (ringBuffer is not null)
        {
            lock (ringLock) { ringReadPos = 0; ringWritePos = 0; ringCount = 0; }
            PumpRingBuffer(targetSamples: 4096 * 2);
        }
    }

    private void PumpRingBuffer(int targetSamples = 6144 * 2)
    {
        if (stopped || ringBuffer is null || pumpChunk is null) return;
        while (!stopped)
        {
            int available;
            lock (ringLock) available = ringCount;
            if (available >= targetSamples || ringBuffer.Length - available < pumpChunk.Length) break;

            var rendered = RenderInternal(pumpChunk);
            if (rendered <= 0) break;

            lock (ringLock)
            {
                for (var i = 0; i < rendered; i++)
                {
                    if (ringCount >= ringBuffer.Length) break;
                    ringBuffer[ringWritePos] = pumpChunk[i];
                    ringWritePos = (ringWritePos + 1) % ringBuffer.Length;
                    ringCount++;
                }
            }
        }
    }

    public int Read(Span<float> buffer)
    {
        if (stopped) return 0;
        if (ringBuffer is null) return RenderInternal(buffer);

        lock (ringLock)
        {
            var toCopy = Math.Min(buffer.Length, ringCount);
            for (var i = 0; i < toCopy; i++)
            {
                buffer[i] = ringBuffer[ringReadPos];
                ringReadPos = (ringReadPos + 1) % ringBuffer.Length;
            }
            ringCount -= toCopy;
            if (toCopy < buffer.Length) buffer.Slice(toCopy).Clear();
        }
        return buffer.Length;
    }

    private int RenderInternal(Span<float> buffer)
    {
        if (stopped) return 0;
        var framesNeeded = buffer.Length / 2;
        var framesGenerated = 0;

        lock (pluginLock)
        {
            if (stopped) return 0;
            while (framesGenerated < framesNeeded)
            {
                // Schleifen-Ende erreicht? Zurück zum Anfang
                if (loopPositionFrames >= loopFrames)
                {
                    if (notes.Count > 0)
                    {
                        try { plugin.AllNotesOff(); } catch (Exception ex) { DiagnosticsLog.TraceCatch(ex, "Vst3PatternSequencerProvider.AllNotesOff"); }
                    }
                    activeNoteOffs.Clear();
                    loopPositionFrames = 0;
                    nextNoteIndex = 0;
                }

                // Alle Noten auslösen, deren Startzeitpunkt erreicht oder überschritten ist
                while (nextNoteIndex < notes.Count && (long)(notes[nextNoteIndex].StartSeconds * sampleRate) <= loopPositionFrames)
                {
                    var n = notes[nextNoteIndex];
                    try { plugin.SendNoteOn(n.Pitch, n.Velocity, 0); } catch (Exception ex) { DiagnosticsLog.TraceCatch(ex, "Vst3PatternSequencerProvider.SendNoteOn"); }
                    var offFrame = (long)((n.StartSeconds + Math.Max(0.05, n.DurationSeconds)) * sampleRate);
                    activeNoteOffs.Add((offFrame, n.Pitch));
                    nextNoteIndex++;
                }

                // Alle abgelaufenen Noten ausschalten (NoteOff)
                for (int i = activeNoteOffs.Count - 1; i >= 0; i--)
                {
                    if (activeNoteOffs[i].OffFrame <= loopPositionFrames)
                    {
                        try { plugin.SendNoteOff(activeNoteOffs[i].Pitch, 0.0f, 0); } catch (Exception ex) { DiagnosticsLog.TraceCatch(ex, "Vst3PatternSequencerProvider.SendNoteOff"); }
                        activeNoteOffs.RemoveAt(i);
                    }
                }

                // Berechnen, wie viele Frames bis zum nächsten MIDI-Event gerendert werden können
                long framesUntilNextEvent = loopFrames - loopPositionFrames;

                if (nextNoteIndex < notes.Count)
                {
                    long framesToNextNote = (long)(notes[nextNoteIndex].StartSeconds * sampleRate) - loopPositionFrames;
                    if (framesToNextNote > 0 && framesToNextNote < framesUntilNextEvent)
                    {
                        framesUntilNextEvent = framesToNextNote;
                    }
                }

                foreach (var off in activeNoteOffs)
                {
                    long framesToOff = off.OffFrame - loopPositionFrames;
                    if (framesToOff > 0 && framesToOff < framesUntilNextEvent)
                    {
                        framesUntilNextEvent = framesToOff;
                    }
                }

                // Wenn direkt ein Event ansteht, Events in der Schleife abarbeiten
                if (framesUntilNextEvent <= 0)
                {
                    framesUntilNextEvent = 1;
                }

                var framesToRead = (int)Math.Min(framesNeeded - framesGenerated, framesUntilNextEvent);
                framesToRead = Math.Min(framesToRead, 256); // Kurze Puffergrößen für sofortige GUI-Reaktion

                // Keep host transport advancing monotonically in PluginTransport mode (no notes),
                // or loop-locked when driving external MIDI notes, so internal sequencers never stutter.
                long ctxSamples = notes.Count == 0 ? transportPositionFrames : loopPositionFrames;
                double musicBeats = (ctxSamples / (double)sampleRate) * (bpm / 60.0);
                var ctx = new Vst3MusicalContext
                {
                    IsPlaying = true,
                    ProjectTimeSamples = ctxSamples,
                    ProjectTimeMusic = musicBeats,
                    BarPositionMusic = Math.Floor(musicBeats / 4.0) * 4.0,
                    Tempo = bpm,
                    TimeSigNumerator = 4,
                    TimeSigDenominator = 4
                };
                try { plugin.SetMusicalContext(in ctx); } catch (Exception ex) { DiagnosticsLog.TraceCatch(ex, "Vst3PatternSequencerProvider.SetMusicalContext"); }

                var targetSpan = buffer.Slice(framesGenerated * 2, framesToRead * 2);
                var samplesRead = midiInst.Read(targetSpan);
                if (samplesRead <= 0)
                {
                    targetSpan.Clear();
                    samplesRead = framesToRead * 2;
                }
                else
                {
                    // Transparente automatische Pegelangleichung (Auto-Leveling) + Peak-Limiter:
                    // Gleicht die Lautstärke unterschiedlich lauter VSTi-Presets harmonisch an,
                    // sodass leisere Synths gut hörbar sind und lautere Synths nicht übersteuern.
                    float blockPeak = 0f;
                    for (int i = 0; i < samplesRead; i++)
                    {
                        var abs = Math.Abs(targetSpan[i]);
                        if (abs > blockPeak) blockPeak = abs;
                    }

                    if (blockPeak > 0.005f)
                    {
                        if (blockPeak > smoothPeak)
                            smoothPeak = smoothPeak * 0.7f + blockPeak * 0.3f;
                        else
                            smoothPeak = Math.Max(0.04f, smoothPeak * 0.995f);
                    }

                    // Zielpegel ca. 0.82 (entspricht ca. -1.7 dBFS, harmonisch zum gerenderten Clip)
                    float targetGain = (0.82f / Math.Max(0.05f, smoothPeak)) * volume;
                    targetGain = Math.Clamp(targetGain, 0.2f, 4.5f);

                    // Peak-Limiter: Verhindert jegliche Übersteuerung
                    if (blockPeak * targetGain > 0.95f)
                    {
                        targetGain = 0.95f / Math.Max(0.001f, blockPeak);
                    }

                    if (Math.Abs(targetGain - 1.0f) > 0.001f)
                    {
                        for (int i = 0; i < samplesRead; i++)
                        {
                            targetSpan[i] = Math.Clamp(targetSpan[i] * targetGain, -1.0f, 1.0f);
                        }
                    }
                }

                var framesRead = samplesRead / 2;
                framesGenerated += framesRead;
                loopPositionFrames += framesRead;
                transportPositionFrames += framesRead;
            }
        }

        return framesGenerated * 2;
    }

    public int Read(float[] buffer, int offset, int count)
    {
        return Read(buffer.AsSpan(offset, count));
    }

    public void Stop()
    {
        stopped = true;
        try { pumpTimer?.Stop(); } catch (Exception ex) { DiagnosticsLog.TraceCatch(ex, "Vst3PatternSequencerProvider.Stop.Timer"); }
        if (ringBuffer is not null)
        {
            lock (ringLock) { ringReadPos = 0; ringWritePos = 0; ringCount = 0; }
        }
        lock (pluginLock)
        {
            try { plugin.AllNotesOff(); } catch (Exception ex) { DiagnosticsLog.TraceCatch(ex, "Vst3PatternSequencerProvider.AllNotesOff"); }
            var stoppedCtx = new Vst3MusicalContext
            {
                IsPlaying = false,
                ProjectTimeSamples = 0,
                ProjectTimeMusic = 0.0,
                BarPositionMusic = 0.0,
                Tempo = bpm,
                TimeSigNumerator = 4,
                TimeSigDenominator = 4
            };
            try { plugin.SetMusicalContext(in stoppedCtx); } catch (Exception ex) { DiagnosticsLog.TraceCatch(ex, "Vst3PatternSequencerProvider.Stop.SetMusicalContext"); }
            activeNoteOffs.Clear();
            loopPositionFrames = 0;
            transportPositionFrames = 0;
            nextNoteIndex = 0;
            smoothPeak = 0.5f;
        }
    }
}