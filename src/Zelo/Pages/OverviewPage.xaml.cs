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
        Loaded += async (_, _) => { if (_data.Count == 0) await Load(HardwareInfo.Preload); };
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
