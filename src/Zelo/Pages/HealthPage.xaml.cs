using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Zelo.Core;
using Zelo.Services;

namespace Zelo.Pages;

public partial class HealthPage : UserControl
{
    public HealthPage() => InitializeComponent();

    async void Run_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            List<Finding> result;
            using (Ui.Busy(Actions, Bar, Status, "Verificando…"))
            {
                var progress = new Progress<string>(s => Status.Text = s);
                result = await Task.Run(() => Health.RunAsync(progress));
            }
            List.ItemsSource = result;
            MainWindow.LastFindings = result;
            ShowScore(result);
            Status.Text = $"Verificado às {DateTime.Now:HH:mm}.";
            await Dispatcher.InvokeAsync(() => Anim.Stagger(
                Enumerable.Range(0, List.Items.Count)
                    .Select(i => List.ItemContainerGenerator.ContainerFromIndex(i) as FrameworkElement)
                    .Where(x => x != null)!), System.Windows.Threading.DispatcherPriority.Loaded);
        }
        catch (Exception ex) { Ui.Error("A verificação falhou.", ex); }
    }

    /// <summary>
    /// Nota simples para leitura rápida: começa em 100 e perde pontos por problema.
    /// Crítico pesa 25, atenção 8, dica 2. O que importa continua sendo a lista abaixo.
    /// </summary>
    void ShowScore(List<Finding> r)
    {
        int crit = r.Count(f => f.Level == Severity.Critico);
        int warn = r.Count(f => f.Level == Severity.Atencao);
        int tips = r.Count(f => f.Level == Severity.Dica);
        int ok = r.Count(f => f.Level == Severity.Ok);
        int score = Math.Clamp(100 - crit * 25 - warn * 8 - tips * 2, 0, 100);

        Empty.Visibility = Visibility.Collapsed;
        ScoreCard.Visibility = Visibility.Visible;
        ScoreText.Text = score.ToString();
        (ScoreTitle.Text, ScoreSub.Text) = crit > 0
            ? ("Precisa de atenção agora", "Tem item crítico na lista. Comece por ele.")
            : warn > 0
                ? ("Bom, com pontos a melhorar", "Nada urgente, mas vale olhar os itens em amarelo.")
                : ("Tudo em ordem", "Nenhum problema encontrado nesta verificação.");
        ScoreRing.Stroke = crit > 0 ? (Brush)FindResource("Bad") : null;
        ScoreRing.AnimateTo(score);

        Counters.Children.Clear();
        AddCounter(crit, "crítico(s)", Severity.Critico);
        AddCounter(warn, "atenção", Severity.Atencao);
        AddCounter(tips, "dica(s)", Severity.Dica);
        AddCounter(ok, "OK", Severity.Ok);
        Anim.Double(ScoreCard, OpacityProperty, 1, 220, 0);
    }

    void AddCounter(int n, string label, Severity level)
    {
        var brush = (Brush)new LevelBrushConverter().Convert(level, typeof(Brush), null!, null!);
        var glyph = (string)new LevelGlyphConverter().Convert(level, typeof(string), null!, null!);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new TextBlock { Text = glyph, Style = (Style)FindResource("Icon"), FontSize = 13, Foreground = brush, Margin = new Thickness(0, 0, 7, 0) });
        row.Children.Add(new TextBlock { Text = $"{n} {Loc.T(label)}", FontWeight = FontWeights.SemiBold, FontSize = 13 });
        Counters.Children.Add(new Border
        {
            Child = row, Padding = new Thickness(10, 6, 12, 6), Margin = new Thickness(0, 0, 8, 0),
            CornerRadius = new CornerRadius(8), Background = (Brush)FindResource("Panel2"),
            BorderBrush = (Brush)FindResource("Line2"), BorderThickness = new Thickness(1),
        });
    }

    void Action_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string target }) MainWindow.RunAction(target);
    }
}
