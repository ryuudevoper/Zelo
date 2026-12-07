using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Zelo.Services;

namespace Zelo.Controls;

/// <summary>Desenha a curva de ventoinha (temperatura × velocidade), já com as travas de segurança aplicadas.</summary>
public class CurveGraph : FrameworkElement
{
    FanCurve? _curve;
    public void Show(FanCurve c) { _curve = c; InvalidateVisual(); }

    static readonly Brush Grid = new SolidColorBrush(Color.FromRgb(0x2E, 0x2F, 0x35));
    static readonly Brush Label = new SolidColorBrush(Color.FromRgb(0x6C, 0x6D, 0x74));
    static readonly Brush Line = new SolidColorBrush(Color.FromRgb(0xE0, 0xE1, 0xE5));
    static readonly Brush Dot = new SolidColorBrush(Color.FromRgb(0x8C, 0xA3, 0xC7));
    static readonly Typeface Face = new("Segoe UI");

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight, left = 34, bottom = 20;
        if (w < 60 || h < 40) return;
        double pw = w - left - 6, ph = h - bottom - 6;
        double X(double t) => left + (t - 20) / 80 * pw;     // 20 a 100 °C
        double Y(double p) => 6 + ph - p / 100 * ph;          // 0 a 100%
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        void Text(string s, double x, double y) =>
            dc.DrawText(new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Face, 10, Label, dpi), new Point(x, y));

        var gridPen = new Pen(Grid, 1);
        foreach (var p in new[] { 0, 50, 100 }) { dc.DrawLine(gridPen, new Point(left, Y(p)), new Point(w - 6, Y(p))); Text($"{p}%", 0, Y(p) - 7); }
        foreach (var t in new[] { 20, 40, 60, 80, 100 }) Text($"{t}°", X(t) - 8, h - 14);
        if (_curve == null) return;

        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(new Point(X(20), Y(FanControl.Safe(_curve.Eval(20), 20))), false, false);
            for (int t = 21; t <= 100; t++) ctx.LineTo(new Point(X(t), Y(FanControl.Safe(_curve.Eval(t), t))), true, true);
        }
        g.Freeze();
        dc.DrawGeometry(null, new Pen(Line, 1.8) { LineJoin = PenLineJoin.Round }, g);
        foreach (var p in _curve.Points) dc.DrawEllipse(Dot, null, new Point(X(Math.Clamp(p.Temp, 20, 100)), Y(p.Percent)), 3.5, 3.5);
    }
}
