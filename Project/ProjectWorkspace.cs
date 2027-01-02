using System.IO;

namespace WaveBenchPro;

/// <summary>Transactional UI-facing project state, testable without a visible window.</summary>
internal sealed class ProjectWorkspace : IDisposable
{
    private readonly List<IDisposable> recoveryLeases = new();
    private long revision;
    private bool dirty;
    private Dictionary<AudioDocument, long> savedSources = new();
    private readonly ProjectHistory history = new();
    private readonly HashSet<AudioDocument> retiredDocuments = new();
    internal ProjectWorkspace() => history.Reset(Project);
    internal bool CanUndo => history.CanUndo;
    internal bool CanRedo => history.CanRedo;
    internal bool RetainsSource(AudioDocument source) => history.Retains(source);
    internal void RetireDocument(AudioDocument source) => retiredDocuments.Add(source);
    internal void Undo()
    {
        if (IsBusy) throw new InvalidOperationException("Projekt-I/O läuft noch.");
        Project = history.Undo(Project); revision++; IsDirty = true;
        if (Path is not null) Project.Name = System.IO.Path.GetFileNameWithoutExtension(Path);
    }
    internal void Redo()
    {
        if (IsBusy) throw new InvalidOperationException("Projekt-I/O läuft noch.");
        Project = history.Redo(Project); revision++; IsDirty = true;
        if (Path is not null) Project.Name = System.IO.Path.GetFileNameWithoutExtension(Path);
    }
    private void ResetHistory()
    {
        history.Reset(Project);
        foreach (var source in retiredDocuments.ToArray())
            if (!Project.Tracks.Any(track => track.Clips.Any(clip => ReferenceEquals(clip.Source, source))))
            { source.Dispose(); retiredDocuments.Remove(source); }
    }
    internal MultitrackProject Project { get; private set; } = new();
    internal string? Path { get; private set; }
    internal ProjectSaveMode Mode { get; private set; }
    internal bool IsDirty { get => dirty || Versions(Project).Any(pair => !savedSources.TryGetValue(pair.Key, out var version) || version != pair.Value); private set => dirty = value; }
    internal bool IsBusy { get; private set; }
    internal void MarkDirty() { history.Record(Project); revision++; IsDirty = true; }
    internal ClipOperations.Result Execute(ClipOperations.Request request)
    {
        if (IsBusy) throw new InvalidOperationException("Projekt-I/O läuft noch.");
        var result = ClipOperations.Execute(Project, request);
        MarkDirty();
        return result;
    }
    internal void MarkClean() { savedSources = Versions(Project); IsDirty = false; }

    // === Unified Transaction Contract (P001-E1) ===
    // All project-structure mutations must go through Execute with a descriptive Request.
    // This guarantees a single history stack for GUI + MCP, atomic dirty marking, and consistent undo/redo.

    internal sealed record ProjectOperationRequest(
        string OperationName,          // "add_track" | "remove_track" | "set_track_effects" | "set_master_effects" | "set_bpm" | "add_marker" | "remove_marker" | "set_track_props" | "reorder_tracks"
        Guid? TargetId = null,         // Track.Id or Clip.Id where applicable
        string? TargetName = null,     // human readable name for logging
        object? Payload = null         // operation-specific data
    );

    internal void ExecuteProject(ProjectOperationRequest request)
    {
        if (IsBusy) throw new InvalidOperationException("Projekt-I/O läuft noch.");
        ValidateProjectOperation(request);
        var rollback = Project.Snapshot();

        try
        {
            switch (request.OperationName)
            {
                case "record_instrument_take":
                    var take = (InstrumentTakePayload)request.Payload!;
                    var recordingTrack = Project.Tracks.First(t => t.Id == request.TargetId);
                    recordingTrack.SetClip(take.Source, take.StartFrame);
                    recordingTrack.InstrumentCustomNotes = take.Notes;
                    recordingTrack.InstrumentPattern = InstrumentPattern.CustomNotes;
                    recordingTrack.InstrumentState = take.State ?? recordingTrack.InstrumentState;
                    recordingTrack.InstrumentBpm = Project.Bpm;
                    break;
                case "import_audio":
                    ImportAudio((ImportAudioPayload)request.Payload!);
                    break;
                case "import_midi":
                    ImportMidi((ImportMidiPayload)request.Payload!);
                    break;
                case "import_midi_into_existing_tracks":
                    MidiTemplateImporter.ApplyToProject(Project, ((ImportMidiIntoExistingTracksPayload)request.Payload!).Plan);
                    break;
                case "place_clip":
                    PlaceClip(request.TargetId, (PlaceClipPayload)request.Payload!);
                    break;
                case "place_clips_batch":
                    PlaceClipsBatch(request.TargetId, (PlaceClipsBatchPayload)request.Payload!);
                    break;
                case "apply_instrument_preset":
                    ApplyInstrumentPreset(request.TargetId!.Value, (ApplyInstrumentPresetPayload)request.Payload!);
                    break;
                case "remove_source":
                    Project.RemoveSource(((RemoveSourcePayload)request.Payload!).Source);
                    break;
                case "replace_instrument":
                    var replacement = (AssignInstrumentPayload)request.Payload!;
                    var replacementTrack = Project.Tracks.First(t => t.Id == request.TargetId);
                    replacementTrack.Instrument = replacement.Descriptor;
                    replacementTrack.InstrumentState = replacement.InstrumentState;
                    replacementTrack.MissingInstrument = null;
                    if (replacement.RenderedAudio is { FrameCount: > 0 } renderedDoc)
                    {
                        var startFrame = replacementTrack.Clips.Count > 0 ? replacementTrack.Clips.Min(c => c.StartFrame) : 0L;
                        replacementTrack.ReplaceClip(renderedDoc, startFrame);
                    }
                    break;
                case "assign_instrument":
                    var instrument = (AssignInstrumentPayload)request.Payload!;
                    var instrumentTrack = request.TargetId is { } id
                        ? Project.Tracks.First(t => t.Id == id) : Project.AddEmptyTrack();
                    instrumentTrack.Instrument = instrument.Descriptor;
                    instrumentTrack.MissingInstrument = null;
                    instrumentTrack.InstrumentState = null;
                    instrumentTrack.InstrumentCustomNotes = null;
                    instrumentTrack.InstrumentBpm = Project.Bpm;
                    if (request.TargetId is null) instrumentTrack.Name = instrument.Descriptor.Name;
                    break;
                case "assign_instruments":
                    var instruments = (AssignInstrumentsPayload)request.Payload!;
                    for (var index = 0; index < instruments.Descriptors.Count; index++)
                    {
                        var reuse = index == 0 && request.TargetId is not null;
                        var track = reuse ? Project.Tracks.First(t => t.Id == request.TargetId) : Project.AddEmptyTrack();
                        track.Instrument = instruments.Descriptors[index];
                        track.MissingInstrument = null;
                        track.InstrumentState = null;
                        track.InstrumentCustomNotes = null;
                        track.InstrumentBpm = Project.Bpm;
                        if (!reuse) track.Name = instruments.Descriptors[index].Name;
                    }
                    break;
                case "add_track":
                    AddTrack(request.Payload as AddTrackPayload);
                    break;
                case "remove_track":
                    RemoveTrack(request.TargetId!.Value);
                    break;
                case "set_all_track_state":
                    var states = (SetAllTrackStatePayload)request.Payload!;
                    foreach (var member in Project.Tracks)
                        if (states.Solo) member.Solo = states.Value; else member.Muted = states.Value;
                    break;
                case "set_track_effects":
                    SetTrackEffects(request.TargetId!.Value, request.Payload as SetTrackEffectsPayload);
                    break;
                case "set_master_effects":
                    SetMasterEffects(request.Payload as SetMasterEffectsPayload);
                    break;
                case "set_bpm":
                    SetBpm(request.Payload as SetBpmPayload);
                    break;
                case "add_marker":
                    AddMarker((string)request.TargetName!, (long)request.Payload!);
                    break;
                case "remove_marker":
                    RemoveMarker(request.TargetId!.Value);
                    break;
                case "set_track_props":
                    SetTrackProps(request.TargetId!.Value, request.Payload as SetTrackPropsPayload);
                    break;
                case "reorder_tracks":
                    ReorderTracks(request.Payload as ReorderTracksPayload);
                    break;
                case "quantize_track":
                    QuantizeTrack(request.TargetId!.Value, (QuantizeTrackPayload)request.Payload!);
                    break;
                default:
                    throw new InvalidOperationException($"Unbekannte Projekt-Operation: {request.OperationName}");
            }
        }
        catch
        {
            Project = rollback;
            throw;
        }

        MarkDirty();
    }

    private void ValidateProjectOperation(ProjectOperationRequest request)
    {
        switch (request.OperationName)
        {
            case "set_all_track_state":
                if (request.Payload is not SetAllTrackStatePayload)
                    throw new ArgumentException("Ungültiger gemeinsamer Spurzustand.", nameof(request));
                break;
            case "replace_instrument":
                if (request.Payload is not AssignInstrumentPayload { Descriptor: not null } ||
                    !Project.Tracks.Any(track => track.Id == request.TargetId && track.SupportsInstrumentSelection))
                    throw new InvalidOperationException("Ein Instrument kann nur auf einer Instrumenten- oder MIDI-Spur gewechselt werden.");
                break;
            case "remove_source":
                if (request.Payload is not RemoveSourcePayload { Source: not null } remove ||
                    !Project.Tracks.Any(track => track.Clips.Any(clip => ReferenceEquals(clip.Source, remove.Source))))
                    throw new InvalidOperationException("Die Audioquelle gehört nicht zum aktuellen Projekt.");
                break;
            case "record_instrument_take":
                if (request.Payload is not InstrumentTakePayload take || take.Source.FrameCount == 0 || take.StartFrame < 0 ||
                    take.Source.SampleRate != Project.SampleRate || !Project.Tracks.Any(t => t.Id == request.TargetId && t.IsInstrumentTrack))
                    throw new InvalidOperationException("Kein gültiges Instrumenten-Aufnahmeziel.");
                _ = checked(take.StartFrame + take.Source.FrameCount);
                break;
            case "import_audio":
                if (request.Payload is not ImportAudioPayload audio || audio.Sources.Count == 0 ||
                    audio.Sources.Any(source => source is null || source.FrameCount == 0) || audio.StartFrame < 0)
                    throw new ArgumentException("Keine gültigen Audiodaten zum Einfügen.", nameof(request));
                if (audio.TrackId is { } audioTrackId && !Project.Tracks.Any(t => t.Id == audioTrackId && !t.IsInstrumentTrack))
                    throw new InvalidOperationException("Audio bitte auf eine Audiospur oder freie Fläche ziehen.");
                // Check the whole batch before changing any track.
                var end = audio.StartFrame;
                foreach (var source in audio.Sources)
                    end = checked(end + (long)Math.Ceiling(source.FrameCount * (double)Project.SampleRate / source.SampleRate));
                break;
            case "import_midi":
                if (request.Payload is not ImportMidiPayload midi || midi.Tracks.Count == 0 ||
                    midi.Tracks.Any(t => t is null || t.PreviewAudio is null || t.PreviewAudio.FrameCount == 0 || string.IsNullOrWhiteSpace(t.CustomNotesJson)) ||
                    midi.StartFrame < 0)
                    throw new ArgumentException("Keine gültigen MIDI-Spuren zum Einfügen.", nameof(request));
                foreach (var item in midi.Tracks)
                    _ = checked(midi.StartFrame + (long)Math.Ceiling(item.PreviewAudio.FrameCount * (double)Project.SampleRate / item.PreviewAudio.SampleRate));
                break;
            case "import_midi_into_existing_tracks":
                if (request.Payload is not ImportMidiIntoExistingTracksPayload { Plan: not null } existingMidi)
                    throw new ArgumentException("MIDI-Importplan fehlt.", nameof(request));
                foreach (var item in existingMidi.Plan.MatchedTracks)
                    if (item.RenderedAudio is null || item.RenderedAudio.FrameCount == 0)
                        throw new ArgumentException($"Ungültige Audiodaten für Spur '{item.TrackName}'.", nameof(request));
                break;
            case "assign_instruments":
                if (request.Payload is not AssignInstrumentsPayload batch || batch.Descriptors is null ||
                    batch.Descriptors.Count == 0 || batch.Descriptors.Any(descriptor => descriptor is null))
                    throw new ArgumentException("Keine gültigen Instrumente ausgewählt.", nameof(request));
                if (request.TargetId is { } batchTarget && !Project.Tracks.Any(t => t.Id == batchTarget && t.Clips.Count == 0 && !t.IsInstrumentTrack))
                    throw new InvalidOperationException("Instrumente benötigen eine leere Audiospur oder eine neue Spur.");
                break;
            case "assign_instrument":
                if (request.Payload is not AssignInstrumentPayload { Descriptor: not null })
                    throw new ArgumentException("Kein Instrument ausgewählt.", nameof(request));
                if (request.TargetId is { } instrumentId && !Project.Tracks.Any(t => t.Id == instrumentId && t.Clips.Count == 0 && !t.IsInstrumentTrack))
                    throw new InvalidOperationException("Für ein neues Instrument eine leere Spur verwenden.");
                break;
            case "place_clip":
                if (request.Payload is not PlaceClipPayload clipPayload)
                    throw new ArgumentException("Invalid clip payload.", nameof(request));
                if (request.TargetId is { } clipTrackId && !Project.Tracks.Any(t => t.Id == clipTrackId))
                    throw new KeyNotFoundException($"Track {clipTrackId} is not in the project.");
                ValidatePlaceClipPayload(clipPayload);
                break;
            case "place_clips_batch":
                if (request.Payload is not PlaceClipsBatchPayload batchPayload || batchPayload.Clips is null || batchPayload.Clips.Count == 0)
                    throw new ArgumentException("Clip batch payload must contain at least one clip.", nameof(request));
                if (request.TargetId is { } batchTrackId && !Project.Tracks.Any(t => t.Id == batchTrackId))
                    throw new KeyNotFoundException($"Track {batchTrackId} is not in the project.");
                foreach (var item in batchPayload.Clips)
                    ValidatePlaceClipPayload(item);
                break;
            case "apply_instrument_preset":
                if (request.TargetId is null || !Project.Tracks.Any(t => t.Id == request.TargetId.Value))
                    throw new KeyNotFoundException($"Track {request.TargetId} is not in the project.");
                if (request.Payload is not ApplyInstrumentPresetPayload { Descriptor: not null })
                    throw new ArgumentException("Instrument preset payload is missing descriptor.", nameof(request));
                break;
            case "remove_track":
            case "set_track_effects":
            case "set_track_props":
            case "quantize_track":
                if (request.TargetId is null || !Project.Tracks.Any(t => t.Id == request.TargetId.Value))
                    throw new KeyNotFoundException($"Spur {request.TargetId} ist nicht im Projekt.");
                if (request.OperationName == "quantize_track" && request.Payload is not QuantizeTrackPayload)
                    throw new ArgumentException("Quantisierungsdaten fehlen.", nameof(request));
                break;
            case "remove_marker":
                if (request.TargetId is null || !Project.Markers.Any(m => m.Id == request.TargetId.Value))
                    throw new KeyNotFoundException($"Marker {request.TargetId} ist nicht im Projekt.");
                break;
            case "set_bpm":
                var bpmPayload = request.Payload as SetBpmPayload;
                if (bpmPayload is null || !double.IsFinite(bpmPayload.Bpm) || bpmPayload.Bpm is < 30 or > 300)
                    throw new ArgumentOutOfRangeException(nameof(request), "BPM muss zwischen 30 und 300 liegen.");
                break;
            case "reorder_tracks":
                var order = (request.Payload as ReorderTracksPayload)?.TrackIdsInNewOrder;
                if (order is null || order.Count != Project.Tracks.Count ||
                    order.Distinct().Count() != order.Count ||
                    order.Any(id => !Project.Tracks.Any(t => t.Id == id)))
                    throw new ArgumentException("Die neue Spurreihenfolge muss jede Spur genau einmal enthalten.", nameof(request));
                break;
        }
    }

    // --- Payload types ---
    internal sealed record AddTrackPayload(string? Name = null, double? Gain = null, double? Pan = null);
    internal sealed record SetAllTrackStatePayload(bool Solo, bool Value);
    internal sealed record ImportAudioPayload(IReadOnlyList<AudioDocument> Sources, Guid? TrackId, long StartFrame);
    internal sealed record ImportedMidiTrackPayload(string Name, AudioDocument PreviewAudio, string CustomNotesJson, double Bpm);
    internal sealed record ImportMidiPayload(IReadOnlyList<ImportedMidiTrackPayload> Tracks, Guid? TrackId, long StartFrame, double? ProjectBpm = null);
    internal sealed record ImportMidiIntoExistingTracksPayload(MidiTemplateImportPlan Plan);
    internal sealed record AssignInstrumentPayload(Vst3InstrumentDescriptor Descriptor, AudioDocument? RenderedAudio = null, byte[]? InstrumentState = null);
    internal sealed record RemoveSourcePayload(AudioDocument Source);
    internal sealed record AssignInstrumentsPayload(IReadOnlyList<Vst3InstrumentDescriptor> Descriptors);
    internal sealed record InstrumentTakePayload(AudioDocument Source, long StartFrame, string Notes, byte[]? State);
    internal sealed record SetTrackEffectsPayload(IReadOnlyList<TrackEffectSlot> Effects, bool? Bypassed = null);
    internal sealed record SetMasterEffectsPayload(IReadOnlyList<TrackEffectSlot> Effects, bool Bypassed);
    internal sealed record SetBpmPayload(double Bpm);
    internal sealed record SetTrackPropsPayload(string? Name = null, double? Gain = null, double? Pan = null, bool? Muted = null, bool? Solo = null, bool? EffectsBypassed = null);
    internal sealed record ReorderTracksPayload(IReadOnlyList<Guid> TrackIdsInNewOrder);
    internal sealed record QuantizeTrackPayload(string? QuantizedNotes, AudioDocument? RenderedAudio, IReadOnlyList<(Guid ClipId, long StartFrame)>? ClipStarts);
    internal sealed record PlaceClipPayload(
        AudioDocument Source,
        long StartFrame,
        double? DurationScale = null,
        double? GainDb = null,
        double? FadeOutMs = null,
        long? SourceLengthFrames = null,
        bool ClearExisting = false,
        Vst3InstrumentDescriptor? Instrument = null,
        double? InstrumentBpm = null,
        InstrumentPattern? InstrumentPattern = null,
        string? InstrumentCustomNotes = null,
        string? TrackName = null);
    internal sealed record PlaceClipsBatchPayload(IReadOnlyList<PlaceClipPayload> Clips, bool ClearExisting = false, string? TrackName = null);
    internal sealed record ApplyInstrumentPresetPayload(Vst3InstrumentDescriptor Descriptor, byte[]? State, double? DefaultBpm = null);

    private static void ValidatePlaceClipPayload(PlaceClipPayload payload)
    {
        if (payload.Source is null || payload.Source.FrameCount <= 0)
            throw new ArgumentException("Clip source audio must be non-empty.");
        if (payload.StartFrame < 0)
            throw new ArgumentOutOfRangeException(nameof(payload), "Clip start frame must be non-negative.");
        if (payload.DurationScale is { } ds && (!double.IsFinite(ds) || ds <= 0))
            throw new ArgumentOutOfRangeException(nameof(payload), "Clip duration scale must be finite and positive.");
        if (payload.GainDb is { } gdb && (!double.IsFinite(gdb) || gdb is < -60 or > 24))
            throw new ArgumentOutOfRangeException(nameof(payload), "Clip gain dB must be between -60 and +24.");
        if (payload.FadeOutMs is { } fo && (!double.IsFinite(fo) || fo < 0))
            throw new ArgumentOutOfRangeException(nameof(payload), "Clip fade-out duration must be non-negative.");
        if (payload.SourceLengthFrames is { } sl && sl <= 0)
            throw new ArgumentOutOfRangeException(nameof(payload), "Clip source length must be positive.");
        _ = checked(payload.StartFrame + payload.Source.FrameCount);
    }

    private MultitrackTrack ResolveOrCreateTrack(Guid? trackId, string? trackName)
    {
        if (trackId is { } id)
            return Project.Tracks.First(t => t.Id == id);
        var created = Project.AddEmptyTrack();
        if (!string.IsNullOrWhiteSpace(trackName))
            created.Name = trackName.Trim();
        return created;
    }

    private static void ApplyClipPayload(MultitrackTrack track, PlaceClipPayload payload)
    {
        if (payload.ClearExisting)
            track.Clips.Clear();
        if (payload.Instrument is not null)
            track.Instrument = payload.Instrument;
        if (payload.InstrumentBpm.HasValue)
            track.InstrumentBpm = payload.InstrumentBpm.Value;
        if (payload.InstrumentPattern.HasValue)
            track.InstrumentPattern = payload.InstrumentPattern.Value;
        if (payload.InstrumentCustomNotes is not null)
            track.InstrumentCustomNotes = payload.InstrumentCustomNotes;

        track.SetClip(payload.Source, payload.StartFrame);
        var clip = track.Clips.Last();
        if (payload.DurationScale.HasValue) clip.DurationScale = payload.DurationScale.Value;
        if (payload.GainDb.HasValue) clip.GainDb = payload.GainDb.Value;
        if (payload.FadeOutMs.HasValue) clip.FadeOutMs = payload.FadeOutMs.Value;
        if (payload.SourceLengthFrames.HasValue && payload.Source.FrameCount > 0)
            clip.SourceLengthFrames = Math.Clamp(payload.SourceLengthFrames.Value, 1, payload.Source.FrameCount);
    }

    private void PlaceClip(Guid? trackId, PlaceClipPayload payload)
    {
        var track = ResolveOrCreateTrack(trackId, payload.TrackName);
        ApplyClipPayload(track, payload);
    }

    private void PlaceClipsBatch(Guid? trackId, PlaceClipsBatchPayload payload)
    {
        var track = ResolveOrCreateTrack(trackId, payload.TrackName);
        if (payload.ClearExisting)
            track.Clips.Clear();
        foreach (var item in payload.Clips)
            ApplyClipPayload(track, item with { ClearExisting = false });
    }

    private void ApplyInstrumentPreset(Guid trackId, ApplyInstrumentPresetPayload payload)
    {
        var track = Project.Tracks.First(t => t.Id == trackId);
        track.Instrument = payload.Descriptor;
        track.InstrumentState = payload.State;
        if (payload.DefaultBpm.HasValue)
            track.InstrumentBpm ??= payload.DefaultBpm.Value;
    }

    // --- Actual mutators (called only via Execute) ---
    private void ImportAudio(ImportAudioPayload payload)
    {
        var target = payload.TrackId is { } id ? Project.Tracks.First(t => t.Id == id) : null;
        var frame = payload.StartFrame;
        foreach (var source in payload.Sources)
        {
            var track = target ?? Project.AddEmptyTrack();
            if (target is null) track.Name = source.DisplayName;
            track.SetClip(source, frame);
            if (target is not null)
                frame = checked(frame + (long)Math.Ceiling(source.FrameCount * (double)Project.SampleRate / source.SampleRate));
        }
    }
    private void ImportMidi(ImportMidiPayload payload)
    {
        var wasEmpty = Project.Tracks.Count == 0;
        var reusable = payload.TrackId is { } id
            ? Project.Tracks.FirstOrDefault(t => t.Id == id && t.Clips.Count == 0 && !t.SupportsInstrumentSelection)
            : null;
        for (var i = 0; i < payload.Tracks.Count; i++)
        {
            var item = payload.Tracks[i];
            var track = (i == 0 && reusable is not null) ? reusable : Project.AddEmptyTrack();
            track.Name = item.Name;
            track.InstrumentCustomNotes = item.CustomNotesJson;
            track.InstrumentPattern = InstrumentPattern.CustomNotes;
            track.InstrumentBpm = item.Bpm;
            track.SetClip(item.PreviewAudio, payload.StartFrame);
        }
        if (wasEmpty && payload.ProjectBpm is { } bpm && double.IsFinite(bpm) && bpm is >= 30 and <= 300)
            Project.SetBpm(bpm);
    }
    private MultitrackTrack AddTrack(AddTrackPayload? p)
    {
        var track = Project.AddEmptyTrack();
        if (!string.IsNullOrWhiteSpace(p?.Name)) track.Name = p.Name.Trim();
        if (p?.Gain.HasValue == true) track.Gain = p.Gain.Value;
        if (p?.Pan.HasValue == true) track.Pan = p.Pan.Value;
        return track;
    }

    private void RemoveTrack(Guid trackId)
    {
        var track = Project.Tracks.FirstOrDefault(t => t.Id == trackId);
        if (track != null) Project.Remove(track);
    }

    private void SetTrackEffects(Guid trackId, SetTrackEffectsPayload? p)
    {
        var track = Project.Tracks.FirstOrDefault(t => t.Id == trackId);
        if (track != null && p?.Effects != null)
        {
            track.SetEffects(p.Effects);
            if (p.Bypassed.HasValue) track.EffectsBypassed = p.Bypassed.Value;
        }
    }

    private void SetMasterEffects(SetMasterEffectsPayload? p)
    {
        if (p?.Effects != null) Project.SetMasterEffects(p.Effects);
        Project.MasterEffectsBypassed = p?.Bypassed ?? false;
    }

    private void SetBpm(SetBpmPayload? p)
    {
        if (p != null) Project.SetBpm(p.Bpm);
    }

    private void AddMarker(string name, long frame) => Project.AddMarker(name, frame);

    private void RemoveMarker(Guid id) => Project.RemoveMarker(id);

    private void SetTrackProps(Guid trackId, SetTrackPropsPayload? p)
    {
        var track = Project.Tracks.FirstOrDefault(t => t.Id == trackId);
        if (track == null) return;
        if (!string.IsNullOrWhiteSpace(p?.Name)) track.Name = p.Name.Trim();
        if (p?.Gain.HasValue == true) track.Gain = p.Gain.Value;
        if (p?.Pan.HasValue == true) track.Pan = p.Pan.Value;
        if (p?.Muted.HasValue == true) track.Muted = p.Muted.Value;
        if (p?.Solo.HasValue == true) track.Solo = p.Solo.Value;
        if (p?.EffectsBypassed.HasValue == true) track.EffectsBypassed = p.EffectsBypassed.Value;
    }

    private void ReorderTracks(ReorderTracksPayload? p)
    {
        if (p?.TrackIdsInNewOrder == null) return;
        Project.ReorderTracks(p.TrackIdsInNewOrder);
    }

    private void QuantizeTrack(Guid trackId, QuantizeTrackPayload payload)
    {
        var track = Project.Tracks.First(t => t.Id == trackId);
        if (payload.QuantizedNotes is not null)
        {
            track.InstrumentCustomNotes = payload.QuantizedNotes;
            track.InstrumentPattern = InstrumentPattern.CustomNotes;
            track.InstrumentBpm = Project.Bpm;
        }
        if (payload.RenderedAudio is not null)
            track.ReplaceClip(payload.RenderedAudio, 0);
        if (payload.ClipStarts is not null)
            foreach (var (clipId, startFrame) in payload.ClipStarts)
                if (track.Clips.FirstOrDefault(c => c.Id == clipId) is { } clip)
                    clip.StartFrame = startFrame;
    }
    internal void New()
    {
        if (IsBusy) throw new InvalidOperationException("Projekt-I/O läuft noch.");
        Project = new(); savedSources.Clear(); Path = null; Mode = ProjectSaveMode.Reference; IsDirty = false; revision++;
        ResetHistory();
    }
    internal async Task CreateAsync(string path, CancellationToken token, ProjectStorage.IoHooks? hooks = null)
    {
        Begin();
        try
        {
            var fullPath = System.IO.Path.GetFullPath(path);
            if (!fullPath.EndsWith(".wbproj", StringComparison.OrdinalIgnoreCase)) fullPath += ".wbproj";
            if (File.Exists(fullPath)) throw new IOException(CoreLocalization.GetResource("ProjectWorkspace_AProjectFileThis"));
            var candidate = new MultitrackProject { Name = System.IO.Path.GetFileNameWithoutExtension(fullPath) };
            await ProjectStorage.SaveAsync(fullPath, candidate, ProjectSaveMode.Reference, token, hooks, overwrite: false);
            // Adopt only after the new manifest was written successfully. Cancel/failure leaves the old workspace intact.
            Project = candidate; Path = fullPath; Mode = ProjectSaveMode.Reference;
            savedSources = Versions(candidate); IsDirty = false; revision++; ResetHistory();
        }
        finally { IsBusy = false; }
    }
    internal void SetProject(MultitrackProject project, string? path = null)
    {
        if (IsBusy) throw new InvalidOperationException("Projekt-I/O läuft noch.");
        Project = project; savedSources.Clear(); Path = path; Mode = ProjectSaveMode.Reference; IsDirty = false; revision++;
        ResetHistory();
    }
    internal async Task<ProjectStorage.LoadedProject> OpenAsync(string path, ProjectStorage.RelinkSources? relink, CancellationToken token)
    {
        Begin();
        try
        {
            var loaded = await ProjectStorage.LoadReferenceAsync(path, token, relink);
            Project = loaded.Project; Path = System.IO.Path.GetFullPath(path); Mode = loaded.Portable ? ProjectSaveMode.Portable : ProjectSaveMode.Reference;
            savedSources = Versions(Project); IsDirty = loaded.Relinked; revision++; ResetHistory(); return loaded;
        }
        finally { IsBusy = false; }
    }
    internal async Task SaveAsync(string path, ProjectSaveMode mode, CancellationToken token, ProjectStorage.IoHooks? hooks = null)
    {
        Begin(); var savedRevision = revision; var sourceVersions = Versions(Project);
        try
        {
            await ProjectStorage.SaveAsync(path, Project, mode, token, hooks);
            Path = System.IO.Path.GetFullPath(path.EndsWith(".wbproj", StringComparison.OrdinalIgnoreCase) ? path : path + ".wbproj");
            Mode = mode; Project.Name = System.IO.Path.GetFileNameWithoutExtension(Path); savedSources = sourceVersions; IsDirty = revision != savedRevision;
            try { await ProjectRecovery.ResolveAsync(Project.Id, CancellationToken.None); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        finally { IsBusy = false; }
    }
    internal async Task RenameAsync(string name, CancellationToken token)
    {
        if (Path is null) throw new InvalidOperationException("Bitte das Projekt zuerst speichern.");
        Begin();
        try
        {
            Path = await ProjectStorage.RenameAsync(Path, name, token);
            Project.Name = System.IO.Path.GetFileNameWithoutExtension(Path);
            // Renaming the file neither saves pending music edits nor resets history.
            revision++;
        }
        finally { IsBusy = false; }
    }
    internal async Task<ProjectStorage.LoadedProject> RecoverAsync(ProjectRecovery.Entry entry, ProjectStorage.RelinkSources? relink, CancellationToken token)
    {
        Begin(); var lease = ProjectRecovery.Lease(entry); ProjectStorage.LoadedProject? loaded = null;
        try
        {
            loaded = await ProjectStorage.LoadReferenceAsync(entry.ProjectPath, token, relink);
            if (loaded.LegacyIdentity) loaded.Project.RestoreRecoveryIdentity(entry.ProjectId);
            ProjectRecovery.Reactivate(entry);
            recoveryLeases.Add(lease); Project = loaded.Project; Path = entry.OriginalPath;
            Mode = ProjectSaveMode.Portable; savedSources = Versions(Project); IsDirty = true; revision++; ResetHistory(); return loaded;
        }
        catch { if (loaded is not null) foreach (var document in loaded.Documents) document.Dispose(); lease.Dispose(); throw; }
        finally { IsBusy = false; }
    }
    private void Begin() { if (IsBusy) throw new InvalidOperationException("Projekt-I/O läuft bereits."); IsBusy = true; }
    private static Dictionary<AudioDocument, long> Versions(MultitrackProject project) => project.Tracks.SelectMany(track => track.Clips).Select(clip => clip.Source).Distinct().ToDictionary(source => source, source => source.ContentVersion);
    public void Dispose() { foreach (var lease in recoveryLeases) lease.Dispose(); recoveryLeases.Clear(); foreach (var source in retiredDocuments) source.Dispose(); retiredDocuments.Clear(); }
}