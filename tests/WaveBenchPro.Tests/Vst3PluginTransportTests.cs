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
}
