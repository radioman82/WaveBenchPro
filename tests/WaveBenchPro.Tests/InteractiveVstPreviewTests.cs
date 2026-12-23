using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows.Threading;
using NAudio.Midi;
using NAudio.Vst3;
using NAudio.Wave;
using Xunit;

namespace WaveBenchPro.Tests;

public class InteractiveVstPreviewTests
{
    private sealed class Instrument : IMidiInstrument
    {
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(44100, 2);
        public int Reads, Panics;
        public int OwnerThread = Environment.CurrentManagedThreadId;
        public bool Active;
        public readonly List<int> EventThreads = new();
        public void ProcessMidiEvent(MidiEvent e)
        {
            EventThreads.Add(Environment.CurrentManagedThreadId);
            if (e.CommandCode == MidiCommandCode.NoteOn && e is NoteEvent note && note.Velocity > 0) Active = true;
            else if (e.CommandCode == MidiCommandCode.NoteOff || e.CommandCode == MidiCommandCode.ControlChange) Active = false;
        }
        public void AllSoundOff() { Panics++; Active = false; }
        public int Read(Span<float> buffer) { Reads++; buffer.Fill(Active ? 0.25f : 0); return buffer.Length; }
        public int Read(float[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
    }

    private static void OnSta(Action test)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { test(); } catch (Exception ex) { error = ex; }
            finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(10)));
        if (error is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
    }

    [Fact]
    public void PumpsSilentInstrument_AndDoesNotReleaseHeldNotesPeriodically() => OnSta(() =>
    {
        var instrument = new Instrument();
        using var preview = new InteractiveVstPreview(instrument, Dispatcher.CurrentDispatcher);
        var samples = new float[2048];
        preview.Pump(); preview.Read(samples, 0, samples.Length);
        Assert.True(instrument.Reads > 0);
        Assert.All(samples, s => Assert.Equal(0, s));
        var sender = new Thread(() => preview.SendMidi(MidiEvent.FromRawMessage(0x00643c90)));
        sender.Start(); sender.Join();
        for (int i = 0; i < 50; i++) { preview.Pump(); preview.Read(samples, 0, samples.Length); }
        Assert.True(instrument.Active);
        Assert.All(samples, s => Assert.Equal(0.25f, s));
        Assert.All(instrument.EventThreads, id => Assert.Equal(instrument.OwnerThread, id));
        Assert.Equal(0, instrument.Panics);
        preview.SendMidi(MidiEvent.FromRawMessage(0x00003c80));
        for (int i = 0; i < 2; i++) { preview.Pump(); preview.Read(samples, 0, samples.Length); }
        Assert.False(instrument.Active);
        Assert.All(samples, s => Assert.Equal(0, s));
    });

    [Fact]
    public void PanicFlushesBufferedAudio_AndDisposeStopsInstrument() => OnSta(() =>
    {
        var instrument = new Instrument();
        var preview = new InteractiveVstPreview(instrument, Dispatcher.CurrentDispatcher);
        preview.SendMidi(MidiEvent.FromRawMessage(0x00643c90));
        preview.Pump();
        preview.Panic(); preview.Pump();
        var samples = new float[2048];
        preview.Read(samples, 0, samples.Length);
        Assert.False(instrument.Active);
        Assert.All(samples, s => Assert.Equal(0, s));
        Assert.Equal(1, instrument.Panics);
        preview.Dispose(); preview.Dispose();
        Assert.Equal(2, instrument.Panics);
        Assert.False(instrument.Active);
        preview.Read(samples, 0, samples.Length);
        Assert.All(samples, s => Assert.Equal(0, s));
    });

    [Fact]
    public void Supports20MsWasapiPulls_WithoutDropoutOrSilenceGaps() => OnSta(() =>
    {
        var instrument = new Instrument();
        using var preview = new InteractiveVstPreview(instrument, Dispatcher.CurrentDispatcher);
        preview.SendMidi(MidiEvent.FromRawMessage(0x00643c90)); // NoteOn C4

        // 20 ms Stereo @ 48 kHz = 1920 floats pro Live-WASAPI-Pull
        var wasapiBlock = new float[1920];
        preview.Pump();
        preview.Read(wasapiBlock, 0, wasapiBlock.Length);
        Assert.All(wasapiBlock, s => Assert.Equal(0.25f, s));
        Assert.False(HardwareReadAhead.NeedsWorker((IWaveProvider)preview));
    });

    [Fact]
    public void RecordsMidiNotesWithZeroBasedTiming() => OnSta(() =>
    {
        var instrument = new Instrument();
        using var preview = new InteractiveVstPreview(instrument, Dispatcher.CurrentDispatcher);
        preview.StartMidiRecording();
        Assert.True(preview.IsRecordingMidi);

        preview.SendMidi(MidiEvent.FromRawMessage(0x00643c90)); // NoteOn C4
        Thread.Sleep(60);
        preview.SendMidi(MidiEvent.FromRawMessage(0x00003c80)); // NoteOff C4

        var notes = preview.StopMidiRecording();
        Assert.False(preview.IsRecordingMidi);
        var recorded = Assert.Single(notes);
        Assert.Equal(60, recorded.Pitch);
        Assert.InRange(recorded.StartSeconds, 0.0, 0.05);
        Assert.True(recorded.DurationSeconds >= 0.05);
    });

    [Fact]
    public void MultitrackWaveProvider_DuringRecording_StreamsEvenWhenProjectIsEmpty() => OnSta(() =>
    {
        var project = new MultitrackProject();
        var instrument = new Instrument();
        using var preview = new InteractiveVstPreview(instrument, Dispatcher.CurrentDispatcher);
        preview.SendMidi(MidiEvent.FromRawMessage(0x00643c90));

        var provider = new MultitrackWaveProvider(project, liveOverlay: preview, extendForRecording: true);
        var buf = new byte[1024 * 8];
        var read = provider.Read(buf, 0, buf.Length);
        Assert.Equal(buf.Length, read);
        var floats = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, float>(buf);
        Assert.Contains(floats.ToArray(), s => Math.Abs(s) > 0.1f);
        Assert.True(provider.AudibleFrame(0) > 0);
    });

    [Fact]
    [Trait("Category", "Hardware")]
    public void Dx7LiveOverlay_WavePlusMidiRecording_ProducesAudioAndDisposesCleanly() => OnSta(() =>
    {
        const string dx7Path = @"C:\Program Files\Common Files\VST3\Arturia\DX7 V.vst3";
        if (!System.IO.File.Exists(dx7Path) && !System.IO.Directory.Exists(dx7Path))
            return; // Nur lokal mit installiertem Arturia DX7 V ausführen

        // 1. Wie VstPluginDialog: öffnen, State speichern, schließen
        byte[]? savedState;
        var module = Vst3ModulePool.GetOrLoad(dx7Path);
        var classInfo = Vst3InstrumentCatalog.LoadCache().FirstOrDefault(d => d.Path.Equals(dx7Path, StringComparison.OrdinalIgnoreCase))?.ClassInfo
            ?? Vst3EffectCatalog.ResolveClassInfo(module, "");
        using (var dialogPlugin = module.CreatePlugin(classInfo, 44100, 512))
        {
            savedState = dialogPlugin.SaveState();
        }

        // 2. Projekt mit vorhandener WAV-Spur + DX7-Live-Spur
        var project = new MultitrackProject();
        var wavTrack = project.AddEmptyTrack();
        var wavSamples = new float[44100 * 2];
        for (var i = 0; i < 44100; i++)
        {
            var s = 0.1f * MathF.Sin(2f * MathF.PI * 220f * i / 44100f);
            wavSamples[i * 2] = s;
            wavSamples[i * 2 + 1] = s;
        }
        using var wavDoc = AudioDocument.FromSamples(wavSamples, 2, 44100, "Backing.wav");
        project.PutClipOnBeat(wavTrack, wavDoc, 0);

        // 3. Spur-Live-Instanz scharfschalten, Note spielen & aufnehmen über gemeinsamen Stream
        using var livePlugin = module.CreatePlugin(classInfo, 44100, 512);
        if (savedState is { Length: > 0 }) livePlugin.LoadState(savedState);
        using var preview = new InteractiveVstPreview(new Vst3MidiInstrument(livePlugin), Dispatcher.CurrentDispatcher);
        var provider = new MultitrackWaveProvider(project, liveOverlay: preview);

        preview.StartMidiRecording(anchorToFirstNote: false);
        preview.SendMidi(MidiEvent.FromRawMessage(0x00643c90)); // NoteOn C4

        var buf = new byte[4096 * 8];
        float maxPeak = 0;
        for (var b = 0; b < 6; b++)
        {
            provider.Read(buf, 0, buf.Length);
            var floats = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, float>(buf);
            foreach (var f in floats) maxPeak = Math.Max(maxPeak, Math.Abs(f));
        }
        Assert.True(maxPeak > 0.05f, $"Erwartete hörbares Audio, aber Peak war {maxPeak}");

        Thread.Sleep(80);
        preview.SendMidi(MidiEvent.FromRawMessage(0x00003c80)); // NoteOff C4
        var notes = preview.StopMidiRecording();
        Assert.Single(notes);

        // 4. Aufgenommene Noten über DX7 rendern
        var rendered = Vst3OfflineRenderer.RenderInstrumentNotes(livePlugin, 44100, notes, 0.5f);
        Assert.True(rendered.Max(Math.Abs) > 0.005f, "Gerenderte DX7-Melodie darf nicht stumm sein.");
    });
}
