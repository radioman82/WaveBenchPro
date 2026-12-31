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
    private void RefreshLiveMidiDevices()
    {
        if (LiveMidiCombo is null) return;
        suppressLiveMidiCombo = true;
        try
        {
            LiveMidiCombo.Items.Clear();
            for (var i = 0; i < NAudio.Midi.MidiIn.NumberOfDevices; i++)
                LiveMidiCombo.Items.Add(new ComboBoxItem { Content = NAudio.Midi.MidiIn.DeviceInfo(i).ProductName, Tag = i });
            LiveMidiCombo.Items.Add(new ComboBoxItem { Content = UiLocalization.GetResource("MainWindowVst_MIDIOff") });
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
        // Striktes B (Increment 3): Plugin-Dispose über den Plugin-Thread unter dem SyncGate —
        // NAudio synchronisiert Dispose nicht gegen ein laufendes Process (T4).
        if (liveTrackAccess is not null && liveTrackPlugin is not null)
        {
            try { liveTrackAccess.Post(() => liveTrackPlugin.Dispose()).GetAwaiter().GetResult(); }
            catch (Exception ex) { AppDialog.TraceCatch(ex, "DisposeLiveTrack.Plugin"); }
        }
        else
        {
            try { liveTrackPlugin?.Dispose(); } catch (Exception ex) { AppDialog.TraceCatch(ex, "DisposeLiveTrack.Plugin"); }
        }
        liveTrackPlugin = null;
        try { liveTrackAccess?.Dispose(); } catch (Exception ex) { AppDialog.TraceCatch(ex, "DisposeLiveTrack.Access"); }
        liveTrackAccess = null;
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
        if (VstCrashGuard.IsQuarantined(desc.Path))
        {
            HintText.Content = UiLocalization.Format("VstCrashGuard_QuarantinedMessage", desc.DisplayName);
            return;
        }
        VstCrashGuard.BeginLoad(desc.Path, desc.DisplayName);
        try
        {
            var rate = multitrack.SampleRate > 0 ? multitrack.SampleRate : 44100;
            IMidiInstrument instrument;
            if (VstInstrumentHosting.RequiresRealtimeBusHost(desc))
            {
                liveTrackMultiOut = Vst3MultiOutRenderer.OpenSession(desc.Path, desc.ClassInfo.ClassId);
                if (selectedTrack.InstrumentState is { Length: > 0 } st) liveTrackMultiOut.LoadState(st);
                instrument = liveTrackMultiOut.CreateLiveInstrument(rate, multitrack.Bpm);
            }
            else
            {
                try
                {
                    var liveModule = Vst3ModulePool.GetOrLoad(desc.Path);
                    var classInfo = Vst3EffectCatalog.ResolveClassInfo(liveModule, desc.ClassInfo.ClassId);
                    liveTrackPlugin = liveModule.CreatePlugin(classInfo, rate, 512);
                    liveTrackAccess = new VstPluginAccess($"VstLiveTrack-{desc.Name}");
                    // Striktes B (Increment 3): LoadState über den Plugin-Thread (Konstruktionsphase,
                    // der Thread ist idle → sync-wait ist sofort fertig).
                    if (selectedTrack.InstrumentState is { Length: > 0 } st)
                        liveTrackAccess.Post(() => liveTrackPlugin.LoadState(st)).GetAwaiter().GetResult();
                    instrument = new Vst3MidiInstrument(liveTrackPlugin);
                }
                catch (Exception ex) when (Vst3MultiOutRenderer.IsMultiOutBusError(ex))
                {
                    try { liveTrackPlugin?.Dispose(); } catch (Exception disposeEx) { AppDialog.TraceCatch(disposeEx, "ArmLiveTrack.FallbackDisposePlugin"); }
                    liveTrackPlugin = null;
                    try { liveTrackAccess?.Dispose(); } catch (Exception disposeEx) { AppDialog.TraceCatch(disposeEx, "ArmLiveTrack.FallbackDisposeAccess"); }
                    liveTrackAccess = null;
                    liveTrackMultiOut = Vst3MultiOutRenderer.OpenSession(desc.Path, desc.ClassInfo.ClassId);
                    if (selectedTrack.InstrumentState is { Length: > 0 } st) liveTrackMultiOut.LoadState(st);
                    instrument = liveTrackMultiOut.CreateLiveInstrument(rate, multitrack.Bpm);
                }
            }
            liveTrackPreview = new InteractiveVstPreview(instrument, Dispatcher, liveTrackAccess?.SyncGate)
            { MonitorTrack = selectedTrack, MonitorProject = multitrack };
            liveTrackPreview.SetInput(device);
            liveTrackTarget = selectedTrack;
            StartStandaloneLiveTrackPreview();
            HintText.Content = UiLocalization.Format("MainWindow_Vst_TrackReadyMidi", selectedTrack.Name);
        }
        catch (Exception ex)
        {
            DisposeLiveTrackInstrument();
            HintText.Content = UiLocalization.Format("MainWindow_Vst_LiveNotReady", ex.Message);
        }
        finally
        {
            VstCrashGuard.EndLoadPlugin(desc.Path);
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
        RecordButton.ToolTip = UiLocalization.GetResource("Ui_StartStopRecordingCtrl");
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
            { HintText.Content = UiLocalization.GetResource("Ui_LiveRecordingEmptyNo"); return; }
            if (!ReferenceEquals(project, multitrack) || !project.Tracks.Contains(target))
                throw new InvalidOperationException("Das Aufnahmeziel ist nicht mehr geöffnet. Audio gesichert unter: " + take.Path);
            // Striktes B (Increment 3): State-Capture über den Plugin-Thread unter dem SyncGate.
            var state = liveTrackAccess is not null && liveTrackPlugin is not null
                ? await liveTrackAccess.Post(() => liveTrackPlugin.SaveState())
                : liveTrackPreview?.WithRenderGate(() => liveTrackMultiOut?.SaveState());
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
            HintText.Content = UiLocalization.Format("MainWindow_Vst_LiveAudioAndMidiRecorded", notes.Count, target.Name);
        }
        catch (Exception ex)
        {
            // A completed take remains a standalone document if adoption fails; never lose a performance.
            if (recorded is not null) { openDocuments.Add(recorded); recorded = null; RefreshFileList(); RefreshDocumentTabs(); }
            MessageBox.Show(this, UiLocalization.Format("VstHosting_Error_CommitLiveRecording", ex.Message), "WaveBench Pro", MessageBoxButton.OK, MessageBoxImage.Error);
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
                HintText.Content = UiLocalization.GetResource("MainWindowVst_PleaseFinishActiveRecording");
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
                    HintText.Content = UiLocalization.Format("MainWindowVst_TrackContainsNoMIDI", track.Name);
                    return;
                }
                var jsonNotes = System.Text.Json.JsonSerializer.Serialize(quantized);

                if (track.Instrument is null)
                {
                    var clipStarts = MidiQuantizer.QuantizeClipStarts(track, multitrack.FramesPerBeat, gridBeats);
                    projectWorkspace.ExecuteProject(new("quantize_track", track.Id, track.Name,
                        new ProjectWorkspace.QuantizeTrackPayload(jsonNotes, null, clipStarts)));
                    RefreshMultitrack();
                    HintText.Content = UiLocalization.Format("MainWindowVst_QuantizedMIDINotesPlugin", track.Name, MidiQuantizer.GridLabel(gridBeats));
                    return;
                }

                DisposeLiveTrackInstrument();
                var totalDuration = (float)Math.Max(1.0, quantized.Max(n => n.StartSeconds + n.DurationSeconds) + 0.5);
                var sampleRate = multitrack.SampleRate;
                var descriptor = track.Instrument;
                var state = track.InstrumentState;
                HintText.Content = UiLocalization.Format("MainWindowVst_QuantizingRenderingVSTi", track.Name, MidiQuantizer.GridLabel(gridBeats));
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
                var renderedDoc = AudioDocument.FromSamples(samples, 2, sampleRate, UiLocalization.Format("MainWindowVst_QuantizedWav", track.Name));
                projectWorkspace.ExecuteProject(new("quantize_track", track.Id, track.Name,
                    new ProjectWorkspace.QuantizeTrackPayload(jsonNotes, renderedDoc, null)));
                openDocuments.Add(renderedDoc);
                RefreshMultitrack();
                RefreshFileList();
                RefreshDocumentTabs();
                Sequencer.SelectTrack(track, track.Clips.LastOrDefault());
                HintText.Content = UiLocalization.Format("MainWindowVst_QuantizedGridMIDINotes", track.Name, MidiQuantizer.GridLabel(gridBeats), quantized.Count);
                return;
            }

            if (track.Clips.Count == 0)
            {
                HintText.Content = UiLocalization.Format("MainWindowVst_TrackContainsNoClips", track.Name);
                return;
            }

            var starts = MidiQuantizer.QuantizeClipStarts(track, multitrack.FramesPerBeat, gridBeats);
            projectWorkspace.ExecuteProject(new("quantize_track", track.Id, track.Name,
                new ProjectWorkspace.QuantizeTrackPayload(null, null, starts)));
            RefreshMultitrack();
            HintText.Content = UiLocalization.Format("MainWindowVst_QuantizedClipsGrid", track.Name, MidiQuantizer.GridLabel(gridBeats));
        }
        catch (Exception exception)
        {
            AppDialog.ShowError(this,
                UiLocalization.Format("MainWindowVst_QuantizationFailed", exception.Message),
                UiLocalization.GetResource("MainWindowVst_QuantizeTrack"));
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
                HintText.Content = UiLocalization.GetResource("Ui_VSTiPreviewActiveChoose");
                return true;
            }
            catch { StopPreview(); throw; }
        };
    }

    private void StartLiveVstInstrumentPreview(Vst3Plugin livePlugin, InstrumentPattern pattern, string? customNotes, int sampleRate, double bpm, object? pluginGate = null)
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
                activeInstrumentPreviewProvider.UpdatePattern(notes, duration, bpm);
                HintText.Content = UiLocalization.Format("MainWindow_Vst_PreviewActivePattern", pattern, Math.Round(bpm));
                return;
            }

            StopPlayback();
            StopPreview();

            activeInstrumentPreviewProvider = new Vst3PatternSequencerProvider(livePlugin, sampleRate, notes, duration, Dispatcher, pluginGate, bpm);
            previewPlayer = CreatePlayer();
            previewPlayer.Init(activeInstrumentPreviewProvider);
            previewPlayer.Play();
            HintText.Content = UiLocalization.GetResource("Ui_InstrumentPreviewActivePattern");
        }
        catch (Exception exception)
        {
            StopPreview();
            AppDialog.ShowError(this, UiLocalization.Format("MainWindowVst_PreviewCouldNotStarted", exception.Message));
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
            HintText.Content = UiLocalization.GetResource("Ui_MultiOutInstrumentPreview");
        }
        catch (Exception exception)
        {
            StopPreview();
            AppDialog.ShowError(this, UiLocalization.Format("MainWindowVst_PreviewCouldNotStarted", exception.Message));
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
            MessageBox.Show(this, UiLocalization.Format("VstHosting_Error_StartLivePreview", exception.Message), "WaveBench Pro", MessageBoxButton.OK, MessageBoxImage.Error);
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
            HintText.Content = UiLocalization.Format("MainWindow_Vst_LiveEffectPreview", frames / (double)sampleRate);
        }
        catch (Exception exception)
        {
            StopPreview();
            MessageBox.Show(this, UiLocalization.Format("VstHosting_Error_StartLivePreview", exception.Message), "WaveBench Pro", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void RefreshAfterEdit(int? cursor = null)
    {
        if (document is null) return;
        Waveform.UpdateDocument(document); if (cursor.HasValue) Waveform.SetCursor(cursor.Value);
        DurationText.Text = UiLocalization.Format("MainWindowVst_Length", FormatTime(document.Duration)); ViewRangeText.Text = $"0:00.000 – {FormatTime(document.Duration)}"; UpdateSelectionText();
        UpdateUndoRedoState();
        RefreshDocumentTabs();
        RefreshEditingContext();
    }
}