using System;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Midi;
using NAudio.Wave;
using Xunit;

namespace WaveBenchPro.Tests;

public class VstPluginAccessTests
{
    [Fact]
    public async Task Post_ExecutesOnPluginThread_WhileHoldingSyncGate()
    {
        using var access = new VstPluginAccess();
        var callerThread = Environment.CurrentManagedThreadId;
        var executedThread = -1;
        var gateHeldInsideCommand = false;
        await access.Post(() =>
        {
            executedThread = Environment.CurrentManagedThreadId;
            gateHeldInsideCommand = Monitor.IsEntered(access.SyncGate);
        });
        Assert.True(gateHeldInsideCommand, "Kommando muss unter dem SyncGate laufen.");
        Assert.NotEqual(callerThread, executedThread);
    }

    [Fact]
    public async Task SyncGate_SerializesCommandAgainstExternalGateHolder()
    {
        using var access = new VstPluginAccess();
        using var gateHeld = new ManualResetEventSlim();
        using var releaseGate = new ManualResetEventSlim();

        // Externe Seite (z. B. Echtzeit-Read) hält das Gate.
        var external = Task.Run(() =>
        {
            lock (access.SyncGate)
            {
                gateHeld.Set();
                releaseGate.Wait(TimeSpan.FromSeconds(10));
            }
        });
        Assert.True(gateHeld.Wait(TimeSpan.FromSeconds(10)));

        var commandRan = false;
        var command = access.Post(() => commandRan = true);
        await Task.Delay(200);
        Assert.False(commandRan, "Kommando darf nicht laufen, während ein externer Pfad das Gate hält.");

        releaseGate.Set();
        await external;
        await command;
        Assert.True(commandRan);
    }

    [Fact]
    public async Task PostOfT_ReturnsResult_AndExceptionFaultsTaskWithoutKillingThread()
    {
        using var access = new VstPluginAccess();
        Assert.Equal(42, await access.Post(() => 42));
        await Assert.ThrowsAsync<InvalidOperationException>(() => access.Post<int>(() => throw new InvalidOperationException("boom")));
        Assert.Equal(7, await access.Post(() => 7));
    }

    [Fact]
    public async Task InteractivePreview_WithExternalGate_WithRenderGateUsesThatGate()
    {
        using var access = new VstPluginAccess();
        var instrument = new StubInstrument();
        using var preview = new InteractiveVstPreview(instrument, null!, access.SyncGate);

        using var gateHeld = new ManualResetEventSlim();
        using var releaseGate = new ManualResetEventSlim();
        var external = Task.Run(() =>
        {
            lock (access.SyncGate)
            {
                gateHeld.Set();
                releaseGate.Wait(TimeSpan.FromSeconds(10));
            }
        });
        Assert.True(gateHeld.Wait(TimeSpan.FromSeconds(10)));

        var captureRan = false;
        var capture = Task.Run(() => preview.WithRenderGate(() => captureRan = true));
        await Task.Delay(200);
        Assert.False(captureRan, "WithRenderGate muss das externe Gate verwenden.");

        releaseGate.Set();
        await external;
        await capture;
        Assert.True(captureRan);
    }

    private sealed class StubInstrument : IMidiInstrument
    {
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(44100, 2);
        public void ProcessMidiEvent(MidiEvent e) { }
        public void AllSoundOff() { }
        public int Read(Span<float> buffer) { buffer.Clear(); return buffer.Length; }
        public int Read(float[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
    }
}