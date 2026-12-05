using System;
using System.Windows.Threading;
using NAudio.Midi;
using NAudio.Wave;

namespace WellenEditor;

/// <summary>Continuously processes an instrument on its UI thread, including silent blocks.
/// MIDI callbacks enqueue events only; they never enter the plugin.</summary>
internal sealed class InteractiveVstPreview : ISampleProvider, IHardwareReadyWaveProvider, IDisposable
{
    private readonly IMidiInstrument instrument;
    private readonly LiveMidiInstrument live;
    private readonly DispatcherTimer timer;
    private readonly object gate = new();
    private readonly float[] ring = new float[8192];
    private readonly float[] chunk = new float[256];
    private int read, write, count;
    private volatile bool disposed;
    private MidiIn? input;
    public WaveFormat WaveFormat => instrument.WaveFormat;
    public bool HardwareReady => true;
    public float Volume { get; set; } = 1;
    public event Action<Exception>? Failed;

    public InteractiveVstPreview(IMidiInstrument instrument, Dispatcher dispatcher)
    {
        this.instrument = instrument;
        live = new LiveMidiInstrument(instrument);
        timer = new DispatcherTimer(TimeSpan.FromMilliseconds(5), DispatcherPriority.Normal,
            (_, _) => Pump(), dispatcher);
        timer.Start();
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

    internal void SendMidi(MidiEvent? message) { if (!disposed && message is not null) live.Send(message); }

    public void Panic()
    {
        if (disposed) return;
        live.AllSoundOff();
        lock (gate) { read = write = count = 0; }
    }

    internal void Pump()
    {
        if (disposed) return;
        try
        {
            while (true)
            {
                lock (gate) { if (count >= 2048) return; }
                int n = live.Read(chunk.AsSpan());
                if (n <= 0) { chunk.AsSpan().Clear(); n = chunk.Length; }
                lock (gate)
                {
                    for (int i = 0; i < n; i++)
                    {
                        float value = chunk[i] * Math.Clamp(Volume, 0, 3);
                        ring[write] = float.IsFinite(value) ? Math.Clamp(value, -0.95f, 0.95f) : 0;
                        write = (write + 1) % ring.Length;
                        count++;
                    }
                }
            }
        }
        catch (Exception ex) { timer.Stop(); Failed?.Invoke(ex); }
    }

    public int Read(Span<float> buffer)
    {
        lock (gate)
        {
            int n = Math.Min(buffer.Length, count);
            for (int i = 0; i < n; i++) { buffer[i] = ring[read]; read = (read + 1) % ring.Length; }
            count -= n;
            buffer.Slice(n).Clear();
        }
        return buffer.Length;
    }
    public int Read(float[] buffer, int offset, int length) => Read(buffer.AsSpan(offset, length));

    public void Dispose()
    {
        if (disposed) return;
        timer.Stop();
        try { SetInput(null); }
        finally
        {
            disposed = true;
            try { instrument.AllSoundOff(); }
            finally { (instrument as IDisposable)?.Dispose(); }
            lock (gate) { read = write = count = 0; }
        }
    }
}
