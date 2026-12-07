namespace WellenEditor;

/// <summary>Standalone EditView split. Does not access or modify a multitrack project.</summary>
internal static class DocumentSplit
{
    internal static (AudioDocument Left, AudioDocument Right) CopyAtCursor(AudioDocument source, int frame)
    {
        if (frame <= 0 || frame >= source.FrameCount) throw new ArgumentOutOfRangeException(nameof(frame));
        if (source.FrameCount * (double)source.Channels * 4 > 128 * 1024 * 1024)
            throw new NotSupportedException("Die Datei ist zum Teilen in Bearbeitungskopien zu groß (128 MiB).");
        using var snapshot = source.CaptureProjectSource();
        var left = new float[checked(frame * source.Channels)];
        var right = new float[checked((source.FrameCount - frame) * source.Channels)];
        if (snapshot.ReadFrames(0, left, 0, frame) != frame ||
            snapshot.ReadFrames(frame, right, 0, source.FrameCount - frame) != source.FrameCount - frame)
            throw new System.IO.EndOfStreamException("Die Audiodatei konnte nicht vollständig geteilt werden.");
        AudioDocument? first = null;
        try
        {
            first = AudioDocument.FromSamples(left, source.Channels, source.SampleRate);
            var second = AudioDocument.FromSamples(right, source.Channels, source.SampleRate);
            first.DisplayName = source.DisplayName + " – Teil 1";
            second.DisplayName = source.DisplayName + " – Teil 2";
            first.MarkModified(); second.MarkModified();
            return (first, second);
        }
        catch { first?.Dispose(); throw; }
    }
}
