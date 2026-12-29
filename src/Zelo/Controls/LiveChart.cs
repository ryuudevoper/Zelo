using System.Windows;
using System.Windows.Media;

namespace Zelo.Controls;

/// <summary>Uso ao vivo, de 0 a 100%: a linha cheia (com área) e a secundária. O valor mais novo fica à direita.</summary>
public class LiveChart : FrameworkElement
{
    const int Max = 60;
    readonly List<double?> _main = [], _second = [];

    public void Push(double? main, double? second)
    {
        Add(_main, main); Add(_second, second);
        InvalidateVisual();
    }

    static void Add(List<double?> l, double? v) { l.Add(v); if (l.Count > Max) l.RemoveAt(0); }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 20 || h < 20) return;
        var res = Application.Current.Resources;
        var grid = new Pen((Brush)res["Line"], 1);
        foreach (var p in new[] { 0.0, 0.5, 1.0 }) { double y = Math.Round((h - 2) * p) + 0.5; dc.DrawLine(grid, new Point(0, y), new Point(w, y)); }

        var main = ((SolidColorBrush)res["HueCpu"]).Color;
        Draw(dc, _second, w, h, (Brush)res["HueGpu"], null);
        Draw(dc, _main, w, h, (Brush)res["HueCpu"], new SolidColorBrush(Color.FromArgb(0x14, main.R, main.G, main.B)));
    }

    static void Draw(DrawingContext dc, List<double?> v, double w, double h, Brush stroke, Brush? fill)
    {
        double step = w / (Max - 1), x0 = w - (v.Count - 1) * step;
        var pts = v.Select((n, i) => (n, i)).Where(t => t.n != null)
            .Select(t => new Point(x0 + t.i * step, h - 2 - Math.Clamp(t.n!.Value, 0, 100) / 100 * (h - 4))).ToList();
        if (pts.Count == 0) return;
        if (pts.Count > 1)
        {
            // curva suave que não passa dos valores medidos (controle no meio de cada par)
            StreamGeometry Curve(bool area)
            {
                var g = new StreamGeometry();
                using (var c = g.Open())
                {
                    c.BeginFigure(area ? new Point(pts[0].X, h) : pts[0], area, area);
                    if (area) c.LineTo(pts[0], false, false);
                    for (int i = 1; i < pts.Count; i++)
                    {
                        double mx = (pts[i - 1].X + pts[i].X) / 2;
                        c.BezierTo(new Point(mx, pts[i - 1].Y), new Point(mx, pts[i].Y), pts[i], !area, true);
                    }
                    if (area) c.LineTo(new Point(pts[^1].X, h), false, false);
                }
                g.Freeze();
                return g;
            }
            if (fill != null) dc.DrawGeometry(fill, null, Curve(true));
            dc.DrawGeometry(null, new Pen(stroke, 2) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, Curve(false));
        }
        dc.DrawEllipse(stroke, null, new Point(pts[^1].X - 1, pts[^1].Y), 3, 3);
    }
}
