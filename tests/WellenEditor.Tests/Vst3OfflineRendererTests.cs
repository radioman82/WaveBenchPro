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
