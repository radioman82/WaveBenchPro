using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace WaveBenchPro;

/// <summary>Spurköpfe links, gemeinsame Zeitleiste rechts. Clips referenzieren Audiodokumente.</summary>
public sealed partial class SequencerView : UserControl
{
    private readonly StackPanel heads = new();
    internal StackPanel TrackHeadersPanel => heads;
    internal void RefreshTheme()
    {
        Background = UiTheme.Brush("WaveSurface");
        if (project is not null) SetProject(project);
        timeline.RefreshDrawing();
    }
    private readonly SequencerTimeline timeline;
    private readonly SequencerPlayheadOverlay playheadOverlay;
    private readonly ScrollViewer horizontal;
    private readonly ScrollViewer vertical;
    private MultitrackProject? project;
    private readonly MusicalTimelineScale scale = new();
    private double positionSeconds;
    private double? rangeAnchor;
    private double? rangeEdge;
    private bool restoringView;
    private LiveInstrumentTake? recordingTake;
    private Guid recordingTrackId;
    private long recordingStartFrame, recordingVisibleFrames;
    internal long RecordingPreviewFrames => recordingVisibleFrames;

    internal void BeginRecordingPreview(Guid trackId, long startFrame, LiveInstrumentTake take)
    {
        recordingTrackId = trackId; recordingStartFrame = startFrame; recordingTake = take; recordingVisibleFrames = 0;
        timeline.InvalidateVisual();
    }

    internal void UpdateRecordingPreview(long audibleFrame)
    {
        if (recordingTake is null || project is null) return;
        recordingVisibleFrames = Math.Clamp(audibleFrame - recordingStartFrame, 0, recordingTake.FrameCount);
        var requiredWidth = (recordingStartFrame + recordingVisibleFrames) / (double)project.SampleRate * timeline.PixelsPerSecond;
        if (requiredWidth + 32 > timeline.Width) timeline.Width = requiredWidth + 160;
        // Only the live overlay is redrawn. Existing clip waveforms keep their bitmap cache.
        timeline.InvalidateVisual();
    }

    internal void EndRecordingPreview()
    { recordingTake = null; recordingVisibleFrames = 0; timeline.InvalidateVisual(); }
    private readonly Dictionary<MultitrackTrack, Border> trackHeaders = new();
    internal MultitrackTrack? ActiveTrack { get; private set; }
    internal MultitrackClip? ActiveClip { get; private set; }
    private bool trackHeaderSelected;
    internal bool IsTrackHeaderSelected => trackHeaderSelected && ActiveTrack is not null;
    internal void SelectTrackHeader(MultitrackTrack track, bool activateLive = false)
    {
        SelectTrack(track, activateLive: activateLive);
        trackHeaderSelected = true;
    }
    internal bool RequestSelectedTrackRemoval()
    {
        if (!IsTrackHeaderSelected || project is null || ActiveTrack is not { } track || !project.Tracks.Contains(track)) return false;
        RemoveTrackRequested?.Invoke(track);
        return true;
    }
    internal double VerticalOffset => vertical.VerticalOffset;
    internal void RestoreVerticalOffset(double offset) => Dispatcher.BeginInvoke(new Action(() => vertical.ScrollToVerticalOffset(offset)));

    internal void SelectTrack(MultitrackTrack? track, MultitrackClip? clip = null, bool activateLive = false, bool preserveClipSelection = false)
    {
        if (track is not null && (project is null || !project.Tracks.Contains(track)))
            throw new InvalidOperationException("Die Spur gehört nicht zur aktuellen Ansicht.");
        if (clip is not null && (track is null || !track.Clips.Contains(clip)))
            throw new InvalidOperationException("Der Clip gehört nicht zur ausgewählten Spur.");
        if (!preserveClipSelection)
        {
            selectedClipIds.Clear();
            if (clip is not null) selectedClipIds.Add(clip.Id);
        }
        if (!ReferenceEquals(ActiveTrack, track) || clip is not null) trackHeaderSelected = false;
        ActiveTrack = track; ActiveClip = clip;
        if (heads.Children.Count > 0 && heads.Children[0] is TextBlock caption)
        {
            caption.Text = track is null ? UiLocalization.GetResource("SequencerView_TRACKS") : UiLocalization.GetResource("SequencerView_ACTIVE") + track.Name;
            caption.ToolTip = track is null ? "Zum Bearbeiten eine Spur anklicken" : "Aktive Bearbeitungsspur: " + track.Name;
            caption.TextTrimming = TextTrimming.CharacterEllipsis;
        }
        foreach (var header in trackHeaders)
        {
            var active = ReferenceEquals(header.Key, track);
            header.Value.Background = new SolidColorBrush(active ? UiTheme.Adapt(Color.FromRgb(211, 229, 242)) : UiTheme.Adapt(Color.FromRgb(235, 243, 249)));
            header.Value.BorderThickness = active ? new Thickness(5, 1, 1, 1) : new Thickness(3, 0, 0, 1);
        }
        timeline.RefreshDrawing();
        if (track is not null)
        {
            TrackSelected?.Invoke(track);
            if (activateLive) LiveTrackActivationRequested?.Invoke(track);
        }
    }
    private MultitrackClip? copiedClip;
    internal void StyleContextMenu(ContextMenu menu)
    {
        menu.Style = TryFindResource(typeof(ContextMenu)) as Style;
        // ItemContainerStyle also targets Separator containers and breaks popup layout.
        if (TryFindResource(typeof(MenuItem)) is Style itemStyle)
            menu.Resources[typeof(MenuItem)] = itemStyle;
    }
    internal MenuItem CreateEditCommand(MultitrackTrack track, MultitrackClip? clip = null)
    {
        var frame = (long)Math.Round(PositionSeconds * (project?.SampleRate ?? 44100));
        clip ??= track.Clips.LastOrDefault(c => frame >= c.StartFrame && frame < c.StartFrame +
            (long)Math.Round(c.SourceFrameCount * c.DurationScale * track.ProjectSampleRate / c.Source.SampleRate));
        var target = clip;
        var item = new MenuItem
        {
            Header = UiLocalization.GetResource("Sequencer_Clip_EditInEditView"),
            IsEnabled = project?.Tracks.Contains(track) == true && target is not null,
            ToolTip = UiLocalization.GetResource("Sequencer_Clip_EditToolTip")
        };
        item.Click += (_, _) => { if (target is not null) { SelectTrack(track, target); ClipOpenRequested?.Invoke(track, target); } };
        return item;
    }
    internal MenuItem CreateSplitCommand(MultitrackTrack track, MultitrackClip? selectedClip = null)
    {
        var currentProject = project;
        var frame = currentProject is null ? 0 : (long)Math.Round(PositionSeconds * currentProject.SampleRate);
        bool ContainsCursor(MultitrackClip clip) => currentProject is not null && frame > clip.StartFrame &&
            frame < clip.StartFrame + (long)Math.Round(clip.SourceFrameCount * clip.DurationScale * currentProject.SampleRate / clip.Source.SampleRate);
        var clip = selectedClip ?? track.Clips.LastOrDefault(ContainsCursor);
        var enabled = currentProject is not null && currentProject.Tracks.Contains(track) &&
            clip is not null && track.Clips.Contains(clip) && ContainsCursor(clip);
        var command = new MenuItem
        {
            Header = track.IsInstrumentTrack ? "Gerenderten Audioclip am Cursor trennen" : "Ausgewählten Clip am Cursor trennen",
            IsEnabled = enabled,
            ToolTip = enabled ? (track.IsInstrumentTrack ?
                "Gerendertes Audio teilen. Instrument, Preset und MIDI-Noten bleiben unverändert. Erneutes Rendern ersetzt die Audiobearbeitung." :
                "Nur diesen Clip an der sichtbaren Cursorlinie teilen.") :
                "Zuerst innerhalb eines Audioclips auf dieser Spur klicken. Am Clipanfang oder -ende ist keine Teilung möglich."
        };
        ToolTipService.SetShowOnDisabled(command, true);
        command.Click += (_, _) =>
        {
            if (!enabled || currentProject is null || clip is null || !ReferenceEquals(project, currentProject) || !track.Clips.Contains(clip)) return;
            try
            {
                ClipEditStarting?.Invoke();
                var result = ClipOperations.Execute(currentProject, new("split", track.Id, clip.Id, Frame: frame));
                foreach (var part in result.Documents) DocumentCreated?.Invoke(part);
                SelectTrack(track, track.Clips.FirstOrDefault(c => ReferenceEquals(c.Source, result.Documents[0])));
                SetProject(currentProject); ProjectChanged?.Invoke();
            }
            catch (Exception exception) { MessageBox.Show(Window.GetWindow(this), exception.Message, UiLocalization.GetResource("Sequencer_Dialog_SplitClipTitle")); }
        };
        return command;
    }
    internal bool DeleteSelectedClip()
    {
        if (!HasEditRangeSelection && project is not null && SelectedClips.Count > 1)
        {
            foreach (var item in SelectedClips) item.Track.RemoveClip(item.Clip);
            selectedClipIds.Clear(); ActiveClip = null; return true;
        }
        if (HasEditRangeSelection || project is null || ActiveTrack is not { } track || ActiveClip is not { } clip ||
            !project.Tracks.Contains(track) || !track.Clips.Contains(clip)) return false;
        ClipOperations.Execute(project, new("delete", track.Id, clip.Id));
        SelectTrack(track);
        return true;
    }
    internal void ClearCopiedSource(AudioDocument source)
    {
        if (ReferenceEquals(copiedClip?.Source, source)) copiedClip = null;
        if (copiedClips.Any(entry => ReferenceEquals(entry.Clip.Source, source))) copiedClips = [];
        StudioClipboard.ClearClipsMatching(source);
    }
    public event Action? ViewChanged;
    public event Action? PlaybackRangeChanged;
    public event Action<long>? SeekRequested;
    public bool IsPlaybackRunning { get; set; }
    internal bool HasEditRangeSelection { get; set; }
    public bool IsDraggingPlayhead => timeline.IsDraggingPlayhead;
    public (long Start, long Count)? GetPlaybackRange()
    {
        if (project is null || rangeAnchor is null || rangeEdge is null || rangeAnchor == rangeEdge) return null;
        var start = (long)Math.Round(Math.Min(rangeAnchor.Value, rangeEdge.Value) * project.FramesPerBeat);
        var end = (long)Math.Round(Math.Max(rangeAnchor.Value, rangeEdge.Value) * project.FramesPerBeat);
        return (start, end - start);
    }

    /// <summary>Setzt den Loop- / Wiedergabebereich in Taktschlägen (Beats).</summary>
    public void SetPlaybackRangeBeats(double startBeat, double endBeat)
    {
        HasEditRangeSelection = false;
        rangeAnchor = Math.Max(0, Math.Min(startBeat, endBeat));
        rangeEdge = Math.Max(0, Math.Max(startBeat, endBeat));
        if (rangeAnchor == rangeEdge) rangeEdge = rangeAnchor + 4;
        timeline.RefreshDrawing();
        PlaybackRangeChanged?.Invoke();
    }

    /// <summary>Entfernt den aktuellen Loop- / Wiedergabebereich.</summary>
    public void ClearPlaybackRange()
    {
        HasEditRangeSelection = false;
        rangeAnchor = null;
        rangeEdge = null;
        timeline.RefreshDrawing();
        PlaybackRangeChanged?.Invoke();
    }
    public event Action? ProjectChanged;
    public event Action? ClipEditStarting;
    public event Action<MultitrackTrack>? SelectionDeleteRequested;
    public event Action<MultitrackTrack>? TrackSelected;
    public event Action<MultitrackTrack>? LiveTrackActivationRequested;
    public event Action<MultitrackTrack>? RemoveTrackRequested;
    public event Action<MultitrackTrack>? EffectsRequested;
    public event Action<MultitrackTrack>? InstrumentRequested;
    public event Action<MultitrackTrack>? InstrumentChangeRequested;
    internal void RequestTrackSource(MultitrackTrack track, bool chooseInstrument = false)
    {
        SelectTrack(track);
        if (!track.IsInstrumentTrack)
            AudioInsertRequested?.Invoke(track.Id, (long)Math.Max(0, Math.Round(PositionSeconds * (project?.SampleRate ?? 44100))));
        else if (chooseInstrument) InstrumentChangeRequested?.Invoke(track);
        else InstrumentRequested?.Invoke(track);
    }
    public event Action<MultitrackTrack>? TrackRecordRequested;
    public event Action<MultitrackTrack, double>? TrackQuantizeRequested;
    public event Action<Vst3EffectDescriptor, Guid?>? EffectDropped;
    public event Action<double>? PositionChanged;
    internal (double Zoom, double VerticalZoom, double Cursor, double ScrollX, double ScrollY) ViewSnapshot =>
        (scale.PixelsPerBeat, scale.VerticalScale, positionSeconds, horizontal.HorizontalOffset, vertical.VerticalOffset);
    public event Action<Vst3InstrumentDescriptor, Guid?>? InstrumentDropped;
    private Guid? recordingInstrumentTrack;
    internal void SetRecordingTrack(Guid? id)
    {
        recordingInstrumentTrack = id;
        foreach (var header in trackHeaders)
            if (FindRecordButton(header.Value) is { } button)
            {
                var active = header.Key.Id == id;
                button.Content = active ? "■" : "R";
                button.ToolTip = active ? "Aufnahme läuft – mit Stopp oder ● beenden" : "Aufnahme auf dieser Spur starten/stoppen";
                PaintButton(button, active, Colors.IndianRed);
            }
    }
    private static Button? FindRecordButton(DependencyObject parent)
    {
        if (parent is Button { Tag: "track-record" } button) return button;
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
            if (FindRecordButton(VisualTreeHelper.GetChild(parent, index)) is { } child) return child;
        return null;
    }
    internal Guid? InstrumentTargetAt(Point point)
    {
        var row = RowAt(TranslatePoint(point, timeline).Y);
        return project is not null && row >= 0 && row < project.Tracks.Count ? project.Tracks[row].Id : null;
    }
    internal bool CanDropInstrument(Point point)
    {
        var id = InstrumentTargetAt(point);
        var track = project?.Tracks.FirstOrDefault(track => track.Id == id);
        return track is null || track.IsInstrumentTrack || track.Clips.Count == 0;
    }
    internal bool DropInstrument(Vst3InstrumentDescriptor descriptor, Point point)
    {
        if (!CanDropInstrument(point)) return false;
        InstrumentDropped?.Invoke(descriptor, InstrumentTargetAt(point));
        return true;
    }
    public event Action<MultitrackTrack, MultitrackClip>? ClipOpenRequested;
    public event Action<AudioDocument>? DocumentCreated;
    public event Action<Guid?, long>? AudioInsertRequested;
    public event Action<Guid?>? InstrumentInsertRequested;
    public event Action<Guid?, long>? RecordingTrackRequested;
    public event Action? EmptyTrackRequested;
    public event Action<string[], Guid?, long>? FilesInsertRequested;
    public event Action<IReadOnlyList<AudioDocument>, Guid?, long>? DocumentsInsertRequested;

    internal (Guid? TrackId, long Frame) InsertionTarget(Point point)
    {
        var location = TranslatePoint(point, timeline);
        return TimelineInsertionTarget(location);
    }

    private (Guid? TrackId, long Frame) TimelineInsertionTarget(Point location)
    {
        var row = RowAt(location.Y);
        var track = project is not null && row >= 0 && row < project.Tracks.Count ? project.Tracks[row] : null;
        var beat = Math.Max(0, Math.Round(scale.XToBeat(Math.Max(0, location.X))));
        return (track?.Id, (long)Math.Round(beat * (project?.FramesPerBeat ?? 22050)));
    }

    internal void UpdateDocumentDropPreview(Point? point) => timeline.ShowDropPreview(point is { } p ? TranslatePoint(p, timeline) : null);

    internal MenuItem[] CreateInsertionCommands(MultitrackTrack? track, long frame)
    {
        var audio = new MenuItem { Header = UiLocalization.GetResource("SequencerView_InsertAudioFile"), IsEnabled = track?.IsInstrumentTrack != true };
        audio.Click += (_, _) => AudioInsertRequested?.Invoke(track?.Id, frame);
        var instrument = new MenuItem { Header = UiLocalization.GetResource("SequencerView_AddVSTInstrument") };
        instrument.Click += (_, _) => InstrumentInsertRequested?.Invoke(track?.Id);
        var record = new MenuItem { Header = UiLocalization.GetResource("SequencerView_ArmTrackRecording"), IsEnabled = track?.IsInstrumentTrack != true };
        record.Click += (_, _) => RecordingTrackRequested?.Invoke(track?.Id, frame);
        var empty = new MenuItem { Header = UiLocalization.GetResource("SequencerView_AddEmptyTrack") };
        empty.Click += (_, _) => EmptyTrackRequested?.Invoke();
        var paste = new MenuItem { Header = UiLocalization.GetResource("SequencerView_Paste"), IsEnabled = CanPasteClip && track?.IsInstrumentTrack != true };
        paste.Click += (_, _) => PasteCopiedClip(track, frame);
        return new[] { audio, instrument, record, empty, paste };
    }

    internal void PasteCopiedClip(MultitrackTrack? track, long frame)
    {
        if (project is null || track?.IsInstrumentTrack == true || track is not null && !project.Tracks.Contains(track)) return;
        var entries = copiedClips.Length > 0 ? copiedClips : copiedClip is not null ? new[] { new ClipBatchOperations.Entry(0, copiedClip) } : [];
        if (entries.Length == 0) return;
        var targetRow = track is null ? project.Tracks.Count : project.Tracks.ToList().IndexOf(track);
        if (entries.Any(entry => targetRow + entry.RelativeTrack < project.Tracks.Count && project.Tracks[targetRow + entry.RelativeTrack].IsInstrumentTrack)) return;
        ClipEditStarting?.Invoke();
        var added = ClipBatchOperations.Paste(project, entries, track, frame);
        SetProject(project); selectedClipIds.Clear();
        foreach (var item in added) selectedClipIds.Add(item.Clip.Id);
        if (added.Count > 0) SelectTrack(added[0].Track, added[0].Clip, preserveClipSelection: true);
        ProjectChanged?.Invoke();
    }

    internal bool CopySelectedClip(bool cut = false)
    {
        if (project is null) return false;
        var selected = SelectedClips;
        if (selected.Count == 0 && ActiveTrack is { } track && ActiveClip is { } clip) selected = new[] { (track, clip) };
        if (selected.Count == 0) return false;
        copiedClips = ClipBatchOperations.Copy(project, selected); copiedClip = copiedClips[0].Clip;
        StudioClipboard.SetClips(copiedClips);
        if (cut)
        {
            ClipEditStarting?.Invoke();
            foreach (var item in selected) item.Track.RemoveClip(item.Clip);
            SetProject(project); SelectTrack(ActiveTrack); ProjectChanged?.Invoke();
        }
        return true;
    }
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
            var vstiButton = MixerButton(track.Instrument?.Name ?? track.MissingInstrument?.Name ?? "Audio", isVstTrack, isVstTrack ? Colors.SlateBlue : Colors.DarkSlateGray);
            vstiButton.MinWidth = 42; vstiButton.Tag = isVstTrack ? "instrument-editor" : "audio-source";
            if (isVstTrack) vstiButton.Foreground = Brushes.White;
            vstiButton.ToolTip = isVstTrack
                ? UiLocalization.GetResource("SequencerView_OpenEditThisTrack")
                : UiLocalization.GetResource("SequencerView_SelectInsertAudioSamples");
            vstiButton.Click += (_, _) => RequestTrackSource(track);


            panel.Children.Add(buttons);
            var instrumentRow = new DockPanel();
            var choose = new Button { Content = "▾", Tag = "track-source-choose", Width = 24, Padding = new Thickness(1), ToolTip = isVstTrack ? UiLocalization.GetResource("SequencerView_ChooseSwitchInstrument") : UiLocalization.GetResource("SequencerView_ChooseAudioSamplesFrom") };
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
                if (e.Data.GetDataPresent("WaveBench.Vst3Instrument") && !track.IsInstrumentTrack && track.Clips.Count > 0)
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
    private static Button MixerButton(string label, bool active, Color color)
    {
        var button = new Button { Content = label, FontSize = 10, Padding = new Thickness(7, 2, 7, 2), Margin = new Thickness(0, 3, 5, 0), MinWidth = 49, ToolTip = label == "Solo" ? UiLocalization.GetResource("SequencerView_HearSoloTracksOnly") : UiLocalization.GetResource("SequencerView_MuteTrack") };
        PaintButton(button, active, color); return button;
    }
    private static void PaintButton(Button button, bool active, Color color)
    {
        button.Background = new SolidColorBrush(active ? color : UiTheme.Adapt(Color.FromRgb(236, 244, 250)));
        button.Foreground = active ? Brushes.Black : new SolidColorBrush(UiTheme.Adapt(Color.FromRgb(52, 76, 99)));
        button.BorderBrush = new SolidColorBrush(active ? color : UiTheme.Adapt(Color.FromRgb(179, 201, 218)));
        button.FontWeight = active ? FontWeights.Bold : FontWeights.Normal;
        button.BorderThickness = active ? new Thickness(2) : new Thickness(1);
    }

    private sealed class SequencerTimeline : FrameworkElement
    {
        private readonly SequencerView owner;
        private double position;
        private MultitrackClip? moving;
        private (MultitrackClip Clip, long OriginalFrame)[] movingGroup = [];
        private long movingOrigin;
        private MultitrackClip? resizing;
        private MultitrackTrack? resizingTrack;
        private double resizingRowTop, resizingRowHeight;
        private int duplicateCount = 1;
        private double mouseOffset;
        private Point clipPointerDown;
        private bool clipWasDragged;
        private DrawingGroup? background;
        private System.Windows.Media.Imaging.RenderTargetBitmap? cachedBackgroundBitmap;
        private Size cachedBackgroundSize;
        private bool selectingRange;
        private bool draggingPlayhead;
        private bool rangeMoved;
        public bool IsDraggingPlayhead => draggingPlayhead;
        private double pointerDownX;
        private double? priorAnchor, priorEdge;
        private enum RangeDrag { Create, Left, Right, Move }
        private RangeDrag rangeDrag;
        private double originalStart, originalEnd, dragBeat;
        private Point? dropPreview;
        private readonly float[] recordingMinima = new float[8192], recordingMaxima = new float[8192];
        internal void ShowDropPreview(Point? point) { dropPreview = point; InvalidateVisual(); }
        public double PixelsPerSecond => owner.scale.PixelsPerSecond(owner.project?.Bpm ?? 120);
        public SequencerTimeline(SequencerView owner)
        {
            this.owner = owner; AllowDrop = true; Focusable = true;
            DragOver += (_, e) =>
            {
                e.Effects = (e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetDataPresent("WaveBench.AudioDocument") || e.Data.GetDataPresent("WaveBench.Vst3Instrument") || e.Data.GetDataPresent("WaveBench.Vst3Effect"))
                    ? DragDropEffects.Copy : DragDropEffects.None;
                var target = owner.TimelineInsertionTarget(e.GetPosition(this));
                var targetTrack = owner.project?.Tracks.FirstOrDefault(track => track.Id == target.TrackId);
                if (e.Data.GetDataPresent("WaveBench.Vst3Effect") && targetTrack is null ||
                    e.Data.GetDataPresent("WaveBench.Vst3Instrument") && targetTrack is { IsInstrumentTrack: false } && targetTrack.Clips.Count > 0)
                    e.Effects = DragDropEffects.None;
                ShowDropPreview(e.Effects == DragDropEffects.Copy ? e.GetPosition(this) : null);
                e.Handled = true;
            };
            DragLeave += (_, _) => ShowDropPreview(null);
            Drop += (_, e) =>
            {
                ShowDropPreview(null);
                var target = owner.TimelineInsertionTarget(e.GetPosition(this));
                if (e.Data.GetData("WaveBench.Vst3Effect") is Vst3EffectDescriptor effect)
                { if (target.TrackId is not null) owner.EffectDropped?.Invoke(effect, target.TrackId); e.Handled = true; return; }
                if (e.Data.GetData(DataFormats.FileDrop) is string[] files)
                {
                    owner.FilesInsertRequested?.Invoke(files, target.TrackId, target.Frame);
                    e.Handled = true; return;
                }
                if (e.Data.GetDataPresent("WaveBench.Vst3Instrument") && e.Data.GetData("WaveBench.Vst3Instrument") is Vst3InstrumentDescriptor vsti)
                {
                    var p = e.GetPosition(this);
                    owner.InstrumentDropped?.Invoke(vsti, owner.TimelineInsertionTarget(p).TrackId);
                    e.Handled = true;
                    return;
                }
                if (e.Data.GetData("WaveBench.AudioDocument") is not AudioDocument source) return;
                owner.DocumentsInsertRequested?.Invoke(new[] { source }, target.TrackId, target.Frame);
                e.Handled = true;
            };
            MouseLeftButtonDown += (_, e) =>
            {
                Focus();
                owner.trackHeaderSelected = false;
                if (owner.project is not { } project) return;
                var p = e.GetPosition(this); var row = owner.RowAt(p.Y);
                if (p.Y < 28)
                {
                    if (e.ClickCount == 2)
                    {
                        owner.rangeAnchor = owner.rangeEdge = null;
                        RefreshDrawing(); owner.PlaybackRangeChanged?.Invoke(); e.Handled = true; return;
                    }
                    var cursorX = position * PixelsPerSecond;
                    if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) && Math.Abs(p.X - cursorX) <= 8)
                    {
                        draggingPlayhead = true;
                        CaptureMouse();
                        owner.PositionSeconds = Math.Max(0, p.X / PixelsPerSecond);
                        Cursor = Cursors.SizeWE;
                        RefreshDrawing();
                        e.Handled = true;
                        return;
                    }
                    dragBeat = owner.scale.XToBeat(p.X);
                    pointerDownX = p.X; rangeMoved = false;
                    priorAnchor = owner.rangeAnchor; priorEdge = owner.rangeEdge;
                    rangeDrag = RangeDrag.Create;
                    if (owner.rangeAnchor is { } a && owner.rangeEdge is { } b && a != b)
                    {
                        originalStart = Math.Min(a, b); originalEnd = Math.Max(a, b);
                        var left = owner.scale.BeatToX(originalStart); var right = owner.scale.BeatToX(originalEnd);
                        if (Math.Abs(p.X - left) <= 9) rangeDrag = RangeDrag.Left;
                        else if (Math.Abs(p.X - right) <= 9) rangeDrag = RangeDrag.Right;
                        else if (p.X > left && p.X < right) rangeDrag = RangeDrag.Move;
                    }
                    if (rangeDrag == RangeDrag.Create) owner.rangeAnchor = owner.rangeEdge = Math.Max(0, Math.Round(dragBeat));
                    selectingRange = true; CaptureMouse(); RefreshDrawing(); e.Handled = true; return;
                }
                if (p.Y >= 28 && row >= 0 && row < project.Tracks.Count)
                {
                    owner.SelectTrack(project.Tracks[row], activateLive: true, preserveClipSelection: true);
                    if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
                    {
                        dragBeat = owner.scale.XToBeat(p.X);
                        pointerDownX = p.X; rangeMoved = false;
                        priorAnchor = owner.rangeAnchor; priorEdge = owner.rangeEdge;
                        rangeDrag = RangeDrag.Create;
                        owner.rangeAnchor = owner.rangeEdge = Math.Max(0, Math.Round(dragBeat));
                        selectingRange = true; CaptureMouse(); RefreshDrawing(); e.Handled = true; return;
                    }

                    var track = project.Tracks[row];
                    var cursorX = position * PixelsPerSecond;
                    if (owner.IsPlaybackRunning && Math.Abs(p.X - cursorX) <= 8)
                    {
                        draggingPlayhead = true;
                        CaptureMouse();
                        owner.PositionSeconds = Math.Max(0, p.X / PixelsPerSecond);
                        Cursor = Cursors.SizeWE;
                        RefreshDrawing();
                        e.Handled = true;
                        return;
                    }
                    var rowTop = 28d;
                    for (var r = 0; r < row; r++) rowTop += owner.TrackHeight(project.Tracks[r]);
                    var rowHeight = owner.TrackHeight(track);
                    var resizeHit = track.Clips.LastOrDefault(c => HitResizeHandle(c, rowTop, rowHeight, p));
                    if (resizeHit is not null && e.ClickCount == 1 && !Keyboard.Modifiers.HasFlag(ModifierKeys.Control) &&
                        owner.SelectedClips.Count <= 1 && resizeHit.SourceDuration.TotalSeconds * resizeHit.DurationScale * PixelsPerSecond >= 24)
                    {
                        resizing = resizeHit;
                        resizingTrack = track;
                        resizingRowTop = rowTop;
                        resizingRowHeight = rowHeight;
                        duplicateCount = 1;
                        CaptureMouse();
                        e.Handled = true;
                        return;
                    }
                    moving = track.Clips.LastOrDefault(c => p.X >= X(c.StartFrame) && p.X <= X(c.StartFrame) + c.SourceDuration.TotalSeconds * c.DurationScale * PixelsPerSecond);
                    owner.SelectClipForPointer(track, moving, Keyboard.Modifiers.HasFlag(ModifierKeys.Control));
                    if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) { moving = null; e.Handled = true; return; }
                    if (moving is not null)
                    {
                        movingOrigin = moving.StartFrame;
                        movingGroup = owner.SelectedClips.Select(item => (item.Clip, item.Clip.StartFrame)).ToArray();
                    }
                    if (e.ClickCount == 2 && moving is not null)
                    {
                        var openedClip = moving;
                        moving = null;
                        owner.ClipOpenRequested?.Invoke(track, openedClip);
                        e.Handled = true;
                        return;
                    }
                    if (moving is not null)
                    {
                        clipPointerDown = p; clipWasDragged = false;
                        mouseOffset = p.X - X(moving.StartFrame); Cursor = Cursors.Hand;
                        CaptureMouse(); e.Handled = true;
                    }
                    else
                    {
                        draggingPlayhead = true;
                        CaptureMouse();
                        owner.PositionSeconds = Math.Max(0, p.X / PixelsPerSecond);
                        Cursor = Cursors.SizeWE;
                        RefreshDrawing();
                        e.Handled = true;
                    }
                }
                else if (p.Y >= 28)
                {
                    if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
                    {
                        dragBeat = owner.scale.XToBeat(p.X);
                        pointerDownX = p.X; rangeMoved = false;
                        priorAnchor = owner.rangeAnchor; priorEdge = owner.rangeEdge;
                        rangeDrag = RangeDrag.Create;
                        owner.rangeAnchor = owner.rangeEdge = Math.Max(0, Math.Round(dragBeat));
                        selectingRange = true; CaptureMouse(); RefreshDrawing(); e.Handled = true; return;
                    }

                    draggingPlayhead = true;
                    CaptureMouse();
                    owner.PositionSeconds = Math.Max(0, p.X / PixelsPerSecond);
                    Cursor = Cursors.SizeWE;
                    RefreshDrawing();
                    e.Handled = true;
                }
            };
            MouseMove += (_, e) =>
            {
                if (draggingPlayhead && e.LeftButton == MouseButtonState.Pressed)
                {
                    owner.PositionSeconds = Math.Max(0, e.GetPosition(this).X / PixelsPerSecond);
                    Cursor = Cursors.SizeWE;
                    RefreshDrawing();
                    e.Handled = true;
                    return;
                }
                if (selectingRange && e.LeftButton == MouseButtonState.Pressed)
                {
                    if (!rangeMoved && Math.Abs(e.GetPosition(this).X - pointerDownX) < 3) return;
                    rangeMoved = true;
                    owner.HasEditRangeSelection = true;
                    var beat = Math.Max(0, Math.Round(owner.scale.XToBeat(e.GetPosition(this).X)));
                    var oldAnchor = owner.rangeAnchor; var oldEdge = owner.rangeEdge;
                    switch (rangeDrag)
                    {
                        case RangeDrag.Left: owner.rangeAnchor = Math.Min(beat, originalEnd - 1); owner.rangeEdge = originalEnd; break;
                        case RangeDrag.Right: owner.rangeAnchor = originalStart; owner.rangeEdge = Math.Max(beat, originalStart + 1); break;
                        case RangeDrag.Move:
                            var shift = Math.Max(-originalStart, Math.Round(owner.scale.XToBeat(e.GetPosition(this).X) - dragBeat));
                            owner.rangeAnchor = originalStart + shift; owner.rangeEdge = originalEnd + shift; break;
                        default: owner.rangeEdge = beat; break;
                    }
                    RefreshDrawing();
                    if ((oldAnchor != owner.rangeAnchor || oldEdge != owner.rangeEdge) && owner.GetPlaybackRange() is not null)
                        owner.PlaybackRangeChanged?.Invoke();
                    e.Handled = true; return;
                }
                var hoverPos = e.GetPosition(this);
                var hoverCursorX = position * PixelsPerSecond;
                if ((hoverPos.Y < 28 || owner.IsPlaybackRunning) && Math.Abs(hoverPos.X - hoverCursorX) <= 8)
                {
                    Cursor = Cursors.SizeWE;
                }
                else if (hoverPos is var hover && hover.Y < 28 && owner.rangeAnchor is { } ra && owner.rangeEdge is { } re && ra != re)
                {
                    var left = owner.scale.BeatToX(Math.Min(ra, re)); var right = owner.scale.BeatToX(Math.Max(ra, re));
                    Cursor = Math.Abs(hover.X - left) <= 9 || Math.Abs(hover.X - right) <= 9 ? Cursors.SizeWE : hover.X > left && hover.X < right ? Cursors.SizeAll : Cursors.Cross;
                }
                else if (resizing is not null || IsOverResizeHandle(hover))
                {
                    Cursor = Cursors.SizeWE;
                }
                else
                {
                    var hoverRow = owner.RowAt(hoverPos.Y);
                    Cursor = owner.project is { } hoverProject && hoverPos.Y >= 28 && hoverRow >= 0 && hoverRow < hoverProject.Tracks.Count &&
                        hoverProject.Tracks[hoverRow].Clips.Any(c => hoverPos.X >= X(c.StartFrame) && hoverPos.X <= X(c.StartFrame) + c.SourceDuration.TotalSeconds * c.DurationScale * PixelsPerSecond)
                        ? Cursors.Hand : Cursors.Arrow;
                }

                if (resizing is not null && owner.project is { } proj && e.LeftButton == MouseButtonState.Pressed)
                {
                    var clipWidthPx = Math.Max(3, resizing.SourceDuration.TotalSeconds * resizing.DurationScale * PixelsPerSecond);
                    duplicateCount = Math.Clamp((int)Math.Floor((e.GetPosition(this).X - X(resizing.StartFrame)) / clipWidthPx + 0.35), 1, 64);
                    var neededWidth = X(resizing.StartFrame) + duplicateCount * clipWidthPx + 160;
                    if (neededWidth > Width) Width = neededWidth;
                    InvalidateVisual();
                    e.Handled = true;
                    return;
                }
                if (moving is null || owner.project is not { } project || e.LeftButton != MouseButtonState.Pressed) return;
                if (!clipWasDragged)
                {
                    var delta = e.GetPosition(this) - clipPointerDown;
                    if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                    owner.ClipEditStarting?.Invoke();
                    clipWasDragged = true;
                }
                var locationX = Math.Max(0, e.GetPosition(this).X - mouseOffset);
                var targetFrame = Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)
                    ? (long)Math.Round(Math.Round(owner.scale.XToBeat(locationX)) * project.FramesPerBeat)
                    : (long)Math.Round(locationX / PixelsPerSecond * project.SampleRate);
                if (owner.ActiveTrack is { } movingTrack)
                    ClipBatchOperations.Move(movingGroup, targetFrame - movingOrigin);
                Cursor = Cursors.Hand;
                RefreshDrawing();
            };
            MouseLeftButtonUp += (_, e) =>
            {
                if (draggingPlayhead)
                {
                    draggingPlayhead = false;
                    ReleaseMouseCapture();
                    if (owner.project is { } pProj)
                    {
                        var frame = (long)Math.Max(0, Math.Round(e.GetPosition(this).X / PixelsPerSecond * pProj.SampleRate));
                        owner.PositionSeconds = frame / (double)pProj.SampleRate;
                        owner.SeekRequested?.Invoke(frame);
                    }
                    RefreshDrawing();
                    e.Handled = true;
                    return;
                }
                if (selectingRange)
                {
                    selectingRange = false;
                    if (!rangeMoved && owner.project is { } project)
                    {
                        owner.rangeAnchor = priorAnchor; owner.rangeEdge = priorEdge;
                        var frame = (long)Math.Max(0, Math.Round(e.GetPosition(this).X / PixelsPerSecond * project.SampleRate));
                        owner.PositionSeconds = frame / (double)project.SampleRate;
                        owner.SeekRequested?.Invoke(frame);
                        ReleaseMouseCapture(); RefreshDrawing(); e.Handled = true; return;
                    }
                    ReleaseMouseCapture(); RefreshDrawing(); owner.PlaybackRangeChanged?.Invoke(); e.Handled = true; return;
                }
                if (resizing is not null)
                {
                    if (resizingTrack is not null && duplicateCount > 1 && owner.project is { } proj)
                        DuplicateClip(resizingTrack, resizing, duplicateCount - 1, proj.SampleRate);
                    resizing = null;
                    resizingTrack = null;
                    duplicateCount = 1;
                    ReleaseMouseCapture();
                    if (owner.project is { } rp) owner.SetProject(rp);
                    owner.ProjectChanged?.Invoke();
                    e.Handled = true;
                    return;
                }
                if (moving is null) return;
                moving = null; ReleaseMouseCapture();
                if (owner.project is { } p)
                {
                    if (!clipWasDragged)
                    {
                        owner.HasEditRangeSelection = false;
                        var frame = (long)Math.Max(0, Math.Round(e.GetPosition(this).X / PixelsPerSecond * p.SampleRate));
                        owner.PositionSeconds = frame / (double)p.SampleRate;
                        owner.SeekRequested?.Invoke(frame);
                    }
                    else { owner.SetProject(p); owner.ProjectChanged?.Invoke(); }
                }
                e.Handled = true;
            };
            ContextMenu = new ContextMenu();
            ContextMenuOpening += (_, e) =>
            {
                if (owner.project is not { } project) return;
                var p = Mouse.GetPosition(this);
                var row = owner.RowAt(p.Y);
                MultitrackClip? clickedClip = null;
                if (p.Y >= 28 && row >= 0 && row < project.Tracks.Count)
                {
                    var track = project.Tracks[row];
                    clickedClip = track.Clips.LastOrDefault(c => p.X >= X(c.StartFrame) && p.X <= X(c.StartFrame) + c.SourceDuration.TotalSeconds * c.DurationScale * PixelsPerSecond);
                    owner.SelectTrack(track, clickedClip, activateLive: true, preserveClipSelection: clickedClip is not null && owner.IsClipSelected(clickedClip));
                }
                var clickedBeat = Math.Max(0, Math.Round(owner.scale.XToBeat(p.X)));

                // Keep the visible edit cursor fixed while choosing a split command.
                if (clickedClip is not null) owner.ClipEditStarting?.Invoke();

                var menu = ContextMenu!;
                menu.Items.Clear();
                var insertion = owner.TimelineInsertionTarget(p);
                foreach (var command in owner.CreateInsertionCommands(row < project.Tracks.Count ? project.Tracks[row] : null, insertion.Frame)) menu.Items.Add(command);
                menu.Items.Add(new Separator());
                if (p.Y >= 28 && row >= 0 && row < project.Tracks.Count)
                {
                    menu.Items.Add(owner.CreateSplitCommand(project.Tracks[row], clickedClip));
                    menu.Items.Add(owner.CreateEditCommand(project.Tracks[row], clickedClip));
                }
                if (row >= 0 && row < project.Tracks.Count && owner.GetPlaybackRange() is not null)
                {
                    var selectionTrack = project.Tracks[row];
                    var removeRange = new MenuItem { Header = UiLocalization.GetResource("Sequencer_Clip_RemoveRangeKeepGap") };
                    removeRange.Click += (_, _) => { owner.HasEditRangeSelection = true; owner.SelectionDeleteRequested?.Invoke(selectionTrack); };
                    menu.Items.Add(removeRange);
                }
                if (clickedClip != null)
                {
                    var editTrack = project.Tracks[row];
                    var editClip = clickedClip;
                    void Changed() { owner.ClipEditStarting?.Invoke(); owner.SetProject(project); owner.ProjectChanged?.Invoke(); }
                    var rename = new MenuItem { Header = UiLocalization.GetResource("Ui_Rename") };
                    rename.Click += (_, _) =>
                    {
                        var name = PromptClipValue(UiLocalization.GetResource("Sequencer_Dialog_RenameClipTitle"), UiLocalization.GetResource("Sequencer_Dialog_RenameClipLabel"), editClip.DisplayName);
                        if (string.IsNullOrWhiteSpace(name) || name.Length > 256) return;
                        editClip.Name = name.Trim(); Changed();
                    };
                    menu.Items.Add(rename);
                    var colors = new MenuItem { Header = UiLocalization.GetResource("Sequencer_Clip_ColorMenu") };
                    foreach (var color in new[]
                    {
                        (UiLocalization.GetResource("Sequencer_Clip_ColorDefault"), (string?)null),
                        (UiLocalization.GetResource("Sequencer_Clip_ColorTeal"), "#4CBFB0"),
                        (UiLocalization.GetResource("Sequencer_Clip_ColorBlue"), "#6799D7"),
                        (UiLocalization.GetResource("Sequencer_Clip_ColorYellow"), "#CFAE61"),
                        (UiLocalization.GetResource("Sequencer_Clip_ColorViolet"), "#AB84C2"),
                        (UiLocalization.GetResource("Sequencer_Clip_ColorRed"), "#DB7777")
                    })
                    {
                        var colorItem = new MenuItem { Header = color.Item1, IsCheckable = true, IsChecked = editClip.ColorHex == color.Item2 };
                        colorItem.Click += (_, _) => { editClip.ColorHex = color.Item2; Changed(); };
                        colors.Items.Add(colorItem);
                    }
                    menu.Items.Add(colors);
                    var copyItem = new MenuItem { Header = UiLocalization.GetResource("Ui_Copy") };
                    copyItem.Click += (_, _) => owner.CopySelectedClip();
                    menu.Items.Add(copyItem);
                    var cutItem = new MenuItem { Header = UiLocalization.GetResource("Ui_Cut") };
                    cutItem.Click += (_, _) => owner.CopySelectedClip(cut: true);
                    menu.Items.Add(cutItem);
                    var deleteItem = new MenuItem { Header = UiLocalization.GetResource(owner.SelectedClips.Count > 1 ? "Sequencer_Clip_RemoveMultipleKeepOriginals" : "Sequencer_Clip_RemoveSingleKeepOriginal") };
                    deleteItem.Click += (_, _) => { if (owner.DeleteSelectedClip()) Changed(); };
                    menu.Items.Add(deleteItem);
                    var trim = new MenuItem
                    {
                        Header = UiLocalization.GetResource("Sequencer_Clip_TrimEdges"),
                        ToolTip = UiLocalization.GetResource("Sequencer_Clip_TrimEdgesToolTip")
                    };
                    trim.Click += (_, _) =>
                    {
                        var input = PromptClipValue(UiLocalization.GetResource("Sequencer_Dialog_TrimEdgesTitle"), UiLocalization.GetResource("Sequencer_Dialog_TrimEdgesLabel"),
                            $"{editClip.SourceOffsetFrames};{editClip.SourceOffsetFrames + editClip.SourceFrameCount}");
                        if (input is null) return;
                        var values = input.Split(';');
                        if (values.Length != 2 || !long.TryParse(values[0].Trim(), out var from) || !long.TryParse(values[1].Trim(), out var to))
                        { MessageBox.Show(Window.GetWindow(owner), UiLocalization.GetResource("Sequencer_Dialog_TrimEdgesInvalid")); return; }
                        try { ClipOperations.Execute(project, new("trim", editTrack.Id, editClip.Id, SourceOffset: from, SourceLength: checked(to - from))); Changed(); }
                        catch (Exception error) { MessageBox.Show(Window.GetWindow(owner), error.Message, UiLocalization.GetResource("Sequencer_Dialog_TrimEdgesTitle")); }
                    };
                    menu.Items.Add(trim);
                    var crossfade = new MenuItem
                    {
                        Header = UiLocalization.GetResource("Sequencer_Clip_CrossfadeNext"),
                        IsEnabled = editTrack.Clips.Any(c => c.StartFrame > editClip.StartFrame),
                        ToolTip = UiLocalization.GetResource("Sequencer_Clip_CrossfadeNextTip")
                    };
                    crossfade.Click += (_, _) =>
                    {
                        var input = PromptClipValue(UiLocalization.GetResource("Sequencer_Dialog_CrossfadeTitle"), UiLocalization.GetResource("Sequencer_Dialog_CrossfadeLabel"), "100");
                        if (input is null) return;
                        if (!double.TryParse(input.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var ms)) return;
                        try { ClipOperations.Execute(project, new("crossfade", editTrack.Id, editClip.Id, FadeOutMs: ms)); Changed(); }
                        catch (Exception error) { MessageBox.Show(Window.GetWindow(owner), error.Message, UiLocalization.GetResource("Sequencer_Dialog_CrossfadeTitle")); }
                    };
                    menu.Items.Add(crossfade);
                    var tempoItem = new MenuItem { Header = UiLocalization.GetResource("Sequencer_Clip_MatchTempo"), IsEnabled = !editTrack.IsInstrumentTrack };
                    tempoItem.Click += (_, _) =>
                    {
                        var input = PromptClipValue(UiLocalization.GetResource("Sequencer_Dialog_MatchTempoTitle"), UiLocalization.GetResource("Sequencer_Dialog_MatchTempoLabel"), "120");
                        if (input is null) return;
                        if (!double.TryParse(input.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var sourceBpm) || !double.IsFinite(sourceBpm) || sourceBpm is < 30 or > 300)
                        { MessageBox.Show(Window.GetWindow(owner), UiLocalization.GetResource("Sequencer_Dialog_MatchTempoInvalid")); return; }
                        project.AdaptClipTempo(editTrack, editClip, sourceBpm, project.Bpm); Changed();
                    };
                    menu.Items.Add(tempoItem);
                    var followTempo = new MenuItem
                    {
                        Header = UiLocalization.GetResource("Sequencer_Clip_FollowProjectTempo"),
                        IsCheckable = true,
                        IsChecked = editClip.FollowProjectTempo,
                        IsEnabled = editClip.SourceBpm.HasValue && !editTrack.IsInstrumentTrack,
                        ToolTip = UiLocalization.GetResource("Sequencer_Clip_MatchTempoTip")
                    };
                    followTempo.Click += (_, _) =>
                    {
                        editClip.FollowProjectTempo = followTempo.IsChecked;
                        if (editClip.FollowProjectTempo && editClip.SourceBpm is { } sourceTempo) project.AdaptClipTempo(editTrack, editClip, sourceTempo, project.Bpm);
                        Changed();
                    };
                    menu.Items.Add(followTempo);
                    var originalTempo = new MenuItem { Header = UiLocalization.GetResource("Sequencer_Clip_RestoreOriginalTempo"), IsEnabled = editClip.DurationScale != 1 };
                    originalTempo.Click += (_, _) => { editClip.DurationScale = 1; editClip.FollowProjectTempo = false; editClip.SourceBpm = null; editClip.TargetBpm = null; Changed(); };
                    menu.Items.Add(originalTempo);
                    menu.Items.Add(new Separator());
                    if (row >= 0 && row < project.Tracks.Count && project.Tracks[row].IsInstrumentTrack)
                    {
                        var targetTrack = project.Tracks[row];
                        var itemVst = new MenuItem { Header = UiLocalization.GetResource("Sequencer_Clip_EditVstInstrument") };
                        itemVst.Click += (_, _) => owner.InstrumentRequested?.Invoke(targetTrack);
                        menu.Items.Add(itemVst);
                    }

                    var clipStartBeat = clickedClip.StartFrame / (double)project.FramesPerBeat;
                    var durFrames = clickedClip.SourceFrameCount * clickedClip.DurationScale * project.SampleRate / clickedClip.Source.SampleRate;
                    var clipEndBeat = clipStartBeat + durFrames / project.FramesPerBeat;

                    var itemClipLoop = new MenuItem { Header = UiLocalization.Format("Sequencer_Clip_SetLoopToClip", clickedClip.Source.DisplayName) };
                    itemClipLoop.Click += (_, _) => owner.SetPlaybackRangeBeats(Math.Round(clipStartBeat), Math.Round(clipEndBeat));
                    menu.Items.Add(itemClipLoop);

                    var targetTrackForDup = project.Tracks[row];
                    var clipForDup = clickedClip;
                    var itemDup1 = new MenuItem { Header = UiLocalization.GetResource("Sequencer_Clip_DuplicateOne") };
                    itemDup1.Click += (_, _) =>
                    {
                        owner.ClipEditStarting?.Invoke();
                        DuplicateClip(targetTrackForDup, clipForDup, 1, project.SampleRate);
                        owner.SetProject(project);
                        owner.ProjectChanged?.Invoke();
                    };
                    menu.Items.Add(itemDup1);

                    var itemDup4 = new MenuItem { Header = UiLocalization.GetResource("Sequencer_Clip_Repeat4x") };
                    itemDup4.Click += (_, _) =>
                    {
                        owner.ClipEditStarting?.Invoke();
                        DuplicateClip(targetTrackForDup, clipForDup, 3, project.SampleRate);
                        owner.SetProject(project);
                        owner.ProjectChanged?.Invoke();
                    };
                    menu.Items.Add(itemDup4);
                    var repeatPattern = new MenuItem { Header = UiLocalization.GetResource("Sequencer_Clip_RepeatPattern4x") };
                    repeatPattern.Click += (_, _) => owner.RepeatSelectedPattern(3);
                    menu.Items.Add(repeatPattern);

                    var itemClipGain = new MenuItem { Header = UiLocalization.GetResource("Sequencer_Clip_VolumeAndFades") };
                    itemClipGain.Click += (_, _) =>
                    {
                        if (EditClipGainAndFades(clipForDup))
                        {
                            owner.SetProject(project);
                            owner.ProjectChanged?.Invoke();
                        }
                    };
                    menu.Items.Add(itemClipGain);
                    menu.Items.Add(new Separator());
                }

                var barStart = Math.Floor(clickedBeat / 4) * 4;
                var barNumber = (int)(barStart / 4) + 1;

                var item2Bars = new MenuItem { Header = UiLocalization.Format("SequencerView_Loop2BarsFrom", barNumber) };
                item2Bars.Click += (_, _) => owner.SetPlaybackRangeBeats(barStart, barStart + 8);
                menu.Items.Add(item2Bars);

                var item4Bars = new MenuItem { Header = UiLocalization.Format("SequencerView_Loop4BarsFrom", barNumber) };
                item4Bars.Click += (_, _) => owner.SetPlaybackRangeBeats(barStart, barStart + 16);
                menu.Items.Add(item4Bars);

                var item8Bars = new MenuItem { Header = UiLocalization.Format("SequencerView_Loop8BarsFrom", barNumber) };
                item8Bars.Click += (_, _) => owner.SetPlaybackRangeBeats(barStart, barStart + 32);
                menu.Items.Add(item8Bars);

                menu.Items.Add(new Separator());

                var itemAll = new MenuItem { Header = UiLocalization.GetResource("SequencerView_SetLoopEntireProject") };
                itemAll.Click += (_, _) =>
                {
                    var totalFrames = project.TimelineFrames;
                    var endBeat = totalFrames / (double)project.FramesPerBeat;
                    owner.SetPlaybackRangeBeats(0, Math.Max(4, Math.Ceiling(endBeat)));
                };
                menu.Items.Add(itemAll);

                if (owner.rangeAnchor != null)
                {
                    var itemClear = new MenuItem { Header = UiLocalization.GetResource("Sequencer_Clip_ClearLoopRange") };
                    itemClear.Click += (_, _) => owner.ClearPlaybackRange();
                    menu.Items.Add(itemClear);
                }

                menu.PlacementTarget = this;
                owner.StyleContextMenu(menu);
            };
        }
        private double X(long frame) => frame / (double)owner.project!.SampleRate * PixelsPerSecond;
        public void SetPosition(double seconds)
        {
            position = seconds;
            owner.playheadOverlay.SetCursorX(position * PixelsPerSecond);
        }

        public void RefreshDrawing()
        {
            background = null;
            cachedBackgroundBitmap = null;
            InvalidateVisual();
            owner.playheadOverlay.ForceCursorX(position * PixelsPerSecond);
        }

        protected override void OnRenderSizeChanged(SizeChangedInfo info) { base.OnRenderSizeChanged(info); RefreshDrawing(); }
        private void Text(DrawingContext dc, string text, double x, double y, Brush brush, double size = 10) => dc.DrawText(new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip), new Point(x, y));

        protected override void OnRender(DrawingContext dc)
        {
            if (background is null || cachedBackgroundSize != RenderSize)
            {
                background = new DrawingGroup();
                using (var drawing = background.Open()) DrawBackground(drawing);
                background.Freeze();
                cachedBackgroundSize = RenderSize;
                cachedBackgroundBitmap = RenderBackgroundToBitmap(background, RenderSize);
            }
            if (cachedBackgroundBitmap is not null)
                dc.DrawImage(cachedBackgroundBitmap, new Rect(new Point(), RenderSize));
            else
                dc.DrawDrawing(background);
            DrawRecording(dc);
            if (dropPreview is { } drop && owner.project is { } dropProject)
            {
                var target = owner.TimelineInsertionTarget(drop);
                var x = X(target.Frame);
                var row = owner.RowAt(drop.Y);
                var top = 28 + dropProject.Tracks.Take(row).Sum(owner.TrackHeight);
                var height = row < dropProject.Tracks.Count ? owner.TrackHeight(dropProject.Tracks[row]) : 62;
                dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(45, 80, 190, 250)), new Pen(Brushes.DeepSkyBlue, 1), new Rect(0, top, ActualWidth, height));
                dc.DrawLine(new Pen(Brushes.DeepSkyBlue, 2), new Point(x, top), new Point(x, top + height));
                Text(dc, $"Einfügen · Beat {target.Frame / dropProject.FramesPerBeat + 1:0}", x + 5, top + 4, Brushes.White);
            }
            if (owner.rangeAnchor is { } anchor && owner.rangeEdge is { } edge && anchor != edge)
            {
                var left = owner.scale.BeatToX(Math.Min(anchor, edge));
                var width = owner.scale.BeatToX(Math.Abs(edge - anchor));
                dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(28, 56, 152, 224)), null, new Rect(left, 28, width, Math.Max(0, ActualHeight - 28)));
                dc.DrawRoundedRectangle(new SolidColorBrush(UiTheme.Adapt(Color.FromRgb(24, 90, 140))), new Pen(new SolidColorBrush(UiTheme.Adapt(Color.FromRgb(126, 206, 252))), 1.5), new Rect(left, 2, width, 23), 3, 3);
                dc.DrawRectangle(new SolidColorBrush(UiTheme.Adapt(Color.FromRgb(126, 206, 252))), null, new Rect(left, 2, 6, 23));
                dc.DrawRectangle(new SolidColorBrush(UiTheme.Adapt(Color.FromRgb(126, 206, 252))), null, new Rect(left + width - 6, 2, 6, 23));
                dc.DrawLine(new Pen(new SolidColorBrush(UiTheme.Adapt(Color.FromRgb(126, 206, 252))), 1), new Point(left, 25), new Point(left, ActualHeight));
                dc.DrawLine(new Pen(new SolidColorBrush(UiTheme.Adapt(Color.FromRgb(126, 206, 252))), 1), new Point(left + width, 25), new Point(left + width, ActualHeight));

                var bStart = (int)(Math.Min(anchor, edge) / 4) + 1;
                var bEnd = (int)Math.Ceiling(Math.Max(anchor, edge) / 4);
                var bCount = Math.Max(1, bEnd - bStart + 1);
                var loopTxt = width >= 80 ? UiLocalization.Format("SequencerView_BarBars", bStart, bEnd, bCount) : "🔁";
                Text(dc, loopTxt, left + 9, 6, Brushes.White, 10);
            }
            if (resizing is not null && duplicateCount > 1)
            {
                var startX = X(resizing.StartFrame);
                var clipWidthPx = Math.Max(3, resizing.SourceDuration.TotalSeconds * resizing.DurationScale * PixelsPerSecond);
                var ghostFill = new SolidColorBrush(Color.FromArgb(45, 126, 206, 252));
                var ghostPen = new Pen(new SolidColorBrush(UiTheme.Adapt(Color.FromRgb(126, 206, 252))), 1.2) { DashStyle = DashStyles.Dash };
                for (var k = 1; k < duplicateCount; k++)
                {
                    var gx = startX + k * clipWidthPx;
                    dc.DrawRoundedRectangle(ghostFill, ghostPen, new Rect(gx, resizingRowTop + 5, clipWidthPx, resizingRowHeight - 10), 3, 3);
                }
                Text(dc, $"×{duplicateCount}", startX + duplicateCount * clipWidthPx + 6, resizingRowTop + resizingRowHeight / 2.0 - 7, Brushes.White, 11);
            }
        }

        private System.Windows.Media.Imaging.RenderTargetBitmap? RenderBackgroundToBitmap(DrawingGroup drawing, Size size)
        {
            if (size.Width < 2 || size.Height < 2) return null;
            var dpi = VisualTreeHelper.GetDpi(this);
            var pixelWidth = Math.Max(1, (int)Math.Ceiling(size.Width * dpi.DpiScaleX));
            var pixelHeight = Math.Max(1, (int)Math.Ceiling(size.Height * dpi.DpiScaleY));
            if (pixelWidth > 8192 || pixelHeight > 8192) return null;
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
                dc.DrawDrawing(drawing);
            var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(pixelWidth, pixelHeight, dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
            rtb.Render(visual);
            rtb.Freeze();
            return rtb;
        }

        private void DrawRecording(DrawingContext dc)
        {
            if (owner.recordingTake is not { } take || owner.project is not { } project) return;
            var row = project.Tracks.ToList().FindIndex(track => track.Id == owner.recordingTrackId);
            if (row < 0) return;
            var top = 28 + project.Tracks.Take(row).Sum(owner.TrackHeight);
            var height = owner.TrackHeight(project.Tracks[row]);
            var x = X(owner.recordingStartFrame);
            var end = X(owner.recordingStartFrame + owner.recordingVisibleFrames);
            var left = Math.Max(x, owner.horizontal.HorizontalOffset);
            var right = Math.Min(end, owner.horizontal.HorizontalOffset + Math.Max(1, owner.horizontal.ViewportWidth));
            if (right <= left) return;
            var bounds = new Rect(left, top + 5, right - left, height - 10);
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(210, 70, 24, 30)), new Pen(Brushes.Salmon, 1), bounds);
            var columns = Math.Clamp((int)Math.Ceiling(right - left), 1, recordingMinima.Length);
            var startFrame = (long)((left - x) / PixelsPerSecond * project.SampleRate);
            var endFrame = (long)((right - x) / PixelsPerSecond * project.SampleRate);
            take.ReadPeaks(startFrame, Math.Max(startFrame + 1, endFrame), recordingMinima.AsSpan(0, columns), recordingMaxima.AsSpan(0, columns));
            var middle = top + height / 2;
            var amplitude = Math.Max(1, (height - 28) / 2);
            var geometry = new StreamGeometry();
            using (var ctx = geometry.Open())
            {
                for (var column = 0; column < columns; column++)
                {
                    var px = left + column * (right - left) / columns;
                    ctx.BeginFigure(new Point(px, middle - Math.Min(1, recordingMaxima[column]) * amplitude), false, false);
                    ctx.LineTo(new Point(px, middle - Math.Max(-1, recordingMinima[column]) * amplitude), true, false);
                }
            }
            geometry.Freeze();
            dc.DrawGeometry(null, new Pen(Brushes.Salmon, 1), geometry);
            dc.PushClip(new RectangleGeometry(bounds));
            Text(dc, "● Liveaufnahme", left + 6, top + 7, Brushes.White, 10);
            dc.Pop();
        }

        private void DrawBackground(DrawingContext dc)
        {
            dc.DrawRectangle(new SolidColorBrush(UiTheme.Adapt(Color.FromRgb(255, 255, 255))), null, new Rect(RenderSize));
            // Taktleiste oben visuell absetzen
            dc.DrawRectangle(new SolidColorBrush(UiTheme.Adapt(Color.FromRgb(219, 232, 241))), null, new Rect(0, 0, ActualWidth, 27));
            dc.DrawLine(new Pen(new SolidColorBrush(UiTheme.Adapt(Color.FromRgb(186, 207, 222))), 1), new Point(0, 27), new Point(ActualWidth, 27));

            if (owner.project is not { } project) return;
            var beatWidth = owner.scale.PixelsPerBeat;
            var barWidth = beatWidth * 4;
            var barStep = 1;
            while (barStep * barWidth < 45) barStep *= 2;
            for (var beat = 0; beat * beatWidth < ActualWidth; beat++)
            {
                var bar = beat / 4;
                var isBarStart = beat % 4 == 0;
                if (isBarStart)
                {
                    if (bar % barStep == 0)
                    {
                        var x = beat * beatWidth;
                        dc.DrawLine(new Pen(new SolidColorBrush(UiTheme.Adapt(Color.FromRgb(169, 191, 208))), 1.2), new Point(x, 28), new Point(x, ActualHeight));
                        Text(dc, UiLocalization.Format("SequencerView_Bar", bar + 1), x + 4, 6, new SolidColorBrush(UiTheme.Adapt(Color.FromRgb(52, 76, 99))));
                    }
                }
                else if (beatWidth >= 20)
                {
                    var x = beat * beatWidth;
                    dc.DrawLine(new Pen(new SolidColorBrush(UiTheme.Adapt(Color.FromRgb(213, 226, 236))), 0.7), new Point(x, 28), new Point(x, ActualHeight));
                    if (beatWidth >= 42) Text(dc, $"{bar + 1}.{beat % 4 + 1}", x + 4, 7, Brushes.Gray, 9);
                }
            }
            var top = 28d;
            for (var row = 0; row < project.Tracks.Count; row++)
            {
                var track = project.Tracks[row]; var height = owner.TrackHeight(track);
                dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(row % 2 == 0 ? (byte)14 : (byte)28, 120, 150, 170)), null, new Rect(0, top, ActualWidth, height));
                if (ReferenceEquals(track, owner.ActiveTrack))
                    dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(32, 90, 190, 220)), null, new Rect(0, top, ActualWidth, height));
                dc.DrawLine(new Pen(new SolidColorBrush(UiTheme.Adapt(Color.FromRgb(190, 210, 225))), 1), new Point(0, top + height), new Point(ActualWidth, top + height));
                foreach (var clip in track.Clips)
                {
                    var x = X(clip.StartFrame); var width = Math.Max(3, clip.SourceDuration.TotalSeconds * clip.DurationScale * PixelsPerSecond);
                    var brush = new SolidColorBrush(track.Muted ? Colors.Gray : clip.ColorHex is { } hex ? (Color)ColorConverter.ConvertFromString(hex) : TrackColor(row));
                    dc.PushClip(new RectangleGeometry(new Rect(x, top + 5, width, height - 10)));
                    var selected = owner.IsClipSelected(clip);
                    dc.DrawRoundedRectangle(new SolidColorBrush(selected ? UiTheme.Adapt(Color.FromRgb(223, 236, 246)) : UiTheme.Adapt(Color.FromRgb(242, 247, 251))), new Pen(selected ? Brushes.Gold : brush, selected ? 2 : 1), new Rect(x, top + 5, width, height - 10), 3, 3);
                    var samples = clip.Source.WaveformSamples; var channels = clip.Source.Channels; var count = samples.Length / channels;
                    if (count > 0 && width > 1)
                    {
                        var columns = Math.Max(2, (int)Math.Min(2000, Math.Ceiling(width)));
                        var midY = top + (height - 10) / 2.0;
                        var maxH = Math.Max(1.0, (height - 28) / 2.0);
                        var heights = new double[columns];
                        for (var col = 0; col < columns; col++)
                        {
                            float peak = 0;
                            var sourceStart = clip.Source.FrameCount == 0 ? 0 : clip.SourceOffsetFrames * count / clip.Source.FrameCount;
                            var visibleCount = clip.Source.FrameCount == 0 ? count : clip.SourceFrameCount * count / clip.Source.FrameCount;
                            var from = (int)(sourceStart + col * visibleCount / columns);
                            var to = Math.Max(from + 1, (int)(sourceStart + (col + 1) * visibleCount / columns));
                            for (var i = from; i < Math.Min(to, count); i++) peak = Math.Max(peak, Math.Abs(samples[i * channels]));
                            heights[col] = Math.Max(0.5, Math.Min(1, peak) * maxH);
                        }

                        var geometry = new StreamGeometry();
                        using (var ctx = geometry.Open())
                        {
                            ctx.BeginFigure(new Point(x, midY - heights[0]), true, true);
                            for (var col = 1; col < columns; col++)
                            {
                                var px = x + (double)col * width / (columns - 1);
                                ctx.LineTo(new Point(px, midY - heights[col]), true, false);
                            }
                            for (var col = columns - 1; col >= 0; col--)
                            {
                                var px = x + (double)col * width / (columns - 1);
                                ctx.LineTo(new Point(px, midY + heights[col]), true, false);
                            }
                        }
                        geometry.Freeze();
                        var fillBrush = new SolidColorBrush(Color.FromArgb(90, brush.Color.R, brush.Color.G, brush.Color.B));
                        fillBrush.Freeze();
                        var outlinePen = new Pen(brush, 1);
                        outlinePen.Freeze();
                        dc.DrawGeometry(fillBrush, outlinePen, geometry);
                    }
                    Text(dc, clip.DisplayName, x + 5, top + height - 20, brush);
                    if (clip.HasGainOrFade)
                    {
                        var fadePen = new Pen(new SolidColorBrush(Color.FromArgb(180, 255, 220, 120)), 1.2);
                        fadePen.Freeze();
                        if (clip.FadeInMs > 0)
                        {
                            var fiPx = Math.Min(width * 0.45, clip.FadeInMs / 1000.0 * PixelsPerSecond);
                            dc.DrawLine(fadePen, new Point(x, top + height - 6), new Point(x + fiPx, top + 6));
                        }
                        if (clip.FadeOutMs > 0)
                        {
                            var foPx = Math.Min(width * 0.45, clip.FadeOutMs / 1000.0 * PixelsPerSecond);
                            dc.DrawLine(fadePen, new Point(x + width - foPx, top + 6), new Point(x + width, top + height - 6));
                        }
                        if (clip.GainDb != 0)
                            Text(dc, $"{clip.GainDb:+0.0;-0.0;0} dB", x + 5, top + 6, Brushes.LightGoldenrodYellow, 9);
                    }
                    dc.Pop();
                    var handleRect = new Rect(x + width - 4, top + height / 2.0 - 4, 8, 8);
                    dc.DrawRectangle(Brushes.White, new Pen(brush, 1.2), handleRect);
                }
                top += height;
            }
            for (var y = top + 62; y < ActualHeight; y += 62)
                dc.DrawLine(new Pen(new SolidColorBrush(UiTheme.Adapt(Color.FromRgb(210, 225, 236))), .8), new Point(0, y), new Point(ActualWidth, y));
            if (project.Markers.Count > 0)
            {
                var markerPen = new Pen(new SolidColorBrush(UiTheme.Adapt(Color.FromRgb(126, 206, 252))), 1.1) { DashStyle = DashStyles.Dash };
                markerPen.Freeze();
                var tagBrush = new SolidColorBrush(UiTheme.Adapt(Color.FromRgb(24, 90, 140)));
                tagBrush.Freeze();
                foreach (var marker in project.Markers)
                {
                    var mx = X(marker.Frame);
                    if (mx < 0 || mx > ActualWidth) continue;
                    dc.DrawLine(markerPen, new Point(mx, 27), new Point(mx, ActualHeight));
                    dc.DrawRoundedRectangle(tagBrush, null, new Rect(mx + 1, 2, 76, 16), 2, 2);
                    Text(dc, marker.Name, mx + 5, 3, Brushes.White, 9);
                }
            }
        }

        private void DuplicateClip(MultitrackTrack track, MultitrackClip clip, int additionalCopies, int sampleRate)
        {
            if (additionalCopies <= 0) return;
            var clipLenFrames = (long)Math.Max(1, Math.Round(clip.SourceFrameCount * clip.DurationScale * sampleRate / clip.Source.SampleRate));
            var baseStart = clip.StartFrame;
            var placed = 0;
            var step = 1;
            while (placed < additionalCopies && step < 256)
            {
                var nextStart = baseStart + step * clipLenFrames;
                step++;
                if (track.Clips.Any(c => Math.Abs(c.StartFrame - nextStart) < clipLenFrames / 4)) continue;
                if (owner.project is { } project) ClipOperations.Execute(project, new("duplicate", track.Id, clip.Id, Frame: nextStart));
                placed++;
            }
        }

        private bool HitResizeHandle(MultitrackClip clip, double rowTop, double rowHeight, Point p)
        {
            var rightEdge = X(clip.StartFrame) + Math.Max(3, clip.SourceDuration.TotalSeconds * clip.DurationScale * PixelsPerSecond);
            var midY = rowTop + rowHeight / 2.0;
            return Math.Abs(p.X - rightEdge) <= 6 && Math.Abs(p.Y - midY) <= 7;
        }

        private bool IsOverResizeHandle(Point p)
        {
            if (owner.project is not { } project || p.Y < 28) return false;
            var row = owner.RowAt(p.Y);
            if (row < 0 || row >= project.Tracks.Count) return false;
            var rowTop = 28d;
            for (var r = 0; r < row; r++) rowTop += owner.TrackHeight(project.Tracks[r]);
            var track = project.Tracks[row];
            var rowHeight = owner.TrackHeight(track);
            return track.Clips.Any(c => HitResizeHandle(c, rowTop, rowHeight, p));
        }

        private string? PromptClipValue(string title, string label, string initial)
        {
            var win = new Window { Title = title, Owner = Window.GetWindow(owner), Width = 370, Height = 180, WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize };
            var panel = new StackPanel { Margin = new Thickness(15) };
            panel.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 0, 0, 8) });
            var input = new TextBox { Text = initial, MaxLength = 256 };
            panel.Children.Add(input);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
            var ok = new Button { Content = UiLocalization.GetResource("SampleFactory_Apply"), IsDefault = true, Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(0, 0, 8, 0) };
            ok.Click += (_, _) => win.DialogResult = true;
            buttons.Children.Add(ok); buttons.Children.Add(new Button { Content = UiLocalization.GetResource("Common_Cancel"), IsCancel = true, Padding = new Thickness(8, 3, 8, 3) });
            panel.Children.Add(buttons); win.Content = panel;
            return win.ShowDialog() == true ? input.Text : null;
        }

        private bool EditClipGainAndFades(MultitrackClip clip)
        {
            var win = new Window
            {
                Title = $"Clip: {clip.Source.DisplayName}",
                Width = 320,
                Height = 215,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = Window.GetWindow(owner),
                ResizeMode = ResizeMode.NoResize,
                Background = new SolidColorBrush(UiTheme.Adapt(Color.FromRgb(22, 29, 34))),
                Foreground = Brushes.White
            };
            var grid = new Grid { Margin = new Thickness(12) };
            for (var i = 0; i < 4; i++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
            grid.ColumnDefinitions.Add(new ColumnDefinition());

            TextBox AddRow(int r, string label, string initial)
            {
                var tb = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 8, 4) };
                var box = new TextBox { Text = initial, Margin = new Thickness(0, 4, 0, 4) };
                Grid.SetRow(tb, r); Grid.SetColumn(tb, 0);
                Grid.SetRow(box, r); Grid.SetColumn(box, 1);
                grid.Children.Add(tb); grid.Children.Add(box);
                return box;
            }

            var gainBox = AddRow(0, "Lautstärke (dB):", clip.GainDb.ToString("0.0", CultureInfo.InvariantCulture));
            var fiBox = AddRow(1, "Fade-In (ms):", clip.FadeInMs.ToString("0", CultureInfo.InvariantCulture));
            var foBox = AddRow(2, "Fade-Out (ms):", clip.FadeOutMs.ToString("0", CultureInfo.InvariantCulture));

            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
            var ok = new Button { Content = "OK", Width = 75, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
            var cancel = new Button { Content = UiLocalization.GetResource("Common_Cancel"), Width = 85, IsCancel = true };
            ok.Click += (_, _) => { win.DialogResult = true; win.Close(); };
            btns.Children.Add(ok); btns.Children.Add(cancel);
            Grid.SetRow(btns, 3); Grid.SetColumnSpan(btns, 2);
            grid.Children.Add(btns);
            win.Content = grid;
            if (win.ShowDialog() != true) return false;

            if (double.TryParse(gainBox.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var g)) clip.GainDb = g;
            if (double.TryParse(fiBox.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var fi)) clip.FadeInMs = fi;
            if (double.TryParse(foBox.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var fo)) clip.FadeOutMs = fo;
            return true;
        }
    }

    private sealed class SequencerPlayheadOverlay : FrameworkElement
    {
        private static readonly Pen PlayheadPen = CreatePlayheadPen();
        private double cursorX;
        private double lastDrawnX = double.NaN;

        private static Pen CreatePlayheadPen()
        {
            var pen = new Pen(Brushes.Orange, 1.5);
            pen.Freeze();
            return pen;
        }

        public void SetCursorX(double x)
        {
            cursorX = x;
            if (!double.IsNaN(lastDrawnX) && Math.Abs(x - lastDrawnX) < 0.25)
                return;
            InvalidateVisual();
        }

        public void ForceCursorX(double x)
        {
            cursorX = x;
            lastDrawnX = double.NaN;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            var cursor = cursorX;
            lastDrawnX = cursor;
            if (ActualHeight < 2) return;
            dc.DrawLine(PlayheadPen, new Point(cursor, 22), new Point(cursor, ActualHeight));
            var handle = new StreamGeometry();
            using (var geo = handle.Open())
            {
                geo.BeginFigure(new Point(cursor - 6, 13), true, true);
                geo.LineTo(new Point(cursor + 6, 13), true, false);
                geo.LineTo(new Point(cursor + 6, 20), true, false);
                geo.LineTo(new Point(cursor, 27), true, false);
                geo.LineTo(new Point(cursor - 6, 20), true, false);
            }
            handle.Freeze();
            dc.DrawGeometry(Brushes.Orange, null, handle);
        }
    }
}