using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Zelo.Services;

namespace Zelo.Controls;

/// <summary>
/// Mapa em blocos (treemap "squarified"): a área de cada bloco é proporcional ao tamanho.
/// Pastas em cinza escuro, arquivos em cinza claro. Clique numa pasta para entrar nela.
/// A lista ao lado do mapa faz o mesmo pelo teclado.
/// </summary>
public class Treemap : FrameworkElement
{
    List<DiskNode> _items = [];
    readonly List<(Rect R, DiskNode N)> _rects = [];
    DiskNode? _hover;

    public event Action<DiskNode>? Open;

    public void SetItems(List<DiskNode> items) { _items = items; _hover = null; InvalidateVisual(); }

    static Brush B(byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromRgb(r, g, b)); x.Freeze(); return x; }
    static readonly Brush DirFill = B(0x2B, 0x2D, 0x34), DirHover = B(0x37, 0x3A, 0x42);
    static readonly Brush FileFill = B(0x45, 0x48, 0x51), FileHover = B(0x52, 0x56, 0x60);
    static readonly Brush GroupFill = B(0x22, 0x24, 0x29);
    static readonly Brush TextBrush = B(0xE6, 0xE7, 0xEA), MutedBrush = B(0x9A, 0x9C, 0xA4);
    static readonly Pen Edge = new(B(0x14, 0x15, 0x18), 2);
    static readonly Typeface Face = new("Segoe UI");
    static readonly Typeface FaceBold = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
        _rects.Clear();
        if (_items.Count == 0 || w < 20 || h < 20) return;
        Layout(_items, new Rect(0, 0, w, h));
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        foreach (var (r, n) in _rects)
        {
            if (r.Width < 1 || r.Height < 1) continue;
            bool hov = ReferenceEquals(n, _hover);
            var fill = n.IsGroup ? GroupFill : n.IsDir ? (hov ? DirHover : DirFill) : (hov ? FileHover : FileFill);
            dc.DrawRectangle(fill, Edge, r);
            if (r.Width < 60 || r.Height < 30) continue;
            dc.PushClip(new RectangleGeometry(new Rect(r.X + 6, r.Y + 4, r.Width - 12, r.Height - 8)));
            var title = new FormattedText(n.Name, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, FaceBold, 12, TextBrush, dpi)
                { MaxTextWidth = Math.Max(1, r.Width - 12), MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
            dc.DrawText(title, new Point(r.X + 7, r.Y + 6));
            if (r.Height >= 46)
                dc.DrawText(new FormattedText(n.SizeText, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Face, 11, MutedBrush, dpi),
                    new Point(r.X + 7, r.Y + 23));
            dc.Pop();
        }
    }

    /// <summary>Squarified (Bruls, Huizing e van Wijk): agrupa itens em faixas para os blocos ficarem perto de quadrados.</summary>
    void Layout(List<DiskNode> items, Rect area)
    {
        double total = items.Sum(i => (double)i.Size);
        if (total <= 0) return;
        double scale = area.Width * area.Height / total;
        var row = new List<(DiskNode N, double A)>();
        var rest = new Queue<(DiskNode N, double A)>(items.Select(i => (i, i.Size * scale)));
        while (rest.Count > 0)
        {
            double side = Math.Min(area.Width, area.Height);
            var next = rest.Peek();
            if (row.Count == 0 || Worst(row, side) >= Worst([.. row, next], side))
            {
                row.Add(rest.Dequeue());
                continue;
            }
            area = Place(row, area);
            row.Clear();
        }
        if (row.Count > 0) Place(row, area);
    }

    static double Worst(List<(DiskNode N, double A)> row, double side)
    {
        double s = row.Sum(r => r.A), max = row.Max(r => r.A), min = row.Min(r => r.A);
        if (s <= 0 || min <= 0) return double.MaxValue;
        double s2 = s * s, w2 = side * side;
        return Math.Max(w2 * max / s2, s2 / (w2 * min));
    }

    Rect Place(List<(DiskNode N, double A)> row, Rect area)
    {
        double s = row.Sum(r => r.A);
        if (area.Width >= area.Height)
        {
            double colW = area.Height > 0 ? s / area.Height : 0;
            double y = area.Y;
            foreach (var (n, a) in row)
            {
                double hh = colW > 0 ? a / colW : 0;
                _rects.Add((new Rect(area.X, y, colW, hh), n));
                y += hh;
            }
            return new Rect(area.X + colW, area.Y, Math.Max(0, area.Width - colW), area.Height);
        }
        else
        {
            double rowH = area.Width > 0 ? s / area.Width : 0;
            double x = area.X;
            foreach (var (n, a) in row)
            {
                double ww = rowH > 0 ? a / rowH : 0;
                _rects.Add((new Rect(x, area.Y, ww, rowH), n));
                x += ww;
            }
            return new Rect(area.X, area.Y + rowH, area.Width, Math.Max(0, area.Height - rowH));
        }
    }

    DiskNode? Hit(Point p)
    {
        foreach (var (r, n) in _rects) if (r.Contains(p)) return n;
        return null;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var n = Hit(e.GetPosition(this));
        if (!ReferenceEquals(n, _hover))
        {
            _hover = n;
            ToolTip = n == null ? null : $"{n.Name}\n{n.SizeText}{(n.IsDir ? " · " + n.FilesText : "")}";
            Cursor = n is { IsDir: true, IsGroup: false } ? Cursors.Hand : null;
            InvalidateVisual();
        }
    }

    protected override void OnMouseLeave(MouseEventArgs e) { _hover = null; InvalidateVisual(); }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (Hit(e.GetPosition(this)) is { } n) Open?.Invoke(n);
    }
}
