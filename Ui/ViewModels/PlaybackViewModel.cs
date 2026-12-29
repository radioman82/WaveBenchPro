using System.Diagnostics;
using NAudio.Wave;

namespace WaveBenchPro;

/// <summary>
/// Presentation logic and observable transport state for single-document and multitrack playback,
/// loop configuration, preparation versioning, and in-memory mixdown orchestration.
/// Free of WPF control/window/dialog dependencies for direct unit testing.
/// </summary>
internal sealed class PlaybackViewModel : ObservableObject
{
    private readonly PlaybackSessionController controller;
    private readonly IStatusReporter statusReporter;
    private readonly IDialogService dialogService;

    internal PlaybackViewModel(
        IStatusReporter statusReporter,
        IDialogService dialogService,
        PlaybackSessionController? controller = null)
    {
        this.statusReporter = statusReporter ?? throw new ArgumentNullException(nameof(statusReporter));
        this.dialogService = dialogService ?? throw new ArgumentNullException(nameof(dialogService));
        this.controller = controller ?? new PlaybackSessionController();
    }

    public PlaybackSessionController Controller => controller;

    public IWavePlayer? Player { get => controller.Player; set => controller.Player = value; }
    public AudioPlaybackLifetime HardwareLifetime => controller.HardwareLifetime;
    public IDisposable? PlaybackProvider { get => controller.PlaybackProvider; set => controller.PlaybackProvider = value; }
    public MeteringWaveProvider? PlaybackMeter { get => controller.PlaybackMeter; set => controller.PlaybackMeter = value; }
    public AudioDocument? PlaybackDocument { get => controller.PlaybackDocument; set => controller.PlaybackDocument = value; }
    public AudioDocument? MultitrackPlaybackDocument { get => controller.MultitrackPlaybackDocument; set => controller.MultitrackPlaybackDocument = value; }
    public MultitrackWaveProvider? MultitrackMixer { get => controller.MultitrackMixer; set => controller.MultitrackMixer = value; }
    public PreparedMultitrackPlayback? BlockPlayback { get => controller.BlockPlayback; set => controller.BlockPlayback = value; }
    public CancellationTokenSource? BlockPreparationCancellation { get => controller.BlockPreparationCancellation; set => controller.BlockPreparationCancellation = value; }
    public Task<bool> BlockStopPending { get => controller.BlockStopPending; set => controller.BlockStopPending = value; }
    public PreparedMultitrackPlayback? RetiringBlock { get => controller.RetiringBlock; set => controller.RetiringBlock = value; }
    public Task UnpublishedPreparationCleanup { get => controller.UnpublishedPreparationCleanup; set => controller.UnpublishedPreparationCleanup = value; }
    public IWavePlayer? PreviewPlayer { get => controller.PreviewPlayer; set => controller.PreviewPlayer = value; }
    public Vst3PatternSequencerProvider? ActiveInstrumentPreviewProvider { get => controller.ActiveInstrumentPreviewProvider; set => controller.ActiveInstrumentPreviewProvider = value; }
    public Stopwatch PlaybackClock => controller.PlaybackClock;
    public long LastMeterFrame { get => controller.LastMeterFrame; set => controller.LastMeterFrame = value; }
    public long PlaybackSeekBaseOffset { get => controller.PlaybackSeekBaseOffset; set => controller.PlaybackSeekBaseOffset = value; }
    public float[]? MeterPeaksScratch { get => controller.MeterPeaksScratch; set => controller.MeterPeaksScratch = value; }
    public float[]? MeterRmsScratch { get => controller.MeterRmsScratch; set => controller.MeterRmsScratch = value; }

    public int BlockBufferBlocks
    {
        get => controller.BlockBufferBlocks;
        set
        {
            if (controller.BlockBufferBlocks == value) return;
            controller.BlockBufferBlocks = value;
            OnPropertyChanged();
        }
    }

    public bool UseExperimentalBlockPlayback
    {
        get => controller.UseExperimentalBlockPlayback;
        set
        {
            if (controller.UseExperimentalBlockPlayback == value) return;
            controller.UseExperimentalBlockPlayback = value;
            OnPropertyChanged();
        }
    }

    public bool IsPlaying
    {
        get => controller.IsPlaying;
        set
        {
            if (controller.IsPlaying == value) return;
            controller.IsPlaying = value;
            OnPropertyChanged();
        }
    }

    public bool LoopSelection
    {
        get => controller.LoopSelection;
        set
        {
            if (controller.LoopSelection == value) return;
            controller.LoopSelection = value;
            OnPropertyChanged();
        }
    }

    public bool LoopPlaybackEnabled
    {
        get => controller.LoopPlaybackEnabled;
        set
        {
            if (controller.LoopPlaybackEnabled == value) return;
            controller.LoopPlaybackEnabled = value;
            OnPropertyChanged();
        }
    }

    public long PlaybackStartFrame
    {
        get => controller.PlaybackStartFrame;
        set
        {
            if (controller.PlaybackStartFrame == value) return;
            controller.PlaybackStartFrame = value;
            OnPropertyChanged();
        }
    }

    public long PlaybackFrameCount
    {
        get => controller.PlaybackFrameCount;
        set
        {
            if (controller.PlaybackFrameCount == value) return;
            controller.PlaybackFrameCount = value;
            OnPropertyChanged();
        }
    }

    public long LoopStartFrame
    {
        get => controller.LoopStartFrame;
        set
        {
            if (controller.LoopStartFrame == value) return;
            controller.LoopStartFrame = value;
            OnPropertyChanged();
        }
    }

    public long LoopFrameCount
    {
        get => controller.LoopFrameCount;
        set
        {
            if (controller.LoopFrameCount == value) return;
            controller.LoopFrameCount = value;
            OnPropertyChanged();
        }
    }

    public bool PreparingMultitrack
    {
        get => controller.PreparingMultitrack;
        set
        {
            if (controller.PreparingMultitrack == value) return;
            controller.PreparingMultitrack = value;
            OnPropertyChanged();
        }
    }

    public int PlaybackPreparationVersion
    {
        get => controller.PlaybackPreparationVersion;
        set
        {
            if (controller.PlaybackPreparationVersion == value) return;
            controller.PlaybackPreparationVersion = value;
            OnPropertyChanged();
        }
    }

    public int NextPreparationVersion()
    {
        var version = controller.NextPreparationVersion();
        OnPropertyChanged(nameof(PlaybackPreparationVersion));
        return version;
    }

    public void BeginPlaybackWindow(long startFrame, long frameCount, bool loop)
    {
        controller.BeginPlaybackWindow(startFrame, frameCount, loop);
        OnPropertyChanged(nameof(PlaybackStartFrame));
        OnPropertyChanged(nameof(PlaybackFrameCount));
        OnPropertyChanged(nameof(LastMeterFrame));
        OnPropertyChanged(nameof(PlaybackSeekBaseOffset));
        OnPropertyChanged(nameof(LoopSelection));
        OnPropertyChanged(nameof(IsPlaying));
    }

    public void ResetTransportState()
    {
        controller.ResetTransportState();
        OnPropertyChanged(nameof(LoopSelection));
        OnPropertyChanged(nameof(IsPlaying));
        OnPropertyChanged(nameof(PlaybackDocument));
        OnPropertyChanged(nameof(MultitrackPlaybackDocument));
        OnPropertyChanged(nameof(MultitrackMixer));
    }

    public long ComputeElapsedFrames(int sampleRate, int latencyMs = PlaybackSessionController.OutputLatencyMs) =>
        controller.ComputeElapsedFrames(sampleRate, latencyMs);

    public long ComputeCurrentAudibleFrame(double latencyMs)
    {
        var doc = controller.PlaybackDocument;
        if (doc is null) return 0;
        var offset = controller.PlaybackSeekBaseOffset +
                     (long)(Math.Max(0, controller.PlaybackClock.Elapsed.TotalSeconds - latencyMs / 1000d) * doc.SampleRate);
        return controller.BlockPlayback is { } block
            ? block.AudibleFrame((int)(block.WaveFormat.SampleRate * latencyMs / 1000))
            : controller.MultitrackMixer is { } mixer
                ? mixer.AudibleFrame((int)(mixer.WaveFormat.SampleRate * latencyMs / 1000))
                : controller.LoopSelection && controller.PlaybackFrameCount > 0
                    ? controller.PlaybackStartFrame + offset % controller.PlaybackFrameCount
                    : Math.Min(controller.PlaybackStartFrame + offset, controller.PlaybackStartFrame + controller.PlaybackFrameCount);
    }

    public void SetLoopEnabled(bool enabled, bool isMultitrack, string enabledHint, string disabledHint)
    {
        LoopPlaybackEnabled = enabled;
        if (!isMultitrack)
            LoopSelection = enabled;
        statusReporter.ReportHint(enabled ? enabledHint : disabledHint);
    }

    public async Task<AudioDocument?> RunInMemoryMixdownAsync(
        Func<bool> checkMediaBeforeExport,
        Action stopPlayback,
        Func<float[]> renderOperation,
        int sampleRate,
        string renderingHint,
        string succeededHint,
        Func<string?, string?, string> formatFailedMessage,
        string errorTitle,
        CancellationToken cancellationToken = default)
    {
        if (PreparingMultitrack) return null;
        if (!checkMediaBeforeExport()) return null;

        stopPlayback();
        statusReporter.ReportHint(renderingHint);

        var result = await MixdownService.RenderInMemoryAsync(renderOperation, cancellationToken);
        if (result.Status == MixdownStatus.Succeeded && result.Value is not null)
        {
            var mix = AudioDocument.FromSamples(result.Value, 2, sampleRate, "Mixdown.wav");
            statusReporter.ReportHint(succeededHint);
            return mix;
        }

        if (result.Status == MixdownStatus.Failed)
            dialogService.ShowError(formatFailedMessage(result.ErrorMessage, result.CleanupError), errorTitle);

        return null;
    }
}