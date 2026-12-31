using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace WaveBenchPro;

public sealed class WaveformView : FrameworkElement
{
    private float[] samples = Array.Empty<float>();
    private int channels = 1;
    private int sampleRate = 1;
    private int timelineFrameCount;
    private WaveformPeakCache? peakCache;
    private int viewportStart;
    private int viewportFrames;
    private double verticalZoom = 1;
    private int? dragStart;
    private int? selectionStart;
    private int? selectionEnd;
    private Selection? lastNonEmptySelection;
    private readonly Stack<(int ViewportStart, int ViewportFrames, double VerticalZoom)> zoomHistory = new();
    private IReadOnlyList<ProjectMarker> markers = Array.Empty<ProjectMarker>();
    private int? hoverFrame;
    private DrawingGroup? cachedBaseDrawing;
    private System.Windows.Media.Imaging.RenderTargetBitmap? cachedBaseBitmap;
    private Size cachedBaseSize;
    private bool baseDrawingInvalid = true;
    private SpectrogramCache? spectrogram;
    private System.Windows.Media.Imaging.BitmapSource? spectrogramImage;
    private bool spectrogramMode;
    private double? playbackCursorFrame;
    private double lastDrawnCursorX = double.NaN;
    private bool draggingPlaybackCursor;

    private static readonly Pen cursorPen = new(new SolidColorBrush(UiTheme.Adapt(Color.FromRgb(53, 105, 145))), 1.5);
    private static readonly Pen playbackCursorPen = new(new SolidColorBrush(UiTheme.Adapt(Color.FromRgb(35, 108, 157))), 2.0);
    private static readonly Pen hoverPen = new(new SolidColorBrush(Color.FromArgb(190, 215, 245, 245)), 1.5) { DashStyle = DashStyles.Dot };

    static WaveformView()
    {
        cursorPen.Freeze();
        playbackCursorPen.Freeze();
        hoverPen.Freeze();
    }

    public event EventHandler? SelectionChanged;
    internal void RefreshTheme() => InvalidateBaseDrawing();
    public event EventHandler? ViewportChanged;
    public event Action<Vst3InstrumentDescriptor>? InstrumentDropped;
    public event Action<int>? PlaybackCursorSeekRequested;

    public bool IsDraggingPlaybackCursor => draggingPlaybackCursor;
    private int? stoppedCursorFrame;
    public int CursorSample => stoppedCursorFrame ?? selectionEnd ?? selectionStart ?? viewportStart;

    internal void SetStoppedCursor(int frame)
    {
        stoppedCursorFrame = Math.Clamp(frame, 0, FrameCount);
        if (EnsureCursorVisible(stoppedCursorFrame.Value)) baseDrawingInvalid = true;
        InvalidateVisual();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }
    internal (int Start, int Count) Viewport => (viewportStart, viewportFrames);

    public WaveformView()
    {
        Focusable = true;
        Cursor = Cursors.Cross;
        SnapsToDevicePixels = true;
        AllowDrop = true;
        DragOver += (_, e) =>
        {
            if (e.Data.GetDataPresent("WaveBench.Vst3Instrument") || e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effects = DragDropEffects.Copy;
                e.Handled = true;
            }
        };
        Drop += (_, e) =>
        {
            if (e.Data.GetDataPresent("WaveBench.Vst3Instrument") && e.Data.GetData("WaveBench.Vst3Instrument") is Vst3InstrumentDescriptor vsti)
            {
                InstrumentDropped?.Invoke(vsti);
                e.Handled = true;
            }
        };
    }

    /// <summary>Aktualisiert den flüssigen Abspielcursor (subpixelgenau), ohne die bestehende Auswahl zu zerstören.</summary>
    public void SetPlaybackCursor(double? frame)
    {
        if (!frame.HasValue) draggingPlaybackCursor = false;
        else if (draggingPlaybackCursor) return;
        if (playbackCursorFrame == frame) return;
        playbackCursorFrame = frame;
        if (frame.HasValue)
        {
            var cursor = (int)Math.Clamp(Math.Round(frame.Value), 0, FrameCount);
            if (EnsureCursorVisible(cursor)) baseDrawingInvalid = true;
            if (!baseDrawingInvalid && !double.IsNaN(lastDrawnCursorX) && FrameCount > 0)
            {
                var plot = GetPlotBounds();
                if (plot.Width > 1 && Math.Abs(XAt(frame.Value, plot) - lastDrawnCursorX) < 0.25)
                    return;
            }
        }
        else
        {
            lastDrawnCursorX = double.NaN;
        }
        InvalidateVisual();
    }

    public void SetAudio(float[] audioSamples, int audioChannels, int audioSampleRate)
    {
        stoppedCursorFrame = null;
        UpdateAudio(audioSamples, audioChannels, audioSampleRate);
        viewportStart = 0;
        viewportFrames = FrameCount;
        verticalZoom = 1;
        selectionStart = null;
        selectionEnd = null;
        InvalidateBaseDrawing();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
        NotifyViewportChanged();
    }

    /// <summary>Wechselt die Audiodaten, behält aber Zoom, Viewport und Auswahl bei.</summary>
    public void UpdateAudio(float[] audioSamples, int audioChannels, int audioSampleRate)
        => UpdateAudioCore(audioSamples, audioChannels, audioSampleRate, audioSamples.Length / audioChannels);

    internal void UpdateDocument(AudioDocument document)
    {
        if (document.IsStreaming)
            UpdateAudioCore(document.WaveformSamples, document.Channels, document.SampleRate, document.FrameCount);
        else
            UpdateAudio(document.Samples, document.Channels, document.SampleRate);
    }

    private void UpdateAudioCore(float[] audioSamples, int audioChannels, int audioSampleRate, int totalFrames)
    {
        samples = audioSamples;
        channels = audioChannels;
        sampleRate = audioSampleRate;
        timelineFrameCount = totalFrames;
        stoppedCursorFrame = stoppedCursorFrame.HasValue ? Math.Clamp(stoppedCursorFrame.Value, 0, FrameCount) : null;
        peakCache = null;
        // Undoing an appended recording can put the old viewport beyond the new EOF.
        // Preserve its width where possible, then move it into the remaining document.
        viewportFrames = Math.Clamp(viewportFrames, 1, Math.Max(1, FrameCount));
        viewportStart = Math.Clamp(viewportStart, 0, Math.Max(0, FrameCount - viewportFrames));
        selectionStart = selectionStart.HasValue ? Math.Clamp(selectionStart.Value, 0, FrameCount) : null;
        selectionEnd = selectionEnd.HasValue ? Math.Clamp(selectionEnd.Value, 0, FrameCount) : null;
        InvalidateBaseDrawing();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
        NotifyViewportChanged();
    }

    /// <summary>
    /// Zeigt einen kleinen, gleichmäßig über die gesamte Datei verteilten Vorschau-Puffer,
    /// behält aber die echte Timeline für Auswahl und Wiedergabe bei.
    /// </summary>
    public void SetStreamingPreview(float[] previewSamples, int audioChannels, int audioSampleRate, int totalFrames)
    {
        stoppedCursorFrame = null;
        samples = previewSamples;
        channels = audioChannels;
        sampleRate = audioSampleRate;
        timelineFrameCount = totalFrames;
        peakCache = null;
        viewportStart = 0;
        viewportFrames = FrameCount;
        verticalZoom = 1;
        selectionStart = null;
        selectionEnd = null;
        InvalidateBaseDrawing();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
        NotifyViewportChanged();
    }

    internal void SetPeakCache(WaveformPeakCache? cache)
    {
        peakCache = cache;
        InvalidateBaseDrawing();
    }

    internal void SetSpectrogram(SpectrogramCache? cache)
    {
        if (ReferenceEquals(spectrogram, cache)) return;
        spectrogram = cache;
        if (cache is not null)
        {
            var bmp = System.Windows.Media.Imaging.BitmapSource.Create(
                cache.Width,
                cache.Height,
                96,
                96,
                PixelFormats.Bgra32,
                null,
                cache.Bgra32Pixels,
                cache.Width * 4);
            bmp.Freeze();
            spectrogramImage = bmp;
        }
        else
        {
            spectrogramImage = null;
        }
        InvalidateBaseDrawing();
    }

    public void SetSpectrogramMode(bool enabled)
    {
        if (spectrogramMode == enabled) return;
        spectrogramMode = enabled;
        InvalidateBaseDrawing();
    }

    public Selection? GetSelection()
    {
        if (!selectionStart.HasValue || !selectionEnd.HasValue) return null;
        var start = Math.Min(selectionStart.Value, selectionEnd.Value);
        var end = Math.Max(selectionStart.Value, selectionEnd.Value);
        return end > start ? new Selection(start, end) : null;
    }

    private void RememberSelection()
    {
        if (GetSelection() is { } sel)
            lastNonEmptySelection = sel;
    }

    public bool RestoreLastSelection()
    {
        if (lastNonEmptySelection is not { } sel || FrameCount == 0) return false;
        var start = Math.Clamp(sel.StartSample, 0, FrameCount);
        var end = Math.Clamp(sel.EndSample, 0, FrameCount);
        if (end <= start) return false;
        SetSelection(start, end);
        return true;
    }

    public void SetMarkers(IReadOnlyList<ProjectMarker> value)
    {
        markers = value ?? Array.Empty<ProjectMarker>();
        InvalidateBaseDrawing();
    }

    public void SetCursor(int frame, bool notifySelectionChanged = true)
    {
        stoppedCursorFrame = null;
        RememberSelection();
        var cursor = Math.Clamp(frame, 0, FrameCount);
        selectionStart = cursor;
        selectionEnd = cursor;
        var viewportChanged = EnsureCursorVisible(cursor);
        if (viewportChanged) baseDrawingInvalid = true;
        InvalidateVisual();
        if (notifySelectionChanged) SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Setzt einen Bereich exakt in Frames, etwa aus der Zeit-Eingabe.</summary>
    public void SetSelection(int startFrame, int endFrame)
    {
        stoppedCursorFrame = null;
        selectionStart = Math.Clamp(startFrame, 0, FrameCount);
        selectionEnd = Math.Clamp(endFrame, 0, FrameCount);
        if (EnsureCursorVisible(selectionEnd.Value)) baseDrawingInvalid = true;
        InvalidateVisual();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Bewegt den Cursor sample-genau; mit extend wird die Auswahl verändert.</summary>
    public void MoveCursor(int deltaFrames, bool extend)
    {
        if (FrameCount == 0) return;
        var currentCursor = CursorSample;
        stoppedCursorFrame = null;
        if (extend)
        {
            var anchor = selectionStart ?? CursorSample;
            var end = selectionEnd ?? CursorSample;
            var target = Math.Clamp(end + deltaFrames, 0, FrameCount);
            selectionStart = anchor;
            selectionEnd = target;
            if (EnsureCursorVisible(target)) baseDrawingInvalid = true;
        }
        else
        {
            RememberSelection();
            var target = Math.Clamp(currentCursor + deltaFrames, 0, FrameCount);
            selectionStart = target;
            selectionEnd = target;
            if (EnsureCursorVisible(target)) baseDrawingInvalid = true;
        }
        InvalidateVisual();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    private bool EnsureCursorVisible(int frame)
    {
        var previous = viewportStart;
        if (frame < viewportStart) viewportStart = frame;
        else if (frame > (long)viewportStart + viewportFrames) viewportStart = frame - viewportFrames;
        viewportStart = Math.Clamp(viewportStart, 0, Math.Max(0, FrameCount - viewportFrames));
        return viewportStart != previous;
    }

    public void SelectAll()
    {
        stoppedCursorFrame = null;
        if (FrameCount == 0) return;
        selectionStart = 0;
        selectionEnd = FrameCount;
        InvalidateBaseDrawing();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    private void PushZoomHistory()
    {
        if (FrameCount <= 0) return;
        var state = (viewportStart, Math.Max(1, viewportFrames), verticalZoom);
        if (zoomHistory.Count == 0 || zoomHistory.Peek() != state)
            zoomHistory.Push(state);
    }

    public bool ZoomToSelection()
    {
        if (FrameCount == 0 || GetSelection() is not { } sel) return false;
        PushZoomHistory();
        viewportStart = Math.Clamp(sel.StartSample, 0, Math.Max(0, FrameCount - 1));
        viewportFrames = Math.Clamp(sel.Length, 1, FrameCount - viewportStart);
        InvalidateBaseDrawing();
        NotifyViewportChanged();
        return true;
    }

    public bool RestorePreviousZoom()
    {
        if (zoomHistory.Count == 0 || FrameCount == 0) return false;
        var (start, frames, vZoom) = zoomHistory.Pop();
        viewportFrames = Math.Clamp(frames, 1, FrameCount);
        viewportStart = Math.Clamp(start, 0, Math.Max(0, FrameCount - viewportFrames));
        verticalZoom = Math.Clamp(vZoom, 0.25, 16);
        InvalidateBaseDrawing();
        NotifyViewportChanged();
        return true;
    }

    public void ZoomIn() => Zoom(0.75);
    public void ZoomOut() => Zoom(1.33);
    public void ZoomVerticalIn() => ZoomVertical(1.45);
    public void ZoomVerticalOut() => ZoomVertical(1 / 1.45);
    public void ResetHorizontalZoom()
    {
        PushZoomHistory();
        viewportStart = 0;
        viewportFrames = FrameCount;
        InvalidateBaseDrawing();
        NotifyViewportChanged();
    }
    public void ResetVerticalZoom()
    {
        PushZoomHistory();
        verticalZoom = 1;
        InvalidateBaseDrawing();
    }
    public void ShowAll()
    {
        PushZoomHistory();
        viewportStart = 0;
        viewportFrames = FrameCount;
        verticalZoom = 1;
        InvalidateBaseDrawing();
        NotifyViewportChanged();
    }

    /// <summary>Gesamtzahl der Frames der aktuellen Datei (Timeline, nicht Vorschau-Puffer).</summary>
    public int FrameCount => timelineFrameCount;
    public int ViewportFrames => viewportFrames;
    public int ViewportStart => viewportStart;
    public bool PreserveScaleOnResize { get; set; }
    private double lastPositivePlotWidth;
    private double? resizeFramesPerPixel;
    private void NotifyViewportChanged()
    {
        resizeFramesPerPixel = null;
        ViewportChanged?.Invoke(this, EventArgs.Empty);
    }
    public bool IsScrollBarVisible => viewportFrames < FrameCount;

    /// <summary>Verschiebt den sichtbaren Ausschnitt; die Breite bleibt unverändert.</summary>
    public void SetViewportStart(int start)
    {
        if (FrameCount == 0) return;
        viewportFrames = Math.Clamp(viewportFrames, 1, FrameCount);
        var next = Math.Clamp(start, 0, Math.Max(0, FrameCount - viewportFrames));
        if (next == viewportStart) return;
        viewportStart = next;
        InvalidateBaseDrawing();
        NotifyViewportChanged();
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        var plotWidth = Math.Max(0, sizeInfo.NewSize.Width - 48);
        if (PreserveScaleOnResize && plotWidth > 0 && lastPositivePlotWidth > 0 &&
            FrameCount > 0 && (resizeFramesPerPixel.HasValue || viewportFrames < FrameCount))
        {
            // Adapt the existing viewport to the available pixels, not the zoom
            // history, selection or cursor. Whole-file fit remains whole-file fit.
            resizeFramesPerPixel ??= viewportFrames / lastPositivePlotWidth;
            // At the file end leave unused time blank rather than stretching the
            // remaining samples or moving the user's scroll position.
            viewportFrames = (int)Math.Clamp(Math.Round(resizeFramesPerPixel.Value * plotWidth), 1,
                int.MaxValue - viewportStart);
            ViewportChanged?.Invoke(this, EventArgs.Empty);
        }
        if (plotWidth > 0) lastPositivePlotWidth = plotWidth;
        InvalidateBaseDrawing();
    }

    protected override void OnRender(DrawingContext context)
    {
        base.OnRender(context);
        if (baseDrawingInvalid || cachedBaseDrawing is null || cachedBaseSize != RenderSize)
        {
            cachedBaseDrawing = BuildBaseDrawing();
            cachedBaseSize = RenderSize;
            cachedBaseBitmap = RenderDrawingToBitmap(cachedBaseDrawing, RenderSize);
            baseDrawingInvalid = false;
        }
        if (cachedBaseBitmap is not null)
            context.DrawImage(cachedBaseBitmap, new Rect(new Point(), RenderSize));
        else
            context.DrawDrawing(cachedBaseDrawing);
        var effectiveWidth = ActualWidth > 0 ? ActualWidth : RenderSize.Width;
        var effectiveHeight = ActualHeight > 0 ? ActualHeight : RenderSize.Height;
        if (FrameCount == 0 || effectiveWidth < 2 || effectiveHeight < 2) return;
        var plot = GetPlotBounds();
        DrawSelection(context, plot);
        DrawHover(context, plot);
        DrawCursor(context, plot);
    }

    private System.Windows.Media.Imaging.RenderTargetBitmap? RenderDrawingToBitmap(DrawingGroup drawing, Size size)
    {
        if (size.Width < 2 || size.Height < 2) return null;
        var dpi = VisualTreeHelper.GetDpi(this);
        var pixelWidth = Math.Max(1, (int)Math.Ceiling(size.Width * dpi.DpiScaleX));
        var pixelHeight = Math.Max(1, (int)Math.Ceiling(size.Height * dpi.DpiScaleY));
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
            dc.DrawDrawing(drawing);
        var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(pixelWidth, pixelHeight, dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        rtb.Render(visual);
        rtb.Freeze();
        return rtb;
    }

    private DrawingGroup BuildBaseDrawing()
    {
        var drawing = new DrawingGroup();
        using (var context = drawing.Open())
        {
            var bounds = new Rect(new Point(), RenderSize);
            context.DrawRectangle(new SolidColorBrush(UiTheme.Adapt(Color.FromRgb(255, 255, 255))), null, bounds);
            var effectiveWidth = ActualWidth > 0 ? ActualWidth : bounds.Width;
            var effectiveHeight = ActualHeight > 0 ? ActualHeight : bounds.Height;
            if (FrameCount == 0 || effectiveWidth < 2 || effectiveHeight < 2)
            {
                DrawCenteredText(context, UiLocalization.GetResource("WaveformView_WaveformWillAppearHere"), bounds, UiTheme.Adapt(Color.FromRgb(122, 145, 158)));
            }
            else
            {
                var plot = GetPlotBounds();
                DrawRulers(context, bounds, plot);
                if (spectrogramMode)
                    DrawSpectrogram(context, plot);
                else
                    DrawWaveform(context, plot);
                DrawGrid(context, plot);
                DrawMarkers(context, plot);
            }
        }
        drawing.Freeze();
        return drawing;
    }

    private bool ShouldDragPlaybackCursor(Point position)
    {
        if (!playbackCursorFrame.HasValue || FrameCount == 0) return false;
        var plot = GetPlotBounds();
        if (position.Y < plot.Top && position.X >= plot.Left && position.X <= plot.Right) return true;
        var playFrame = playbackCursorFrame.Value;
        if (playFrame < viewportStart || playFrame > (long)viewportStart + viewportFrames) return false;
        return Math.Abs(position.X - XAt(playFrame, plot)) <= 8;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        stoppedCursorFrame = null;
        var pos = e.GetPosition(this);
        if (ShouldDragPlaybackCursor(pos))
        {
            Focus();
            CaptureMouse();
            draggingPlaybackCursor = true;
            playbackCursorFrame = FrameAt(pos.X);
            InvalidateVisual();
            e.Handled = true;
            return;
        }
        Focus();
        CaptureMouse();
        RememberSelection();
        dragStart = FrameAt(pos.X);
        selectionStart = dragStart;
        selectionEnd = dragStart;
        InvalidateVisual();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var pos = e.GetPosition(this);
        if (draggingPlaybackCursor)
        {
            playbackCursorFrame = FrameAt(pos.X);
            Cursor = Cursors.SizeWE;
            InvalidateVisual();
            return;
        }
        hoverFrame = FrameAt(pos.X);
        Cursor = ShouldDragPlaybackCursor(pos) ? Cursors.SizeWE : Cursors.Cross;
        if (dragStart.HasValue && IsMouseCaptured) selectionEnd = hoverFrame;
        InvalidateVisual();
        if (dragStart.HasValue) SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (draggingPlaybackCursor)
        {
            draggingPlaybackCursor = false;
            var targetFrame = FrameAt(e.GetPosition(this).X);
            playbackCursorFrame = targetFrame;
            ReleaseMouseCapture();
            Cursor = ShouldDragPlaybackCursor(e.GetPosition(this)) ? Cursors.SizeWE : Cursors.Cross;
            InvalidateVisual();
            PlaybackCursorSeekRequested?.Invoke(targetFrame);
            e.Handled = true;
            return;
        }
        if (!dragStart.HasValue) return;
        selectionEnd = FrameAt(e.GetPosition(this).X);
        if (selectionEnd == dragStart)
        {
            selectionStart = selectionEnd;
        }
        dragStart = null;
        ReleaseMouseCapture();
        InvalidateVisual();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        hoverFrame = null;
        InvalidateVisual();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
    {
        stoppedCursorFrame = null;
        // Rechtsklick innerhalb der bestehenden Auswahl: Auswahl behalten, damit
        // das Kontextmenü „Neu aus Auswahl“ exakt diesen Bereich verwenden kann.
        var x = e.GetPosition(this).X;
        var selection = GetSelection();
        var plot = GetPlotBounds();
        if (selection.HasValue &&
            x >= XAt(selection.Value.StartSample, plot) &&
            x <= XAt(selection.Value.EndSample, plot))
        {
            return;
        }

        // Außerhalb der Auswahl setzt Rechtsklick nur den Cursor.
        selectionStart = null;
        selectionEnd = FrameAt(x);
        InvalidateVisual();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        if (FrameCount == 0 || e.Delta == 0) return;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            ZoomVertical(e.Delta > 0 ? 1.45 : 1 / 1.45);
            e.Handled = true;
            return;
        }
        PushZoomHistory();
        var anchor = FrameAt(e.GetPosition(this).X);
        var factor = e.Delta > 0 ? 0.75 : 1.33;
        var nextFrames = ScaledViewportFrames(viewportFrames, factor, FrameCount);
        var relative = (anchor - viewportStart) / (double)Math.Max(1, viewportFrames);
        viewportStart = Math.Clamp(anchor - (int)(relative * nextFrames), 0, Math.Max(0, FrameCount - nextFrames));
        viewportFrames = nextFrames;
        InvalidateBaseDrawing();
        NotifyViewportChanged();
        e.Handled = true;
    }

    private void Zoom(double factor)
    {
        if (FrameCount == 0) return;
        PushZoomHistory();
        var anchor = GetSelection() is { } sel
            ? (sel.StartSample + sel.EndSample) / 2
            : (selectionStart ?? (viewportStart + viewportFrames / 2));
        var nextFrames = ScaledViewportFrames(viewportFrames, factor, FrameCount);
        viewportStart = Math.Clamp(anchor - (int)((anchor - viewportStart) / (double)Math.Max(1, viewportFrames) * nextFrames), 0, Math.Max(0, FrameCount - nextFrames));
        viewportFrames = nextFrames;
        InvalidateBaseDrawing();
        NotifyViewportChanged();
    }

    private void ZoomVertical(double factor)
    {
        verticalZoom = Math.Clamp(verticalZoom * factor, 0.25, 16);
        InvalidateBaseDrawing();
    }

    internal static int ScaledViewportFrames(int currentFrames, double factor, int totalFrames) =>
        (int)Math.Clamp(Math.Round(currentFrames * factor), 1d, totalFrames);

    private int FrameCountCore => timelineFrameCount;

    private void InvalidateBaseDrawing()
    {
        baseDrawingInvalid = true;
        lastDrawnCursorX = double.NaN;
        InvalidateVisual();
    }

    private void DrawMarkers(DrawingContext context, Rect plot)
    {
        if (markers.Count == 0 || FrameCount == 0) return;
        var markerPen = new Pen(new SolidColorBrush(UiTheme.Adapt(Color.FromRgb(126, 206, 252))), 1.2) { DashStyle = DashStyles.Dash };
        markerPen.Freeze();
        var tagBrush = new SolidColorBrush(UiTheme.Adapt(Color.FromRgb(24, 90, 140)));
        tagBrush.Freeze();
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var typeface = new Typeface("Segoe UI");
        foreach (var marker in markers)
        {
            if (marker.Frame < viewportStart || marker.Frame > (long)viewportStart + viewportFrames) continue;
            var x = XAt(marker.Frame, plot);
            context.DrawLine(markerPen, new Point(x, plot.Top), new Point(x, plot.Bottom));
            var text = new FormattedText(marker.Name, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, 10, Brushes.White, dpi);
            var tagRect = new Rect(x + 2, plot.Top + 2, Math.Min(120, text.Width + 8), text.Height + 2);
            context.DrawRoundedRectangle(tagBrush, null, tagRect, 2, 2);
            context.DrawText(text, new Point(x + 6, plot.Top + 3));
        }
    }

    private void DrawGrid(DrawingContext context, Rect bounds)
    {
        var pen = new Pen(new SolidColorBrush(UiTheme.Adapt(Color.FromRgb(213, 227, 238))), 1);
        var rows = Math.Max(1, channels);
        for (var channel = 0; channel < rows; channel++)
        {
            var top = bounds.Top + channel * bounds.Height / rows;
            var middle = top + bounds.Height / rows / 2;
            context.DrawLine(pen, new Point(bounds.Left, middle), new Point(bounds.Right, middle));
        }
        for (var column = 1; column < 8; column++)
        {
            var x = bounds.Left + bounds.Width * column / 8;
            context.DrawLine(pen, new Point(x, bounds.Top), new Point(x, bounds.Bottom));
        }
    }

    private void DrawSelection(DrawingContext context, Rect bounds)
    {
        var selection = GetSelection();
        if (!selection.HasValue) return;
        var start = XAt(selection.Value.StartSample, bounds);
        var end = XAt(selection.Value.EndSample, bounds);
        if (end < bounds.Left || start > bounds.Right) return;
        var color = dragStart.HasValue ? Color.FromArgb(170, 255, 214, 64) : Color.FromArgb(120, 245, 205, 72);
        context.DrawRectangle(new SolidColorBrush(color), null, new Rect(Math.Max(bounds.Left, start), bounds.Top, Math.Min(bounds.Right, end) - Math.Max(bounds.Left, start), bounds.Height));
        var handle = new Pen(new SolidColorBrush(UiTheme.Adapt(Color.FromRgb(255, 224, 64))), 2);
        context.DrawLine(handle, new Point(start, bounds.Top), new Point(start, bounds.Bottom));
        context.DrawLine(handle, new Point(end, bounds.Top), new Point(end, bounds.Bottom));
    }

    private void DrawWaveform(DrawingContext context, Rect bounds)
    {
        var pen = new Pen(new SolidColorBrush(UiTheme.Adapt(Color.FromRgb(86, 182, 232))), 1);
        var visibleEnd = Math.Min(FrameCount, viewportStart + viewportFrames);
        var framesPerPixel = Math.Max(1.0, viewportFrames / Math.Max(1, bounds.Width));
        for (var channel = 0; channel < channels; channel++)
        {
            var top = bounds.Top + channel * bounds.Height / channels;
            var halfHeight = Math.Max(1, (bounds.Height / channels / 2 - 3) * verticalZoom);
            var middle = top + bounds.Height / channels / 2;
            var geometry = new StreamGeometry();
            var rmsGeometry = new StreamGeometry();
            var width = (int)bounds.Width;
            if (width <= 0) continue;
            var mins = new float[width];
            var maxs = new float[width];
            var rmss = new float[width];
            using (var drawing = geometry.Open())
            {
                for (var x = 0; x < width; x++)
                {
                    var first = viewportStart + (int)(x * framesPerPixel);
                    if (first >= visibleEnd) continue;
                    var last = Math.Min(visibleEnd, viewportStart + (int)((x + 1) * framesPerPixel) + 1);
                    float min = 0, max = 0;
                    double rmsSq = 0;
                    var rmsCount = 0;
                    if (peakCache is { } cache && cache.Channels == channels)
                    {
                        var level = cache.SelectLevel(framesPerPixel);
                        var bucketCount = level.BucketCount / channels;
                        var firstBucket = (int)Math.Clamp(first / (long)level.FramesPerPeak, 0, bucketCount - 1);
                        var lastBucket = (int)Math.Clamp((last + (long)level.FramesPerPeak - 1) / level.FramesPerPeak, firstBucket + 1L, bucketCount);
                        for (var bucket = firstBucket; bucket < lastBucket; bucket++)
                        {
                            var index = bucket * channels + channel;
                            min = Math.Min(min, level.Minimums[index]);
                            max = Math.Max(max, level.Maximums[index]);
                            if (level.Rms is not null)
                            {
                                var r = level.Rms[index];
                                rmsSq += (double)r * r;
                                rmsCount++;
                            }
                        }
                    }
                    else
                    {
                        var previewFrameCount = samples.Length / channels;
                        var previewFirst = (int)Math.Clamp((long)first * previewFrameCount / Math.Max(1, FrameCount), 0, previewFrameCount);
                        var previewLast = (int)Math.Clamp(((long)last * previewFrameCount + FrameCount - 1) / Math.Max(1, FrameCount), previewFirst + 1L, previewFrameCount);
                        for (var frame = previewFirst; frame < previewLast; frame++)
                        {
                            var value = samples[frame * channels + channel];
                            min = Math.Min(min, value);
                            max = Math.Max(max, value);
                            rmsSq += (double)value * value;
                            rmsCount++;
                        }
                    }
                    mins[x] = min;
                    maxs[x] = max;
                    rmss[x] = rmsCount > 0 ? (float)Math.Sqrt(rmsSq / rmsCount) : 0f;
                }
                var screenX = bounds.Left;
                // Äußere Peak-Hüllkurve:
                drawing.BeginFigure(new Point(screenX, middle - Math.Max(maxs[0] * halfHeight, 0.5)), true, true);
                for (var x = 1; x < width; x++)
                    drawing.LineTo(new Point(bounds.Left + x, middle - Math.Max(maxs[x] * halfHeight, 0.5)), true, false);
                for (var x = width - 1; x >= 0; x--)
                    drawing.LineTo(new Point(bounds.Left + x, middle - Math.Min(mins[x] * halfHeight, -0.5)), true, false);
            }
            using (var rmsDrawing = rmsGeometry.Open())
            {
                // Innere RMS-Energiekern-Hüllkurve (zeigt Transienten/Kicks/Dynamik auch bei gemasterten Songs):
                rmsDrawing.BeginFigure(new Point(bounds.Left, middle - Math.Max(rmss[0] * halfHeight, 0.4)), true, true);
                for (var x = 1; x < width; x++)
                    rmsDrawing.LineTo(new Point(bounds.Left + x, middle - Math.Max(rmss[x] * halfHeight, 0.4)), true, false);
                for (var x = width - 1; x >= 0; x--)
                    rmsDrawing.LineTo(new Point(bounds.Left + x, middle + Math.Max(rmss[x] * halfHeight, 0.4)), true, false);
            }
            geometry.Freeze();
            rmsGeometry.Freeze();
            context.PushClip(new RectangleGeometry(new Rect(bounds.Left, top, bounds.Width, bounds.Height / channels)));
            context.DrawGeometry(new SolidColorBrush(Color.FromArgb(80, 86, 182, 232)), pen, geometry);
            context.DrawGeometry(new SolidColorBrush(Color.FromArgb(195, 126, 206, 252)), null, rmsGeometry);
            // Bei extremem Zoom zusätzlich die tatsächlichen Abtastpunkte hervorheben.
            if (framesPerPixel <= 2)
            {
                var dot = new Pen(Brushes.Transparent, 0);
                for (var x = 0; x < width; x++)
                {
                    var frame = viewportStart + (int)(x * framesPerPixel);
                    var frameValue = (int)Math.Clamp((long)frame * (samples.Length / channels) / Math.Max(1, FrameCount), 0, Math.Max(0, samples.Length / channels - 1));
                    var value = samples[frameValue * channels + channel];
                    context.DrawEllipse(Brushes.LightCyan, dot, new Point(bounds.Left + x, middle - value * halfHeight), 1.5, 1.5);
                }
            }
            context.Pop();
        }
    }

    private void DrawSpectrogram(DrawingContext context, Rect bounds)
    {
        if (spectrogram is null)
        {
            DrawCenteredText(context, "Spektrum wird berechnet…", bounds, UiTheme.Adapt(Color.FromRgb(122, 145, 158)));
            return;
        }
        if (spectrogramImage is not null) context.DrawImage(spectrogramImage, bounds);
    }

    private void DrawCursor(DrawingContext context, Rect bounds)
    {
        if (playbackCursorFrame.HasValue)
        {
            var playFrame = playbackCursorFrame.Value;
            if (playFrame >= viewportStart && playFrame <= (long)viewportStart + viewportFrames)
            {
                var x = XAt(playFrame, bounds);
                lastDrawnCursorX = x;
                context.DrawLine(playbackCursorPen, new Point(x, bounds.Top), new Point(x, bounds.Bottom));
                var handle = new StreamGeometry();
                using (var geo = handle.Open())
                {
                    geo.BeginFigure(new Point(x - 5, bounds.Top - 7), true, true);
                    geo.LineTo(new Point(x + 5, bounds.Top - 7), true, false);
                    geo.LineTo(new Point(x, bounds.Top), true, false);
                }
                handle.Freeze();
                context.DrawGeometry(playbackCursorPen.Brush, null, handle);
            }
        }
        else
        {
            var cursor = CursorSample;
            if (cursor >= viewportStart && cursor <= (long)viewportStart + viewportFrames)
            {
                var x = XAt(cursor, bounds);
                context.DrawLine(cursorPen, new Point(x, bounds.Top), new Point(x, bounds.Bottom));
            }
        }
    }

    private void DrawHover(DrawingContext context, Rect bounds)
    {
        if (!hoverFrame.HasValue || dragStart.HasValue) return;
        var x = XAt(hoverFrame.Value, bounds);
        context.DrawLine(hoverPen, new Point(x, bounds.Top), new Point(x, bounds.Bottom));
    }

    private void DrawRulers(DrawingContext context, Rect fullBounds, Rect plot)
    {
        var labelBrush = new SolidColorBrush(UiTheme.Adapt(Color.FromRgb(64, 86, 108)));
        var linePen = new Pen(new SolidColorBrush(UiTheme.Adapt(Color.FromRgb(189, 208, 222))), 1);
        context.DrawLine(linePen, new Point(plot.Left, plot.Top), new Point(plot.Right, plot.Top));
        context.DrawLine(linePen, new Point(plot.Left, plot.Top), new Point(plot.Left, plot.Bottom));
        for (var tick = 0; tick <= 8; tick++)
        {
            var x = plot.Left + plot.Width * tick / 8;
            context.DrawLine(linePen, new Point(x, plot.Top), new Point(x, plot.Top - 5));
            var frame = viewportStart + viewportFrames * tick / 8;
            DrawSmallText(context, FormatRulerTime(frame / (double)sampleRate), new Point(x + 2, 3), labelBrush);
        }
        var dbMarks = spectrogramMode
            ? new[] { $"{sampleRate / 2000d:0.#} k", $"{sampleRate * 3 / 8000d:0.#} k", $"{sampleRate / 4000d:0.#} k", $"{sampleRate / 8000d:0.#} k", "0 Hz" }
            : new[] { "0", "-6", "-12", "-24", "-∞" };
        for (var channel = 0; channel < channels; channel++)
        {
            var channelTop = plot.Top + channel * plot.Height / channels;
            var channelHeight = plot.Height / channels;
            for (var mark = 0; mark < dbMarks.Length; mark++)
            {
                var y = channelTop + channelHeight * mark / (dbMarks.Length - 1);
                context.DrawLine(linePen, new Point(plot.Left - 5, y), new Point(plot.Left, y));
                DrawSmallText(context, dbMarks[mark], new Point(3, y - 6), labelBrush);
            }
        }
    }

    private void DrawSmallText(DrawingContext context, string value, Point location, Brush brush)
    {
        var text = new FormattedText(value, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Tahoma"), 10, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        context.DrawText(text, location);
    }

    private static string FormatRulerTime(double seconds)
    {
        if (seconds < 60) return $"{seconds:0.0}s";
        var duration = TimeSpan.FromSeconds(seconds);
        return $"{(int)duration.TotalMinutes}:{duration.Seconds:00}";
    }

    private void DrawCenteredText(DrawingContext context, string value, Rect bounds, Color color)
    {
        var text = new FormattedText(value, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 16, new SolidColorBrush(color), VisualTreeHelper.GetDpi(this).PixelsPerDip);
        context.DrawText(text, new Point(bounds.Left + (bounds.Width - text.Width) / 2, bounds.Top + (bounds.Height - text.Height) / 2));
    }

    private Rect GetPlotBounds()
    {
        var w = ActualWidth > 0 ? ActualWidth : RenderSize.Width;
        var h = ActualHeight > 0 ? ActualHeight : RenderSize.Height;
        return new Rect(46, 22, Math.Max(1, w - 48), Math.Max(1, h - 24));
    }
    private int FrameAt(double x)
    {
        var plot = GetPlotBounds();
        return Math.Clamp(viewportStart + (int)Math.Round(Math.Clamp(x - plot.Left, 0, plot.Width) / plot.Width * viewportFrames), 0, FrameCount);
    }
    private double XAt(double frame, Rect bounds) => bounds.Left + (frame - viewportStart) / Math.Max(1.0, viewportFrames) * bounds.Width;
}