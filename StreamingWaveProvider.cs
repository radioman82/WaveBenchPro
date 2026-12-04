using NAudio.Wave;
using System.Runtime.InteropServices;

namespace WellenEditor;

/// <summary>
/// Adaptiert eine blockweise <see cref="IAudioSource"/> an NAudio, ohne das
/// Quelldokument vollständig in den Speicher zu laden. Der interne Float-Puffer
/// entsteht einmal beim Erzeugen des Providers und wird im Audio-Thread wiederverwendet.
/// </summary>
internal interface IRewindableWaveProvider : IWaveProvider
{
    void Rewind();
    void Seek(long frameOffset);
}

internal sealed class StreamingWaveProvider : IRewindableWaveProvider, IDisposable
{
    private readonly IAudioSource source;
    private readonly long startFrame;
    private readonly long endFrame;
    private readonly float[] sampleBuffer;
    private readonly float[] peaks;
    private readonly float[] rms;
    private bool clipped;
    private long positionFrame;
    private long pendingSeekFrame = -1;
    private bool disposed;

    public StreamingWaveProvider(IAudioSource source, long startFrame, long frameCount, int bufferFrames = 4096)
    {
        this.source = source ?? throw new ArgumentNullException(nameof(source));
        if (startFrame < 0) throw new ArgumentOutOfRangeException(nameof(startFrame));
        if (frameCount < 0) throw new ArgumentOutOfRangeException(nameof(frameCount));
        if (bufferFrames < 1) throw new ArgumentOutOfRangeException(nameof(bufferFrames));

        this.startFrame = Math.Min(startFrame, source.FrameCount);
        positionFrame = this.startFrame;
        endFrame = Math.Min(source.FrameCount, positionFrame + frameCount);
        sampleBuffer = new float[checked(bufferFrames * source.Channels)];
        peaks = new float[source.Channels];
        rms = new float[source.Channels];
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(source.SampleRate, source.Channels);
    }

    public WaveFormat WaveFormat { get; }
    public IReadOnlyList<float> Peaks => peaks;
    public IReadOnlyList<float> Rms => rms;
    public bool Clipped => clipped;

    public int Read(byte[] buffer, int offset, int count)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        return Read(buffer.AsSpan(offset, count));
    }

    public int Read(Span<byte> buffer)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        var seekTarget = Interlocked.Exchange(ref pendingSeekFrame, -1);
        if (seekTarget >= 0) positionFrame = seekTarget;
        var bytesPerFrame = WaveFormat.BlockAlign;
        var requestedFrames = Math.Min(buffer.Length / bytesPerFrame, sampleBuffer.Length / WaveFormat.Channels);
        if (requestedFrames <= 0 || positionFrame >= endFrame) return 0;

        requestedFrames = (int)Math.Min(requestedFrames, endFrame - positionFrame);
        var framesRead = source.ReadFrames(positionFrame, sampleBuffer, 0, requestedFrames);
        if (framesRead <= 0) return 0;

        Array.Clear(peaks);
        Array.Clear(rms);
        clipped = false;
        for (var sample = 0; sample < framesRead * WaveFormat.Channels; sample++)
        {
            var channel = sample % WaveFormat.Channels;
            var value = sampleBuffer[sample];
            peaks[channel] = Math.Max(peaks[channel], Math.Abs(value));
            rms[channel] += value * value;
            clipped |= Math.Abs(value) >= 1f;
        }
        for (var channel = 0; channel < rms.Length; channel++) rms[channel] = MathF.Sqrt(rms[channel] / framesRead);

        var bytesRead = framesRead * bytesPerFrame;
        MemoryMarshal.AsBytes(sampleBuffer.AsSpan(0, framesRead * WaveFormat.Channels)).CopyTo(buffer);
        positionFrame += framesRead;
        return bytesRead;
    }

    public void Rewind()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        Volatile.Write(ref pendingSeekFrame, startFrame);
    }

    public void Seek(long frameOffset)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        var target = Math.Clamp(startFrame + Math.Max(0, frameOffset), startFrame, endFrame);
        Volatile.Write(ref pendingSeekFrame, target);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        source.Dispose();
    }
}

/// <summary>Wiederholt einen seekbaren Provider ohne Spieler-Neustart und ohne Lücke am Schleifenende.</summary>
internal sealed class LoopingWaveProvider : IWaveProvider, IDisposable, IHardwareReadyWaveProvider
{
    private readonly IRewindableWaveProvider source;

    public bool LoopEnabled { get; set; } = true;

    public LoopingWaveProvider(IRewindableWaveProvider source)
    {
        this.source = source ?? throw new ArgumentNullException(nameof(source));
        WaveFormat = source.WaveFormat;
    }

    public WaveFormat WaveFormat { get; }
    public bool HardwareReady => source is IHardwareReadyWaveProvider { HardwareReady: true } or ArrayWaveProvider;

    public int Read(byte[] buffer, int offset, int count)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        return Read(buffer.AsSpan(offset, count));
    }

    public int Read(Span<byte> buffer)
    {
        var written = 0;
        while (written < buffer.Length)
        {
            var read = source.Read(buffer.Slice(written));
            if (read > 0)
            {
                written += read;
                continue;
            }

            if (!LoopEnabled) return written;

            source.Rewind();
            read = source.Read(buffer.Slice(written));
            if (read <= 0) return written;
            written += read;
        }
        return written;
    }

    public void Seek(long frameOffset) => source.Seek(frameOffset);

    public void Dispose()
    {
        if (source is IDisposable disposable) disposable.Dispose();
    }
}

/// <summary>
/// Misst die Blöcke genau an der Stelle, an der WASAPI sie anfordert. Damit ist
/// das Meter nicht von einer UI-Zeitberechnung oder der Fenstergröße abhängig.
/// </summary>
internal sealed class MeteringWaveProvider : IWaveProvider, IDisposable, IHardwareReadyWaveProvider
{
    private const int BucketFrames = 256;
    private const int BucketCapacity = 1024;

    private readonly IWaveProvider source;
    private readonly float[] peaks;
    private readonly float[] rms;
    private readonly float[][] bucketPeaks;
    private readonly float[][] bucketRms;
    private readonly long[] bucketStarts;
    private readonly long[] bucketEnds;
    private readonly bool[] bucketClipped;
    private readonly object bucketLock = new();
    private int bucketWriteIndex;
    private int bucketCount;
    private int clipped;
    private long totalFramesRead;

    public MeteringWaveProvider(IWaveProvider source)
    {
        this.source = source ?? throw new ArgumentNullException(nameof(source));
        WaveFormat = source.WaveFormat;
        peaks = new float[WaveFormat.Channels];
        rms = new float[WaveFormat.Channels];
        bucketPeaks = Enumerable.Range(0, BucketCapacity).Select(_ => new float[WaveFormat.Channels]).ToArray();
        bucketRms = Enumerable.Range(0, BucketCapacity).Select(_ => new float[WaveFormat.Channels]).ToArray();
        bucketStarts = new long[BucketCapacity];
        bucketEnds = new long[BucketCapacity];
        bucketClipped = new bool[BucketCapacity];
    }

    public WaveFormat WaveFormat { get; }
    public bool HardwareReady => source is PreparedMultitrackPlayback or MultitrackWaveProvider or ArrayWaveProvider or LoopingWaveProvider or IHardwareReadyWaveProvider { HardwareReady: true };
    public IReadOnlyList<float> Peaks => peaks;
    public IReadOnlyList<float> Rms => rms;
    public bool Clipped => Volatile.Read(ref clipped) != 0;
    public long TotalFramesRead => Volatile.Read(ref totalFramesRead);
    public long AudibleFrame(int latencyFrames) => Math.Max(0, Volatile.Read(ref totalFramesRead) - latencyFrames);

    public bool TrySeek(long frameOffset)
    {
        if (source is LoopingWaveProvider looping) looping.Seek(frameOffset);
        else if (source is IRewindableWaveProvider rewindable) rewindable.Seek(frameOffset);
        else return false;
        var target = Math.Max(0, frameOffset);
        Interlocked.Exchange(ref totalFramesRead, target);
        lock (bucketLock) { bucketWriteIndex = 0; bucketCount = 0; }
        return true;
    }

    public bool TryGetLevelsAtFrame(long frame, float[] peaksOut, float[] rmsOut, out bool clippedOut)
    {
        clippedOut = false;
        lock (bucketLock)
        {
            if (bucketCount == 0) return false;
            var bestIdx = -1;
            var bestDist = long.MaxValue;
            for (var i = 0; i < bucketCount; i++)
            {
                var idx = (bucketWriteIndex - 1 - i + BucketCapacity) % BucketCapacity;
                var start = bucketStarts[idx];
                var end = bucketEnds[idx];
                if (frame >= start && frame < end)
                {
                    bestIdx = idx;
                    break;
                }
                var dist = frame < start ? start - frame : frame - end;
                if (dist < bestDist)
                {
                    bestDist = dist;
                    bestIdx = idx;
                }
            }
            if (bestIdx < 0) return false;
            var ch = Math.Min(peaksOut.Length, WaveFormat.Channels);
            Array.Copy(bucketPeaks[bestIdx], peaksOut, ch);
            Array.Copy(bucketRms[bestIdx], rmsOut, Math.Min(rmsOut.Length, WaveFormat.Channels));
            clippedOut = bucketClipped[bestIdx];
            return true;
        }
    }

    public int Read(byte[] buffer, int offset, int count)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        return Read(buffer.AsSpan(offset, count));
    }

    public int Read(Span<byte> buffer)
    {
        var bytesRead = source.Read(buffer);
        if (bytesRead <= 0) return bytesRead;

        Array.Clear(peaks);
        Array.Clear(rms);
        Volatile.Write(ref clipped, 0);
        var samples = MemoryMarshal.Cast<byte, float>(buffer.Slice(0, bytesRead));
        var channels = WaveFormat.Channels;
        var frames = samples.Length / channels;
        var baseFrame = Interlocked.Add(ref totalFramesRead, frames) - frames;
        for (var index = 0; index < samples.Length; index++)
        {
            var channel = index % channels;
            var value = samples[index];
            peaks[channel] = Math.Max(peaks[channel], Math.Abs(value));
            rms[channel] += value * value;
            if (Math.Abs(value) >= 1f) Volatile.Write(ref clipped, 1);
        }
        for (var channel = 0; channel < rms.Length; channel++) rms[channel] = MathF.Sqrt(rms[channel] / Math.Max(1, frames));

        lock (bucketLock)
        {
            var frameOffset = 0;
            while (frameOffset < frames)
            {
                var chunkFrames = Math.Min(BucketFrames, frames - frameOffset);
                var bPeaks = bucketPeaks[bucketWriteIndex];
                var bRms = bucketRms[bucketWriteIndex];
                Array.Clear(bPeaks);
                Array.Clear(bRms);
                var bClip = false;
                var startSample = frameOffset * channels;
                var endSample = (frameOffset + chunkFrames) * channels;
                for (var s = startSample; s < endSample; s++)
                {
                    var ch = s % channels;
                    var v = samples[s];
                    var abs = Math.Abs(v);
                    if (abs > bPeaks[ch]) bPeaks[ch] = abs;
                    bRms[ch] += v * v;
                    if (abs >= 1f) bClip = true;
                }
                for (var ch = 0; ch < channels; ch++) bRms[ch] = MathF.Sqrt(bRms[ch] / Math.Max(1, chunkFrames));
                bucketStarts[bucketWriteIndex] = baseFrame + frameOffset;
                bucketEnds[bucketWriteIndex] = baseFrame + frameOffset + chunkFrames;
                bucketClipped[bucketWriteIndex] = bClip;
                bucketWriteIndex = (bucketWriteIndex + 1) % BucketCapacity;
                if (bucketCount < BucketCapacity) bucketCount++;
                frameOffset += chunkFrames;
            }
        }
        return bytesRead;
    }

    public void Dispose()
    {
        if (source is IDisposable disposable) disposable.Dispose();
    }
}
