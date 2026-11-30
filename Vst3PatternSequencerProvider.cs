using System;
using System.Collections.Generic;
using System.Linq;
using NAudio.Vst3;
using NAudio.Wave;

namespace WellenEditor;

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
    private readonly object syncLock = new();

    private List<MidiNoteEvent> notes;
    private long loopFrames;
    private long loopPositionFrames;
    private int nextNoteIndex;
    private readonly List<(long OffFrame, int Pitch)> activeNoteOffs = new();

    public WaveFormat WaveFormat => midiInst.WaveFormat;
    public bool HardwareReady => true;

    private float volume = 1.0f;
    public float Volume
    {
        get => volume;
        set => volume = Math.Clamp(value, 0.0f, 3.0f);
    }

    public Vst3PatternSequencerProvider(Vst3Plugin plugin, int sampleRate, IEnumerable<MidiNoteEvent> notes, float durationSeconds)
    {
        this.plugin = plugin ?? throw new ArgumentNullException(nameof(plugin));
        this.midiInst = new Vst3MidiInstrument(plugin);
        this.sampleRate = sampleRate > 0 ? sampleRate : plugin.SampleRate;
        this.notes = notes?.OrderBy(n => n.StartSeconds).ToList() ?? new List<MidiNoteEvent>();
        this.loopFrames = Math.Max(this.sampleRate / 2, (long)(this.sampleRate * Math.Max(0.5f, durationSeconds)));
        this.loopPositionFrames = 0;
        this.nextNoteIndex = 0;
    }

    /// <summary>
    /// Ermöglicht den dynamischen Wechsel des Musters während der laufenden Wiedergabe.
    /// </summary>
    public void UpdatePattern(IEnumerable<MidiNoteEvent> newNotes, float newDurationSeconds)
    {
        lock (syncLock)
        {
            try { plugin.AllNotesOff(); } catch { }
            activeNoteOffs.Clear();
            notes = newNotes?.OrderBy(n => n.StartSeconds).ToList() ?? new List<MidiNoteEvent>();
            loopFrames = Math.Max(sampleRate / 2, (long)(sampleRate * Math.Max(0.5f, newDurationSeconds)));
            loopPositionFrames = 0;
            nextNoteIndex = 0;
        }
    }

    public int Read(Span<float> buffer)
    {
        var framesNeeded = buffer.Length / 2;
        var framesGenerated = 0;

        lock (syncLock)
        {
            while (framesGenerated < framesNeeded)
            {
                // Schleifen-Ende erreicht? Zurück zum Anfang
                if (loopPositionFrames >= loopFrames)
                {
                    try { plugin.AllNotesOff(); } catch { }
                    activeNoteOffs.Clear();
                    loopPositionFrames = 0;
                    nextNoteIndex = 0;
                }

                // Alle Noten auslösen, deren Startzeitpunkt erreicht oder überschritten ist
                while (nextNoteIndex < notes.Count && (long)(notes[nextNoteIndex].StartSeconds * sampleRate) <= loopPositionFrames)
                {
                    var n = notes[nextNoteIndex];
                    try { plugin.SendNoteOn(n.Pitch, n.Velocity, 0); } catch { }
                    var offFrame = (long)((n.StartSeconds + Math.Max(0.05, n.DurationSeconds)) * sampleRate);
                    activeNoteOffs.Add((offFrame, n.Pitch));
                    nextNoteIndex++;
                }

                // Alle abgelaufenen Noten ausschalten (NoteOff)
                for (int i = activeNoteOffs.Count - 1; i >= 0; i--)
                {
                    if (activeNoteOffs[i].OffFrame <= loopPositionFrames)
                    {
                        try { plugin.SendNoteOff(activeNoteOffs[i].Pitch, 0.0f, 0); } catch { }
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

                var targetSpan = buffer.Slice(framesGenerated * 2, framesToRead * 2);
                var samplesRead = midiInst.Read(targetSpan);
                if (samplesRead <= 0)
                {
                    targetSpan.Clear();
                    samplesRead = framesToRead * 2;
                }
                else
                {
                    // Transparenter, linearer Peak-Limiter:
                    // Verhindert jegliche Übersteuerung ("Krächzen"/Verzerrung) bei jeder Lautstärkeeinstellung und BPM.
                    float blockPeak = 0f;
                    for (int i = 0; i < samplesRead; i++)
                    {
                        var abs = Math.Abs(targetSpan[i]);
                        if (abs > blockPeak) blockPeak = abs;
                    }

                    float gain = volume;
                    if (blockPeak * gain > 0.95f)
                    {
                        gain = 0.95f / Math.Max(0.001f, blockPeak);
                    }

                    if (Math.Abs(gain - 1.0f) > 0.001f)
                    {
                        for (int i = 0; i < samplesRead; i++)
                        {
                            targetSpan[i] = Math.Clamp(targetSpan[i] * gain, -1.0f, 1.0f);
                        }
                    }
                }

                var framesRead = samplesRead / 2;
                framesGenerated += framesRead;
                loopPositionFrames += framesRead;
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
        lock (syncLock)
        {
            try { plugin.AllNotesOff(); } catch { }
            activeNoteOffs.Clear();
            loopPositionFrames = 0;
            nextNoteIndex = 0;
        }
    }
}
