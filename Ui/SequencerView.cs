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
        if (!track.SupportsInstrumentSelection)
            AudioInsertRequested?.Invoke(track.Id, (long)Math.Max(0, Math.Round(PositionSeconds * (project?.SampleRate ?? 44100))));
        else if (!track.IsInstrumentTrack || chooseInstrument) InstrumentChangeRequested?.Invoke(track);
        else InstrumentRequested?.Invoke(track);
    }
    public event Action<MultitrackTrack>? TrackRecordRequested;
    public event Action<MultitrackTrack, double>? TrackQuantizeRequested;
    public event Action<MultitrackTrack>? TrackMidiReRenderRequested;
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
        return track is null || track.SupportsInstrumentSelection || track.Clips.Count == 0;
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
}