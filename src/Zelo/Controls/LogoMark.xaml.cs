using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Zelo.Core;

namespace Zelo.Controls;

public partial class LogoMark : UserControl
{
    public LogoMark() => InitializeComponent();

    /// <summary>Entrada do logo: o quadrado aparece, o "Z" se desenha e o ponto acende no fim.</summary>
    public void Play(int delayMs = 0)
    {
        Anim.Double(TileScale, ScaleTransform.ScaleXProperty, 1, 380, 0.86, delayMs);
        Anim.Double(TileScale, ScaleTransform.ScaleYProperty, 1, 380, 0.86, delayMs);
        Anim.Double(Tile, OpacityProperty, 1, 240, 0, delayMs);
        Anim.Double(Pulse, Shape.StrokeDashOffsetProperty, 0, 560, 18, delayMs + 160);
        Anim.Double(Pulse, OpacityProperty, 1, 40, 0, delayMs + 160); // esconde a ponta do traço antes de começar
        Anim.Double(Dot, OpacityProperty, 1, 200, 0, delayMs + 680);
    }
}
