namespace WellenEditor;

internal enum StudioClipboardKind
{
    None,
    AudioSelection,
    ClipBatch
}

/// <summary>Gemeinsamer typisierter Clipboard-Zustand für EditView-Audio und Multitrack-Clips.</summary>
internal static class StudioClipboard
{
    public static StudioClipboardKind Kind { get; private set; } = StudioClipboardKind.None;
    public static AudioSelectionData? Audio => AudioClipboard.Current;
    public static ClipBatchOperations.Entry[] Clips { get; private set; } = [];

    public static void SetAudio(AudioSelectionData audio)
    {
        AudioClipboard.Set(audio);
        Kind = StudioClipboardKind.AudioSelection;
    }

    public static void SetClips(ClipBatchOperations.Entry[] entries)
    {
        Clips = entries ?? [];
        if (Clips.Length > 0)
            Kind = StudioClipboardKind.ClipBatch;
        else if (Kind == StudioClipboardKind.ClipBatch)
            Kind = AudioClipboard.Current is not null ? StudioClipboardKind.AudioSelection : StudioClipboardKind.None;
    }

    public static void ClearClipsMatching(AudioDocument source)
    {
        if (Clips.Length == 0) return;
        if (Clips.Any(e => ReferenceEquals(e.Clip.Source, source)))
            SetClips([]);
    }
}
