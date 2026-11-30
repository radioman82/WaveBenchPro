using System;
using NAudio.Vst3;
using NAudio.Wave;
using System.IO;
using System.Threading;

namespace WellenEditor;

/// <summary>Rendert ein VST3-Plugin offline über einen Sample-Block (Datei oder Auswahl).</summary>
public static class Vst3OfflineRenderer
{
    private const int BlockSize = 4096;
    private const long MaxVstRenderWorkingBytes = 256L * 1024 * 1024;

    /// <summary>
    /// Liefert die bearbeiteten Samples in der Kanalanzahl der Quelle zurück.
    /// Der Host rechnet intern stereo; Mono-Spuren werden auf Stereo hoch- und danach
    /// mit einem Mittelwert beider Plugin-Ausgänge wieder auf Mono zurückgerechnet.
    /// </summary>
    public static float[] Render(Vst3EffectDescriptor descriptor, ISampleProvider source, int sampleRate, int sourceChannels, int frames, byte[]? state = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        ArgumentNullException.ThrowIfNull(source);
        if (frames <= 0) return Array.Empty<float>();
        if (sourceChannels is < 1 or > 2) throw new ArgumentOutOfRangeException(nameof(sourceChannels), "Nur Mono und Stereo werden unterstützt.");
        var rate = sampleRate > 0 ? sampleRate : source.WaveFormat.SampleRate;
        if (source.WaveFormat.Channels != sourceChannels || source.WaveFormat.SampleRate != rate)
            throw new ArgumentException("Quellformat, Kanalzahl und VST-Hostformat müssen übereinstimmen.", nameof(source));
        var stereoSampleCount = checked(frames * 2);
        var resultSampleCount = checked(frames * sourceChannels);
        var workingBytes = checked((long)frames * sizeof(float) * (sourceChannels == 2 ? 4 : 5));
        if (workingBytes > MaxVstRenderWorkingBytes)
            throw new NotSupportedException("Der VST3-Render überschreitet das Speicherlimit von 256 MiB.");

        var stereo = ReadStereoInput(source, rate, sourceChannels, frames, cancellationToken);

        using var module = Vst3Module.Load(descriptor.Path);
        var classInfo = Vst3EffectCatalog.ResolveClassInfo(module, descriptor.ClassInfo.ClassId);
        using var plugin = module.CreatePlugin(classInfo, rate, BlockSize);
        if (state != null && state.Length > 0)
            plugin.LoadState(state);
        var effect = new Vst3EffectSampleProvider(
            new ArraySampleProvider(stereo, WaveFormat.CreateIeeeFloatWaveFormat(rate, 2)),
            plugin)
        {
            RenderTail = true,
            MaxTailDuration = TimeSpan.FromSeconds(2),
            CompensateLatency = true
        };

        var resultStereo = sourceChannels == 2 ? new float[resultSampleCount] : new float[stereoSampleCount];
        var output = new float[BlockSize * 2];
        var renderedSamples = 0;
        while (renderedSamples < stereoSampleCount)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = effect.Read(output.AsSpan(0, Math.Min(output.Length, stereoSampleCount - renderedSamples)));
            if (count <= 0) break;
            if (count > Math.Min(output.Length, stereoSampleCount - renderedSamples))
                throw new InvalidDataException("Das VST3-Plugin meldete mehr Samples als angefordert.");
            if (count % 2 != 0) throw new InvalidDataException("Das VST3-Plugin lieferte einen unvollständigen Stereo-Frame.");
            output.AsSpan(0, count).CopyTo(resultStereo.AsSpan(renderedSamples));
            renderedSamples += count;
        }
        if (renderedSamples != stereoSampleCount)
            throw new EndOfStreamException($"Das VST3-Plugin lieferte nur {renderedSamples / 2} von {frames} benötigten Frames.");

        if (sourceChannels == 2) return resultStereo;
        var result = new float[resultSampleCount];
        for (var frame = 0; frame < frames; frame++)
        {
            for (var channel = 0; channel < sourceChannels; channel++)
            {
                var leftIndex = frame * 2;
                var rightIndex = leftIndex + 1;
                var left = resultStereo[leftIndex];
                var right = resultStereo[rightIndex];
                result[frame * sourceChannels + channel] = sourceChannels == 1
                    ? (left + right) * 0.5f
                    : channel == 0 ? left : right;
            }
        }
        return result;
    }

    internal static float[] ReadStereoInput(ISampleProvider source, int rate, int sourceChannels, int frames, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (sourceChannels is < 1 or > 2) throw new ArgumentOutOfRangeException(nameof(sourceChannels));
        if (frames <= 0) return Array.Empty<float>();
        var stereoSampleCount = checked(frames * 2);
        if (source.WaveFormat.Channels != sourceChannels || source.WaveFormat.SampleRate != rate)
            throw new ArgumentException("Quellformat, Kanalzahl und VST-Hostformat müssen übereinstimmen.", nameof(source));

        var stereo = new float[stereoSampleCount];
        var input = new float[BlockSize * sourceChannels];
        var writtenFrames = 0;
        while (writtenFrames < frames)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var wantedSamples = Math.Min((frames - writtenFrames) * sourceChannels, input.Length);
            var filled = 0;
            while (filled < wantedSamples)
            {
                var read = source.Read(input.AsSpan(filled, wantedSamples - filled));
                if (read <= 0) break;
                if (read > wantedSamples - filled) throw new InvalidDataException("Der SampleProvider meldete mehr Samples als angefordert.");
                filled += read;
            }
            if (filled != wantedSamples)
                throw new EndOfStreamException(filled % sourceChannels != 0
                    ? "Der SampleProvider endete mitten in einem Audioframe."
                    : $"Der SampleProvider lieferte nur {writtenFrames + filled / sourceChannels} von {frames} angeforderten Frames.");
            var readFrames = filled / sourceChannels;
            for (var frame = 0; frame < readFrames; frame++)
            {
                var target = (writtenFrames + frame) * 2;
                if (sourceChannels == 1)
                {
                    stereo[target] = input[frame];
                    stereo[target + 1] = input[frame];
                }
                else
                {
                    stereo[target] = input[frame * 2];
                    stereo[target + 1] = input[frame * 2 + 1];
                }
            }
            writtenFrames += readFrames;
        }

        return stereo;
    }

    /// <summary>
    /// Rendert einen Testton (Note, z. B. C3 = 60) eines VST3-Instruments offline in ein Stereo-Float-Array.
    /// </summary>
    public static float[] RenderInstrumentNote(Vst3Plugin plugin, int sampleRate, byte note = 60, float durationSeconds = 3.0f)
    {
        return RenderInstrumentNotes(plugin, sampleRate, new[] { new MidiNoteEvent(note, 0.8f, 0.0, Math.Min(1.5f, durationSeconds * 0.7f)) }, durationSeconds);
    }

    /// <summary>
    /// Rendert ein vordefiniertes musikalisches Muster (z. B. Basslauf, Akkord, Arpeggio) offline.
    /// </summary>
    public static float[] RenderInstrumentPattern(Vst3Plugin plugin, int sampleRate, InstrumentPattern pattern)
    {
        var notes = GetPatternNotes(pattern, out var duration);
        return RenderInstrumentNotes(plugin, sampleRate, notes, duration);
    }

    /// <summary>
    /// Rendert eine Sequenz von MIDI-Noten offline über das Instrument.
    /// </summary>
    public static float[] RenderInstrumentNotes(Vst3Plugin plugin, int sampleRate, IEnumerable<MidiNoteEvent> notes, float totalDurationSeconds)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        var rate = sampleRate > 0 ? sampleRate : plugin.SampleRate;
        var midiInst = new Vst3MidiInstrument(plugin);
        var totalFrames = (int)(rate * Math.Max(1.0f, totalDurationSeconds));
        var buffer = new float[totalFrames * 2];
        var noteList = notes.OrderBy(n => n.StartSeconds).ToList();

        var activeNoteOffs = new List<(long Frame, int Pitch)>();
        int nextNoteIndex = 0;
        int currentFrame = 0;
        var block = new float[512];

        while (currentFrame < totalFrames)
        {
            while (nextNoteIndex < noteList.Count && (long)(noteList[nextNoteIndex].StartSeconds * rate) <= currentFrame)
            {
                var n = noteList[nextNoteIndex];
                plugin.SendNoteOn(n.Pitch, n.Velocity, 0);
                activeNoteOffs.Add(((long)((n.StartSeconds + n.DurationSeconds) * rate), n.Pitch));
                nextNoteIndex++;
            }

            for (int i = activeNoteOffs.Count - 1; i >= 0; i--)
            {
                if (activeNoteOffs[i].Frame <= currentFrame)
                {
                    plugin.SendNoteOff(activeNoteOffs[i].Pitch, 0.0f, 0);
                    activeNoteOffs.RemoveAt(i);
                }
            }

            int framesToRead = Math.Min(block.Length / 2, totalFrames - currentFrame);
            int samplesRead = midiInst.Read(block.AsSpan(0, framesToRead * 2));
            if (samplesRead <= 0) break;
            Array.Copy(block, 0, buffer, currentFrame * 2, samplesRead);
            currentFrame += samplesRead / 2;
        }

        plugin.AllNotesOff();
        return buffer;
    }

    public static IReadOnlyList<MidiNoteEvent> GetPatternNotes(InstrumentPattern pattern, out float totalDurationSeconds)
    {
        switch (pattern)
        {
            case InstrumentPattern.Bassline120Bpm:
                totalDurationSeconds = 8.5f; // 4 Takte bei 120 BPM (8s) + Ausklang
                return new List<MidiNoteEvent>
                {
                    // Takt 1: A-Moll Groove
                    new(33, 0.85f, 0.00, 0.35),
                    new(33, 0.70f, 0.50, 0.20),
                    new(45, 0.80f, 0.75, 0.20),
                    new(33, 0.75f, 1.25, 0.35),
                    new(38, 0.80f, 1.75, 0.20),
                    // Takt 2: F-Dur Groove
                    new(29, 0.85f, 2.00, 0.35),
                    new(29, 0.70f, 2.50, 0.20),
                    new(41, 0.80f, 2.75, 0.20),
                    new(29, 0.75f, 3.25, 0.35),
                    new(36, 0.80f, 3.75, 0.20),
                    // Takt 3: C-Dur Groove
                    new(36, 0.85f, 4.00, 0.35),
                    new(36, 0.70f, 4.50, 0.20),
                    new(48, 0.80f, 4.75, 0.20),
                    new(36, 0.75f, 5.25, 0.35),
                    new(43, 0.80f, 5.75, 0.20),
                    // Takt 4: G-Dur Groove
                    new(31, 0.85f, 6.00, 0.35),
                    new(31, 0.70f, 6.50, 0.20),
                    new(43, 0.80f, 6.75, 0.20),
                    new(41, 0.75f, 7.25, 0.20),
                    new(33, 0.80f, 7.50, 0.40)
                };

            case InstrumentPattern.ChordCMajor:
                totalDurationSeconds = 4.5f;
                return new List<MidiNoteEvent>
                {
                    new(48, 0.80f, 0.0, 3.5),
                    new(52, 0.75f, 0.0, 3.5),
                    new(55, 0.78f, 0.0, 3.5),
                    new(60, 0.70f, 0.0, 3.5)
                };

            case InstrumentPattern.ChordAMinor:
                totalDurationSeconds = 4.5f;
                return new List<MidiNoteEvent>
                {
                    new(45, 0.80f, 0.0, 3.5),
                    new(48, 0.75f, 0.0, 3.5),
                    new(52, 0.78f, 0.0, 3.5),
                    new(57, 0.70f, 0.0, 3.5)
                };

            case InstrumentPattern.Arpeggio120Bpm:
                totalDurationSeconds = 4.5f;
                var arp = new List<MidiNoteEvent>();
                int[] arpNotes = [48, 52, 55, 60, 64, 60, 55, 52, 45, 48, 52, 57, 60, 57, 52, 48];
                for (int i = 0; i < arpNotes.Length; i++)
                {
                    arp.Add(new MidiNoteEvent(arpNotes[i], 0.80f, i * 0.25, 0.20));
                }
                return arp;

            case InstrumentPattern.NoteC2Bass:
                totalDurationSeconds = 2.5f;
                return new List<MidiNoteEvent> { new(36, 0.85f, 0.0, 1.8) };

            case InstrumentPattern.NoteC4High:
                totalDurationSeconds = 2.5f;
                return new List<MidiNoteEvent> { new(72, 0.80f, 0.0, 1.8) };

            case InstrumentPattern.NoteC3Mid:
            default:
                totalDurationSeconds = 2.5f;
                return new List<MidiNoteEvent> { new(60, 0.80f, 0.0, 1.8) };
        }
    }
}

public enum InstrumentPattern
{
    Bassline120Bpm,
    ChordCMajor,
    ChordAMinor,
    Arpeggio120Bpm,
    NoteC2Bass,
    NoteC3Mid,
    NoteC4High
}

public sealed record MidiNoteEvent(int Pitch, float Velocity, double StartSeconds, double DurationSeconds);
