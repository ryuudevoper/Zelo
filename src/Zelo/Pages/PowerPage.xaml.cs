using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Zelo.Controls;
using Zelo.Core;
using Zelo.Services;

namespace Zelo.Pages;

public partial class PowerPage : UserControl
{
    bool _loaded;

    public PowerPage()
    {
        InitializeComponent();
        Loaded += (_, _) => { if (!_loaded) { _loaded = true; Run_Click(this, new RoutedEventArgs()); } };
    }

    async void Run_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            using (Ui.Busy(Actions, Bar, Status, "Lendo o relatório de bateria e os registros de energia…"))
            {
                ShowBattery(await Power.BatteryAsync());
                PlanText.Text = $"Em uso: {await Power.PlanAsync()}. Em notebook, \"Equilibrado\" já sobe para o máximo quando precisa; \"Alto desempenho\" gasta mais bateria sem ganho perceptível no dia a dia.";

                var req = await Power.RequestsAsync();
                Requests.ItemsSource = req;
                Requests.Visibility = req.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                ReqNote.Text = !Sys.IsAdmin ? "Precisa do Zelo aberto como administrador." :
                    req.Count == 0 ? "Nada impedindo a suspensão agora." : "Players de vídeo e chamadas fazem isso de propósito. Se for algo parado, feche o programa.";

                var wakes = await Task.Run(() => Power.Wakes());
                Wakes.ItemsSource = wakes;
                Wakes.Visibility = wakes.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                WakeNote.Text = wakes.Count == 0 ? "Nenhuma volta da suspensão registrada no período." : "";
                WakeNote.Visibility = WakeNote.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

                Devices.ItemsSource = await Power.WakeArmedAsync();
            }
            Status.Text = $"Atualizado às {DateTime.Now:HH:mm}.";
        }
        catch (Exception ex) { Ui.Error("Não foi possível ler as informações de energia.", ex); }
    }

    void ShowBattery(BatteryInfo? b)
    {
        if (b == null || b.Design <= 0)
        {
            RingBox.Visibility = Visibility.Collapsed;
            BatTitle.Text = "Sem bateria";
            BatText.Text = "Este PC não tem bateria (ou o Windows não a reconhece).";
            CapacityCard.Visibility = Visibility.Collapsed;
            return;
        }
        RingBox.Visibility = Visibility.Visible;
        int health = (int)Math.Round((1 - b.Wear) * 100);
        HealthText.Text = $"{health}%";
        HealthRing.Stroke = b.Wear > 0.4 ? (Brush)FindResource("Bad") : null;
        HealthRing.AnimateTo(health);
        BatTitle.Text = b.Wear > 0.4 ? "Bateria bem desgastada" : b.Wear > 0.2 ? "Bateria com desgaste normal de uso" : "Bateria em bom estado";
        var lines = new List<string>
        {
            $"Carga total hoje: {b.Full:N0} mWh. Quando nova: {b.Design:N0} mWh.",
        };
        if (b.Cycles > 0) lines.Add($"{b.Cycles} ciclos de carga.");
        if (b.RuntimeFull is TimeSpan r && r > TimeSpan.Zero)
            lines.Add($"Autonomia estimada pelo seu uso: {Fmt.Span(r)}" + (b.RuntimeDesign is TimeSpan d && d > r ? $" (nova seria {Fmt.Span(d)})." : "."));
        if (b.Name.Length > 0) lines.Add($"{b.Name}{(b.Chemistry.Length > 0 ? " · " + b.Chemistry : "")}.");
        if (b.Wear > 0.4) lines.Add("Abaixo de 60% da capacidade original vale pensar na troca.");
        BatText.Text = string.Join("\n", lines);

        if (b.Capacity.Count > 1)
        {
            CapacityCard.Visibility = Visibility.Visible;
            var pts = b.Capacity.Select(c => (c.Day, (float?)c.Full)).ToList();
            CapChart.Set([new ChartSeries("Capacidade", pts, false, Color.FromRgb(0xE6, 0xE7, 0xEA))],
                pts.First().Day, pts.Last().Day, "", Math.Ceiling(b.Design * 1.05 / 1000) * 1000);
        }
    }

    async void Block_Click(object sender, RoutedEventArgs e)
    {
        if (Devices.ItemsSource is not List<WakeDevice> list) return;
        var sel = list.Where(d => d.Selected).ToList();
        if (sel.Count == 0) { Ui.Info("Marque os aparelhos que não devem acordar o PC."); return; }
        if (!Sys.IsAdmin) { Ui.Info("Precisa do Zelo aberto como administrador."); return; }
        int ok = 0;
        foreach (var d in sel) if (await Power.BlockWake(d.Name)) ok++;
        Status.Text = $"{ok} de {sel.Count} bloqueado(s). Para desfazer, use \"Liberar todos que o Zelo bloqueou\".";
        Devices.ItemsSource = await Power.WakeArmedAsync();
    }

    async void Allow_Click(object sender, RoutedEventArgs e)
    {
        var list = Power.Blocked();
        if (list.Count == 0) { Ui.Info("O Zelo não bloqueou nenhum aparelho."); return; }
        if (!Sys.IsAdmin) { Ui.Info("Precisa do Zelo aberto como administrador."); return; }
        int ok = 0;
        foreach (var d in list) if (await Power.AllowWake(d)) ok++;
        Status.Text = $"{ok} aparelho(s) liberado(s) para acordar o PC de novo.";
        Devices.ItemsSource = await Power.WakeArmedAsync();
    }

    void Open_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string t }) MainWindow.RunAction(t);
    }
}
