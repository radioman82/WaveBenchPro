using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace WaveBenchPro;

/// <summary>Spurköpfe links, gemeinsame Zeitleiste rechts. Clips referenzieren Audiodokumente.</summary>
public sealed partial class SequencerView
{
    internal void CaptureProjectView()
    {
        if (project is null) return;
        var range = GetPlaybackRange();
        project.SelectionStart = range?.Start;
        project.SelectionEnd = range is null ? null : checked(range.Value.Start + range.Value.Count);
        project.CursorPosition = (long)Math.Clamp(Math.Round(positionSeconds * project.SampleRate), 0, long.MaxValue / 2);
        project.HorizontalZoom = scale.PixelsPerBeat; project.VerticalZoom = scale.VerticalScale;
        project.ViewportStart = (long)Math.Clamp(horizontal.HorizontalOffset / scale.PixelsPerSecond(project.Bpm) * project.SampleRate, 0, long.MaxValue / 2);
        project.ViewportFrames = horizontal.ViewportWidth > 0 ? (long)Math.Clamp(horizontal.ViewportWidth / scale.PixelsPerSecond(project.Bpm) * project.SampleRate, 1, long.MaxValue / 2) : null;
    }
    public double PositionSeconds
    {
        get => positionSeconds;
        set
        {
            positionSeconds = Math.Max(0, value);
            PositionChanged?.Invoke(positionSeconds);
            timeline.SetPosition(positionSeconds);
            var x = positionSeconds * timeline.PixelsPerSecond;
            var viewport = horizontal.ViewportWidth;
            if (viewport > 0 && (x < horizontal.HorizontalOffset || x > horizontal.HorizontalOffset + viewport * .8))
                horizontal.ScrollToHorizontalOffset(Math.Max(0, x - viewport * .2));
        }
    }

    internal void ResetCursorToStart()
    {
        PositionSeconds = 0;
        if (project is not null) project.CursorPosition = 0;
    }
    public void ZoomHorizontal(double factor)
    {
        if (project is null) return;
        var beatAtLeft = scale.XToBeat(horizontal.HorizontalOffset);
        scale.ZoomHorizontal(factor);
        UpdateExtent();
        horizontal.ScrollToHorizontalOffset(scale.BeatToX(beatAtLeft));
        ViewChanged?.Invoke();
    }
    public void ZoomVertical(double factor)
    {
        scale.ZoomVertical(factor);
        if (project is not null) SetProject(project);
        ViewChanged?.Invoke();
    }

    public void ResetHorizontalZoom()
    {
        ZoomToFit();
    }

    public void ZoomToFit()
    {
        if (project is null) return;
        var viewport = horizontal.ViewportWidth > 0 ? horizontal.ViewportWidth : ActualWidth - 160;
        if (viewport <= 50) return;
        var totalBeats = project.TimelineFrames / (double)project.FramesPerBeat;
        if (totalBeats <= 0) totalBeats = 16;
        var targetPixelsPerBeat = Math.Clamp((viewport - 40) / totalBeats, 0.1, 256);
        scale.SetPixelsPerBeat(targetPixelsPerBeat);
        UpdateExtent();
        horizontal.ScrollToHorizontalOffset(0);
        ViewChanged?.Invoke();
    }

    public void ResetVerticalZoom()
    {
        scale.ResetVertical();
        if (project is not null) SetProject(project);
        ViewChanged?.Invoke();
    }

    public SequencerView()
    {
        timeline = new SequencerTimeline(this) { VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left };
        playheadOverlay = new SequencerPlayheadOverlay { IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Stretch, HorizontalAlignment = HorizontalAlignment.Stretch };
        var timelineHost = new Grid { VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left };
        timelineHost.Children.Add(timeline);
        timelineHost.Children.Add(playheadOverlay);
        horizontal = new ScrollViewer { Content = timelineHost, VerticalContentAlignment = VerticalAlignment.Top, HorizontalContentAlignment = HorizontalAlignment.Left, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled };
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220), MinWidth = 150, MaxWidth = 520 });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(heads);
        var splitter = new GridSplitter
        {
            ResizeDirection = GridResizeDirection.Columns,
            ResizeBehavior = GridResizeBehavior.PreviousAndNext,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            Background = new SolidColorBrush(UiTheme.Adapt(Color.FromRgb(186, 207, 222))),
            Cursor = Cursors.SizeWE,
            ToolTip = "Spurkopf-Breite anpassen"
        };
        Grid.SetColumn(splitter, 1); grid.Children.Add(splitter);
        Grid.SetColumn(horizontal, 2); grid.Children.Add(horizontal);
        vertical = new ScrollViewer { Content = grid, VerticalContentAlignment = VerticalAlignment.Top, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        var navigator = new Grid { Width = 36 };
        navigator.SetResourceReference(BackgroundProperty, "Panel");
        navigator.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        navigator.RowDefinitions.Add(new RowDefinition());
        navigator.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        navigator.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var scroll = new System.Windows.Controls.Primitives.ScrollBar
        { Orientation = Orientation.Vertical, Minimum = 0, SmallChange = 32, MinWidth = 24, ToolTip = UiLocalization.GetResource("SequencerView_ScrollTracksVertically"), Tag = "track-vertical-scroll" };
        Grid.SetRow(scroll, 1); navigator.Children.Add(scroll);
        scroll.ValueChanged += (_, e) => vertical.ScrollToVerticalOffset(e.NewValue);
        vertical.ScrollChanged += (_, _) =>
        {
            scroll.Maximum = vertical.ScrollableHeight;
            scroll.ViewportSize = vertical.ViewportHeight;
            scroll.LargeChange = vertical.ViewportHeight;
            scroll.Value = vertical.VerticalOffset;
        };
        void AddZoomButton(string label, string tag, string tip, int row, Action action)
        {
            var button = new Button { Content = label, Tag = tag, FontSize = 24, Height = 36, Padding = new Thickness(0), ToolTip = tip };
            button.Click += (_, _) => action(); Grid.SetRow(button, row); navigator.Children.Add(button);
        }
        AddZoomButton("+", "track-zoom-in", UiLocalization.GetResource("SequencerView_IncreaseTrackHeight"), 0, () => ZoomVertical(1.25));
        AddZoomButton("−", "track-zoom-out", UiLocalization.GetResource("SequencerView_DecreaseTrackHeight"), 2, () => ZoomVertical(1 / 1.25));
        AddZoomButton("↺", "track-zoom-reset", UiLocalization.GetResource("SequencerView_ResetTrackHeight"), 3, ResetVerticalZoom);
        var viewport = new DockPanel(); DockPanel.SetDock(navigator, Dock.Right);
        viewport.Children.Add(navigator); viewport.Children.Add(vertical);
        Content = viewport;
        horizontal.SizeChanged += (_, _) => UpdateExtent();
        horizontal.ScrollChanged += (_, args) => { if (IsLoaded && !restoringView && args.HorizontalChange != 0) ViewChanged?.Invoke(); };
        SizeChanged += (_, _) => UpdateExtent();
        Background = new SolidColorBrush(UiTheme.Adapt(Color.FromRgb(255, 255, 255)));
        Focusable = true;
        AllowDrop = true;
        // Resolve once in sequencer coordinates, including scroll offsets and the
        // empty header area. Child controls must not consume instrument drops.
        PreviewDragOver += (_, e) =>
        {
            if (!e.Data.GetDataPresent("WaveBench.Vst3Instrument")) return;
            e.Effects = CanDropInstrument(e.GetPosition(this)) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        };
        PreviewDrop += (_, e) =>
        {
            if (e.Data.GetData("WaveBench.Vst3Instrument") is not Vst3InstrumentDescriptor descriptor) return;
            DropInstrument(descriptor, e.GetPosition(this)); e.Handled = true;
        };
    }

    public void SetProject(MultitrackProject value, bool restoreView = false)
    {
        var changedProject = !ReferenceEquals(project, value) || restoreView;
        project = value;
        if (changedProject || ActiveTrack is not null && !value.Tracks.Contains(ActiveTrack))
        { ActiveTrack = null; ActiveClip = null; }
        if (ActiveClip is not null && (ActiveTrack is null || !ActiveTrack.Clips.Contains(ActiveClip))) ActiveClip = null;
        if (changedProject) selectedClipIds.Clear();
        selectedClipIds.RemoveWhere(id => !value.Tracks.Any(track => track.Clips.Any(clip => clip.Id == id)));
        if (changedProject)
        {
            if (value.HorizontalZoom.HasValue)
            {
                scale.Restore(value.HorizontalZoom.Value, value.VerticalZoom ?? 1);
            }
            else
            {
                scale.Restore(64, value.VerticalZoom ?? 1);
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(ZoomToFit));
            }
            rangeAnchor = value.SelectionStart / value.FramesPerBeat; rangeEdge = value.SelectionEnd / value.FramesPerBeat;
            positionSeconds = (value.CursorPosition ?? 0) / (double)value.SampleRate;
            timeline.SetPosition(positionSeconds);
            restoringView = true;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                horizontal.ScrollToHorizontalOffset((value.ViewportStart ?? 0) / (double)value.SampleRate * scale.PixelsPerSecond(value.Bpm));
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle, new Action(() => restoringView = false));
            }));
        }
        heads.Children.Clear();
        trackHeaders.Clear();
        heads.Children.Add(new TextBlock { Text = UiLocalization.GetResource("SequencerView_TRACKS"), Height = 28, Foreground = new SolidColorBrush(UiTheme.Adapt(Color.FromRgb(52, 76, 99))), Margin = new Thickness(6, 0, 0, 0) });
        foreach (var track in value.Tracks)
        {
            var color = TrackColor(value.Tracks.ToList().IndexOf(track));
            var panel = new StackPanel { Margin = new Thickness(5, 3, 5, 3) };
            var title = new DockPanel();
            var expand = new Button { Content = track.Expanded ? "▾" : "▸", Width = 32, Padding = new Thickness(4), Margin = new Thickness(0, 0, 4, 0), ToolTip = UiLocalization.GetResource("SequencerView_ExpandCollapseTrackControls") };
            expand.Click += (_, _) => { track.Expanded = !track.Expanded; SetProject(value); };
            title.Children.Add(expand);
            var remove = new Button
            {
                Content = "×",
                Width = 28,
                Height = 24,
                FontSize = 14,
                FontWeight = FontWeights.Bold,
                Padding = new Thickness(0),
                Margin = new Thickness(2, 0, 0, 0),
                Foreground = Brushes.IndianRed,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                ToolTip = UiLocalization.GetResource("SequencerView_RemoveThisTrack")
            };
            remove.MouseEnter += (_, _) => { remove.Background = new SolidColorBrush(Color.FromArgb(0x44, 0xAA, 0x33, 0x33)); remove.Foreground = Brushes.OrangeRed; };
            remove.MouseLeave += (_, _) => { remove.Background = Brushes.Transparent; remove.Foreground = Brushes.IndianRed; };
            DockPanel.SetDock(remove, Dock.Right);
            remove.Click += (_, _) => RemoveTrackRequested?.Invoke(track);
            title.Children.Add(remove);

            var name = new TextBox { Text = track.Name, FontSize = 11, Padding = new Thickness(2, 1, 2, 1), Background = Brushes.Transparent, BorderThickness = new Thickness(0), FontWeight = FontWeights.SemiBold };
            name.TextChanged += (_, _) => { track.Name = name.Text; ProjectChanged?.Invoke(); };
            title.Children.Add(name); panel.Children.Add(title);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal };
            var mute = MixerButton("M", track.Muted, Colors.DarkOrange);
            var solo = MixerButton("S", track.Solo, Colors.Turquoise);
            void RefreshMixerButtons()
            {
                PaintButton(mute, track.Muted, Colors.DarkOrange);
                PaintButton(solo, track.Solo, Colors.Turquoise);
                timeline.RefreshDrawing();
            }
            mute.Click += (_, _) => { track.Muted = !track.Muted; RefreshMixerButtons(); ProjectChanged?.Invoke(); };
            solo.Click += (_, _) => { track.Solo = !track.Solo; RefreshMixerButtons(); ProjectChanged?.Invoke(); };
            mute.ToolTip = UiLocalization.GetResource("SequencerView_MuteTrack"); solo.ToolTip = UiLocalization.GetResource("SequencerView_SoloTrack");
            buttons.Children.Add(mute); buttons.Children.Add(solo);
            var record = MixerButton("R", false, Colors.IndianRed); record.ToolTip = UiLocalization.GetResource("SequencerView_StartStopRecordingThis");
            record.Tag = "track-record";
            record.Click += (_, _) => { SelectTrack(track); TrackRecordRequested?.Invoke(track); };
            buttons.Children.Add(record);
            var quantize = MixerButton("Q", false, Colors.Teal); quantize.ToolTip = UiLocalization.GetResource("SequencerView_QuantizeTrack116");
            quantize.Tag = "track-quantize";
            quantize.Click += (_, _) => { SelectTrack(track); TrackQuantizeRequested?.Invoke(track, 0.25); };
            var qMenu = new ContextMenu();
            foreach (var (label, grid) in new[]
            {
                (UiLocalization.GetResource("SequencerView_Item14Note"), 1.0),
                (UiLocalization.GetResource("SequencerView_Item18Note"), 0.5),
                (UiLocalization.GetResource("SequencerView_Item116NoteDefault"), 0.25),
                (UiLocalization.GetResource("SequencerView_Item132Note"), 0.125)
            })
            {
                var gridItem = new MenuItem { Header = label };
                gridItem.Click += (_, _) => { SelectTrack(track); TrackQuantizeRequested?.Invoke(track, grid); };
                qMenu.Items.Add(gridItem);
            }
            quantize.ContextMenu = qMenu;
            buttons.Children.Add(quantize);
            var activeFx = track.Effects.Count(fx => fx.Enabled);
            var fxButton = MixerButton("FX: " + (track.Effects.Length == 0 ? UiLocalization.GetResource("SequencerView_None") : string.Join(", ", track.Effects.Select(effect => effect.Vst?.Name ?? NativeEffects.DisplayName(effect.Kind)))), activeFx > 0, Colors.MediumPurple);
            fxButton.MinWidth = 35; fxButton.ToolTip = UiLocalization.GetResource("SequencerView_EditTrackEffects");
            if (activeFx > 0) fxButton.Foreground = Brushes.White;
            fxButton.Click += (_, _) => EffectsRequested?.Invoke(track);


            var isVstTrack = track.IsInstrumentTrack;
            var isMidiOnlyTrack = !isVstTrack && track.HasMidiNotes;
            var sourceLabel = track.Instrument?.Name ?? track.MissingInstrument?.Name ?? (isMidiOnlyTrack ? "MIDI (Synth)" : "Audio");
            var sourceColor = isVstTrack ? Colors.SlateBlue : (isMidiOnlyTrack ? Colors.Teal : Colors.DarkSlateGray);
            var vstiButton = MixerButton(sourceLabel, isVstTrack || isMidiOnlyTrack, sourceColor);
            vstiButton.MinWidth = 42; vstiButton.Tag = isVstTrack ? "instrument-editor" : (isMidiOnlyTrack ? "midi-instrument-source" : "audio-source");
            if (isVstTrack || isMidiOnlyTrack) vstiButton.Foreground = Brushes.White;
            vstiButton.ToolTip = isVstTrack
                ? UiLocalization.GetResource("SequencerView_OpenEditThisTrack")
                : isMidiOnlyTrack
                    ? "MIDI-Spur – Klicken zum VST3-Instrument wählen / wechseln"
                    : UiLocalization.GetResource("SequencerView_SelectInsertAudioSamples");
            vstiButton.Click += (_, _) => RequestTrackSource(track);


            panel.Children.Add(buttons);
            var instrumentRow = new DockPanel();
            var choose = new Button { Content = "▾", Tag = "track-source-choose", Width = 24, Padding = new Thickness(1), ToolTip = track.SupportsInstrumentSelection ? UiLocalization.GetResource("SequencerView_ChooseSwitchInstrument") : UiLocalization.GetResource("SequencerView_ChooseAudioSamplesFrom") };
            DockPanel.SetDock(choose, Dock.Right); choose.Click += (_, _) => RequestTrackSource(track, chooseInstrument: true);
            instrumentRow.Children.Add(choose); instrumentRow.Children.Add(vstiButton); panel.Children.Add(instrumentRow);
            panel.Children.Add(fxButton);
            var sliders = new Grid(); sliders.ColumnDefinitions.Add(new ColumnDefinition()); sliders.ColumnDefinitions.Add(new ColumnDefinition());
            sliders.Children.Add(new RotaryKnob("Volume", 0, 2, track.Gain, 1, v => { track.Gain = v; ProjectChanged?.Invoke(); }));
            var pan = new RotaryKnob("Pan", -1, 1, track.Pan, 0, v => { track.Pan = v; ProjectChanged?.Invoke(); }); Grid.SetColumn(pan, 1); sliders.Children.Add(pan);
            if (track.Expanded) panel.Children.Add(sliders);
            var border = new Border { Height = TrackHeight(track), BorderBrush = new SolidColorBrush(color), BorderThickness = new Thickness(3, 0, 0, 1), Child = panel, Background = new SolidColorBrush(UiTheme.Adapt(Color.FromRgb(235, 243, 249))) };
            border.PreviewMouseLeftButtonDown += (_, e) =>
            {
                SelectTrackHeader(track, activateLive: true);
                // Leave text editing to the track-name field. Other header clicks
                // focus the sequencer so Delete refers to the selected track.
                var source = e.OriginalSource as DependencyObject;
                var editingText = false;
                while (source is not null)
                {
                    if (source is System.Windows.Controls.Primitives.TextBoxBase) { editingText = true; break; }
                    source = VisualTreeHelper.GetParent(source);
                }
                if (!editingText) Focus();
            };
            border.AllowDrop = true;
            border.DragOver += (_, e) =>
            {
                e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetDataPresent("WaveBench.Vst3Instrument") || e.Data.GetDataPresent("WaveBench.AudioDocument") || e.Data.GetDataPresent("WaveBench.Vst3Effect")
                    ? DragDropEffects.Copy : DragDropEffects.None;
                if (e.Data.GetDataPresent("WaveBench.Vst3Instrument") && !track.SupportsInstrumentSelection && track.Clips.Count > 0)
                    e.Effects = DragDropEffects.None;
                e.Handled = true;
            };
            border.Drop += (_, e) =>
            {
                e.Handled = true;
                var frame = (long)Math.Round(PositionSeconds * value.SampleRate);
                if (e.Data.GetData("WaveBench.Vst3Effect") is Vst3EffectDescriptor effect) EffectDropped?.Invoke(effect, track.Id);
                else if (e.Data.GetData(DataFormats.FileDrop) is string[] files) FilesInsertRequested?.Invoke(files, track.Id, frame);
                else if (e.Data.GetData("WaveBench.Vst3Instrument") is Vst3InstrumentDescriptor instrument)
                    InstrumentDropped?.Invoke(instrument, track.Id);
                else if (e.Data.GetData("WaveBench.AudioDocument") is AudioDocument source)
                    DocumentsInsertRequested?.Invoke(new[] { source }, track.Id, frame);
            };
            border.ContextMenu = new ContextMenu();
            name.ContextMenu = border.ContextMenu;
            border.ContextMenuOpening += (_, _) =>
            {
                SelectTrack(track, ReferenceEquals(ActiveTrack, track) ? ActiveClip : null);
                border.ContextMenu.Items.Clear();
                foreach (var command in CreateInsertionCommands(track, (long)Math.Round(PositionSeconds * value.SampleRate))) border.ContextMenu.Items.Add(command);
                border.ContextMenu.Items.Add(new Separator());
                if (track.IsInstrumentTrack && track.HasMidiNotes)
                {
                    var rerenderItem = new MenuItem { Header = "MIDI-Spur mit VSTi neu rendern" };
                    rerenderItem.Click += (_, _) => TrackMidiReRenderRequested?.Invoke(track);
                    border.ContextMenu.Items.Add(rerenderItem);
                }
                border.ContextMenu.Items.Add(CreateSplitCommand(track, ActiveClip));
                border.ContextMenu.Items.Add(CreateEditCommand(track, ActiveClip));
                StyleContextMenu(border.ContextMenu);
            };
            border.MouseLeftButtonDown += (_, e) =>
            {
                SelectTrack(track, activateLive: true);
                if (e.ClickCount == 2)
                {
                    RequestTrackSource(track);
                    e.Handled = true;
                }
            };
            heads.Children.Add(border);
            trackHeaders[track] = border;
        }
        SelectTrack(ActiveTrack, ActiveClip, preserveClipSelection: true);
        SetRecordingTrack(recordingInstrumentTrack);
        UpdateExtent();
        timeline.RefreshDrawing();
    }

    public void PlaceDocument(AudioDocument source, Point point)
    {
        if (project is null) return;
        var target = InsertionTarget(point);
        DocumentsInsertRequested?.Invoke(new[] { source }, target.TrackId, target.Frame);
    }

    private void UpdateExtent()
    {
        if (project is null) return;
        var width = Math.Max(1, horizontal.ActualWidth - 2);
        // Both axes cover the viewport, including the empty area used to create tracks.
        timeline.Width = Math.Max(width, project.TimelineFrames / (double)project.SampleRate * timeline.PixelsPerSecond + 160);
        timeline.Height = Math.Max(Math.Max(100, ActualHeight - 20), 28 + project.Tracks.Sum(TrackHeight) + 88);
        timeline.RefreshDrawing();
    }

    private double TrackHeight(MultitrackTrack track) => Math.Max(track.Expanded ? 200 : 120, (track.Expanded ? 184 : 112) * scale.VerticalScale);
    private static Color TrackColor(int row) => new[]
    {
        UiTheme.Adapt(Color.FromRgb(91, 153, 195)),
        UiTheme.Adapt(Color.FromRgb(93, 159, 128)),
        UiTheme.Adapt(Color.FromRgb(151, 120, 189)),
        UiTheme.Adapt(Color.FromRgb(197, 143, 74)),
        UiTheme.Adapt(Color.FromRgb(103, 153, 215)),
        UiTheme.Adapt(Color.FromRgb(100, 223, 223))
    }[row % 6];
    public int RowAt(double y)
    {
        var top = 28d;
        if (project is null) return 0;
        for (var row = 0; row < project.Tracks.Count; row++) { top += TrackHeight(project.Tracks[row]); if (y < top) return row; }
        return project.Tracks.Count;
    }
}