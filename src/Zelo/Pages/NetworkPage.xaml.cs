using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Zelo.Core;
using Zelo.Services;

namespace Zelo.Pages;

public partial class NetworkPage : UserControl
{
    NetUsage? _usage;
    readonly System.Windows.Threading.DispatcherTimer _usageTimer = new() { Interval = TimeSpan.FromSeconds(2) };

    public NetworkPage()
    {
        InitializeComponent();
        _usageTimer.Tick += (_, _) => { if (_usage != null) UsageGrid.ItemsSource = _usage.Snapshot().Take(40).ToList(); };
        // A medição só roda com a página visível.
        IsVisibleChanged += (_, _) => { if (!IsVisible) StopUsage(); };
        Loaded += async (_, _) =>
        {
            var (kind, signal) = await NetTest.Link();
            LinkText.Text = signal is int s ? $"{kind} · sinal {s}%" : kind;
        };
    }

    void Usage_Click(object sender, RoutedEventArgs e)
    {
        if (_usage != null) { StopUsage(); return; }
        _usage = new NetUsage();
        if (!_usage.Start()) { Ui.Info(_usage.Error ?? "Não foi possível medir."); _usage = null; return; }
        UsageGrid.Visibility = Visibility.Visible;
        UsageBtn.Content = "Parar";
        _usageTimer.Start();
    }

    void StopUsage()
    {
        _usageTimer.Stop();
        _usage?.Dispose();
        _usage = null;
        UsageBtn.Content = "Medir";
    }

    async void Run_Click(object sender, RoutedEventArgs e)
    {
        var ct = CancellationToken.None;
        try
        {
            using (Ui.Busy(Actions, Bar, Status, "Testando…"))
            {
                var (kind, signal) = await NetTest.Link();
                LinkText.Text = signal is int s ? $"{kind} · sinal {s}%" : kind;

                var results = new List<PingResult>();
                PingGrid.ItemsSource = results;
                PingResult? gw = null;
                if (NetTest.Gateway() is string g)
                {
                    Status.Text = "Medindo até o roteador…";
                    gw = await NetTest.Ping("Roteador (rede de casa)", g, 30, ct);
                    results.Add(gw);
                    PingGrid.Items.Refresh();
                }
                Status.Text = "Medindo até a internet…";
                var net = await NetTest.Ping("Internet (Cloudflare)", "1.1.1.1", 30, ct);
                results.Add(net);
                results.Add(await NetTest.Ping("Internet (Google)", "8.8.8.8", 20, ct));
                PingGrid.Items.Refresh();
                if (Extra.Text.Trim() is { Length: > 2 } host)
                {
                    Status.Text = "Medindo até " + host + "…";
                    results.Add(await NetTest.Ping("Servidor escolhido", host, 30, ct));
                    PingGrid.Items.Refresh();
                }

                DiagCard.Visibility = Visibility.Visible;
                DiagText.Text = NetTest.Diagnose(gw, net, kind, signal);
                var level = results.Any(r => r.Level != Severity.Ok) ? Severity.Atencao : Severity.Ok;
                DiagIcon.Text = (string)new LevelGlyphConverter().Convert(level, typeof(string), null!, null!);
                DiagIcon.Foreground = (Brush)new LevelBrushConverter().Convert(level, typeof(Brush), null!, null!);

                Status.Text = "Testando servidores DNS…";
                DnsGrid.ItemsSource = await NetTest.DnsBench(ct);
            }
            Status.Text = $"Testado às {DateTime.Now:HH:mm}.";
        }
        catch (Exception ex) { Ui.Error("O teste de conexão falhou.", ex); }
    }
}
