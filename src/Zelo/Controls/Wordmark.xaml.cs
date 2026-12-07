using System.Windows.Controls;
using System.Windows.Shapes;
using Zelo.Core;

namespace Zelo.Controls;

public partial class Wordmark : UserControl
{
    public Wordmark() => InitializeComponent();

    /// <summary>As letras se escrevem uma depois da outra.</summary>
    public void Play(int delayMs = 0)
    {
        int d = delayMs;
        foreach (var (p, dash) in new (System.Windows.Shapes.Path, double)[] { (Z, 22), (E, 22), (L, 9), (O, 19) })
        {
            Anim.Double(p, Shape.StrokeDashOffsetProperty, 0, 420, dash, d);
            // A ponta arredondada do traço apareceria como um ponto solto antes da letra começar.
            Anim.Double(p, OpacityProperty, 1, 60, 0, d);
            d += 110;
        }
    }
}
