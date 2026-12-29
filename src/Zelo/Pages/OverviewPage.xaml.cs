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
        // Em janela estreita, o desenho sai de lado para não ficar atrás do texto.
        Hero.SizeChanged += (_, _) => Canvas.SetLeft(Mark, 180 + Math.Max(0, 960 - Hero.ActualWidth));
        // Uso ao vivo só com a página na tela.
        _live.Tick += (_, _) => ReadLive();
        IsVisibleChanged += (_, _) => { if (IsVisible) { ReadLive(); _live.Start(); } else _live.Stop(); };
    }

    // ---------- Ao vivo ----------

    readonly System.Windows.Threading.DispatcherTimer _live = new() { Interval = TimeSpan.FromSeconds(2) };

    void ReadLive()
    {
        var hw = GameLive.Hardware();
        if (hw.CpuLoad == null && hw.GpuLoad == null) return; // os sensores ainda estão abrindo
        Chart.Push(hw.CpuLoad, hw.GpuLoad);
        CpuLoad.Text = hw.CpuLoad is float c ? $"{c:0}%" : "—";
        GpuLoad.Text = hw.GpuLoad is float g ? $"{g:0}%" : "—";
        CpuTemp.Text = hw.CpuTemp is float ct ? $"{ct:0} °C" : "";
        GpuTemp.Text = hw.GpuTemp is float gt ? $"{gt:0} °C" : "";
    }

    // ---------- Check-up guiado ----------

    CheckupPlan? _plan;
    CancellationTokenSource? _cts;

    /// <summary>Modo de capturas: roda só a análise (não aplica nada) para fotografar o cartão.</summary>
    public async Task<FrameworkElement> SnapshotCheckup()
    {
        Hero.Visibility = Live.Visibility = Shortcuts.Visibility = Visibility.Collapsed; // a captura começa no topo do cartão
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
        SinceTitle.Text = $"Desde o último check-up ({last.When:dd/MM/yyyy})";
        SinceList.ItemsSource = changes;
        SincePanel.Visibility = CheckCard.Visibility = Visibility.Visible;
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
            // o resultado abre abaixo da dobra: leva a pessoa até ele
            _ = Dispatcher.InvokeAsync(() => Scroller.ScrollToVerticalOffset(CheckCard.TranslatePoint(new Point(0, 0), (UIElement)Scroller.Content).Y),
                System.Windows.Threading.DispatcherPriority.Loaded);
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
        PlanPanel.Visibility = CheckCard.Visibility = Visibility.Visible;
        // com o check-up feito, a frase e a luz passam a falar do resultado
        Headline.Text = p.Problems.Count switch { 0 => "Tudo em ordem no PC", 1 => "1 ponto para olhar", int n => $"{n} pontos para olhar" };
        Mark.Show(p.Problems.Any(f => f.Level == Severity.Critico) ? 2 : p.Problems.Count > 0 ? 1 : 0);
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
            Anim.Stagger([Hero, Live, Shortcuts, CheckCard]);
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    void ShowSummary(Summary s)
    {
        CpuName.Text = s.Cpu;
        CpuName.ToolTip = s.CpuDetail;
        GpuName.Text = s.Gpu;
        GpuName.ToolTip = s.GpuDetail;
        RamDetail.Text = $"{Fmt.Bytes((long)(s.RamTotal * s.RamUsedPct / 100))} de {Fmt.Bytes(s.RamTotal)} em uso";
        DiskDetail.Text = s.DiskDetail;
        DiskDetail.ToolTip = s.DiskName;
        int ram = Meter(RamPct, RamState, RamGauge, RamLimit, s.RamUsedPct, 85, 95);
        int disk = Meter(DiskPct, DiskState, DiskGauge, DiskLimit, s.DiskUsedPct, 85, 93);
        if (_plan == null) Mark.Show(Math.Max(Math.Min(ram, 1), disk)); // memória cheia passa sozinha: no máximo atenção
        if (_plan == null) Headline.Text = (ram, disk) switch
        {
            (0, 0) => "Memória e disco com folga",
            (_, 0) => ram == 2 ? "Memória no limite" : "Memória perto do limite",
            (0, _) => disk == 2 ? "Disco do Windows no limite" : "Disco do Windows perto do limite",
            (2, 2) => "Memória e disco no limite",
            (2, _) => "Memória no limite, disco perto do limite",
            (_, 2) => "Disco no limite, memória perto do limite",
            _ => "Memória e disco perto do limite",
        };
        Header.Subtitle = $"{s.Windows} · ligado há {s.Uptime}";
    }

    /// <summary>Preenche um medidor e devolve o nível: 0 com folga, 1 perto do limite, 2 no limite.</summary>
    static int Meter(TextBlock pct, TextBlock state, Controls.Gauge gauge, TextBlock limit, double value, double warn, double bad)
    {
        int level = value >= bad ? 2 : value >= warn ? 1 : 0;
        pct.Text = $"{value:0}%";
        state.Text = level switch { 2 => "No limite", 1 => "Perto do limite", _ => "Com folga" };
        state.Foreground = (Brush)Application.Current.Resources[level switch { 2 => "Bad", 1 => "Warn", _ => "Muted" }];
        gauge.Limit = warn;
        gauge.Fill = level == 0 ? gauge.Hue : state.Foreground;
        gauge.AnimateTo(value);
        limit.Text = $"aviso em {warn:0}%";
        return level;
    }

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
