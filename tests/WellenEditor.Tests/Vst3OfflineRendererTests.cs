using System.IO;
using NAudio.Vst3;
using NAudio.Wave;
using WellenEditor;
using Xunit;

namespace WellenEditorTests;

public sealed class Vst3OfflineRendererTests
{
    [Fact]
    public async Task StereoInputAccumulatesPartialSampleReadsWithoutHangingOrLosingChannels()
    {
        var provider = new ChunkedSampleProvider(new[] { .1f, .2f, .3f, .4f }, WaveFormat.CreateIeeeFloatWaveFormat(48000, 2), 1);
        var render = Task.Run(() => Vst3OfflineRenderer.ReadStereoInput(provider, 48000, 2, 2));

        var result = await render.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.Equal(new[] { .1f, .2f, .3f, .4f }, result);
    }

    [Fact]
    public void StereoInputRejectsEndOfStreamMidFrameAndShortSource()
    {
        var midFrame = new ChunkedSampleProvider(new[] { .1f }, WaveFormat.CreateIeeeFloatWaveFormat(48000, 2), 1);
        var shortSource = new ChunkedSampleProvider(new[] { .1f, .2f }, WaveFormat.CreateIeeeFloatWaveFormat(48000, 2), 1);

        Assert.Throws<EndOfStreamException>(() => Vst3OfflineRenderer.ReadStereoInput(midFrame, 48000, 2, 1));
        Assert.Throws<EndOfStreamException>(() => Vst3OfflineRenderer.ReadStereoInput(shortSource, 48000, 2, 2));
    }

    [Fact]
    public void StereoInputRejectsProviderFormatMismatchAndSampleCountOverflow()
    {
        var provider = new ChunkedSampleProvider(Array.Empty<float>(), WaveFormat.CreateIeeeFloatWaveFormat(44100, 2), 1);

        Assert.Throws<ArgumentException>(() => Vst3OfflineRenderer.ReadStereoInput(provider, 48000, 2, 1));
        Assert.Throws<OverflowException>(() => Vst3OfflineRenderer.ReadStereoInput(provider, 44100, 2, int.MaxValue));
    }

    [Fact]
    public void ParseCustomNotesParsesChordsAndNoteNamesCorrectly()
    {
        var notes = Vst3OfflineRenderer.ParseCustomNotes("Am F C G", 120, out var duration);
        Assert.NotEmpty(notes);
        Assert.True(duration > 0);

        // Am = A, C, E
        var cMajorNotes = Vst3OfflineRenderer.ParseCustomNotes("C3 E3 G3", 120, out var durC);
        Assert.Equal(3, cMajorNotes.Count);
        Assert.Equal(48, cMajorNotes[0].Pitch); // C3
        Assert.Equal(52, cMajorNotes[1].Pitch); // E3
        Assert.Equal(55, cMajorNotes[2].Pitch); // G3
    }

    [Theory]
    [InlineData(InstrumentPattern.Bassline120Bpm)]
    [InlineData(InstrumentPattern.HouseBass124Bpm)]
    [InlineData(InstrumentPattern.AcidBass130Bpm)]
    [InlineData(InstrumentPattern.WalkingBass110Bpm)]
    [InlineData(InstrumentPattern.Sub808Bass)]
    [InlineData(InstrumentPattern.ChordProgressionPop)]
    [InlineData(InstrumentPattern.ChordProgressionRetro)]
    [InlineData(InstrumentPattern.ChordProgressionJazz)]
    [InlineData(InstrumentPattern.ChordProgressionSoul)]
    [InlineData(InstrumentPattern.EdmSawStabs)]
    [InlineData(InstrumentPattern.TranceArp136Bpm)]
    [InlineData(InstrumentPattern.PluckMelody120Bpm)]
    [InlineData(InstrumentPattern.LeadHookline120Bpm)]
    public void GetPatternNotesReturnsValidNotesForAllMusicalPatterns(InstrumentPattern pattern)
    {
        var notes = Vst3OfflineRenderer.GetPatternNotes(pattern, out var duration);
        Assert.NotEmpty(notes);
        Assert.True(duration >= 1.0f);
        foreach (var n in notes)
        {
            Assert.InRange(n.Pitch, 0, 127);
            Assert.InRange(n.Velocity, 0.1f, 1.0f);
            Assert.True(n.StartSeconds >= 0);
            Assert.True(n.DurationSeconds > 0);
        }
    }

    [Fact]
    public void NormalizePeakScalesQuietAudioToTargetLevel()
    {
        var buffer = new float[] { 0.1f, -0.2f, 0.05f, -0.01f };
        Vst3OfflineRenderer.NormalizePeak(buffer, 0.95f);
        var max = buffer.Max(Math.Abs);
        Assert.Equal(0.95f, max, 4);
    }

    [Fact]
    public void NormalizePeakScalesLoudOverdrivenAudioDownToTargetLevel()
    {
        var buffer = new float[] { 1.5f, -2.0f, 0.5f, -0.8f };
        Vst3OfflineRenderer.NormalizePeak(buffer, 0.95f);
        var max = buffer.Max(Math.Abs);
        Assert.Equal(0.95f, max, 4);
    }

    [Fact]
    public void GetPatternNotesWithBpmScalesDurationsProportionally()
    {
        var notes120 = Vst3OfflineRenderer.GetPatternNotes(InstrumentPattern.Bassline120Bpm, 120.0, out var dur120);
        var notes60 = Vst3OfflineRenderer.GetPatternNotes(InstrumentPattern.Bassline120Bpm, 60.0, out var dur60);
        var notes240 = Vst3OfflineRenderer.GetPatternNotes(InstrumentPattern.Bassline120Bpm, 240.0, out var dur240);

        Assert.Equal(notes120.Count, notes60.Count);
        Assert.Equal(notes120.Count, notes240.Count);
        Assert.Equal(dur120 * 2.0f, dur60, 2);
        Assert.Equal(dur120 * 0.5f, dur240, 2);
        Assert.Equal(notes120[0].DurationSeconds * 2.0, notes60[0].DurationSeconds, 3);
        Assert.Equal(notes120[0].DurationSeconds * 0.5, notes240[0].DurationSeconds, 3);
    }

    [Fact]
    public void LoopingWaveProviderImplementsHardwareReadyWhenSourceIsArrayWaveProvider()
    {
        var array = new ArrayWaveProvider(new float[1024], 0, 1024, WaveFormat.CreateIeeeFloatWaveFormat(44100, 2));
        var loop = new LoopingWaveProvider(array);
        Assert.True(loop.HardwareReady);

        var meter = new MeteringWaveProvider(loop);
        Assert.True(meter.HardwareReady);
    }

    private sealed class ChunkedSampleProvider(float[] samples, WaveFormat format, int maximumRead) : ISampleProvider
    {
        private int position;
        public WaveFormat WaveFormat { get; } = format;

        public int Read(float[] buffer, int offset, int count)
        {
            var copied = Math.Min(Math.Min(count, maximumRead), samples.Length - position);
            Array.Copy(samples, position, buffer, offset, copied);
            position += copied;
            return copied;
        }

        public int Read(Span<float> buffer)
        {
            var copied = Math.Min(Math.Min(buffer.Length, maximumRead), samples.Length - position);
            samples.AsSpan(position, copied).CopyTo(buffer);
            position += copied;
            return copied;
        }
    }
}
