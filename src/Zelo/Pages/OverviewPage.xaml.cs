using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using Zelo.Core;
using Zelo.Services;

namespace Zelo.Pages;

public partial class OverviewPage : UserControl
{
    List<InfoSection> _data = [];

    public OverviewPage()
    {
        InitializeComponent();
        Loaded += async (_, _) => { if (_data.Count == 0) { ShowSinceLast(); await Load(HardwareInfo.Preload); } };
    }

    // ---------- Check-up guiado ----------

    CheckupPlan? _plan;
    CancellationTokenSource? _cts;

    /// <summary>Modo de capturas: roda só a análise (não aplica nada) para fotografar o cartão.</summary>
    public async Task<FrameworkElement> SnapshotCheckup()
    {
        Checkup_Click(this, new RoutedEventArgs());
        for (int i = 0; i < 120 && PlanPanel.Visibility != Visibility.Visible; i++) await Task.Delay(1000);
        await Task.Delay(800);
        return CheckCard;
    }

    /// <summary>Antes e depois desde o último check-up aplicado (medidas reais, sem estimativa).</summary>
    async void ShowSinceLast(int? scoreNow = null)
    {
        if (Checkup.Last() is not { } last) return;
        var (boot, startup) = await Task.Run(() => (Boot.Read(30), Startup.List().Count(i => i.Enabled && !i.Missing)));
        var changes = Checkup.SinceLast(last, boot, startup, Checkup.SystemFreeBytes(), scoreNow);
        if (changes.Count == 0) return;
        SinceTitle.Text = $"DESDE O ÚLTIMO CHECK-UP ({last.When:dd/MM/yyyy})";
        SinceList.ItemsSource = changes;
        SincePanel.Visibility = Visibility.Visible;
    }

    async void Checkup_Click(object sender, RoutedEventArgs e)
    {
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        try
        {
            using (Ui.Busy(CheckBtn, Bar, Status, "Fazendo o check-up…"))
                _plan = await Checkup.Analyze(new Progress<string>(s => Status.Text = s), _cts.Token);
            ShowPlan(_plan);
            ShowSinceLast(_plan.Score);
            Status.Text = "Check-up pronto. Confira a lista antes de aplicar.";
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Ui.Error("O check-up falhou.", ex); }
    }

    void ShowPlan(CheckupPlan p)
    {
        PlanScore.Text = $"Nota da Saúde: {p.Score} de 100";
        Problems.ItemsSource = p.Problems;
        ProblemsTitle.Visibility = Problems.Visibility = p.Problems.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        DoClean.Content = p.Junk.Count > 0 ? $"Limpar arquivos que sobram ({Fmt.Bytes(p.JunkBytes)})" : "Limpar arquivos que sobram (nada para limpar agora)";
        DoClean.IsEnabled = p.Junk.Count > 0; DoClean.IsChecked = p.Junk.Count > 0;
        CleanInfo.Text = p.Junk.Count > 0
            ? "Só as categorias seguras da Limpeza rápida: " + string.Join(", ", p.Junk.Select(j => Loc.T(j.Name).ToLower(Loc.Culture))) + ". Nada de Lixeira nem arquivos pessoais."
            : "Os temporários e caches seguros já estão limpos.";

        DoTweaks.Content = p.Tweaks.Count switch
        {
            0 => "Otimizações seguras (todas já aplicadas)",
            1 => "Aplicar 1 otimização segura",
            int n => $"Aplicar {n} otimizações seguras",
        };
        DoTweaks.IsEnabled = p.Tweaks.Count > 0; DoTweaks.IsChecked = p.Tweaks.Count > 0;
        TweaksInfo.Text = p.Tweaks.Count > 0
            ? string.Join(", ", p.Tweaks.Select(t => Loc.T(t.Name))) + ". " + Loc.T("Todas podem ser desfeitas na Central de mudanças.")
            : "Nada a aplicar.";

        var slow = p.Boot?.Delays.FirstOrDefault();
        StartupInfo.Text = (p.StartupOn.Count == 1 ? "1 programa abre junto com o Windows." : $"{p.StartupOn.Count} programas abrem junto com o Windows.") +
            (p.Boot?.AverageDesktop is double avg ? $" O PC leva em média {Fmt.Seconds(avg)} para chegar à área de trabalho." : "") +
            (slow != null ? $" O que mais atrasou: {slow.Name}." : "") +
            " Desativar é escolha sua: o Zelo não mexe nisso sozinho. Programas e drivers desatualizados ficam nas páginas próprias.";

        ApplyBtn.IsEnabled = p.Junk.Count > 0 || p.Tweaks.Count > 0;
        DoneText.Visibility = Visibility.Collapsed;
        PlanPanel.Visibility = Visibility.Visible;
    }

    async void ApplyCheckup_Click(object sender, RoutedEventArgs e)
    {
        if (_plan is not { } p) return;
        bool clean = DoClean.IsChecked == true && p.Junk.Count > 0, tweaks = DoTweaks.IsChecked == true && p.Tweaks.Count > 0;
        if (!clean && !tweaks) { Ui.Info("Marque pelo menos uma das opções."); return; }
        var lines = new List<string>();
        if (clean) lines.Add($"• Limpar {Fmt.Bytes(p.JunkBytes)} de temporários e caches");
        if (tweaks) lines.Add(p.Tweaks.Count == 1 ? "• Aplicar 1 otimização segura" : $"• Aplicar {p.Tweaks.Count} otimizações seguras");
        lines.Add(CheckRestore.IsOn ? "• Criar um ponto de restauração antes" : "• Sem ponto de restauração (caixa desmarcada)");
        // cada linha traduzida sozinha, para a caixa manter as quebras de linha
        if (!Ui.Confirm(Loc.T("O check-up vai:") + "\n" + string.Join("\n", lines.Select(l => "• " + Loc.T(l.TrimStart('•', ' ')))))) return;
        try
        {
            (long Freed, int Applied, List<string> Errors) r;
            using (Ui.Busy(PlanPanel, Bar, Status, "Aplicando…"))
                r = await Checkup.Apply(p, clean, tweaks, CheckRestore.IsOn, new Progress<string>(s => Status.Text = s), CancellationToken.None);
            DoneText.Text = $"Feito: {Fmt.Bytes(r.Freed)} liberados e " + (r.Applied == 1 ? "1 ajuste aplicado." : $"{r.Applied} ajustes aplicados.") +
                (p.Tweaks.Any(t => t.NeedsRestart) && r.Applied > 0 ? " Alguns ajustes valem depois de reiniciar." : "") +
                " Na próxima vez que ligar o PC, o tempo para ligar aparece aqui ao lado do de antes." +
                (r.Errors.Count > 0 ? " Não deu certo: " + string.Join("; ", r.Errors) : "");
            DoneText.Visibility = Visibility.Visible;
            ApplyBtn.IsEnabled = false;
            Status.Text = "Check-up aplicado.";
        }
        catch (Exception ex) { Ui.Error("Não foi possível aplicar o check-up.", ex); }
    }

    void Go_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string target }) MainWindow.RunAction(target);
    }

    async Task Load(Task<(List<InfoSection>, Summary)>? ready = null)
    {
        using (Ui.Busy(Actions, Bar, Status, "Lendo o hardware…"))
        {
            var (sections, sum) = await (ready ?? Task.Run(() => (HardwareInfo.Collect(), HardwareInfo.GetSummary())));
            _data = sections;
            ShowSummary(sum);
            // Duas colunas independentes: cada cartão tem a altura do próprio conteúdo.
            ColLeft.ItemsSource = _data.Where((_, i) => i % 2 == 0).ToList();
            ColRight.ItemsSource = _data.Where((_, i) => i % 2 == 1).ToList();
        }
        Status.Text = $"Atualizado às {DateTime.Now:HH:mm:ss}. Dá para selecionar e copiar qualquer valor.";
        await Dispatcher.InvokeAsync(() =>
        {
            var cards = new[] { ColLeft, ColRight }
                .SelectMany(col => Enumerable.Range(0, col.Items.Count).Select(i => col.ItemContainerGenerator.ContainerFromIndex(i) as ContentPresenter))
                .Where(c => c != null && VisualTreeHelper.GetChildrenCount(c) > 0)
                .Select(c => (FrameworkElement)VisualTreeHelper.GetChild(c!, 0));
            Anim.Stagger(cards);
            Anim.Stagger(HeroGrid.Children.OfType<FrameworkElement>());
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    void ShowSummary(Summary s)
    {
        CpuName.Text = s.Cpu;
        CpuDetail.Text = s.CpuDetail;
        GpuName.Text = s.Gpu;
        GpuDetail.Text = s.GpuDetail;
        RamTotal.Text = Fmt.Bytes(s.RamTotal);
        RamDetail.Text = "em uso agora";
        RamPct.Text = $"{s.RamUsedPct:0}%";
        RamRing.Stroke = LevelBrush(s.RamUsedPct, 85, 95);
        RamRing.AnimateTo(s.RamUsedPct);
        DiskName.Text = s.DiskName;
        DiskDetail.Text = s.DiskDetail;
        DiskPct.Text = $"{s.DiskUsedPct:0}%";
        DiskRing.Stroke = LevelBrush(s.DiskUsedPct, 85, 93);
        DiskRing.AnimateTo(s.DiskUsedPct);
        Header.Subtitle = $"{s.Windows} · ligado há {s.Uptime}";
    }

    /// <summary>Gradiente normal; amarelo ou vermelho quando está perto de encher.</summary>
    static Brush? LevelBrush(double pct, double warn, double bad) =>
        pct >= bad ? (Brush)Application.Current.Resources["Bad"] :
        pct >= warn ? (Brush)Application.Current.Resources["Warn"] : null;

    async void Refresh_Click(object sender, RoutedEventArgs e) => await Load();

    void Export_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Filter = "Página HTML|*.html",
            FileName = $"relatorio-{Environment.MachineName}-{DateTime.Now:yyyy-MM-dd}.html",
        };
        if (dlg.ShowDialog() != true) return;
        try
        {
            File.WriteAllText(dlg.FileName, Report.Html(_data, MainWindow.LastFindings));
            Status.Text = "Relatório salvo em " + dlg.FileName +
                          (MainWindow.LastFindings == null ? ". Rode a verificação em Saúde para incluir os resultados." : "");
            Sys.Open(dlg.FileName);
        }
        catch (Exception ex) { Ui.Error("Não foi possível salvar o relatório.", ex); }
    }
}
