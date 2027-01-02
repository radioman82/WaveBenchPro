using System;
using NAudio.Vst3;
using NAudio.Wave;
using System.IO;
using System.Threading;

namespace WaveBenchPro;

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

        var module = Vst3ModulePool.GetOrLoad(descriptor.Path);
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
        return RenderInstrumentPattern(plugin, sampleRate, pattern, 120.0);
    }

    /// <summary>
    /// Rendert ein vordefiniertes musikalisches Muster offline, skaliert auf die gewünschte BPM-Geschwindigkeit.
    /// </summary>
    public static float[] RenderInstrumentPattern(Vst3Plugin plugin, int sampleRate, InstrumentPattern pattern, double bpm)
    {
        if (pattern == InstrumentPattern.PluginTransport)
            return RenderSeamlessTransportLoop(plugin, sampleRate, bpm, bars: 4, normalize: true);
        var notes = GetPatternNotes(pattern, bpm, out var duration);
        return RenderInstrumentNotes(plugin, sampleRate, notes, duration, normalize: true, bpm: bpm);
    }

    /// <summary>
    /// Captures a host-synced internal plugin sequencer/arpeggiator as a seamless loop:
    /// renders 1 warm-up pass + 1 capture pass + a short wrap tail with continuous advancing
    /// VST3 host transport (no MIDI notes, no jump between passes), then slices exactly
    /// <paramref name="bars"/> bars and crossfades the loop seam for click-free repetition.
    /// </summary>
    public static float[] RenderSeamlessTransportLoop(Vst3Plugin plugin, int sampleRate, double bpm, int bars = 4, bool normalize = true)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        var rate = sampleRate > 0 ? sampleRate : plugin.SampleRate;
        var effectiveBpm = bpm > 0 && double.IsFinite(bpm) ? bpm : 120.0;
        var effectiveBars = Math.Clamp(bars, 1, 16);
        var loopFrames = Math.Max(rate / 2, (int)Math.Round((effectiveBars * 4.0 * 60.0 / effectiveBpm) * rate));
        var crossfadeFrames = Math.Clamp(rate / 350, 32, Math.Min(256, loopFrames / 16));
        var totalFrames = checked(loopFrames * 2 + crossfadeFrames);

        var full = RenderInstrumentNotes(plugin, rate, Array.Empty<MidiNoteEvent>(), (float)totalFrames / rate, normalize: false, bpm: effectiveBpm);
        var result = ExtractSeamlessLoop(full, loopFrames, crossfadeFrames);
        if (normalize) NormalizePeak(result, 0.95f);
        return result;
    }

    /// <summary>
    /// Extracts the second pass (exact <paramref name="loopFrames"/> stereo frames) from a
    /// two-pass pre-roll buffer and applies a raised-cosine crossfade between the overrun
    /// tail and the loop head so the seam repeats cleanly without clicks.
    /// </summary>
    internal static float[] ExtractSeamlessLoop(float[] twoPassStereo, int loopFrames, int crossfadeFrames)
    {
        ArgumentNullException.ThrowIfNull(twoPassStereo);
        if (loopFrames <= 0) return Array.Empty<float>();
        var result = new float[loopFrames * 2];
        var passStart = loopFrames * 2;
        if (twoPassStereo.Length <= passStart) return result;

        var copyLen = Math.Min(result.Length, twoPassStereo.Length - passStart);
        Array.Copy(twoPassStereo, passStart, result, 0, copyLen);

        var tailStart = passStart + result.Length;
        var availableTailFrames = Math.Max(0, (twoPassStereo.Length - tailStart) / 2);
        var fadeFrames = Math.Min(Math.Min(crossfadeFrames, availableTailFrames), loopFrames / 2);
        for (int i = 0; i < fadeFrames; i++)
        {
            // Raised cosine from 0 -> 1 blends the natural tail into the start of the loop.
            float alpha = 0.5f * (1.0f - MathF.Cos(MathF.PI * i / Math.Max(1, fadeFrames)));
            int dstL = i * 2;
            int tailL = tailStart + i * 2;
            result[dstL] = twoPassStereo[tailL] * (1.0f - alpha) + result[dstL] * alpha;
            result[dstL + 1] = twoPassStereo[tailL + 1] * (1.0f - alpha) + result[dstL + 1] * alpha;
        }
        return result;
    }

    /// <summary>
    /// Parses a plugin parameter display value (e.g. "138.0 BPM", "128,5 bpm", "90") into a valid tempo (30..300 BPM).
    /// </summary>
    internal static bool TryParseTempoBpm(string? displayValue, out double bpm)
    {
        bpm = 120.0;
        if (string.IsNullOrWhiteSpace(displayValue)) return false;
        var match = System.Text.RegularExpressions.Regex.Match(displayValue.Trim(), @"\d+(?:[.,]\d+)?");
        if (!match.Success) return false;
        var normalized = match.Value.Replace(',', '.');
        if (!double.TryParse(normalized, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var parsed))
            return false;
        if (!double.IsFinite(parsed) || parsed is < 30.0 or > 300.0)
            return false;
        bpm = parsed;
        return true;
    }

    /// <summary>
    /// Reads a plugin's standard exposed "Tempo" or "BPM" parameter (vendor-neutral).
    /// </summary>
    internal static bool TryReadPluginTempoBpm(Vst3Plugin plugin, out double bpm)
    {
        bpm = 120.0;
        if (plugin is null) return false;
        foreach (var param in plugin.Parameters)
        {
            var title = param.Title?.Trim();
            if (string.Equals(title, "Tempo", StringComparison.OrdinalIgnoreCase)
                || string.Equals(title, "BPM", StringComparison.OrdinalIgnoreCase))
            {
                if (TryParseTempoBpm(param.DisplayValue, out bpm))
                    return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Wärmt ein VST3-Plugin nach dem Laden eines Presets/States mit stillen Audio-Blöcken auf,
    /// damit interne DSP-Puffer und Preset-Parameter vollständig übernommen werden.
    /// </summary>
    public static void WarmupPlugin(Vst3Plugin plugin, int sampleRate, int blocks = 3)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        var midiInst = new Vst3MidiInstrument(plugin);
        var block = new float[512];
        int count = Math.Max(1, blocks);
        for (int i = 0; i < count; i++)
            midiInst.Read(block.AsSpan(0, block.Length));
    }

    /// <summary>
    /// Setzt Transport (projectTimeSamples = 0) und MIDI-Event-Puffer vor einem neuen Render-Job zurück.
    /// </summary>
    public static void ResetPluginForRender(Vst3Plugin plugin, double bpm = 120.0)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        plugin.ResetEventSchedule();
        var ctx = new Vst3MusicalContext
        {
            IsPlaying = true,
            ProjectTimeSamples = 0,
            ProjectTimeMusic = 0.0,
            BarPositionMusic = 0.0,
            Tempo = bpm > 0 && double.IsFinite(bpm) ? bpm : 120.0,
            TimeSigNumerator = 4,
            TimeSigDenominator = 4
        };
        plugin.SetMusicalContext(in ctx);
    }

    /// <summary>
    /// Sendet All Notes Off (CC 123), All Sound Off (CC 120), Sustain Off (CC 64 = 0)
    /// und spült Hall-/Release-Fahnen mit Stille aus, falls eine Instanz wiederverwendet wird.
    /// </summary>
    public static void FlushAndResetPlugin(Vst3Plugin plugin, int sampleRate, double silenceSeconds = 1.5, double bpm = 120.0)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        plugin.AllNotesOff();
        if (plugin.SupportsMidiControllers)
        {
            plugin.SendControlChange(123, 0.0, 0); // All Notes Off
            plugin.SendControlChange(120, 0.0, 0); // All Sound Off
            plugin.SendControlChange(64, 0.0, 0);  // Sustain Off
        }
        var rate = sampleRate > 0 ? sampleRate : Math.Max(44100, plugin.SampleRate);
        var midiInst = new Vst3MidiInstrument(plugin);
        var block = new float[512];
        int totalFrames = (int)Math.Round(rate * Math.Max(0.5, silenceSeconds));
        int flushed = 0;
        while (flushed < totalFrames)
        {
            int frames = Math.Min(block.Length / 2, totalFrames - flushed);
            int read = midiInst.Read(block.AsSpan(0, frames * 2));
            if (read <= 0) break;
            flushed += read / 2;
        }
        ResetPluginForRender(plugin, bpm);
    }

    /// <summary>
    /// Rendert eine Sequenz von MIDI-Noten offline über das Instrument.
    /// Threading-Vertrag (Increment 6): Das frühere lock(plugin) ist entfernt —
    /// Aufrufer mit geteilter Instanz müssen selbst serialisieren (z. B. über
    /// VstPluginAccess.SyncGate, wie der Dialog es tut); alle übrigen Aufrufer
    /// (SampleFactory, MCP, Quantize-Bounce) verwenden private Exklusiv-Instanzen.
    /// </summary>
    public static float[] RenderInstrumentNotes(Vst3Plugin plugin, int sampleRate, IEnumerable<MidiNoteEvent> notes, float totalDurationSeconds, bool normalize = true, double bpm = 120.0, int midiChannel = 0)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        var rate = sampleRate > 0 ? sampleRate : plugin.SampleRate;
        var effectiveBpm = bpm > 0 && double.IsFinite(bpm) ? bpm : 120.0;
        var channel = Math.Clamp(midiChannel, 0, 15);
        ResetPluginForRender(plugin, effectiveBpm);
        var midiInst = new Vst3MidiInstrument(plugin);
        var totalFrames = (int)Math.Round(rate * Math.Max(0.5f, totalDurationSeconds));
        var buffer = new float[totalFrames * 2];
        var noteList = notes.OrderBy(n => n.StartSeconds).ToList();

        var activeNoteOffs = new List<(long Frame, int Pitch)>();
        int nextNoteIndex = 0;
        int currentFrame = 0;
        var block = new float[512];

        // Warm up plugin DSP for 8 silent blocks (~46 ms @ 44.1 kHz) with transport STOPPED
        // so loaded presets (InstrumentState) settle completely before frame 0 and internal
        // sequencers do not start rolling early.
        var stoppedCtx = new Vst3MusicalContext
        {
            IsPlaying = false,
            ProjectTimeSamples = 0,
            ProjectTimeMusic = 0.0,
            BarPositionMusic = 0.0,
            Tempo = effectiveBpm,
            TimeSigNumerator = 4,
            TimeSigDenominator = 4
        };
        plugin.SetMusicalContext(in stoppedCtx);
        for (int w = 0; w < 8; w++)
            midiInst.Read(block.AsSpan(0, block.Length));

        while (currentFrame < totalFrames)
        {
            // Process NoteOffs BEFORE NoteOns at identical frames so re-triggered pitches are never cut off.
            for (int i = activeNoteOffs.Count - 1; i >= 0; i--)
            {
                if (activeNoteOffs[i].Frame <= currentFrame)
                {
                    plugin.SendNoteOff(activeNoteOffs[i].Pitch, 0.0f, channel);
                    activeNoteOffs.RemoveAt(i);
                }
            }

            while (nextNoteIndex < noteList.Count && (long)(noteList[nextNoteIndex].StartSeconds * rate) <= currentFrame)
            {
                var n = noteList[nextNoteIndex];
                plugin.SendNoteOn(n.Pitch, n.Velocity, channel);
                activeNoteOffs.Add(((long)((n.StartSeconds + n.DurationSeconds) * rate), n.Pitch));
                nextNoteIndex++;
            }

            // Advance host transport every block so plugins with internal sequencers/arps follow playback.
            double musicBeats = (currentFrame / (double)rate) * (effectiveBpm / 60.0);
            var ctx = new Vst3MusicalContext
            {
                IsPlaying = true,
                ProjectTimeSamples = currentFrame,
                ProjectTimeMusic = musicBeats,
                BarPositionMusic = Math.Floor(musicBeats / 4.0) * 4.0,
                Tempo = effectiveBpm,
                TimeSigNumerator = 4,
                TimeSigDenominator = 4
            };
            plugin.SetMusicalContext(in ctx);

            int framesToRead = Math.Min(block.Length / 2, totalFrames - currentFrame);
            int samplesRead = midiInst.Read(block.AsSpan(0, framesToRead * 2));
            if (samplesRead <= 0) break;
            Array.Copy(block, 0, buffer, currentFrame * 2, samplesRead);
            currentFrame += samplesRead / 2;
        }

        plugin.AllNotesOff();
        if (normalize) NormalizePeak(buffer, 0.95f);
        return buffer;
    }

    /// <summary>
    /// Rendert eine nahtlose Schleife in zwei Durchgängen (Pre-Roll + Loop) und schneidet
    /// exakt den zweiten Durchgang aus, sodass der erste Ton mit natürlicher Hall-/Release-Fahne
    /// und eingeschwungenem DSP-Zustand exakt zum Loop-Ende passt.
    /// </summary>
    public static float[] RenderSeamlessLoopNotes(Vst3Plugin plugin, int sampleRate, IReadOnlyList<MidiNoteEvent> loopNotes, float loopDurationSeconds)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        ArgumentNullException.ThrowIfNull(loopNotes);
        var rate = sampleRate > 0 ? sampleRate : plugin.SampleRate;
        var loopFrames = (int)Math.Round(rate * Math.Max(0.5f, loopDurationSeconds));
        var exactLoopSec = (double)loopFrames / rate;
        var twoPass = new List<MidiNoteEvent>(loopNotes.Count * 2);
        twoPass.AddRange(loopNotes);
        foreach (var n in loopNotes)
            twoPass.Add(new MidiNoteEvent(n.Pitch, n.Velocity, n.StartSeconds + exactLoopSec, n.DurationSeconds));

        var full = RenderInstrumentNotes(plugin, rate, twoPass, (float)(exactLoopSec * 2.0), normalize: false);
        var result = new float[loopFrames * 2];
        var offset = loopFrames * 2;
        if (full.Length >= offset + result.Length)
            Array.Copy(full, offset, result, 0, result.Length);
        else if (full.Length > offset)
            Array.Copy(full, offset, result, 0, full.Length - offset);
        NormalizePeak(result, 0.95f);
        return result;
    }

    /// <summary>
    /// Skaliert die Audiodaten schonend auf den Ziel-Spitzenpegel (Default 0.95 = ca. -0.45 dBFS).
    /// </summary>
    public static void NormalizePeak(float[] buffer, float targetPeak = 0.95f)
    {
        if (buffer == null || buffer.Length == 0) return;
        float max = 0f;
        for (int i = 0; i < buffer.Length; i++)
        {
            var abs = Math.Abs(buffer[i]);
            if (abs > max) max = abs;
        }
        if (max > 0.0001f)
        {
            float gain = Math.Min(targetPeak / max, 16.0f);
            for (int i = 0; i < buffer.Length; i++)
            {
                buffer[i] = Math.Clamp(buffer[i] * gain, -1.0f, 1.0f);
            }
        }
    }

    public static IReadOnlyList<MidiNoteEvent> GetPatternNotes(InstrumentPattern pattern, out float totalDurationSeconds)
        => GetPatternNotes(pattern, 120.0, out totalDurationSeconds);

    /// <summary>
    /// Liefert die Notenfolge eines Musters, skaliert auf das gewünschte Tempo in BPM.
    /// Bei 120 BPM entspricht 1 Beat genau 0.5 Sekunden.
    /// </summary>
    public static IReadOnlyList<MidiNoteEvent> GetPatternNotes(InstrumentPattern pattern, double bpm, out float totalDurationSeconds)
    {
        var targetBpm = Math.Clamp(bpm > 0 ? bpm : 120.0, 30.0, 300.0);
        var scale = 120.0 / targetBpm;
        var rawNotes = GetBase120BpmNotes(pattern, out var baseDuration);
        totalDurationSeconds = (float)(baseDuration * scale);

        if (Math.Abs(scale - 1.0) < 0.001)
            return rawNotes;

        var scaledNotes = new List<MidiNoteEvent>(rawNotes.Count);
        foreach (var n in rawNotes)
        {
            scaledNotes.Add(new MidiNoteEvent(n.Pitch, n.Velocity, n.StartSeconds * scale, n.DurationSeconds * scale));
        }
        return scaledNotes;
    }

    private static IReadOnlyList<MidiNoteEvent> GetBase120BpmNotes(InstrumentPattern pattern, out float totalDurationSeconds)
    {
        switch (pattern)
        {
            case InstrumentPattern.PluginTransport:
                totalDurationSeconds = 8.0f; // 4 bars @ 120 BPM (scaled to target BPM); no MIDI notes sent.
                return Array.Empty<MidiNoteEvent>();
            case InstrumentPattern.DrumHouse124Bpm:
            case InstrumentPattern.DrumItalo120Bpm:
                {
                    totalDurationSeconds = 4.0f; // 2 Takte @ 120 BPM (8 Beats = 4.0s)
                    var notes = new List<MidiNoteEvent>();
                    for (var bar = 0; bar < 2; bar++)
                    {
                        var b = bar * 2.0;
                        for (var beat = 0; beat < 4; beat++)
                        {
                            var t = b + beat * 0.5;
                            notes.Add(new(36, 1.0f, t, 0.15));          // Kick on 1,2,3,4
                            if (beat % 2 == 1)
                            {
                                notes.Add(new(38, 0.90f, t, 0.15));     // Snare on 2 & 4
                                notes.Add(new(39, 0.85f, t, 0.15));     // Clap on 2 & 4
                            }
                            notes.Add(new(42, 0.65f, t, 0.08));         // Closed Hat on beat
                            notes.Add(new(46, 0.80f, t + 0.25, 0.15));  // Open Hat on off-beat
                        }
                    }
                    return notes;
                }
            case InstrumentPattern.DrumTechno130Bpm:
                {
                    totalDurationSeconds = 4.0f; // 2 Takte driving Techno
                    var notes = new List<MidiNoteEvent>();
                    for (var bar = 0; bar < 2; bar++)
                    {
                        var b = bar * 2.0;
                        for (var beat = 0; beat < 4; beat++)
                        {
                            var t = b + beat * 0.5;
                            notes.Add(new(36, 1.0f, t, 0.15));          // Punchy 4/4 Kick
                            if (beat % 2 == 1) notes.Add(new(39, 0.88f, t, 0.12)); // Clap 2 & 4
                            for (var sub = 0; sub < 4; sub++)
                                notes.Add(new(sub == 2 ? 46 : 42, sub == 2 ? 0.78f : 0.55f, t + sub * 0.125, 0.08));
                        }
                    }
                    return notes;
                }
            case InstrumentPattern.DrumHipHop90Bpm:
                {
                    totalDurationSeconds = 4.0f; // 2 Takte Boom-Bap
                    var notes = new List<MidiNoteEvent>();
                    for (var bar = 0; bar < 2; bar++)
                    {
                        var b = bar * 2.0;
                        notes.Add(new(36, 1.0f, b + 0.00, 0.18));
                        notes.Add(new(36, 0.85f, b + 0.375, 0.15));
                        notes.Add(new(38, 0.95f, b + 0.50, 0.18));
                        notes.Add(new(36, 0.92f, b + 1.00, 0.18));
                        notes.Add(new(36, 0.82f, b + 1.25, 0.15));
                        notes.Add(new(38, 0.95f, b + 1.50, 0.18));
                        for (var eighth = 0; eighth < 8; eighth++)
                            notes.Add(new(eighth == 7 ? 46 : 42, 0.70f, b + eighth * 0.25, 0.10));
                    }
                    return notes;
                }
            case InstrumentPattern.DrumKick4x4:
                {
                    totalDurationSeconds = 2.0f; // 1 Takt @ 120 BPM (4/4: Viertel auf 1, 2, 3, 4 auf MIDI 36 / Bass-Kick-Oktave)
                    var notes = new List<MidiNoteEvent>(4);
                    for (var beat = 0; beat < 4; beat++)
                        notes.Add(new(36, 0.96f, beat * 0.5, 0.18));
                    return notes;
                }
            case InstrumentPattern.DrumSnare8ths:
                {
                    totalDurationSeconds = 2.0f; // 1 Takt @ 120 BPM (klassischer Backbeat auf 2 und 4: Bum-Tscha-Bum-Tscha)
                    return new List<MidiNoteEvent>(2)
                {
                    new(48, 0.96f, 0.50, 0.16), // Beat 2
                    new(48, 0.96f, 1.50, 0.16)  // Beat 4
                };
                }
            case InstrumentPattern.DrumHiHat16ths:
                {
                    totalDurationSeconds = 2.0f; // 1 Takt @ 120 BPM (8tel-Hi-Hat)
                    var notes = new List<MidiNoteEvent>(8);
                    for (var eighth = 0; eighth < 8; eighth++)
                    {
                        var vel = (eighth % 2 == 0) ? 0.90f : 0.72f;
                        notes.Add(new(48, vel, eighth * 0.25, 0.09));
                    }
                    return notes;
                }
            case InstrumentPattern.BassSequencer1451:
                {
                    totalDurationSeconds = 4.0f; // 2 Takte @ 120 BPM (8tel Oktavsprünge: je 2x C-C1, F-F1, G-G1, C-C1)
                    var notes = new List<MidiNoteEvent>(16);
                    int[] roots = [36, 41, 43, 36]; // C2, F2, G2, C2
                    for (var halfBar = 0; halfBar < 4; halfBar++)
                    {
                        var root = roots[halfBar];
                        var oct = root + 12;
                        var start = halfBar * 1.0;
                        notes.Add(new(root, 0.96f, start + 0.00, 0.16));
                        notes.Add(new(oct, 0.90f, start + 0.25, 0.16));
                        notes.Add(new(root, 0.96f, start + 0.50, 0.16));
                        notes.Add(new(oct, 0.90f, start + 0.75, 0.16));
                    }
                    return notes;
                }
            case InstrumentPattern.Bassline120Bpm:
                totalDurationSeconds = 8.0f; // 4 Takte bei 120 BPM (16 Beats = 8.0s)
                return new List<MidiNoteEvent>
                {
                    // Takt 1: A-Moll Groove
                    new(45, 0.95f, 0.00, 0.35),
                    new(45, 0.88f, 0.50, 0.20),
                    new(57, 0.95f, 0.75, 0.20),
                    new(45, 0.90f, 1.25, 0.35),
                    new(50, 0.95f, 1.75, 0.20),
                    // Takt 2: F-Dur Groove
                    new(41, 0.95f, 2.00, 0.35),
                    new(41, 0.88f, 2.50, 0.20),
                    new(53, 0.95f, 2.75, 0.20),
                    new(41, 0.90f, 3.25, 0.35),
                    new(48, 0.95f, 3.75, 0.20),
                    // Takt 3: C-Dur Groove
                    new(48, 0.95f, 4.00, 0.35),
                    new(48, 0.88f, 4.50, 0.20),
                    new(60, 0.95f, 4.75, 0.20),
                    new(48, 0.90f, 5.25, 0.35),
                    new(55, 0.95f, 5.75, 0.20),
                    // Takt 4: G-Dur Groove
                    new(43, 0.95f, 6.00, 0.35),
                    new(43, 0.88f, 6.50, 0.20),
                    new(55, 0.95f, 6.75, 0.20),
                    new(53, 0.90f, 7.25, 0.20),
                    new(45, 0.95f, 7.50, 0.40)
                };

            case InstrumentPattern.HouseBass124Bpm:
                totalDurationSeconds = 8.0f; // 4 Takte House/EDM Synkopen
                return new List<MidiNoteEvent>
                {
                    new(48, 0.95f, 0.25, 0.20), new(48, 0.90f, 0.75, 0.20), new(48, 0.95f, 1.25, 0.20), new(51, 0.90f, 1.75, 0.20),
                    new(53, 0.95f, 2.25, 0.20), new(53, 0.90f, 2.75, 0.20), new(53, 0.95f, 3.25, 0.20), new(56, 0.90f, 3.75, 0.20),
                    new(50, 0.95f, 4.25, 0.20), new(50, 0.90f, 4.75, 0.20), new(50, 0.95f, 5.25, 0.20), new(53, 0.90f, 5.75, 0.20),
                    new(46, 0.95f, 6.25, 0.20), new(46, 0.90f, 6.75, 0.20), new(48, 0.95f, 7.25, 0.20), new(55, 0.90f, 7.75, 0.20)
                };

            case InstrumentPattern.AcidBass130Bpm:
                totalDurationSeconds = 4.0f; // 2 Takte 120-BPM Acid-Groove
                var acid = new List<MidiNoteEvent>();
                int[] acidNotes = [48, 48, 60, 48, 51, 48, 58, 48, 50, 50, 62, 50, 53, 50, 60, 48];
                for (int i = 0; i < acidNotes.Length; i++)
                    acid.Add(new MidiNoteEvent(acidNotes[i], (i % 4 == 0 ? 1.0f : 0.88f), i * 0.25, 0.20));
                return acid;

            case InstrumentPattern.WalkingBass110Bpm:
                totalDurationSeconds = 8.0f; // 4 Takte Swing Walk (16 Beats = 8.0s)
                return new List<MidiNoteEvent>
                {
                    new(36, 0.85f, 0.00, 0.42), new(40, 0.80f, 0.50, 0.42), new(43, 0.80f, 1.00, 0.42), new(44, 0.80f, 1.50, 0.42),
                    new(45, 0.85f, 2.00, 0.42), new(43, 0.80f, 2.50, 0.42), new(40, 0.80f, 3.00, 0.42), new(38, 0.80f, 3.50, 0.42),
                    new(36, 0.85f, 4.00, 0.42), new(38, 0.80f, 4.50, 0.42), new(40, 0.80f, 5.00, 0.42), new(41, 0.80f, 5.50, 0.42),
                    new(43, 0.85f, 6.00, 0.42), new(41, 0.80f, 6.50, 0.42), new(38, 0.80f, 7.00, 0.42), new(35, 0.80f, 7.50, 0.42)
                };

            case InstrumentPattern.Sub808Bass:
                totalDurationSeconds = 8.0f; // 4 Takte Sub-Bass (16 Beats = 8.0s)
                return new List<MidiNoteEvent>
                {
                    new(24, 0.90f, 0.0, 1.8),
                    new(28, 0.90f, 2.0, 1.8),
                    new(29, 0.90f, 4.0, 1.8),
                    new(26, 0.90f, 6.0, 1.8)
                };

            case InstrumentPattern.ChordProgressionPop:
                totalDurationSeconds = 8.0f; // 4 Takte (Am - F - C - G)
                return new List<MidiNoteEvent>
                {
                    new(45, 0.80f, 0.0, 1.8), new(48, 0.75f, 0.0, 1.8), new(52, 0.78f, 0.0, 1.8), new(57, 0.70f, 0.0, 1.8),
                    new(41, 0.80f, 2.0, 1.8), new(45, 0.75f, 2.0, 1.8), new(48, 0.78f, 2.0, 1.8), new(53, 0.70f, 2.0, 1.8),
                    new(36, 0.80f, 4.0, 1.8), new(48, 0.75f, 4.0, 1.8), new(52, 0.78f, 4.0, 1.8), new(55, 0.70f, 4.0, 1.8),
                    new(35, 0.80f, 6.0, 1.8), new(47, 0.75f, 6.0, 1.8), new(50, 0.78f, 6.0, 1.8), new(55, 0.70f, 6.0, 1.8)
                };

            case InstrumentPattern.ChordProgressionRetro:
                totalDurationSeconds = 8.0f; // 4 Takte (Dm - Bb - F - C Synthwave)
                return new List<MidiNoteEvent>
                {
                    new(38, 0.85f, 0.0, 1.8), new(50, 0.80f, 0.0, 1.8), new(53, 0.80f, 0.0, 1.8), new(57, 0.75f, 0.0, 1.8),
                    new(34, 0.85f, 2.0, 1.8), new(46, 0.80f, 2.0, 1.8), new(50, 0.80f, 2.0, 1.8), new(53, 0.75f, 2.0, 1.8),
                    new(41, 0.85f, 4.0, 1.8), new(48, 0.80f, 4.0, 1.8), new(53, 0.80f, 4.0, 1.8), new(57, 0.75f, 4.0, 1.8),
                    new(36, 0.85f, 6.0, 1.8), new(48, 0.80f, 6.0, 1.8), new(52, 0.80f, 6.0, 1.8), new(55, 0.75f, 6.0, 1.8)
                };

            case InstrumentPattern.ChordProgressionJazz:
                totalDurationSeconds = 8.0f; // 4 Takte (Dm7 - G7 - Cmaj7 - A7)
                return new List<MidiNoteEvent>
                {
                    new(50, 0.75f, 0.0, 1.8), new(53, 0.75f, 0.0, 1.8), new(57, 0.75f, 0.0, 1.8), new(60, 0.70f, 0.0, 1.8),
                    new(47, 0.75f, 2.0, 1.8), new(53, 0.75f, 2.0, 1.8), new(55, 0.75f, 2.0, 1.8), new(59, 0.70f, 2.0, 1.8),
                    new(48, 0.75f, 4.0, 1.8), new(52, 0.75f, 4.0, 1.8), new(55, 0.75f, 4.0, 1.8), new(59, 0.70f, 4.0, 1.8),
                    new(45, 0.75f, 6.0, 1.8), new(49, 0.75f, 6.0, 1.8), new(52, 0.75f, 6.0, 1.8), new(55, 0.70f, 6.0, 1.8)
                };

            case InstrumentPattern.ChordProgressionSoul:
                totalDurationSeconds = 8.0f; // 4 Takte
                return new List<MidiNoteEvent>
                {
                    new(45, 0.75f, 0.0, 1.8), new(52, 0.75f, 0.0, 1.8), new(55, 0.75f, 0.0, 1.8), new(60, 0.75f, 0.0, 1.8),
                    new(43, 0.75f, 2.0, 1.8), new(50, 0.75f, 2.0, 1.8), new(53, 0.75f, 2.0, 1.8), new(57, 0.75f, 2.0, 1.8),
                    new(41, 0.75f, 4.0, 1.8), new(48, 0.75f, 4.0, 1.8), new(52, 0.75f, 4.0, 1.8), new(55, 0.75f, 4.0, 1.8),
                    new(40, 0.75f, 6.0, 1.8), new(47, 0.75f, 6.0, 1.8), new(50, 0.75f, 6.0, 1.8), new(55, 0.75f, 6.0, 1.8)
                };

            case InstrumentPattern.EdmSawStabs:
                totalDurationSeconds = 4.0f; // 2 Takte
                return new List<MidiNoteEvent>
                {
                    new(48, 0.90f, 0.0, 0.3), new(55, 0.85f, 0.0, 0.3), new(60, 0.85f, 0.0, 0.3),
                    new(48, 0.85f, 0.5, 0.2), new(55, 0.80f, 0.5, 0.2), new(60, 0.80f, 0.5, 0.2),
                    new(45, 0.90f, 1.0, 0.3), new(52, 0.85f, 1.0, 0.3), new(57, 0.85f, 1.0, 0.3),
                    new(45, 0.85f, 1.5, 0.2), new(52, 0.80f, 1.5, 0.2), new(57, 0.80f, 1.5, 0.2),
                    new(41, 0.90f, 2.0, 0.3), new(48, 0.85f, 2.0, 0.3), new(53, 0.85f, 2.0, 0.3),
                    new(43, 0.90f, 3.0, 0.4), new(50, 0.85f, 3.0, 0.4), new(55, 0.85f, 3.0, 0.4)
                };

            case InstrumentPattern.ChordCMajor:
                totalDurationSeconds = 4.0f; // 2 Takte
                return new List<MidiNoteEvent>
                {
                    new(48, 0.80f, 0.0, 3.5),
                    new(52, 0.75f, 0.0, 3.5),
                    new(55, 0.78f, 0.0, 3.5),
                    new(60, 0.70f, 0.0, 3.5)
                };

            case InstrumentPattern.ChordAMinor:
                totalDurationSeconds = 4.0f; // 2 Takte
                return new List<MidiNoteEvent>
                {
                    new(45, 0.80f, 0.0, 3.5),
                    new(48, 0.75f, 0.0, 3.5),
                    new(52, 0.78f, 0.0, 3.5),
                    new(57, 0.70f, 0.0, 3.5)
                };

            case InstrumentPattern.Arpeggio120Bpm:
                totalDurationSeconds = 4.0f; // 2 Takte (16 Sechzehntel = 4.0s)
                var arp = new List<MidiNoteEvent>();
                int[] arpNotes = [48, 52, 55, 60, 64, 60, 55, 52, 45, 48, 52, 57, 60, 57, 52, 48];
                for (int i = 0; i < arpNotes.Length; i++)
                    arp.Add(new MidiNoteEvent(arpNotes[i], 0.80f, i * 0.25, 0.20));
                return arp;

            case InstrumentPattern.TranceArp136Bpm:
                totalDurationSeconds = 8.0f; // 4 Takte (32 Achtel = 8.0s)
                var trance = new List<MidiNoteEvent>();
                int[] tranceNotes = [60, 63, 67, 72, 75, 72, 67, 63, 58, 62, 65, 70, 74, 70, 65, 62,
                                     56, 60, 63, 68, 72, 68, 63, 60, 58, 62, 65, 70, 74, 70, 65, 62];
                for (int i = 0; i < tranceNotes.Length; i++)
                    trance.Add(new MidiNoteEvent(tranceNotes[i], 0.82f, i * 0.25, 0.20));
                return trance;

            case InstrumentPattern.PluckMelody120Bpm:
                totalDurationSeconds = 4.0f; // 2 Takte
                return new List<MidiNoteEvent>
                {
                    new(60, 0.85f, 0.00, 0.20), new(64, 0.80f, 0.25, 0.20), new(67, 0.85f, 0.50, 0.20),
                    new(72, 0.90f, 1.00, 0.35), new(71, 0.80f, 1.50, 0.20), new(67, 0.85f, 2.00, 0.20),
                    new(65, 0.80f, 2.50, 0.20), new(64, 0.85f, 3.00, 0.40)
                };

            case InstrumentPattern.LeadHookline120Bpm:
                totalDurationSeconds = 8.0f; // 4 Takte
                return new List<MidiNoteEvent>
                {
                    new(69, 0.90f, 0.00, 0.70), new(67, 0.85f, 0.75, 0.45), new(69, 0.85f, 1.25, 0.45), new(72, 0.90f, 1.75, 0.70),
                    new(71, 0.85f, 2.50, 0.45), new(69, 0.85f, 3.00, 0.70), new(64, 0.80f, 3.75, 0.45),
                    new(69, 0.90f, 4.00, 0.70), new(72, 0.85f, 4.75, 0.45), new(74, 0.90f, 5.25, 0.70), new(76, 0.95f, 6.00, 0.90),
                    new(74, 0.85f, 7.00, 0.45), new(72, 0.85f, 7.50, 0.45)
                };

            case InstrumentPattern.PentatonicRiff:
                totalDurationSeconds = 4.0f; // 2 Takte
                return new List<MidiNoteEvent>
                {
                    new(57, 0.85f, 0.00, 0.22), new(60, 0.80f, 0.25, 0.22), new(62, 0.85f, 0.50, 0.22),
                    new(64, 0.85f, 0.75, 0.22), new(67, 0.90f, 1.00, 0.40), new(64, 0.80f, 1.50, 0.22),
                    new(62, 0.85f, 2.00, 0.40), new(60, 0.80f, 2.50, 0.22), new(57, 0.90f, 3.00, 0.60)
                };

            case InstrumentPattern.OctaveRangeTest:
                totalDurationSeconds = 8.0f; // 4 Takte
                return new List<MidiNoteEvent>
                {
                    new(24, 0.90f, 0.0, 1.0), // C1 Sub
                    new(36, 0.90f, 1.3, 1.0), // C2 Bass
                    new(48, 0.85f, 2.6, 1.0), // C3 Tief
                    new(60, 0.85f, 3.9, 1.0), // C4 Mitte
                    new(72, 0.80f, 5.2, 1.0), // C5 Hoch
                    new(84, 0.75f, 6.5, 1.2)  // C6 Sehr hoch
                };

            case InstrumentPattern.NoteC1Sub:
                totalDurationSeconds = 2.0f; // 1 Takt
                return new List<MidiNoteEvent> { new(24, 0.90f, 0.0, 1.8) };

            case InstrumentPattern.NoteC2Bass:
                totalDurationSeconds = 2.0f; // 1 Takt
                return new List<MidiNoteEvent> { new(36, 0.85f, 0.0, 1.8) };

            case InstrumentPattern.NoteC4High:
                totalDurationSeconds = 2.0f; // 1 Takt
                return new List<MidiNoteEvent> { new(72, 0.80f, 0.0, 1.8) };

            case InstrumentPattern.NoteC5Lead:
                totalDurationSeconds = 2.0f; // 1 Takt
                return new List<MidiNoteEvent> { new(84, 0.80f, 0.0, 1.8) };

            case InstrumentPattern.NoteC3Mid:
            default:
                totalDurationSeconds = 2.0f; // 1 Takt
                return new List<MidiNoteEvent> { new(60, 0.80f, 0.0, 1.8) };
        }
    }

    /// <summary>
    /// Parst eine benutzerdefinierte Noten- oder Akkordabfolge (z. B. "C3 D3 E3 G3" oder "Am, F, C, G" oder "60 64 67").
    /// </summary>
    public static IReadOnlyList<MidiNoteEvent> ParseCustomNotes(string input, double bpm, out float totalDurationSeconds)
    {
        var result = new List<MidiNoteEvent>();
        var beatSeconds = Math.Max(0.1, 60.0 / (bpm > 0 ? bpm : 120.0));
        var measureSeconds = (float)(beatSeconds * 4.0);
        if (string.IsNullOrWhiteSpace(input))
        {
            totalDurationSeconds = measureSeconds;
            return new List<MidiNoteEvent> { new(60, 0.80f, 0.0, beatSeconds * 1.8) };
        }

        var trimmed = input.Trim();
        if (trimmed.StartsWith('['))
        {
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(trimmed);
                if (doc.RootElement.ValueKind == System.Text.Json.JsonValueKind.Array)
                {
                    var jsonNotes = new List<MidiNoteEvent>();
                    foreach (var el in doc.RootElement.EnumerateArray())
                    {
                        int pitch = el.TryGetProperty("pitch", out var p1) ? p1.GetInt32()
                            : (el.TryGetProperty("Pitch", out var p2) ? p2.GetInt32() : 60);
                        float vel = el.TryGetProperty("velocity", out var v1) ? (float)v1.GetDouble()
                            : (el.TryGetProperty("Velocity", out var v2) ? (float)v2.GetDouble() : 0.8f);
                        double startSec = el.TryGetProperty("start_beat", out var sb) ? sb.GetDouble() * beatSeconds
                            : (el.TryGetProperty("startSeconds", out var ss1) ? ss1.GetDouble()
                            : (el.TryGetProperty("StartSeconds", out var ss2) ? ss2.GetDouble() : 0.0));
                        double durSec = el.TryGetProperty("duration_beats", out var db) ? db.GetDouble() * beatSeconds
                            : (el.TryGetProperty("durationSeconds", out var ds1) ? ds1.GetDouble()
                            : (el.TryGetProperty("DurationSeconds", out var ds2) ? ds2.GetDouble() : beatSeconds));
                        jsonNotes.Add(new MidiNoteEvent(Math.Clamp(pitch, 0, 127), Math.Clamp(vel, 0.01f, 1f), Math.Max(0.0, startSec), Math.Max(0.05, durSec)));
                    }
                    if (jsonNotes.Count > 0)
                    {
                        var maxEnd = jsonNotes.Max(n => n.StartSeconds + n.DurationSeconds);
                        var jsonMeasures = Math.Max(1.0, Math.Ceiling(maxEnd / measureSeconds));
                        totalDurationSeconds = (float)(jsonMeasures * measureSeconds);
                        return jsonNotes;
                    }
                }
            }
            catch (Exception ex) { DiagnosticsLog.TraceCatch(ex, "Vst3OfflineRenderer.ParseCustomNotes.Json"); }
        }

        var tokens = input.Split(new[] { ' ', ',', ';', '-', '|' }, StringSplitOptions.RemoveEmptyEntries);
        double currentTime = 0.0;

        foreach (var rawToken in tokens)
        {
            var token = rawToken.Trim();
            if (string.IsNullOrEmpty(token)) continue;

            if (int.TryParse(token, out int midiPitch) && midiPitch is >= 0 and <= 127)
            {
                result.Add(new MidiNoteEvent(midiPitch, 0.80f, currentTime, beatSeconds * 0.85));
                currentTime += beatSeconds;
                continue;
            }

            if (TryParseChord(token, out var chordPitches))
            {
                foreach (var pitch in chordPitches)
                {
                    result.Add(new MidiNoteEvent(pitch, 0.78f, currentTime, beatSeconds * 1.8));
                }
                currentTime += beatSeconds * 2.0;
                continue;
            }

            if (TryParseNoteName(token, out int notePitch))
            {
                result.Add(new MidiNoteEvent(notePitch, 0.80f, currentTime, beatSeconds * 0.85));
                currentTime += beatSeconds;
            }
        }

        if (result.Count == 0)
        {
            totalDurationSeconds = measureSeconds;
            return new List<MidiNoteEvent> { new(60, 0.80f, 0.0, beatSeconds * 1.8) };
        }

        var beats = currentTime / beatSeconds;
        var fullMeasures = Math.Max(1.0, Math.Ceiling(beats / 4.0));
        totalDurationSeconds = (float)(fullMeasures * 4.0 * beatSeconds);
        return result;
    }

    private static bool TryParseChord(string chordName, out int[] pitches)
    {
        pitches = Array.Empty<int>();
        if (string.IsNullOrWhiteSpace(chordName)) return false;
        var s = chordName.Trim();

        var rootName = s.Length >= 2 && (s[1] == '#' || s[1] == 'b') ? s[..2] : s[..1];
        if (!TryParseNoteBase(rootName, out int rootNote)) return false;
        var root = 48 + rootNote; // 4. Oktave
        var modifier = s[rootName.Length..].ToLowerInvariant();

        var chordList = modifier switch
        {
            "" or "dur" => [root, root + 4, root + 7],
            "m" or "min" or "moll" => [root, root + 3, root + 7],
            "m7" or "min7" => [root, root + 3, root + 7, root + 10],
            "maj7" or "maj" => [root, root + 4, root + 7, root + 11],
            "7" or "dom7" => [root, root + 4, root + 7, root + 10],
            "dim" => [root, root + 3, root + 6],
            "sus4" => [root, root + 5, root + 7],
            _ => (int[]?)null
        };

        if (chordList is null) return false;
        pitches = chordList;
        return true;
    }

    private static bool TryParseNoteName(string name, out int pitch)
    {
        pitch = 60;
        if (string.IsNullOrWhiteSpace(name)) return false;
        var s = name.Trim();

        int octave = 3; // Standard-Oktave
        if (s.Length >= 2 && char.IsDigit(s[^1]))
        {
            octave = s[^1] - '0';
            s = s[..^1];
        }

        if (!TryParseNoteBase(s, out int noteBase)) return false;
        pitch = Math.Clamp((octave + 1) * 12 + noteBase, 0, 127);
        return true;
    }

    private static bool TryParseNoteBase(string note, out int noteVal)
    {
        noteVal = 0;
        if (string.IsNullOrWhiteSpace(note)) return false;
        var upper = note.ToUpperInvariant();

        noteVal = upper switch
        {
            "C" => 0,
            "C#" or "DB" => 1,
            "D" => 2,
            "D#" or "EB" => 3,
            "E" => 4,
            "F" => 5,
            "F#" or "GB" => 6,
            "G" => 7,
            "G#" or "AB" => 8,
            "A" => 9,
            "A#" or "BB" or "B" => 10,
            "H" => 11,
            _ => -1
        };
        return noteVal >= 0;
    }
}

public enum InstrumentPattern
{
    Bassline120Bpm,
    HouseBass124Bpm,
    AcidBass130Bpm,
    WalkingBass110Bpm,
    Sub808Bass,
    ChordProgressionPop,
    ChordProgressionRetro,
    ChordProgressionJazz,
    ChordProgressionSoul,
    EdmSawStabs,
    ChordCMajor,
    ChordAMinor,
    Arpeggio120Bpm,
    TranceArp136Bpm,
    PluckMelody120Bpm,
    LeadHookline120Bpm,
    PentatonicRiff,
    OctaveRangeTest,
    NoteC1Sub,
    NoteC2Bass,
    NoteC3Mid,
    NoteC4High,
    NoteC5Lead,
    DrumHouse124Bpm,
    DrumItalo120Bpm,
    DrumTechno130Bpm,
    DrumHipHop90Bpm,
    DrumKick4x4,
    DrumSnare8ths,
    DrumHiHat16ths,
    BassSequencer1451,
    PluginTransport,
    CustomNotes
}

public static class MidiKeyTranspose
{
    public static int GetBassSemitoneOffset(string? key)
    {
        if (string.IsNullOrWhiteSpace(key)) return 0;
        var k = key.Trim().ToUpperInvariant();
        if (k.EndsWith('M') && k.Length > 1) k = k[..^1];
        return k switch
        {
            "C" => 0,
            "C#" or "DB" => 1,
            "D" => 2,
            "D#" or "EB" => 3,
            "E" => 4,
            "F" => 5,
            "F#" or "GB" => 6,
            "G" => 7,
            "G#" or "AB" => -4,
            "A" => -3,
            "A#" or "BB" => -2,
            "B" or "H" => -1,
            _ => 0
        };
    }

    public static IReadOnlyList<MidiNoteEvent> Transpose(IReadOnlyList<MidiNoteEvent> notes, int semitones)
    {
        if (semitones == 0 || notes.Count == 0) return notes;
        var result = new List<MidiNoteEvent>(notes.Count);
        foreach (var n in notes)
        {
            result.Add(new MidiNoteEvent(Math.Clamp(n.Pitch + semitones, 0, 127), n.Velocity, n.StartSeconds, n.DurationSeconds));
        }
        return result;
    }
}

public sealed record MidiNoteEvent(int Pitch, float Velocity, double StartSeconds, double DurationSeconds);