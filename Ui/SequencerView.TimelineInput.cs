using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace WaveBenchPro;

/// <summary>Spurköpfe links, gemeinsame Zeitleiste rechts. Clips referenzieren Audiodokumente.</summary>
public sealed partial class SequencerView
{
    private sealed partial class SequencerTimeline : FrameworkElement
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
            AttachContextMenu();
        }
    }
}
