using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Wave;

namespace WellenEditor;

/// <summary>
/// Owns transport, playback timing, loop range, and multitrack block-preparation state
/// previously scattered across <see cref="MainWindow"/>.
/// </summary>
internal sealed class PlaybackSessionController
{
    public const int OutputLatencyMs = 50;

    public IWavePlayer? Player { get; set; }
    public AudioPlaybackLifetime HardwareLifetime { get; } = new();
    public IDisposable? PlaybackProvider { get; set; }
    public MeteringWaveProvider? PlaybackMeter { get; set; }
    public AudioDocument? PlaybackDocument { get; set; }
    public AudioDocument? MultitrackPlaybackDocument { get; set; }
    public MultitrackWaveProvider? MultitrackMixer { get; set; }
    public PreparedMultitrackPlayback? BlockPlayback { get; set; }
    public CancellationTokenSource? BlockPreparationCancellation { get; set; }
    public int BlockBufferBlocks { get; set; } = 8;
    public bool UseExperimentalBlockPlayback { get; set; }
    public Task<bool> BlockStopPending { get; set; } = Task.FromResult(true);
    public PreparedMultitrackPlayback? RetiringBlock { get; set; }
    public Task UnpublishedPreparationCleanup { get; set; } = Task.CompletedTask;
    public IWavePlayer? PreviewPlayer { get; set; }
    public Vst3PatternSequencerProvider? ActiveInstrumentPreviewProvider { get; set; }

    public bool IsPlaying { get; set; }
    public Stopwatch PlaybackClock { get; } = new();
    public long PlaybackStartFrame { get; set; }
    public long PlaybackFrameCount { get; set; }
    public long LastMeterFrame { get; set; }
    public long PlaybackSeekBaseOffset { get; set; }
    public float[]? MeterPeaksScratch { get; set; }
    public float[]? MeterRmsScratch { get; set; }

    public bool LoopSelection { get; set; }
    public bool LoopPlaybackEnabled { get; set; }
    public long LoopStartFrame { get; set; }
    public long LoopFrameCount { get; set; }

    public bool PreparingMultitrack { get; set; }
    public int PlaybackPreparationVersion { get; set; }

    public int NextPreparationVersion() => ++PlaybackPreparationVersion;

    public void BeginPlaybackWindow(long startFrame, long frameCount, bool loop)
    {
        PlaybackStartFrame = Math.Max(0, startFrame);
        PlaybackFrameCount = Math.Max(0, frameCount);
        LastMeterFrame = PlaybackStartFrame;
        PlaybackSeekBaseOffset = 0;
        LoopSelection = loop;
        IsPlaying = true;
        PlaybackClock.Restart();
    }

    public void ResetTransportState()
    {
        LoopSelection = false;
        IsPlaying = false;
        PlaybackClock.Stop();
        PlaybackDocument = null;
        MultitrackPlaybackDocument = null;
        MultitrackMixer = null;
    }

    public long ComputeElapsedFrames(int sampleRate, int latencyMs = OutputLatencyMs)
    {
        if (sampleRate <= 0) return 0;
        var elapsedMs = Math.Max(0.0, PlaybackClock.Elapsed.TotalMilliseconds - latencyMs);
        return (long)(elapsedMs * sampleRate / 1000.0);
    }
}