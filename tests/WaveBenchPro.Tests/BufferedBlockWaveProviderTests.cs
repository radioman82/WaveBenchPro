using System.Runtime.InteropServices;
using System.IO;
using WaveBenchPro;
using Xunit;

namespace WaveBenchProTests;

public sealed class BufferedBlockWaveProviderTests
{
    [Fact]
    public async Task StopTimeoutRetainsHandlesUntilTheActualProducerHasExited()
    {
        using var entered = new ManualResetEventSlim(); using var release = new ManualResetEventSlim();
        var renderer = new GateRenderer(entered, release);
        using var provider = new BufferedBlockWaveProvider(renderer, 2);
        Assert.True(entered.Wait(TimeSpan.FromSeconds(2)));
        try
        {
            Assert.False(await provider.StopAsync(TimeSpan.FromMilliseconds(20)));
            Assert.False(provider.HandlesReleased);
            Assert.False(renderer.Disposed);
        }
        finally { release.Set(); }
        await provider.ShutdownCompletion.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.True(provider.HandlesReleased); Assert.True(renderer.Disposed);
        Assert.Equal(0, provider.Read(new byte[128]));
        Assert.True(await provider.StopAsync(TimeSpan.FromSeconds(1)));
    }
    [Fact]
    public async Task CallbackReturnsSilenceAndCountsUnderrunWhileProducerIsBlocked()
    {
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var fake = new GateRenderer(entered, release);
        using var provider = new BufferedBlockWaveProvider(fake, 2);
        Assert.True(entered.Wait(TimeSpan.FromSeconds(2)));
        var buffer = new byte[4 * 2 * sizeof(float)];
        try
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            var read = provider.Read(buffer);
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.Equal(buffer.Length, read);
            Assert.Equal(0, allocated);
            Assert.Equal(1, provider.UnderrunCount);
            Assert.All(buffer, value => Assert.Equal(0, value));
            Assert.Equal(0, provider.AudioFramesRead);
            Assert.Equal(4, provider.DeviceFramesRead);
            Assert.Equal(0, provider.TimelineFramesRead);
        }
        finally { release.Set(); }

        await provider.Completion.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Null(provider.WorkerError);
        Assert.True(fake.Disposed);
        Assert.Equal(buffer.Length, provider.Read(buffer));
        Assert.Equal(new[] { .1f, -.1f, .2f, -.2f, .3f, -.3f, .4f, -.4f }, MemoryMarshal.Cast<byte, float>(buffer).ToArray());
        Assert.Equal(4, provider.AudioFramesRead);
        Assert.Equal(8, provider.DeviceFramesRead);
        Assert.Equal(0, provider.Read(buffer));
    }

    [Fact]
    public async Task BufferedPlaybackMatchesOfflineRendererAndEnds()
    {
        using var sound = AudioDocument.FromSamples(Enumerable.Range(0, 4000).Select(i => .2f * MathF.Sin(i * .1f)).ToArray(), 1, 48000);
        var project = new MultitrackProject(); project.Add(sound);
        var expected = project.RenderMixdown();
        using var provider = new BufferedBlockWaveProvider(new BlockMixdownRenderer(project, 4096), 2);
        await provider.Completion.WaitAsync(TimeSpan.FromSeconds(2));
        var bytes = new byte[expected.Length * sizeof(float)];
        Assert.Equal(bytes.Length, provider.Read(bytes));
        Assert.Equal(expected, MemoryMarshal.Cast<byte, float>(bytes).ToArray());
        Assert.Equal(0, provider.Read(bytes));
        Assert.Equal(0, provider.UnderrunCount);
    }

    [Fact]
    public async Task DisposingAFullQueueStopsTheWorkerAndReleasesItsRenderer()
    {
        var fake = new RepeatingRenderer();
        var provider = new BufferedBlockWaveProvider(fake, 2);
        Assert.True(fake.TwoReads.Wait(TimeSpan.FromSeconds(2)));
        provider.Dispose();
        provider.Dispose();
        await provider.Completion.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.True(fake.Disposed);
    }

    [Fact]
    public async Task WorkerFailureIsExposedWithoutBlockingTheCallback()
    {
        using var provider = new BufferedBlockWaveProvider(new FailingRenderer());
        await provider.Completion.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.IsType<InvalidOperationException>(provider.WorkerError);
        Assert.Equal(0, provider.Read(new byte[32]));
    }

    [Fact]
    public async Task PrefillCompletesForShortSourceAndReportsRendererFailure()
    {
        using var sound = AudioDocument.FromSamples(new float[100], 1, 48000);
        var project = new MultitrackProject(); project.Add(sound);
        using var shortProvider = new BufferedBlockWaveProvider(new BlockMixdownRenderer(project, 256), 4);
        Assert.True(await shortProvider.PrefillAsync(2, TimeSpan.FromSeconds(2)));
        using var failed = new BufferedBlockWaveProvider(new FailingRenderer());
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => failed.PrefillAsync(1, TimeSpan.FromSeconds(2)));
        Assert.IsType<InvalidOperationException>(error.InnerException);
    }

    [Fact]
    public async Task PrefillCanTimeoutWhileRendererIsBlocked()
    {
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var provider = new BufferedBlockWaveProvider(new GateRenderer(entered, release));
        Assert.True(entered.Wait(TimeSpan.FromSeconds(2)));
        try { Assert.False(await provider.PrefillAsync(1, TimeSpan.FromMilliseconds(30))); }
        finally { release.Set(); }
        await provider.Completion.WaitAsync(TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task PrefillReportsFailureEvenWhenBlocksWereAlreadyQueued()
    {
        using var provider = new BufferedBlockWaveProvider(new FailsAfterBlockRenderer(), 2);
        await provider.Completion.WaitAsync(TimeSpan.FromSeconds(2));
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => provider.PrefillAsync(1, TimeSpan.FromSeconds(2)));
        Assert.IsType<InvalidOperationException>(error.InnerException);
    }

    [Fact]
    public async Task FailureAfterPrefillAndDisposeFailureBothRemainVisible()
    {
        using var failNow = new ManualResetEventSlim();
        using var entered = new ManualResetEventSlim();
        using var provider = new BufferedBlockWaveProvider(new LateFailingRenderer(entered, failNow), 2);
        Assert.True(await provider.PrefillAsync(1, TimeSpan.FromSeconds(2)));
        Assert.True(entered.Wait(TimeSpan.FromSeconds(2)));
        failNow.Set();
        await provider.Completion.WaitAsync(TimeSpan.FromSeconds(2));
        var error = Assert.IsType<AggregateException>(provider.WorkerError);
        Assert.Equal(2, error.InnerExceptions.Count);
        Assert.Equal(32, provider.Read(new byte[32]));
        Assert.Equal(0, provider.Read(new byte[32]));
        Assert.Same(error, provider.WorkerError);
    }

    private sealed class LateFailingRenderer(ManualResetEventSlim entered, ManualResetEventSlim failNow) : IBlockAudioRenderer
    {
        private int reads;
        public int SampleRate => 48000;
        public int BlockFrames => 4;
        public int Read(float[] buffer, int frames)
        {
            if (++reads == 1) return frames;
            entered.Set();
            if (!failNow.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException();
            throw new IOException("injected render error");
        }
        public void Dispose() => throw new IOException("injected dispose error");
    }

    [Fact]
    public async Task StopTimeoutDoesNotDisposeBlockedRendererUntilItReturns()
    {
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var renderer = new GateRenderer(entered, release);
        var provider = new BufferedBlockWaveProvider(renderer);
        Assert.True(entered.Wait(TimeSpan.FromSeconds(2)));
        try
        {
            Assert.False(await provider.StopAsync(TimeSpan.FromMilliseconds(30)));
            Assert.False(renderer.Disposed);
        }
        finally { release.Set(); }
        await provider.Completion.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.True(renderer.Disposed);
    }

    [Fact]
    public async Task CooperativeRendererReceivesCancellationAndStops()
    {
        var renderer = new CancellableRenderer();
        var provider = new BufferedBlockWaveProvider(renderer);
        Assert.True(renderer.Entered.Wait(TimeSpan.FromSeconds(2)));
        Assert.True(await provider.StopAsync(TimeSpan.FromSeconds(2)));
        Assert.True(renderer.Disposed);
        Assert.Null(provider.WorkerError);
    }

    [Fact]
    public async Task StopTimesOutWhenCancellationCallbackBlocksAndReleasesResourcesLater()
    {
        using var callbackEntered = new ManualResetEventSlim();
        using var callbackRelease = new ManualResetEventSlim();
        var renderer = new BlockingCancellationRenderer(callbackEntered, callbackRelease);
        var provider = new BufferedBlockWaveProvider(renderer);
        Assert.True(renderer.Entered.Wait(TimeSpan.FromSeconds(2)));
        try
        {
            Assert.False(await provider.StopAsync(TimeSpan.FromMilliseconds(100)).WaitAsync(TimeSpan.FromSeconds(2)));
            Assert.True(callbackEntered.Wait(TimeSpan.FromSeconds(2)));
        }
        finally { callbackRelease.Set(); }
        Assert.True(await provider.StopAsync(TimeSpan.FromSeconds(2)));
        Assert.True(renderer.Disposed);
    }

    private sealed class BlockingCancellationRenderer(ManualResetEventSlim callbackEntered, ManualResetEventSlim callbackRelease) : ICancellableBlockAudioRenderer
    {
        public ManualResetEventSlim Entered { get; } = new();
        public bool Disposed { get; private set; }
        public int SampleRate => 48000;
        public int BlockFrames => 4;
        public int Read(float[] output, int frames) => throw new InvalidOperationException();
        public int Read(float[] output, int frames, CancellationToken token)
        {
            using var registration = token.Register(() => { callbackEntered.Set(); callbackRelease.Wait(); });
            Entered.Set();
            token.WaitHandle.WaitOne();
            callbackEntered.Wait(CancellationToken.None);
            token.ThrowIfCancellationRequested();
            return 0;
        }
        public void Dispose() => Disposed = true;
    }

    [Fact]
    public async Task PartialReadThenUnderrunCountsDeviceAndTimelineSeparately()
    {
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var provider = new BufferedBlockWaveProvider(new PartialRenderer(entered, release), 2);
        Assert.True(entered.Wait(TimeSpan.FromSeconds(2)));
        var buffer = new byte[4 * 8];
        try
        {
            Assert.Equal(buffer.Length, provider.Read(buffer));
            Assert.Equal(4, provider.DeviceFramesRead);
            Assert.Equal(2, provider.TimelineFramesRead);
            Assert.Equal(1, provider.UnderrunCount);
            Assert.Equal(new[] { .1f, .1f, .2f, .2f, 0f, 0f, 0f, 0f }, MemoryMarshal.Cast<byte, float>(buffer).ToArray());
        }
        finally { release.Set(); }
        await provider.Completion.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(0, provider.Read(buffer));
        Assert.Equal(4, provider.DeviceFramesRead);
    }

    private sealed class PartialRenderer(ManualResetEventSlim entered, ManualResetEventSlim release) : IBlockAudioRenderer
    {
        private int reads;
        public int SampleRate => 48000;
        public int BlockFrames => 4;
        public int Read(float[] output, int frames)
        {
            if (Interlocked.Increment(ref reads) == 1)
            {
                output[0] = output[1] = .1f; output[2] = output[3] = .2f;
                return 2;
            }
            entered.Set();
            if (!release.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException();
            return 0;
        }
        public void Dispose() { }
    }

    private sealed class CancellableRenderer : ICancellableBlockAudioRenderer
    {
        public ManualResetEventSlim Entered { get; } = new();
        public bool Disposed { get; private set; }
        public int SampleRate => 48000;
        public int BlockFrames => 4;
        public int Read(float[] output, int frames) => throw new InvalidOperationException();
        public int Read(float[] output, int frames, CancellationToken cancellationToken)
        {
            Entered.Set();
            cancellationToken.WaitHandle.WaitOne();
            cancellationToken.ThrowIfCancellationRequested();
            return 0;
        }
        public void Dispose() => Disposed = true;
    }

    private sealed class FailingRenderer : IBlockAudioRenderer
    {
        public int SampleRate => 48000;
        public int BlockFrames => 4;
        public int Read(float[] output, int frames) => throw new InvalidOperationException("simulated renderer failure");
        public void Dispose() { }
    }

    private sealed class FailsAfterBlockRenderer : IBlockAudioRenderer
    {
        private int reads;
        public int SampleRate => 48000;
        public int BlockFrames => 4;
        public int Read(float[] output, int frames) => ++reads == 1 ? frames : throw new InvalidOperationException("simulated renderer failure");
        public void Dispose() { }
    }

    private sealed class RepeatingRenderer : IBlockAudioRenderer
    {
        private int reads;
        public ManualResetEventSlim TwoReads { get; } = new();
        public int SampleRate => 48000;
        public int BlockFrames => 4;
        public bool Disposed { get; private set; }
        public int Read(float[] output, int frames)
        {
            if (Interlocked.Increment(ref reads) == 2) TwoReads.Set();
            return frames;
        }
        public void Dispose() => Disposed = true;
    }

    private sealed class GateRenderer(ManualResetEventSlim entered, ManualResetEventSlim release) : IBlockAudioRenderer
    {
        private bool done;
        public int SampleRate => 48000;
        public int BlockFrames => 4;
        public bool Disposed { get; private set; }
        public int Read(float[] output, int frames)
        {
            if (done) return 0;
            entered.Set();
            if (!release.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException();
            new[] { .1f, -.1f, .2f, -.2f, .3f, -.3f, .4f, -.4f }.CopyTo(output, 0);
            done = true;
            return 4;
        }
        public void Dispose() => Disposed = true;
    }
}
