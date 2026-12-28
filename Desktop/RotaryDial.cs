using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace Radio.Desktop;

/// <summary>A relative encoder. The owner sets the position after applying its own range limits.</summary>
public sealed class RotaryDial : Control
{
    private static readonly IBrush Amber = Brush.Parse("#FFBB62");
    private static readonly Pen Indicator = new(Amber, 3, lineCap: PenLineCap.Round);
    private static readonly Pen Mark = new(Brush.Parse("#82909A"), 1.4);
    private static readonly Pen LitMark = new(Amber, 1.7);
    private static readonly Pen Edge = new(Brush.Parse("#080A0C"), 2);
    private static readonly IBrush Rim = Gradient("#ACB3B7", "#35383C", "#71787D");
    private static readonly IBrush Face = Gradient("#494E53", "#282C31", "#15191D");

    private double? dragOrigin;
    private double position;

    public event Action<int>? Stepped;

    public RotaryDial()
    {
        Width = Height = 96;
        Focusable = true;
        Cursor = new Cursor(StandardCursorType.SizeNorthSouth);
    }

    public double Position
    {
        get => position;
        set
        {
            position = Math.Clamp(value, 0, 1);
            InvalidateVisual();
        }
    }

    private static LinearGradientBrush Gradient(string top, string middle, string bottom) => new()
    {
        StartPoint = RelativePoint.TopLeft,
        EndPoint = RelativePoint.BottomRight,
        GradientStops =
        {
            new GradientStop(Color.Parse(top), 0),
            new GradientStop(Color.Parse(middle), .52),
            new GradientStop(Color.Parse(bottom), 1)
        }
    };

    private static Point OnArc(double fraction, double radius)
    {
        double angle = (135 + fraction * 270) * Math.PI / 180;
        return new Point(48 + Math.Cos(angle) * radius, 48 + Math.Sin(angle) * radius);
    }

    public override void Render(DrawingContext context)
    {
        var center = new Point(48, 48);
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        for (int i = 0; i <= 30; i++)
        {
            double fraction = i / 30d;
            var pen = fraction <= Position ? LitMark : Mark;
            context.DrawLine(pen, OnArc(fraction, 41), OnArc(fraction, i % 5 == 0 ? 47 : 44));
        }

        context.DrawEllipse(Rim, IsFocused ? LitMark : Edge, center, 37, 37);
        context.DrawEllipse(Face, Edge, center, 32, 32);
        context.DrawLine(Indicator, OnArc(Position, 20), OnArc(Position, 29));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            Focus();
            e.Pointer.Capture(this);
            dragOrigin = e.GetPosition(this).Y;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (dragOrigin is not double start)
        {
            return;
        }

        // Retain the fractional drag so slow pointer motion still produces full steps.
        const int pixelsPerStep = 3;
        int steps = (int)((start - e.GetPosition(this).Y) / pixelsPerStep);
        if (steps != 0)
        {
            dragOrigin = start - steps * pixelsPerStep;
            Stepped?.Invoke(steps);
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e) => e.Pointer.Capture(null);

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) => dragOrigin = null;

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        Stepped?.Invoke(Math.Sign(e.Delta.Y));
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        int step = e.Key switch
        {
            Key.Up or Key.Right => 1,
            Key.Down or Key.Left => -1,
            _ => 0
        };

        if (step != 0)
        {
            Stepped?.Invoke(step);
            e.Handled = true;
        }
    }
}
