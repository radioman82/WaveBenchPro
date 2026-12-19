namespace WellenEditor;

/// <summary>Owned block reader over a non-destructive source window.</summary>
internal sealed class AudioSliceSource : IAudioSource
{
    private readonly IAudioSource source;
    private readonly long offset;
    public int SampleRate => source.SampleRate;
    public int Channels => source.Channels;
    public int BitsPerSample => source.BitsPerSample;
    public long FrameCount { get; }
    internal AudioSliceSource(IAudioSource source, long offset, long count)
    {
        if (offset < 0 || count < 0 || offset > source.FrameCount || count > source.FrameCount - offset)
        { source.Dispose(); throw new System.IO.InvalidDataException("Clip-Quellbereich liegt außerhalb der Audiodatei."); }
        this.source = source; this.offset = offset; FrameCount = count;
    }
    public int ReadFrames(long startFrame, float[] buffer, int bufferOffsetFrames, int frameCount)
    {
        if (startFrame < 0 || frameCount < 0) throw new ArgumentOutOfRangeException(nameof(startFrame));
        if (startFrame >= FrameCount) return 0;
        return source.ReadFrames(checked(offset + startFrame), buffer, bufferOffsetFrames, (int)Math.Min(frameCount, FrameCount - startFrame));
    }
    public void Dispose() => source.Dispose();
}
