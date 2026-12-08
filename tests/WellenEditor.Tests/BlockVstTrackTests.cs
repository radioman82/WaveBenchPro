using System.IO;
using NAudio.Vst3;
using NAudio.Wave;
using WellenEditor;
using Xunit;

namespace WellenEditorTests;

public sealed class BlockVstTrackTests
{
    private static TrackEffectSlot Vst()
    {
        var info = new Vst3ClassInfo("fake", "Audio Module Class", "Fake", "Tests", "1", "", "Fx");
        return TrackEffectSlot.ForVst(new Vst3EffectDescriptor("Fake", "Tests", "fake.vst3", info, "Fx"));
    }

    [Fact]
    public void LegacyWaveProviderStillRejectsActiveMasterVst()
    {
        using var sound = AudioDocument.FromSamples(new float[1024], 1, 48000);
        var project = new MultitrackProject(); project.Add(sound);
        project.SetMasterEffects(new[] { Vst() });
        Assert.Throws<NotSupportedException>(() => new MultitrackWaveProvider(project));
        Assert.Throws<NotSupportedException>(() => new BlockMixdownRenderer(project));
        project.MasterEffectsBypassed = true;
        using var renderer = new BlockMixdownRenderer(project);
        Assert.NotNull(renderer);
    }

    [Fact]
    public void PreparedLivePlaybackProcessesMasterVstAfterTrackSumming()
    {
        using var sound = AudioDocument.FromSamples(Enumerable.Repeat(.3f, 256).ToArray(), 1, 48000);
        var project = new MultitrackProject(); project.Add(sound); project.Add(sound);
        project.SetMasterEffects(new[] { Vst() });
        using var session = new PreparedMultitrackSession(project.Snapshot(), project.Tracks,
            masterVstFactory: (_, source) => new ClampProvider(source));
        using var renderer = session.OpenRenderer(0, session.FrameCount, loop: false, blockFrames: 128);
        var output = new float[256];
        Assert.Equal(128, renderer.Read(output, 128));
        Assert.InRange(Math.Abs(output[0] - .4f), 0, .00001f);
        Assert.InRange(Math.Abs(output[1] - .4f), 0, .00001f);
    }

    [Fact]
    public void PreparedLivePlaybackHonorsMasterBypass()
    {
        using var sound = AudioDocument.FromSamples(Enumerable.Repeat(.3f, 256).ToArray(), 1, 48000);
        var project = new MultitrackProject(); project.Add(sound); project.Add(sound);
        project.SetMasterEffects(new[] { Vst() });
        project.MasterEffectsBypassed = true;
        var factoryCalled = false;
        using var session = new PreparedMultitrackSession(project.Snapshot(), project.Tracks,
            masterVstFactory: (_, source) => { factoryCalled = true; return new ClampProvider(source); });
        using var renderer = session.OpenRenderer(0, session.FrameCount, loop: false, blockFrames: 128);
        var output = new float[256];
        Assert.Equal(128, renderer.Read(output, 128));
        Assert.False(factoryCalled);
        Assert.InRange(Math.Abs(output[0] - .6f), 0, .00001f);
    }

    [Theory]
    [InlineData(true, .4f)]
    [InlineData(false, .4f * 1.9952623f)]
    public void PreparedLivePlaybackPreservesNativeAndVstMasterInsertOrder(bool gainFirst, float expected)
    {
        using var sound = AudioDocument.FromSamples(Enumerable.Repeat(.3f, 256).ToArray(), 1, 48000);
        var project = new MultitrackProject(); project.Add(sound); project.Add(sound);
        var gain = new TrackEffectSlot(Guid.NewGuid(), NativeEffectKind.Gain, new EffectSettings { GainDb = 6 });
        var vst = Vst();
        project.SetMasterEffects(gainFirst ? new[] { gain, vst } : new[] { vst, gain });
        using var session = new PreparedMultitrackSession(project.Snapshot(), project.Tracks,
            masterVstFactory: (_, source) => new ClampProvider(source));
        using var renderer = session.OpenRenderer(0, session.FrameCount, loop: false, blockFrames: 128);
        var output = new float[256];
        Assert.Equal(128, renderer.Read(output, 128));
        Assert.InRange(Math.Abs(output[0] - expected), 0, .00001f);
    }

    [Fact]
    public void PreparedLivePlaybackPrimesStatefulMasterVstWhenStartingAtCursor()
    {
        using var sound = AudioDocument.FromSamples(Enumerable.Range(1, 512).Select(i => i / 1024f).ToArray(), 1, 48000);
        var project = new MultitrackProject(); project.Add(sound); project.SetMasterEffects(new[] { Vst() });
        BlockVstTrackRenderer.VstFactory factory = (_, source) => new HistoryProvider(source);
        using var session = new PreparedMultitrackSession(project.Snapshot(), project.Tracks, masterVstFactory: factory);
        using var fromStart = session.OpenRenderer(0, session.FrameCount, loop: false, blockFrames: 128);
        var firstBlock = new float[256];
        var secondBlock = new float[256];
        Assert.Equal(128, fromStart.Read(firstBlock, 128));
        Assert.Equal(128, fromStart.Read(secondBlock, 128));
        using var fromCursor = session.OpenRenderer(128, 128, loop: false, blockFrames: 128);
        var cursorBlock = new float[256];
        Assert.Equal(128, fromCursor.Read(cursorBlock, 128));
        Assert.Equal(secondBlock, cursorBlock);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MasterExportRespectsNativeAndVstOrder(bool gainFirst)
    {
        var path = Path.Combine(Path.GetTempPath(), $"wavebench_master_{Guid.NewGuid():N}.wav");
        try
        {
            using var sound = AudioDocument.FromSamples(Enumerable.Repeat(.5f, 256).ToArray(), 1, 48000);
            var project = new MultitrackProject(); project.Add(sound);
            var gain = new TrackEffectSlot(Guid.NewGuid(), NativeEffectKind.Gain, new EffectSettings { GainDb = 6 });
            var vst = Vst();
            project.SetMasterEffects(gainFirst ? new[] { gain, vst } : new[] { vst, gain });
            BlockMixdownRenderer.WriteWave(project, path, CancellationToken.None, vstFactory: (_, source) => new ClampProvider(source));
            using var reader = new AudioFileReader(path);
            var output = new float[2];
            Assert.Equal(2, reader.Read(output.AsSpan()));
            var expected = gainFirst ? .4 : .4 * Math.Pow(10, 6d / 20);
            Assert.InRange(Math.Abs(output[0] - expected), 0, .00001);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BlockwiseVstRespectsInsertOrderAndMatchesLegacyTrack(bool gainFirst)
    {
        using var sound = AudioDocument.FromSamples(Enumerable.Range(0, 8000).Select(i => .35f * MathF.Sin(i * .12f)).ToArray(), 1, 48000);
        var project = new MultitrackProject(); project.Add(sound);
        project.Tracks[0].Clips.Add(new MultitrackClip(sound, 3000));
        var gain = new TrackEffectSlot(Guid.NewGuid(), NativeEffectKind.Gain, new EffectSettings { GainDb = 6 });
        var vst = Vst();
        project.Tracks[0].SetEffects(gainFirst ? new[] { gain, vst } : new[] { vst, gain });
        var expected = project.RenderMixdown((_, input, _) => input.Select(x => Math.Clamp(x, -.4f, .4f)).ToArray());
        using var renderer = new BlockMixdownRenderer(project, 257, vstFactory: (_, source) => new ClampProvider(source));
        var block = new float[514];
        var position = 0;
        int count;
        while ((count = renderer.Read(block, 257)) > 0)
        {
            for (var i = 0; i < count * 2; i++) Assert.InRange(Math.Abs(expected[position * 2 + i] - block[i]), 0, 1e-6f);
            position += count;
        }
        Assert.Equal(expected.Length, position * 2);
    }

    [Fact]
    public void ShortVstOutputFailsAndTemporaryFilesAreRemoved()
    {
        var root = Path.Combine(Path.GetTempPath(), $"wavebench_vst_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            using var sound = AudioDocument.FromSamples(new float[8000], 1, 48000);
            var project = new MultitrackProject(); project.Add(sound); project.Tracks[0].SetEffects(new[] { Vst() });
            Assert.Throws<EndOfStreamException>(() => new BlockMixdownRenderer(project, vstFactory: (_, source) => new EmptyProvider(source.WaveFormat), cacheDirectory: root));
            Assert.Empty(Directory.GetFiles(root));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void VstTemporaryTrackExistsOnlyForLifetimeOfRenderer()
    {
        var root = Path.Combine(Path.GetTempPath(), $"wavebench_vst_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            using var sound = AudioDocument.FromSamples(new float[8000], 1, 48000);
            var project = new MultitrackProject(); project.Add(sound); project.Tracks[0].SetEffects(new[] { Vst() });
            using (var renderer = new BlockMixdownRenderer(project, vstFactory: (_, source) => new ClampProvider(source), cacheDirectory: root))
                Assert.Single(Directory.GetFiles(root));
            Assert.Empty(Directory.GetFiles(root));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void CancelDuringVstPreparationPreservesTargetAndDeletesCache()
    {
        var root = Path.Combine(Path.GetTempPath(), $"wavebench_vst_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        var target = Path.Combine(root, "mix.wav");
        File.WriteAllText(target, "original");
        try
        {
            using var sound = AudioDocument.FromSamples(new float[50000], 1, 48000);
            var project = new MultitrackProject(); project.Add(sound); project.Tracks[0].SetEffects(new[] { Vst() });
            using var cancellation = new CancellationTokenSource();
            var progress = new InlineProgress(_ => cancellation.Cancel());
            Assert.Throws<OperationCanceledException>(() => BlockMixdownRenderer.WriteWave(project, target, cancellation.Token, progress, vstFactory: (_, source) => new ClampProvider(source), cacheDirectory: root));
            Assert.Equal("original", File.ReadAllText(target));
            Assert.Single(Directory.GetFiles(root));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void RiffLimitIsCheckedBeforePreparingVstOrCreatingFiles()
    {
        var root = Path.Combine(Path.GetTempPath(), $"wavebench_vst_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var target = Path.Combine(root, "mix.wav");
            File.WriteAllText(target, "original");
            using var sound = AudioDocument.FromSamples(new[] { .1f }, 1, 48000);
            var project = new MultitrackProject(); project.Add(sound);
            project.Tracks[0].Clips[0].StartFrame = 536_870_784;
            project.Tracks[0].SetEffects(new[] { Vst() });
            var invoked = false;
            Assert.Throws<NotSupportedException>(() => BlockMixdownRenderer.WriteWave(project, target, CancellationToken.None,
                vstFactory: (_, source) => { invoked = true; return new ClampProvider(source); }, cacheDirectory: root));
            Assert.False(invoked);
            Assert.Equal("original", File.ReadAllText(target));
            Assert.Single(Directory.GetFiles(root));
        }
        finally { Directory.Delete(root, true); }
    }

    private sealed class InlineProgress(Action<double> callback) : IProgress<double> { public void Report(double value) => callback(value); }
    private sealed class EmptyProvider(WaveFormat format) : ISampleProvider
    {
        public WaveFormat WaveFormat => format;
        public int Read(float[] buffer, int offset, int count) => 0;
        public int Read(Span<float> buffer) => 0;
    }
    private sealed class ClampProvider(ISampleProvider source) : ISampleProvider
    {
        public WaveFormat WaveFormat => source.WaveFormat;
        public int Read(float[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public int Read(Span<float> buffer)
        {
            var read = source.Read(buffer);
            for (var i = 0; i < read; i++) buffer[i] = Math.Clamp(buffer[i], -.4f, .4f);
            return read;
        }
    }
    private sealed class HistoryProvider(ISampleProvider source) : ISampleProvider
    {
        private readonly float[] previous = new float[2];
        public WaveFormat WaveFormat => source.WaveFormat;
        public int Read(float[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public int Read(Span<float> buffer)
        {
            var read = source.Read(buffer);
            for (var i = 0; i < read; i++)
            {
                var channel = i % 2;
                var input = buffer[i];
                buffer[i] = (input + previous[channel]) * .5f;
                previous[channel] = input;
            }
            return read;
        }
    }
}
