using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows.Threading;
using NAudio.Midi;
using NAudio.Wave;
using Xunit;

namespace WellenEditor.Tests;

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
        preview.Pump(); preview.Read(samples, 0, samples.Length);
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
        preview.Dispose(); preview.Dispose();
        Assert.Equal(1, instrument.Panics);
        Assert.False(instrument.Active);
        preview.Read(samples, 0, samples.Length);
        Assert.All(samples, s => Assert.Equal(0, s));
    });
}
