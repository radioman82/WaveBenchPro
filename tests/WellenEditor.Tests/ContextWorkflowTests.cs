using System.IO;
using System.Windows;
using System.Windows.Controls;
using NAudio.Vst3;
using WellenEditor;
using Xunit;

namespace WellenEditorTests;

public sealed class ContextWorkflowTests
{
    private static Vst3InstrumentDescriptor Synth() => new("TestSynth", "Tests", "not-installed-context.vst3",
        new Vst3ClassInfo("00000000-0000-0000-0000-000000000098", "TestSynth", "Audio Module Class", "Instrument|Synth", "Tests", "1.0", "3.7"), "Instrument|Synth");

    [Fact]
    public void RemovingProjectMediumKeepsSourceAliveAndUndoesAllPlacementsTogether()
    {
        using var source = AudioDocument.FromSamples(new float[100], 1, 44100);
        using var other = AudioDocument.FromSamples(new float[100], 1, 44100);
        using var workspace = new ProjectWorkspace();
        var project = new MultitrackProject();
        project.Add(source); project.Add(source); project.Add(other);
        workspace.SetProject(project);
        var ids = project.Tracks.SelectMany(t => t.Clips).Select(c => c.Id).ToArray();
        workspace.ExecuteProject(new("remove_source", Payload: new ProjectWorkspace.RemoveSourcePayload(source)));
        Assert.Single(project.Tracks); Assert.Same(other, project.Tracks[0].Clips[0].Source);
        Assert.Equal(100, source.FrameCount); Assert.True(workspace.RetainsSource(source));
        workspace.Undo();
        Assert.Equal(ids, workspace.Project.Tracks.SelectMany(t => t.Clips).Select(c => c.Id));
        Assert.Equal(2, workspace.Project.Tracks.SelectMany(t => t.Clips).Count(c => ReferenceEquals(c.Source, source)));
        workspace.Redo(); Assert.Single(workspace.Project.Tracks);
    }

    [Fact]
    public void RemovingIndependentFileAsProjectMediumDoesNotChangeHistoryOrProject()
    {
        using var independent = AudioDocument.FromSamples(new float[100], 1, 44100);
        using var workspace = new ProjectWorkspace();
        Assert.Throws<InvalidOperationException>(() => workspace.ExecuteProject(new("remove_source", Payload:
            new ProjectWorkspace.RemoveSourcePayload(independent))));
        Assert.Empty(workspace.Project.Tracks); Assert.False(workspace.CanUndo); Assert.False(workspace.IsDirty);
    }

    [Fact]
    public void AddingThreeInstrumentsAndRefreshingSelectionDoesNotRequestLiveAudio()
    {
        using var ui = new AudioControlThread();
        ui.Invoke(() =>
        {
            using var workspace = new ProjectWorkspace();
            var view = new SequencerView();
            var selected = 0; var live = 0;
            view.TrackSelected += _ => selected++;
            view.LiveTrackActivationRequested += _ => live++;
            workspace.ExecuteProject(new("assign_instruments", Payload: new ProjectWorkspace.AssignInstrumentsPayload(
                new[] { Synth(), Synth() with { Name = "Second" }, Synth() with { Name = "Third" } })));
            view.SetProject(workspace.Project);
            view.SelectTrack(workspace.Project.Tracks.Last());
            view.SetProject(workspace.Project); // Ordinary refresh must not activate a plugin either.
            Assert.True(selected > 0);
            Assert.Equal(0, live);
            Assert.Equal(3, workspace.Project.Tracks.Count);
            view.SelectTrack(workspace.Project.Tracks[0], activateLive: true);
            Assert.Equal(1, live);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InstrumentBatchPreservesAudioAndUsesOneUndoStep(bool reuseEmptyTrack)
    {
        using var audio = AudioDocument.FromSamples(new float[100], 1, 44100);
        using var workspace = new ProjectWorkspace();
        var project = new MultitrackProject(); project.Add(audio);
        var empty = reuseEmptyTrack ? project.AddEmptyTrack() : null;
        workspace.SetProject(project);
        var originalCount = project.Tracks.Count;
        var descriptors = new[] { Synth(), Synth() with { Name = "Second" }, Synth() with { Name = "Third" } };
        workspace.ExecuteProject(new("assign_instruments", TargetId: empty?.Id,
            Payload: new ProjectWorkspace.AssignInstrumentsPayload(descriptors)));
        Assert.Equal(4, project.Tracks.Count);
        Assert.Same(audio, project.Tracks[0].Clips[0].Source);
        Assert.Equal(descriptors, project.Tracks.Skip(1).Select(t => t.Instrument));
        Assert.All(project.Tracks.Skip(1), t => { Assert.Empty(t.Clips); Assert.Equal(project.Bpm, t.InstrumentBpm); });
        if (empty is not null) Assert.Same(empty, project.Tracks[1]);
        workspace.Undo(); Assert.Equal(originalCount, workspace.Project.Tracks.Count); Assert.False(workspace.CanUndo);
        if (reuseEmptyTrack) Assert.False(workspace.Project.Tracks[1].IsInstrumentTrack);
        workspace.Redo(); Assert.Equal(descriptors, workspace.Project.Tracks.Skip(1).Select(t => t.Instrument));
    }

    [Fact]
    public void InvalidInstrumentBatchDoesNotPartiallyChangeProject()
    {
        using var workspace = new ProjectWorkspace();
        foreach (var descriptors in new[] { Array.Empty<Vst3InstrumentDescriptor>(), new[] { Synth(), null! } })
            Assert.Throws<ArgumentException>(() => workspace.ExecuteProject(new("assign_instruments",
                Payload: new ProjectWorkspace.AssignInstrumentsPayload(descriptors))));
        Assert.Throws<InvalidOperationException>(() => workspace.ExecuteProject(new("assign_instruments", TargetId: Guid.NewGuid(),
            Payload: new ProjectWorkspace.AssignInstrumentsPayload(new[] { Synth() }))));
        Assert.Empty(workspace.Project.Tracks); Assert.False(workspace.CanUndo); Assert.False(workspace.IsDirty);
    }

    [Fact]
    public void InstrumentPickerSupportsMultipleAndAllInCatalogOrder()
    {
        using var ui = new AudioControlThread();
        ui.Invoke(() =>
        {
            var descriptors = new[] { Synth(), Synth() with { Name = "Second" }, Synth() with { Name = "Third" } };
            var picker = new InstrumentPickerWindow(descriptors);
            Assert.Equal(SelectionMode.Extended, picker.Instruments.SelectionMode);
            picker.Instruments.SelectedItems.Clear();
            picker.Instruments.SelectedItems.Add(descriptors[2]);
            picker.Instruments.SelectedItems.Add(descriptors[0]);
            Assert.Equal(new[] { descriptors[0], descriptors[2] }, picker.SelectedInstruments);
            picker.Instruments.SelectAll(); Assert.Equal(descriptors, picker.SelectedInstruments);
            picker.Instruments.UnselectAll(); Assert.Empty(picker.SelectedInstruments);
            picker.Close();
        });
    }

    [Theory]
    [InlineData("song.wav", false)]
    [InlineData("song.flac", false)]
    [InlineData("song.WBPROJ", true)]
    public void FileTypeRoutingIsSharedAndCaseInsensitive(string name, bool project)
    {
        var request = ContextOpenRequest.Create(new[] { name });
        Assert.Equal(project, request.IsProject);
        Assert.Equal(Path.GetFullPath(name), Assert.Single(request.Files));
    }

    [Theory]
    [InlineData("one.wbproj", "two.wav")]
    [InlineData("one.wbproj", "two.wbproj")]
    public void AmbiguousProjectSelectionIsRejected(string first, string second) =>
        Assert.Throws<InvalidOperationException>(() => ContextOpenRequest.Create(new[] { first, second }));

    [Fact]
    public void BatchImportCreatesParallelTracksAndOneUndoStepWithoutTouchingSources()
    {
        using var first = AudioDocument.FromSamples(new float[4800], 1, 48000);
        using var second = AudioDocument.FromSamples(new float[4410], 1, 44100);
        using var workspace = new ProjectWorkspace();
        workspace.ExecuteProject(new("import_audio", Payload: new ProjectWorkspace.ImportAudioPayload(new[] { first, second }, null, 22050)));
        var tracks = workspace.Project.Tracks;
        Assert.Equal(2, tracks.Count);
        Assert.All(tracks, track => Assert.Equal(22050, Assert.Single(track.Clips).StartFrame));
        Assert.Equal(120, workspace.Project.Bpm);
        workspace.Undo(); Assert.Empty(workspace.Project.Tracks); Assert.False(workspace.CanUndo);
        workspace.Redo(); Assert.Equal(2, workspace.Project.Tracks.Count);
        Assert.Equal(4800, first.FrameCount); Assert.Equal(4410, second.FrameCount);
    }

    [Fact]
    public void ImportOntoTargetAppendsFilesInOrderWithSampleRateConversionAndRetainsOtherTracks()
    {
        using var audio = AudioDocument.FromSamples(new float[4800], 1, 48000);
        using var workspace = new ProjectWorkspace();
        var project = new MultitrackProject(); project.Add(audio); project.Add(audio);
        var target = project.Tracks[0]; var original = target.Clips[0];
        workspace.SetProject(project);
        workspace.ExecuteProject(new("import_audio", Payload: new ProjectWorkspace.ImportAudioPayload(new[] { audio, audio }, target.Id, 48000)));
        Assert.Equal(new long[] { 0, 48000, 52800 }, target.Clips.Select(c => c.StartFrame));
        Assert.Single(project.Tracks[1].Clips); Assert.Same(original, target.Clips[0]);
        workspace.Undo(); Assert.Single(workspace.Project.Tracks[0].Clips);
        workspace.Redo(); Assert.Equal(3, workspace.Project.Tracks[0].Clips.Count);
    }

    [Fact]
    public void InvalidBatchOrTargetDoesNotCreateTracksOrHistory()
    {
        using var audio = AudioDocument.FromSamples(new float[100], 1, 44100);
        using var workspace = new ProjectWorkspace();
        Assert.Throws<InvalidOperationException>(() => workspace.ExecuteProject(new("import_audio", Payload:
            new ProjectWorkspace.ImportAudioPayload(new[] { audio }, Guid.NewGuid(), 0))));
        Assert.Throws<ArgumentException>(() => workspace.ExecuteProject(new("import_audio", Payload:
            new ProjectWorkspace.ImportAudioPayload(Array.Empty<AudioDocument>(), null, 0))));
        Assert.Empty(workspace.Project.Tracks); Assert.False(workspace.CanUndo); Assert.False(workspace.IsDirty);
    }

    [Fact]
    public void PresetOnlyChangeHasItsOwnUndoStep()
    {
        using var workspace = new ProjectWorkspace();
        workspace.ExecuteProject(new("assign_instrument", Payload: new ProjectWorkspace.AssignInstrumentPayload(Synth())));
        workspace.Project.Tracks[0].InstrumentState = new byte[] { 10 }; workspace.MarkDirty();
        workspace.Project.Tracks[0].InstrumentState = new byte[] { 20 }; workspace.MarkDirty();
        workspace.Undo(); Assert.Equal(new byte[] { 10 }, workspace.Project.Tracks[0].InstrumentState);
        workspace.Redo(); Assert.Equal(new byte[] { 20 }, workspace.Project.Tracks[0].InstrumentState);
    }

    [Fact]
    public async Task AddedInstrumentPreservesWavAndPersistsMidiAndPresetWithoutRendering()
    {
        using var audio = AudioDocument.FromSamples(new float[100], 1, 44100);
        audio.DisplayName = "Vorhandene WAV";
        using var workspace = new ProjectWorkspace();
        var project = new MultitrackProject(); project.Add(audio); workspace.SetProject(project);
        var originalClipId = project.Tracks[0].Clips[0].Id;
        workspace.ExecuteProject(new("assign_instrument", Payload: new ProjectWorkspace.AssignInstrumentPayload(Synth())));
        var instrument = project.Tracks[1];
        Assert.True(instrument.IsInstrumentTrack); Assert.Empty(instrument.Clips);
        instrument.InstrumentState = new byte[] { 1, 2, 3 }; instrument.InstrumentCustomNotes = "C3/0/1";
        instrument.InstrumentPattern = InstrumentPattern.Bassline120Bpm; workspace.MarkDirty();
        var path = Path.Combine(Path.GetTempPath(), "wb-context-" + Guid.NewGuid().ToString("N"), "project.wbproj");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        try
        {
            await workspace.SaveAsync(path, ProjectSaveMode.Portable, CancellationToken.None);
            var loaded = await ProjectStorage.LoadReferenceAsync(path, CancellationToken.None);
            try
            {
                Assert.Equal(originalClipId, loaded.Project.Tracks[0].Clips[0].Id);
                Assert.Equal(new byte[] { 1, 2, 3 }, loaded.Project.Tracks[1].InstrumentState);
                Assert.Equal("C3/0/1", loaded.Project.Tracks[1].InstrumentCustomNotes);
                Assert.Empty(loaded.Project.Tracks[1].Clips);
            }
            finally { foreach (var source in loaded.Documents) source.Dispose(); }
            workspace.Undo(); // MIDI and preset
            workspace.Undo(); Assert.Single(workspace.Project.Tracks);
            workspace.Redo(); Assert.Equal(2, workspace.Project.Tracks.Count);
        }
        finally { Directory.Delete(Path.GetDirectoryName(path)!, true); }
    }

    [Fact]
    public void AudioCannotBeImportedOntoAnInstrumentAndInstrumentCannotReplaceAudio()
    {
        using var audio = AudioDocument.FromSamples(new float[100], 1, 44100);
        using var workspace = new ProjectWorkspace();
        var project = new MultitrackProject(); project.Add(audio); workspace.SetProject(project);
        Assert.Throws<InvalidOperationException>(() => workspace.ExecuteProject(new("assign_instrument", TargetId: project.Tracks[0].Id,
            Payload: new ProjectWorkspace.AssignInstrumentPayload(Synth()))));
        workspace.ExecuteProject(new("assign_instrument", Payload: new ProjectWorkspace.AssignInstrumentPayload(Synth())));
        Assert.Throws<InvalidOperationException>(() => workspace.ExecuteProject(new("import_audio", Payload:
            new ProjectWorkspace.ImportAudioPayload(new[] { audio }, project.Tracks[1].Id, 0))));
        Assert.Single(project.Tracks[0].Clips); Assert.Empty(project.Tracks[1].Clips);
    }

    [Fact]
    public void ContextCommandsRememberTargetAndFreeAreaHasAllInsertionActions()
    {
        using var ui = new AudioControlThread();
        ui.Invoke(() =>
        {
            var project = new MultitrackProject(); var track = project.AddEmptyTrack();
            var view = new SequencerView(); view.SetProject(project);
            Guid? actualTarget = null; long actualFrame = -1;
            view.AudioInsertRequested += (id, frame) => { actualTarget = id; actualFrame = frame; };
            var commands = view.CreateInsertionCommands(track, 12345);
            view.SelectTrack(null); // The menu keeps its concrete target even if selection changes.
            commands[0].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Assert.Equal(track.Id, actualTarget); Assert.Equal(12345, actualFrame);
            var free = view.CreateInsertionCommands(null, 22050);
            Assert.Equal(5, free.Length); Assert.False(free[4].IsEnabled);
            free[0].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Assert.Null(actualTarget); Assert.Equal(22050, actualFrame);
        });
    }

    [Fact]
    public void CopyPasteToFreeAreaIsUndoableAndDoesNotChangeOriginal()
    {
        using var audio = AudioDocument.FromSamples(new float[100], 1, 44100);
        using var ui = new AudioControlThread();
        ui.Invoke(() =>
        {
            using var workspace = new ProjectWorkspace();
            var project = new MultitrackProject(); project.Add(audio); workspace.SetProject(project);
            var view = new SequencerView(); view.SetProject(project);
            view.ProjectChanged += workspace.MarkDirty;
            view.SelectTrack(project.Tracks[0], project.Tracks[0].Clips[0]);
            Assert.True(view.CopySelectedClip()); view.PasteCopiedClip(null, 44100);
            Assert.Equal(2, project.Tracks.Count); Assert.Equal(44100, project.Tracks[1].Clips[0].StartFrame);
            Assert.Equal(0, project.Tracks[0].Clips[0].StartFrame);
            workspace.Undo(); Assert.Single(workspace.Project.Tracks);
            workspace.Redo(); Assert.Equal(2, workspace.Project.Tracks.Count);
        });
    }
}
