using WellenEditor;
using Xunit;

namespace WellenEditorTests;

/// <summary>
/// P001-E1: Unified transaction contract — ProjectWorkspace.ExecuteProject
/// must validate, record history, mark dirty, and support undo/redo for
/// structural project operations (add/remove track, effects, bpm, props, reorder, markers).
/// </summary>
public sealed class P001E1TransactionTests
{
    private static MultitrackProject NewProject()
        => MultitrackProject.Restore(44100, 120, "tx-test");

    [Fact]
    public void AddTrackIsTransactionalAndUndoable()
    {
        using var ws = new ProjectWorkspace();
        ws.SetProject(NewProject());
        ws.MarkClean();

        var before = ws.Project.Tracks.Count;
        ws.ExecuteProject(new("add_track", Payload: new ProjectWorkspace.AddTrackPayload("Perc", 0.5, -0.25)));

        Assert.Equal(before + 1, ws.Project.Tracks.Count);
        Assert.True(ws.IsDirty);
        Assert.Equal("Perc", ws.Project.Tracks[^1].Name);
        Assert.Equal(0.5, ws.Project.Tracks[^1].Gain);
        Assert.Equal(-0.25, ws.Project.Tracks[^1].Pan);
        Assert.True(ws.CanUndo);

        ws.Undo();
        Assert.Equal(before, ws.Project.Tracks.Count);

        ws.Redo();
        Assert.Equal(before + 1, ws.Project.Tracks.Count);
        Assert.Equal("Perc", ws.Project.Tracks[^1].Name);
    }

    [Fact]
    public void AddClipRejectsInvalidPayloadAtomicallyAndSupportsUndoRedo()
    {
        using var source = AudioDocument.FromSamples(new float[256], 1, 44100);
        using var ws = new ProjectWorkspace();
        ws.SetProject(NewProject());
        ws.ExecuteProject(new("add_track", Payload: new ProjectWorkspace.AddTrackPayload("Audio")));
        var track = ws.Project.Tracks[^1];
        ws.MarkClean();
        var canUndoBefore = ws.CanUndo;

        Assert.Throws<ArgumentOutOfRangeException>(() => ws.ExecuteProject(new("add_clip", track.Id,
            Payload: new ProjectWorkspace.AddClipPayload(source, 0, 0))));
        Assert.Empty(track.Clips);
        Assert.Equal(canUndoBefore, ws.CanUndo);
        Assert.False(ws.IsDirty);

        ws.ExecuteProject(new("add_clip", track.Id, Payload: new ProjectWorkspace.AddClipPayload(source, 44100, 1.5)));
        Assert.Single(track.Clips);
        Assert.Equal(44100, track.Clips[0].StartFrame);
        Assert.Equal(1.5, track.Clips[0].DurationScale);
        Assert.True(ws.IsDirty);
        ws.Undo(); Assert.Empty(ws.Project.Tracks[0].Clips);
        ws.Redo(); Assert.Single(ws.Project.Tracks[0].Clips);
    }

    [Fact]
    public void AddInstrumentClipSharesProjectUndoRedoHistory()
    {
        using var source = AudioDocument.FromSamples(new float[256], 1, 44100);
        using var ws = new ProjectWorkspace();
        ws.SetProject(NewProject());
        var info = new NAudio.Vst3.Vst3ClassInfo("fake", "Audio Module Class", "Synth", "Tests", "1", "", "Instrument");
        var instrument = new Vst3InstrumentDescriptor("Synth", "Tests", "missing.vst3", info, "Instrument");
        ws.ExecuteProject(new("add_instrument_clip", Payload: new ProjectWorkspace.AddInstrumentClipPayload(
            "Rendered Synth", source, 22050, instrument, 120, "CustomNotes", "[]")));
        Assert.Single(ws.Project.Tracks);
        Assert.Same(instrument, ws.Project.Tracks[0].Instrument);
        Assert.Single(ws.Project.Tracks[0].Clips);
        Assert.Equal(22050, ws.Project.Tracks[0].Clips[0].StartFrame);
        ws.Undo(); Assert.Empty(ws.Project.Tracks);
        ws.Redo(); Assert.Single(ws.Project.Tracks);
        Assert.Equal("CustomNotes", ws.Project.Tracks[0].InstrumentPattern?.ToString());
    }

    [Fact]
    public void SetBpmRejectsOutOfRangeWithoutHistoryEntry()
    {
        using var ws = new ProjectWorkspace();
        ws.SetProject(NewProject());
        ws.MarkClean();
        var canUndoBefore = ws.CanUndo;

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ws.ExecuteProject(new("set_bpm", Payload: new ProjectWorkspace.SetBpmPayload(10))));

        Assert.Equal(120, ws.Project.Bpm);
        Assert.Equal(canUndoBefore, ws.CanUndo); // no spurious undo entry
        Assert.False(ws.IsDirty);
    }

    [Fact]
    public void SetBpmIsUndoable()
    {
        using var ws = new ProjectWorkspace();
        ws.SetProject(NewProject());
        ws.ExecuteProject(new("set_bpm", Payload: new ProjectWorkspace.SetBpmPayload(90)));
        Assert.Equal(90, ws.Project.Bpm);
        ws.Undo();
        Assert.Equal(120, ws.Project.Bpm);
    }

    [Fact]
    public void SetTrackPropsUpdatesAllFieldsAndUndoRestores()
    {
        using var ws = new ProjectWorkspace();
        ws.SetProject(NewProject());
        ws.ExecuteProject(new("add_track", Payload: new ProjectWorkspace.AddTrackPayload("Lead")));
        var id = ws.Project.Tracks[^1].Id;

        ws.ExecuteProject(new("set_track_props", id,
            Payload: new ProjectWorkspace.SetTrackPropsPayload("LeadX", 0.8, 0.1, Muted: true, Solo: false, EffectsBypassed: true)));

        var track = ws.Project.Tracks.First(t => t.Id == id);
        Assert.Equal("LeadX", track.Name);
        Assert.Equal(0.8, track.Gain);
        Assert.Equal(0.1, track.Pan);
        Assert.True(track.Muted);
        Assert.True(track.EffectsBypassed);

        ws.Undo();
        var restored = ws.Project.Tracks.First(t => t.Id == id);
        Assert.Equal("Lead", restored.Name);
        Assert.False(restored.Muted);
        Assert.False(restored.EffectsBypassed);
    }

    [Fact]
    public void RemoveTrackValidatesExistenceBeforeHistory()
    {
        using var ws = new ProjectWorkspace();
        ws.SetProject(NewProject());
        ws.ExecuteProject(new("add_track"));
        var canUndoBefore = ws.CanUndo;

        Assert.Throws<KeyNotFoundException>(() =>
            ws.ExecuteProject(new("remove_track", Guid.NewGuid())));

        Assert.Equal(canUndoBefore, ws.CanUndo);
    }

    [Fact]
    public void ReorderTracksRenumberAndUndo()
    {
        using var ws = new ProjectWorkspace();
        ws.SetProject(NewProject());
        ws.ExecuteProject(new("add_track", Payload: new ProjectWorkspace.AddTrackPayload("A")));
        ws.ExecuteProject(new("add_track", Payload: new ProjectWorkspace.AddTrackPayload("B")));
        ws.ExecuteProject(new("add_track", Payload: new ProjectWorkspace.AddTrackPayload("C")));

        var ids = ws.Project.Tracks.Select(t => t.Id).ToArray();
        var newOrder = new[] { ids[2], ids[0], ids[1] };

        ws.ExecuteProject(new("reorder_tracks", Payload: new ProjectWorkspace.ReorderTracksPayload(newOrder)));

        Assert.Equal(new[] { "C", "A", "B" }, ws.Project.Tracks.Select(t => t.Name).ToArray());
        Assert.Equal(new[] { 1, 2, 3 }, ws.Project.Tracks.Select(t => t.Number).ToArray());

        ws.Undo();
        Assert.Equal(new[] { "A", "B", "C" }, ws.Project.Tracks.Select(t => t.Name).ToArray());
    }

    [Fact]
    public void ReorderTracksRejectsInvalidOrderWithoutHistory()
    {
        using var ws = new ProjectWorkspace();
        ws.SetProject(NewProject());
        ws.ExecuteProject(new("add_track"));
        ws.ExecuteProject(new("add_track"));
        var ids = ws.Project.Tracks.Select(t => t.Id).ToArray();
        var canUndoBefore = ws.CanUndo;

        // duplicate id -> invalid
        Assert.Throws<ArgumentException>(() =>
            ws.ExecuteProject(new("reorder_tracks", Payload: new ProjectWorkspace.ReorderTracksPayload(new[] { ids[0], ids[0] }))));

        Assert.Equal(canUndoBefore, ws.CanUndo);
    }

    [Fact]
    public void SetMasterEffectsAndBypassAreUndoable()
    {
        using var ws = new ProjectWorkspace();
        ws.SetProject(NewProject());

        ws.ExecuteProject(new("set_master_effects",
            Payload: new ProjectWorkspace.SetMasterEffectsPayload(Array.Empty<TrackEffectSlot>(), Bypassed: true)));

        Assert.True(ws.Project.MasterEffectsBypassed);
        Assert.Empty(ws.Project.MasterEffects);

        ws.Undo();
        Assert.False(ws.Project.MasterEffectsBypassed);
    }

    [Fact]
    public void AddAndRemoveMarkerAreTransactional()
    {
        using var ws = new ProjectWorkspace();
        ws.SetProject(NewProject());
        ws.MarkClean();

        ws.ExecuteProject(new("add_marker", TargetName: "Intro", Payload: 44100L));
        Assert.Single(ws.Project.Markers);
        Assert.Equal("Intro", ws.Project.Markers[0].Name);
        Assert.True(ws.IsDirty);

        var markerId = ws.Project.Markers[0].Id;
        ws.ExecuteProject(new("remove_marker", markerId));
        Assert.Empty(ws.Project.Markers);

        ws.Undo();
        Assert.Single(ws.Project.Markers);
        Assert.Equal(markerId, ws.Project.Markers[0].Id);
    }

    [Fact]
    public void UnknownOperationThrowsWithoutHistory()
    {
        using var ws = new ProjectWorkspace();
        ws.SetProject(NewProject());
        ws.MarkClean();
        var canUndoBefore = ws.CanUndo;

        Assert.Throws<InvalidOperationException>(() =>
            ws.ExecuteProject(new("definitely_unknown")));

        Assert.Equal(canUndoBefore, ws.CanUndo);
    }

    [Fact]
    public void MixedClipAndProjectOperationsShareOneUndoStack()
    {
        using var source = AudioDocument.FromSamples(new float[4800], 1, 48000);
        using var ws = new ProjectWorkspace();
        ws.SetProject(NewProject());
        ws.Project.Add(source);
        ws.MarkDirty();

        // project op
        ws.ExecuteProject(new("add_track", Payload: new ProjectWorkspace.AddTrackPayload("FX")));
        var trackCountAfterProjectOp = ws.Project.Tracks.Count;

        // clip op via Execute (existing path)
        var clip = ws.Project.Tracks[0].Clips[0];
        var originalStart = clip.StartFrame;
        var clipResult = ws.Execute(new("move", ws.Project.Tracks[0].Id, clip.Id, Frame: originalStart + 500));
        Assert.Equal(clip.Id, clipResult.ClipId);
        Assert.Equal(originalStart + 500, ws.Project.Tracks[0].Clips[0].StartFrame);

        // undo clip op first (LIFO)
        ws.Undo();
        Assert.Equal(1, ws.Project.Tracks[0].Clips.Count);

        // undo project op
        ws.Undo();
        Assert.Equal(trackCountAfterProjectOp - 1, ws.Project.Tracks.Count);
    }
}
