using WellenEditor;
using Xunit;

namespace WellenEditorTests;

public sealed class ClipBatchTests
{
    [Fact]
    public void KickOnBeatsOneAndFourCopiesAsPatternWithRelativeDistancesAndOneUndo()
    {
        using var ui = new AudioControlThread(); ui.Invoke(() =>
        {
            using var audio = AudioDocument.FromSamples(new float[1000], 1, 44100); audio.DisplayName = "Kick";
            var project = new MultitrackProject(); project.Add(audio); var track = project.Tracks[0];
            var first = track.Clips[0]; var fourth = first.CopyAt((long)(3 * project.FramesPerBeat)); track.InsertClip(fourth);
            using var workspace = new ProjectWorkspace(); workspace.SetProject(project);
            var view = new SequencerView(); view.SetProject(project); view.ProjectChanged += workspace.MarkDirty;
            view.SelectClipForPointer(track, first); view.SelectClipForPointer(track, fourth, toggle: true);
            Assert.Equal(2, view.SelectedClips.Count); Assert.True(view.CopySelectedClip());
            view.PasteCopiedClip(track, (long)(4 * project.FramesPerBeat));
            Assert.Equal(new long[] { 0, 66150, 88200, 154350 }, track.Clips.Select(clip => clip.StartFrame).Order());
            Assert.Equal(4, track.Clips.Select(clip => clip.Id).Distinct().Count()); Assert.All(track.Clips, clip => Assert.Same(audio, clip.Source));
            Assert.Equal(2, view.SelectedClips.Count);
            workspace.Undo(); Assert.Equal(2, workspace.Project.Tracks[0].Clips.Count);
            workspace.Redo(); Assert.Equal(4, workspace.Project.Tracks[0].Clips.Count);
        });
    }

    [Fact]
    public void PatternRepeatKeepsOneAndFourAcrossFourBars()
    {
        using var ui = new AudioControlThread(); ui.Invoke(() =>
        {
            using var audio = AudioDocument.FromSamples(new float[1000], 1, 44100);
            var project = new MultitrackProject(); project.Add(audio); var track = project.Tracks[0];
            track.InsertClip(track.Clips[0].CopyAt(66150)); var view = new SequencerView(); view.SetProject(project);
            view.SelectClipForPointer(track, track.Clips[0]); view.SelectClipForPointer(track, track.Clips[1], true); view.RepeatSelectedPattern(3);
            Assert.Equal(new long[] { 0, 66150, 88200, 154350, 176400, 242550, 264600, 330750 }, track.Clips.Select(clip => clip.StartFrame).Order());
        });
    }

    [Fact]
    public void GroupMovementClampsAtZeroAndPreservesEnvelopeAndSpacing()
    {
        using var audio = AudioDocument.FromSamples(new float[100], 1, 44100);
        var project = new MultitrackProject(); project.Add(audio); var first = project.Tracks[0].Clips[0]; first.StartFrame = 100; first.GainDb = -3; first.FadeInMs = 1;
        var second = first.CopyAt(1000);
        ClipBatchOperations.Move(new[] { (first, 100L), (second, 1000L) }, -500);
        Assert.Equal(0, first.StartFrame); Assert.Equal(900, second.StartFrame); Assert.Equal(-3, second.GainDb); Assert.Equal(1, second.FadeInMs);
    }

    [Fact]
    public void InvalidMultiTrackPasteIsRejectedBeforeAnyPlacementOrTrackIsAdded()
    {
        using var audio = AudioDocument.FromSamples(new float[100], 1, 44100);
        var project = new MultitrackProject(); project.Add(audio); var first = project.Tracks[0]; var second = project.AddEmptyTrack();
        second.MissingInstrument = new ProjectFileFormat.Vst("0123456789ABCDEF0123456789ABCDEF", "Missing synth", "Test");
        var entries = new[] { new ClipBatchOperations.Entry(0, first.Clips[0].CopyAt(0)), new ClipBatchOperations.Entry(1, first.Clips[0].CopyAt(100)) };
        Assert.Throws<InvalidOperationException>(() => ClipBatchOperations.Paste(project, entries, first, 0));
        Assert.Equal(2, project.Tracks.Count); Assert.Single(first.Clips); Assert.Empty(second.Clips);
    }

    [Fact]
    public void MultiSelectionToggleAndDeleteDoNotDeleteUnselectedClips()
    {
        using var ui = new AudioControlThread(); ui.Invoke(() =>
        {
            using var audio = AudioDocument.FromSamples(new float[100], 1, 44100); var project = new MultitrackProject(); project.Add(audio);
            var track = project.Tracks[0]; track.InsertClip(track.Clips[0].CopyAt(100)); track.InsertClip(track.Clips[0].CopyAt(200));
            var view = new SequencerView(); view.SetProject(project); var keep = track.Clips[1];
            view.SelectClipForPointer(track, track.Clips[0]); view.SelectClipForPointer(track, keep, true); view.SelectClipForPointer(track, keep, true);
            view.SelectClipForPointer(track, track.Clips[2], true); Assert.Equal(2, view.SelectedClips.Count); Assert.True(view.DeleteSelectedClip());
            Assert.Same(keep, Assert.Single(track.Clips));
        });
    }
}
