using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace WaveBenchPro;

/// <summary>Spurköpfe links, gemeinsame Zeitleiste rechts. Clips referenzieren Audiodokumente.</summary>
public sealed partial class SequencerView
{
    private sealed partial class SequencerTimeline
    {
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
                        var sourceStart = clip.Source.FrameCount == 0 ? 0L : clip.SourceOffsetFrames * count / clip.Source.FrameCount;
                        var visibleCount = clip.Source.FrameCount == 0 ? (long)count : clip.SourceFrameCount * count / clip.Source.FrameCount;
                        for (var col = 0; col < columns; col++)
                        {
                            float peak = 0;
                            var from = (int)(sourceStart + col * visibleCount / columns);
                            var to = Math.Max(from + 1, (int)(sourceStart + (col + 1) * visibleCount / columns));
                            var limit = Math.Min(to, count);
                            for (var i = from; i < limit; i++) peak = Math.Max(peak, Math.Abs(samples[i * channels]));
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