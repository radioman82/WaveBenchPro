using System.IO;
using NAudio.Wave;

namespace WellenEditor;

internal static class AudioWorkingCopy
{
    internal static bool ContentEquals(AudioDocument first, AudioDocument second, long sourceOffset = 0, long? sourceLength = null)
    {
        if (first.SampleRate != second.SampleRate || first.Channels != second.Channels || (sourceLength ?? first.FrameCount - sourceOffset) != second.FrameCount) return false;
        var raw = first.CaptureProjectSource();
        using var a = new AudioSliceSource(raw, sourceOffset, sourceLength ?? raw.FrameCount - sourceOffset);
        using var b = second.CaptureProjectSource();
        var left = new float[4096 * a.Channels]; var right = new float[left.Length];
        for (long offset = 0; offset < a.FrameCount;)
        {
            var count = (int)Math.Min(4096, a.FrameCount - offset);
            if (a.ReadFrames(offset, left, 0, count) != count || b.ReadFrames(offset, right, 0, count) != count) return false;
            if (!System.Runtime.InteropServices.MemoryMarshal.AsBytes(left.AsSpan(0, count * a.Channels)).SequenceEqual(
                System.Runtime.InteropServices.MemoryMarshal.AsBytes(right.AsSpan(0, count * a.Channels)))) return false;
            offset += count;
        }
        return true;
    }
    internal static async Task<AudioDocument> CreateAsync(AudioDocument source, CancellationToken token, string? root = null, long sourceOffset = 0, long? sourceLength = null)
    {
        var raw = source.CaptureProjectSource();
        using var snapshot = new AudioSliceSource(raw, sourceOffset, sourceLength ?? raw.FrameCount - sourceOffset);
        if (snapshot.FrameCount * (double)snapshot.Channels * 4 > uint.MaxValue - 1024d)
            throw new NotSupportedException("Die Bearbeitungskopie überschreitet das WAV-Limit.");
        var directory = Path.Combine(root ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WaveBenchPro", "ClipEdits"), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var file = Path.Combine(directory, "working.wav");
        void Cleanup()
        {
            try { File.Delete(file); Directory.Delete(directory, false); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        try
        {
            await Task.Run(() =>
            {
                using var writer = new WaveFileWriter(file, WaveFormat.CreateIeeeFloatWaveFormat(snapshot.SampleRate, snapshot.Channels));
                var samples = new float[4096 * snapshot.Channels];
                for (long position = 0; position < snapshot.FrameCount;)
                {
                    token.ThrowIfCancellationRequested();
                    var count = (int)Math.Min(4096, snapshot.FrameCount - position);
                    if (snapshot.ReadFrames(position, samples, 0, count) != count) throw new EndOfStreamException("Bearbeitungskopie unvollständig.");
                    writer.WriteSamples(samples, 0, count * snapshot.Channels); position += count;
                }
            }, token);
            token.ThrowIfCancellationRequested();
            var copy = AudioDocument.Load(file);
            copy.DisplayName = source.DisplayName + " (Kopie)";
            copy.OwnTemporaryMedia(Cleanup);
            return copy;
        }
        catch { Cleanup(); throw; }
    }
}
