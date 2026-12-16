using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Zelo.Core;

/// <summary>Preferências do app. Animações seguem a opção do Windows até o usuário escolher.</summary>
public class AppSettings
{
    public bool? Animations { get; set; }
    /// <summary>A abertura completa já foi mostrada uma vez.</summary>
    public bool IntroSeen { get; set; }
    /// <summary>Mostrar a abertura completa toda vez (senão, só a curta depois da primeira).</summary>
    public bool AlwaysFullIntro { get; set; }
    /// <summary>Atalho para mostrar/esconder o overlay de FPS.</summary>
    public string OverlayHotkey { get; set; } = "Ctrl+Alt+O";
    /// <summary>Atalho para começar/parar a gravação de partida.</summary>
    public string RecordHotkey { get; set; } = "Ctrl+Alt+R";
    /// <summary>Canto do overlay: 0 sup. esquerdo, 1 sup. direito, 2 inf. esquerdo, 3 inf. direito.</summary>
    public int OverlayCorner { get; set; }
    /// <summary>Dia (SUN, MON…) e horário da manutenção semanal.</summary>
    public string MaintenanceDay { get; set; } = "SUN";
    public string MaintenanceTime { get; set; } = "12:00";
    /// <summary>Procurar versão nova ao abrir (desligado por padrão: o Zelo só conecta quando você pede).</summary>
    public bool AutoUpdateCheck { get; set; }
    public DateTime LastUpdateCheck { get; set; }
    /// <summary>Guardar uma leitura de sensores por minuto enquanto o Zelo está aberto (fica só no PC).</summary>
    public bool KeepHistory { get; set; } = true;
    /// <summary>Ícone ao lado do relógio enquanto o Zelo está aberto.</summary>
    public bool TrayIcon { get; set; } = true;
    /// <summary>Fechar a janela só esconde o Zelo (o histórico e os avisos continuam).</summary>
    public bool CloseToTray { get; set; }
    /// <summary>Idioma: "auto" (o do Windows), "pt-BR", "en" ou "es".</summary>
    public string Language { get; set; } = "auto";
    /// <summary>Criar ponto de restauração antes de mudanças. Desligado por padrão: só a pessoa liga.</summary>
    public bool RestorePointFirst { get; set; }

    const string File = "settings.json";
    static AppSettings? _current;
    public static AppSettings Current => _current ??= Store.Load<AppSettings>(File);
    public void Save() => Store.Save(File, this);

    /// <summary>Liga animações? Padrão: "Efeitos de animação" do Windows.</summary>
    public static bool Animate => Current.Animations ?? SystemParameters.ClientAreaAnimation;
}

/// <summary>Ícone de um botão ou item de menu (código da fonte Segoe Fluent Icons).</summary>
public static class Ico
{
    public static readonly DependencyProperty GlyphProperty = DependencyProperty.RegisterAttached(
        "Glyph", typeof(string), typeof(Ico), new FrameworkPropertyMetadata(null));

    public static string? GetGlyph(DependencyObject o) => (string?)o.GetValue(GlyphProperty);
    public static void SetGlyph(DependencyObject o, string? v) => o.SetValue(GlyphProperty, v);
}

/// <summary>Ícone que acompanha o nível (OK, dica, atenção, crítico / seguro, moderado, arriscado).</summary>
public class LevelGlyphConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value switch
    {
        Severity.Ok or Risk.Seguro => "",       // visto
        Severity.Dica => "",                     // informação
        Severity.Atencao or Risk.Moderado => "", // aviso
        _ => "",                                 // erro
    };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Animações curtas da interface. Todas respeitam AppSettings.Animate.</summary>
public static class Anim
{
    static readonly IEasingFunction Out = new CubicEase { EasingMode = EasingMode.EaseOut };

    public static void Double(IAnimatable target, DependencyProperty prop, double to, int ms, double? from = null, int delayMs = 0)
    {
        if (!AppSettings.Animate)
        {
            target.BeginAnimation(prop, null);
            if (target is DependencyObject d) d.SetValue(prop, to);
            return;
        }
        var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms))
        {
            EasingFunction = Out,
            BeginTime = TimeSpan.FromMilliseconds(delayMs),
        };
        if (from.HasValue)
        {
            a.From = from.Value;
            // Sem isto, durante o atraso inicial o elemento apareceria no estado final e "piscaria".
            if (target is DependencyObject d) d.SetValue(prop, from.Value);
        }
        target.BeginAnimation(prop, a);
    }

    /// <summary>Entrada de página: aparece e sobe 10 px em 200 ms.</summary>
    public static void EnterPage(FrameworkElement e)
    {
        if (!AppSettings.Animate) { e.Opacity = 1; e.RenderTransform = Transform.Identity; return; }
        var t = new TranslateTransform(0, 10);
        e.RenderTransform = t;
        Double(e, UIElement.OpacityProperty, 1, 200, 0);
        Double(t, TranslateTransform.YProperty, 0, 240, 10);
    }

    /// <summary>Faz itens de uma lista entrarem um depois do outro (máx. 12 com atraso).</summary>
    public static void Stagger(IEnumerable<FrameworkElement> items)
    {
        int i = 0;
        foreach (var e in items)
        {
            if (!AppSettings.Animate) { e.Opacity = 1; continue; }
            var t = new TranslateTransform(0, 8);
            e.RenderTransform = t;
            int delay = Math.Min(i++, 12) * 35;
            Double(e, UIElement.OpacityProperty, 1, 180, 0, delay);
            Double(t, TranslateTransform.YProperty, 0, 220, 8, delay);
        }
    }
}

/// <summary>Anel de progresso com gradiente da marca. Value de 0 a 100.</summary>
public class Ring : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(Ring), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty ThicknessProperty = DependencyProperty.Register(
        nameof(Thickness), typeof(double), typeof(Ring), new FrameworkPropertyMetadata(8.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
        nameof(Stroke), typeof(Brush), typeof(Ring), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public double Thickness { get => (double)GetValue(ThicknessProperty); set => SetValue(ThicknessProperty, value); }
    public Brush? Stroke { get => (Brush?)GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }

    /// <summary>Anima até o valor (ou pula direto se as animações estiverem desligadas).</summary>
    public void AnimateTo(double v) => Anim.Double(this, ValueProperty, Math.Clamp(v, 0, 100), 700, 0);

    protected override void OnRender(DrawingContext dc)
    {
        double size = Math.Min(ActualWidth, ActualHeight);
        if (size <= 0) return;
        double r = (size - Thickness) / 2;
        var c = new Point(ActualWidth / 2, ActualHeight / 2);
        dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromRgb(0x2C, 0x2E, 0x35)), Thickness), c, r, r);

        double v = Math.Clamp(Value, 0, 100);
        if (v <= 0) return;
        var brush = Stroke ?? new SolidColorBrush(Color.FromRgb(0xD6, 0xD7, 0xDB));
        var pen = new Pen(brush, Thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        if (v >= 99.99) { dc.DrawEllipse(null, pen, c, r, r); return; }

        double angle = v / 100 * 360;
        double rad = (angle - 90) * Math.PI / 180;
        var start = new Point(c.X, c.Y - r);
        var end = new Point(c.X + r * Math.Cos(rad), c.Y + r * Math.Sin(rad));
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(start, false, false);
            ctx.ArcTo(end, new Size(r, r), 0, angle > 180, SweepDirection.Clockwise, true, true);
        }
        g.Freeze();
        dc.DrawGeometry(null, pen, g);
    }
}

public static class Chrome
{
    /// <summary>Cantos arredondados, borda fina e sombra nativos (Windows 11). No Windows 10 fica com cantos retos.</summary>
    public static void Rounded(Window w)
    {
        var h = new WindowInteropHelper(w).EnsureHandle();
        int round = 2;                                               // DWMWCP_ROUND
        DwmSetWindowAttribute(h, 33, ref round, sizeof(int));
        int dark = 1;
        DwmSetWindowAttribute(h, 20, ref dark, sizeof(int));
        int border = 0x00322D2C;                                     // #2C2D32
        DwmSetWindowAttribute(h, 34, ref border, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    /// <summary>Barra de título escura e da cor do fundo (Windows 11; no 10 fica só escura).</summary>
    public static void DarkTitleBar(Window w)
    {
        var h = new WindowInteropHelper(w).EnsureHandle();
        int on = 1;
        DwmSetWindowAttribute(h, 20, ref on, sizeof(int));          // modo escuro
        int caption = 0x00141211;                                    // #111214 em COLORREF (BGR)
        DwmSetWindowAttribute(h, 35, ref caption, sizeof(int));     // cor da barra
        int border = 0x00352E2C;                                     // #2C2E35
        DwmSetWindowAttribute(h, 34, ref border, sizeof(int));      // cor da borda
    }
}

/// <summary>Selo de contagem ("3 atenção") usado nos resumos das páginas.</summary>
public static class Chips
{
    public static void Add(System.Windows.Controls.Panel host, int n, string label, Severity level)
    {
        var brush = (Brush)new LevelBrushConverter().Convert(level, typeof(Brush), null!, null!);
        var glyph = (string)new LevelGlyphConverter().Convert(level, typeof(string), null!, null!);
        var row = new System.Windows.Controls.StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
        row.Children.Add(new System.Windows.Controls.TextBlock { Text = glyph, Style = (Style)host.FindResource("Icon"), FontSize = 13, Foreground = brush, Margin = new Thickness(0, 0, 7, 0) });
        row.Children.Add(new System.Windows.Controls.TextBlock { Text = $"{n} {Loc.T(label)}", FontWeight = FontWeights.SemiBold, FontSize = 13 });
        host.Children.Add(new System.Windows.Controls.Border
        {
            Child = row, Padding = new Thickness(10, 6, 12, 6), Margin = new Thickness(0, 0, 8, 8),
            CornerRadius = new CornerRadius(8), Background = (Brush)host.FindResource("Panel2"),
            BorderBrush = (Brush)host.FindResource("Line2"), BorderThickness = new Thickness(1),
        });
    }
}
