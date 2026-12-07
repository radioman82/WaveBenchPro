using System.IO;
using System.Security.Cryptography;
using NAudio.Wave;
using WellenEditor;
using Xunit;

namespace WellenEditorTests;

public sealed class ClipSessionWorkflowTests
{
    [Fact]
    public async Task ApplyChangesOnlyChosenPlacementAndSurvivesProjectSaveAndUndo()
    {
        var root = Path.Combine(Path.GetTempPath(), "wb-clip-session-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var sourcePath = Path.Combine(root, "original.wav");
            using (var writer = new WaveFileWriter(sourcePath, WaveFormat.CreateIeeeFloatWaveFormat(44100, 1)))
                writer.WriteSamples(Enumerable.Range(0, 1000).Select(i => .2f * MathF.Sin(i * .1f)).ToArray(), 0, 1000);
            var originalHash = SHA256.HashData(File.ReadAllBytes(sourcePath));
            using var source = AudioDocument.Load(sourcePath);
            using var workspace = new ProjectWorkspace();
            var project = new MultitrackProject(); project.Add(source); project.Add(source);
            var track = project.Tracks[0]; var clip = track.Clips[0];
            clip.StartFrame = 100; clip.GainDb = -3; clip.Name = "Gesang"; clip.ColorHex = "#6799D7";
            clip.FadeInMs = 2; clip.FadeOutMs = 3; clip.DurationScale = 1.2;
            track.SetClip(source, 3000);
            workspace.SetProject(project);
            using var session = await ClipEditSession.OpenAsync(project, track, clip, CancellationToken.None, root);
            using var working = session.WorkingDocument;
            working.Delete(new Selection(100, 200));
            Assert.True(session.Apply(project)); workspace.MarkDirty();
            var replacement = track.Clips[0];
            Assert.Equal(clip.Id, replacement.Id); Assert.Same(working, replacement.Source);
            Assert.Equal(900, replacement.Source.FrameCount);
            Assert.Equal(100, replacement.StartFrame); Assert.Equal(1.2, replacement.DurationScale);
            Assert.Equal(-3, replacement.GainDb); Assert.Equal(2, replacement.FadeInMs); Assert.Equal(3, replacement.FadeOutMs);
            Assert.Equal("Gesang", replacement.Name); Assert.Equal("#6799D7", replacement.ColorHex);
            Assert.Same(source, track.Clips[1].Source); Assert.Equal(3000, track.Clips[1].StartFrame);
            Assert.Same(source, project.Tracks[1].Clips[0].Source); Assert.Equal(1000, source.FrameCount);
            Assert.Equal(originalHash, SHA256.HashData(File.ReadAllBytes(sourcePath)));
            var expected = project.RenderMixdown();
            var path = Path.Combine(root, "saved.wbproj");
            await workspace.SaveAsync(path, ProjectSaveMode.Reference, CancellationToken.None);
            var loaded = await ProjectStorage.LoadReferenceAsync(path, CancellationToken.None);
            try { Assert.Equal(expected, loaded.Project.RenderMixdown()); }
            finally { foreach (var doc in loaded.Documents) doc.Dispose(); }
            workspace.Undo(); Assert.Same(source, workspace.Project.Tracks[0].Clips[0].Source);
            Assert.Equal(path, workspace.Path);
            workspace.Redo(); Assert.Same(working, workspace.Project.Tracks[0].Clips[0].Source);
            Assert.Equal(expected, workspace.Project.RenderMixdown());
        }
        finally { Directory.Delete(root, true); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DiscardOrUnchangedApplyKeepsOriginalAndCleansPrivateFile(bool unchangedApply)
    {
        using var source = AudioDocument.FromSamples(new float[1000], 1, 44100);
        var project = new MultitrackProject(); project.Add(source);
        var track = project.Tracks[0]; var original = track.Clips[0];
        var session = await ClipEditSession.OpenAsync(project, track, original, CancellationToken.None);
        var path = session.WorkingDocument.SourcePath!;
        if (unchangedApply) Assert.False(session.Apply(project));
        else session.WorkingDocument.Delete(new Selection(0, 100));
        session.Dispose();
        Assert.Same(original, track.Clips[0]); Assert.Equal(1000, source.FrameCount);
        Assert.False(File.Exists(path)); Assert.False(Directory.Exists(Path.GetDirectoryName(path)));
    }

    [Theory]
    [InlineData("removed")]
    [InlineData("moved")]
    [InlineData("source edited")]
    public async Task ConflictingClipChangesKeepWorkingCopyForFurtherEditing(string conflict)
    {
        using var source = AudioDocument.FromSamples(new float[1000], 1, 44100);
        var project = new MultitrackProject(); project.Add(source);
        var track = project.Tracks[0]; var clip = track.Clips[0];
        using var session = await ClipEditSession.OpenAsync(project, track, clip, CancellationToken.None);
        session.WorkingDocument.Delete(new Selection(0, 100));
        if (conflict == "removed") track.RemoveClip(clip);
        if (conflict == "moved") clip.StartFrame = 50;
        if (conflict == "source edited") source.Delete(new Selection(0, 10));
        Assert.Throws<InvalidOperationException>(() => session.Apply(project));
        Assert.False(session.WasApplied); Assert.Equal(900, session.WorkingDocument.FrameCount);
        Assert.True(File.Exists(session.WorkingDocument.SourcePath));
    }

    [Fact]
    public async Task CancelledCopyLeavesNoPrivateMedia()
    {
        using var source = AudioDocument.FromSamples(new float[1000], 1, 44100);
        var project = new MultitrackProject(); project.Add(source);
        var root = Path.Combine(Path.GetTempPath(), "wb-clip-cancel-" + Guid.NewGuid().ToString("N"));
        try
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ClipEditSession.OpenAsync(project, project.Tracks[0], project.Tracks[0].Clips[0], new CancellationToken(true), root));
            Assert.Empty(Directory.GetFileSystemEntries(root));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, false); }
    }

    [Fact]
    public void DeleteSelectedClipIgnoresPlaybackLoopAndLeavesOtherClipsAndSourceAlone()
    {
        using var source = AudioDocument.FromSamples(new float[1000], 1, 44100);
        using var ui = new AudioControlThread();
        ui.Invoke(() =>
        {
            var project = new MultitrackProject(); project.Add(source); project.Add(source);
            using var workspace = new ProjectWorkspace(); workspace.SetProject(project);
            var view = new SequencerView(); view.SetProject(project);
            view.SetPlaybackRangeBeats(0, 4);
            var track = project.Tracks[0]; var clip = track.Clips[0];
            view.SelectTrack(track, clip);
            Assert.True(view.DeleteSelectedClip()); workspace.MarkDirty();
            Assert.Empty(track.Clips); Assert.Single(project.Tracks[1].Clips); Assert.Equal(1000, source.FrameCount);
            Assert.Null(view.ActiveClip); Assert.False(view.DeleteSelectedClip());
            workspace.Undo(); Assert.Equal(clip.Id, workspace.Project.Tracks[0].Clips[0].Id);
            view.SetProject(workspace.Project); view.SelectTrack(workspace.Project.Tracks[0], workspace.Project.Tracks[0].Clips[0]);
            view.HasEditRangeSelection = true;
            Assert.False(view.DeleteSelectedClip()); Assert.Single(workspace.Project.Tracks[0].Clips);
        });
    }

    [Fact]
    public void SplitAndRangeRemovalCanBeUndoneWithoutChangingSourceAudio()
    {
        using var source = AudioDocument.FromSamples(Enumerable.Range(0, 1000).Select(i => .2f * MathF.Sin(i * .1f)).ToArray(), 1, 44100);
        var project = new MultitrackProject(); project.Add(source);
        using var workspace = new ProjectWorkspace(); workspace.SetProject(project);
        var expected = project.RenderMixdown();
        var split = ClipEditing.Split(project.Tracks[0], project.Tracks[0].Clips[0], 500);
        using var left = split.Left; using var right = split.Right;
        workspace.MarkDirty();
        workspace.Undo(); Assert.Single(workspace.Project.Tracks[0].Clips);
        Assert.Equal(expected, workspace.Project.RenderMixdown());
        workspace.Redo(); Assert.Equal(2, workspace.Project.Tracks[0].Clips.Count);
        var range = ClipEditing.RemoveRange(workspace.Project.Tracks[0], 100, 800);
        try
        {
            workspace.MarkDirty(); workspace.Undo();
            Assert.Equal(2, workspace.Project.Tracks[0].Clips.Count);
            Assert.Equal(expected, workspace.Project.RenderMixdown());
            workspace.Redo();
            Assert.All(workspace.Project.RenderMixdown().Skip(200).Take(1400), sample => Assert.Equal(0f, sample));
            Assert.Equal(1000, source.FrameCount);
        }
        finally { foreach (var doc in range.Documents) doc.Dispose(); }
    }

    [Fact]
    public void HistoryRestoresMovesAndMixerAndDropsRedoAfterNewEdit()
    {
        using var source = AudioDocument.FromSamples(new float[1000], 1, 44100);
        var project = new MultitrackProject(); project.Add(source);
        using var workspace = new ProjectWorkspace(); workspace.SetProject(project);
        var clipId = project.Tracks[0].Clips[0].Id;
        project.Tracks[0].Clips[0].StartFrame = 500;
        project.Tracks[0].Gain = .5; project.Tracks[0].Pan = -.2;
        workspace.MarkDirty(); workspace.MarkDirty(); // duplicate notifications must not add undo steps
        workspace.Undo(); Assert.False(workspace.CanUndo); Assert.True(workspace.CanRedo);
        Assert.Equal(0, workspace.Project.Tracks[0].Clips[0].StartFrame);
        Assert.Equal(1, workspace.Project.Tracks[0].Gain);
        workspace.Redo(); Assert.Equal(500, workspace.Project.Tracks[0].Clips[0].StartFrame);
        Assert.Equal(.5, workspace.Project.Tracks[0].Gain); Assert.Equal(-.2, workspace.Project.Tracks[0].Pan);
        workspace.Undo(); workspace.Project.Tracks[0].Clips[0].Name = "Neue Änderung"; workspace.MarkDirty();
        Assert.False(workspace.CanRedo); Assert.Equal(clipId, workspace.Project.Tracks[0].Clips[0].Id);
        workspace.New(); Assert.False(workspace.CanUndo); Assert.False(workspace.CanRedo);
    }
}
