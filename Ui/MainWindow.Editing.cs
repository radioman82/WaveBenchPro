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
    private void Cut_Click(object sender, RoutedEventArgs e)
    {
        if (MultitrackPanel.Visibility == Visibility.Visible)
        { Sequencer.CopySelectedClip(cut: true); return; }
        CopySelection(); DeleteSelection();
    }
    private void Copy_Click(object sender, RoutedEventArgs e) => CopySelection();
    private void CopySelection()
    {
        if (MultitrackPanel.Visibility == Visibility.Visible)
        { Sequencer.CopySelectedClip(); return; }
        if (document is null || Waveform.GetSelection() is not Selection selection) return;
        StudioClipboard.SetAudio(document.Extract(selection)); HintText.Content = UiLocalization.GetResource("Ui_SelectionCopied");
    }

    private void Delete_Click(object sender, RoutedEventArgs e) => DeleteSelection();
    private void DeleteSelection()
    {
        if (MultitrackPanel.Visibility == Visibility.Visible)
        {
            _ = DeleteMultitrackSelectionAsync();
            return;
        }
        if (document is null || Waveform.GetSelection() is not Selection selection) return;
        StopPlayback(); document.Delete(selection); RefreshAfterEdit(selection.StartSample);
    }

    private async Task DeleteMultitrackSelectionAsync()
    {
        var project = multitrack;
        var track = selectedTrack;
        var range = Sequencer.HasEditRangeSelection ? Sequencer.GetPlaybackRange() : null;
        var selectedClip = Sequencer.ActiveClip;
        if (track is null || range is null && selectedClip is null)
        { HintText.Content = UiLocalization.GetResource("Ui_ClickClipShiftDrag"); return; }
        if (!ProjectIoAvailable()) return;
        try
        {
            if (!await StopForProjectAsync() || !ReferenceEquals(project, multitrack) || !project.Tracks.Contains(track)) return;
            if (range is null)
            {
                if (selectedClip is null || !track.Clips.Contains(selectedClip)) return;
                if (!Sequencer.DeleteSelectedClip()) return;
                multitrackDirty = true;
                RefreshMultitrack();
                Sequencer.SelectTrack(track);
                HintText.Content = UiLocalization.GetResource("Ui_SelectedClipRemovedUndo");
                return;
            }
            var result = ClipEditing.RemoveRange(track, range.Value.Start, checked(range.Value.Start + range.Value.Count));
            if (result.AffectedClips == 0) { HintText.Content = UiLocalization.GetResource("Ui_NoAudioThisTrack"); return; }
            foreach (var source in result.Documents) if (!openDocuments.Contains(source)) openDocuments.Add(source);
            multitrackDirty = true;
            Sequencer.ClearPlaybackRange();
            Sequencer.PositionSeconds = range.Value.Start / (double)project.SampleRate;
            RefreshMultitrack(); RefreshFileList(); RefreshDocumentTabs();
            HintText.Content = UiLocalization.GetResource("Ui_SelectedRangeRemovedOther");
        }
        catch (Exception exception)
        { AppDialog.ShowWarning(this, exception.Message, UiLocalization.GetResource("MainWindow_RemoveRange")); }
    }

    private void Paste_Click(object sender, RoutedEventArgs e)
    {
        if (MultitrackPanel.Visibility == Visibility.Visible)
        { Sequencer.PasteCopiedClip(selectedTrack, CurrentInsertFrame); return; }
        if (document is null || StudioClipboard.Audio is not AudioSelectionData audio) return;
        try
        {
            StopPlayback();
            var point = Waveform.CursorSample;
            var previousLength = document.FrameCount;
            document.Insert(point, audio);
            RefreshAfterEdit(point + document.FrameCount - previousLength);
            RefreshFileList();
        }
        catch (Exception exception) { AppDialog.ShowInfo(this, UiLocalization.Format("MainWindow_PasteFailed", exception.Message)); }
    }

    private void Undo_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(UndoAsync, nameof(Undo_Click), this);

    private async Task UndoAsync()
    {
        if (MultitrackPanel.Visibility == Visibility.Visible)
        { await RestoreProjectHistoryAsync(false); return; }
        if (document?.CanUndo == true) { StopPlayback(); document.Undo(); RefreshAfterEdit(); }
    }
    private void Redo_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(RedoAsync, nameof(Redo_Click), this);

    private async Task RedoAsync()
    {
        if (MultitrackPanel.Visibility == Visibility.Visible)
        { await RestoreProjectHistoryAsync(true); return; }
        if (document?.CanRedo == true) { StopPlayback(); document.Redo(); RefreshAfterEdit(); }
    }
    private async Task RestoreProjectHistoryAsync(bool redo)
    {
        if (!ProjectIoAvailable()) return;
        if (redo ? !projectWorkspace.CanRedo : !projectWorkspace.CanUndo)
        { HintText.Content = redo ? "Kein Projektschritt zum Wiederholen." : "Kein Projektschritt zum Rückgängigmachen."; return; }
        var trackId = Sequencer.ActiveTrack?.Id; var clipId = Sequencer.ActiveClip?.Id;
        try
        {
            if (!await StopForProjectAsync()) return;
            if (redo) projectWorkspace.Redo(); else projectWorkspace.Undo();
            foreach (var source in multitrack.Tracks.SelectMany(track => track.Clips).Select(clip => clip.Source).Distinct())
                if (!openDocuments.Contains(source)) openDocuments.Add(source);
            selectedTrack = multitrack.Tracks.FirstOrDefault(track => track.Id == trackId) ?? multitrack.Tracks.FirstOrDefault();
            RefreshMultitrack();
            if (selectedTrack is not null) Sequencer.SelectTrack(selectedTrack, selectedTrack.Clips.FirstOrDefault(clip => clip.Id == clipId));
            BpmText.Text = multitrack.Bpm.ToString("0.##", System.Globalization.CultureInfo.CurrentCulture);
            loopPlaybackEnabled = multitrack.LoopPlaybackEnabled;
            loopStartFrame = multitrack.LoopStartFrame; loopFrameCount = multitrack.LoopFrameCount;
            LoopButton.IsChecked = loopPlaybackEnabled;
            RefreshFileList(); RefreshDocumentTabs();
            HintText.Content = redo ? "Projektschritt wiederholt." : "Projektschritt rückgängig gemacht.";
        }
        catch (Exception exception) { AppDialog.ShowWarning(this, exception.Message, UiLocalization.GetResource("MainWindow_ProjectHistory")); }
    }
    private void SelectAll_Click(object sender, RoutedEventArgs e)
    {
        SelectAllForContext();
    }
    private void PreciseSelection_Click(object sender, RoutedEventArgs e)
    {
        if (document is null) return;
        var dialog = new SelectionDialog(this, document.SampleRate, document.FrameCount, Waveform.GetSelection());
        if (dialog.ShowDialog() != true) return;
        Waveform.SetSelection(dialog.Result.StartSample, dialog.Result.EndSample);
        HintText.Content = UiLocalization.GetResource("Ui_SelectionSetPrecisely");
    }
    private void ZoomIn_Click(object sender, RoutedEventArgs e) { if (MultitrackPanel.Visibility == Visibility.Visible) Sequencer.ZoomHorizontal(1.25); else Waveform.ZoomIn(); }
    private void ZoomOut_Click(object sender, RoutedEventArgs e) { if (MultitrackPanel.Visibility == Visibility.Visible) Sequencer.ZoomHorizontal(1 / 1.25); else Waveform.ZoomOut(); }
    private void ZoomVerticalIn_Click(object sender, RoutedEventArgs e) { if (MultitrackPanel.Visibility == Visibility.Visible) Sequencer.ZoomVertical(1.25); else Waveform.ZoomVerticalIn(); }
    private void ZoomVerticalOut_Click(object sender, RoutedEventArgs e) { if (MultitrackPanel.Visibility == Visibility.Visible) Sequencer.ZoomVertical(1 / 1.25); else Waveform.ZoomVerticalOut(); }
    private void ResetHorizontalZoom_Click(object sender, RoutedEventArgs e) { if (MultitrackPanel.Visibility == Visibility.Visible) Sequencer.ResetHorizontalZoom(); else Waveform.ResetHorizontalZoom(); }
    private void ResetVerticalZoom_Click(object sender, RoutedEventArgs e) { if (MultitrackPanel.Visibility == Visibility.Visible) Sequencer.ResetVerticalZoom(); else Waveform.ResetVerticalZoom(); }
    private void ShowAll_Click(object sender, RoutedEventArgs e) { if (MultitrackPanel.Visibility == Visibility.Visible) Sequencer.ZoomToFit(); else Waveform.ShowAll(); }
    private void ZoomToSelection_Click(object sender, RoutedEventArgs e)
    {
        if (MultitrackPanel.Visibility == Visibility.Visible) return;
        if (Waveform.ZoomToSelection()) HintText.Content = UiLocalization.GetResource("Ui_ZoomedSelection");
        else HintText.Content = UiLocalization.GetResource("Ui_PleaseSelectRangeFirst");
    }
    private void RestorePreviousZoom_Click(object sender, RoutedEventArgs e)
    {
        if (MultitrackPanel.Visibility == Visibility.Visible) return;
        if (Waveform.RestorePreviousZoom()) HintText.Content = UiLocalization.GetResource("Ui_PreviousZoomRestored");
        else HintText.Content = UiLocalization.GetResource("Ui_NoPreviousZoomHistory");
    }

    private void AddMarker_Click(object sender, RoutedEventArgs e)
    {
        if (MultitrackPanel.Visibility == Visibility.Visible)
        {
            var frame = (long)Math.Round(Sequencer.PositionSeconds * multitrack.SampleRate);
            var name = PromptMarkerName($"Marker {multitrack.Markers.Count + 1}");
            if (name is null) return;
            multitrack.AddMarker(name, frame);
            multitrackDirty = true;
            Sequencer.SetProject(multitrack);
            HintText.Content = UiLocalization.Format("MainWindow_Marker_SetAtTime", name, FormatTime(TimeSpan.FromSeconds(Sequencer.PositionSeconds)));
            return;
        }
        if (document is null) return;
        var docFrame = Waveform.CursorSample;
        var docName = PromptMarkerName($"Marker {document.Markers.Count + 1}");
        if (docName is null) return;
        document.Markers.Add(new ProjectMarker(Guid.NewGuid(), docName, docFrame));
        document.Markers.Sort((a, b) => a.Frame.CompareTo(b.Frame));
        Waveform.SetMarkers(document.Markers);
        HintText.Content = UiLocalization.Format("MainWindow_Marker_SetAtSample", docName, docFrame);
    }

    private void NextMarker_Click(object sender, RoutedEventArgs e) => JumpToMarker(next: true);
    private void PreviousMarker_Click(object sender, RoutedEventArgs e) => JumpToMarker(next: false);

    private void JumpToMarker(bool next)
    {
        if (MultitrackPanel.Visibility == Visibility.Visible)
        {
            var cur = (long)Math.Round(Sequencer.PositionSeconds * multitrack.SampleRate);
            var target = next ? multitrack.NextMarker(cur) : multitrack.PreviousMarker(cur);
            if (target is null) { HintText.Content = next ? "Kein weiterer Marker." : "Kein vorheriger Marker."; return; }
            Sequencer.PositionSeconds = target.Frame / (double)multitrack.SampleRate;
            HintText.Content = UiLocalization.Format("MainWindow_Marker_Selected", target.Name);
            return;
        }
        if (document is null) return;
        var docCur = Waveform.CursorSample;
        var docTarget = next
            ? document.Markers.FirstOrDefault(m => m.Frame > docCur)
            : document.Markers.LastOrDefault(m => m.Frame < docCur);
        if (docTarget is null) { HintText.Content = next ? "Kein weiterer Marker." : "Kein vorheriger Marker."; return; }
        Waveform.SetCursor((int)Math.Clamp(docTarget.Frame, 0, document.FrameCount));
        HintText.Content = UiLocalization.Format("MainWindow_Marker_Selected", docTarget.Name);
    }

    private void RemoveMarkerAtCursor_Click(object sender, RoutedEventArgs e)
    {
        if (MultitrackPanel.Visibility == Visibility.Visible)
        {
            var cur = (long)Math.Round(Sequencer.PositionSeconds * multitrack.SampleRate);
            var nearest = multitrack.Markers.OrderBy(m => Math.Abs(m.Frame - cur)).FirstOrDefault();
            if (nearest is null || Math.Abs(nearest.Frame - cur) > multitrack.SampleRate / 2)
            {
                HintText.Content = UiLocalization.GetResource("Ui_NoMarkerFoundAt");
                return;
            }
            multitrack.RemoveMarker(nearest.Id);
            multitrackDirty = true;
            Sequencer.SetProject(multitrack);
            HintText.Content = UiLocalization.Format("MainWindow_Marker_Removed", nearest.Name);
            return;
        }
        if (document is null) return;
        var docCur = Waveform.CursorSample;
        var docNearest = document.Markers.OrderBy(m => Math.Abs(m.Frame - docCur)).FirstOrDefault();
        if (docNearest is null || Math.Abs(docNearest.Frame - docCur) > document.SampleRate / 2)
        {
            HintText.Content = UiLocalization.GetResource("Ui_NoMarkerFoundAt");
            return;
        }
        document.Markers.Remove(docNearest);
        Waveform.SetMarkers(document.Markers);
        HintText.Content = UiLocalization.Format("MainWindow_Marker_Removed", docNearest.Name);
    }

    private void ClearMarkers_Click(object sender, RoutedEventArgs e)
    {
        if (MultitrackPanel.Visibility == Visibility.Visible)
        {
            multitrack.ClearMarkers();
            multitrackDirty = true;
            Sequencer.SetProject(multitrack);
            HintText.Content = UiLocalization.GetResource("Ui_AllProjectMarkersDeleted");
            return;
        }
        if (document is null) return;
        document.Markers.Clear();
        Waveform.SetMarkers(document.Markers);
        HintText.Content = UiLocalization.GetResource("Ui_AllMarkersDeleted");
    }

    private void Normalize_Click(object sender, RoutedEventArgs e) { if (document is not null) ApplyEffect(document.Normalize, "Normalisierung abgeschlossen."); }
    private void FadeIn_Click(object sender, RoutedEventArgs e) { if (document is not null) ApplyEffect(document.FadeIn, "Einblenden angewendet."); }
    private void FadeOut_Click(object sender, RoutedEventArgs e) { if (document is not null) ApplyEffect(document.FadeOut, "Ausblenden angewendet."); }
    private void SilenceSelection_Click(object sender, RoutedEventArgs e) { if (document is not null) ApplyEffect(document.Silence, "Bereich durch Stille ersetzt."); }
    private void InvertPolarity_Click(object sender, RoutedEventArgs e) { if (document is not null) ApplyEffect(document.InvertPolarity, "Polarität umgekehrt."); }
    private void Reverse_Click(object sender, RoutedEventArgs e) { if (document is not null) ApplyEffect(document.Reverse, "Audio rückwärts angeordnet."); }
    private void RemoveDcOffset_Click(object sender, RoutedEventArgs e) { if (document is not null) ApplyEffect(document.RemoveDcOffset, "DC-Offset entfernt."); }

    private void InsertSilence_Click(object sender, RoutedEventArgs e)
    {
        if (document is null) return;
        var input = PromptTextInput(
            UiLocalization.GetResource("MainWindow_InsertSilence"),
            UiLocalization.GetResource("MainWindow_DurationSecondsEG"),
            "1.0");
        if (input is null) return;
        if (!double.TryParse(input.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var seconds) || seconds <= 0 || seconds > 600)
        {
            AppDialog.ShowWarning(this, UiLocalization.GetResource("MainWindow_PleaseEnterValidDuration"), UiLocalization.GetResource("MainWindow_InsertSilence"));
            return;
        }
        StopPlayback();
        var cursor = Waveform.CursorSample;
        document.InsertSilence(cursor, seconds);
        RefreshAfterEdit(cursor);
        HintText.Content = UiLocalization.Format("MainWindow_Edit_SilenceInserted", seconds);
    }

    private void ApplyEffect(Action<Selection?>? effect, string message)
    {
        if (document is null || effect is null) return;
        StopPlayback(); effect(Waveform.GetSelection()); RefreshAfterEdit(); HintText.Content = message;
    }

    private void Gain_Click(object sender, RoutedEventArgs e) => OpenNativeEffect(NativeEffectKind.Gain);
    private void Equalizer_Click(object sender, RoutedEventArgs e) => OpenNativeEffect(NativeEffectKind.Equalizer);
    private void HighPass_Click(object sender, RoutedEventArgs e) => OpenNativeEffect(NativeEffectKind.HighPass);
    private void LowPass_Click(object sender, RoutedEventArgs e) => OpenNativeEffect(NativeEffectKind.LowPass);
    private void Compressor_Click(object sender, RoutedEventArgs e) => OpenNativeEffect(NativeEffectKind.Compressor);
    private void Limiter_Click(object sender, RoutedEventArgs e) => OpenNativeEffect(NativeEffectKind.Limiter);

    private void OpenNativeEffect(NativeEffectKind kind)
    {
        if (document is null)
        {
            AppDialog.ShowInfo(this, UiLocalization.GetResource("MainWindow_PleaseOpenAudioFile"));
            return;
        }
        var dialog = new EffectDialog(this, kind);
        dialog.PreviewRequested += settings => PreviewNativeEffect(kind, settings);
        try
        {
            if (dialog.ShowDialog() != true) return;
            StopPlayback();
            document.ApplyNativeEffect(Waveform.GetSelection(), kind, dialog.Settings);
            RefreshAfterEdit();
            HintText.Content = UiLocalization.Format("MainWindow_Effect_Applied", NativeEffects.DisplayName(kind));
        }
        catch (Exception exception)
        {
            AppDialog.ShowError(this, UiLocalization.Format("MainWindow_TheEffectCouldNot", exception.Message));
        }
        finally { StopPreview(); }
    }

    private void PreviewNativeEffect(NativeEffectKind kind, EffectSettings settings)
    {
        if (document is null) return;
        StopPreview();
        try
        {
            var selection = Waveform.GetSelection();
            var start = selection?.StartSample ?? 0;
            var frames = selection?.Length ?? document.FrameCount;
            if (frames <= 0) return;
            var block = new float[frames * document.Channels];
            Array.Copy(document.Samples, start * document.Channels, block, 0, block.Length);
            var processed = NativeEffects.Process(settings, block, document.Channels, document.SampleRate, kind);
            previewPlayer = CreatePlayer();
            previewPlayer.Init(new ArrayWaveProvider(processed, 0, processed.Length, WaveFormat.CreateIeeeFloatWaveFormat(document.SampleRate, document.Channels)));
            previewPlayer.Play();
            HintText.Content = UiLocalization.Format("MainWindow_Effect_Preview", NativeEffects.DisplayName(kind));
        }
        catch (Exception exception)
        {
            StopPreview();
            AppDialog.ShowError(this, UiLocalization.Format("MainWindow_PreviewCouldNotStarted", exception.Message));
        }
    }


    private bool isUpdatingWaveformScrollBar;

    private void Waveform_SelectionChanged(object? sender, EventArgs e)
    {
        UpdateSelectionText();
        RefreshMenuState();
    }
    private void Waveform_ViewportChanged(object? sender, EventArgs e)
    {
        var frameCount = Waveform.FrameCount;
        var viewportFrames = Waveform.ViewportFrames;
        var viewportStart = Waveform.ViewportStart;
        var visible = viewportFrames < frameCount && frameCount > 0;
        WaveformScrollBar.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        if (!visible) return;
        isUpdatingWaveformScrollBar = true;
        try
        {
            WaveformScrollBar.Minimum = 0;
            WaveformScrollBar.Maximum = Math.Max(viewportStart, frameCount - viewportFrames);
            WaveformScrollBar.ViewportSize = Math.Max(1, viewportFrames);
            WaveformScrollBar.SmallChange = Math.Max(1, viewportFrames / 20);
            WaveformScrollBar.LargeChange = Math.Max(1, viewportFrames);
            WaveformScrollBar.Value = viewportStart;
        }
        finally { isUpdatingWaveformScrollBar = false; }
    }

    private void WaveformScrollBar_ValueChanged(object? sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (isUpdatingWaveformScrollBar || Waveform.FrameCount == 0) return;
        Waveform.SetViewportStart((int)e.NewValue);
    }
    private void UpdateSelectionText()
    {
        UpdateTransportTime();
        if (MultitrackPanel.Visibility == Visibility.Visible)
        {
            var range = Sequencer.GetPlaybackRange();
            StartText.Content = range is { } r ? $"Start: {FormatTime(TimeSpan.FromSeconds(r.Start / (double)multitrack.SampleRate))}" : "Start: —";
            EndText.Content = range is { } end ? $"Ende: {FormatTime(TimeSpan.FromSeconds((end.Start + end.Count) / (double)multitrack.SampleRate))}" : "Ende: —";
            SelectionText.Content = range is { } length ? $"Dauer: {FormatTime(TimeSpan.FromSeconds(length.Count / (double)multitrack.SampleRate))}" : "Dauer: —";
            if (range is { } loop)
            {
                var startBeat = loop.Start / (double)multitrack.FramesPerBeat;
                var endBeat = (loop.Start + loop.Count) / (double)multitrack.FramesPerBeat;
                var bStart = (int)(startBeat / 4) + 1;
                var bEnd = (int)Math.Ceiling(endBeat / 4);
                SampleText.Content = UiLocalization.Format("MainWindow_LoopBar", bStart, bEnd);
            }
            else
            {
                SampleText.Content = loopPlaybackEnabled ? UiLocalization.GetResource("Selection_LoopEntireSong") : UiLocalization.GetResource("Selection_LoopOff");
            }
            return;
        }
        if (document is null || Waveform.GetSelection() is not Selection selection) { StartText.Content = UiLocalization.GetResource("Selection_StartEmpty"); EndText.Content = UiLocalization.GetResource("Selection_EndEmpty"); SelectionText.Content = UiLocalization.GetResource("Selection_DurationEmpty"); SampleText.Content = UiLocalization.Format("Selection_SamplesNone", Waveform.CursorSample.ToString("N0")); return; }
        StartText.Content = UiLocalization.Format("Selection_StartValue", FormatTime(TimeSpan.FromSeconds(selection.StartSample / (double)document.SampleRate)));
        EndText.Content = UiLocalization.Format("Selection_EndValue", FormatTime(TimeSpan.FromSeconds(selection.EndSample / (double)document.SampleRate)));
        SelectionText.Content = UiLocalization.Format("Selection_DurationValue", FormatTime(TimeSpan.FromSeconds(selection.Length / (double)document.SampleRate)));
        SampleText.Content = $"Samples: {selection.StartSample:N0} – {selection.EndSample:N0} ({selection.Length:N0})";
    }

    internal void UpdateUndoRedoState()
    {
        var ctx = CaptureEditingContext();
        var projectView = ctx.ActiveView == EditingViewKind.MultitrackView;
        if (UndoButton is not null)
        {
            UndoButton.IsEnabled = ctx.CanExecute(EditingCommandKind.Undo);
            RedoButton.IsEnabled = ctx.CanExecute(EditingCommandKind.Redo);
            UndoButton.ToolTip = projectView
                ? UiLocalization.GetResource("MainWindow_UndoProjectAction")
                : UiLocalization.Format("MainWindowxa_UndoTooltip", document?.LastUndoDescription ?? UiLocalization.GetResource("MainWindowxa_NothingToUndo"));
            RedoButton.ToolTip = projectView
                ? UiLocalization.GetResource("MainWindow_RedoProjectAction")
                : UiLocalization.Format("MainWindowxa_RedoTooltip", document?.LastRedoDescription ?? UiLocalization.GetResource("MainWindowxa_NothingToRedo"));
        }
        if (projectView) return;
        if (document is null) { HintText.Content = UiLocalization.GetResource("MainWindow_NoFileLoaded"); return; }
        HintText.Content = document.CanUndo ? UiLocalization.GetResource("MainWindow_UndoAvailable") : UiLocalization.GetResource("MainWindow_NothingUndo");
    }

    private void MainWindow_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.F2 && ProjectsList.IsKeyboardFocusWithin && projectNameEditor is null)
        { BeginProjectRename(); e.Handled = true; return; }
        if (e.Key == System.Windows.Input.Key.F2 && FileList.IsKeyboardFocusWithin && fileNameEditor is null)
        { BeginFileRename(); e.Handled = true; return; }
        if (System.Windows.Input.Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase) return;
        var modifiers = System.Windows.Input.Keyboard.Modifiers;
        var key = e.Key;
        if (key == Key.N && modifiers == ModifierKeys.Control)
        {
            NewDocument_Click(this, new RoutedEventArgs());
            e.Handled = true;
            return;
        }
        if (key == System.Windows.Input.Key.R && modifiers.HasFlag(System.Windows.Input.ModifierKeys.Control))
        {
            Record_Click(this, new RoutedEventArgs());
            e.Handled = true;
            return;
        }
        if (key == System.Windows.Input.Key.M && modifiers.HasFlag(System.Windows.Input.ModifierKeys.Control))
        {
            MeterMenuItem.IsChecked = !MeterMenuItem.IsChecked;
            MeterToggle_Click(this, new RoutedEventArgs());
            e.Handled = true;
            return;
        }
        if (key == System.Windows.Input.Key.O && modifiers == System.Windows.Input.ModifierKeys.Control)
        {
            Open_Click(this, new RoutedEventArgs());
            e.Handled = true;
            return;
        }
        if (key == System.Windows.Input.Key.W && modifiers == System.Windows.Input.ModifierKeys.Control)
        {
            CloseDocument();
            e.Handled = true;
            return;
        }
        if (key == System.Windows.Input.Key.S && modifiers.HasFlag(System.Windows.Input.ModifierKeys.Control))
        {
            ExecuteEditingCommand(modifiers.HasFlag(System.Windows.Input.ModifierKeys.Shift) ? EditingCommandKind.SaveAs : EditingCommandKind.Save);
            e.Handled = true;
            return;
        }
        if (key == System.Windows.Input.Key.E && modifiers == System.Windows.Input.ModifierKeys.Control)
        {
            ExecuteEditingCommand(EditingCommandKind.Export);
            e.Handled = true;
            return;
        }
        if (key == System.Windows.Input.Key.N && modifiers == (System.Windows.Input.ModifierKeys.Control | System.Windows.Input.ModifierKeys.Shift))
        {
            NewFromSelection_Click(this, new RoutedEventArgs());
            e.Handled = true;
            return;
        }
        if (key == System.Windows.Input.Key.Space)
        {
            Play_Click(this, new RoutedEventArgs());
            e.Handled = true;
            return;
        }

        if (key == System.Windows.Input.Key.F2)
        {
            JumpToMarker(next: !modifiers.HasFlag(System.Windows.Input.ModifierKeys.Shift));
            e.Handled = true;
            return;
        }

        if (key == System.Windows.Input.Key.Delete)
        {
            if (MultitrackPanel.Visibility == Visibility.Visible && Sequencer.IsKeyboardFocusWithin && Sequencer.RequestSelectedTrackRemoval())
            { e.Handled = true; return; }
            DeleteSelection(); e.Handled = true; return;
        }
        if (MultitrackPanel.Visibility == Visibility.Visible && modifiers.HasFlag(System.Windows.Input.ModifierKeys.Control) &&
            (key == System.Windows.Input.Key.Z || key == System.Windows.Input.Key.Y))
        {
            if (key == System.Windows.Input.Key.Y || modifiers.HasFlag(System.Windows.Input.ModifierKeys.Shift)) Redo_Click(this, new RoutedEventArgs());
            else Undo_Click(this, new RoutedEventArgs());
            e.Handled = true; return;
        }
        if (modifiers == ModifierKeys.Control && key is Key.C or Key.X or Key.V)
        {
            ExecuteEditingCommand(key == Key.C ? EditingCommandKind.Copy : key == Key.X ? EditingCommandKind.Cut : EditingCommandKind.Paste);
            e.Handled = true;
            return;
        }
        if (key == System.Windows.Input.Key.A && modifiers == System.Windows.Input.ModifierKeys.Control)
        {
            ExecuteEditingCommand(EditingCommandKind.SelectAll);
            e.Handled = true;
            return;
        }
        if (document is null) return;

        if (key == System.Windows.Input.Key.Z && modifiers.HasFlag(System.Windows.Input.ModifierKeys.Control))
        {
            if (modifiers.HasFlag(System.Windows.Input.ModifierKeys.Shift)) Redo_Click(this, new RoutedEventArgs());
            else Undo_Click(this, new RoutedEventArgs());
            e.Handled = true;
        }
        else if (key == System.Windows.Input.Key.Y && modifiers == System.Windows.Input.ModifierKeys.Control) { Redo_Click(this, new RoutedEventArgs()); e.Handled = true; }
        else if (key == System.Windows.Input.Key.Left || key == System.Windows.Input.Key.Right)
        {
            var step = key == System.Windows.Input.Key.Right ? 1 : -1;
            if (modifiers.HasFlag(System.Windows.Input.ModifierKeys.Control)) step *= 100;
            Waveform.MoveCursor(step, modifiers.HasFlag(System.Windows.Input.ModifierKeys.Shift));
            e.Handled = true;
        }
        else if (key == System.Windows.Input.Key.Home) { Waveform.SetCursor(0); e.Handled = true; }
        else if (key == System.Windows.Input.Key.End) { Waveform.SetCursor(document.FrameCount); e.Handled = true; }
    }

    private static string FormatTime(TimeSpan duration) => duration.TotalHours >= 1 ? duration.ToString(@"h\:mm\:ss\.fff") : duration.ToString(@"m\:ss\.fff");
    private static string ChannelText(int channels) => channels == 1 ? "Mono" : channels == 2 ? "Stereo" : $"{channels} Kanäle";

    internal MultitrackProject CurrentMultitrackProject => multitrack;
    internal ProjectWorkspace SharedProjectWorkspace => projectWorkspace;
}
