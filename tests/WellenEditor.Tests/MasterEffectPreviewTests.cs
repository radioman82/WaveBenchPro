using WellenEditor;
using Xunit;

namespace WellenEditorTests;

public sealed class MasterEffectPreviewTests
{
    [Fact]
    public void PreviewUsesTrackMixWithoutApplyingOrChangingMasterChain()
    {
        using var audio = AudioDocument.FromSamples(Enumerable.Repeat(.25f, 44100).ToArray(), 1, 44100);
        var project = new MultitrackProject(); project.Add(audio); project.Tracks[0].Gain = .5;
        var master = new TrackEffectSlot(Guid.NewGuid(), NativeEffectKind.Gain, new EffectSettings { GainDb = 20 });
        project.SetMasterEffects(new[] { master }); var id = project.Id;
        var result = MasterEffectPreview.Render(project, 100, 1000);
        Assert.Equal(2000, result.Length); Assert.All(result, sample => Assert.InRange(sample, .12499f, .12501f));
        Assert.Equal(id, project.Id); Assert.Same(master, Assert.Single(project.MasterEffects));
        Assert.Single(project.Tracks[0].Clips); Assert.Equal(.5, project.Tracks[0].Gain);
    }

    [Fact]
    public void PreviewRespectsMuteAndRejectsCursorAfterAudio()
    {
        using var audio = AudioDocument.FromSamples(Enumerable.Repeat(.25f, 44100).ToArray(), 1, 44100);
        var project = new MultitrackProject(); project.Add(audio); project.Tracks[0].Muted = true;
        Assert.All(MasterEffectPreview.Render(project, 0, 1000), value => Assert.Equal(0, value));
        Assert.Throws<InvalidOperationException>(() => MasterEffectPreview.Render(project, 44100));
    }

    [Fact]
    public void PreviewBoundsLongMaterialToThirtySeconds()
    {
        using var audio = AudioDocument.FromSamples(new float[44100 * 31], 1, 44100);
        var project = new MultitrackProject(); project.Add(audio);
        Assert.Equal(44100 * 30 * 2, MasterEffectPreview.Render(project, 0).Length);
    }
}
