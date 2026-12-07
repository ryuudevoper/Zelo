using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Zelo.Controls;

/// <summary>Uma linha do gráfico de histórico.</summary>
public record ChartSeries(string Name, List<(DateTime T, float? V)> Points, bool Dashed, Color Color);

/// <summary>
/// Gráfico de linhas no tempo, com grade e rótulos. As linhas se diferenciam por cor e por traço
/// (cheia ou tracejada), para não depender só da cor. Buracos (PC desligado) cortam a linha.
/// </summary>
public class HistoryChart : FrameworkElement
{
    List<ChartSeries> _series = [];
    DateTime _from, _to;
    string _unit = "";
    double? _fixedMax;
    double? _limit;

    public void Set(List<ChartSeries> series, DateTime from, DateTime to, string unit, double? fixedMax = null, double? limit = null)
    {
        _series = series; _from = from; _to = to; _unit = unit; _fixedMax = fixedMax; _limit = limit;
        InvalidateVisual();
    }

    static Brush B(byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromRgb(r, g, b)); x.Freeze(); return x; }
    static readonly Brush GridBrush = B(0x2E, 0x2F, 0x35), Label = B(0x86, 0x88, 0x90), LimitBrush = B(0xC9, 0x8A, 0x3C);
    static readonly Typeface Face = new("Segoe UI");

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
        if (w < 60 || h < 40) return;
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        const double left = 44, bottom = 20, top = 6;
        double pw = w - left - 6, ph = h - bottom - top;

        var vals = _series.SelectMany(s => s.Points).Where(p => p.V.HasValue).Select(p => (double)p.V!.Value).ToList();
        double max = _fixedMax ?? (vals.Count > 0 ? Math.Max(10, Math.Ceiling(vals.Max() / 10) * 10 + 5) : 100);
        double min = 0;
        double Y(double v) => top + ph - (Math.Clamp(v, min, max) - min) / (max - min) * ph;
        double span = Math.Max(1, (_to - _from).TotalSeconds);
        double X(DateTime t) => left + (t - _from).TotalSeconds / span * pw;

        FormattedText T(string s, Brush b) => new(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Face, 11, b, dpi);
        var gridPen = new Pen(GridBrush, 1);
        for (int i = 0; i <= 4; i++)
        {
            double v = min + (max - min) * i / 4;
            double y = Math.Round(Y(v)) + 0.5;
            dc.DrawLine(gridPen, new Point(left, y), new Point(w - 6, y));
            var t = T($"{v:0}{_unit}", Label);
            dc.DrawText(t, new Point(left - 6 - t.Width, y - t.Height / 2));
        }
        // Rótulos de tempo: horas para um dia, dias para uma semana.
        bool days = (_to - _from).TotalHours > 30;
        for (int i = 0; i <= 6; i++)
        {
            var at = _from + TimeSpan.FromSeconds(span * i / 6);
            var t = T(days ? at.ToString("dd/MM") : at.ToString("HH:mm"), Label);
            double x = X(at) - t.Width / 2;
            dc.DrawText(t, new Point(Math.Clamp(x, left, w - t.Width), h - bottom + 4));
        }
        if (_limit is double lim && lim < max)
        {
            double y = Math.Round(Y(lim)) + 0.5;
            dc.DrawLine(new Pen(LimitBrush, 1) { DashStyle = new DashStyle([2, 3], 0) }, new Point(left, y), new Point(w - 6, y));
            var t = T(Zelo.Core.Loc.T("limite do aviso") + $": {lim:0}{_unit}", LimitBrush);
            dc.DrawText(t, new Point(w - 10 - t.Width, y - t.Height - 1));
        }

        // Um intervalo maior que 3× o passo normal entre leituras é tratado como "sem dado".
        foreach (var s in _series)
        {
            var pts = s.Points.Where(p => p.V.HasValue).OrderBy(p => p.T).ToList();
            if (pts.Count < 2) continue;
            var gaps = pts.Zip(pts.Skip(1), (a, b) => (b.T - a.T).TotalSeconds).OrderBy(x => x).ToList();
            double normal = gaps[gaps.Count / 2];
            var geo = new StreamGeometry();
            using (var g = geo.Open())
            {
                g.BeginFigure(new Point(X(pts[0].T), Y(pts[0].V!.Value)), false, false);
                for (int i = 1; i < pts.Count; i++)
                {
                    var p = new Point(X(pts[i].T), Y(pts[i].V!.Value));
                    if ((pts[i].T - pts[i - 1].T).TotalSeconds > Math.Max(normal * 3, 120)) g.BeginFigure(p, false, false);
                    else g.LineTo(p, true, true);
                }
            }
            geo.Freeze();
            var brush = new SolidColorBrush(s.Color); brush.Freeze();
            var pen = new Pen(brush, 1.5) { LineJoin = PenLineJoin.Round };
            if (s.Dashed) pen.DashStyle = new DashStyle([4, 3], 0);
            dc.PushClip(new RectangleGeometry(new Rect(left, 0, pw, h - bottom)));
            dc.DrawGeometry(null, pen, geo);
            dc.Pop();
        }
    }
}
