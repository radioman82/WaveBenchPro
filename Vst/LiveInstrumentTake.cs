using System.IO;
using System.Runtime.InteropServices;
using NAudio.Wave;

namespace WellenEditor;

/// <summary>Copies the actual live render to a reserved SPSC queue. Disk and peak work never run on the audio thread.</summary>
internal sealed class LiveInstrumentTake : IAsyncDisposable
{
    internal const int PacketFrames = 256;
    internal readonly record struct Peak(long Frame, int Frames, float Minimum, float Maximum);
    private readonly CapturePacketQueue queue;
    private readonly Task writerTask;
    private readonly object peakGate = new();
    private readonly List<Peak> peaks = new();
    private readonly WaveFormat format;
    private long frames;
    private int completed, overflow;
    private Exception? writerError;
    private bool adopted;
    internal string Path { get; }
    internal long FrameCount => Interlocked.Read(ref frames);
    internal Exception? Error => Volatile.Read(ref writerError);
    internal bool Overflowed => Volatile.Read(ref overflow) != 0;

    internal LiveInstrumentTake(int sampleRate, string? directory = null, int queuePackets = 512,
        Func<string, WaveFormat, IRecordingSink>? sinkFactory = null)
    {
        directory ??= System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WaveBenchPro", "LiveRecordings");
        Directory.CreateDirectory(directory);
        Path = System.IO.Path.Combine(directory, "take-" + Guid.NewGuid().ToString("N") + ".wav");
        format = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, 2);
        queue = new CapturePacketQueue(queuePackets, PacketFrames * format.BlockAlign);
        IRecordingSink sink;
        try { sink = (sinkFactory ?? ((path, wave) => new WaveFileRecordingSink(path, wave)))(Path, format); }
        catch { queue.Dispose(); throw; }
        writerTask = Task.Factory.StartNew(() => Write(sink), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    // Single audio producer; completion is called only after detaching under the render gate.
    internal void Append(ReadOnlySpan<float> samples)
    {
        if (Volatile.Read(ref completed) != 0 || Overflowed || Error is not null) return;
        for (var start = 0; start < samples.Length;)
        {
            var count = Math.Min(PacketFrames * 2, samples.Length - start);
            if (count % 2 != 0 || !queue.TryWrite(MemoryMarshal.AsBytes(samples.Slice(start, count))))
            { Volatile.Write(ref overflow, 1); return; }
            Interlocked.Add(ref frames, count / 2);
            start += count;
        }
    }

    private void Write(IRecordingSink sink)
    {
        long position = 0;
        try
        {
            using (sink)
                while (queue.TryRead(out var block))
                {
                    sink.Write(block!.Buffer, 0, block.BytesRecorded);
                    var samples = MemoryMarshal.Cast<byte, float>(block.Buffer.AsSpan(0, block.BytesRecorded));
                    float min = 0, max = 0;
                    foreach (var sample in samples) { min = Math.Min(min, sample); max = Math.Max(max, sample); }
                    var count = samples.Length / 2;
                    lock (peakGate) peaks.Add(new(position, count, min, max));
                    position += count;
                    queue.ReleaseRead();
                }
        }
        catch (Exception error) { Volatile.Write(ref writerError, error); }
    }

    // UI thread only. Reads visible peak buckets, never PCM data or the growing WAV file.
    internal void ReadPeaks(long start, long end, Span<float> minima, Span<float> maxima)
    {
        minima.Clear(); maxima.Clear();
        if (end <= start || minima.Length == 0 || maxima.Length != minima.Length) return;
        lock (peakGate)
        {
            var lo = 0; var hi = peaks.Count;
            while (lo < hi) { var mid = (lo + hi) / 2; if (peaks[mid].Frame + peaks[mid].Frames <= start) lo = mid + 1; else hi = mid; }
            for (var index = lo; index < peaks.Count && peaks[index].Frame < end; index++)
            {
                var peak = peaks[index];
                var from = (int)Math.Clamp((peak.Frame - start) * (double)minima.Length / (end - start), 0, minima.Length - 1);
                var to = (int)Math.Clamp((peak.Frame + peak.Frames - start) * (double)minima.Length / (end - start), from, minima.Length - 1);
                for (var column = from; column <= to; column++)
                { minima[column] = Math.Min(minima[column], peak.Minimum); maxima[column] = Math.Max(maxima[column], peak.Maximum); }
            }
        }
    }

    internal async Task<AudioDocument?> CompleteAsync(string name)
    {
        if (Interlocked.Exchange(ref completed, 1) == 0) queue.Complete();
        await writerTask.ConfigureAwait(false);
        if (Error is not null || Overflowed)
            throw new IOException("Liveaufnahme unvollständig. Die vorhandenen Audiodaten bleiben gesichert unter: " + Path,
                Error ?? new IOException("Der Datenträger konnte der Liveaufnahme nicht folgen."));
        if (FrameCount == 0) return null;
        var document = await Task.Run(() => AudioDocument.Load(Path)).ConfigureAwait(false);
        document.DisplayName = name;
        document.MarkModified(); // The next reference save must adopt this private recording as a project asset.
        document.OwnTemporaryMedia(() => { try { File.Delete(Path); } catch (IOException) { } catch (UnauthorizedAccessException) { } });
        adopted = true;
        return document;
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref completed, 1) == 0) queue.Complete();
        await writerTask.ConfigureAwait(false);
        queue.Dispose();
        // Failed takes remain available for recovery, never silently delete recorded audio.
        if (!adopted && FrameCount == 0 && Error is null && !Overflowed)
            try { File.Delete(Path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
