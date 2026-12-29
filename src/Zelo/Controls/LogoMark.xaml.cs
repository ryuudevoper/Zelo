using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Zelo.Core;

namespace Zelo.Controls;

/// <summary>A estrela do Zelo. A luz dela diz como o PC está: clara (em ordem), âmbar (atenção) ou vermelha (crítico).</summary>
public partial class LogoMark : UserControl
{
    static readonly Dictionary<string, BitmapSource> Cache = [];

    /// <summary>Desenho de tamanho pequeno: luz lisa e um arco só, para continuar legível.</summary>
    public bool Small { get; set; }
    int _level;

    public LogoMark()
    {
        InitializeComponent();
        Loaded += (_, _) => Draw();
    }

    /// <summary>Muda a cor da luz: 0 em ordem, 1 atenção, 2 crítico.</summary>
    public void Show(int level)
    {
        if (level == _level) return;
        _level = level;
        Draw();
        Anim.Double(Lit, OpacityProperty, 1, 280, 0);
    }

    void Draw()
    {
        Lit.Source = Load(Small ? "pequeno" : _level switch { 2 => "rubro", 1 => "ambar", _ => "gelo" });
    }

    static BitmapSource Load(string name)
    {
        if (Cache.TryGetValue(name, out var hit)) return hit;
        var b = new BitmapImage(new Uri($"pack://application:,,,/Assets/marca-{name}.png"));
        b.Freeze();
        return Cache[name] = b;
    }

    /// <summary>Entrada: a luz aparece enquanto a estrela termina de girar até o lugar.</summary>
    public void Play(int delayMs = 0)
    {
        Anim.Double(Lit, OpacityProperty, 1, 700, 0, delayMs);
        Anim.Double(Turn, RotateTransform.AngleProperty, 0, 1000, -14, delayMs);
        Anim.Double(Scale, ScaleTransform.ScaleXProperty, 1, 1000, 0.9, delayMs);
        Anim.Double(Scale, ScaleTransform.ScaleYProperty, 1, 1000, 0.9, delayMs);
    }
}
