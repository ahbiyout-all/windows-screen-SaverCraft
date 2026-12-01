using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;

namespace ScreenSaverCraft.App.Controls;

/// <summary>
/// 원형 색상 팔레트. 바깥 고리는 색조, 안쪽 원은 채도, 별도 명도 값을 조합해 색을 고른다.
/// 마우스 드래그와 화살표 키를 모두 지원한다.
/// </summary>
public sealed class ColorWheel : FrameworkElement
{
    /// <summary>안쪽 채도 원의 반지름 비율. 이 값을 넘으면 색조만 바뀐다.</summary>
    private const double InnerRatio = 0.72;

    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(ColorWheel),
        new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
            (d, _) =>
            {
                var wheel = (ColorWheel)d;
                wheel.InvalidateVisual();
                wheel.ValueChanged?.Invoke(wheel, EventArgs.Empty);
            }));

    /// <summary>명도(V). 0~1.</summary>
    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, HsvColorConverter.Clamp(value, 0, 1));
    }

    /// <summary>팔레트에서 색이 바뀌었을 때(사용자 조작) 발생한다.</summary>
    public event EventHandler<Color>? ColorChanged;

    /// <summary>명도 값이 바뀌었을 때 발생한다.</summary>
    public event EventHandler? ValueChanged;

    private double _hue;
    private double _saturation;
    private byte _alpha = 255;
    private bool _dragging;

    public ColorWheel()
    {
        Focusable = true;
        KeyboardNavigation.SetIsTabStop(this, true);
    }

    /// <summary>현재 팔레트가 가리키는 색. 알파는 마지막으로 지정한 값을 유지한다.</summary>
    public Color CurrentColor
    {
        get
        {
            var rgb = HsvColorConverter.HsvToRgb(_hue, _saturation, Value);
            return Color.FromArgb(_alpha, rgb.R, rgb.G, rgb.B);
        }
    }

    public double Hue => _hue;

    public double Saturation => _saturation;

    /// <summary>외부 색을 팔레트 위치로 옮긴다. 사용자 조작 이벤트는 발생하지 않는다.</summary>
    public void SetColor(Color color)
    {
        var hsv = HsvColorConverter.RgbToHsv(color.R, color.G, color.B);
        _hue = hsv.Hue;
        _saturation = hsv.Saturation;
        _alpha = color.A;
        // Value 변경 콜백이 명도 슬라이더를 따라가게 한다.
        Value = hsv.Value;
        InvalidateVisual();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new ColorWheelAutomationPeer(this);

    private sealed class ColorWheelAutomationPeer(ColorWheel owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override string GetClassNameCore() => "ColorWheel";

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Custom;

        protected override string GetNameCore() => "원형 색상 팔레트";
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var side = Math.Min(availableSize.Width, availableSize.Height);
        if (double.IsInfinity(side) || side <= 0) side = 200;
        return new Size(side, side);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        var width = RenderSize.Width;
        var height = RenderSize.Height;
        if (width < 20 || height < 20) return;

        var cx = width / 2;
        var cy = height / 2;
        var outer = Math.Min(cx, cy) - 2;
        var inner = outer * InnerRatio;
        if (inner <= 1) return;

        // 색조 고리: 1도씩 겹친 부채꼴을 그려 틈 없이 채운다.
        for (var hue = 0; hue < 360; hue++)
        {
            var brush = new SolidColorBrush(MediaColor(hue, 1, Value));
            drawingContext.DrawGeometry(brush, null, Wedge(cx, cy, inner, outer, hue, hue + 1.25));
        }

        // 채도 원: 가운데는 같은 명도의 회색, 가장자리는 순색.
        var disc = new RadialGradientBrush(MediaColor(_hue, 0, Value), MediaColor(_hue, 1, Value))
        {
            Center = new Point(0.5, 0.5),
            GradientOrigin = new Point(0.5, 0.5),
            RadiusX = 0.5,
            RadiusY = 0.5
        };
        drawingContext.DrawEllipse(disc, new Pen(new SolidColorBrush(Color.FromArgb(255, 90, 100, 120)), 1),
            new Point(cx, cy), inner, inner);

        var angle = _hue * Math.PI / 180;
        var cos = Math.Cos(angle);
        var sin = Math.Sin(angle);

        // 고리 위 색조 표시점
        var ring = new Point(cx + cos * (inner + outer) / 2, cy - sin * (inner + outer) / 2);
        drawingContext.DrawEllipse(null, new Pen(Brushes.Black, 3), ring, 5, 5);
        drawingContext.DrawEllipse(null, new Pen(Brushes.White, 1.5), ring, 5, 5);

        // 원 안 채도 표시점
        var point = new Point(cx + cos * inner * _saturation, cy - sin * inner * _saturation);
        drawingContext.DrawEllipse(null, new Pen(Brushes.Black, 4), point, 7, 7);
        drawingContext.DrawEllipse(null, new Pen(Brushes.White, 2), point, 7, 7);
    }

    private static StreamGeometry Wedge(double cx, double cy, double inner, double outer, double from, double to)
    {
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(PointAt(cx, cy, outer, from), true, true);
            context.LineTo(PointAt(cx, cy, outer, to), true, false);
            context.LineTo(PointAt(cx, cy, inner, to), true, false);
            context.LineTo(PointAt(cx, cy, inner, from), true, false);
        }
        geometry.Freeze();
        return geometry;
    }

    private static Point PointAt(double cx, double cy, double radius, double degrees)
    {
        var radians = degrees * Math.PI / 180;
        return new Point(cx + radius * Math.Cos(radians), cy - radius * Math.Sin(radians));
    }

    private static Color MediaColor(double hue, double saturation, double value)
    {
        var rgb = HsvColorConverter.HsvToRgb(hue, saturation, value);
        return Color.FromArgb(255, rgb.R, rgb.G, rgb.B);
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        CaptureMouse();
        _dragging = true;
        ApplyPoint(e.GetPosition(this));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging) ApplyPoint(e.GetPosition(this));
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);
        _dragging = false;
        if (IsMouseCaptured) ReleaseMouseCapture();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        if (_dragging && !IsMouseCaptured) _dragging = false;
    }

    private void ApplyPoint(Point point)
    {
        var cx = RenderSize.Width / 2;
        var cy = RenderSize.Height / 2;
        var outer = Math.Min(cx, cy) - 2;
        var inner = outer * InnerRatio;
        if (inner <= 1) return;

        var dx = point.X - cx;
        var dy = cy - point.Y;
        var distance = Math.Sqrt(dx * dx + dy * dy);
        if (distance > outer + 2) return;

        var degrees = Math.Atan2(dy, dx) * 180 / Math.PI;
        if (degrees < 0) degrees += 360;
        _hue = degrees;
        if (distance <= inner)
            _saturation = HsvColorConverter.Clamp(distance / inner, 0, 1);

        InvalidateVisual();
        ColorChanged?.Invoke(this, CurrentColor);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        var step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 1 : 5;
        var changed = true;
        switch (e.Key)
        {
            case Key.Left: _hue = (_hue - step + 360) % 360; break;
            case Key.Right: _hue = (_hue + step) % 360; break;
            case Key.Up: _saturation = HsvColorConverter.Clamp(_saturation + step / 100.0, 0, 1); break;
            case Key.Down: _saturation = HsvColorConverter.Clamp(_saturation - step / 100.0, 0, 1); break;
            default: changed = false; base.OnKeyDown(e); break;
        }
        if (!changed) return;
        e.Handled = true;
        InvalidateVisual();
        ColorChanged?.Invoke(this, CurrentColor);
    }
}
