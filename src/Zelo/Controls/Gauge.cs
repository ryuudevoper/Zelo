using System.Windows;
using System.Windows.Media;
using Zelo.Core;

namespace Zelo.Controls;

/// <summary>Medidor em linha, de 0 a 100, com uma marca no ponto em que o Zelo passa a avisar.</summary>
public class Gauge : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(Gauge), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
        nameof(Fill), typeof(Brush), typeof(Gauge), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public Brush? Fill { get => (Brush?)GetValue(FillProperty); set => SetValue(FillProperty, value); }
    /// <summary>Cor da peça medida, usada enquanto está com folga.</summary>
    public Brush? Hue { get; set; }
    /// <summary>Onde começa o aviso, em %.</summary>
    public double Limit { get; set; } = 85;

    const double Bar = 8;

    public Gauge() => Height = 16;

    public void AnimateTo(double v) => Anim.Double(this, ValueProperty, Math.Clamp(v, 0, 100), 280, 0);

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, y = (ActualHeight - Bar) / 2;
        if (w <= 0) return;
        var res = Application.Current.Resources;
        dc.DrawRoundedRectangle((Brush)res["Hover"], null, new Rect(0, y, w, Bar), Bar / 2, Bar / 2);
        double v = Math.Clamp(Value, 0, 100) / 100 * w;
        if (v > 0) dc.DrawRoundedRectangle(Fill ?? (Brush)res["Text"], null, new Rect(0, y, Math.Max(v, Bar), Bar), Bar / 2, Bar / 2);
        // marca do limite, acima e abaixo da barra, sem cortar o valor
        double x = Math.Round(Limit / 100 * w) - 1;
        dc.DrawRectangle((Brush)res["Muted"], null, new Rect(x, 0, 2, y - 1));
        dc.DrawRectangle((Brush)res["Muted"], null, new Rect(x, y + Bar + 1, 2, y - 1));
    }
}
