using Microsoft.Win32;
using NAudio.CoreAudioApi;
using NAudio.Midi;
using NAudio.Vst3;
using NAudio.Wave;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace WaveBenchPro;

public partial class MainWindow
{
    private void Play_Click(object sender, RoutedEventArgs e)
    {
        if (MultitrackPanel.Visibility == Visibility.Visible) { PlayMultitrack_Click(sender, e); return; }
        if (document is null) return;
        if (isPlaying) return;
        var selection = Waveform.GetSelection();
        var resuming = pausedAudioFrame.HasValue && ReferenceEquals(pausedAudioDocument, document) && Waveform.CursorSample == pausedAudioFrame.Value;
        var start = resuming ? (int)pausedAudioFrame!.Value : selection?.StartSample ?? Waveform.CursorSample;
        pausedAudioFrame = null; pausedAudioDocument = null;
        if (start >= document.FrameCount) start = 0;
        var count = selection.HasValue && resuming ? Math.Max(0, selection.Value.StartSample + selection.Value.Length - start) : selection?.Length ?? (document.FrameCount - start);
        if (count <= 0) return;
        loopSelection = loopPlaybackEnabled;
        if (!resuming) { loopStartFrame = start; loopFrameCount = count; }
        try
        {
            StartPlayback(start, count);
            HintText.Content = loopSelection
                ? (selection.HasValue ? "Schleifenwiedergabe der Auswahl." : "Endlosschleife aktiv – Stopp beendet die Wiedergabe.")
                : (selection.HasValue ? "Einmalige Wiedergabe der Auswahl." : "Wiedergabe ab Cursorposition.");
        }
        catch (Exception exception) { StopPlayback(); AppDialog.ShowError(this, UiLocalization.Format("MainWindowPlayback_PlaybackCouldNotStarted", exception.Message)); }
    }

    internal Func<int?, bool, IWavePlayer>? AudioOutputFactory { get; set; }
    private IWavePlayer CreatePlayer(int? maxBufferMilliseconds = null, bool preferEventSync = false)
    {
        if (AudioOutputFactory is { } factory) return factory(maxBufferMilliseconds, preferEventSync);
        hardwareLifetime.EnsureReady();
        if (AudioHardwareSettings.OutputReselectionRequired)
            throw new InvalidOperationException("Das Ausgabegerät muss unter Optionen → Audio-Hardware erneut ausgewählt werden.");
        var config = maxBufferMilliseconds.HasValue || preferEventSync
            ? AudioHardwareSettings.Output with
            {
                BufferMilliseconds = maxBufferMilliseconds.HasValue
                    ? Math.Min(AudioHardwareSettings.Output.BufferMilliseconds, maxBufferMilliseconds.Value)
                    : AudioHardwareSettings.Output.BufferMilliseconds,
                PreferEventSync = preferEventSync
            }
            : AudioHardwareSettings.Output;
        return AudioHardwareBackend.Default.CreatePlayback(config);
    }

    private void Player_PlaybackStopped(object? sender, StoppedEventArgs e)
    {
        Dispatcher.Invoke(() =>
        {
            if (!ReferenceEquals(sender, player)) return;
            if (blockPlayback is { WorkerError: { } renderError } failed)
            { BlockPlaybackFailed(failed, renderError); return; }
            if (e.Exception is not null)
            {
                AudioHardwareSettings.RequireReselection(AudioDirection.Output);
                StopPlayback();
                HintText.Content = UiLocalization.Format("Playback_ErrorDetail", e.Exception.Message);
                HardwareStatusText.Text = UiLocalization.Format("Playback_AudioDeviceStoppedDetail", e.Exception.Message);
            }
            else
            {
                // Der Anzeige-Cursor läuft bewusst um die WASAPI-Pufferlatenz hinter
                // der Stoppuhr. PlaybackStopped trifft daher ein, bevor der letzte
                // Timer-Tick die Endposition erreichen kann. Am natürlichen Ende
                // wird die Position explizit vervollständigt.
                var finalFrame = playbackStartFrame + playbackFrameCount;
                if (ReferenceEquals(playbackDocument, document))
                {
                    Waveform.SetPlaybackCursor(null);
                    if (!Waveform.GetSelection().HasValue)
                        Waveform.SetCursor((int)Math.Clamp(finalFrame, 0, document?.FrameCount ?? 0), notifySelectionChanged: false);
                }
                var finishingMidiRec = isMidiTrackRecording;
                StopPlayback();
                if (MultitrackPanel.Visibility == Visibility.Visible && !finishingMidiRec)
                    multitrack.CursorPosition = 0;
                if (finishingMidiRec)
                    _ = FinishMidiTrackRecordingAsync();
                else if (MultitrackPanel.Visibility == Visibility.Visible && liveTrackPreview is not null && previewPlayer is null)
                    StartStandaloneLiveTrackPreview();
                HintText.Content = UiLocalization.GetResource("Ui_PlaybackFinished");
            }
        });
    }
    private void Stop_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(() => StopAsync(sender, e), nameof(Stop_Click), this);

    private async Task StopAsync(object sender, RoutedEventArgs e)
    {
        if (recordingStopPending || midiFinalizing) return;
        if (recorder.IsRecording) await RecordAsync(sender, e);
        var finishing = isMidiTrackRecording;
        pausedAudioFrame = null; pausedAudioDocument = null; resumeMultitrackPosition = false;
        StopPlayback(); liveTrackPreview?.Panic();
        Sequencer.ResetCursorToStart(); multitrack.CursorPosition = 0;
        if (document is not null) Waveform.SetStoppedCursor(0);
        UpdateTransportTime(0);
        if (!finishing && MultitrackPanel.Visibility == Visibility.Visible && liveTrackPreview is not null && previewPlayer is null)
            StartStandaloneLiveTrackPreview();
        HintText.Content = finishing ? "Aufnahme wird abgeschlossen." : "Gestoppt – Cursor am Anfang.";
    }

    private void MetronomeToggle_Click(object sender, RoutedEventArgs e)
    {
        var enabled = MetronomeButton.IsChecked == true;
        if (multitrackMixer is not null) multitrackMixer.MetronomeEnabled = enabled;
        HintText.Content = enabled
            ? $"Metronom-Klick aktiv ({multitrack.Bpm:0.#} BPM)."
            : "Metronom-Klick ausgeschaltet.";
    }

    private void LoopToggle_Click(object sender, RoutedEventArgs e)
    {
        loopPlaybackEnabled = LoopButton.IsChecked == true;
        if (MultitrackPanel.Visibility == Visibility.Visible)
        {
            multitrackDirty = true;
            if (loopPlaybackEnabled)
            {
                if (!Sequencer.GetPlaybackRange().HasValue && multitrack != null)
                {
                    var firstClip = multitrack.Tracks.SelectMany(t => t.Clips).FirstOrDefault();
                    if (firstClip != null)
                    {
                        var startBeat = firstClip.StartFrame / (double)multitrack.FramesPerBeat;
                        var durFrames = firstClip.SourceFrameCount * firstClip.DurationScale * multitrack.SampleRate / firstClip.Source.SampleRate;
                        var endBeat = startBeat + durFrames / multitrack.FramesPerBeat;
                        Sequencer.SetPlaybackRangeBeats(Math.Round(startBeat), Math.Round(endBeat));
                    }
                    else
                    {
                        Sequencer.SetPlaybackRangeBeats(0, 16); // 4 Takte (16 Schläge)
                    }
                }
            }
            else
            {
                Sequencer.ClearPlaybackRange();
            }
            UpdateMultitrackPlaybackRange();
        }
        else
        {
            loopSelection = loopPlaybackEnabled;
        }
        HintText.Content = loopPlaybackEnabled
            ? "Endlosschleife aktiviert. Taktleiste oben ziehen oder Rechtsklick für Loop-Länge."
            : "Endlosschleife deaktiviert.";
        UpdateSelectionText();
    }
    private void StopPlayback()
    {
        var retryError = hardwareLifetime.Retry();
        if (retryError is not null) HardwareStatusText.Text = UiLocalization.Format("Playback_AudioRelease_Prefix", retryError.GetBaseException().Message);
        var retiringBlockPlayback = blockPlayback;
        playbackPreparationVersion++;
        blockPreparationCancellation?.Cancel();
        StopPreview();
        loopSelection = false;
        isPlaying = false;
        playbackClock.Stop(); playbackTimer.Stop();
        DisposePlayer();
        playbackDocument = null;
        multitrackPlaybackDocument = null;
        multitrackMixer = null;
        blockPlayback?.Dispose();
        if (retiringBlockPlayback is not null)
        {
            retiringBlock = retiringBlockPlayback;
            blockStopPending = retiringBlockPlayback.StopAsync(TimeSpan.FromSeconds(2));
            _ = ObservePlaybackCleanupAsync(blockStopPending);
        }
        blockPlayback = null;
        Sequencer.IsPlaybackRunning = false;
        Sequencer.PositionSeconds = 0;
        Waveform.SetPlaybackCursor(null);
        if (!recorder.IsRecording) ResetLevel();
        HintText.Content = hardwareLifetime.HasPending ? UiLocalization.GetResource("Playback_StopPendingRestartBlocked") : UiLocalization.GetResource("Status_PlaybackStopped");
        if (isMidiTrackRecording) _ = FinishMidiTrackRecordingAsync();
    }

    private void Record_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(() => RecordAsync(sender, e), nameof(Record_Click), this);

    internal async Task RecordAsync(object sender, RoutedEventArgs e)
    {
        if (clipEditSession is not null) { HintText.Content = UiLocalization.GetResource("Ui_PleaseApplyDiscardClip"); return; }
        if (recordingStopPending || midiFinalizing) return;
        try
        {
            if (isMidiTrackRecording)
            {
                Stop_Click(sender, e);
                return;
            }
            if (MultitrackPanel.Visibility == Visibility.Visible && selectedTrack?.Instrument is not null && !recorder.IsRecording)
            {
                if (!EnsureRecordingMidiInput()) return;
                if (isPlaying || preparingMultitrack) StopPlayback();
                ArmLiveTrackInstrument();
                if (liveTrackPreview is null)
                {
                    HintText.Content = UiLocalization.GetResource("Ui_InstrumentNotReadyPlease");
                    return;
                }
                isMidiTrackRecording = true;
                LiveMidiCombo.IsEnabled = false;
                midiRecordStartFrame = Math.Max(0, (long)Math.Round(Sequencer.PositionSeconds * multitrack.SampleRate));
                midiRecordTrack = selectedTrack;
                Sequencer.SetRecordingTrack(selectedTrack.Id);
                RecordButton.Content = "■";
                RecordButton.ToolTip = UiLocalization.GetResource("Playback_MidiStopRecordingTip");
                HintText.Content = UiLocalization.Format("Playback_MidiRecordingActive", selectedTrack.Name);
                await PlayMultitrackAsync(sender, e);
                if (!isPlaying && isMidiTrackRecording) await FinishMidiTrackRecordingAsync();
                return;
            }
            if (recorder.IsRecording)
            {
                recordingStopPending = true;
                RecordButton.IsEnabled = false;
                var finished = await Task.Run(recorder.Finish);
                recordingStopPending = false;
                RecordButton.IsEnabled = true;
                recorder.LevelsChanged -= Recorder_LevelChanged;
                Sequencer.SetRecordingTrack(null);
                RecordButton.Content = "●";
                RecordButton.ToolTip = UiLocalization.GetResource("Ui_StartStopRecordingCtrl");
                ResetLevel();
                if (finished is not { } recorded || recorded.Samples.Length == 0)
                {
                    HintText.Content = UiLocalization.GetResource("Ui_RecordingEmptyNoAudio");
                    return;
                }

                var targetDocument = recordingTargetDocument;
                var insertAt = recordingTargetFrame;
                recordingTargetDocument = null;
                if (targetDocument is null)
                {
                    var recordedDocument = AudioDocument.FromSamples(recorded.Samples, recorded.Channels, recorded.SampleRate);
                    recordedDocument.DisplayName = UiLocalization.Format("Playback_RecordingNamePrefix", nextUntitledNumber++);
                    recordedDocument.MarkModified();
                    openDocuments.Add(recordedDocument);
                    if (recordingProjectId == multitrack.Id)
                        ImportDocuments(new[] { recordedDocument }, recordingTrackId, recordingProjectFrame);
                    else ActivateDocument(recordedDocument);
                    recordingProjectId = null; recordingTrackId = null;
                    HintText.Content = UiLocalization.GetResource("Ui_RecordingApplied");
                }
                else
                {
                    StopPlayback();
                    if (!openDocuments.Contains(targetDocument))
                        throw new InvalidOperationException("Das Zieldokument wurde während der Aufnahme geschlossen. Die Aufnahme wurde nicht eingefügt.");
                    ActivateDocument(targetDocument);
                    var oldFrameCount = targetDocument.FrameCount;
                    targetDocument.Insert(insertAt, recorded);
                    var insertedFrames = targetDocument.FrameCount - oldFrameCount;
                    RefreshAfterEdit((int)Math.Clamp((long)insertAt + insertedFrames, 0, targetDocument.FrameCount));
                    RefreshFileList();
                    HintText.Content = UiLocalization.Format("Playback_RecordingInsertedAt", insertAt);
                }

                RefreshDocumentInfo();
                UpdateSelectionText();
                UpdateUndoRedoState();
                return;
            }

            var recordingInProject = MultitrackPanel.Visibility == Visibility.Visible;
            var projectFrame = CurrentInsertFrame;
            if (recordingInProject && !await EnsureImportProjectAsync()) return;
            StopPlayback();
            if (AudioHardwareSettings.Input.DeviceId is null || AudioHardwareSettings.InputReselectionRequired)
            {
                var hardware = new AudioHardwareWindow { Owner = this };
                if (hardware.ShowDialog() != true || AudioHardwareSettings.Input.DeviceId is null)
                {
                    HintText.Content = UiLocalization.GetResource("Ui_RecordingRequiresSelectedAudio");
                    return;
                }
            }
            recordingProjectId = recordingInProject ? multitrack.Id : null;
            recordingTrackId = recordingInProject ? selectedTrack?.Id : null;
            recordingProjectFrame = projectFrame;
            recordingTargetDocument = recordingInProject ? null : document;
            recordingTargetFrame = recordingInProject || document is null ? 0 : Waveform.CursorSample;
            recorder.LevelsChanged += Recorder_LevelChanged;
            recorder.Start(AudioHardwareSettings.InputDeviceId);
            Sequencer.SetRecordingTrack(recordingTrackId);
            HardwareStatusText.Text = recorder.HardwareStatus?.ToString() ?? UiLocalization.GetResource("Playback_RecordingActiveStatus");
            RecordButton.Content = "■";
            RecordButton.ToolTip = UiLocalization.GetResource("Playback_StopRecordingCtrl");
            HintText.Content = UiLocalization.Format("Playback_RecordingActiveFormat", recorder.CaptureFormat?.SampleRate, recorder.CaptureFormat?.Channels)
                + (AudioHardwareSettings.MonitorInput ? UiLocalization.GetResource("Playback_AsioMonitoringSuffix") : "…");
        }
        catch (Exception exception)
        {
            var wasStoppingRecording = recordingStopPending;
            recordingStopPending = false;
            RecordButton.IsEnabled = true;
            try { recorder.Cancel(); } catch (Exception cleanup) { exception.Data["RecordingCleanup"] = cleanup.Message; }
            recordingTargetDocument = null;
            recordingProjectId = null; recordingTrackId = null;
            Sequencer.SetRecordingTrack(null);
            recorder.LevelsChanged -= Recorder_LevelChanged;
            RecordButton.Content = "●";
            ResetLevel();
            var operation = wasStoppingRecording ? UiLocalization.GetResource("Playback_RecordingFinishFailed") : UiLocalization.GetResource("Playback_RecordingStartFailed");
            AppDialog.ShowError(this, $"{operation}\n\n{exception.Message}");
        }
    }

    private void Recorder_LevelChanged(object? sender, float[] peaks) => Dispatcher.BeginInvoke(new Action(() => SetLevels(peaks)));

    private void SetLevels(IReadOnlyList<float> peaks, IReadOnlyList<float>? rms = null, bool clipped = false) => StereoMeter.SetLevels(peaks, rms, clipped);

    private void ResetLevel() => StereoMeter.Reset();

    private void MeterToggle_Click(object sender, RoutedEventArgs e) =>
        MeterPanel.Visibility = MeterMenuItem.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

    private void SpectrogramToggle_Click(object sender, RoutedEventArgs e)
    {
        var enabled = SpectrogramMenuItem.IsChecked == true;
        Waveform.SetSpectrogramMode(enabled);
        if (enabled && document is not null)
        {
            document.RequestSpectrogram();
            HintText.Content = UiLocalization.GetResource("Ui_ComputingSpectrogram");
        }
    }

    private void StartPlayback(long start, long count, AudioDocument? sourceDocument = null, IWaveProvider? preparedProvider = null)
    {
        var targetDocument = sourceDocument ?? document ?? throw new InvalidOperationException("Keine Audiodatei geöffnet.");
        DisposePlayer();
        playbackDocument = targetDocument;
        playbackStartFrame = start;
        playbackFrameCount = count;
        lastMeterFrame = start;
        playbackSeekBaseOffset = 0;
        if (ReferenceEquals(targetDocument, document))
            Waveform.SetPlaybackCursor(Math.Clamp(start, 0, targetDocument.FrameCount));
        player = CreatePlayer(maxBufferMilliseconds: liveTrackPreview is not null ? 10 : null, preferEventSync: liveTrackPreview is not null);
        var sourceProvider = preparedProvider ?? targetDocument.CreateWaveProvider((int)Math.Clamp(start, 0, targetDocument.FrameCount), (int)Math.Clamp(count, 0, targetDocument.FrameCount - Math.Clamp(start, 0, targetDocument.FrameCount)));
        var provider = loopSelection && sourceProvider is IRewindableWaveProvider rewindable
            ? new LoopingWaveProvider(rewindable)
            : sourceProvider;
        var meteredProvider = new MeteringWaveProvider(provider);
        playbackMeter = meteredProvider;
        playbackProvider = meteredProvider;
        player.Init(meteredProvider);
        HardwareStatusText.Text = (player as IAudioPlayback)?.Status.ToString() ?? UiLocalization.GetResource("Playback_PlayingActiveStatus");
        player.PlaybackStopped += Player_PlaybackStopped;
        playbackClock.Restart();
        player.Play();
        isPlaying = true;
        Sequencer.IsPlaybackRunning = ReferenceEquals(targetDocument, multitrackPlaybackDocument);
        playbackTimer.Start();
    }

    private void DisposePlayer()
    {
        var oldPlayer = player;
        player = null;
        var oldProvider = playbackProvider;
        playbackProvider = null;
        playbackMeter = null;
        if (oldPlayer is not null)
        {
            oldPlayer.PlaybackStopped -= Player_PlaybackStopped;
            if (hardwareLifetime.Retire(oldPlayer, oldProvider) is { } error)
            {
                AudioHardwareSettings.RequireReselection(AudioDirection.Output);
                HardwareStatusText.Text = UiLocalization.Format("MainWindow_AudioRelease_Error", error.GetBaseException().Message);
            }
        }
        else oldProvider?.Dispose();
    }

    private void StopPreview()
    {
        try { activeInstrumentPreviewProvider?.Stop(); } catch (Exception ex) { AppDialog.TraceCatch(ex, "StopPreview.Provider"); }
        activeInstrumentPreviewProvider = null;
        var oldPlayer = previewPlayer;
        previewPlayer = null;
        if (oldPlayer is null) return;
        try { oldPlayer.Stop(); } catch (Exception ex) { AppDialog.TraceCatch(ex, "StopPreview.Player"); }
        if (hardwareLifetime.Retire(oldPlayer, null) is { } error)
        {
            AudioHardwareSettings.RequireReselection(AudioDirection.Output);
            HardwareStatusText.Text = UiLocalization.Format("Playback_PreviewReleasePending", error.GetBaseException().Message);
            if (hardwareLifetime.HasPending) throw new InvalidOperationException(HardwareStatusText.Text, error);
        }
    }

    private void SeekWaveformPlayback(int targetFrame)
    {
        if (!isPlaying || document is null || !ReferenceEquals(playbackDocument, document)) return;
        var clamped = Math.Clamp(targetFrame, 0, Math.Max(0, document.FrameCount - 1));
        if (playbackMeter is { } meter &&
            clamped >= playbackStartFrame &&
            clamped < playbackStartFrame + playbackFrameCount &&
            meter.TrySeek(clamped - playbackStartFrame))
        {
            lastMeterFrame = clamped;
            playbackSeekBaseOffset = clamped - playbackStartFrame;
            playbackClock.Restart();
            Waveform.SetPlaybackCursor(clamped);
            return;
        }

        var remaining = document.FrameCount - clamped;
        if (remaining <= 0) return;
        try
        {
            StartPlayback(clamped, remaining);
            Waveform.SetPlaybackCursor(clamped);
        }
        catch (Exception exception)
        {
            StopPlayback();
            HintText.Content = UiLocalization.Format("Playback_ErrorDetail", exception.Message);
        }
    }

    private void PlaybackTimer_Tick(object? sender, EventArgs e)
    {
        UpdateTransportTime();
        if (playbackDocument is null || !isPlaying) return;
        // Die hörbare Position liegt um die Ausgangspuffer-Latenz hinter der Wanduhr.
        var hardwareLatency = player is IAudioPlayback hardware && hardware.AverageLatency.TotalMilliseconds > 0
            ? hardware.AverageLatency.TotalMilliseconds
            : OutputLatencyMs;
        var elapsed = Math.Max(0d, playbackClock.Elapsed.TotalSeconds - hardwareLatency / 1000d);
        var playedFrames = (long)(elapsed * playbackDocument.SampleRate);
        if (player is IAudioPlayback positioned)
        {
            try
            {
                if (positioned.SourceError is { } sourceError) throw sourceError;
                HardwareStatusText.Text = positioned.Status + $" · Vorlauf-Unterläufe: {positioned.ReadAheadUnderruns}";
            }
            catch (Exception error)
            {
                AudioHardwareSettings.RequireReselection(AudioDirection.Output);
                StopPlayback(); HardwareStatusText.Text = UiLocalization.GetResource("Playback_AudioDeviceStoppedPrefix") + error.Message; return;
            }
        }
        if (blockPlayback is { WorkerError: { } workerError } failed)
        { BlockPlaybackFailed(failed, workerError); return; }
        var audibleOffset = playbackSeekBaseOffset + playedFrames;

        var frame = CurrentAudibleFrame();
        if (isMidiTrackRecording)
        {
            Sequencer.UpdateRecordingPreview(frame);
            if (liveTrackPreview?.LastError is { } liveError || midiAudioTake?.Error is not null || midiAudioTake?.Overflowed == true)
            {
                Stop_Click(this, new RoutedEventArgs());
                HintText.Content = UiLocalization.GetResource("Ui_LiveRecordingStoppedPartial");
                return;
            }
        }
        if (ReferenceEquals(playbackDocument, multitrackPlaybackDocument) && !Sequencer.IsDraggingPlayhead) Sequencer.PositionSeconds = frame / (double)playbackDocument.SampleRate;
        if (ReferenceEquals(playbackDocument, document) && !Waveform.IsDraggingPlaybackCursor)
            Waveform.SetPlaybackCursor(frame);

        if (playbackMeter is { } meter)
        {
            var ch = meter.WaveFormat.Channels;
            if (meterPeaksScratch is null || meterPeaksScratch.Length != ch) meterPeaksScratch = new float[ch];
            if (meterRmsScratch is null || meterRmsScratch.Length != ch) meterRmsScratch = new float[ch];
            var meterFrame = (blockPlayback is not null || multitrackMixer is not null)
                ? meter.AudibleFrame((int)(playbackDocument.SampleRate * hardwareLatency / 1000))
                : audibleOffset;
            var hasBucket = meter.TryGetLevelsAtFrame(meterFrame, meterPeaksScratch, meterRmsScratch, out var bucketClipped);
            if (player is IAudioPlayback hwMeter && hwMeter.TryGetOutputPeakLevels(meterPeaksScratch))
            {
                SetLevels(meterPeaksScratch, hasBucket ? meterRmsScratch : null, hasBucket ? bucketClipped : meter.Clipped);
            }
            else if (hasBucket)
                SetLevels(meterPeaksScratch, meterRmsScratch, bucketClipped);
            else
                SetLevels(meter.Peaks, meter.Rms, meter.Clipped);
        }
        else
        {
            SetLevels(Array.Empty<float>());
        }
        HintText.Content = UiLocalization.Format("Playback_PlayingAt", FormatTime(TimeSpan.FromSeconds(frame / (double)playbackDocument.SampleRate)))
            + (blockPlayback is { } buffered ? $" · Puffer {blockBufferBlocks} × 1024 · Unterläufe: {buffered.UnderrunCount}" : "");
    }

    private long CurrentAudibleFrame()
    {
        if (playbackDocument is null) return 0;
        var latency = player is IAudioPlayback hardware && hardware.AverageLatency.TotalMilliseconds > 0
            ? hardware.AverageLatency.TotalMilliseconds : OutputLatencyMs;
        var offset = playbackSeekBaseOffset + (long)(Math.Max(0, playbackClock.Elapsed.TotalSeconds - latency / 1000d) * playbackDocument.SampleRate);
        return blockPlayback is { } block ? block.AudibleFrame((int)(block.WaveFormat.SampleRate * latency / 1000))
            : multitrackMixer is { } mixer ? mixer.AudibleFrame((int)(mixer.WaveFormat.SampleRate * latency / 1000))
            : loopSelection && playbackFrameCount > 0 ? playbackStartFrame + offset % playbackFrameCount
            : Math.Min(playbackStartFrame + offset, playbackStartFrame + playbackFrameCount);
    }
}