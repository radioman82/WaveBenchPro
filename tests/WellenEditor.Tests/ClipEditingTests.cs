using WellenEditor;
using Xunit;

namespace WellenEditorTests;

public sealed class ClipEditingTests
{
    [Fact]
    public void SelectingTrackAndClipDoesNotModifyOtherAudioAndClearsStaleSelection()
    {
        using var source = AudioDocument.FromSamples(new float[1000], 1, 44100);
        using var control = new AudioControlThread();
        control.Invoke(() =>
        {
            var project = new MultitrackProject(); project.Add(source); project.Add(source);
            var view = new SequencerView(); view.SetProject(project);
            var track = project.Tracks[1]; var clip = track.Clips[0];
            view.SelectTrack(track, clip);
            Assert.Same(track, view.ActiveTrack); Assert.Same(clip, view.ActiveClip);
            Assert.Single(project.Tracks[0].Clips); Assert.Single(project.Tracks[1].Clips);
            view.SetProject(project);
            Assert.Same(clip, view.ActiveClip);
            view.SelectTrack(project.Tracks[0]);
            Assert.Same(project.Tracks[0], view.ActiveTrack); Assert.Null(view.ActiveClip);
            Assert.Throws<InvalidOperationException>(() => view.SelectTrack(project.Tracks[0], clip));
            view.SelectTrack(track, clip); project.Remove(track); view.SetProject(project);
            Assert.Null(view.ActiveTrack); Assert.Null(view.ActiveClip);
            view.SetProject(new MultitrackProject());
            Assert.Null(view.ActiveTrack);
        });
    }

    [Theory]
    [InlineData(0, 1000)]
    [InlineData(250, 750)]
    [InlineData(0, 500)]
    [InlineData(500, 1000)]
    public void RemovingRangeKeepsOutsideAudioPositionsAndOtherSources(int from, int to)
    {
        using var source = AudioDocument.FromSamples(Enumerable.Range(0, 1000).Select(i => .3f * MathF.Sin(i * .1f)).ToArray(), 1, 44100);
        using var other = AudioDocument.FromSamples(new float[2000], 1, 44100);
        var project = new MultitrackProject(); project.Add(source); project.Add(other);
        var track = project.Tracks[0];
        track.Clips[0].FadeInMs = 5; track.Clips[0].FadeOutMs = 7; track.Clips[0].GainDb = -3;
        var unaffected = project.Tracks[1].Clips[0]; unaffected.StartFrame = 100;
        var before = project.RenderMixdown();
        var result = ClipEditing.RemoveRange(track, from, to);
        try
        {
            var after = project.RenderMixdown();
            Assert.Equal(1, result.AffectedClips);
            Assert.Same(unaffected, project.Tracks[1].Clips[0]);
            Assert.Equal(100, unaffected.StartFrame);
            Assert.Equal(before.Length, after.Length);
            for (var i = 0; i < after.Length; i++)
                Assert.InRange(Math.Abs(after[i] - (i / 2 >= from && i / 2 < to ? 0 : before[i])), 0, 1e-6f);
            Assert.Equal(1000, source.FrameCount);
        }
        finally { foreach (var document in result.Documents) document.Dispose(); }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1.25)]
    public void SplitPreservesDryAudioAndDoesNotApplyTrackEffectsTwice(double stretch)
    {
        using var source = AudioDocument.FromSamples(Enumerable.Range(0, 8000).Select(i => .4f * MathF.Sin(i * .15f)).ToArray(), 1, 48000);
        var project = new MultitrackProject(); project.Add(source);
        var track = project.Tracks[0]; var original = track.Clips[0];
        original.StartFrame = 11; original.DurationScale = stretch;
        original.GainDb = -3; original.FadeInMs = 100; original.FadeOutMs = 110;
        original.Name = "Gesang"; original.ColorHex = "#6799D7";
        track.SetEffects(new[] { new TrackEffectSlot(Guid.NewGuid(), NativeEffectKind.Gain, new EffectSettings { GainDb = -6 }) });
        var before = project.RenderMixdown();
        var parts = ClipEditing.Split(track, original, 3011);
        try
        {
            var after = project.RenderMixdown();
            Assert.Equal(before.Length, after.Length);
            for (var i = 0; i < before.Length; i++) Assert.InRange(Math.Abs(before[i] - after[i]), 0, 1e-6f);
            Assert.Equal(2, track.Clips.Count);
            Assert.Equal(11, track.Clips[0].StartFrame);
            Assert.Equal(3011, track.Clips[1].StartFrame);
            Assert.All(track.Clips, clip => Assert.Equal("#6799D7", clip.ColorHex));
            Assert.DoesNotContain(track.Clips, clip => ReferenceEquals(clip.Source, source));
            Assert.Equal(8000, source.FrameCount);
        }
        finally { parts.Left.Dispose(); parts.Right.Dispose(); }
    }

    [Fact]
    public void DuplicatedClipRetainsParametersAndGetsIndependentIdentity()
    {
        using var source = AudioDocument.FromSamples(new float[100], 1, 44100);
        var original = new MultitrackClip(source, 10) { Name = "Original", ColorHex = "#4CBFB0", GainDb = -5, FadeInMs = 12, FadeOutMs = 8, DurationScale = 1.2 };
        var copy = original.CopyAt(112);
        Assert.NotEqual(original.Id, copy.Id);
        Assert.Same(original.Source, copy.Source);
        Assert.Equal(112, copy.StartFrame);
        Assert.Equal(original.Name, copy.Name); Assert.Equal(original.ColorHex, copy.ColorHex);
        Assert.Equal(original.DurationScale, copy.DurationScale);
        Assert.Equal(original.GainDb, copy.GainDb);
        Assert.Equal(original.FadeInMs, copy.FadeInMs); Assert.Equal(original.FadeOutMs, copy.FadeOutMs);
    }
}
