using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Zelo.Core;

namespace Zelo;

/// <summary>
/// Tela de abertura. Enquanto ela roda, o inventário do PC já está sendo lido, então a Visão geral abre pronta.
///
/// Completa (≈3 s, na primeira vez ou se o usuário pedir "sempre"): a luz aparece enquanto o disco
/// gira até o lugar, o nome se escreve; a frase e a barra aparecem.
/// Curta (≈1,5 s): só logo e nome. Sem animações: tudo parado, fecha quando a leitura termina.
/// Clique, Esc, Enter ou Espaço pulam.
/// </summary>
public partial class SplashWindow : Window
{
    readonly TaskCompletionSource _skip = new();
    readonly bool _full;

    public SplashWindow()
    {
        InitializeComponent();
        VersionText.Text = "v" + Ui.Version;
        var s = AppSettings.Current;
        _full = AppSettings.Animate && (s.AlwaysFullIntro || !s.IntroSeen);
        SourceInitialized += (_, _) => Chrome.Rounded(this);
        MouseLeftButtonDown += (_, _) => _skip.TrySetResult();
        KeyDown += (_, e) => { if (e.Key is Key.Escape or Key.Enter or Key.Space) _skip.TrySetResult(); };
    }

    void Skip_Click(object sender, RoutedEventArgs e) => _skip.TrySetResult();

    public async Task RunAsync(Task work)
    {
        var sw = Stopwatch.StartNew();
        if (!AppSettings.Animate) ShowStatic();
        else if (_full) PlayFull();
        else PlayShort();

        int min = !AppSettings.Animate ? 0 : _full ? 3000 : 1500;
        // Espera o fim da animação (ou o usuário pular) e a leitura do PC (no máximo 6 s).
        var animation = Task.WhenAny(Task.Delay(min), _skip.Task);
        var reading = Task.WhenAny(work, Task.Delay(Math.Max(0, 6000 - (int)sw.ElapsedMilliseconds)));
        await Task.WhenAll(animation, reading);

        if (_full) { AppSettings.Current.IntroSeen = true; AppSettings.Current.Save(); }
        if (AppSettings.Animate)
        {
            Go(Root, OpacityProperty, 0, 0, 200);
            Go(WinScale, ScaleTransform.ScaleXProperty, 0.985, 0, 200);
            Go(WinScale, ScaleTransform.ScaleYProperty, 0.985, 0, 200);
            await Task.Delay(210);
        }
    }

    void ShowStatic()
    {
        Root.Opacity = 1; Logo.Opacity = 1; Tagline.Opacity = 1; Footer.Opacity = 1;
        Bar.Visibility = Visibility.Collapsed;
    }

    void PlayShort()
    {
        Go(Root, OpacityProperty, 1, 0, 180, 0);
        Go(Logo, OpacityProperty, 1, 40, 160, 0);
        Logo.Play(40);
        Word.Play(340);
        SlideIn(Tagline, TaglineT, 760);
        Go(Footer, OpacityProperty, 1, 820, 220, 0);
    }

    void PlayFull()
    {
        Skip.Visibility = Visibility.Visible;
        Go(Root, OpacityProperty, 1, 0, 220, 0);

        Go(Logo, OpacityProperty, 1, 120, 320, 0);
        Logo.Play(160);
        // O nome se escreve, a frase sobe e o rodapé aparece.
        Word.Play(1420);
        SlideIn(Tagline, TaglineT, 1950);
        Go(Footer, OpacityProperty, 1, 2150, 260, 0);
    }

    void SlideIn(UIElement e, TranslateTransform t, int delay)
    {
        Go(e, OpacityProperty, 1, delay, 260, 0);
        Go(t, TranslateTransform.YProperty, 0, delay, 320, 8);
    }

    static void Go(IAnimatable target, DependencyProperty prop, double to, int delay, int ms, double? from = null, IEasingFunction? ease = null)
    {
        var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms))
        {
            BeginTime = TimeSpan.FromMilliseconds(delay),
            EasingFunction = ease ?? new CubicEase { EasingMode = EasingMode.EaseOut },
        };
        if (from.HasValue) { a.From = from; ((DependencyObject)target).SetValue(prop, from.Value); }
        target.BeginAnimation(prop, a);
    }
}
