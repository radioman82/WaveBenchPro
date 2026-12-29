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
    private void Open_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(() => ShowContextOpenAsync(
            (MultitrackPanel.Visibility == Visibility.Visible || clipEditSession is not null) &&
            selectedTrack?.IsInstrumentTrack == false ? selectedTrack.Id : null), nameof(Open_Click), this);

    private void OpenAudio(string fileName, bool switchToEditView = true)
    {
        if (clipEditSession is not null) { HintText.Content = UiLocalization.GetResource("Ui_PleaseApplyDiscardClip_2"); return; }
        var fullPath = Path.GetFullPath(fileName);
        var audioDir = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrWhiteSpace(audioDir) && !string.Equals(appSettings.LastOpenedAudioDirectory, audioDir, StringComparison.OrdinalIgnoreCase))
        {
            appSettings.LastOpenedAudioDirectory = audioDir;
            appSettings.Save();
        }
        var existing = openDocuments.FirstOrDefault(d => !string.IsNullOrWhiteSpace(d.SourcePath) &&
            string.Equals(Path.GetFullPath(d.SourcePath), fullPath, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            ActivateDocument(existing);
            if (switchToEditView) EditView_Click(this, new RoutedEventArgs());
            HintText.Content = UiLocalization.Format("MainWindow_Document_AlreadyOpen", existing.DisplayName);
            return;
        }
        try
        {
            StopPlayback();
            var loaded = AudioDocument.Load(fullPath);
            var stem = Path.GetFileNameWithoutExtension(fullPath);
            if (stem.Length == 64 && stem.All(Uri.IsHexDigit))
            {
                var friendly = TryResolveLibraryDisplayName(fullPath, stem);
                if (!string.IsNullOrWhiteSpace(friendly)) loaded.DisplayName = friendly;
            }
            openDocuments.Add(loaded);
            ActivateDocument(loaded);
            RecordRecentAudio(fullPath);
            if (switchToEditView) EditView_Click(this, new RoutedEventArgs());
            HintText.Content = UiLocalization.Format("MainWindow_AudioLoadedDragMouse", loaded.DisplayName);
        }
        catch (Exception exception) { AppDialog.ShowError(this, UiLocalization.Format("MainWindow_TheFileCouldNot", exception.Message), UiLocalization.GetResource("MainWindow_OpenFile")); }
    }

    private string? TryResolveLibraryDisplayName(string fullPath, string hash)
    {
        try
        {
            var parent1 = Path.GetDirectoryName(fullPath);
            var parent2 = parent1 is null ? null : Path.GetDirectoryName(parent1);
            var parent3 = parent2 is null ? null : Path.GetDirectoryName(parent2);
            var candidates = new[] { parent2, parent3, appSettings.SampleLibrary?.LocalPath }
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Distinct(StringComparer.OrdinalIgnoreCase);

            foreach (var rootDir in candidates)
            {
                var metaPath = Path.Combine(rootDir!, "Knowledge", "InstrumentCatalog", $"{hash}.json");
                if (!File.Exists(metaPath)) continue;
                using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(metaPath));
                if (doc.RootElement.TryGetProperty("source", out var src) &&
                    src.ValueKind == System.Text.Json.JsonValueKind.Object &&
                    src.TryGetProperty("fileName", out var fn) &&
                    fn.GetString() is { Length: > 0 } fileName)
                    return fileName;
                if (doc.RootElement.TryGetProperty("relativePath", out var rel) &&
                    rel.GetString() is { Length: > 0 } relPath)
                {
                    var relName = Path.GetFileName(relPath);
                    if (!string.Equals(Path.GetFileNameWithoutExtension(relName), hash, StringComparison.OrdinalIgnoreCase))
                        return relName;
                }
                if (doc.RootElement.TryGetProperty("origin", out var origin) &&
                    origin.GetString() is { Length: > 0 } originName &&
                    originName != "unknown" && originName != "export")
                    return $"{originName}_{hash[..8]}.wav";
            }
        }
        catch (Exception ex) { AppDialog.TraceCatch(ex, "ResolveLibraryDisplayName"); }
        return null;
    }

    private void EditorPanel_DragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;
            e.Handled = true;
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }
    }

    private void EditorPanel_Drop(object sender, DragEventArgs e) =>
        UiAsyncRunner.FireAndForget(() => EditorPanelDropAsync(e), nameof(EditorPanel_Drop), this);

    private async Task EditorPanelDropAsync(DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
        {
            e.Handled = true;
            await OpenContextFilesAsync(files);
        }
    }

    private void ActivateDocument(AudioDocument documentToActivate)
    {
        if (clipEditSession is not null && !ReferenceEquals(clipEditSession.WorkingDocument, documentToActivate))
        { HintText.Content = UiLocalization.GetResource("Ui_PleaseApplyDiscardClip_2"); RefreshFileList(); return; }
        if (!openDocuments.Contains(documentToActivate)) openDocuments.Add(documentToActivate);
        isActivatingDocument = true;
        StopPlayback();
        document = documentToActivate;
        documentToActivate.PeakCacheReady -= Document_PeakCacheReady;
        documentToActivate.PeakCacheReady += Document_PeakCacheReady;
        documentToActivate.SpectrogramReady -= Document_SpectrogramReady;
        documentToActivate.SpectrogramReady += Document_SpectrogramReady;
        if (documentToActivate.IsStreaming)
            Waveform.SetStreamingPreview(documentToActivate.WaveformSamples, documentToActivate.Channels, documentToActivate.SampleRate, documentToActivate.FrameCount);
        else
            Waveform.SetAudio(documentToActivate.Samples, documentToActivate.Channels, documentToActivate.SampleRate);
        Waveform.SetPeakCache(documentToActivate.PeakCache);
        Waveform.SetSpectrogram(documentToActivate.Spectrogram);
        Waveform.SetMarkers(documentToActivate.Markers);
        Waveform.ShowAll();
        if (SpectrogramMenuItem.IsChecked) documentToActivate.RequestSpectrogram();
        RefreshDocumentTabs();
        RefreshDocumentInfo();
        RefreshFileList();
        UpdateSelectionText();
        UpdateUndoRedoState();
        isActivatingDocument = false;
        RefreshEditingContext();
    }

    private void RefreshDocumentInfo()
    {
        RefreshEditingContext();
        if (document is null)
        {
            DurationText.Text = UiLocalization.GetResource("MainWindow_Length000000");
            FormatText.Text = UiLocalization.GetResource("MainWindow_RateChannels");
            ViewRangeText.Text = "0:00.000 – 0:00.000";
            return;
        }
        DurationText.Text = UiLocalization.Format("MainWindow_Length", FormatTime(document.Duration));
        FormatText.Text = $"{document.SampleRate:N0} Hz · {ChannelText(document.Channels)} · 32-bit float";
        ViewRangeText.Text = $"0:00.000 – {FormatTime(document.Duration)}";
    }

    private static void ReplaceItemsSource(System.Windows.Controls.ListBox list, System.Collections.IEnumerable source)
    {
        list.ItemsSource = null;
        list.Items.Clear();
        list.ItemsSource = source;
    }

    private static void ReplaceItemsSource(System.Windows.Controls.ItemsControl itemsControl, System.Collections.IEnumerable source)
    {
        itemsControl.ItemsSource = null;
        itemsControl.Items.Clear();
        itemsControl.ItemsSource = source;
    }

    private readonly HashSet<AudioDocument> clipWorkflowDocuments = new();
    private IReadOnlyList<AudioDocument> DisplayedDocuments => VisibleDocuments();
    private readonly HashSet<AudioDocument> projectManagedDocuments = new();

    private void RefreshDocumentTabs()
    {
        ReplaceItemsSource(DocumentTabs, DisplayedDocuments.Select(d => new DocumentTabItem(d, ReferenceEquals(d, document))).ToList());
    }

    private void RefreshFileList()
    {
        isRefreshingFileList = true;
        var displayItems = DisplayedDocuments.Select(d => new FileEntry(d)).ToList();
        if (displayItems.Count == 0)
            ReplaceItemsSource(FileList, new[] { new ListBoxItem { Content = UiLocalization.GetResource("MainWindow_NoFileOpen"), Foreground = TryFindResource("Muted") as Brush ?? Brushes.Gray, IsHitTestVisible = false } });
        else
            ReplaceItemsSource(FileList, displayItems);
        var currentIndex = document is null ? -1 : DisplayedDocuments.ToList().IndexOf(document);
        if (currentIndex >= 0 && currentIndex < displayItems.Count) FileList.SelectedIndex = currentIndex;
        RefreshOtherOpenFiles();
        RefreshDocumentTabs();
        isRefreshingFileList = false;
        RefreshEditingContext();
    }

    private void NewDocument_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(NewDocumentAsync, nameof(NewDocument_Click), this);

    private async Task NewDocumentAsync()
    {
        if (!await ResolveClipSessionAsync(true, false)) return;
        var name = UiLocalization.Format("MainWindow_UntitledWav", nextUntitledNumber++);
        var newDoc = AudioDocument.CreateEmpty(2, 44100, name);
        openDocuments.Add(newDoc);
        ActivateDocument(newDoc);
        ShowEditView();
        HintText.Content = UiLocalization.Format("MainWindow_Document_NewCreated", name);
    }

    private void NewFromSelection_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(NewFromSelectionAsync, nameof(NewFromSelection_Click), this);

    private async Task NewFromSelectionAsync()
    {
        if (MultitrackPanel.Visibility == Visibility.Visible) return;
        if (document is null || Waveform.GetSelection() is not Selection selection || selection.Length <= 0)
        {
            AppDialog.ShowInfo(this, UiLocalization.GetResource("MainWindow_PleaseSelectRangeWaveform"));
            return;
        }
        StopPlayback();
        var extracted = document.Extract(selection);
        if (!await ResolveClipSessionAsync(true, false)) return;
        var newDocument = AudioDocument.FromSamples(extracted.Samples, extracted.Channels, extracted.SampleRate);
        newDocument.DisplayName = UiLocalization.Format("MainWindow_Untitled", nextUntitledNumber++);
        newDocument.MarkModified();
        openDocuments.Add(newDocument);
        ActivateDocument(newDocument);
        HintText.Content = UiLocalization.Format("MainWindow_Document_CreatedFromSelection", newDocument.DisplayName, selection.Length);
    }

    private void SplitAtCursor_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(SplitAtCursorAsync, nameof(SplitAtCursor_Click), this);

    private async Task SplitAtCursorAsync()
    {
        if (MultitrackPanel.Visibility == Visibility.Visible)
        {
            var project = multitrack;
            var track = selectedTrack;
            var splitFrame = (long)Math.Round(Sequencer.PositionSeconds * project.SampleRate);
            var clip = Sequencer.ActiveClip ?? track?.Clips.LastOrDefault(c => splitFrame > c.StartFrame && splitFrame < c.StartFrame +
                (long)Math.Round(c.SourceFrameCount * c.DurationScale * project.SampleRate / c.Source.SampleRate));
            if (track is null || clip is null || !track.Clips.Contains(clip) || splitFrame <= clip.StartFrame ||
                splitFrame >= clip.StartFrame + (long)Math.Round(clip.SourceFrameCount * clip.DurationScale * project.SampleRate / clip.Source.SampleRate))
            { HintText.Content = UiLocalization.GetResource("Ui_ClickInsideDesiredClip"); return; }
            if (!ProjectIoAvailable()) return;
            try
            {
                if (!await StopForProjectAsync() || !ReferenceEquals(project, multitrack) || !project.Tracks.Contains(track) || !track.Clips.Contains(clip)) return;
                var result = projectWorkspace.Execute(new("split", track.Id, clip.Id, Frame: splitFrame));
                foreach (var part in result.Documents) openDocuments.Add(part);
                RefreshMultitrack(); RefreshFileList(); RefreshDocumentTabs();
                Sequencer.PositionSeconds = splitFrame / (double)project.SampleRate;
                HintText.Content = UiLocalization.GetResource("Ui_ClipSplitAtCursor");
            }
            catch (Exception exception)
            { AppDialog.ShowWarning(this, exception.Message, UiLocalization.GetResource("MainWindow_SplitAtCursor")); }
            return;
        }
        if (clipEditSession is not null)
        { HintText.Content = UiLocalization.GetResource("Ui_ApplyReturnFromClip"); return; }
        if (document is null) return;
        var frame = Waveform.CursorSample;
        if (frame <= 0 || frame >= document.FrameCount)
        {
            AppDialog.ShowInfo(this, UiLocalization.GetResource("MainWindow_PleasePositionCursorInside"), UiLocalization.GetResource("MainWindow_SplitAtCursor_2"));
            return;
        }
        if (!ProjectIoAvailable() || !await StopForProjectAsync()) return;
        try
        {
            var parts = DocumentSplit.CopyAtCursor(document, frame);
            openDocuments.Add(parts.Left); openDocuments.Add(parts.Right);
            ActivateDocument(parts.Right);
            Waveform.SetCursor(0);
            HintText.Content = UiLocalization.GetResource("Ui_CreatedTwoSeparateDocuments");
        }
        catch (Exception exception)
        {
            AppDialog.ShowWarning(this, exception.Message, UiLocalization.GetResource("MainWindow_SplitFileAtCursor"));
        }
    }

    private void KeepSelection_Click(object sender, RoutedEventArgs e)
    {
        if (document is null || Waveform.GetSelection() is not Selection selection || selection.Length <= 0)
        {
            AppDialog.ShowInfo(this, UiLocalization.GetResource("MainWindow_PleaseSelectRangeWaveform"), UiLocalization.GetResource("MainWindow_TrimSelection"));
            return;
        }
        StopPlayback();
        document.Keep(selection);
        RefreshAfterEdit();
        Waveform.ShowAll();
        HintText.Content = UiLocalization.Format("MainWindow_Edit_TrimmedToSelection", selection.Length);
    }

    private void RestoreLastSelection_Click(object sender, RoutedEventArgs e)
    {
        if (Waveform.RestoreLastSelection())
            HintText.Content = UiLocalization.GetResource("Ui_LastSelectionRestored");
        else
            HintText.Content = UiLocalization.GetResource("Ui_NoPreviousSelectionRestore");
    }

    private void CloseDocument_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(CloseDocumentAsync, nameof(CloseDocument_Click), this);

    private async Task CloseDocumentAsync()
    {
        if (MultitrackPanel.Visibility == Visibility.Visible)
        {
            if (!await ConfirmProjectDiscardAsync()) return;
            if (!await StopForProjectAsync()) return;
            projectWorkspace.New();
            selectedTrack = null;
            ResetOpenDocumentsForProject();
            RefreshMultitrack();
            EditView_Click(this, new RoutedEventArgs());
            HintText.Content = UiLocalization.GetResource("Ui_ProjectClosed");
            return;
        }
        CloseDocument();
    }

    private void DocumentTab_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is DocumentTabItem item)
            UiAsyncRunner.FireAndForget(() => ActivateStandaloneAsync(item.Document), nameof(DocumentTab_Click), this);
    }

    private void DocumentTabClose_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(() => DocumentTabCloseAsync(sender), nameof(DocumentTabClose_Click), this);

    private async Task DocumentTabCloseAsync(object sender)
    {
        if ((sender as Button)?.Tag is DocumentTabItem item)
        {
            if (ReferenceEquals(clipEditSession?.WorkingDocument, item.Document)) await ResolveClipSessionAsync(true, true);
            else RequestCloseDocument(item.Document);
        }
    }

    private bool CloseDocument()
    {
        if (document is null) return true;
        return RequestCloseDocument(document);
    }

    private void FileList_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        UiAsyncRunner.FireAndForget(FileListSelectionChangedAsync, nameof(FileList_SelectionChanged), this);

    private async Task FileListSelectionChangedAsync()
    {
        RefreshSidebar();
        UpdateFileTransferButton();
        if (isRefreshingFileList || isActivatingDocument || MultitrackPanel.Visibility == Visibility.Visible) return;
        var index = FileList.SelectedIndex;
        if (index < 0 || index >= DisplayedDocuments.Count) return;
        var selected = DisplayedDocuments[index];
        if (!ReferenceEquals(selected, document)) await ActivateStandaloneAsync(selected);
    }

    private void FileList_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e) =>
        UiAsyncRunner.FireAndForget(() => FileListDoubleClickAsync(e), nameof(FileList_MouseDoubleClick), this);

    private async Task FileListDoubleClickAsync(System.Windows.Input.MouseButtonEventArgs e)
    {
        var item = FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject);
        var index = item is null ? -1 : FileList.ItemContainerGenerator.IndexFromContainer(item);
        if (index >= 0 && index < DisplayedDocuments.Count)
        {
            await ActivateStandaloneAsync(DisplayedDocuments[index]);
            EditView_Click(this, new RoutedEventArgs());
        }
    }

    private void FileListRemove_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(FileListRemoveAsync, nameof(FileListRemove_Click), this);

    private async Task FileListRemoveAsync()
    {
        var index = FileList.SelectedIndex;
        if (index < 0 || index >= openDocuments.Count) return;
        var source = openDocuments[index];
        var removeProjectClips = false; // Edit View closes documents; the project sidebar has its own removal command.
        if (removeProjectClips && (!ProjectIoAvailable() || !await StopForProjectAsync())) return;
        if (RequestCloseDocument(source, removeProjectClips))
            HintText.Content = removeProjectClips
                ? "Datei und ihre Clips aus dem Projekt entfernt. Die Originaldatei bleibt gespeichert."
                : "Datei geschlossen. Die Originaldatei bleibt gespeichert.";
    }

}
