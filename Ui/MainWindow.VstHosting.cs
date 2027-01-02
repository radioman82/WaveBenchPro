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
    private void ScanVst_Click(object sender, RoutedEventArgs e) => ScanVstEffects();

    private void ScanVstEffects()
    {
        if (isScanningVst) return;
        isScanningVst = true;
        HintText.Content = UiLocalization.GetResource("Ui_OpeningVST3ScanDialog");
        try
        {
            var dialog = new VstScanDialog(this, ScanTarget.Effects);
            var ok = dialog.ShowDialog() == true;
            if (dialog.CatalogChanged)
            {
                var updated = Vst3EffectCatalog.LoadCache();
                vstBrowserViewModel.Effects = updated;
                HintText.Content = UiLocalization.Format("MainWindow_Vst_EffectsAvailable", updated.Count);
            }
            if (!ok) return;
            if (dialog.Result is { Count: > 0 } plugins)
            {
                var effects = plugins.OfType<Vst3EffectDescriptor>().ToList();
                var merged = Vst3EffectCatalog.LoadCache();
                var chosen = vstBrowserViewModel.ApplyScannedEffects(
                    effects,
                    merged,
                    count => UiLocalization.Format("MainWindow_Vst_EffectsAvailable", count));
                ReplaceItemsSource(VstEffectsList, chosen);
            }
            else
            {
                HintText.Content = UiLocalization.GetResource("Ui_NoVST3EffectsFound");
            }
        }
        catch (Exception exception)
        {
            AppDialog.ShowError(this, UiLocalization.Format("MainWindowVst_VST3ScanFailed", exception.Message));
            HintText.Content = UiLocalization.GetResource("Ui_VST3ScanFailed");
        }
        finally { isScanningVst = false; RefreshBrowserFilter(); }
    }

    private void ScanVsti_Click(object sender, RoutedEventArgs e) => ScanVstInstruments();

    private void ScanVstInstruments()
    {
        if (isScanningVsti) return;
        isScanningVsti = true;
        HintText.Content = UiLocalization.GetResource("Ui_OpeningVST3InstrumentsScan");
        try
        {
            var dialog = new VstScanDialog(this, ScanTarget.Instruments);
            var ok = dialog.ShowDialog() == true;
            if (dialog.CatalogChanged)
            {
                var updated = Vst3InstrumentCatalog.LoadCache();
                vstBrowserViewModel.Instruments = updated;
                HintText.Content = UiLocalization.Format("MainWindow_Vst_InstrumentsAvailable", updated.Count);
            }
            if (!ok) return;
            if (dialog.Result is { Count: > 0 } plugins)
            {
                var instruments = plugins.OfType<Vst3InstrumentDescriptor>().ToList();
                var merged = Vst3InstrumentCatalog.LoadCache();
                var chosen = vstBrowserViewModel.ApplyScannedInstruments(
                    instruments,
                    merged,
                    count => UiLocalization.Format("MainWindow_Vst_InstrumentsAvailable", count));
                ReplaceItemsSource(VstInstrumentsList, chosen);
                InstrumentCategory.IsExpanded = true;
                SetBrowserVisible(true);
                if (chosen.Count > 0)
                    VstInstrumentsList.SelectedIndex = 0;
            }
            else
            {
                HintText.Content = UiLocalization.GetResource("Ui_NoVST3InstrumentsSelected");
            }
        }
        catch (Exception exception)
        {
            AppDialog.ShowError(this, UiLocalization.Format("MainWindowVst_VST3InstrumentsScanFailed", exception.Message));
            HintText.Content = UiLocalization.GetResource("Ui_VST3InstrumentsScanFailed");
        }
        finally { isScanningVsti = false; RefreshBrowserFilter(); }
    }

    private void OpenVsti_Click(object sender, RoutedEventArgs e)
    {
        if (VstInstrumentsList.SelectedItem is Vst3InstrumentDescriptor descriptor)
        {
            OpenVstInstrument(descriptor);
        }
        else
            AppDialog.ShowInfo(this, UiLocalization.GetResource("MainWindowVst_PleaseSelectInstrumentFrom"));
    }

    private void VstInstrumentsList_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (VstInstrumentsList.SelectedItem is not Vst3InstrumentDescriptor descriptor) return;
        if (MultitrackPanel.Visibility == Visibility.Visible) { _ = HandleInstrumentDropAsync(descriptor, null); return; }
        OpenVstInstrument(descriptor);
    }

    private void OpenVstInstrument(Vst3InstrumentDescriptor descriptor)
    {
        deferredTrackActivation.Cancel();
        if (isMidiTrackRecording || midiFinalizing) { HintText.Content = UiLocalization.GetResource("Ui_PleaseFinishLiveRecording"); return; }
        using var editorSession = TryBeginInstrumentEditor();
        if (editorSession is null) return;
        var sampleRate = document?.SampleRate ?? 44100;
        VstPluginDialog dialog;
        try
        {
            dialog = new VstPluginDialog(this, descriptor, sampleRate, multitrack.Bpm);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, BuildFullErrorText(UiLocalization.Format("VstHosting_Error_LoadInstrument", descriptor.Name), ex), "WaveBench Pro", MessageBoxButton.OK, MessageBoxImage.Error);
            HintText.Content = UiLocalization.GetResource("Ui_VST3InstrumentCouldNot_2");
            return;
        }

        if (dialog.LoadErrorText != null)
        {
            dialog.ShowDialog();
            HintText.Content = UiLocalization.GetResource("Ui_VST3InstrumentCouldNot");
            return;
        }

        ConnectInteractivePreview(dialog);
        dialog.LivePreviewRequested += (livePlugin, pattern, customText, bpm) =>
        {
            if (livePlugin is null) StopPreview();
            else StartLiveVstInstrumentPreview(livePlugin, pattern, customText, sampleRate, bpm, dialog.PluginSyncGate);
        };
        dialog.LiveSamplesPreviewRequested += (samples, sr) => StartLiveAudioBufferPreview(samples, sr);

        dialog.LiveVolumeChanged += vol =>
        {
            if (activeInstrumentPreviewProvider != null)
                activeInstrumentPreviewProvider.Volume = vol;
        };

        try
        {
            HintText.Content = UiLocalization.Format("MainWindow_Vst_InstrumentOpened", descriptor.DisplayName);
            if (dialog.ShowDialog() != true) return;
            StopPreview();
            if (dialog.RenderedAudio != null)
            {
                if (dialog.InsertIntoMultitrack)
                {
                    if (multitrack.Tracks.Count == 0 &&
                        dialog.SelectedPattern == InstrumentPattern.PluginTransport &&
                        dialog.CurrentBpm is >= 30 and <= 300 &&
                        Math.Abs(multitrack.Bpm - dialog.CurrentBpm) > 0.05)
                    {
                        var bpmInput = Math.Round(dialog.CurrentBpm).ToString("0", System.Globalization.CultureInfo.CurrentCulture);
                        if (tracksViewModel.TryApplyBpm(
                                multitrack,
                                bpmInput,
                                System.Globalization.CultureInfo.CurrentCulture,
                                StopPlayback,
                                out var formattedBpm,
                                UiLocalization.GetResource("Ui_PleaseEnterBPMAs"),
                                UiLocalization.GetResource("Ui_BPMMustBetween30"),
                                bpm => UiLocalization.Format("MainWindow_Grid_BpmSet", bpm)) == BpmApplyStatus.Applied)
                        {
                            BpmText.Text = formattedBpm;
                        }
                    }
                    var newTrack = multitrack.AddEmptyTrack();
                    newTrack.Name = $"{descriptor.Name} ({dialog.SelectedPatternName})";
                    newTrack.Instrument = descriptor;
                    newTrack.InstrumentState = dialog.ResultState;
                    newTrack.InstrumentPattern = dialog.SelectedPattern;
                    newTrack.InstrumentCustomNotes = dialog.SelectedCustomNotes;
                    newTrack.InstrumentBpm = dialog.CurrentBpm;
                    multitrack.PutClipOnBeat(newTrack, dialog.RenderedAudio, 0);
                    RefreshMultitrack();
                    multitrackDirty = true;
                    MultitrackView_Click(this, new RoutedEventArgs());
                    Sequencer.ZoomToFit();
                    HintText.Content = UiLocalization.Format("MainWindow_Vst_InstrumentAddedAsTrack", descriptor.DisplayName);
                    try { PlayMultitrack_Click(this, new RoutedEventArgs()); } catch (Exception ex) { AppDialog.TraceCatch(ex, "MainWindow.VstHosting.PlayMultitrack"); }
                }
                else
                {
                    openDocuments.Add(dialog.RenderedAudio);
                    ActivateDocument(dialog.RenderedAudio);
                    EditView_Click(this, new RoutedEventArgs());
                    HintText.Content = UiLocalization.Format("MainWindow_Vst_InstrumentRenderedToEdit", descriptor.DisplayName);
                    try { StartPlayback(0, dialog.RenderedAudio.FrameCount, dialog.RenderedAudio); } catch (Exception ex) { AppDialog.TraceCatch(ex, "MainWindow.VstHosting.StartPlayback"); }
                }
            }
            else
            {
                HintText.Content = UiLocalization.Format("MainWindow_Vst_InstrumentConfigured", descriptor.DisplayName);
            }
        }
        catch (Exception exception)
        {
            AppDialog.ShowError(this, BuildFullErrorText(UiLocalization.GetResource("VstHosting_Error_OpenInstrumentGeneric"), exception));
        }
        finally
        {
            StopPreview();
        }
    }

    private void OpenOrEditTrackInstrument(MultitrackTrack track, Vst3InstrumentDescriptor? overrideDescriptor = null)
    {
        deferredTrackActivation.Cancel();
        if (isMidiTrackRecording || midiFinalizing) { HintText.Content = UiLocalization.GetResource("Ui_PleaseFinishLiveRecording"); return; }
        var descriptor = overrideDescriptor ?? track.Instrument;
        if (descriptor is null)
        {
            // Versuche anhand des Spur- oder Dateinamens ein bereits geladenes Instrument zu ermitteln
            descriptor = vstInstruments.FirstOrDefault(i =>
                track.Name.Contains(i.Name, StringComparison.OrdinalIgnoreCase) ||
                (track.Source?.DisplayName?.Contains(i.Name, StringComparison.OrdinalIgnoreCase) ?? false) ||
                track.Clips.Any(c => c.Source.DisplayName.Contains(i.Name, StringComparison.OrdinalIgnoreCase)));
        }

        if (descriptor is null)
        {
            if (vstInstruments.Count == 0)
            {
                AppDialog.ShowInfo(this, UiLocalization.GetResource("MainWindowVst_NoVST3InstrumentsAvailable"));
                return;
            }
            if (VstInstrumentsList.SelectedItem is Vst3InstrumentDescriptor selected)
            {
                descriptor = selected;
            }
            else
            {
                AppDialog.ShowInfo(this,
                    UiLocalization.Format("MainWindowVst_TrackHasNoVST3", track.Name));
                return;
            }
        }

        using var editorSession = TryBeginInstrumentEditor();
        if (editorSession is null) return;
        var sampleRate = track.ProjectSampleRate > 0 ? track.ProjectSampleRate : (document?.SampleRate ?? 44100);
        VstPluginDialog dialog;
        try
        {
            dialog = new VstPluginDialog(this, descriptor, sampleRate, multitrack.Bpm,
                existingState: track.InstrumentState,
                initialPattern: track.InstrumentPattern,
                initialCustomNotes: track.InstrumentCustomNotes,
                initialBpm: track.InstrumentBpm ?? multitrack.Bpm,
                isEditingTrack: true,
                preferredMidiDevice: SelectedLiveMidiInput);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, BuildFullErrorText(UiLocalization.Format("VstHosting_Error_OpenInstrumentNamed", descriptor.Name), ex), "WaveBench Pro", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        if (dialog.LoadErrorText != null)
        {
            dialog.ShowDialog();
            return;
        }

        ConnectInteractivePreview(dialog);
        dialog.LivePreviewRequested += (livePlugin, pattern, customText, bpm) =>
        {
            if (livePlugin is null) StopPreview();
            else StartLiveVstInstrumentPreview(livePlugin, pattern, customText, sampleRate, bpm, dialog.PluginSyncGate);
        };
        dialog.LiveSamplesPreviewRequested += (samples, sr) => StartLiveAudioBufferPreview(samples, sr);

        dialog.LiveVolumeChanged += vol =>
        {
            if (activeInstrumentPreviewProvider != null)
                activeInstrumentPreviewProvider.Volume = vol;
        };

        try
        {
            HintText.Content = UiLocalization.Format("MainWindow_Vst_InstrumentOpenedForTrack", descriptor.DisplayName, track.Name);
            if (dialog.ShowDialog() != true)
            {
                if (dialog.ResultState is { Length: > 0 } chosenState)
                {
                    var stateChanged = track.InstrumentState is null || !track.InstrumentState.AsSpan().SequenceEqual(chosenState);
                    track.Instrument = descriptor;
                    track.MissingInstrument = null;
                    track.InstrumentState = chosenState;
                    multitrackDirty = true;
                    RefreshMultitrack();
                    if (track.HasMidiNotes && stateChanged)
                        Dispatcher.BeginInvoke(new Action(() => UiAsyncRunner.FireAndForget(() => ReRenderMidiTrackWithVstAsync(track), nameof(OpenOrEditTrackInstrument), this)));
                }
                return;
            }
            StopPreview();
            if (dialog.RenderedAudio != null)
            {
                if (dialog.UpdateExistingTrack && track.Clips.Count > 0)
                {
                    var choice = AppDialog.ConfirmYesNoCancel(this,
                        UiLocalization.GetResource("MainWindowVst_ApplyNewInstrumentRender"),
                        UiLocalization.GetResource("MainWindowVst_ReRenderInstrumentProtect"));
                    if (choice == MessageBoxResult.Cancel) return;
                    track = InstrumentAudioVersions.Apply(multitrack, track, dialog.RenderedAudio, choice == MessageBoxResult.Yes);
                    selectedTrack = track;
                }
                else if (!dialog.UpdateExistingTrack && track.Clips.Count > 0)
                {
                    if (!dialog.InsertIntoMultitrack) return;
                    track = multitrack.AddEmptyTrack();
                    track.Name = $"{descriptor.Name} ({dialog.SelectedPatternName})";
                }
                track.Instrument = descriptor;
                track.MissingInstrument = null;
                track.InstrumentState = dialog.ResultState;
                track.InstrumentPattern = dialog.SelectedPattern;
                track.InstrumentCustomNotes = dialog.SelectedCustomNotes;
                track.InstrumentBpm = dialog.CurrentBpm;
                if (string.IsNullOrWhiteSpace(track.Name) || track.Name.StartsWith("Spur ", StringComparison.OrdinalIgnoreCase))
                    track.Name = $"{descriptor.Name} ({dialog.SelectedPatternName})";

                if (dialog.UpdateExistingTrack || track.Clips.Count == 0)
                {
                    if (track.Clips.Count == 0) track.ReplaceClip(dialog.RenderedAudio, 0);
                    RefreshMultitrack();
                    selectedTrack = track;
                    Sequencer.SelectTrack(track);
                    multitrackDirty = true;
                    HintText.Content = UiLocalization.Format("MainWindow_Track_Updated", track.Name);
                }
            }
        }
        catch (Exception exception)
        {
            AppDialog.ShowError(this, BuildFullErrorText(UiLocalization.GetResource("MainWindow_Vst_EditFailed"), exception));
        }
        finally
        {
            StopPreview();
            selectedTrack = track;
            SelectLiveMidiInput(dialog.SelectedMidiInput);
        }
    }

    private readonly InstrumentEditorLifetime instrumentEditorLifetime = new();
    private IDisposable? TryBeginInstrumentEditor()
    {
        if (instrumentEditorLifetime.IsOpen) return null;
        try
        {
            return instrumentEditorLifetime.Open(() =>
            {
                deferredTrackActivation.Cancel();
                // Stop/join audio before native state capture, disposal and construction
                // of the dialog instance. ConnectInteractivePreview was too late.
                if (isPlaying || preparingMultitrack) StopPlayback();
                else StopPreview();
                if (liveTrackPreview is { } preview && liveTrackTarget is { } target)
                {
                    // Striktes B (Increment 3): State-Capture über den Plugin-Thread unter dem
                    // SyncGate statt nur über das preview-eigene renderGate.
                    var state = liveTrackAccess is not null && liveTrackPlugin is not null
                        ? liveTrackAccess.Post(() => liveTrackPlugin.SaveState()).GetAwaiter().GetResult()
                        : preview.WithRenderGate(() => liveTrackMultiOut?.SaveState());
                    if (state is { Length: > 0 } && (target.InstrumentState is null || !state.AsSpan().SequenceEqual(target.InstrumentState)))
                    {
                        target.InstrumentState = state;
                        multitrackDirty = true;
                    }
                }
                DisposeLiveTrackInstrument();
            }, () =>
            {
                if (MultitrackPanel.Visibility == Visibility.Visible && !isPlaying && !preparingMultitrack)
                    ArmLiveTrackInstrument();
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, BuildFullErrorText(UiLocalization.GetResource("VstHosting_Error_ReleaseLiveInstance"), ex),
                "WaveBench Pro", MessageBoxButton.OK, MessageBoxImage.Error);
            return null;
        }
    }

    private readonly DeferredTrackActivation deferredTrackActivation = new();
    private Vst3Plugin? liveTrackPlugin;
    private VstPluginAccess? liveTrackAccess;
    private Vst3MultiOutRenderer.MultiOutSession? liveTrackMultiOut;
    private InteractiveVstPreview? liveTrackPreview;
    private MultitrackTrack? liveTrackTarget;
    private bool isMidiTrackRecording;
    private long midiRecordStartFrame;
    private MultitrackTrack? midiRecordTrack;
    private LiveInstrumentTake? midiAudioTake;
    private bool midiFinalizing;
    private bool suppressLiveMidiCombo;

}