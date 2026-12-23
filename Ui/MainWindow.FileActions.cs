using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace WellenEditor;

public partial class MainWindow
{
    private TextBox? fileNameEditor;
    private TextBlock? fileNameLabel;
    private FileEntry? renamingFile;
    private bool fileRenameBusy;
    private readonly Dictionary<AudioDocument, List<TrackEffectSlot>> pendingEditEffectChains = new();

    private void FilesRename_Click(object sender, RoutedEventArgs e)
    {
        // A context menu restores focus to its owner after Click. Start editing only
        // after that focus restoration so the editor does not immediately commit.
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle, new Action(BeginFileRename));
    }

    private void FileList_RightClick(object sender, MouseButtonEventArgs e)
    {
        if (FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject)?.DataContext is FileEntry item)
            FileList.SelectedItem = item;
    }

    private static T? FindFileChild<T>(DependencyObject root) where T : FrameworkElement
    {
        if (root is T child) return child;
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
            if (FindFileChild<T>(VisualTreeHelper.GetChild(root, index)) is { } result) return result;
        return null;
    }

    private void BeginFileRename()
    {
        if (fileRenameBusy || clipEditSession is not null || FileList.SelectedItem is not FileEntry item) return;
        CancelFileRename();
        FileList.ScrollIntoView(item);
        FileList.UpdateLayout();
        if (FileList.ItemContainerGenerator.ContainerFromItem(item) is not DependencyObject container ||
            FindFileChild<TextBox>(container) is not { } editor) return;
        renamingFile = item;
        fileNameEditor = editor;
        fileNameLabel = FindFileChild<TextBlock>(container);
        if (fileNameLabel is not null) fileNameLabel.Visibility = Visibility.Collapsed;
        editor.Text = item.DisplayName;
        editor.Visibility = Visibility.Visible;
        editor.Focus();
        editor.SelectAll();
    }

    private void CancelFileRename()
    {
        var editor = fileNameEditor;
        var label = fileNameLabel;
        fileNameEditor = null;
        fileNameLabel = null;
        renamingFile = null;
        if (editor is not null) editor.Visibility = Visibility.Collapsed;
        if (label is not null) label.Visibility = Visibility.Visible;
    }

    private void FileNameEditor_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            if (!fileRenameBusy) CancelFileRename();
        }
        else if (e.Key == Key.Enter)
        {
            e.Handled = true;
            CommitFileRename();
        }
    }

    private void FileNameEditor_LostFocus(object sender, KeyboardFocusChangedEventArgs e) => CommitFileRename();

    private void CommitFileRename()
    {
        if (fileRenameBusy || fileNameEditor is not { } editor || renamingFile is not { } item) return;
        var oldName = item.Document.DisplayName;
        var name = editor.Text.Trim();
        if (string.IsNullOrWhiteSpace(name) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            name.Contains(Path.DirectorySeparatorChar) || name.Contains(Path.AltDirectorySeparatorChar))
        {
            HintText.Content = "Ungültiger Dateiname.";
            editor.Focus();
            editor.SelectAll();
            return;
        }
        fileRenameBusy = true;
        try
        {
            var source = item.Document;
            if (!string.IsNullOrWhiteSpace(source.SourcePath))
            {
                var extension = Path.GetExtension(source.SourcePath);
                var baseName = name.EndsWith(extension, StringComparison.OrdinalIgnoreCase)
                    ? name[..^extension.Length]
                    : Path.GetFileNameWithoutExtension(name);
                if (string.IsNullOrWhiteSpace(baseName)) throw new InvalidOperationException("Der Dateiname darf nicht leer sein.");
                var oldPath = Path.GetFullPath(source.SourcePath);
                var target = Path.Combine(Path.GetDirectoryName(oldPath)!, baseName + extension);
                var linkedDocuments = openDocuments.Where(doc => !ReferenceEquals(doc, source) &&
                    !string.IsNullOrWhiteSpace(doc.SourcePath) &&
                    string.Equals(Path.GetFullPath(doc.SourcePath), oldPath, StringComparison.OrdinalIgnoreCase)).ToArray();
                source.RenameSourceFile(target);
                foreach (var linked in linkedDocuments) linked.UpdateSourcePathAfterRename(target);
                if (multitrack.Tracks.Any(track => track.Clips.Any(clip => ReferenceEquals(clip.Source, source) || linkedDocuments.Contains(clip.Source))))
                    projectWorkspace.MarkDirty();
            }
            else
            {
                source.DisplayName = Path.GetExtension(name).Length == 0 ? name + ".wav" : name;
                source.MarkModified();
            }
            CancelFileRename();
            RefreshFileList();
            RefreshDocumentTabs();
            RefreshEditingContext();
            HintText.Content = oldName == item.Document.DisplayName ? "Dateiname unverändert." : $"Datei umbenannt: {item.Document.DisplayName}";
        }
        catch (Exception exception)
        {
            HintText.Content = "Umbenennen nicht möglich: " + exception.Message;
            editor.ToolTip = exception.Message;
            editor.Focus();
            editor.SelectAll();
        }
        finally { fileRenameBusy = false; }
    }

    private void EditToMultitrack_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(EditToMultitrackAsync, nameof(EditToMultitrack_Click), this);

    private async Task EditToMultitrackAsync()
    {
        if (!await CompleteClipBeforeMediaActionAsync() || !ProjectIoAvailable()) return;
        var sources = FileList.SelectedItems.OfType<FileEntry>().Select(entry => entry.Document).Distinct().ToArray();
        if (sources.Length == 0) return;
        if (!await EnsureImportProjectAsync()) return;
        var project = multitrack;
        try
        {
            if (!await StopForProjectAsync() || !ReferenceEquals(project, multitrack)) return;
            ImportDocuments(sources, null, CurrentInsertFrame);
            MultitrackView_Click(this, new RoutedEventArgs());
            HintText.Content = sources.Length == 1
                ? UiLocalization.T($"'{sources[0].DisplayName}' als neue Audiospur übernommen.", $"Added '{sources[0].DisplayName}' as a new audio track.")
                : UiLocalization.T($"{sources.Length} ausgewählte Dateien als eigene Audiospuren übernommen.", $"Added {sources.Length} selected files as separate audio tracks.");
        }
        catch (Exception exception)
        {
            AppDialog.ShowWarning(this, exception.Message, UiLocalization.T("Dateien ins Mehrspurprojekt übernehmen", "Add Files to Multitrack Project"));
        }
    }

    private void EditEffectRack_Click(object sender, RoutedEventArgs e) => OpenEditViewEffectRack();

    private void AddVstEffectToEditRack(Vst3EffectDescriptor descriptor, bool openRack = false)
    {
        if (document is not { FrameCount: > 0 } target)
        {
            AppDialog.ShowInfo(this, UiLocalization.T("Bitte zuerst eine Audiodatei öffnen.", "Please open an audio file first."), UiLocalization.T("EditView-Effektkette", "EditView Effect Chain"));
            return;
        }
        if (!pendingEditEffectChains.TryGetValue(target, out var slots))
            pendingEditEffectChains[target] = slots = new List<TrackEffectSlot>();
        slots.Add(TrackEffectSlot.ForVst(descriptor));
        RefreshVstEffectStatus();
        HintText.Content = UiLocalization.T($"'{descriptor.DisplayName}' zur EditView-Effektkette hinzugefügt. Noch nicht gerendert.", $"Added '{descriptor.DisplayName}' to the EditView effect chain. Not yet rendered.");
        if (openRack) OpenEditViewEffectRack();
    }

    private void OpenEditViewEffectRack()
    {
        if (document is not { FrameCount: > 0 } target || MultitrackPanel.Visibility == Visibility.Visible) return;
        StopPlayback();
        StopPreview();
        var selection = Waveform.GetSelection();
        var start = selection?.StartSample ?? 0;
        var frames = selection?.Length ?? target.FrameCount;
        if (frames <= 0) return;
        var dry = target.Samples.AsSpan(start * target.Channels, frames * target.Channels).ToArray();
        var effects = pendingEditEffectChains.TryGetValue(target, out var queued)
            ? queued.ToList()
            : target.LastAppliedEffectSlots.ToList();
        var bypass = false;
        AudioDocument? previewDocument = null;

        IReadOnlyList<TrackEffectSlot> GetNewEffectSlots()
        {
            var applied = target.LastAppliedEffectSlots;
            if (applied.Count == 0) return effects;
            if (effects.Count >= applied.Count && EffectSlotsMatch(effects.Take(applied.Count), applied))
                return effects.Skip(applied.Count).ToArray();
            throw new InvalidOperationException("Diese Effektkette wurde bereits in die Audiodatei gerendert. Für Änderungen an vorhandenen Effekten zuerst Rückgängig ausführen; danach lässt sich die Kette mit den gespeicherten Slots erneut anwenden.");
        }

        float[] RenderCurrentChain() => EditViewEffectChainRenderer.Render(dry, target.Channels, target.SampleRate, GetNewEffectSlots(), bypass);
        void SetEffects(IEnumerable<TrackEffectSlot> next)
        {
            effects = next.ToList();
            if (effects.Count == 0) pendingEditEffectChains.Remove(target);
            else pendingEditEffectChains[target] = effects.ToList();
            RefreshVstEffectStatus();
        }
        void SetBypass(bool value) => bypass = value;
        void PreviewPublish()
        {
            previewDocument?.Dispose();
            previewDocument = AudioDocument.FromSamples(RenderCurrentChain(), target.Channels, target.SampleRate, target.DisplayName + " (Effektvorschau)");
        }
        void StopRackPreview()
        {
            if (ReferenceEquals(playbackDocument, previewDocument)) StopPlayback();
        }
        void Publish()
        {
            if (!openDocuments.Contains(target) && !ReferenceEquals(clipEditSession?.WorkingDocument, target))
                throw new InvalidOperationException("Die Audiodatei ist nicht mehr geöffnet.");
            if (bypass || !effects.Any(effect => effect.Enabled))
            {
                HintText.Content = "Die Effektkette ist umgangen oder enthält keine aktiven Effekte; die WAV blieb unverändert.";
                return;
            }
            var newSlots = GetNewEffectSlots();
            if (newSlots.Count == 0 || !newSlots.Any(effect => effect.Enabled))
            {
                HintText.Content = "Diese Effektkette ist bereits gerendert. Für einen neuen Undo-Schritt zuerst einen weiteren Effekt hinzufügen.";
                return;
            }
            var rendered = RenderCurrentChain();
            var names = string.Join(" → ", effects.Select(EffectSlotDisplayName));
            var renderedNames = string.Join(" → ", newSlots.Select(EffectSlotDisplayName));
            target.ReplaceFrames(start, rendered, frames, "Effektkette: " + renderedNames);
            target.MarkEffectChainApplied(renderedNames, effects);
            pendingEditEffectChains[target] = effects.ToList();
            RefreshAfterEdit(start);
            RefreshFileList();
            HintText.Content = $"Effektkette in '{target.DisplayName}' gerendert: {renderedNames}. Undo macht den ganzen Schritt rückgängig; die Slots bleiben im Rack erhalten.";
        }

        var window = new TrackEffectsWindow(this, UiLocalization.T("EditView-Effektkette · ", "EditView Effect Chain · ") + target.DisplayName, effects,
            SetEffects, bypass, SetBypass, target.SampleRate, Publish,
            () =>
            {
                if (previewDocument is null) throw new InvalidOperationException("Die Effektvorschau konnte nicht vorbereitet werden.");
                StartPlayback(0, previewDocument.FrameCount, previewDocument);
            },
            StopRackPreview, vstEffects,
            livePreview: plugin =>
            {
                if (plugin is null) StopPreview();
                else StartLiveVstPreview(plugin);
            },
            previewPublish: PreviewPublish, closeAfterApply: true);
        try { window.ShowDialog(); }
        finally
        {
            StopRackPreview();
            previewDocument?.Dispose();
            RefreshVstEffectStatus();
        }
    }

    private static string EffectSlotDisplayName(TrackEffectSlot slot) => slot.Vst?.DisplayName ?? NativeEffects.DisplayName(slot.Kind);

    private static bool EffectSlotsMatch(IEnumerable<TrackEffectSlot> left, IEnumerable<TrackEffectSlot> right)
    {
        var first = left.ToArray();
        var second = right.ToArray();
        return first.Length == second.Length && first.Zip(second).All(pair => pair.First.Id == pair.Second.Id &&
            pair.First.Kind == pair.Second.Kind && pair.First.Enabled == pair.Second.Enabled &&
            pair.First.Settings == pair.Second.Settings &&
            string.Equals(pair.First.Vst?.Path, pair.Second.Vst?.Path, StringComparison.OrdinalIgnoreCase) &&
            pair.First.Vst?.ClassInfo.ClassId == pair.Second.Vst?.ClassInfo.ClassId &&
            ((pair.First.VstState is null && pair.Second.VstState is null) ||
             (pair.First.VstState is not null && pair.Second.VstState is not null && pair.First.VstState.AsSpan().SequenceEqual(pair.Second.VstState))));
    }

    private void RefreshVstEffectStatus()
    {
        if (VstEffectStatusPanel is null) return;
        if (document is null || MultitrackPanel.Visibility == Visibility.Visible)
        {
            VstEffectStatusPanel.Visibility = Visibility.Collapsed;
            return;
        }

        VstEffectStatusPanel.Visibility = Visibility.Visible;
        var pieces = new List<string>();
        if (document.AppliedEffectChains.Count > 0)
            pieces.Add(UiLocalization.T("Gerendert: ", "Rendered: ") + string.Join(" | ", document.AppliedEffectChains));
        if (pendingEditEffectChains.TryGetValue(document, out var pending) && pending.Count > 0 &&
            !EffectSlotsMatch(pending, document.LastAppliedEffectSlots))
            pieces.Add(UiLocalization.T("Effektkette: ", "Effect chain: ") + string.Join(" → ", pending.Select(EffectSlotDisplayName)));
        if (pieces.Count == 0) pieces.Add(UiLocalization.T("Keine Effekte angewendet", "No effects applied"));
        VstEffectStatusText.Text = string.Join("   •   ", pieces);
        VstEffectStatusText.ToolTip = VstEffectStatusText.Text + UiLocalization.T("\nÜbernehmen rendert die gesamte Effektkette als einen Undo-Schritt.", "\nApply renders the entire effect chain as one Undo step.");
        EditEffectRackButton.Content = pendingEditEffectChains.TryGetValue(document, out var queuedEffects) && queuedEffects.Count > 0
            ? UiLocalization.T("Effektkette bearbeiten…", "Edit Effect Chain…")
            : UiLocalization.T("Effekte hinzufügen…", "Add Effects…");
    }

    private void UpdateFileTransferButton()
    {
        if (EditToMultitrackButton is null) return;
        EditToMultitrackButton.Visibility = MultitrackPanel.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        EditToMultitrackButton.IsEnabled = FileList.SelectedItems.Count > 0 && clipEditSession is null;
    }
}