using WellenEditor;
using Xunit;

namespace WellenEditorTests;

public sealed class MusicalGridTests
{
    [Fact]
    public void OnlyExplicitlyEnabledClipsFollowProjectTempoWithoutMoving()
    {
        using var source = AudioDocument.FromSamples(new float[1000], 1, 44100);
        var project = new MultitrackProject(); project.Add(source); project.Add(source);
        var clip = project.Tracks[0].Clips[0]; clip.StartFrame = 123;
        project.AdaptClipTempo(project.Tracks[0], clip, 130, 120);
        clip.FollowProjectTempo = true;
        project.SetBpm(140);
        Assert.Equal(130d / 140, clip.DurationScale, 10);
        Assert.Equal(140, clip.TargetBpm);
        Assert.Equal(123, clip.StartFrame);
        Assert.Equal(1, project.Tracks[1].Clips[0].DurationScale);
        clip.FollowProjectTempo = false;
        project.SetBpm(100);
        Assert.Equal(130d / 140, clip.DurationScale, 10);
    }

    [Theory]
    [InlineData(120, 4)]
    [InlineData(126, 16)]
    [InlineData(126, 32)]
    public void SampleLengthBeatGridAndZoomUseSameMusicalScale(int bpm, int beats)
    {
        var scale = new MusicalTimelineScale();
        var seconds = beats * 60d / bpm;
        Assert.Equal(scale.BeatToX(beats), seconds * scale.PixelsPerSecond(bpm), 6);
        Assert.Equal(4 * scale.PixelsPerBeat, scale.BeatToX(MusicalTimelineScale.BeatsPerBar));
        scale.ZoomHorizontal(1.25);
        Assert.Equal(scale.BeatToX(beats), seconds * scale.PixelsPerSecond(bpm), 6);
        Assert.Equal(beats, scale.XToBeat(seconds * scale.PixelsPerSecond(bpm)), 6);
    }

    [Theory]
    [InlineData(100, 120)]
    [InlineData(120, 100)]
    [InlineData(130, 120)]
    [InlineData(120, 120)]
    public void ExplicitTempoAdaptationChangesOnlySelectedClip(double sourceBpm, double targetBpm)
    {
        using var source = AudioDocument.FromSamples(new float[1000], 1, 44100);
        var project = new MultitrackProject();
        var track = project.AddEmptyTrack();
        project.PutClipOnBeat(track, source, 2);
        project.PutClipOnBeat(track, source, 4);
        var clip = track.Clips[0]; var originalPosition = clip.StartFrame;
        project.AdaptClipTempo(track, clip, sourceBpm, targetBpm);
        Assert.Equal(sourceBpm / targetBpm, clip.DurationScale, 10);
        Assert.Equal(originalPosition, clip.StartFrame);
        Assert.Equal(1, track.Clips[1].DurationScale);
        Assert.Equal(120, project.Bpm);
    }

    [Fact]
    public void NamedSampleTempoDoesNotChangeProjectTempoOrStretchImportedClips()
    {
        using var source = AudioDocument.FromSamples(new float[336000 * 2], 2, 44100);
        source.DisplayName = "SLTN_126_Full_Drum_Loop_01.wav";
        var project = new MultitrackProject();
        var track = project.AddEmptyTrack();
        project.PutClipOnBeat(track, source, 0);
        Assert.Equal(120, project.Bpm);
        Assert.Equal(1, track.Clips[0].DurationScale);
        project.SetBpm(140);
        project.PutClipOnBeat(track, source, 16);
        Assert.Equal(1, track.Clips[1].DurationScale);
        Assert.InRange(Math.Abs(track.Clips[1].StartFrame - 16 * project.FramesPerBeat), 0, .5);
    }

    [Theory]
    [InlineData("Vital - Acid 303 Groove (120 BPM, 2 Takte).wav", 120)]
    [InlineData("Synth - Acid 303 (130 BPM).wav", 130)]
    [InlineData("Bass 808 Sub 124bpm.wav", 124)]
    [InlineData("DrumLoop_128_bpm.wav", 128)]
    [InlineData("Sample_90_Chill.wav", 90)]
    public void ReadSampleTempoRecognizesExplicitBpmAndIgnoresModelNumbers(string fileName, double expectedBpm)
    {
        using var source = AudioDocument.FromSamples(new float[4], 2, 44100);
        source.DisplayName = fileName;
        var detected = MultitrackProject.ReadSampleTempo(source);
        Assert.Equal(expectedBpm, detected);
    }
}
