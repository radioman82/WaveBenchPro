using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace WaveBenchPro;

public partial class MainWindow
{
    private double lastBrowserWidth = 276;
    private Vst3EffectDescriptor? draggedBrowserEffect;
    private Point browserEffectStart;

    private void InitializeBrowserLayout()
    {
        lastBrowserWidth = double.IsFinite(appSettings.VstBrowserWidth) ? Math.Clamp(appSettings.VstBrowserWidth, 190, 520) : 276;
        SetBrowserVisible(appSettings.VstBrowserVisible, false);
    }
    internal void SetBrowserVisible(bool visible, bool persist = true)
    {
        if (BrowserColumn is null) return;
        if (!visible && VstBrowser.Visibility == Visibility.Visible && BrowserColumn.ActualWidth >= 190)
            lastBrowserWidth = Math.Clamp(BrowserColumn.ActualWidth, 190, 520);
        // Layout only: never SetProject, ShowAll, seek, stop, or restart playback here.
        BrowserColumn.Width = new GridLength(visible ? lastBrowserWidth : 0);
        BrowserSplitterColumn.Width = new GridLength(visible ? 8 : 0);
        VstBrowser.Visibility = BrowserSplitter.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        BrowserToggleButton.ToolTip = visible
            ? UiLocalization.GetResource("MainWindowLayout_HideVSTBrowser")
            : UiLocalization.GetResource("MainWindowLayout_ShowVSTBrowser");
        if (BrowserMenuItem is not null) BrowserMenuItem.IsChecked = visible;
        if (persist) SaveBrowserLayout();
    }
    private void SaveBrowserLayout()
    {
        var fresh = AppSettings.Load();
        fresh.VstBrowserVisible = VstBrowser.Visibility == Visibility.Visible;
        fresh.VstBrowserWidth = lastBrowserWidth;
        fresh.Save(); appSettings = fresh;
    }
    private void BrowserToggle_Click(object sender, RoutedEventArgs e) => SetBrowserVisible(VstBrowser.Visibility != Visibility.Visible);
    private void BrowserSplitter_DragCompleted(object sender, DragCompletedEventArgs e)
    {
        if (VstBrowser.Visibility != Visibility.Visible) return;
        lastBrowserWidth = Math.Clamp(BrowserColumn.ActualWidth, 190, 520);
        BrowserColumn.Width = new GridLength(lastBrowserWidth); SaveBrowserLayout();
    }
    private void BrowserSearch_TextChanged(object sender, TextChangedEventArgs e) => RefreshBrowserFilter();
    private void BrowserCategory_Changed(object sender, RoutedEventArgs e)
    {
        if (InstrumentCategoryRow is null || EffectCategoryRow is null || EffectCategory is null) return;
        InstrumentCategoryRow.Height = InstrumentCategory.IsExpanded ? new GridLength(1, GridUnitType.Star) : GridLength.Auto;
        EffectCategoryRow.Height = EffectCategory.IsExpanded ? new GridLength(1, GridUnitType.Star) : GridLength.Auto;
    }
    internal void RefreshBrowserFilter()
    {
        if (VstEffectsList is null || VstInstrumentsList is null || BrowserSearch is null) return;
        vstBrowserViewModel.FilterText = BrowserSearch.Text;
        var mutedBrush = TryFindResource("Muted") as System.Windows.Media.Brush ?? System.Windows.Media.Brushes.Gray;
        if (vstBrowserViewModel.ShouldShowInstrumentsPlaceholder)
            ReplaceItemsSource(VstInstrumentsList, new[] { new ListBoxItem { Content = UiLocalization.GetResource("MainWindowLayout_NotScannedYet"), Foreground = mutedBrush } });
        else
            ReplaceItemsSource(VstInstrumentsList, vstBrowserViewModel.GetFilteredInstruments());

        if (vstBrowserViewModel.ShouldShowEffectsPlaceholder)
            ReplaceItemsSource(VstEffectsList, new[] { new ListBoxItem { Content = UiLocalization.GetResource("MainWindowLayout_NotScannedYet"), Foreground = mutedBrush } });
        else
            ReplaceItemsSource(VstEffectsList, vstBrowserViewModel.GetFilteredEffects());
    }
    internal void RefreshSidebar()
    {
        RefreshMenuState();
        if (TrackButtons is null) return;
        ApplyLeftPaneLayout();
        RefreshGlobalTrackState();
        if (FilesRemoveButton is not null) FilesRemoveButton.IsEnabled = FileList.SelectedIndex >= 0 && FileList.SelectedIndex < DisplayedDocuments.Count;
        TrackButtons.Visibility = MultitrackPanel.Visibility == Visibility.Visible ? Visibility.Visible : Visibility.Collapsed;
        UpdateTransportTime();
    }
    private void UpdateTransportTime(double? seconds = null)
    {
        if (TransportTime is null) return;
        var value = seconds ?? (isPlaying && playbackDocument is not null
            ? CurrentAudibleFrame() / (double)playbackDocument.SampleRate
            : MultitrackPanel.Visibility == Visibility.Visible ? Sequencer.PositionSeconds
            : document is null ? 0 : Waveform.CursorSample / (double)document.SampleRate);
        var time = TimeSpan.FromSeconds(Math.Max(0, value));
        TransportTime.Text = $"{(int)time.TotalHours:00}:{time.Minutes:00}:{time.Seconds:00}.{time.Milliseconds:000}";
    }
    private void ShowEffectCatalog_Click(object sender, RoutedEventArgs e)
    {
        var show = VstBrowser.Visibility != Visibility.Visible;
        SetBrowserVisible(show);
        if (show)
        {
            RefreshBrowserFilter();
            BrowserSearch?.Focus();
            HintText.Content = UiLocalization.GetResource("Ui_VST3EffectBrowserShown");
        }
        else
        {
            HintText.Content = UiLocalization.GetResource("Ui_VST3EffectBrowserHidden");
        }
    }
    private void BrowserChooseInstrument_Click(object sender, RoutedEventArgs e)
    {
        if (MultitrackPanel.Visibility == Visibility.Visible) AddInstrument_Click(sender, e);
        else HintText.Content = UiLocalization.GetResource("Ui_AddInstrumentsMultitrackView");
    }
    private void ProjectsPlus_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu();
        var create = new MenuItem { Header = UiLocalization.GetResource("MainWindowLayout_NewMultitrackProject") }; create.Click += NewProject_Click;
        var open = new MenuItem { Header = UiLocalization.GetResource("MainWindowLayout_OpenProject") }; open.Click += OpenProject_Click;
        menu.Items.Add(create); menu.Items.Add(open); menu.PlacementTarget = (UIElement)sender; menu.IsOpen = true;
    }
    private void ProjectsMinus_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(() => ProjectsMinusAsync(sender, e), nameof(ProjectsMinus_Click), this);

    private async Task ProjectsMinusAsync(object sender, RoutedEventArgs e)
    {
        if (ProjectsList.SelectedItem is ProjectListItem item && !string.Equals(item.FullPath, multitrackProjectPath, StringComparison.OrdinalIgnoreCase))
            ProjectsListRemove_Click(sender, e);
        else await CloseSidebarProjectAsync();
    }
    private void FilesPlus_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(AddSidebarFilesAsync, nameof(FilesPlus_Click), this);
    internal async Task AddSidebarFilesAsync()
    {
        var before = openDocuments.ToHashSet();
        var multitrackMode = MultitrackPanel.Visibility == Visibility.Visible || clipEditSession is not null;
        // The Files-pane plus button adds project media as new tracks. Track-specific
        // insertion remains available through the track's own import actions.
        await ShowContextOpenAsync(null, multitrackMode ? CurrentInsertFrame : null, samplesOnly: multitrackMode);
        if (multitrackMode && openDocuments.FirstOrDefault(source => !before.Contains(source)) is { } added)
            FileList.SelectedIndex = DisplayedDocuments.ToList().IndexOf(added);
        RefreshSidebar();
    }
    private void FilesMinus_Click(object sender, RoutedEventArgs e) =>
        UiAsyncRunner.FireAndForget(() => RemoveSidebarFileAsync(), nameof(FilesMinus_Click), this);
    internal async Task<bool> RemoveSidebarFileAsync(bool? confirmed = null)
    {
        if (clipEditSession is { } pending)
        {
            var sourceAfterApply = pending.HasChanges ? pending.WorkingDocument : pending.OriginalSource;
            if (!await CompleteClipBeforeMediaActionAsync()) return false;
            FileList.SelectedIndex = DisplayedDocuments.ToList().IndexOf(sourceAfterApply);
        }
        if (!ProjectIoAvailable()) return false;
        if (FileList.SelectedIndex < 0 || FileList.SelectedIndex >= DisplayedDocuments.Count)
        { HintText.Content = UiLocalization.GetResource("Ui_PleaseSelectFileRemove"); return false; }
        var source = DisplayedDocuments[FileList.SelectedIndex];
        var used = MultitrackPanel.Visibility == Visibility.Visible && multitrack.Tracks.Any(track => track.Clips.Any(clip => ReferenceEquals(clip.Source, source)));
        if (used)
        {
            if (!(confirmed ?? AppDialog.ConfirmYesNo(this,
                UiLocalization.GetResource("MainWindowLayout_ThisFileUsedProject"),
                UiLocalization.GetResource("MainWindowLayout_RemoveProjectMedia")) == MessageBoxResult.Yes)) return false;
        }
        // Confirm save/discard before changing the project. Detach placements
        // first, then close the list entry; keep the source alive through Undo.
        if (!ConfirmDocumentClose(source)) return false;
        if (used && !await RemoveProjectMediumAsync(source)) return false;
        if (!RequestCloseDocument(source, alreadyConfirmed: true)) return false;
        RefreshSidebar();
        HintText.Content = used
            ? UiLocalization.GetResource("MainWindowLayout_PlacementsListEntryRemoved")
            : UiLocalization.GetResource("MainWindowLayout_FileClosedOriginalFile");
        return true;
    }
    private void TracksPlus_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu();
        var audio = new MenuItem { Header = UiLocalization.GetResource("MainWindowLayout_EmptyAudioTrack") }; audio.Click += AddTrack_Click;
        var instrument = new MenuItem { Header = UiLocalization.GetResource("MainWindowLayout_InstrumentTrack") }; instrument.Click += AddInstrument_Click;
        menu.Items.Add(audio); menu.Items.Add(instrument); menu.PlacementTarget = (UIElement)sender; menu.IsOpen = true;
    }
    private void TracksMinus_Click(object sender, RoutedEventArgs e)
    { if (selectedTrack is not null) UiAsyncRunner.FireAndForget(() => RemoveTrackSafelyAsync(selectedTrack.Id), nameof(TracksMinus_Click), this); }
    internal async Task<bool> RemoveTrackSafelyAsync(Guid id, bool? confirmed = null)
    {
        var track = multitrack.Tracks.FirstOrDefault(item => item.Id == id);
        if (track is null || clipEditSession is not null || !ProjectIoAvailable()) return false;
        if ((track.Clips.Count > 0 || track.IsInstrumentTrack || track.Effects.Length > 0) &&
            !(confirmed ?? AppDialog.ConfirmYesNo(this,
                UiLocalization.Format("MainWindowLayout_RemoveTrackAlongIts", track.Name),
                UiLocalization.GetResource("MainWindowLayout_RemoveTrack")) == MessageBoxResult.Yes)) return false;
        if (!await StopForProjectAsync()) return false;
        DisposeLiveTrackInstrument();
        projectWorkspace.ExecuteProject(new("remove_track", TargetId: id));
        selectedTrack = multitrack.Tracks.FirstOrDefault(); RefreshMultitrack(); return true;
    }
    private void ContextSaveAs_Click(object sender, RoutedEventArgs e)
    { if (MultitrackPanel.Visibility == Visibility.Visible) SaveProjectAs_Click(sender, e); else SaveAs_Click(sender, e); }
    private void ContextExport_Click(object sender, RoutedEventArgs e)
    { if (MultitrackPanel.Visibility == Visibility.Visible) StreamingMixdown_Click(sender, e); else Export_Click(sender, e); }

    internal async Task<bool> HandleInstrumentDropAsync(Vst3InstrumentDescriptor descriptor, Guid? targetId, bool? confirmed = null)
    {
        if (MultitrackPanel.Visibility != Visibility.Visible || !ProjectIoAvailable() || clipEditSession is not null) return false;
        var track = targetId is { } id ? multitrack.Tracks.FirstOrDefault(item => item.Id == id) : null;
        if (targetId.HasValue && track is null) return false;
        if (track is null || (!track.SupportsInstrumentSelection && track.Clips.Count == 0))
        { await AddInstrumentAsync(targetId, descriptor); return true; }
        if (!track.SupportsInstrumentSelection) { HintText.Content = UiLocalization.GetResource("Ui_DragInstrumentsOntoInstrument"); return false; }
        if (track.IsInstrumentTrack && !(confirmed ?? AppDialog.ConfirmYesNo(this,
                UiLocalization.Format("MainWindowLayout_ReplaceInstrumentMIDIExisting", track.Name, descriptor.Name),
                UiLocalization.GetResource("MainWindowLayout_SwitchInstrument")) == MessageBoxResult.Yes)) return false;
        if (!await StopForProjectAsync()) return false;
        DisposeLiveTrackInstrument();

        AudioDocument? renderedDoc = null;
        if (track.HasMidiNotes)
        {
            try
            {
                var notes = Vst3OfflineRenderer.ParseCustomNotes(track.InstrumentCustomNotes!, track.InstrumentBpm ?? multitrack.Bpm, out var parsedDur);
                if (notes.Count > 0)
                {
                    var sampleRate = multitrack.SampleRate > 0 ? multitrack.SampleRate : 44100;
                    var totalDuration = (float)Math.Max(parsedDur, notes.Max(n => n.StartSeconds + n.DurationSeconds) + 0.5);
                    HintText.Content = $"Rendere MIDI-Spur '{track.Name}' mit '{descriptor.Name}' …";
                    var samples = await RunStaAsync(() =>
                    {
                        var module = Vst3ModulePool.GetOrLoad(descriptor.Path);
                        var classInfo = Vst3EffectCatalog.ResolveClassInfo(module, descriptor.ClassInfo.ClassId);
                        using var plugin = module.CreatePlugin(classInfo, sampleRate, 1024);
                        var rendered = Vst3OfflineRenderer.RenderInstrumentNotes(plugin, sampleRate, notes, totalDuration, bpm: track.InstrumentBpm ?? multitrack.Bpm, midiChannel: 0);
                        Vst3OfflineRenderer.NormalizePeak(rendered);
                        return rendered;
                    });
                    renderedDoc = AudioDocument.FromSamples(samples, 2, sampleRate, $"{track.Name} ({descriptor.Name}).wav");
                }
            }
            catch (Exception ex)
            {
                AppDialog.ShowWarning(this,
                    $"Das VST3-Instrument '{descriptor.Name}' wurde zugewiesen, konnte die MIDI-Spur aber nicht automatisch rendern:\n{ex.Message}",
                    UiLocalization.GetResource("MainWindowLayout_SwitchInstrument"));
            }
        }

        projectWorkspace.ExecuteProject(new("replace_instrument", TargetId: track.Id, Payload: new ProjectWorkspace.AssignInstrumentPayload(descriptor, renderedDoc)));
        if (renderedDoc is not null && !openDocuments.Contains(renderedDoc)) openDocuments.Add(renderedDoc);
        selectedTrack = track; RefreshMultitrack(); RefreshFileList(); RefreshDocumentTabs();
        Sequencer.SelectTrack(track, track.Clips.LastOrDefault());
        HintText.Content = renderedDoc is not null
            ? $"Instrument '{descriptor.Name}' für MIDI-Spur '{track.Name}' zugewiesen und neu gerendert."
            : UiLocalization.GetResource("Ui_InstrumentSwitchedMIDIAudio");
        return true;
    }
    private async Task ChooseTrackInstrumentAsync(MultitrackTrack track)
    {
        var chosen = ChooseInstruments();
        if (chosen.Count == 0) return;
        if (chosen.Count != 1) { HintText.Content = UiLocalization.GetResource("Ui_SelectExactlyOneInstrument"); return; }
        await HandleInstrumentDropAsync(chosen[0], track.Id);
    }
    internal async Task<bool> AppendBrowserEffectAsync(Vst3EffectDescriptor descriptor, Guid? trackId, bool master)
    {
        if (MultitrackPanel.Visibility != Visibility.Visible || clipEditSession is not null || !ProjectIoAvailable()) return false;
        var track = multitrack.Tracks.FirstOrDefault(item => item.Id == trackId);
        if (!master && track is null) { HintText.Content = UiLocalization.GetResource("Ui_DragEffectOntoTrack"); return false; }
        if (!await StopForProjectAsync()) return false;
        var slot = TrackEffectSlot.ForVst(descriptor);
        if (master) projectWorkspace.ExecuteProject(new("set_master_effects", Payload: new ProjectWorkspace.SetMasterEffectsPayload(multitrack.MasterEffects.Append(slot).ToArray(), multitrack.MasterEffectsBypassed)));
        else projectWorkspace.ExecuteProject(new("set_track_effects", TargetId: track!.Id, Payload: new ProjectWorkspace.SetTrackEffectsPayload(track.Effects.Append(slot).ToArray())));
        RefreshMultitrack(); HintText.Content = UiLocalization.GetResource("Ui_EffectAddedChainUndo"); return true;
    }
    private void BrowserEffect_MouseDown(object sender, MouseButtonEventArgs e)
    {
        var item = FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject);
        draggedBrowserEffect = item?.DataContext as Vst3EffectDescriptor;
        browserEffectStart = e.GetPosition(VstEffectsList);
    }
    private void BrowserEffect_MouseMove(object sender, MouseEventArgs e)
    {
        if (draggedBrowserEffect is null || e.LeftButton != MouseButtonState.Pressed) return;
        var delta = e.GetPosition(VstEffectsList) - browserEffectStart;
        if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        var descriptor = draggedBrowserEffect; draggedBrowserEffect = null;
        DragDrop.DoDragDrop(VstEffectsList, new DataObject("WaveBench.Vst3Effect", descriptor), DragDropEffects.Copy);
    }
    private void MasterFx_DragOver(object sender, DragEventArgs e)
    { e.Effects = e.Data.GetDataPresent("WaveBench.Vst3Effect") ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; }
    private void MasterFx_Drop(object sender, DragEventArgs e)
    { e.Handled = true; if (e.Data.GetData("WaveBench.Vst3Effect") is Vst3EffectDescriptor descriptor) UiAsyncRunner.FireAndForget(() => AppendBrowserEffectAsync(descriptor, null, true), nameof(MasterFx_Drop), this); }
    private void EditorPlugin_DragOver(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent("WaveBench.Vst3Effect") && !e.Data.GetDataPresent("WaveBench.Vst3Instrument")) return;
        e.Effects = e.Data.GetDataPresent("WaveBench.Vst3Effect") && document is { FrameCount: > 0 } ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true;
    }
    private void EditorPlugin_Drop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent("WaveBench.Vst3Effect") && !e.Data.GetDataPresent("WaveBench.Vst3Instrument")) return;
        e.Handled = true;
        if (e.Data.GetData("WaveBench.Vst3Effect") is Vst3EffectDescriptor descriptor && document is { FrameCount: > 0 }) AddVstEffectToEditRack(descriptor);
        else HintText.Content = UiLocalization.GetResource("Ui_InvalidPluginTargetInstruments");
    }
}