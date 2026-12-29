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
    private void PlayMultitrack_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(() => PlayMultitrackAsync(sender, e), nameof(PlayMultitrack_Click), this);

    private async Task PlayMultitrackAsync(object sender, RoutedEventArgs e)
    {
        if (preparingMultitrack) return;
        if (isPlaying) return;
        if (useExperimentalBlockPlayback && liveTrackPreview is null) { await PlayBlockMultitrackAsync(); return; }
        try
        {
            preparingMultitrack = true;
            var workspace = Content as UIElement;
            if (workspace is not null) workspace.IsEnabled = false;
            Sequencer.IsEnabled = false;
            FileList.IsEnabled = false;
            BpmText.IsEnabled = false;
            var version = playbackViewModel.NextPreparationVersion();
            HintText.Content = UiLocalization.GetResource("Ui_PreparingMultitrackPlayback");
            var activeOverlay = liveTrackPreview;
            var extendForRecording = isMidiTrackRecording;
            var provider = await Task.Run(() => new MultitrackWaveProvider(multitrack, liveOverlay: activeOverlay, extendForRecording: extendForRecording));
            if (version != playbackPreparationVersion) return;
            if (provider.FrameCount == 0 && !extendForRecording)
            { Sequencer.PositionSeconds = 0; multitrack.CursorPosition = 0; HintText.Content = UiLocalization.GetResource("Ui_NoAudioClipsPlay"); return; }
            StopPreview();
            var range = Sequencer.GetPlaybackRange();
            var cursorFrame = (long)Math.Max(0, Math.Round(Sequencer.PositionSeconds * multitrack.SampleRate));
            var resumeAtCursor = resumeMultitrackPosition; resumeMultitrackPosition = false;
            var start = isMidiTrackRecording ? midiRecordStartFrame
                : provider.FrameCount == 0 ? 0 : (resumeAtCursor ? cursorFrame : range?.Start ?? (cursorFrame < provider.FrameCount ? cursorFrame : 0));
            if (range.HasValue && start >= provider.FrameCount && !isMidiTrackRecording) throw new InvalidOperationException("Die Auswahl liegt hinter dem letzten Sample. Bitte einen Bereich mit Audio markieren.");
            var count = Math.Max(0, Math.Min(range.HasValue && resumeAtCursor ? range.Value.Start + range.Value.Count - start : range?.Count ?? (provider.FrameCount - start), provider.FrameCount - start));
            if (isMidiTrackRecording)
                provider.ConfigurePlayback(start, Math.Max(1, provider.FrameCount - start), loop: false);
            else if (provider.FrameCount > 0)
            {
                if (range.HasValue)
                {
                    provider.ConfigurePlayback(range.Value.Start, Math.Min(range.Value.Count, provider.FrameCount - range.Value.Start), loopPlaybackEnabled);
                    if (start > range.Value.Start) provider.Seek(start);
                }
                else
                {
                    provider.ConfigurePlayback(0, provider.FrameCount, loopPlaybackEnabled);
                    if (start > 0) provider.Seek(start);
                }
            }
            multitrackMixer = provider;
            provider.MetronomeEnabled = MetronomeButton?.IsChecked == true;
            multitrackPlaybackDocument = AudioDocument.FromSamples(new float[2], 2, multitrack.SampleRate);
            loopSelection = false; // Multitrack mixer wraps internally and accepts live range updates.
            if (isMidiTrackRecording && activeOverlay is not null && midiRecordTrack is not null)
            {
                midiAudioTake = new LiveInstrumentTake(multitrack.SampleRate);
                activeOverlay.StartAudioRecording(midiAudioTake);
                Sequencer.BeginRecordingPreview(midiRecordTrack.Id, midiRecordStartFrame, midiAudioTake);
            }
            StartPlayback(start, count, multitrackPlaybackDocument, provider);
            var status = UiLocalization.GetResource(loopPlaybackEnabled ? "Ui_MultitrackLoopPlaying" : "Ui_PlayingMultitrackProject");
            HintText.Content = provider.PreparationWarnings.Count == 0
                ? status
                : $"{status} Hinweis: {string.Join(" | ", provider.PreparationWarnings)}";
        }
        catch (NotSupportedException) when (liveTrackPreview is null)
        {
            preparingMultitrack = false;
            Sequencer.IsEnabled = !isMidiTrackRecording && !midiFinalizing; FileList.IsEnabled = !isMidiTrackRecording && !midiFinalizing; BpmText.IsEnabled = !isMidiTrackRecording && !midiFinalizing;
            if (Content is UIElement ws) ws.IsEnabled = true;
            await PlayBlockMultitrackAsync();
            return;
        }
        catch (Exception exception)
        {
            StopPlayback();
            if (isMidiTrackRecording) await FinishMidiTrackRecordingAsync();
            AppDialog.ShowError(this, UiLocalization.Format("MainWindow_MultitrackPlaybackCouldNot", exception.Message), UiLocalization.GetResource("MainWindow_Playback"));
        }
        finally
        {
            preparingMultitrack = false;
            Sequencer.IsEnabled = !isMidiTrackRecording && !midiFinalizing; FileList.IsEnabled = !isMidiTrackRecording && !midiFinalizing; BpmText.IsEnabled = !isMidiTrackRecording && !midiFinalizing;
            if (Content is UIElement workspace) workspace.IsEnabled = true;
        }
    }

    private void RestartBlockPlayback() =>
        UiAsyncRunner.FireAndForget(RestartBlockPlaybackAsync, nameof(RestartBlockPlayback), this);

    private async Task RestartBlockPlaybackAsync()
    {
        if (blockPlayback is null || preparingMultitrack) return;
        var cursor = (long)(Sequencer.PositionSeconds * multitrack.SampleRate);
        StopPlayback();
        await PlayBlockMultitrackAsync(cursor);
    }
    private void BlockPlaybackFailed(PreparedMultitrackPlayback source, Exception exception)
    {
        if (!ReferenceEquals(blockPlayback, source)) return;
        StopPlayback();
        HintText.Content = UiLocalization.Format("MainWindow_Render_ErrorWithFallback", exception.GetBaseException().Message);
    }
    private async Task PlayBlockMultitrackAsync(long? cursor = null)
    {
        if (preparingMultitrack) return;
        var resumeFromPause = resumeMultitrackPosition; resumeMultitrackPosition = false;
        preparingMultitrack = true;
        var version = ++playbackPreparationVersion;
        using var cancellation = new CancellationTokenSource();
        blockPreparationCancellation = cancellation;
        PreparedMultitrackSession? session = null;
        PreparedMultitrackPlayback? prepared = null;
        var cancel = new Button { Content = UiLocalization.GetResource("Common_Cancel"), Margin = new Thickness(12), MinWidth = 100 };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = UiLocalization.GetResource("MainWindow_PreparePlayback_Text"), Margin = new Thickness(12) });
        panel.Children.Add(cancel);
        var progress = new Window
        {
            Owner = this,
            Title = UiLocalization.GetResource("MainWindow_PreparePlayback_Title"),
            Content = panel,
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var finished = false;
        Exception? preparationError = null;
        cancel.Click += (_, _) => { cancellation.Cancel(); cancel.IsEnabled = false; };
        progress.Closing += (_, args) => { if (!finished) { args.Cancel = true; cancellation.Cancel(); cancel.IsEnabled = false; } };
        try
        {
            if (!await blockStopPending && retiringBlock is { } previous &&
                !await previous.StopAsync(TimeSpan.FromSeconds(2)))
                throw new TimeoutException("Die vorherige Wiedergabe ist noch nicht beendet. Bitte den blockierten Geräte- oder Dateizugriff prüfen.");
            retiringBlock = null;
            if (await Task.WhenAny(unpublishedPreparationCleanup, Task.Delay(TimeSpan.FromSeconds(2))) != unpublishedPreparationCleanup)
                throw new TimeoutException("Die vorherige Audiovorbereitung hält noch Ressourcen.");
            await unpublishedPreparationCleanup;
            var snapshot = multitrack.Snapshot();
            var controls = multitrack.Tracks.ToArray();
            if (Content is UIElement workspace) workspace.IsEnabled = false;
            progress.Show();
            session = await Task.Run(() => new PreparedMultitrackSession(snapshot, controls, cancellation.Token));
            cancellation.Token.ThrowIfCancellationRequested();
            if (version != playbackPreparationVersion) return;
            prepared = new PreparedMultitrackPlayback(session, bufferBlocks: blockBufferBlocks);
            session = null;
            var range = Sequencer.GetPlaybackRange();
            var start = !resumeFromPause && range.HasValue ? range.Value.Start : Math.Clamp(cursor ?? (long)(Sequencer.PositionSeconds * multitrack.SampleRate), 0, prepared.FrameCount - 1);
            var count = Math.Min(range?.Count ?? prepared.FrameCount - start, prepared.FrameCount - start);
            var configuring = range.HasValue
                ? prepared.ConfigurePlaybackAsync(range.Value.Start, Math.Min(range.Value.Count, prepared.FrameCount - range.Value.Start), loopPlaybackEnabled, start, cancellation.Token)
                : prepared.ConfigurePlaybackAsync(0, prepared.FrameCount, loopPlaybackEnabled, start, cancellation.Token);
            try { await configuring.WaitAsync(cancellation.Token); }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
                // The transport still owns an opening/blocked reader. Retire it
                // below, without making the Cancel button wait for native I/O.
                _ = ObservePlaybackCleanupAsync(configuring);
                throw;
            }
            cancellation.Token.ThrowIfCancellationRequested();
            if (version != playbackPreparationVersion) return;
            blockPlayback = prepared;
            multitrackPlaybackDocument = AudioDocument.FromSamples(new float[2], 2, multitrack.SampleRate);
            loopSelection = false;
            StartPlayback(start, count, multitrackPlaybackDocument, prepared);
            prepared = null;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { HintText.Content = UiLocalization.GetResource("Ui_AudioPreparationCancelled"); }
        catch (Exception exception)
        {
            preparationError = exception;
            try { StopPlayback(); } catch (Exception cleanup) { exception.Data["PlaybackStopError"] = cleanup; }
        }
        finally
        {
            preparationError = PlaybackPreparationCleanup.Run(preparationError,
                () => RetireUnpublishedPlayback(prepared, session),
                () =>
                {
                    if (ReferenceEquals(blockPreparationCancellation, cancellation)) blockPreparationCancellation = null;
                    preparingMultitrack = false;
                },
                () => { if (Content is UIElement workspace) workspace.IsEnabled = true; },
                () => { finished = true; progress.Close(); });
            if (preparationError is not null)
                MessageBox.Show(this, UiLocalization.Format("MainWindow_Dialog_ExperimentalPlaybackFailed", preparationError.Message, preparationError.Data["PlaybackCleanupError"]),
                    "WaveBench Pro", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void RetireUnpublishedPlayback(PreparedMultitrackPlayback? prepared, PreparedMultitrackSession? session)
    {
        if (prepared is not null)
        {
            prepared.Dispose();
            retiringBlock = prepared;
            blockStopPending = prepared.StopAsync(TimeSpan.FromSeconds(2));
            _ = ObservePlaybackCleanupAsync(blockStopPending);
        }
        if (session is not null)
        {
            unpublishedPreparationCleanup = Task.Run(async () =>
            {
                session.Dispose();
                await session.Completion.ConfigureAwait(false);
            });
            _ = ObservePlaybackCleanupAsync(unpublishedPreparationCleanup);
        }
    }
    private async Task ObservePlaybackCleanupAsync(Task completion)
    {
        try { await completion; }
        catch (OperationCanceledException) { }
        catch (Exception error) { HintText.Content = UiLocalization.Format("MainWindow_AudioRelease_Error", error.GetBaseException().Message); }
    }

    private void UpdateMultitrackPlaybackRange() =>
        UiAsyncRunner.FireAndForget(UpdateMultitrackPlaybackRangeAsync, nameof(UpdateMultitrackPlaybackRange), this);

    private async Task UpdateMultitrackPlaybackRangeAsync()
    {
        if (blockPlayback is { } active)
        {
            var selected = Sequencer.GetPlaybackRange();
            var selectedStart = selected?.Start ?? 0;
            var selectedCount = Math.Min(selected?.Count ?? active.FrameCount, active.FrameCount - selectedStart);
            try { await active.ConfigurePlaybackAsync(selectedStart, selectedCount, loopPlaybackEnabled); }
            catch (Exception exception) { BlockPlaybackFailed(active, exception); }
            return;
        }
        if (multitrackMixer is not { } mixer) return;
        var range = Sequencer.GetPlaybackRange();
        var start = range?.Start ?? 0;
        var count = range?.Count ?? mixer.FrameCount;
        mixer.ConfigurePlayback(start, count, loopPlaybackEnabled);
    }

}