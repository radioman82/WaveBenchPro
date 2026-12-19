using System;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace WellenEditor;

/// <summary>
/// Professioneller DAW-Drehregler (Rotary Knob) mit 270°-Bogen, Beschriftung oben,
/// Wertanzeige unten, sanftem Maus-Drag, Mausrad-Unterstützung und Doppelklick zum Zurücksetzen.
/// </summary>
public sealed class RotaryKnob : FrameworkElement
{
    private string label = "";
    private double minimum;
    private double maximum = 1;
    private double defaultValue = 0.5;
    private double val;
    private Action<double>? changed;
    private Func<double, string>? valueFormatter;

    private bool isDragging;
    private Point dragOrigin;
    private double dragValue;

    public event Action<double>? ValueChanged;

    public string Label
    {
        get => label;
        set { label = value ?? ""; InvalidateVisual(); }
    }

    public double Minimum
    {
        get => minimum;
        set { minimum = value; InvalidateVisual(); }
    }

    public double Maximum
    {
        get => maximum;
        set { maximum = value; InvalidateVisual(); }
    }

    public double DefaultValue
    {
        get => defaultValue;
        set => defaultValue = value;
    }

    public double Value
    {
        get => val;
        set => SetValueCore(value, notify: false);
    }

    public bool IsStepped { get; set; }
    public int StepCount { get; set; }

    public Func<double, string>? ValueFormatter
    {
        get => valueFormatter;
        set { valueFormatter = value; InvalidateVisual(); }
    }

    public RotaryKnob()
    {
        Width = 76;
        Height = 68;
        Cursor = Cursors.Hand;
        Focusable = true;
        SnapsToDevicePixels = true;
    }

    public RotaryKnob(string label, double min, double max, double value, double defaultValue, Action<double> changed, Func<double, string>? formatter = null)
        : this()
    {
        this.label = label;
        minimum = min;
        maximum = max;
        val = Math.Clamp(value, min, max);
        this.defaultValue = defaultValue;
        this.changed = changed;
        valueFormatter = formatter;
        ToolTip = label;
    }

    private void SetValueCore(double next, bool notify)
    {
        var clamped = Math.Clamp(next, minimum, maximum);
        if (IsStepped && StepCount > 0)
        {
            var norm = (clamped - minimum) / Math.Max(1e-6, maximum - minimum);
            norm = Math.Round(norm * StepCount) / StepCount;
            clamped = minimum + norm * (maximum - minimum);
        }

        if (Math.Abs(clamped - val) < 1e-6) return;
        val = clamped;
        InvalidateVisual();

        if (notify)
        {
            changed?.Invoke(val);
            ValueChanged?.Invoke(val);
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);

        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));

        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var typeface = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

        // 1. Beschriftung oben
        if (!string.IsNullOrEmpty(label))
        {
            var labelText = new FormattedText(
                label,
                CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,
                typeface,
                9.5,
                new SolidColorBrush(UiTheme.Adapt(Color.FromRgb(54, 77, 97))),
                dpi)
            {
                MaxTextWidth = Math.Max(10, ActualWidth - 4),
                MaxLineCount = 1,
                Trimming = TextTrimming.CharacterEllipsis,
                TextAlignment = TextAlignment.Center
            };
            dc.DrawText(labelText, new Point((ActualWidth - labelText.Width) / 2.0, 1));
        }

        // 2. Drehregler-Zentrum & Radius
        var center = new Point(ActualWidth / 2.0, 34);
        const double radius = 16.5;
        const double startAngle = 135.0;
        const double totalSpan = 270.0;

        var range = Math.Max(1e-6, maximum - minimum);
        var normVal = Math.Clamp((val - minimum) / range, 0.0, 1.0);
        var currentAngle = startAngle + normVal * totalSpan;

        // 2a. Hintergrund-Track (voller 270° Bogen)
        var trackPen = new Pen(new SolidColorBrush(UiTheme.Adapt(Color.FromRgb(187, 208, 223))), 3.2)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round
        };
        trackPen.Freeze();
        dc.DrawGeometry(null, trackPen, CreateArcGeometry(center, radius, startAngle, totalSpan));

        // 2b. Aktiver Bogen (vom Startwinkel bis zum aktuellen Wert)
        if (normVal > 0.002)
        {
            var activePen = new Pen(new SolidColorBrush(UiTheme.Adapt(Color.FromRgb(86, 182, 232))), 3.2)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };
            activePen.Freeze();
            dc.DrawGeometry(null, activePen, CreateArcGeometry(center, radius, startAngle, normVal * totalSpan));
        }

        // 2c. Innerer Drehknopf-Körper (runder Regler)
        const double innerRadius = 12.5;
        var dialBrush = new LinearGradientBrush(
            UiTheme.Adapt(Color.FromRgb(236, 244, 250)),
            UiTheme.Adapt(Color.FromRgb(213, 228, 239)),
            new Point(0, 0),
            new Point(0, 1));
        dialBrush.Freeze();
        var dialBorder = new Pen(new SolidColorBrush(UiTheme.Adapt(Color.FromRgb(148, 178, 200))), 1.0);
        dialBorder.Freeze();
        dc.DrawEllipse(dialBrush, dialBorder, center, innerRadius, innerRadius);

        // 2d. Zeiger / Kerbe
        var rad = currentAngle * Math.PI / 180.0;
        var dir = new Vector(Math.Cos(rad), Math.Sin(rad));
        var p1 = center + dir * 3.5;
        var p2 = center + dir * 10.5;
        var pointerPen = new Pen(new SolidColorBrush(UiTheme.Adapt(Color.FromRgb(52, 76, 99))), 2.0)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round
        };
        pointerPen.Freeze();
        dc.DrawLine(pointerPen, p1, p2);

        // 3. Wert-Anzeige unten
        string displayStr;
        if (valueFormatter != null)
        {
            displayStr = valueFormatter(val);
        }
        else if (minimum < 0)
        {
            displayStr = Math.Abs(val) < 0.001 ? "Mitte" : $"{(val < 0 ? "L" : "R")} {Math.Abs(val):P0}";
        }
        else
        {
            displayStr = maximum <= 1.0 ? $"{val:P0}" : $"{val:0.00}";
        }

        var valText = new FormattedText(
            displayStr,
            CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            typeface,
            9.0,
            new SolidColorBrush(UiTheme.Adapt(Color.FromRgb(86, 182, 232))),
            dpi)
        {
            MaxTextWidth = Math.Max(10, ActualWidth - 4),
            MaxLineCount = 1,
            Trimming = TextTrimming.CharacterEllipsis,
            TextAlignment = TextAlignment.Center
        };
        dc.DrawText(valText, new Point((ActualWidth - valText.Width) / 2.0, 52));
    }

    private static Geometry CreateArcGeometry(Point center, double radius, double startAngleDeg, double sweepAngleDeg)
    {
        var geom = new StreamGeometry();
        if (sweepAngleDeg <= 0.01) return geom;

        using (var ctx = geom.Open())
        {
            var startRad = startAngleDeg * Math.PI / 180.0;
            var endRad = (startAngleDeg + sweepAngleDeg) * Math.PI / 180.0;
            var startPt = new Point(center.X + radius * Math.Cos(startRad), center.Y + radius * Math.Sin(startRad));
            var endPt = new Point(center.X + radius * Math.Cos(endRad), center.Y + radius * Math.Sin(endRad));
            var isLargeArc = sweepAngleDeg > 180.0;

            ctx.BeginFigure(startPt, false, false);
            ctx.ArcTo(endPt, new Size(radius, radius), 0, isLargeArc, SweepDirection.Clockwise, true, false);
        }
        geom.Freeze();
        return geom;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (e.ClickCount == 2)
        {
            SetValueCore(defaultValue, notify: true);
            e.Handled = true;
            return;
        }

        CaptureMouse();
        isDragging = true;
        dragOrigin = e.GetPosition(this);
        dragValue = val;
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!isDragging) return;

        var p = e.GetPosition(this);
        var fine = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 0.15 : 1.0;
        var delta = ((dragOrigin.Y - p.Y) + (p.X - dragOrigin.X)) / 150.0 * (maximum - minimum) * fine;
        SetValueCore(dragValue + delta, notify: true);
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (isDragging)
        {
            isDragging = false;
            ReleaseMouseCapture();
            e.Handled = true;
        }
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        var fine = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 0.2 : 1.0;
        var step = Math.Sign(e.Delta) * (maximum - minimum) / 50.0 * fine;
        SetValueCore(val + step, notify: true);
        e.Handled = true;
    }
}
