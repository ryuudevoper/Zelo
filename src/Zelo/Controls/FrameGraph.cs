using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Zelo.Controls;

/// <summary>
/// Gráfico de tempo de quadro (ms), do mais antigo (esquerda) ao mais novo (direita).
/// Linha plana = jogo liso; picos = engasgos. Linhas de referência em 16,7 ms (60 FPS) e 33,3 ms (30 FPS).
/// </summary>
public class FrameGraph : FrameworkElement
{
    double[] _values = [];

    public void SetValues(double[] v) { _values = v; InvalidateVisual(); }

    static readonly Brush Grid = new SolidColorBrush(Color.FromRgb(0x2E, 0x2F, 0x35));
    static readonly Brush Label = new SolidColorBrush(Color.FromRgb(0x6C, 0x6D, 0x74));
    static readonly Brush LineBrush = new SolidColorBrush(Color.FromRgb(0xE0, 0xE1, 0xE5));
    static readonly Brush Fill = new SolidColorBrush(Color.FromArgb(0x18, 0xE0, 0xE1, 0xE5));
    static readonly Typeface Face = new("Segoe UI");

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
        if (w < 10 || h < 10) return;

        double top = _values.Length > 0 ? _values.Max() : 33.3;
        double scale = Math.Max(40, Math.Ceiling(top / 10) * 10);
        double Y(double ms) => h - Math.Min(ms, scale) / scale * (h - 4) - 1;

        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        foreach (var (ms, text) in new[] { (16.7, "16,7 ms · 60 FPS"), (33.3, "33,3 ms · 30 FPS") })
        {
            if (ms > scale) continue;
            double y = Math.Round(Y(ms)) + 0.5;
            dc.DrawLine(new Pen(Grid, 1) { DashStyle = DashStyles.Dash }, new Point(0, y), new Point(w, y));
            dc.DrawText(new FormattedText(Zelo.Core.Loc.T(text), CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Face, 11, Label, dpi),
                new Point(6, y - 15));
        }
        if (_values.Length < 2) return;

        double step = w / (_values.Length - 1);
        var line = new StreamGeometry();
        var area = new StreamGeometry();
        using (var a = area.Open())
        using (var l = line.Open())
        {
            l.BeginFigure(new Point(0, Y(_values[0])), false, false);
            a.BeginFigure(new Point(0, h), true, true);
            a.LineTo(new Point(0, Y(_values[0])), false, false);
            for (int i = 1; i < _values.Length; i++)
            {
                var p = new Point(i * step, Y(_values[i]));
                l.LineTo(p, true, true);
                a.LineTo(p, false, false);
            }
            a.LineTo(new Point(w, h), false, false);
        }
        line.Freeze(); area.Freeze();
        dc.DrawGeometry(Fill, null, area);
        dc.DrawGeometry(null, new Pen(LineBrush, 1.4) { LineJoin = PenLineJoin.Round }, line);
    }
}
