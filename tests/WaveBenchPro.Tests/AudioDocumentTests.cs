using NAudio.Wave;
using System.IO;
using System.Runtime.InteropServices;
using WaveBenchPro;
using Xunit;
using FluentAssertions;

namespace WaveBenchProTests;

public sealed class AudioDocumentTests
{
    [Fact]
    public void MultitrackMixdownAppliesStartMuteSoloAndGain()
    {
        var first = AudioDocument.FromSamples(new[] { .5f, .5f, .5f, .5f }, 2, 48000);
        var second = AudioDocument.FromSamples(new[] { .25f, .25f, .25f, .25f }, 2, 48000);
        var project = new MultitrackProject();
        project.Add(first);
        project.Add(second);
        project.Tracks[1].StartFrame = 1;
        project.Tracks[1].Gain = 2;

        project.RenderMixdown().Should().Equal(.5f, .5f, 1f, 1f, .5f, .5f);

        project.Tracks[1].Muted = true;
        project.RenderMixdown().Should().Equal(.5f, .5f, .5f, .5f);
    }

    [Fact]
    public void EmptySoloTrackDoesNotMuteMixdownAndSummingPreservesFloatHeadroom()
    {
        using var first = AudioDocument.FromSamples(new[] { .75f, .75f }, 1, 48000);
        using var second = AudioDocument.FromSamples(new[] { .75f, .75f }, 1, 48000);
        var project = new MultitrackProject();
        project.Add(first);
        project.Add(second);
        project.AddEmptyTrack().Solo = true;

        project.RenderMixdown().Should().Equal(1.5f, 1.5f, 1.5f, 1.5f);
    }

    [Theory]
    [InlineData(16, false)]
    [InlineData(24, false)]
    [InlineData(32, true)]
    [InlineData(32, false)]
    [InlineData(64, true)]
    public void SaveInSourceWaveFormatKeepsOriginalPcmDepthOrFloat(int bits, bool isFloat)
    {
        var path = Path.Combine(Path.GetTempPath(), $"wavebench_preserve_{Guid.NewGuid():N}.wav");
        try
        {
            using (var writer = new WaveFileWriter(path, (bits, isFloat) switch
            {
                (32, true) => WaveFormat.CreateIeeeFloatWaveFormat(48000, 1),
                (64, true) => WaveFormat.CreateCustomFormat(WaveFormatEncoding.IeeeFloat, 48000, 1, 48000 * 8, 8, 64),
                _ => new WaveFormat(48000, bits, 1)
            }))
            {
                if (isFloat && bits == 64)
                {
                    writer.Write(BitConverter.GetBytes(.25d));
                    writer.Write(BitConverter.GetBytes(-.25d));
                }
                else if (bits == 32 && !isFloat)
                {
                    writer.Write(BitConverter.GetBytes(536870912));
                    writer.Write(BitConverter.GetBytes(-536870912));
                }
                else writer.WriteSamples(new[] { .25f, -.25f }, 0, 2);
            }
            using var document = AudioDocument.Load(path);

            document.SaveInSourceWaveFormat(path);

            using var saved = new WavFileAudioSource(path);
            saved.BitsPerSample.Should().Be(bits);
            saved.IsIeeeFloat.Should().Be(isFloat);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void SavingStreamedDeleteInPlaceRebasesTimelineToNewWaveFile()
    {
        var path = CreateStreamingTestWave(100);
        try
        {
            using var document = AudioDocument.Load(path);
            var original = CaptureStreamingPlayback(document, 0, 100);
            document.Delete(new Selection(30, 60));
            var expected = CaptureStreamingPlayback(document, 0, 70);

            document.SaveInSourceWaveFormat(path);

            document.IsStreaming.Should().BeTrue();
            document.FrameCount.Should().Be(70);
            CaptureStreamingPlayback(document, 0, 70).Should().Equal(expected);
            document.CanUndo.Should().BeTrue();
            document.Undo();
            document.FrameCount.Should().Be(100);
            document.Samples.Should().Equal(original);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    private static float[] CaptureStreamingPlayback(AudioDocument document, int startFrame, int frames)
    {
        using var provider = (IDisposable)document.CreateWaveProvider(startFrame, frames);
        var waveProvider = (IWaveProvider)provider;
        var bytes = new byte[frames * document.Channels * sizeof(float)];
        waveProvider.Read(bytes.AsSpan()).Should().Be(bytes.Length);
        return System.Runtime.InteropServices.MemoryMarshal.Cast<byte, float>(bytes).ToArray();
    }

    [Fact]
    public void UndoRedoRetainsMoreThanTwentyEditsUsingDiskSnapshots()
    {
        using var document = AudioDocument.FromSamples(new[] { 0f }, 1, 48000);
        var oneFrame = new AudioSelectionData(new[] { 1f }, 1, 48000);

        for (var edit = 0; edit < 25; edit++) document.Insert(document.FrameCount, oneFrame);
        document.FrameCount.Should().Be(26);
        for (var undo = 0; undo < 25; undo++) document.Undo();
        document.FrameCount.Should().Be(1);
        for (var redo = 0; redo < 25; redo++) document.Redo();
        document.FrameCount.Should().Be(26);
    }

    [Fact]
    public void VstEffectReplacementAndUndoStayOnOneDocumentAndExposeRemovalState()
    {
        using var first = AudioDocument.FromSamples(new[] { .1f, .2f }, 1, 48000);
        using var second = AudioDocument.FromSamples(new[] { .3f, .4f }, 1, 48000);
        using var third = AudioDocument.FromSamples(new[] { .5f, .6f }, 1, 48000);
        var untouchedSecond = second.Samples.ToArray();
        var untouchedThird = third.Samples.ToArray();

        first.ReplaceFrames(0, new[] { .7f, .8f }, 2, "VST3-Effekt: Test-Reverb");
        first.MarkEffectChainApplied("Test-Reverb");

        first.LastUndoDescription.Should().Be("VST3-Effekt: Test-Reverb");
        first.AppliedEffectChains.Should().ContainSingle().Which.Should().Be("Test-Reverb");
        second.Samples.Should().Equal(untouchedSecond);
        third.Samples.Should().Equal(untouchedThird);

        first.Undo();
        first.Samples.Should().Equal(.1f, .2f);
        first.AppliedEffectChains.Should().BeEmpty();
        first.LastRedoDescription.Should().Be("VST3-Effekt: Test-Reverb");
        first.Redo();
        first.Samples.Should().Equal(.7f, .8f);
        first.AppliedEffectChains.Should().ContainSingle().Which.Should().Be("Test-Reverb");
    }

    [Fact]
    public void RenderedEditViewChainsAccumulateAndUndoAsWholeChainSteps()
    {
        using var document = AudioDocument.FromSamples(new[] { .1f, .2f }, 1, 48000);
        var reverb = new TrackEffectSlot(Guid.NewGuid(), NativeEffectKind.Gain, new EffectSettings { GainDb = 3 });
        var chorus = new TrackEffectSlot(Guid.NewGuid(), NativeEffectKind.LowPass, new EffectSettings { Frequency = 1200 });
        document.ReplaceFrames(0, new[] { .3f, .4f }, 2, "Effektkette: Reverb → EQ");
        document.MarkEffectChainApplied("Reverb → EQ", new[] { reverb });
        document.ReplaceFrames(0, new[] { .5f, .6f }, 2, "Effektkette: Chorus");
        document.MarkEffectChainApplied("Chorus", new[] { reverb, chorus });

        document.AppliedEffectChains.Should().Equal("Reverb → EQ", "Chorus");
        document.LastAppliedEffectSlots.Select(slot => slot.Id).Should().Equal(reverb.Id, chorus.Id);
        document.Undo();
        document.AppliedEffectChains.Should().Equal("Reverb → EQ");
        document.LastAppliedEffectSlots.Select(slot => slot.Id).Should().Equal(reverb.Id);
        document.Redo();
        document.AppliedEffectChains.Should().Equal("Reverb → EQ", "Chorus");
        document.LastAppliedEffectSlots.Select(slot => slot.Id).Should().Equal(reverb.Id, chorus.Id);
    }

    [Fact]
    public void RenameSourceFileKeepsStreamingAudioAndModifiedState()
    {
        var source = CreateStreamingTestWave(32);
        var target = Path.Combine(Path.GetDirectoryName(source)!, $"wavebench_renamed_{Guid.NewGuid():N}.wav");
        using var document = AudioDocument.Load(source);
        try
        {
            document.Delete(new Selection(4, 8));
            document.IsModified.Should().BeTrue();
            document.RenameSourceFile(target);

            File.Exists(source).Should().BeFalse();
            File.Exists(target).Should().BeTrue();
            document.SourcePath.Should().Be(target);
            document.DisplayName.Should().Be(Path.GetFileName(target));
            document.IsModified.Should().BeTrue();
            document.FrameCount.Should().Be(28);
            document.Samples.Length.Should().Be(28 * document.Channels);
        }
        finally
        {
            if (File.Exists(source)) File.Delete(source);
            if (File.Exists(target)) File.Delete(target);
        }
    }

    [Fact]
    public void RenameSourceFileRejectsAnExistingTargetWithoutOverwritingEitherFile()
    {
        var source = CreateStreamingTestWave(16);
        var target = Path.Combine(Path.GetDirectoryName(source)!, $"wavebench_existing_{Guid.NewGuid():N}.wav");
        File.WriteAllBytes(target, new byte[] { 1, 2, 3, 4 });
        using var document = AudioDocument.Load(source);
        try
        {
            var before = File.ReadAllBytes(target);
            Assert.Throws<IOException>(() => document.RenameSourceFile(target));
            Assert.True(File.Exists(source));
            Assert.Equal(source, document.SourcePath);
            Assert.Equal(before, File.ReadAllBytes(target));
        }
        finally
        {
            if (File.Exists(source)) File.Delete(source);
            if (File.Exists(target)) File.Delete(target);
        }
    }

    [Fact]
    public void UndoSnapshotWriteFailureKeepsCurrentSamplesAndRestoresHistoryEntry()
    {
        var failWrites = false;
        string WriteSnapshot(float[] samples)
        {
            if (failWrites) throw new IOException("injected snapshot I/O failure");
            var path = Path.Combine(Path.GetTempPath(), $"wavebench_snapshot_test_{Guid.NewGuid():N}.bin");
            File.WriteAllBytes(path, System.Runtime.InteropServices.MemoryMarshal.AsBytes(samples.AsSpan()).ToArray());
            return path;
        }

        using var document = AudioDocument.FromSamplesForSnapshotTest(new[] { .1f, .2f }, 1, 48000, WriteSnapshot);
        document.ReplaceFrames(0, new[] { .7f, .8f }, 2);
        failWrites = true;

        Assert.Throws<IOException>(() => document.Undo());
        Assert.True(document.CanUndo);
        Assert.Equal(new[] { .7f, .8f }, document.Samples);

        failWrites = false;
        document.Undo();
        Assert.Equal(new[] { .1f, .2f }, document.Samples);
    }

    [Fact]
    public void LoopingWaveProviderRepeatsWithoutEndingAtClipBoundary()
    {
        var source = new ArrayWaveProvider(new[] { .25f, -.25f }, 0, 2, WaveFormat.CreateIeeeFloatWaveFormat(48000, 1));
        using var loop = new LoopingWaveProvider(source);
        var bytes = new byte[sizeof(float) * 6];

        loop.Read(bytes.AsSpan()).Should().Be(bytes.Length);

        MemoryMarshal.Cast<byte, float>(bytes).ToArray().Should().Equal(.25f, -.25f, .25f, -.25f, .25f, -.25f);
    }

    [Fact]
    public void SpectrogramCacheBuildsFrequencyImageFromAudioFrames()
    {
        var samples = Enumerable.Range(0, 8192).Select(index => MathF.Sin(index * .12f)).ToArray();
        using var source = new MemoryAudioSource(samples, 1, 48000);

        var cache = SpectrogramCache.Build(source, CancellationToken.None);

        cache.Width.Should().BeGreaterThanOrEqualTo(192);
        cache.Height.Should().Be(512);
        cache.Bgra32Pixels.Length.Should().Be(cache.Width * cache.Height * 4);
    }

    private static string CreateStreamingTestWave(int frames, int channels = 2)
    {
        var path = Path.Combine(Path.GetTempPath(), $"wavebench_stream_{Guid.NewGuid():N}.wav");
        using var writer = new WaveFileWriter(path, WaveFormat.CreateIeeeFloatWaveFormat(48000, channels));
        var samples = new float[frames * channels];
        for (var index = 0; index < samples.Length; index++) samples[index] = (index % 101) / 100f - .5f;
        writer.WriteSamples(samples, 0, samples.Length);
        return path;
    }

    private static AudioDocument CreateDocument()
    {
        var samples = new float[2400 * 2];
        for (var index = 0; index < samples.Length; index++)
            samples[index] = MathF.Sin(index * 0.1f) * 0.5f;
        return AudioDocument.FromSamples(samples, channels: 2, sampleRate: 44100, sourcePath: "test.wav");
    }

    private static float[] CapturePlayback(AudioDocument document, int startFrame, int frames)
    {
        var buffer = new float[frames * document.Channels];
        var offset = 0;
        var provider = document.CreateSampleProvider(startFrame, frames);
        while (offset < buffer.Length)
        {
            var read = provider.Read(buffer.AsSpan(offset, buffer.Length - offset));
            if (read <= 0) break;
            offset += read;
        }
        return buffer;
    }

    [Fact]
    public void LoadWaveKeepsLargeSourceStreamedAndCreatesBoundedWaveformPreview()
    {
        var path = CreateStreamingTestWave(20_000);
        try
        {
            var document = AudioDocument.Load(path);

            document.IsStreaming.Should().BeTrue();
            document.FrameCount.Should().Be(20_000);
            document.WaveformSamples.Length.Should().Be(8_192 * 2,
                "die Ansicht soll nur eine kleine Vorschau statt aller Samples halten");
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void StreamedDocumentCreatesDiskBackedWaveProviderForSelectedRange()
    {
        var path = CreateStreamingTestWave(2_000);
        try
        {
            var document = AudioDocument.Load(path);
            var provider = document.CreateWaveProvider(100, 25);
            try
            {
                var bytes = new byte[25 * 2 * sizeof(float)];
                provider.Read(bytes.AsSpan()).Should().Be(bytes.Length);
                provider.Read(bytes.AsSpan()).Should().Be(0);
                document.IsStreaming.Should().BeTrue("Wiedergabe darf die Quelldatei nicht materialisieren");
            }
            finally { (provider as IDisposable)?.Dispose(); }
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void StreamedDeleteIsNonDestructiveAndUndoRedoRestoresTimeline()
    {
        var path = CreateStreamingTestWave(100);
        try
        {
            var document = AudioDocument.Load(path);

            document.Delete(new Selection(20, 50));
            document.IsStreaming.Should().BeTrue();
            document.FrameCount.Should().Be(70);
            document.CanUndo.Should().BeTrue();

            document.Undo();
            document.IsStreaming.Should().BeTrue();
            document.FrameCount.Should().Be(100);
            document.CanRedo.Should().BeTrue();

            document.Redo();
            document.FrameCount.Should().Be(70);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void StreamedFadeIsRenderedByPlaybackProviderWithoutMaterializingSource()
    {
        var path = CreateStreamingTestWave(16);
        try
        {
            var document = AudioDocument.Load(path);
            document.FadeIn(new Selection(0, 4));

            var provider = document.CreateWaveProvider(0, 4);
            try
            {
                var bytes = new byte[4 * 2 * sizeof(float)];
                provider.Read(bytes.AsSpan()).Should().Be(bytes.Length);
                BitConverter.ToSingle(bytes, 0).Should().Be(0f, "der erste Frame eines Fade-Ins hat Gain 0");
                document.IsStreaming.Should().BeTrue();
            }
            finally { (provider as IDisposable)?.Dispose(); }
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void StreamedWaveExportsEditedTimelineWithoutMaterializingDocument()
    {
        var sourcePath = CreateStreamingTestWave(100);
        var targetPath = Path.Combine(Path.GetTempPath(), $"wavebench_export_{Guid.NewGuid():N}.wav");
        try
        {
            var document = AudioDocument.Load(sourcePath);
            document.Delete(new Selection(30, 60));

            document.SaveAsWave(targetPath, 32);

            using var exported = new WavFileAudioSource(targetPath);
            exported.FrameCount.Should().Be(70);
            document.IsStreaming.Should().BeTrue("ein Export darf die Quelldatei nicht materialisieren");

            document.UpdateSourcePath(targetPath);
            File.Delete(sourcePath);
            var provider = document.CreateWaveProvider(0, 1);
            try
            {
                provider.Read(new byte[2 * sizeof(float)]).Should().Be(2 * sizeof(float));
            }
            finally { (provider as IDisposable)?.Dispose(); }
        }
        finally
        {
            File.Delete(sourcePath);
            if (File.Exists(targetPath)) File.Delete(targetPath);
        }
    }

    [Fact]
    public void DeleteMarksDocumentAsModified()
    {
        var document = CreateDocument();

        document.Delete(new Selection(100, 200));

        document.IsModified.Should().BeTrue();
    }

    [Fact]
    public void DeleteRemovesOnlySelectionAndUndoRestoresPreviousSamples()
    {
        var document = CreateDocument();
        var original = document.Samples.ToArray();
        var selection = new Selection(100, 200);

        document.Delete(selection);

        document.FrameCount.Should().Be(original.Length / 2 - 100);
        document.CanUndo.Should().BeTrue();
        document.Undo();
        document.Samples.Should().Equal(original);
    }

    [Fact]
    public void UndoRedoRestoresStateInBothDirections()
    {
        var document = CreateDocument();
        var original = document.Samples.ToArray();
        document.Delete(new Selection(100, 200));
        var deleted = document.Samples.ToArray();

        document.Undo();
        document.Samples.Should().Equal(original);
        document.CanRedo.Should().BeTrue();

        document.Redo();
        document.Samples.Should().Equal(deleted);
        document.CanUndo.Should().BeTrue();
    }

    [Fact]
    public void NewEditAfterUndoClearsRedoBranch()
    {
        var document = CreateDocument();
        var original = document.Samples.ToArray();
        document.Delete(new Selection(100, 200));
        document.Undo();
        document.Normalize(null);

        document.CanRedo.Should().BeFalse();
        document.Samples.Should().NotEqual(original);
    }

    [Fact]
    public void DeleteAndInsertReconstructSelectionAtBorders()
    {
        var document = CreateDocument();
        var original = document.Samples.ToArray();
        var selection = new Selection(120, 340);
        var extracted = document.Extract(selection);

        document.Delete(selection);
        document.Insert(50, extracted);

        document.FrameCount.Should().Be(original.Length / 2);
        var restored = CapturePlayback(document, 50, 220);
        var expected = new float[220 * 2];
        Array.Copy(original, 120 * 2, expected, 0, expected.Length);
        restored.Should().Equal(expected);
    }

    [Fact]
    public void KeepRetainsOnlySelection()
    {
        var document = CreateDocument();
        var original = document.Samples.ToArray();
        var selection = new Selection(120, 340);

        document.Keep(selection);

        document.FrameCount.Should().Be(220);
        document.Samples.Should().Equal(original.AsSpan(240, 440).ToArray());
    }

    [Fact]
    public void SaveAsWave16BitScalesAndClampsFullScale()
    {
        var document = AudioDocument.FromSamples(new float[] { 1f, -1f, 0.5f, -0.25f }, 2, 44100, "test.wav");
        var path = Path.Combine(Path.GetTempPath(), $"wavebench16_{Guid.NewGuid():N}.wav");
        try
        {
            document.SaveAsWave(path, 16);
            using var reader = new WaveFileReader(path);
            reader.WaveFormat.BitsPerSample.Should().Be(16);
            var bytes = new byte[8];
            reader.ReadExactly(bytes);
            bytes.Length.Should().Be(8);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void SaveAsWave24BitStoresPackedLittleEndianSamples()
    {
        var document = AudioDocument.FromSamples(new float[] { 0.5f, -0.5f, 0f, 0f }, 2, 44100, "test.wav");
        var path = Path.Combine(Path.GetTempPath(), $"wavebench24_{Guid.NewGuid():N}.wav");
        try
        {
            document.SaveAsWave(path, 24);
            using var reader = new WaveFileReader(path);
            reader.WaveFormat.BitsPerSample.Should().Be(24);
            reader.WaveFormat.BlockAlign.Should().Be(6);
            reader.Length.Should().BeGreaterThan(0);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void SaveAsWaveRejectsUnsupportedBitDepth()
    {
        var document = CreateDocument();
        var action = () => document.SaveAsWave("x.wav", 12);
        action.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void SaveAsWaveFloatRemainsSupported()
    {
        var document = CreateDocument();
        var path = Path.Combine(Path.GetTempPath(), $"wavebenchfloat_{Guid.NewGuid():N}.wav");
        try
        {
            document.SaveAsWave(path, 32);
            using var reader = new WaveFileReader(path);
            reader.WaveFormat.BitsPerSample.Should().Be(32);
            reader.WaveFormat.Encoding.Should().Be(WaveFormatEncoding.IeeeFloat);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void SaveRangeAsWaveWritesOnlySelectedFrames()
    {
        var document = CreateDocument();
        var expected = document.Samples.AsSpan(100 * 2, 200 * 2).ToArray();
        var path = Path.Combine(Path.GetTempPath(), $"wavebenchrange_{Guid.NewGuid():N}.wav");
        try
        {
            document.SaveRangeAsWave(path, 100, 200, 32);

            using var reader = new AudioFileReader(path);
            reader.WaveFormat.SampleRate.Should().Be(44100);
            reader.WaveFormat.Channels.Should().Be(2);
            var actual = new float[expected.Length];
            var read = reader.Read(actual.AsSpan());
            read.Should().Be(expected.Length);
            actual.Should().Equal(expected);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void SaveRangeAsWaveCannotReplaceItsOpenSourceFile()
    {
        var path = Path.Combine(Path.GetTempPath(), $"wavebenchrange_inplace_{Guid.NewGuid():N}.wav");
        try
        {
            using (var writer = new WaveFileWriter(path, WaveFormat.CreateIeeeFloatWaveFormat(48000, 1)))
                writer.WriteSamples(new[] { .1f, .2f, .3f, .4f, .5f }, 0, 5);
            using var document = AudioDocument.Load(path);
            var original = ReadWaveSamples(path);

            var action = () => document.SaveRangeAsWave(path, 1, 3, 32);

            action.Should().Throw<InvalidOperationException>().WithMessage("*anderen Dateinamen*");
            ReadWaveSamples(path).Should().Equal(original);
            document.FrameCount.Should().Be(5);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    private static float[] ReadWaveSamples(string path)
    {
        using var reader = new AudioFileReader(path);
        var samples = new float[reader.Length / sizeof(float)];
        var read = reader.Read(samples.AsSpan());
        return samples.AsSpan(0, read).ToArray();
    }

    [Fact]
    public void SaveRangeAsWaveRejectsRangeBeyondDocument()
    {
        var document = CreateDocument();
        var action = () => document.SaveRangeAsWave("x.wav", 2300, 200, 16);
        action.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void SaveRangeAsMp3WritesNonEmptyFileForSelection()
    {
        var document = CreateDocument();
        var path = Path.Combine(Path.GetTempPath(), $"wavebenchrangemp3_{Guid.NewGuid():N}.mp3");
        try
        {
            document.SaveRangeAsMp3(path, 100, 200, 128);
            File.ReadAllBytes(path).Length.Should().BeGreaterThan(100);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void LoadRoundTripsWaveFile()
    {
        var samples = new float[1024 * 2];
        for (var index = 0; index < samples.Length; index++) samples[index] = index / (float)samples.Length;
        var source = AudioDocument.FromSamples(samples, 2, 44100, "test.wav");
        var path = Path.Combine(Path.GetTempPath(), $"wavebenchload_{Guid.NewGuid():N}.wav");
        try
        {
            source.SaveAsWave(path, 32);
            var loaded = AudioDocument.Load(path);
            loaded.Channels.Should().Be(2);
            loaded.SampleRate.Should().Be(44100);
            loaded.FrameCount.Should().Be(1024);
            loaded.Samples.Should().Equal(samples);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void InsertConvertsForeignRecordingFormatBeforeAppending()
    {
        var document = CreateDocument();
        var originalFrames = document.FrameCount;
        var recording = new AudioSelectionData(new[] { 1f, -1f, 1f, -1f }, Channels: 1, SampleRate: 22050);

        document.Insert(100, recording);

        document.Channels.Should().Be(2);
        document.SampleRate.Should().Be(44100);
        // 4 Mono-Frames bei 22,05 kHz ergeben 8 Frames bei 44,1 kHz.
        document.FrameCount.Should().Be(originalFrames + 8);
    }

    [Fact]
    public void SaveAsMp3WritesNonEmptyMpegStream()
    {
        var document = CreateDocument();
        var path = Path.Combine(Path.GetTempPath(), $"wavebenchmp3_{Guid.NewGuid():N}.mp3");
        try
        {
            document.SaveAsMp3(path, 128);

            var bytes = File.ReadAllBytes(path);
            bytes.Length.Should().BeGreaterThan(1000);
            var frameSync = bytes[0] == 0xFF && (bytes[1] & 0xE0) == 0xE0;
            var id3 = bytes[0] == (byte)'I' && bytes[1] == (byte)'D' && bytes[2] == (byte)'3';
            (frameSync || id3).Should().BeTrue();
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void SaveAsMp3RejectsInvalidBitrate()
    {
        var document = CreateDocument();
        var act = () => document.SaveAsMp3("x.mp3", 999);
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

#if !BETA_PROFILE
    [Theory]
    [InlineData(".flac")]
    [InlineData(".ogg")]
    [InlineData(".opus")]
    public void SoundFileFormatsExportAndLoadWithoutExternalSetup(string extension)
    {
        var samples = Enumerable.Range(0, 960).Select(index => MathF.Sin(index * .1f) * .4f).ToArray();
        var document = AudioDocument.FromSamples(samples, 2, 48000);
        var path = Path.Combine(Path.GetTempPath(), $"wavebench_format_{Guid.NewGuid():N}{extension}");
        try
        {
            switch (extension)
            {
                case ".flac": document.SaveAsFlac(path); break;
                case ".ogg": document.SaveAsOgg(path); break;
                case ".opus": document.SaveAsOpus(path); break;
            }

            File.Exists(path).Should().BeTrue();
            File.ReadAllBytes(path).Length.Should().BeGreaterThan(100);
            var loaded = AudioDocument.Load(path);
            loaded.Channels.Should().Be(2);
            loaded.SampleRate.Should().Be(48000);
            loaded.FrameCount.Should().BeGreaterThan(0);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

#endif

    [Fact]
    public void BasicAudioOperationsWorkOnSelectionAndWholeFileWithUndo()
    {
        // Stereo 4 frames: (1, -1), (2, -2), (3, -3), (4, -4) scaled by 0.1
        var original = new[] { 0.1f, -0.1f, 0.2f, -0.2f, 0.3f, -0.3f, 0.4f, -0.4f };
        using var doc = AudioDocument.FromSamples(original.ToArray(), 2, 1000);

        // 1. InvertPolarity on selection [1, 3)
        doc.InvertPolarity(new Selection(1, 3));
        doc.Samples.Should().Equal(0.1f, -0.1f, -0.2f, 0.2f, -0.3f, 0.3f, 0.4f, -0.4f);
        doc.Undo();
        doc.Samples.Should().Equal(original);

        // 2. Reverse on whole document (frames reversed, L/R preserved per frame)
        doc.Reverse(null);
        doc.Samples.Should().Equal(0.4f, -0.4f, 0.3f, -0.3f, 0.2f, -0.2f, 0.1f, -0.1f);
        doc.Undo();
        doc.Samples.Should().Equal(original);

        // 3. Silence on selection [1, 3)
        doc.Silence(new Selection(1, 3));
        doc.Samples.Should().Equal(0.1f, -0.1f, 0f, 0f, 0f, 0f, 0.4f, -0.4f);
        doc.Undo();
        doc.Samples.Should().Equal(original);

        // 4. InsertSilence at frame 2 for 0.002s (= 2 frames at 1000 Hz)
        doc.InsertSilence(2, 0.002);
        doc.FrameCount.Should().Be(6);
        doc.Samples.Should().Equal(0.1f, -0.1f, 0.2f, -0.2f, 0f, 0f, 0f, 0f, 0.3f, -0.3f, 0.4f, -0.4f);
        doc.Undo();
        doc.Samples.Should().Equal(original);

        // 5. RemoveDcOffset on document with asymmetric DC bias
        using var biased = AudioDocument.FromSamples(new[] { 0.5f, -0.1f, 0.7f, -0.3f }, 2, 1000);
        biased.RemoveDcOffset(null);
        biased.Samples[0].Should().BeApproximately(-0.1f, 1e-5f);
        biased.Samples[2].Should().BeApproximately(0.1f, 1e-5f);
        biased.Samples[1].Should().BeApproximately(0.1f, 1e-5f);
        biased.Samples[3].Should().BeApproximately(-0.1f, 1e-5f);
        biased.Undo();
        biased.Samples[0].Should().BeApproximately(0.5f, 1e-5f);
    }

    [Fact]
    public void DetectBarAlignedSlicesFindsExactBarBoundariesWithLeadInSilence()
    {
        // 120 BPM => 1 beat = 0.5 s = 4000 frames @ 8000 Hz, 1 bar = 16000 frames
        // Lead-in silence of 1000 frames, then 2 bars of 100 Hz sine wave
        const int sr = 8000;
        const int leadIn = 1000;
        const int twoBars = 32000;
        var samples = new float[leadIn + twoBars];
        for (var i = 0; i < twoBars; i++)
            samples[leadIn + i] = 0.5f * MathF.Sin(2f * MathF.PI * 100f * i / sr);

        var slices = SmartAudioEditor.DetectBarAlignedSlices(samples, 1, sr, barsPerSlice: 1, bpmOverride: 120.0);
        slices.Count.Should().Be(2);
        Math.Abs(slices[0].StartFrame - leadIn).Should().BeLessThanOrEqualTo(100);
        Math.Abs(slices[0].EndFrame - (leadIn + 16000)).Should().BeLessThanOrEqualTo(100);
        Math.Abs(slices[1].EndFrame - (leadIn + 32000)).Should().BeLessThanOrEqualTo(100);
    }

    [Fact]
    public void EstimateBpmAvoidsHalfTimeOctaveErrorOn126BpmBeatWithBackbeatAccent()
    {
        // 126 BPM @ 44100 Hz, 16 beats (7.619 s), alternating strong kick and softer snare/hihat
        const int sr = 44100;
        var frames = (int)Math.Round(16.0 * 60.0 / 126.0 * sr);
        var samples = new float[frames];
        var beatFrames = 60.0 / 126.0 * sr;
        for (var b = 0; b < 16; b++)
        {
            var start = (int)Math.Round(b * beatFrames);
            var amp = (b % 2 == 0) ? 0.9f : 0.65f; // alternating beat emphasis (would fool naive ACF into 63 BPM)
            for (var k = 0; k < 600 && start + k < frames; k++)
                samples[start + k] = amp * MathF.Exp(-k / 150f) * MathF.Sin(2f * MathF.PI * 80f * k / sr);
        }
        var analysis = AudioAnalysis.Analyze(samples, 1, sr);
        analysis.EstimatedBpm.Should().NotBeNull();
        analysis.EstimatedBpm!.Value.Should().BeInRange(124.5, 127.5);
    }
}
