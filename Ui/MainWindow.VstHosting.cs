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

namespace WellenEditor;

public partial class MainWindow
{
    private void ScanVst_Click(object sender, RoutedEventArgs e) => ScanVstEffects();

    private void ScanVstEffects()
    {
        if (isScanningVst) return;
        isScanningVst = true;
        HintText.Content = "VST3-Scan-Dialog wird geöffnet …";
        try
        {
            var dialog = new VstScanDialog(this, ScanTarget.Effects);
            if (dialog.ShowDialog() != true) { isScanningVst = false; return; }
            if (dialog.Result is { Count: > 0 } plugins)
            {
                var effects = plugins.OfType<Vst3EffectDescriptor>().ToList();
                vstEffects = effects;
                ReplaceItemsSource(VstEffectsList, effects);
                // Übernommene Plugins in die Liste aufnehmen (Cache wurde bereits im Dialog aktualisiert).
                var merged = Vst3EffectCatalog.LoadCache();
                if (merged.Count > effects.Count)
                {
                    vstEffects = merged;
                    ReplaceItemsSource(VstEffectsList, merged);
                }
                HintText.Content = $"{vstEffects.Count} VST3-Effekte verfügbar. Doppelklick auf ein Plugin wendet es auf die geöffnete Audiodatei an.";
            }
            else
            {
                HintText.Content = "Keine VST3-Effekte gefunden.";
            }
        }
        catch (Exception exception)
        {
            AppDialog.ShowError(this, UiLocalization.T($"Der VST3-Scan ist fehlgeschlagen.\n\n{exception.Message}", $"VST3 scan failed.\n\n{exception.Message}"));
            HintText.Content = "VST3-Scan fehlgeschlagen.";
        }
        finally { isScanningVst = false; RefreshBrowserFilter(); }
    }

    private void ScanVsti_Click(object sender, RoutedEventArgs e) => ScanVstInstruments();

    private void ScanVstInstruments()
    {
        if (isScanningVsti) return;
        isScanningVsti = true;
        HintText.Content = "VST3-Instrumente Scan-Dialog wird geöffnet …";
        try
        {
            var dialog = new VstScanDialog(this, ScanTarget.Instruments);
            if (dialog.ShowDialog() != true) { isScanningVsti = false; return; }
            if (dialog.Result is { Count: > 0 } plugins)
            {
                var instruments = plugins.OfType<Vst3InstrumentDescriptor>().ToList();
                vstInstruments = instruments;
                ReplaceItemsSource(VstInstrumentsList, instruments);
                var merged = Vst3InstrumentCatalog.LoadCache();
                if (merged.Count > 0)
                {
                    vstInstruments = merged;
                    ReplaceItemsSource(VstInstrumentsList, merged);
                }
                InstrumentCategory.IsExpanded = true;
                SetBrowserVisible(true);
                if (vstInstruments.Count > 0)
                    VstInstrumentsList.SelectedIndex = 0;
                HintText.Content = $"{vstInstruments.Count} VST3-Instrumente verfügbar. Doppelklick oder 'Öffnen' startet das Plugin.";
            }
            else
            {
                HintText.Content = "Keine VST3-Instrumente ausgewählt.";
            }
        }
        catch (Exception exception)
        {
            AppDialog.ShowError(this, UiLocalization.T($"Der VST3-Instrumenten-Scan ist fehlgeschlagen.\n\n{exception.Message}", $"VST3 instruments scan failed.\n\n{exception.Message}"));
            HintText.Content = "VST3-Instrumenten-Scan fehlgeschlagen.";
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
            AppDialog.ShowInfo(this, UiLocalization.T("Bitte zuerst ein Instrument aus der Liste auswählen.", "Please select an instrument from the list first."));
    }

    private void RemoveVsti_Click(object sender, RoutedEventArgs e)
    {
        if (VstInstrumentsList.SelectedItem is not Vst3InstrumentDescriptor descriptor)
        {
            AppDialog.ShowInfo(this, UiLocalization.T("Bitte zuerst ein Instrument aus der Liste auswählen.", "Please select an instrument from the list first."));
            return;
        }
        var removedIndex = VstInstrumentsList.SelectedIndex;
        var updated = vstInstruments.Where(item => !ReferenceEquals(item, descriptor)).ToList();
        vstInstruments = updated;
        Vst3InstrumentCatalog.SaveCache(updated);
        if (updated.Count > 0)
        {
            ReplaceItemsSource(VstInstrumentsList, updated);
            VstInstrumentsList.SelectedIndex = Math.Clamp(removedIndex, 0, updated.Count - 1);
        }
        else
        {
            ReplaceItemsSource(VstInstrumentsList, new[] { new ListBoxItem { Content = "Noch nicht gescannt", Foreground = (Brush)FindResource("Muted") } });
        }
        HintText.Content = $"'{descriptor.DisplayName}' aus der Instrumentenliste entfernt.";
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
        if (isMidiTrackRecording || midiFinalizing) { HintText.Content = "Bitte die Liveaufnahme zuerst abschließen."; return; }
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
            MessageBox.Show(this, BuildFullErrorText($"Das VST3-Instrument '{descriptor.Name}' konnte nicht geladen werden.", ex), "WaveBench Pro", MessageBoxButton.OK, MessageBoxImage.Error);
            HintText.Content = "VST3-Instrument konnte nicht geladen werden.";
            return;
        }

        if (dialog.LoadErrorText != null)
        {
            dialog.ShowDialog();
            HintText.Content = "VST3-Instrument konnte nicht geladen werden (Details siehe Dialog).";
            return;
        }

        ConnectInteractivePreview(dialog);
        dialog.LivePreviewRequested += (livePlugin, pattern, customText, bpm) =>
        {
            if (livePlugin is null) StopPreview();
            else StartLiveVstInstrumentPreview(livePlugin, pattern, customText, sampleRate, bpm);
        };
        dialog.LiveSamplesPreviewRequested += (samples, sr) => StartLiveAudioBufferPreview(samples, sr);

        dialog.LiveVolumeChanged += vol =>
        {
            if (activeInstrumentPreviewProvider != null)
                activeInstrumentPreviewProvider.Volume = vol;
        };

        try
        {
            HintText.Content = $"VST3-Instrument '{descriptor.DisplayName}' geöffnet.";
            if (dialog.ShowDialog() != true) return;
            StopPreview();
            if (dialog.RenderedAudio != null)
            {
                if (dialog.InsertIntoMultitrack)
                {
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
                    HintText.Content = $"'{descriptor.DisplayName}' als neue Spur in Multitrack View eingefügt.";
                    try { PlayMultitrack_Click(this, new RoutedEventArgs()); } catch { }
                }
                else
                {
                    openDocuments.Add(dialog.RenderedAudio);
                    ActivateDocument(dialog.RenderedAudio);
                    EditView_Click(this, new RoutedEventArgs());
                    HintText.Content = $"VST3-Instrument '{descriptor.DisplayName}' als Audiodatei gerendert und in Edit View geöffnet.";
                    try { StartPlayback(0, dialog.RenderedAudio.FrameCount, dialog.RenderedAudio); } catch { }
                }
            }
            else
            {
                HintText.Content = $"VST3-Instrument '{descriptor.DisplayName}' konfiguriert.";
            }
        }
        catch (Exception exception)
        {
            AppDialog.ShowError(this, BuildFullErrorText("Fehler beim Öffnen des VST3-Instruments.", exception));
        }
        finally
        {
            StopPreview();
        }
    }

    private void OpenOrEditTrackInstrument(MultitrackTrack track, Vst3InstrumentDescriptor? overrideDescriptor = null)
    {
        deferredTrackActivation.Cancel();
        if (isMidiTrackRecording || midiFinalizing) { HintText.Content = "Bitte die Liveaufnahme zuerst abschließen."; return; }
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
                AppDialog.ShowInfo(this, UiLocalization.T("Keine VST3-Instrumente verfügbar. Bitte zuerst über 'VSTi scannen' nach Instrumenten suchen.", "No VST3 instruments available. Please scan for instruments first."));
                return;
            }
            if (VstInstrumentsList.SelectedItem is Vst3InstrumentDescriptor selected)
            {
                descriptor = selected;
            }
            else
            {
                AppDialog.ShowInfo(this,
                    UiLocalization.T(
                        $"Der Spur „{track.Name}“ ist kein VST3-Instrument zugeordnet (oder das gespeicherte Instrument ist nicht mehr im VSTi-Katalog).\n\nBitte wähle links im Tab „Instrumente“ das gewünschte VSTi aus und ziehe es auf die Spur oder klicke erneut auf „VSTi“.",
                        $"Track \"{track.Name}\" has no VST3 instrument assigned (or the saved instrument is no longer in the VSTi catalog).\n\nPlease select a VSTi in the Instruments list and drag it onto the track or click the instrument button again."));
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
            MessageBox.Show(this, BuildFullErrorText($"Das VST3-Instrument '{descriptor.Name}' konnte nicht geöffnet werden.", ex), "WaveBench Pro", MessageBoxButton.OK, MessageBoxImage.Error);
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
            else StartLiveVstInstrumentPreview(livePlugin, pattern, customText, sampleRate, bpm);
        };
        dialog.LiveSamplesPreviewRequested += (samples, sr) => StartLiveAudioBufferPreview(samples, sr);

        dialog.LiveVolumeChanged += vol =>
        {
            if (activeInstrumentPreviewProvider != null)
                activeInstrumentPreviewProvider.Volume = vol;
        };

        try
        {
            HintText.Content = $"VST3-Instrument '{descriptor.DisplayName}' für Spur '{track.Name}' geöffnet.";
            if (dialog.ShowDialog() != true)
            {
                if (dialog.ResultState is { Length: > 0 } chosenState)
                {
                    track.Instrument = descriptor;
                    track.MissingInstrument = null;
                    track.InstrumentState = chosenState;
                    multitrackDirty = true;
                    RefreshMultitrack();
                }
                return;
            }
            StopPreview();
            if (dialog.RenderedAudio != null)
            {
                if (dialog.UpdateExistingTrack && track.Clips.Count > 0)
                {
                    var choice = AppDialog.ConfirmYesNoCancel(this,
                        UiLocalization.T(
                            "Neue Instrumentenfassung übernehmen?\n\nJa: Neue Spurversion anlegen; bisherige Spur mit allen Schnitten stumm behalten.\nNein: Bisherige Audiobearbeitung ausdrücklich verwerfen und durch eine neue Fassung ersetzen.\nAbbrechen: Bisherige Fassung unverändert lassen.",
                            "Apply new instrument render?\n\nYes: Create a new track version; keep the previous track with all edits muted.\nNo: Discard previous audio edits and replace with the new render.\nCancel: Keep the previous version unchanged."),
                        UiLocalization.T("Instrument neu rendern – Audiobearbeitung schützen", "Re-render Instrument – Protect Audio Edits"));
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
                    HintText.Content = $"Spur '{track.Name}' erfolgreich aktualisiert.";
                }
            }
        }
        catch (Exception exception)
        {
            AppDialog.ShowError(this, BuildFullErrorText("Fehler beim Bearbeiten des VST3-Instruments.", exception));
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
                    var state = preview.WithRenderGate(() => liveTrackPlugin?.SaveState() ?? liveTrackMultiOut?.SaveState());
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
            MessageBox.Show(this, BuildFullErrorText("Die Live-Instanz konnte vor dem Öffnen des Instruments nicht sicher freigegeben werden.", ex),
                "WaveBench Pro", MessageBoxButton.OK, MessageBoxImage.Error);
            return null;
        }
    }

    private readonly DeferredTrackActivation deferredTrackActivation = new();
    private Vst3Plugin? liveTrackPlugin;
    private Vst3MultiOutRenderer.MultiOutSession? liveTrackMultiOut;
    private InteractiveVstPreview? liveTrackPreview;
    private MultitrackTrack? liveTrackTarget;
    private bool isMidiTrackRecording;
    private long midiRecordStartFrame;
    private MultitrackTrack? midiRecordTrack;
    private LiveInstrumentTake? midiAudioTake;
    private bool midiFinalizing;
    private bool suppressLiveMidiCombo;

    private void RefreshLiveMidiDevices()
    {
        if (LiveMidiCombo is null) return;
        suppressLiveMidiCombo = true;
        try
        {
            LiveMidiCombo.Items.Clear();
            for (var i = 0; i < NAudio.Midi.MidiIn.NumberOfDevices; i++)
                LiveMidiCombo.Items.Add(new ComboBoxItem { Content = NAudio.Midi.MidiIn.DeviceInfo(i).ProductName, Tag = i });
            LiveMidiCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.T("MIDI Aus", "MIDI Off") });
            // Merely opening/editing a project must not open the first MIDI input
            // and start an arbitrary selected plugin without an operator choice.
            LiveMidiCombo.SelectedIndex = LiveMidiCombo.Items.Count - 1;
        }
        catch (Exception ex) { AppDialog.TraceCatch(ex, "ArmLiveTrackInstrument"); }
        finally { suppressLiveMidiCombo = false; }
    }

    private void LiveMidiCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (suppressLiveMidiCombo) return;
        var device = (LiveMidiCombo.SelectedItem as ComboBoxItem)?.Tag as int?;
        if (liveTrackPreview is not null)
        {
            try { liveTrackPreview.SetInput(device); } catch (Exception ex) { AppDialog.TraceCatch(ex, "LiveTrack.SetInput"); }
            if (!device.HasValue) DisposeLiveTrackInstrument();
            else if (!isPlaying && !preparingMultitrack) StartStandaloneLiveTrackPreview();
        }
        else if (!isPlaying && !preparingMultitrack)
        {
            ArmLiveTrackInstrument();
        }
    }

    private void StartStandaloneLiveTrackPreview()
    {
        if (liveTrackPreview is null || isPlaying || previewPlayer is not null) return;
        try
        {
            previewPlayer = CreatePlayer(maxBufferMilliseconds: 10, preferEventSync: true);
            previewPlayer.Init((IWaveProvider)liveTrackPreview);
            previewPlayer.Play();
        }
        catch { StopPreview(); }
    }

    private void DisposeLiveTrackInstrument()
    {
        deferredTrackActivation.Cancel();
        if (isMidiTrackRecording || midiFinalizing) return;
        isMidiTrackRecording = false;
        Sequencer.SetRecordingTrack(null);
        midiRecordTrack = null;
        multitrackMixer?.SetLiveOverlay(null);
        if (previewPlayer is not null && liveTrackPreview is not null)
            StopPreview();
        try { liveTrackPreview?.Dispose(); } catch (Exception ex) { AppDialog.TraceCatch(ex, "DisposeLiveTrack.Preview"); }
        liveTrackPreview = null;
        try { liveTrackPlugin?.Dispose(); } catch (Exception ex) { AppDialog.TraceCatch(ex, "DisposeLiveTrack.Plugin"); }
        liveTrackPlugin = null;
        try { liveTrackMultiOut?.Dispose(); } catch (Exception ex) { AppDialog.TraceCatch(ex, "DisposeLiveTrack.MultiOut"); }
        liveTrackMultiOut = null;
        liveTrackTarget = null;
    }

    private void ArmLiveTrackInstrument()
    {
        deferredTrackActivation.Cancel();
        if (instrumentEditorLifetime.IsOpen) return;
        if (MultitrackPanel.Visibility != Visibility.Visible || selectedTrack?.Instrument is not { } desc)
        {
            DisposeLiveTrackInstrument();
            return;
        }
        var device = (LiveMidiCombo?.SelectedItem as ComboBoxItem)?.Tag as int?;
        if (!device.HasValue)
        {
            DisposeLiveTrackInstrument();
            return;
        }
        if (ReferenceEquals(liveTrackTarget, selectedTrack) && liveTrackPreview is not null)
        {
            try { liveTrackPreview.SetInput(device); } catch (Exception ex) { AppDialog.TraceCatch(ex, "LiveTrack.SetInput"); }
            StartStandaloneLiveTrackPreview();
            return;
        }
        DisposeLiveTrackInstrument();
        try
        {
            var rate = multitrack.SampleRate > 0 ? multitrack.SampleRate : 44100;
            IMidiInstrument instrument;
            if (VstInstrumentHosting.RequiresRealtimeBusHost(desc) ||
                Vst3MultiOutRenderer.Inspect(desc.Path, desc.ClassInfo.ClassId).AudioOutputBuses > 1)
            {
                liveTrackMultiOut = Vst3MultiOutRenderer.OpenSession(desc.Path, desc.ClassInfo.ClassId);
                if (selectedTrack.InstrumentState is { Length: > 0 } st) liveTrackMultiOut.LoadState(st);
                instrument = liveTrackMultiOut.CreateLiveInstrument(rate, multitrack.Bpm);
            }
            else
            {
                var liveModule = Vst3ModulePool.GetOrLoad(desc.Path);
                var classInfo = Vst3EffectCatalog.ResolveClassInfo(liveModule, desc.ClassInfo.ClassId);
                liveTrackPlugin = liveModule.CreatePlugin(classInfo, rate, 512);
                if (selectedTrack.InstrumentState is { Length: > 0 } st) liveTrackPlugin.LoadState(st);
                instrument = new Vst3MidiInstrument(liveTrackPlugin);
            }
            liveTrackPreview = new InteractiveVstPreview(instrument, Dispatcher)
            { MonitorTrack = selectedTrack, MonitorProject = multitrack };
            liveTrackPreview.SetInput(device);
            liveTrackTarget = selectedTrack;
            StartStandaloneLiveTrackPreview();
            HintText.Content = $"Spur '{selectedTrack.Name}' spielbereit über MIDI-Keyboard (● nimmt zum Projekt auf).";
        }
        catch (Exception ex)
        {
            DisposeLiveTrackInstrument();
            HintText.Content = $"Live-VSTi für Spur nicht bereit: {ex.Message}";
        }
    }

    private async Task FinishMidiTrackRecordingAsync()
    {
        if (midiFinalizing) return;
        midiFinalizing = true;
        isMidiTrackRecording = false;
        Sequencer.SetRecordingTrack(null);
        LiveMidiCombo.IsEnabled = true;
        RecordButton.Content = "●";
        RecordButton.ToolTip = "Aufnahme starten/stoppen (Strg+R)";
        var target = midiRecordTrack ?? selectedTrack;
        midiRecordTrack = null;
        var take = liveTrackPreview?.DetachAudioRecording() ?? midiAudioTake;
        midiAudioTake = null;
        var notes = liveTrackPreview?.StopMidiRecording() ?? Array.Empty<MidiNoteEvent>();
        AudioDocument? recorded = null;
        try
        {
            if (take is null || target is null) return;
            var project = multitrack;
            recorded = await take.CompleteAsync($"{target.Name} (Live-MIDI).wav");
            if (recorded is null)
            { HintText.Content = "Liveaufnahme leer – keine Audiodaten übernommen."; return; }
            if (!ReferenceEquals(project, multitrack) || !project.Tracks.Contains(target))
                throw new InvalidOperationException("Das Aufnahmeziel ist nicht mehr geöffnet. Audio gesichert unter: " + take.Path);
            var state = liveTrackPreview?.WithRenderGate(() => liveTrackPlugin?.SaveState() ?? liveTrackMultiOut?.SaveState());
            var allNotes = new List<MidiNoteEvent>();
            if (!string.IsNullOrWhiteSpace(target.InstrumentCustomNotes))
            {
                allNotes.AddRange(Vst3OfflineRenderer.ParseCustomNotes(target.InstrumentCustomNotes, target.InstrumentBpm ?? project.Bpm, out _));
            }
            var offset = midiRecordStartFrame / (double)multitrack.SampleRate;
            allNotes.AddRange(notes.Select(note => note with { StartSeconds = note.StartSeconds + offset }));
            projectWorkspace.ExecuteProject(new("record_instrument_take", TargetId: target.Id, Payload:
                new ProjectWorkspace.InstrumentTakePayload(recorded, midiRecordStartFrame,
                    System.Text.Json.JsonSerializer.Serialize(allNotes.OrderBy(note => note.StartSeconds)), state)));
            openDocuments.Add(recorded);
            var committed = recorded;
            recorded = null;
            RefreshMultitrack();
            Sequencer.SelectTrack(target, target.Clips.Last(c => ReferenceEquals(c.Source, committed)));
            RefreshFileList(); RefreshDocumentTabs();
            HintText.Content = $"Liveaudio und {notes.Count} MIDI-Noten auf '{target.Name}' übernommen. Kein erneutes Rendern.";
        }
        catch (Exception ex)
        {
            // A completed take remains a standalone document if adoption fails; never lose a performance.
            if (recorded is not null) { openDocuments.Add(recorded); recorded = null; RefreshFileList(); RefreshDocumentTabs(); }
            MessageBox.Show(this, $"Liveaufnahme konnte nicht vollständig übernommen werden: {ex.Message}", "WaveBench Pro", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            Sequencer.EndRecordingPreview();
            recorded?.Dispose();
            if (take is not null) await take.DisposeAsync();
            Sequencer.ResetCursorToStart();
            midiFinalizing = false;
            Sequencer.IsEnabled = true; FileList.IsEnabled = true; BpmText.IsEnabled = true;
            StartStandaloneLiveTrackPreview();
        }
    }

    private static Task<T> RunStaAsync<T>(Func<T> action)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { tcs.SetResult(action()); }
            catch (Exception ex) { tcs.SetException(ex); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        return tcs.Task;
    }

    private async Task QuantizeTrackAsync(MultitrackTrack track, double gridBeats)
    {
        try
        {
            if (isMidiTrackRecording || midiFinalizing || recorder.IsRecording || preparingMultitrack)
            {
                HintText.Content = UiLocalization.T("Bitte laufende Aufnahme zuerst abschließen.", "Please finish the active recording first.");
                return;
            }
            StopPlayback();
            StopPreview();

            if (track.IsInstrumentTrack && !string.IsNullOrWhiteSpace(track.InstrumentCustomNotes))
            {
                var sourceNotes = Vst3OfflineRenderer.ParseCustomNotes(track.InstrumentCustomNotes, track.InstrumentBpm ?? multitrack.Bpm, out _);
                var quantized = MidiQuantizer.QuantizeNotes(sourceNotes, multitrack.Bpm, gridBeats);
                if (quantized.Count == 0)
                {
                    HintText.Content = UiLocalization.T($"Spur '{track.Name}' enthält keine MIDI-Noten zum Quantisieren.", $"Track '{track.Name}' contains no MIDI notes to quantize.");
                    return;
                }
                var jsonNotes = System.Text.Json.JsonSerializer.Serialize(quantized);

                if (track.Instrument is null)
                {
                    var clipStarts = MidiQuantizer.QuantizeClipStarts(track, multitrack.FramesPerBeat, gridBeats);
                    projectWorkspace.ExecuteProject(new("quantize_track", track.Id, track.Name,
                        new ProjectWorkspace.QuantizeTrackPayload(jsonNotes, null, clipStarts)));
                    RefreshMultitrack();
                    HintText.Content = UiLocalization.T(
                        $"MIDI-Noten von '{track.Name}' auf {MidiQuantizer.GridLabel(gridBeats)} quantisiert (Plugin fehlt, Clips am Raster ausgerichtet).",
                        $"Quantized MIDI notes of '{track.Name}' to {MidiQuantizer.GridLabel(gridBeats)} (plugin missing, clips aligned to grid).");
                    return;
                }

                DisposeLiveTrackInstrument();
                var totalDuration = (float)Math.Max(1.0, quantized.Max(n => n.StartSeconds + n.DurationSeconds) + 0.5);
                var sampleRate = multitrack.SampleRate;
                var descriptor = track.Instrument;
                var state = track.InstrumentState;
                HintText.Content = UiLocalization.T(
                    $"Quantisiere '{track.Name}' auf {MidiQuantizer.GridLabel(gridBeats)} und rendere VSTi…",
                    $"Quantizing '{track.Name}' to {MidiQuantizer.GridLabel(gridBeats)} and rendering VSTi…");
                var samples = await RunStaAsync(() =>
                {
                    var module = Vst3ModulePool.GetOrLoad(descriptor.Path);
                    var classInfo = Vst3EffectCatalog.ResolveClassInfo(module, descriptor.ClassInfo.ClassId);
                    using var plugin = module.CreatePlugin(classInfo, sampleRate, 1024);
                    if (state is { Length: > 0 }) plugin.LoadState(state);
                    var rendered = Vst3OfflineRenderer.RenderInstrumentNotes(plugin, sampleRate, quantized, totalDuration);
                    Vst3OfflineRenderer.NormalizePeak(rendered);
                    return rendered;
                });
                var renderedDoc = AudioDocument.FromSamples(samples, 2, sampleRate, UiLocalization.T($"{track.Name} (Quantisiert).wav", $"{track.Name} (Quantized).wav"));
                projectWorkspace.ExecuteProject(new("quantize_track", track.Id, track.Name,
                    new ProjectWorkspace.QuantizeTrackPayload(jsonNotes, renderedDoc, null)));
                openDocuments.Add(renderedDoc);
                RefreshMultitrack();
                RefreshFileList();
                RefreshDocumentTabs();
                Sequencer.SelectTrack(track, track.Clips.LastOrDefault());
                HintText.Content = UiLocalization.T(
                    $"'{track.Name}' auf {MidiQuantizer.GridLabel(gridBeats)}-Raster quantisiert ({quantized.Count} MIDI-Noten).",
                    $"Quantized '{track.Name}' to {MidiQuantizer.GridLabel(gridBeats)} grid ({quantized.Count} MIDI notes).");
                return;
            }

            if (track.Clips.Count == 0)
            {
                HintText.Content = UiLocalization.T(
                    $"Spur '{track.Name}' enthält keine Clips oder MIDI-Noten zum Quantisieren.",
                    $"Track '{track.Name}' contains no clips or MIDI notes to quantize.");
                return;
            }

            var starts = MidiQuantizer.QuantizeClipStarts(track, multitrack.FramesPerBeat, gridBeats);
            projectWorkspace.ExecuteProject(new("quantize_track", track.Id, track.Name,
                new ProjectWorkspace.QuantizeTrackPayload(null, null, starts)));
            RefreshMultitrack();
            HintText.Content = UiLocalization.T(
                $"Clips auf '{track.Name}' auf {MidiQuantizer.GridLabel(gridBeats)}-Raster quantisiert.",
                $"Quantized clips on '{track.Name}' to {MidiQuantizer.GridLabel(gridBeats)} grid.");
        }
        catch (Exception exception)
        {
            AppDialog.ShowError(this,
                UiLocalization.T($"Quantisierung fehlgeschlagen.\n\n{exception.Message}", $"Quantization failed.\n\n{exception.Message}"),
                UiLocalization.T("Spur quantisieren", "Quantize Track"));
        }
    }

    private void ConnectInteractivePreview(VstPluginDialog dialog)
    {
        DisposeLiveTrackInstrument();
        dialog.InteractivePreviewRequested += source =>
        {
            StopPreview();
            if (source is null) return true;
            try
            {
                StopPlayback();
                previewPlayer = CreatePlayer(maxBufferMilliseconds: 10, preferEventSync: true);
                if (source is IWaveProvider waveProvider) previewPlayer.Init(waveProvider);
                else previewPlayer.Init(source);
                previewPlayer.Play();
                HintText.Content = "VSTi-Vorhören aktiv – Sound wählen und danach übernehmen.";
                return true;
            }
            catch { StopPreview(); throw; }
        };
    }

    private void StartLiveVstInstrumentPreview(Vst3Plugin livePlugin, InstrumentPattern pattern, string? customNotes, int sampleRate, double bpm)
    {
        try
        {
            IReadOnlyList<MidiNoteEvent> notes;
            float duration;
            if (pattern == InstrumentPattern.CustomNotes)
            {
                notes = Vst3OfflineRenderer.ParseCustomNotes(customNotes ?? "", bpm, out duration);
            }
            else
            {
                notes = Vst3OfflineRenderer.GetPatternNotes(pattern, bpm, out duration);
            }

            // Wenn bereits ein Preview-Player für das Plugin läuft: dynamisch das Notenmuster aktualisieren!
            if (activeInstrumentPreviewProvider != null && previewPlayer != null && previewPlayer.PlaybackState == PlaybackState.Playing)
            {
                activeInstrumentPreviewProvider.UpdatePattern(notes, duration);
                HintText.Content = $"Instrument-Vorschau aktiv: {pattern} ({Math.Round(bpm)} BPM). Klänge & Regler im Plugin wirken live.";
                return;
            }

            StopPlayback();
            StopPreview();

            activeInstrumentPreviewProvider = new Vst3PatternSequencerProvider(livePlugin, sampleRate, notes, duration, Dispatcher);
            previewPlayer = CreatePlayer();
            previewPlayer.Init(activeInstrumentPreviewProvider);
            previewPlayer.Play();
            HintText.Content = "Instrument-Vorschau aktiv: Notenmuster läuft in Schleife – Klänge und Regler im Plugin wirken sofort hörbar.";
        }
        catch (Exception exception)
        {
            StopPreview();
            AppDialog.ShowError(this, UiLocalization.T($"Die Vorschau konnte nicht gestartet werden.\n\n{exception.Message}", $"Preview could not be started.\n\n{exception.Message}"));
        }
    }

    private void StartLiveAudioBufferPreview(float[] stereoSamples, int sampleRate)
    {
        try
        {
            StopPlayback();
            StopPreview();
            if (stereoSamples.Length == 0) return;
            var source = new ArrayWaveProvider(stereoSamples, 0, stereoSamples.Length / 2, WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, 2));
            var looping = new LoopingWaveProvider(source);
            previewPlayer = CreatePlayer();
            previewPlayer.Init(looping);
            previewPlayer.Play();
            HintText.Content = "Multi-Out-Instrument-Vorschau aktiv (Schleife).";
        }
        catch (Exception exception)
        {
            StopPreview();
            AppDialog.ShowError(this, UiLocalization.T($"Die Vorschau konnte nicht gestartet werden.\n\n{exception.Message}", $"Preview could not be started.\n\n{exception.Message}"));
        }
    }

    private void VstEffectsList_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (VstEffectsList.SelectedItem is not Vst3EffectDescriptor descriptor) return;
        if (MultitrackPanel.Visibility == Visibility.Visible)
        { _ = AppendBrowserEffectAsync(descriptor, selectedTrack?.Id, false); return; }
        ApplyVstEffect(descriptor);
    }

    private void ApplyVstEffect(Vst3EffectDescriptor descriptor)
    {
        AddVstEffectToEditRack(descriptor, openRack: true);
    }

    private static string BuildFullErrorText(string prefix, Exception ex)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine(prefix);
        sb.AppendLine();
        var current = ex;
        int depth = 0;
        while (current != null)
        {
            if (depth > 0) sb.AppendLine("--- Innere Exception ---");
            sb.AppendLine($"Typ:        {current.GetType().FullName}");
            sb.AppendLine($"Nachricht:  {current.Message}");
            sb.AppendLine($"Source:     {current.Source}");
            if (!string.IsNullOrWhiteSpace(current.StackTrace))
                sb.AppendLine($"StackTrace:\n{current.StackTrace}");
            if (current.Data?.Count > 0)
            {
                sb.AppendLine("Data:");
                foreach (System.Collections.DictionaryEntry entry in current.Data)
                    sb.AppendLine($"  {entry.Key}: {entry.Value}");
            }
            current = current.InnerException;
            depth++;
        }
        return sb.ToString();
    }

    /// <summary>
    /// Live-Vorschau: spielt die Auswahl (bzw. den ganzen Clip) in Endlosschleife durch das
    /// <b>laufende</b> Plugin-Objekt des offenen Dialogs. Regler im Plugin-UI wirken sofort,
    /// weil NAudio die Parameter-Änderungen beim nächsten Process-Block anwendet.
    /// Wichtig: Das Plugin gehört dem Dialog – beim Schließen des Dialogs wird StopPreview()
    /// aufgerufen, BEVOR das Plugin disposed wird (siehe RunApplyVstEffect/finally + OnClosed-Reihenfolge).
    /// </summary>
    private void StartLiveVstPreview(Vst3Plugin? livePlugin)
    {
        if (document is null || livePlugin is null) return;
        try
        {
            var selection = Waveform.GetSelection();
            var start = selection?.StartSample ?? 0;
            var frames = selection?.Length ?? document.FrameCount;
            if (frames <= 0) return;

            // Quell-Samples in Stereo-Puffer kopieren (Renderer-Logik: Mono→Stereo-Duplizierung)
            var stereo = new float[frames * 2];
            var src = document.CreateSampleProvider(start, frames);
            var buf = new float[4096 * document.Channels];
            var written = 0;
            while (written < frames)
            {
                var want = Math.Min(frames - written, 4096);
                var read = src.Read(buf.AsSpan(0, want * document.Channels));
                if (read <= 0) break;
                var readFrames = read / document.Channels;
                for (var f = 0; f < readFrames; f++)
                {
                    var t = (written + f) * 2;
                    if (document.Channels == 1) { stereo[t] = buf[f]; stereo[t + 1] = buf[f]; }
                    else { stereo[t] = buf[f * 2]; stereo[t + 1] = buf[f * 2 + 1]; }
                }
                written += readFrames;
            }
            if (written <= 0) return;
            Array.Resize(ref stereo, written * 2);

            StartLiveVstPreview(livePlugin, stereo, document.SampleRate);
        }
        catch (Exception exception)
        {
            StopPreview();
            MessageBox.Show(this, $"Die Live-Vorschau konnte nicht gestartet werden.\n\n{exception.Message}", "WaveBench Pro", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void StartLiveVstPreview(Vst3Plugin livePlugin, float[] stereo, int sampleRate)
    {
        try
        {
            if (stereo.Length == 0) return;
            StopPlayback();
            StopPreview();
            var frames = stereo.Length / 2;
            var loop = new LoopingSampleProvider(stereo, 2, sampleRate);
            var effect = new Vst3EffectSampleProvider(loop, livePlugin)
            {
                RenderTail = false,
                CompensateLatency = true
            };
            previewPlayer = CreatePlayer();
            previewPlayer.Init(effect);
            previewPlayer.Play();
            HintText.Content = $"Live-Vorschau: {frames / (double)sampleRate:F1}s Schleife durch das Plugin – Regler wirken mit Audiovorlauf. Dialog schließen stoppt.";
        }
        catch (Exception exception)
        {
            StopPreview();
            MessageBox.Show(this, $"Die Live-Vorschau konnte nicht gestartet werden.\n\n{exception.Message}", "WaveBench Pro", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void RefreshAfterEdit(int? cursor = null)
    {
        if (document is null) return;
        Waveform.UpdateDocument(document); if (cursor.HasValue) Waveform.SetCursor(cursor.Value);
        DurationText.Text = UiLocalization.T($"Länge: {FormatTime(document.Duration)}", $"Length: {FormatTime(document.Duration)}"); ViewRangeText.Text = $"0:00.000 – {FormatTime(document.Duration)}"; UpdateSelectionText();
        UpdateUndoRedoState();
        RefreshDocumentTabs();
        RefreshEditingContext();
    }
}
