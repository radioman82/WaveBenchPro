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
    private async Task OpenClipEditorAsync(MultitrackTrack track, MultitrackClip clip)
    {
        if (clipEditSession is not null) { HintText.Content = UiLocalization.GetResource("Ui_PleaseApplyDiscardCurrent"); return; }
        if (!ProjectIoAvailable()) return;
        var project = multitrack;
        var position = Sequencer.PositionSeconds;
        CaptureProjectView();
        try
        {
            if (!await StopForProjectAsync()) return;
            var session = await RunProjectIoAsync(token => ClipEditSession.OpenAsync(project, track, clip, token));
            if (!ReferenceEquals(project, multitrack)) { session.Dispose(); return; }
            clipSessionPreviousDocument = document;
            clipSessionVerticalOffset = Sequencer.VerticalOffset;
            clipEditSession = session;
            clipWorkflowDocuments.Add(session.OriginalSource); clipWorkflowDocuments.Add(session.WorkingDocument);
            if (!openDocuments.Contains(session.WorkingDocument))
            {
                var originalIndex = openDocuments.IndexOf(session.OriginalSource);
                if (originalIndex >= 0) openDocuments.Insert(originalIndex, session.WorkingDocument);
            }
            ActivateDocument(session.WorkingDocument);
            EditView_Click(this, new RoutedEventArgs());
            var sourceFrame = (int)Math.Clamp(Math.Round((position * project.SampleRate - clip.StartFrame) / clip.DurationScale * clip.Source.SampleRate / project.SampleRate), 0, session.WorkingDocument.FrameCount);
            Waveform.SetCursor(sourceFrame);
            if (project.SelectionStart is { } selectionStart && project.SelectionEnd is { } selectionEnd && selectionEnd > selectionStart)
            {
                int Map(long frame) => (int)Math.Clamp(Math.Round((frame - clip.StartFrame) / clip.DurationScale * clip.Source.SampleRate / project.SampleRate), 0, session.WorkingDocument.FrameCount);
                if (Map(selectionEnd) > Map(selectionStart)) Waveform.SetSelection(Map(selectionStart), Map(selectionEnd));
            }
            ClipEditLabel.Text = clip.DisplayName;
            ClipEditBar.Visibility = Visibility.Visible;
            RefreshEditingContext();
            HintText.Content = UiLocalization.GetResource("Ui_EditingClipBackMultitrack");
        }
        catch (OperationCanceledException) { HintText.Content = UiLocalization.GetResource("Ui_OpeningClipEditCancelled"); }
        catch (Exception exception) { AppDialog.ShowWarning(this, exception.Message, UiLocalization.GetResource("MainWindow_EditClip")); }
    }

    private void ApplyClipEdit_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(() => ResolveClipSessionAsync(true, true), nameof(ApplyClipEdit_Click), this);
    private void DiscardClipEdit_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(() => ResolveClipSessionAsync(false, true), nameof(DiscardClipEdit_Click), this);
    private void ContinueClipEdit_Click(object sender, RoutedEventArgs e) => HintText.Content = UiLocalization.GetResource("Ui_ContinueEditingChangesNot");

    private async Task<bool> ResolveClipSessionAsync(bool? apply, bool returnToMultitrack)
    {
        var session = clipEditSession;
        if (session is null) return true;
        if (!ProjectIoAvailable()) return false;
        if (apply is null && session.HasChanges)
        {
            var choice = AppDialog.ConfirmYesNoCancel(this, UiLocalization.GetResource("MainWindow_ApplyClipEditsYes"), UiLocalization.GetResource("MainWindow_EditClip"));
            if (choice == MessageBoxResult.Cancel) return false;
            apply = choice == MessageBoxResult.Yes;
        }
        try
        {
            if (!await StopForProjectAsync() || !ReferenceEquals(clipEditSession, session)) return false;
            var changed = apply == true && session.Apply(multitrack);
            if (changed) multitrackDirty = true;
            var working = session.WorkingDocument;
            clipEditSession = null; ClipEditBar.Visibility = Visibility.Collapsed;
            if (!session.WasApplied) openDocuments.Remove(working);
            else
            {
                projectManagedDocuments.Add(working);
                if (!multitrack.Tracks.Any(track => track.Clips.Any(clip => ReferenceEquals(clip.Source, session.OriginalSource))))
                {
                    openDocuments.Remove(session.OriginalSource);
                    projectWorkspace.RetireDocument(session.OriginalSource);
                }
            }
            session.Dispose();
            session.RestoreView(multitrack);
            loopPlaybackEnabled = multitrack.LoopPlaybackEnabled; LoopButton.IsChecked = loopPlaybackEnabled;
            loopStartFrame = multitrack.LoopStartFrame; loopFrameCount = multitrack.LoopFrameCount;
            document = session.WasApplied ? working : clipSessionPreviousDocument is { } previous && openDocuments.Contains(previous) ? previous : openDocuments.FirstOrDefault();
            clipSessionPreviousDocument = null;
            if (document is not null) ActivateDocument(document);
            else Waveform.SetAudio(Array.Empty<float>(), 1, 44100);
            selectedTrack = multitrack.Tracks.FirstOrDefault(track => track.Id == session.TrackId);
            RefreshMultitrack();
            Sequencer.SetProject(multitrack, restoreView: true);
            var selected = selectedTrack?.Clips.FirstOrDefault(clip => clip.Id == session.ClipId);
            if (selectedTrack is not null) Sequencer.SelectTrack(selectedTrack, selected);
            RefreshFileList(); RefreshDocumentTabs();
            if (returnToMultitrack)
            {
                MultitrackView_Click(this, new RoutedEventArgs());
                session.RestoreView(multitrack);
                Sequencer.SetProject(multitrack, restoreView: true);
                if (selectedTrack is not null) Sequencer.SelectTrack(selectedTrack, selected);
                Sequencer.RestoreVerticalOffset(clipSessionVerticalOffset);
            }
            HintText.Content = changed ? "Clipbearbeitung als ein Projektschritt übernommen. Andere Platzierungen bleiben unverändert." : "Zurück in Mehrspur; der ursprüngliche Clip blieb unverändert.";
            return true;
        }
        catch (Exception exception)
        { AppDialog.ShowWarning(this, exception.Message, UiLocalization.GetResource("MainWindow_ApplyClip")); return false; }
    }

    private void EditView_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(EditViewAsync, nameof(EditView_Click), this);

    private async Task EditViewAsync()
    {
        if (isMidiTrackRecording || midiFinalizing) { HintText.Content = UiLocalization.GetResource("Ui_PleaseStopLiveRecording"); return; }
        DisposeLiveTrackInstrument();
        StopPlayback();
        if (clipEditSession is null && MultitrackPanel.Visibility == Visibility.Visible && Sequencer.ActiveTrack is { } editTrack && editTrack.Clips.Count > 0)
        {
            await OpenClipEditorAsync(editTrack, Sequencer.ActiveClip ?? editTrack.Clips.Last());
            return;
        }
        if (document == null && DisplayedDocuments.Count > 0)
        {
            var targetIndex = Math.Clamp(FileList.SelectedIndex >= 0 ? FileList.SelectedIndex : 0, 0, DisplayedDocuments.Count - 1);
            await ActivateStandaloneAsync(DisplayedDocuments[targetIndex]);
        }
        else if (document != null)
        {
            await ActivateStandaloneAsync(document);
        }
        ShowEditView();
    }

    private void ShowEditView()
    {
        EditorPanel.Visibility = Visibility.Visible;
        MultitrackPanel.Visibility = Visibility.Collapsed;
        RefreshFileList();
        EditViewButton.Style = (Style)FindResource("ViewTabActiveButton");
        MultitrackViewButton.Style = (Style)FindResource("TabSelectButton");
        Waveform.InvalidateVisual();
        UpdateSelectionText();
        RefreshEditingContext();
        UpdateUndoRedoState();
    }

    private void MultitrackView_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(MultitrackViewAsync, nameof(MultitrackView_Click), this);

    private async Task MultitrackViewAsync()
    {
        if (clipEditSession is not null) { await ResolveClipSessionAsync(true, true); return; }
        StopPlayback();
        EditorPanel.Visibility = Visibility.Collapsed;
        MultitrackPanel.Visibility = Visibility.Visible;
        EditViewButton.Style = (Style)FindResource("TabSelectButton");
        MultitrackViewButton.Style = (Style)FindResource("ViewTabActiveButton");
        RefreshMultitrack();
        RefreshFileList();
        RefreshEditingContext();
        UpdateUndoRedoState();
        if (!isPlaying && !preparingMultitrack) ArmLiveTrackInstrument();
    }

    private async Task ActivateStandaloneAsync(AudioDocument candidate)
    {
        if (ReferenceEquals(clipEditSession?.WorkingDocument, candidate)) return;
        if (clipEditSession is not null && !await ResolveClipSessionAsync(true, false))
        {
            RefreshFileList();
            return;
        }
        if (!multitrack.Tracks.Any(t => t.Clips.Any(c => ReferenceEquals(c.Source, candidate))))
        { ActivateDocument(candidate); return; }
        var placement = multitrack.Tracks.SelectMany(track => track.Clips.Select(clip => (track, clip)))
            .FirstOrDefault(pair => ReferenceEquals(pair.clip, Sequencer.ActiveClip) && ReferenceEquals(pair.clip.Source, candidate));
        if (placement.clip is null) placement = multitrack.Tracks.SelectMany(track => track.Clips.Select(clip => (track, clip)))
            .First(pair => ReferenceEquals(pair.clip.Source, candidate));
        await OpenClipEditorAsync(placement.track, placement.clip);
    }

    private void RefreshEditingContext()
    {
        if (EditingContextText is null || ProjectContextText is null) return;
        RefreshSidebar();
        var changed = document?.IsModified == true
            ? UiLocalization.GetResource("MainWindow_Modified")
            : UiLocalization.GetResource("MainWindow_Unchanged");
        var track = clipEditSession is null ? selectedTrack : multitrack.Tracks.FirstOrDefault(t => t.Id == clipEditSession.TrackId);
        var clip = clipEditSession is null ? Sequencer.ActiveClip : track?.Clips.FirstOrDefault(c => c.Id == clipEditSession.ClipId);
        var projectName = multitrack.Name == "Unbenanntes Projekt"
            ? UiLocalization.GetResource("MainWindow_UntitledProject")
            : multitrack.Name;
        EditingContextText.Text = clipEditSession is null
            ? UiLocalization.GetResource("MainWindow_StandaloneFile") + (document?.DisplayName ?? UiLocalization.GetResource("MainWindow_NoFile")) + changed
            : UiLocalization.Format("MainWindow_EditClip_2", projectName, track?.Name, changed);
        EditingContextText.ToolTip = clipEditSession is null ? document?.SourcePath : UiLocalization.Format("MainWindow_ProjectTrackClipSource", multitrack.Id, clipEditSession.TrackId, clipEditSession.ClipId, clipEditSession.OriginalSource.DisplayName);
        ProjectContextText.Text = projectName + (multitrackDirty ? " *" : "");
        ProjectContextText.ToolTip = ProjectContextText.Text;
        UpdateFileTransferButton();
        if (EditEmptyOverlay is not null)
            EditEmptyOverlay.Visibility = document is null ? Visibility.Visible : Visibility.Collapsed;
        if (MultitrackEmptyOverlay is not null)
            MultitrackEmptyOverlay.Visibility = multitrack.Tracks.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (EditEffectRackButton is not null) EditEffectRackButton.IsEnabled = document is { FrameCount: > 0 };
        RefreshVstEffectStatus();
    }

    private void FileList_PreviewMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e) =>
        BeginFileListDrag(FileList, e, DisplayedDocuments);

    private void OtherOpenFilesList_PreviewMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e) =>
        BeginFileListDrag(OtherOpenFilesList, e, IndependentDocuments());

    private void OtherOpenFilesList_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e) =>
        UiAsyncRunner.FireAndForget(() => OtherOpenFilesListDoubleClickAsync(e), nameof(OtherOpenFilesList_MouseDoubleClick), this);

    private async Task OtherOpenFilesListDoubleClickAsync(System.Windows.Input.MouseButtonEventArgs e)
    {
        var independent = IndependentDocuments();
        var item = FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject);
        var index = item is null ? -1 : OtherOpenFilesList.ItemContainerGenerator.IndexFromContainer(item);
        if (index >= 0 && index < independent.Length)
        {
            await ActivateStandaloneAsync(independent[index]);
            EditView_Click(this, new RoutedEventArgs());
        }
    }

    private void BeginFileListDrag(ListBox sourceList, System.Windows.Input.MouseButtonEventArgs e, IReadOnlyList<AudioDocument> items)
    {
        var item = FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject);
        var index = item is null ? -1 : sourceList.ItemContainerGenerator.IndexFromContainer(item);
        dragSourceDocument = index >= 0 && index < items.Count ? items[index] : null;
        dragStartPoint = e.GetPosition(FileList);
        if (dragSourceDocument is not null && MultitrackPanel.Visibility == Visibility.Visible)
        {
            if ((Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) != 0) { dragSourceDocument = null; return; }
            if (!item!.IsSelected) sourceList.SelectedIndex = index;
            draggingDocuments = sourceList.SelectedItems.OfType<FileEntry>().Select(entry => entry.Document).ToArray();
            if (draggingDocuments.Count == 0) draggingDocuments = new[] { dragSourceDocument };
            isDocumentDragging = false;
            System.Windows.Input.Mouse.Capture(this, System.Windows.Input.CaptureMode.SubTree);
            e.Handled = true;
        }
    }

    private void FileList_PreviewMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (dragSourceDocument is null || e.LeftButton != System.Windows.Input.MouseButtonState.Pressed) return;
        var distance = e.GetPosition(FileList) - dragStartPoint;
        if (Math.Abs(distance.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(distance.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        if (MultitrackPanel.Visibility != Visibility.Visible) return;
        isDocumentDragging = true;
        var target = e.GetPosition(Sequencer);
        Sequencer.UpdateDocumentDropPreview(target.X >= 0 && target.Y >= 0 && target.X < Sequencer.ActualWidth && target.Y < Sequencer.ActualHeight ? target : null);
        Cursor = System.Windows.Input.Cursors.Hand;
        HintText.Content = UiLocalization.Format("MainWindow_Drag_DropRight", dragSourceDocument.DisplayName);
    }

    private void DocumentDrag_MouseUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        var source = dragSourceDocument;
        var dragging = isDocumentDragging;
        dragSourceDocument = null;
        isDocumentDragging = false;
        Cursor = null;
        Sequencer.UpdateDocumentDropPreview(null);
        if (System.Windows.Input.Mouse.Captured == this) System.Windows.Input.Mouse.Capture(null);
        if (!dragging || source is null) return;
        var point = e.GetPosition(Sequencer);
        if (point.X >= 0 && point.Y >= 0 && point.X < Sequencer.ActualWidth && point.Y < Sequencer.ActualHeight)
        {
            if (draggingDocuments.Count > 1)
            {
                var target = Sequencer.InsertionTarget(point);
                if (multitrack.Tracks.Any(track => track.Id == target.TrackId && track.IsInstrumentTrack))
                { HintText.Content = UiLocalization.GetResource("Ui_DragAudioSamplesOnto"); return; }
                ImportDocuments(draggingDocuments, target.TrackId, target.Frame);
            }
            else Sequencer.PlaceDocument(source, point);
            draggingDocuments = Array.Empty<AudioDocument>();
            e.Handled = true;
        }
    }

    private Point vstiDragStartPoint;
    private Vst3InstrumentDescriptor? dragSourceVsti;

    private void VstInstrumentsList_PreviewMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        var item = FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject);
        dragSourceVsti = item?.DataContext as Vst3InstrumentDescriptor;
        vstiDragStartPoint = e.GetPosition(VstInstrumentsList);
    }

    private void VstInstrumentsList_PreviewMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (dragSourceVsti is null || e.LeftButton != System.Windows.Input.MouseButtonState.Pressed) return;
        var distance = e.GetPosition(VstInstrumentsList) - vstiDragStartPoint;
        if (Math.Abs(distance.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(distance.Y) < SystemParameters.MinimumVerticalDragDistance) return;

        var vsti = dragSourceVsti;
        dragSourceVsti = null;
        HintText.Content = UiLocalization.Format("MainWindow_Drag_InstrumentHint", vsti.DisplayName);
        var data = new DataObject("WaveBench.Vst3Instrument", vsti);
        DragDrop.DoDragDrop(VstInstrumentsList, data, DragDropEffects.Copy);
    }

    private void RefreshMultitrack()
    {
        Sequencer.SetProject(multitrack);
        if (MultitrackEmptyOverlay is not null)
            MultitrackEmptyOverlay.Visibility = multitrack.Tracks.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        RefreshFileList(); RefreshDocumentTabs();
        if (!BpmText.IsKeyboardFocusWithin)
            BpmText.Text = multitrack.Bpm.ToString("0.##", System.Globalization.CultureInfo.CurrentCulture);
        MultitrackInfo.Text = multitrack.Tracks.Count == 0
            ? UiLocalization.GetResource("MainWindow_NoTracksYet")
            : UiLocalization.Format("MainWindow_TrackSBPMHz", multitrack.Tracks.Count, multitrack.Bpm, multitrack.SampleRate);
        UpdateSelectionText();
        RefreshEditingContext();
        UpdateUndoRedoState();
    }

    private static T? FindAncestor<T>(DependencyObject? current) where T : DependencyObject
    {
        while (current is not null)
        {
            if (current is T match) return match;
            current = VisualTreeHelper.GetParent(current);
        }
        return null;
    }

}
