using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using MiniMes.Core.Services;

namespace MiniMes.Wpf.Views;

/// <summary>시간대별 OEE 선 그래프. 세로축은 0~100% 균등 눈금.</summary>
public class HourlyChart : FrameworkElement
{
    private const double Left = 48, Right = 64, Top = 18, Bottom = 30;
    private static readonly Brush Line = Frozen("#0284C7"), Ink = Frozen("#334155"),
        Muted = Frozen("#64748B"), Grid = Frozen("#E2E8F0"), Off = Frozen("#F1F5F9");
    private int _hover = -1;

    public static readonly DependencyProperty PointsProperty = DependencyProperty.Register(
        nameof(Points), typeof(IReadOnlyList<HourlyOee>), typeof(HourlyChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TargetProperty = DependencyProperty.Register(
        nameof(Target), typeof(double), typeof(HourlyChart),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<HourlyOee>? Points
    {
        get => (IReadOnlyList<HourlyOee>?)GetValue(PointsProperty);
        set => SetValue(PointsProperty, value);
    }

    public double Target { get => (double)GetValue(TargetProperty); set => SetValue(TargetProperty, value); }

    private double X(int i) => Left + (ActualWidth - Left - Right) * (i + 0.5) / Points!.Count;
    private double Y(double value) => Top + (ActualHeight - Top - Bottom) * (1 - value);

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));   // 마우스 인식 영역
        if (Points is not { Count: > 0 } points || ActualWidth < 200 || ActualHeight < 100) return;

        // 눈금: 0, 25, 50, 75, 100%
        for (var v = 0; v <= 100; v += 25)
        {
            dc.DrawLine(new Pen(Grid, 1), new Point(Left, Y(v / 100.0)), new Point(ActualWidth - Right, Y(v / 100.0)));
            Text(dc, $"{v}%", Left - 8, Y(v / 100.0), Muted, TextAlignment.Right);
        }
        for (var i = 0; i < points.Count; i++)
            Text(dc, $"{points[i].Hour}시", X(i), ActualHeight - Bottom + 14, Muted, TextAlignment.Center);

        // 일하지 않기로 한 시간은 회색으로 칠한다
        var slot = (ActualWidth - Left - Right) / points.Count;
        for (var i = 0; i < points.Count; i++)
            if (points[i].PlannedMinutes == 0)
            {
                dc.DrawRectangle(Off, null, new Rect(X(i) - slot / 2, Top, slot, ActualHeight - Top - Bottom));
                Text(dc, "휴식", X(i), Top + 14, Muted, TextAlignment.Center);
            }

        // 목표선
        var dash = new Pen(Muted, 1.5) { DashStyle = new DashStyle([4, 4], 0) };
        dc.DrawLine(dash, new Point(Left, Y(Target)), new Point(ActualWidth - Right, Y(Target)));
        Text(dc, $"목표 {Target:P0}", ActualWidth - Right + 6, Y(Target), Muted, TextAlignment.Left);

        // 값이 없는 시간은 선을 끊는다
        var pen = new Pen(Line, 2);
        for (var i = 1; i < points.Count; i++)
            if (points[i - 1].Result.Oee is { } a && points[i].Result.Oee is { } b)
                dc.DrawLine(pen, new Point(X(i - 1), Y(a)), new Point(X(i), Y(b)));

        var white = new Pen(Brushes.White, 2);
        for (var i = 0; i < points.Count; i++)
            if (points[i].Result.Oee is { } value)
                dc.DrawEllipse(Line, white, new Point(X(i), Y(value)), 6, 6);

        // 마지막 값만 직접 표시하고, 나머지는 마우스를 올리면 보여 준다
        var last = Enumerable.Range(0, points.Count).LastOrDefault(i => points[i].Result.Oee != null, -1);
        if (last >= 0) Text(dc, $"{points[last].Result.Oee:P0}", X(last), Y(points[last].Result.Oee!.Value) - 20, Ink, TextAlignment.Center, true);
        if (_hover >= 0 && _hover < points.Count) DrawTooltip(dc, points[_hover], X(_hover));
    }

    private void DrawTooltip(DrawingContext dc, HourlyOee point, double x)
    {
        dc.DrawLine(new Pen(Muted, 1), new Point(x, Top), new Point(x, ActualHeight - Bottom));
        var r = point.Result;
        var text = Format($"{point.Hour}시~{point.Hour + 1}시 · 계획 {point.PlannedMinutes}분\nOEE {Show(r.Oee)}\n가동률 {Show(r.Availability)}\n" +
                          $"성능 {Show(r.Performance)}\n품질 {Show(r.Quality)}", Ink);
        var left = x + 12 + text.Width + 20 > ActualWidth ? x - text.Width - 32 : x + 12;
        dc.DrawRoundedRectangle(Brushes.White, new Pen(Grid, 1), new Rect(left, Top, text.Width + 20, text.Height + 16), 6, 6);
        dc.DrawText(text, new Point(left + 10, Top + 8));
    }

    private static string Show(double? value) => value?.ToString("P0") ?? "-";

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (Points is not { Count: > 0 } points) return;
        var slot = (ActualWidth - Left - Right) / points.Count;
        Hover((int)Math.Clamp(Math.Floor((e.GetPosition(this).X - Left) / slot), 0, points.Count - 1));
    }

    protected override void OnMouseLeave(MouseEventArgs e) => Hover(-1);

    private void Hover(int index)
    {
        if (_hover == index) return;
        _hover = index;
        InvalidateVisual();
    }

    private FormattedText Format(string text, Brush brush, bool bold = false) => new(
        text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
        new Typeface(new FontFamily("Malgun Gothic"), FontStyles.Normal, bold ? FontWeights.Bold : FontWeights.Normal,
            FontStretches.Normal), 13, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    private void Text(DrawingContext dc, string text, double x, double y, Brush brush, TextAlignment align, bool bold = false)
    {
        var f = Format(text, brush, bold);
        var left = align switch { TextAlignment.Right => x - f.Width, TextAlignment.Center => x - f.Width / 2, _ => x };
        dc.DrawText(f, new Point(left, y - f.Height / 2));
    }

    private static Brush Frozen(string color)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        brush.Freeze();
        return brush;
    }
}

/// <summary>0~100% 막대. 항상 0에서 시작한다.</summary>
public class RatioBar : FrameworkElement
{
    private static readonly Brush Fill = new SolidColorBrush(Color.FromRgb(0x02, 0x84, 0xC7)),
        Track = new SolidColorBrush(Color.FromRgb(0xF1, 0xF5, 0xF9));

    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(RatioBar),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Track, null, new Rect(RenderSize));
        dc.DrawRectangle(Fill, null, new Rect(0, 0, ActualWidth * Math.Clamp(Value, 0, 1), ActualHeight));
    }
}
