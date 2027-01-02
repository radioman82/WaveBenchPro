namespace WaveBenchPro;

/// <summary>
/// Ein bewusst kleines Mehrspurprojekt: Clips verweisen auf offene Dokumente,
/// verändern diese nicht und werden erst beim Mixdown zusammen gerechnet.
/// </summary>
public sealed class MultitrackProject
{
    private const long MaxMixdownBytes = 256L * 1024 * 1024;
    private readonly List<MultitrackTrack> tracks = new();
    private readonly List<TrackEffectSlot> masterEffects = new();
    private readonly List<ProjectMarker> markers = new();
    private readonly Dictionary<AudioDocument, Guid> sourceIds = new();
    private int nextTrackNumber = 1;

    /// <summary>Stable project identity used by project files and recovery data.</summary>
    public Guid Id { get; private set; } = Guid.NewGuid();
    internal void RestoreRecoveryIdentity(Guid id) => Id = id != Guid.Empty ? id : throw new ArgumentException("Ungültige Recovery-Identität.");
    public string Name { get; internal set; } = "Unbenanntes Projekt";

    public IReadOnlyList<MultitrackTrack> Tracks => tracks;
    public ProjectMetadata Metadata { get; set; } = new();
    public IReadOnlyList<ProjectMarker> Markers => markers;
    public ProjectMarker AddMarker(string name, long frame)
        => AddMarker(Guid.NewGuid(), name, frame);
    internal ProjectMarker AddMarker(Guid id, string name, long frame)
    {
        if (id == Guid.Empty || markers.Any(existing => existing.Id == id)) throw new ArgumentException("Ungültige Marker-ID.", nameof(id));
        var cleanName = string.IsNullOrWhiteSpace(name) ? $"Marker {markers.Count + 1}" : name.Trim();
        var marker = new ProjectMarker(id, cleanName, Math.Max(0, frame));
        markers.Add(marker);
        markers.Sort((a, b) => a.Frame.CompareTo(b.Frame));
        return marker;
    }
    public bool RemoveMarker(Guid id) => markers.RemoveAll(m => m.Id == id) > 0;
    public void ClearMarkers() => markers.Clear();
    public ProjectMarker? NextMarker(long afterFrame) => markers.FirstOrDefault(m => m.Frame > afterFrame);
    public ProjectMarker? PreviousMarker(long beforeFrame) => markers.LastOrDefault(m => m.Frame < beforeFrame);
    internal TrackEffectSlot[] MasterEffects => masterEffects.ToArray();
    public bool MasterEffectsBypassed { get; set; }
    internal void SetMasterEffects(IEnumerable<TrackEffectSlot> effects)
    {
        ArgumentNullException.ThrowIfNull(effects);
        masterEffects.Clear();
        masterEffects.AddRange(effects);
    }
    internal TrackEffectSlot[] EffectiveMasterEffects => MasterEffectsBypassed ? Array.Empty<TrackEffectSlot>() : MasterEffects;
    public int SampleRate { get; private set; } = 44100;
    public double Bpm { get; private set; } = 120;
    private bool explicitTempo;
    public double FramesPerBeat => SampleRate * 60d / Bpm;

    // UI-Zustand, der mit dem Projekt persistiert werden soll (Screenpositionen pro Dokument).
    public long? SelectionStart { get; internal set; }
    public long? SelectionEnd { get; internal set; }
    public long? CursorPosition { get; internal set; }
    public double? VerticalZoom { get; internal set; }
    public long? ViewportStart { get; internal set; }
    public long? ViewportFrames { get; internal set; }
    public double? HorizontalZoom { get; internal set; }

    internal Guid SourceId(AudioDocument source)
    {
        if (!sourceIds.TryGetValue(source, out var id)) sourceIds.Add(source, id = Guid.NewGuid());
        return id;
    }
    internal void RegisterSource(AudioDocument source, Guid id) => sourceIds[source] = id;

    // Persistente Loop-Zustände aus dem Player (loopSelection ist transient und bleibt bewusst draußen).
    public bool LoopPlaybackEnabled { get; internal set; }
    public long LoopStartFrame { get; internal set; }
    public long LoopFrameCount { get; internal set; }

    internal static MultitrackProject Restore(int sampleRate, double bpm, string? name = null, Guid? id = null)
    {
        if (sampleRate is < 8000 or > 384000 || !double.IsFinite(bpm) || bpm is < 30 or > 300)
            throw new ArgumentOutOfRangeException(nameof(sampleRate));
        return new MultitrackProject { Id = id ?? Guid.NewGuid(), SampleRate = sampleRate, Bpm = bpm, explicitTempo = true, Name = string.IsNullOrWhiteSpace(name) ? "Unbenanntes Projekt" : name.Trim() };
    }

    public void Add(AudioDocument source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (tracks.Count == 0) SampleRate = source.SampleRate;
        tracks.Add(new MultitrackTrack(source, nextTrackNumber++, SampleRate));
    }

    public MultitrackTrack AddEmptyTrack()
    {
        var track = new MultitrackTrack(null, nextTrackNumber++, SampleRate);
        tracks.Add(track);
        return track;
    }

    /// <summary>Reorders tracks by stable id and renumbers them 1..n.</summary>
    internal void ReorderTracks(IReadOnlyList<Guid> orderedIds)
    {
        ArgumentNullException.ThrowIfNull(orderedIds);
        if (orderedIds.Count != tracks.Count || orderedIds.Distinct().Count() != tracks.Count)
            throw new ArgumentException("Die neue Reihenfolge muss jede Spur genau einmal enthalten.", nameof(orderedIds));
        var byId = tracks.ToDictionary(t => t.Id);
        if (orderedIds.Any(id => !byId.ContainsKey(id)))
            throw new ArgumentException("Unbekannte Spur-ID in der neuen Reihenfolge.", nameof(orderedIds));
        for (var i = 0; i < orderedIds.Count; i++)
        {
            var track = byId[orderedIds[i]];
            track.Number = i + 1;
            tracks[i] = track;
        }
        nextTrackNumber = tracks.Count + 1;
    }

    public void SetBpm(double bpm)
    {
        if (!double.IsFinite(bpm) || bpm is < 30 or > 300) throw new ArgumentOutOfRangeException(nameof(bpm), "BPM muss zwischen 30 und 300 liegen.");
        // Project tempo defines the grid; audio positions and stretch are
        // independent and must not move or change implicitly.
        foreach (var clip in tracks.SelectMany(track => track.Clips).Where(clip => clip.FollowProjectTempo && clip.SourceBpm.HasValue))
        {
            clip.DurationScale = clip.SourceBpm!.Value / bpm;
            clip.TargetBpm = bpm;
        }
        Bpm = bpm;
        explicitTempo = true;
    }

    public void PutClipOnBeat(MultitrackTrack track, AudioDocument source, double beat)
    {
        ArgumentNullException.ThrowIfNull(track);
        ArgumentNullException.ThrowIfNull(source);
        if (!tracks.Contains(track)) throw new InvalidOperationException("Die Spur gehört nicht zu diesem Projekt.");
        // A filename can suggest a tempo, but it is not reliable metadata.
        // Import must preserve both the project tempo and the source duration.
        track.SetClip(source, (long)Math.Round(Math.Max(0, Math.Round(beat)) * FramesPerBeat));
    }

    /// <summary>Apply explicitly confirmed source and target tempos to one clip only.</summary>
    public void AdaptClipTempo(MultitrackTrack track, MultitrackClip clip, double sourceBpm, double targetBpm)
    {
        ArgumentNullException.ThrowIfNull(track);
        ArgumentNullException.ThrowIfNull(clip);
        if (!tracks.Contains(track) || !track.Clips.Contains(clip))
            throw new InvalidOperationException("Der Clip gehört nicht zu diesem Projekt.");
        if (!double.IsFinite(sourceBpm) || sourceBpm is < 30 or > 300 ||
            !double.IsFinite(targetBpm) || targetBpm is < 30 or > 300)
            throw new ArgumentOutOfRangeException(nameof(sourceBpm), "Tempo muss zwischen 30 und 300 BPM liegen.");
        clip.DurationScale = sourceBpm / targetBpm;
        clip.SourceBpm = sourceBpm;
        clip.TargetBpm = targetBpm;
    }

    internal static double? ReadSampleTempo(AudioDocument source)
    {
        var name = System.IO.Path.GetFileNameWithoutExtension(source.DisplayName);
        // Bevorzuge explizite Angaben wie "130 BPM" oder "120bpm"
        var explicitMatch = System.Text.RegularExpressions.Regex.Match(name, @"(?<bpm>\d{2,3})\s*(?:bpm|BPM)\b");
        if (explicitMatch.Success && double.TryParse(explicitMatch.Groups["bpm"].Value, out var expBpm) && expBpm is >= 30 and <= 300)
            return expBpm;

        // Andernfalls alle Zahlen durchgehen und die erste im Bereich 30..300 nehmen
        var matches = System.Text.RegularExpressions.Regex.Matches(name, @"(?:^|[_\s-])(?<bpm>\d{2,3})(?=[_\s-]|$)");
        foreach (System.Text.RegularExpressions.Match match in matches)
        {
            if (double.TryParse(match.Groups["bpm"].Value, out var bpm) && bpm is >= 30 and <= 300)
                return bpm;
        }
        return null;
    }

    public void Remove(MultitrackTrack track) => tracks.Remove(track);

    /// <summary>Remove every placement of one organizer document, preserving other clips and track settings.</summary>
    internal int RemoveSource(AudioDocument source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var removed = 0;
        foreach (var track in tracks.ToArray())
        {
            var count = track.RemoveSourceClips(source);
            removed += count;
            // Only remove lanes emptied by this action. Explicitly created empty
            // lanes and instrument/MIDI tracks retain their independent state.
            if (count > 0 && !track.HasClip && !track.IsInstrumentTrack) tracks.Remove(track);
        }
        sourceIds.Remove(source);
        return removed;
    }

    public long TimelineFrames => tracks.Where(track => track.HasClip).DefaultIfEmpty().Max(track => track?.EndFrame ?? 0);

    // Capture on the UI thread. Documents stay owned by the open editor; edits and
    // closing documents stop playback before changing their backing sources.
    internal MultitrackProject Snapshot()
    {
        var copy = new MultitrackProject { Id = Id, Name = Name, SampleRate = SampleRate, Bpm = Bpm, explicitTempo = explicitTempo, Metadata = Metadata with { } };
        copy.SelectionStart = SelectionStart; copy.SelectionEnd = SelectionEnd; copy.CursorPosition = CursorPosition;
        copy.VerticalZoom = VerticalZoom; copy.ViewportStart = ViewportStart; copy.ViewportFrames = ViewportFrames;
        copy.HorizontalZoom = HorizontalZoom;
        foreach (var source in tracks.SelectMany(track => track.Clips).Select(clip => clip.Source).Distinct())
            copy.RegisterSource(source, SourceId(source));
        copy.LoopPlaybackEnabled = LoopPlaybackEnabled; copy.LoopStartFrame = LoopStartFrame; copy.LoopFrameCount = LoopFrameCount;
        copy.MasterEffectsBypassed = MasterEffectsBypassed;
        copy.SetMasterEffects(masterEffects.Select(effect => effect with { VstState = effect.VstState?.ToArray() }));
        foreach (var track in tracks)
        {
            var target = copy.AddEmptyTrack();
            target.Id = track.Id; target.Name = track.Name; target.Gain = track.Gain; target.Pan = track.Pan;
            target.Number = track.Number; target.Expanded = track.Expanded;
            target.Muted = track.Muted; target.Solo = track.Solo;
            target.EffectsBypassed = track.EffectsBypassed;
            target.Instrument = track.Instrument;
            target.MissingInstrument = track.MissingInstrument;
            target.InstrumentState = track.InstrumentState?.ToArray();
            target.InstrumentPattern = track.InstrumentPattern;
            target.InstrumentCustomNotes = track.InstrumentCustomNotes;
            target.InstrumentBpm = track.InstrumentBpm;
            target.SetEffects(track.Effects.Select(effect => effect with { VstState = effect.VstState?.ToArray() }));
            foreach (var clip in track.Clips)
            {
                target.SetClip(clip.Source, clip.StartFrame);
                target.Clips[^1].Id = clip.Id;
                target.Clips[^1].DurationScale = clip.DurationScale;
                target.Clips[^1].SourceOffsetFrames = clip.SourceOffsetFrames;
                target.Clips[^1].SourceLengthFrames = clip.SourceLengthFrames;
                target.Clips[^1].GainDb = clip.GainDb;
                target.Clips[^1].FadeInMs = clip.FadeInMs;
                target.Clips[^1].FadeOutMs = clip.FadeOutMs;
                target.Clips[^1].Name = clip.Name;
                target.Clips[^1].ColorHex = clip.ColorHex;
                target.Clips[^1].SourceBpm = clip.SourceBpm;
                target.Clips[^1].TargetBpm = clip.TargetBpm;
                target.Clips[^1].FollowProjectTempo = clip.FollowProjectTempo;
            }
        }
        copy.markers.AddRange(markers);
        copy.nextTrackNumber = nextTrackNumber;
        return copy;
    }

    internal MultitrackProject IsolateTrack(MultitrackTrack track)
    {
        var copy = new MultitrackProject { SampleRate = SampleRate, Bpm = Bpm };
        copy.tracks.Add(track);
        return copy;
    }

    public float[] RenderMixdown()
        => RenderMixdown(null);

    internal float[] RenderMixdown(TrackEffectChainRenderer.VstRenderer? vstRenderer)
    {
        var solo = tracks.Any(track => track.Solo && track.HasClip);
        var audible = tracks.Where(track => track.HasClip && !track.Muted && (!solo || track.Solo)).ToArray();
        if (audible.Length == 0) throw new InvalidOperationException("Keine hörbare Spur vorhanden.");
        var frames = audible.Max(track => track.EndFrame);
        if (frames < 0 || frames > Array.MaxLength / 2 || checked(frames * sizeof(float) * 2) > MaxMixdownBytes)
            throw new NotSupportedException("Der Mixdown überschreitet das Speicherlimit von 256 MiB für einen einzelnen Samplepuffer.");
        var provider = new MultitrackWaveProvider(this, vstRenderer, failOnVstPreparationError: true);
        var result = new float[checked((int)(frames * 2))];
        provider.Read(System.Runtime.InteropServices.MemoryMarshal.AsBytes(result.AsSpan()));
        return result;
    }
}

public sealed record ProjectMarker(Guid Id, string Name, long Frame);

public sealed record ProjectMetadata(string Title = "", string Artist = "", string Album = "", string Genre = "", string Comment = "");

public sealed class MultitrackTrack
{
    internal MultitrackTrack(AudioDocument? source, int number, int projectSampleRate)
    {
        Source = source;
        Number = number;
        ProjectSampleRate = projectSampleRate;
        name = source is null ? CoreLocalization.Format("MultitrackProject_Track", number) : source.DisplayName;
        if (source is not null) Clips.Add(new MultitrackClip(source, 0));
    }

    private string name;
    public int Number { get; internal set; }
    public Guid Id { get; internal set; } = Guid.NewGuid();
    public int ProjectSampleRate { get; }
    public AudioDocument? Source { get; private set; }
    public string Name { get => name; set => name = string.IsNullOrWhiteSpace(value) ? CoreLocalization.Format("MultitrackProject_Track", Number) : value.Trim(); }
    public long StartFrame { get => Clips.FirstOrDefault()?.StartFrame ?? 0; set { if (Clips.Count > 0) Clips[0].StartFrame = Math.Max(0, value); } }
    public List<MultitrackClip> Clips { get; } = new();
    public double Gain { get; set; } = 1;
    // One atomic state keeps mixer reads consistent while the UI switches modes.
    private int playbackState; // 0 = normal, 1 = muted, 2 = solo
    public bool Muted
    {
        get => Volatile.Read(ref playbackState) == 1;
        set { if (value) Interlocked.Exchange(ref playbackState, 1); else Interlocked.CompareExchange(ref playbackState, 0, 1); }
    }
    public bool Solo
    {
        get => Volatile.Read(ref playbackState) == 2;
        set { if (value) Interlocked.Exchange(ref playbackState, 2); else Interlocked.CompareExchange(ref playbackState, 0, 2); }
    }
    public double Pan { get; set; }
    public bool Expanded { get; set; }
    public Vst3InstrumentDescriptor? Instrument { get; set; }
    // Identification only, never a project-supplied executable path.
    internal ProjectFileFormat.Vst? MissingInstrument { get; set; }
    public byte[]? InstrumentState { get; set; }
    public InstrumentPattern? InstrumentPattern { get; set; }
    public string? InstrumentCustomNotes { get; set; }
    public double? InstrumentBpm { get; set; }
    public bool IsInstrumentTrack => Instrument is not null || MissingInstrument is not null;
    public bool HasMidiNotes => !string.IsNullOrWhiteSpace(InstrumentCustomNotes);
    public bool SupportsInstrumentSelection => IsInstrumentTrack || HasMidiNotes;
    private TrackEffectSlot[] effects = Array.Empty<TrackEffectSlot>();
    internal TrackEffectSlot[] Effects => Volatile.Read(ref effects);
    public bool EffectsBypassed { get; set; }
    internal TrackEffectSlot[] EffectiveEffects => EffectsBypassed ? Array.Empty<TrackEffectSlot>() : Effects;
    internal void SetEffects(IEnumerable<TrackEffectSlot> value) => Volatile.Write(ref effects, value.ToArray());
    public bool HasClip => Clips.Count > 0;
    public long EndFrame => Clips.Count == 0 ? 0 : Clips.Max(clip => checked(clip.StartFrame + (long)Math.Ceiling(clip.SourceFrameCount * clip.DurationScale * ProjectSampleRate / clip.Source.SampleRate)));
    public string StartText => TimeSpan.FromSeconds(StartFrame / (double)Math.Max(1, ProjectSampleRate)).ToString(@"m\:ss\.fff");
    public double ClipLeft { get; private set; }
    public double ClipWidth { get; private set; } = 36;
    public string ClipLabel => Source is null ? CoreLocalization.GetResource("MultitrackProject_DropAudioFromLeft") : Source.DisplayName;

    internal void SetClip(AudioDocument source, long startFrame)
    {
        Source = source;
        Clips.Add(new MultitrackClip(source, Math.Max(0, startFrame)));
        if (name.StartsWith("Spur ", StringComparison.Ordinal) || name.StartsWith("Track ", StringComparison.Ordinal)) name = source.DisplayName;
    }

    internal int RemoveSourceClips(AudioDocument source)
    {
        var removed = Clips.RemoveAll(clip => ReferenceEquals(clip.Source, source));
        if (removed > 0 || ReferenceEquals(Source, source)) Source = Clips.LastOrDefault()?.Source;
        return removed;
    }

    internal void InsertClip(MultitrackClip clip) { Clips.Add(clip); Source = clip.Source; }
    internal void RemoveClip(MultitrackClip clip) { Clips.Remove(clip); Source = Clips.LastOrDefault()?.Source; }
    internal void ReplacePlacement(MultitrackClip original, MultitrackClip replacement)
    {
        var index = Clips.IndexOf(original);
        if (index < 0) throw new InvalidOperationException("Clip ist nicht mehr auf dieser Spur.");
        Clips[index] = replacement; Source = Clips.LastOrDefault()?.Source;
    }

    internal void ReplaceClip(AudioDocument source, long startFrame)
    {
        Source = source;
        Clips.Clear();
        Clips.Add(new MultitrackClip(source, Math.Max(0, startFrame)));
        if (name.StartsWith("Spur ", StringComparison.Ordinal) || name.StartsWith("Track ", StringComparison.Ordinal)) name = source.DisplayName;
    }

    internal void ReplaceClipsSource(AudioDocument source)
    {
        Source = source;
        if (Clips.Count == 0)
        {
            Clips.Add(new MultitrackClip(source, 0));
            return;
        }
        var updated = Clips.Select(c => new MultitrackClip(source, c.StartFrame) { Id = c.Id, DurationScale = c.DurationScale, GainDb = c.GainDb, FadeInMs = c.FadeInMs, FadeOutMs = c.FadeOutMs }).ToList();
        Clips.Clear();
        Clips.AddRange(updated);
    }

    internal void SetTimelineLayout(double framesPerBeat, double pixelsPerBeat)
    {
        if (Source is null) { ClipLeft = 0; ClipWidth = 760; return; }
        ClipLeft = Math.Round(StartFrame / Math.Max(1d, framesPerBeat) * pixelsPerBeat);
        ClipWidth = Math.Max(36, Math.Round((EndFrame - StartFrame) / Math.Max(1d, framesPerBeat) * pixelsPerBeat));
    }
}

public sealed class MultitrackClip
{
    private double gainDb;
    private double fadeInMs;
    private double fadeOutMs;

    public MultitrackClip(AudioDocument source, long startFrame) { Source = source; StartFrame = startFrame; }
    public AudioDocument Source { get; }
    public Guid Id { get; internal set; } = Guid.NewGuid();
    public long StartFrame { get; set; }
    public double DurationScale { get; internal set; } = 1;
    public long SourceOffsetFrames { get; internal set; }
    public long? SourceLengthFrames { get; internal set; }
    public long SourceFrameCount
    {
        get
        {
            var count = SourceLengthFrames ?? Source.FrameCount - SourceOffsetFrames;
            if (SourceOffsetFrames < 0 || count < 0 || SourceOffsetFrames > Source.FrameCount || count > Source.FrameCount - SourceOffsetFrames)
                throw new System.IO.InvalidDataException("Clip-Quellbereich liegt außerhalb der Audiodatei.");
            return count;
        }
    }
    internal TimeSpan SourceDuration => TimeSpan.FromSeconds(SourceFrameCount / (double)Source.SampleRate);
    internal IAudioSource OpenClipSource(bool snapshot = false)
    {
        var count = SourceFrameCount;
        var source = snapshot ? Source.CaptureProjectSource() : Source.OpenBlockSource();
        return new AudioSliceSource(source, SourceOffsetFrames, count);
    }
    public string? Name { get; set; }
    public string? ColorHex { get; set; }
    public double? SourceBpm { get; internal set; }
    public double? TargetBpm { get; internal set; }
    public bool FollowProjectTempo { get; internal set; }
    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? Source.DisplayName : Name;
    internal MultitrackClip CopyAt(long startFrame) => new(Source, startFrame)
    {
        SourceOffsetFrames = SourceOffsetFrames,
        SourceLengthFrames = SourceLengthFrames,
        DurationScale = DurationScale,
        GainDb = GainDb,
        FadeInMs = FadeInMs,
        FadeOutMs = FadeOutMs,
        Name = Name,
        ColorHex = ColorHex,
        SourceBpm = SourceBpm,
        TargetBpm = TargetBpm,
        FollowProjectTempo = FollowProjectTempo
    };
    internal MultitrackClip CopyWithSource(AudioDocument source) => new(source, StartFrame)
    {
        Id = Id,
        DurationScale = DurationScale,
        GainDb = GainDb,
        FadeInMs = FadeInMs,
        FadeOutMs = FadeOutMs,
        Name = Name,
        ColorHex = ColorHex,
        SourceBpm = SourceBpm,
        TargetBpm = TargetBpm,
        FollowProjectTempo = FollowProjectTempo
    };
    public double GainDb { get => gainDb; set => gainDb = double.IsFinite(value) ? Math.Clamp(value, -60, 24) : 0; }
    public double FadeInMs { get => fadeInMs; set => fadeInMs = double.IsFinite(value) ? Math.Clamp(value, 0, 600000) : 0; }
    public double FadeOutMs { get => fadeOutMs; set => fadeOutMs = double.IsFinite(value) ? Math.Clamp(value, 0, 600000) : 0; }

    internal bool HasGainOrFade => GainDb != 0 || FadeInMs > 0 || FadeOutMs > 0;
    internal float LinearGain => GainDb == 0 ? 1f : (float)Math.Pow(10d, GainDb / 20d);

    internal static float ComputeEnvelope(long frameInClip, long totalFrames, float linearGain, int fadeInFrames, int fadeOutFrames)
    {
        var env = linearGain;
        if (fadeInFrames > 0 && frameInClip < fadeInFrames)
            env *= (float)(frameInClip / (double)fadeInFrames);
        var remaining = totalFrames - 1 - frameInClip;
        if (fadeOutFrames > 0 && remaining >= 0 && remaining < fadeOutFrames)
            env *= (float)(remaining / (double)fadeOutFrames);
        return env;
    }
}