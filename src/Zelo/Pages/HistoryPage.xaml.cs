using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Zelo.Controls;
using Zelo.Core;
using Zelo.Services;

namespace Zelo.Pages;

public partial class HistoryPage : UserControl
{
    static readonly Color Cpu = Hue("HueCpu"), Gpu = Hue("HueGpu"), Ram = Hue("HueRam");
    static Color Hue(string key) => ((SolidColorBrush)Application.Current.Resources[key]).Color;

    public HistoryPage()
    {
        InitializeComponent();
        KeepSwitch.IsChecked = AppSettings.Current.KeepHistory;
        Limits.Text =
            $"• Processador acima de {Watch.CpuHot:0} °C em duas leituras seguidas.\n" +
            $"• Placa de vídeo acima de {Watch.GpuHot:0} °C em duas leituras seguidas.\n" +
            $"• Disco do sistema com menos de {Watch.SysFreeLow:0}% livres.\n" +
            "• Disco marcado pelo Windows como em risco ou com falha (só na vigia em segundo plano).\n" +
            "Cada assunto avisa no máximo uma vez a cada 6 horas.";
        IsVisibleChanged += async (_, _) =>
        {
            if (!IsVisible) return;
            Draw();
            BgSwitch.IsChecked = await Watch.IsScheduled();
        };
    }

    TimeSpan Span => Month.IsChecked == true ? TimeSpan.FromDays(30) : Week.IsChecked == true ? TimeSpan.FromDays(7) : TimeSpan.FromHours(24);

    void Range_Click(object sender, RoutedEventArgs e) => Draw();

    void Draw()
    {
        var span = Span;
        var data = Watch.Load(span);
        // Em 7 ou 30 dias, junta em médias de 15 minutos / 1 hora para o gráfico não ficar pesado.
        if (span.TotalDays > 1.5) data = Average(data, span.TotalDays > 10 ? TimeSpan.FromHours(1) : TimeSpan.FromMinutes(15));
        var to = DateTime.Now;
        var from = to - span;
        List<(DateTime, float?)> P(Func<Sample, float?> f) => data.Select(s => (s.Time, f(s))).ToList();

        TempChart.Set([
            new ChartSeries("Processador", P(s => s.CpuTemp), false, Cpu),
            new ChartSeries("Placa de vídeo", P(s => s.GpuTemp), true, Gpu),
        ], from, to, " °C", null, Watch.CpuHot);
        LoadChart.Set([
            new ChartSeries("Processador", P(s => s.CpuLoad), false, Cpu),
            new ChartSeries("Placa de vídeo", P(s => s.GpuLoad), true, Gpu),
            new ChartSeries("Memória", P(s => s.RamPct), false, Ram),
        ], from, to, "%", 100);

        TempLegend.Text = Legend(data, s => s.CpuTemp, s => s.GpuTemp, " °C", "azul: processador · violeta tracejada: placa de vídeo");
        LoadLegend.Text = "azul: processador · violeta tracejada: placa de vídeo · verde-água: memória";
        Status.Text = data.Count == 0
            ? (AppSettings.Current.KeepHistory ? "Ainda sem leituras. A primeira entra em até 1 minuto." : "O histórico está desligado.")
            : $"{data.Count:N0} pontos no período.";
    }

    static string Legend(List<Sample> d, Func<Sample, float?> a, Func<Sample, float?> b, string unit, string how)
    {
        var ma = d.Select(a).Where(x => x.HasValue).DefaultIfEmpty(null).Max();
        var mb = d.Select(b).Where(x => x.HasValue).DefaultIfEmpty(null).Max();
        var parts = new List<string> { how };
        if (ma is float x) parts.Add($"máx. CPU {x:0}{unit}");
        if (mb is float y) parts.Add($"máx. vídeo {y:0}{unit}");
        return string.Join(" · ", parts);
    }

    static List<Sample> Average(List<Sample> d, TimeSpan bucket) =>
        d.GroupBy(s => s.Time.Ticks / bucket.Ticks)
         .Select(g =>
         {
             static float? Avg(IEnumerable<float?> v) { var l = v.Where(x => x.HasValue).ToList(); return l.Count == 0 ? null : l.Average(x => x!.Value); }
             // Temperatura usa o máximo do intervalo, para um pico não sumir na média.
             static float? Max(IEnumerable<float?> v) { var l = v.Where(x => x.HasValue).ToList(); return l.Count == 0 ? null : l.Max(); }
             return new Sample(new DateTime(g.Key * bucket.Ticks), Max(g.Select(s => s.CpuTemp)), Max(g.Select(s => s.GpuTemp)),
                 Avg(g.Select(s => s.CpuLoad)), Avg(g.Select(s => s.GpuLoad)), Avg(g.Select(s => s.RamPct)), Avg(g.Select(s => s.SysFreePct)));
         }).ToList();

    void Keep_Click(object sender, RoutedEventArgs e)
    {
        AppSettings.Current.KeepHistory = KeepSwitch.IsChecked == true;
        AppSettings.Current.Save();
        Draw();
    }

    async void Bg_Click(object sender, RoutedEventArgs e)
    {
        if (BgSwitch.IsChecked == true)
        {
            if (await Watch.Schedule() is string err) { Ui.Info(err); BgSwitch.IsChecked = false; }
        }
        else await Watch.Unschedule();
    }

    void Folder_Click(object sender, RoutedEventArgs e)
    {
        var dir = Paths.In("historico");
        Directory.CreateDirectory(dir);
        Sys.Open(dir);
    }
}
