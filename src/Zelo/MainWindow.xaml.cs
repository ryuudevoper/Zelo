using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Zelo.Core;
using Zelo.Pages;
using Zelo.Services;

namespace Zelo;

public partial class MainWindow : Window
{
    static MainWindow? _current;
    readonly Dictionary<string, UserControl> _pages = new();

    /// <summary>Último resultado da verificação de saúde (usado no relatório).</summary>
    public static List<Finding>? LastFindings { get; set; }

    public MainWindow()
    {
        InitializeComponent();
        _current = this;
        SourceInitialized += (_, _) => { Chrome.DarkTitleBar(this); Hotkeys.Attach(this, OverlayWindow.Toggle, GameActions.ToggleRecording); };
        VersionText.Text = Ui.Version;
        System.Windows.Automation.AutomationProperties.SetName(VersionText, Loc.T($"Versão {Ui.Version}"));
        // Cor só no ícone; o resto fica neutro.
        AdminIcon.Text = Sys.IsAdmin ? "\uEA18" : "\uE730"; // escudo / escudo com aviso
        AdminIcon.Foreground = (Brush)FindResource(Sys.IsAdmin ? "Muted" : "Warn");
        AdminText.Text = Sys.IsAdmin ? "Administrador" : "Modo limitado";
        AdminHint.Text = Sys.IsAdmin ? "Acesso completo ao sistema" : "Abrir como administrador";
        System.Windows.Automation.AutomationProperties.SetName(AdminButton, $"{Loc.T(AdminText.Text)}. {Loc.T(AdminHint.Text)}");
        AdminButton.IsHitTestVisible = !Sys.IsAdmin;
        AdminButton.Focusable = !Sys.IsAdmin;
        Loaded += (_, _) =>
        {
            Anim.Double(this, OpacityProperty, 1, 200, 0);
            Logo.Play(80);
            Word.Play(250);
            Go("overview");
            GameProfiles.StartWatching();
            StartHistory();
            if (!Snapshot.On) Tray.Init(this);
            if (AppSettings.Current.AutoUpdateCheck && Updater.ManagedBy == null && (DateTime.Now - AppSettings.Current.LastUpdateCheck).TotalHours > 24 && !Snapshot.On)
                _ = AboutPage.CheckUpdates(null);
        };
        SizeChanged += (_, _) => MoveIndicator(false);
        // O menu rola em telas baixas: o marcador acompanha o item.
        Nav.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, _) =>
            Dispatcher.BeginInvoke(() => MoveIndicator(false), System.Windows.Threading.DispatcherPriority.Loaded)));
    }

    readonly System.Windows.Threading.DispatcherTimer _history = new() { Interval = TimeSpan.FromMinutes(1) };

    /// <summary>Histórico: uma leitura por minuto com o Zelo aberto, e avisos se algo passar do limite.</summary>
    void StartHistory()
    {
        if (Snapshot.On) return;
        _history.Tick += async (_, _) =>
        {
            if (!AppSettings.Current.KeepHistory) return;
            try
            {
                var s = await Watch.TakeAsync();
                Tray.Update(s.CpuTemp, s.GpuTemp);
                await Task.Run(() => Watch.Append(s));
                foreach (var (title, body) in await Task.Run(() => Watch.Check(s, includeDiskHealth: false)))
                    new NoticeWindow(title, body).Show();
            }
            catch (Exception e) { Log.Write("Histórico: " + e.Message); }
        };
        _history.Start();
    }

    /// <summary>Reabre o Zelo pedindo permissão de administrador (o Windows mostra o aviso do UAC).</summary>
    void Admin_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas" });
            Application.Current.Shutdown();
        }
        catch (System.ComponentModel.Win32Exception) { /* o usuário recusou no UAC */ }
    }

    /// <summary>Abre uma página pelo nome ("clean", "drivers"...).</summary>
    public static void Go(string tag)
    {
        if (_current == null) return;
        foreach (ListBoxItem i in _current.Nav.Items)
            if (i.Tag as string == tag) { _current.Nav.SelectedItem = i; return; }
    }

    /// <summary>Executa a ação de um item de saúde: página do Zelo, comando em console ou link do Windows.</summary>
    public static void RunAction(string target)
    {
        if (target.StartsWith("page:")) Go(target[5..]);
        else if (target.StartsWith("cmd:")) Sys.Console(target[4..]);
        else Sys.Open(target);
    }

    void Nav_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Nav.SelectedItem is not ListBoxItem { Tag: string tag }) return;
        Nav.ScrollIntoView(Nav.SelectedItem);
        if (!_pages.TryGetValue(tag, out var page))
        {
            page = tag switch
            {
                "overview" => new OverviewPage(),
                "health" => new HealthPage(),
                "sensors" => new SensorsPage(),
                "drivers" => new DriversPage(),
                "apps" => new AppsPage(),
                "clean" => new CleanPage(),
                "tweaks" => new TweaksPage(),
                "startup" => new StartupPage(),
                "bench" => new BenchPage(),
                "games" => new GamesPage(),
                "network" => new NetworkPage(),
                "fans" => new FansPage(),
                "crashes" => new CrashesPage(),
                "history" => new HistoryPage(),
                "security" => new SecurityPage(),
                "power" => new PowerPage(),
                "disk" => new DiskPage(),
                "tools" => new ToolsPage(),
                "feedback" => new FeedbackPage(),
                "suspects" => new SuspectsPage(),
                "changes" => new ChangesPage(),
                _ => new AboutPage(),
            };
            _pages[tag] = page;
        }
        Host.Content = page;
        Anim.EnterPage(page);
        MoveIndicator(true);
    }

    void MoveIndicator(bool animate)
    {
        if (Nav.SelectedItem is not ListBoxItem item) return;
        if (!item.IsLoaded) { Dispatcher.BeginInvoke(() => MoveIndicator(animate), System.Windows.Threading.DispatcherPriority.Loaded); return; }
        var p = item.TransformToVisual(IndicatorLayer).Transform(new Point(0, 0));
        // No fim da linha, em pixel inteiro, para não borrar.
        double y = Math.Round(p.Y + (item.ActualHeight - Indicator.Height) / 2);
        Canvas.SetLeft(Indicator, Math.Round(p.X + item.ActualWidth - 12 - 24));
        if (animate && Indicator.Opacity > 0) Anim.Double(IndicatorY, TranslateTransform.YProperty, y, 220);
        else { IndicatorY.BeginAnimation(TranslateTransform.YProperty, null); IndicatorY.Y = y; }
        Indicator.Opacity = 1;
    }
}
