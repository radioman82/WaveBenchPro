using FluentAssertions;
using Xunit;

namespace WaveBenchPro.Tests;

public sealed class Vst3PluginTransportTests
{
    [Fact]
    public void PluginTransportPattern_ProducesNoMidiNotesAndScalesFourBarsWithBpm()
    {
        var notes120 = Vst3OfflineRenderer.GetPatternNotes(InstrumentPattern.PluginTransport, 120.0, out var dur120);
        notes120.Should().BeEmpty("PluginTransport must not inject MIDI notes that clash with internal sequencers");
        dur120.Should().BeApproximately(8.0f, 0.001f); // 4 bars at 120 BPM

        var notes90 = Vst3OfflineRenderer.GetPatternNotes(InstrumentPattern.PluginTransport, 90.0, out var dur90);
        notes90.Should().BeEmpty();
        dur90.Should().BeApproximately(8.0f * (120.0f / 90.0f), 0.01f);

        var notes160 = Vst3OfflineRenderer.GetPatternNotes(InstrumentPattern.PluginTransport, 160.0, out var dur160);
        notes160.Should().BeEmpty();
        dur160.Should().BeApproximately(6.0f, 0.01f);
    }

    [Fact]
    public void ExtractSeamlessLoop_ReturnsExactLengthAndBlendsSeamWithTail()
    {
        const int loopFrames = 1000;
        const int xfadeFrames = 64;
        var twoPass = new float[(loopFrames * 2 + xfadeFrames) * 2];

        // Pass 1 = 0.0; Pass 2 = +0.8; Overrun tail (pass 3 start) = -0.8.
        for (int i = 0; i < loopFrames; i++)
        {
            twoPass[(loopFrames + i) * 2] = 0.8f;
            twoPass[(loopFrames + i) * 2 + 1] = 0.8f;
        }
        for (int i = 0; i < xfadeFrames; i++)
        {
            twoPass[(loopFrames * 2 + i) * 2] = -0.8f;
            twoPass[(loopFrames * 2 + i) * 2 + 1] = -0.8f;
        }

        var loop = Vst3OfflineRenderer.ExtractSeamlessLoop(twoPass, loopFrames, xfadeFrames);
        loop.Length.Should().Be(loopFrames * 2);
        // First sample matches tail (-0.8) so wrap from end -> start is continuous; mid-loop stays +0.8.
        loop[0].Should().BeApproximately(-0.8f, 0.001f);
        loop[(xfadeFrames / 2) * 2].Should().BeApproximately(0.0f, 0.05f);
        loop[xfadeFrames * 2].Should().BeApproximately(0.8f, 0.001f);
        loop[(loopFrames - 1) * 2].Should().BeApproximately(0.8f, 0.001f);
    }

    [Theory]
    [InlineData("138.0 BPM", true, 138.0)]
    [InlineData("130 BPM", true, 130.0)]
    [InlineData("128,5 bpm", true, 128.5)]
    [InlineData("90", true, 90.0)]
    [InlineData("12 BPM", false, 120.0)]
    [InlineData("999 BPM", false, 120.0)]
    [InlineData("Off", false, 120.0)]
    [InlineData("", false, 120.0)]
    [InlineData(null, false, 120.0)]
    public void TryParseTempoBpm_ParsesValidPluginTempoStrings(string? raw, bool expectedOk, double expectedBpm)
    {
        var ok = Vst3OfflineRenderer.TryParseTempoBpm(raw, out var bpm);
        ok.Should().Be(expectedOk);
        if (expectedOk) bpm.Should().BeApproximately(expectedBpm, 0.001);
    }
}
