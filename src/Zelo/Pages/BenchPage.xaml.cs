using System.Windows;
using System.Windows.Controls;
using Zelo.Core;
using Zelo.Services;

namespace Zelo.Pages;

public partial class BenchPage : UserControl
{
    CancellationTokenSource? _cts;

    public BenchPage()
    {
        InitializeComponent();
        DiskFolder.Text = Path.GetTempPath();
        ShowHistory();
    }

    void ShowHistory() => HistoryGrid.ItemsSource = Benchmark.History().OrderByDescending(h => h.When).ToList();

    async Task Run(params Func<CancellationToken, Task<BenchResult>>[] tests)
    {
        _cts = new CancellationTokenSource();
        try
        {
            using (Ui.Busy(Actions, Bar, Status, "Testando… não mexa no PC até terminar."))
                foreach (var t in tests)
                {
                    var r = await t(_cts.Token);
                    Status.Text = $"{r.Test}: {r.ScoreText}";
                    ShowHistory();
                }
            Status.Text = "Pronto.";
        }
        catch (OperationCanceledException) { Status.Text = "Cancelado."; }
        catch (Exception ex) { Ui.Error("O teste falhou.", ex); }
        finally { Actions.IsEnabled = true; }
    }

    Task<BenchResult> DiskTest(CancellationToken ct) =>
        Benchmark.Disk(DiskFolder.Text.Trim(), new Progress<string>(s => Status.Text = s), ct);

    async void All_Click(object sender, RoutedEventArgs e) =>
        await Run(Benchmark.CpuSingle, Benchmark.CpuMulti, Benchmark.Memory, DiskTest);

    async void Cpu_Click(object sender, RoutedEventArgs e) => await Run(Benchmark.CpuSingle, Benchmark.CpuMulti);
    async void Mem_Click(object sender, RoutedEventArgs e) => await Run(Benchmark.Memory);
    async void Disk_Click(object sender, RoutedEventArgs e) => await Run(DiskTest);

    void Cancel_Click(object sender, RoutedEventArgs e) => _cts?.Cancel();

    // ---------- Estabilidade ----------

    CancellationTokenSource? _stress;

    async void StressStart_Click(object sender, RoutedEventArgs e)
    {
        bool cpu = StressCpu.IsChecked == true, ram = StressRam.IsChecked == true;
        if (!cpu && !ram) { Ui.Info("Marque processador, memória ou os dois."); return; }
        int minutes = int.TryParse(StressMin.Text, out var m) ? Math.Clamp(m, 1, 240) : 10;
        int limit = int.TryParse(StressTemp.Text, out var t) ? Math.Clamp(t, 60, 100) : 95;

        // Sem temperatura da CPU, não dá para parar pelo calor: limita o tempo.
        var pc = await SensorHub.UpdateAsync();
        if (SensorHub.Max(pc, LibreHardwareMonitor.Hardware.SensorType.Temperature, LibreHardwareMonitor.Hardware.HardwareType.Cpu) == null)
        {
            if (!Ui.Confirm("O Zelo não está conseguindo ler a temperatura da CPU (falta o driver PawnIO, página Sensores).\n\n" +
                            "Sem isso o teste não consegue parar sozinho se esquentar demais. Rodar mesmo assim, limitado a 10 minutos?")) return;
            minutes = Math.Min(minutes, 10);
        }
        if (!Ui.Confirm($"Começar o teste de estabilidade por {minutes} min?\n\nSalve o que estiver aberto: se o PC estiver instável, ele pode travar ou reiniciar (é justamente isso que o teste procura).")) return;

        _stress = new CancellationTokenSource();
        StressStart.IsEnabled = false; StressStop.IsEnabled = true; StressOptions.IsEnabled = false;
        StResultCard.Visibility = Visibility.Collapsed;
        Status.Text = "Testando… o PC vai ficar lento.";
        var progress = new Progress<StressLive>(l =>
        {
            StElapsed.Text = $"{l.Elapsed:mm\\:ss} / {minutes}:00";
            StTemp.Text = l.CpuTemp is float c ? $"{c:0} · {l.MaxTemp:0} °C" : "sem leitura";
            StRam.Text = ram ? Fmt.Bytes(l.RamTestedBytes) : "—";
            StErrors.Text = l.RamErrors.ToString();
        });
        try
        {
            var r = await StressTest.Run(new StressOptions(minutes, cpu, ram, limit), progress, _stress.Token);
            StResultCard.Visibility = Visibility.Visible;
            StErrors.Text = (r.RamErrors + r.Whea).ToString();
            StResult.Text = r.Verdict + $" Duração: {r.Ran:mm\\:ss}. Temperatura máxima da CPU: {(r.MaxTemp > 0 ? $"{r.MaxTemp:0} °C" : "sem leitura")}." +
                            $" Erros de memória: {r.RamErrors}. Erros de hardware (WHEA): {r.Whea}." +
                            (r.ThrottleText is { } tt ? " " + tt : "");
            var level = r.Stable ? (r.Completed ? Severity.Ok : Severity.Dica) : Severity.Critico;
            StResultIcon.Text = (string)new LevelGlyphConverter().Convert(level, typeof(string), null!, null!);
            StResultIcon.Foreground = (System.Windows.Media.Brush)new LevelBrushConverter().Convert(level, typeof(System.Windows.Media.Brush), null!, null!);
            Status.Text = "Teste terminado.";
        }
        catch (Exception ex) { Ui.Error("O teste falhou.", ex); }
        finally { StressStart.IsEnabled = true; StressStop.IsEnabled = false; StressOptions.IsEnabled = true; }
    }

    void StressStop_Click(object sender, RoutedEventArgs e) => _stress?.Cancel();
}
