using WaveBenchPro;
using Xunit;

namespace WaveBenchProTests;

public sealed class EditViewEffectChainRendererTests
{
    [Fact]
    public void RendersEnabledNativeSlotsInChainOrder()
    {
        var source = new[] { .1f, -.1f };
        var effects = new[]
        {
            new TrackEffectSlot(Guid.NewGuid(), NativeEffectKind.Gain, new EffectSettings { GainDb = 6 }),
            new TrackEffectSlot(Guid.NewGuid(), NativeEffectKind.Gain, new EffectSettings { GainDb = 6 })
        };

        var rendered = EditViewEffectChainRenderer.Render(source, 1, 48000, effects, bypass: false);

        Assert.Equal(source[0] * MathF.Pow(10, 12f / 20f), rendered[0], precision: 5);
        Assert.Equal(source[1] * MathF.Pow(10, 12f / 20f), rendered[1], precision: 5);
        Assert.Equal(new[] { .1f, -.1f }, source);
    }

    [Fact]
    public void BypassedOrDisabledSlotsLeaveTheSourceAudioUnchanged()
    {
        var source = new[] { .25f, -.5f };
        var effect = new TrackEffectSlot(Guid.NewGuid(), NativeEffectKind.Gain,
            new EffectSettings { GainDb = 12 }, Enabled: false);

        Assert.Equal(source, EditViewEffectChainRenderer.Render(source, 1, 44100, new[] { effect }, bypass: false));
        Assert.Equal(source, EditViewEffectChainRenderer.Render(source, 1, 44100,
            new[] { effect with { Enabled = true } }, bypass: true));
    }
}
