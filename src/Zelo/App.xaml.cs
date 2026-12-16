using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using Zelo.Core;
using Zelo.Services;

namespace Zelo;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // Idioma: o das Configurações (padrão: o do Windows). Em inglês ou espanhol, Loc troca os textos na tela.
        Loc.Init(AppSettings.Current.Language);
        var culture = Loc.Culture;
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        Thread.CurrentThread.CurrentCulture = culture;
        Thread.CurrentThread.CurrentUICulture = culture;
        FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement),
            new FrameworkPropertyMetadata(System.Windows.Markup.XmlLanguage.GetLanguage(culture.IetfLanguageTag)));
        Loc.Install();

        DispatcherUnhandledException += OnUiError;
        TaskScheduler.UnobservedTaskException += (_, a) => { Log.Write("Erro em tarefa: " + a.Exception); a.SetObserved(); };

        // O executável não exige administrador no manifesto (launchers como o Nyxz Hub não conseguem
        // abrir programas assim: erro 740). Em vez disso, ele mesmo pede pelo aviso do UAC aqui.
        // Se a pessoa recusar, segue no modo limitado.
        // Linha de comando e vigia não abrem janela nem pedem UAC (o vigia já roda como administrador pela tarefa).
        if (Cli.Wants(e.Args)) { _ = RunCli(e.Args); return; }

        if (!Sys.IsAdmin && ShouldElevate(e.Args))
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!)
                {
                    UseShellExecute = true,
                    Verb = "runas",
                    Arguments = string.Join(" ", e.Args.Select(a => a.Contains(' ') ? $"\"{a}\"" : a)),
                    WorkingDirectory = AppContext.BaseDirectory,
                });
                Shutdown();
                return;
            }
            catch (System.ComponentModel.Win32Exception)
            {
                Log.Write("Administrador recusado no UAC: abrindo no modo limitado");
            }
        }

        Log.Write($"Zelo {Ui.Version} iniciado (admin: {Sys.IsAdmin})");
        base.OnStartup(e);
        if (e.Args.Contains(FpsTest.Arg)) _ = RunFpsTest();
        else if (e.Args.Contains(Maintenance.Arg)) _ = RunMaintenance();
        else if (e.Args.Contains(Watch.Arg)) _ = RunWatch();
        else _ = Start();
    }

    /// <summary>Pede administrador, a não ser em testes ("--sem-admin", modo de capturas ou compilação SemAdmin).</summary>
    static bool ShouldElevate(string[] args)
    {
#if SEM_ADMIN
        return false;
#else
        return !args.Contains("--sem-admin") && !args.Contains(Watch.Arg) && !Snapshot.On;
#endif
    }

    async Task RunCli(string[] args)
    {
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        int code = await Cli.RunAsync(args);
        SensorHub.Close();
        Shutdown(code);
    }

    /// <summary>"Zelo.exe --vigia" (tarefa a cada 15 min): grava uma leitura e avisa se algo passou do limite.</summary>
    async Task RunWatch()
    {
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        try
        {
            var s = await Watch.TakeAsync();
            Watch.Append(s);
            var alerts = await Task.Run(() => Watch.Check(s, includeDiskHealth: true));
            if (alerts.Count > 0)
            {
                int open = alerts.Count;
                double offset = 0;
                foreach (var (title, body) in alerts)
                {
                    var w = new NoticeWindow(title, body);
                    double shift = offset;
                    w.Loaded += (_, _) => w.Top -= shift;
                    w.Closed += (_, _) => { if (--open == 0) Shutdown(); };
                    w.Show();
                    offset += 130;
                }
                return;
            }
        }
        catch (Exception e) { Log.Write("Vigia: " + e.Message); }
        Shutdown();
    }

    /// <summary>"Zelo.exe --manutencao" (chamado pelo Agendador de Tarefas): limpa, verifica e avisa.</summary>
    async Task RunMaintenance()
    {
        var run = await Maintenance.RunAsync();
        string body = $"{Fmt.Bytes(run.Freed)} liberados." +
                      (run.Critical > 0 ? $" {run.Critical} problema(s) crítico(s) na saúde: abra o Zelo para ver." :
                       run.Warnings > 0 ? $" {run.Warnings} ponto(s) de atenção na saúde." : " Saúde sem problemas.");
        var w = new NoticeWindow("Manutenção semanal feita", body);
        w.Closed += (_, _) => Shutdown();
        w.Show();
    }

    /// <summary>"Zelo.exe --teste-fps": mede 15 s sem abrir a janela principal e abre o relatório.</summary>
    async Task RunFpsTest()
    {
        var path = await FpsTest.RunAsync();
        Sys.Open(path);
        FanControl.ReleaseAll(); // ventoinhas de volta ao automático
        FrameMonitor.Shared.Stop();
        Shutdown();
    }

    async Task Start()
    {
        var splash = new SplashWindow();
        if (Snapshot.On) OffScreen(splash);
        splash.Show();
        Snapshot.Schedule(splash, "abertura", 300, 700, 1100, 1300, 1700, 2100, 2600, 3300);
        HardwareInfo.Preload = Task.Run(() => (HardwareInfo.Collect(), HardwareInfo.GetSummary()));
        await splash.RunAsync(HardwareInfo.Preload);

        var main = new MainWindow();
        MainWindow = main;
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        if (Snapshot.On) OffScreen(main);
        main.Show();
        splash.Close();
        if (Snapshot.On) await CapturePages(main);
    }

    static void OffScreen(Window w)
    {
        w.WindowStartupLocation = WindowStartupLocation.Manual;
        w.Left = -20000; w.Top = -20000;
        w.ShowActivated = false;
        w.ShowInTaskbar = false;
    }

    static T? Find<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var c = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            if (c is T t && (c is not UIElement u || u.IsVisible)) return t;
            if (Find<T>(c) is { } r) return r;
        }
        return null;
    }

    /// <summary>Modo de capturas: passa por todas as páginas, salva cada uma e fecha o app.</summary>
    async Task CapturePages(MainWindow main)
    {
        foreach (var page in new[] { "overview", "health", "crashes", "sensors", "history", "games", "network", "security", "suspects", "power", "fans", "drivers", "apps", "clean", "disk", "tools", "tweaks", "startup", "bench", "changes", "feedback", "settings" })
        {
            Zelo.MainWindow.Go(page);
            await Task.Delay(page is "overview" or "crashes" or "sensors" or "tweaks" or "startup" or "drivers" or "security" or "power" ? 5000 : 1500);
            Snapshot.Save(main, "pagina_" + page);
            // páginas com abas: uma captura de cada aba
            if (Find<System.Windows.Controls.TabControl>(main) is { } tabs)
            {
                for (int i = 1; i < tabs.Items.Count; i++)
                {
                    tabs.SelectedIndex = i;
                    await Task.Delay(800);
                    Snapshot.Save(main, $"pagina_{page}_aba{i + 1}");
                }
                tabs.SelectedIndex = 0;
            }
            if (page == "games")
            {
                OverlayWindow.Toggle();
                await Task.Delay(2500);
                if (OverlayWindow.Current is { } o) Snapshot.Save(o, "overlay");
                OverlayWindow.Toggle();
            }
        }
        // check-up guiado: só a análise, sem aplicar nada
        Zelo.MainWindow.Go("overview");
        await Task.Delay(1500);
        if (Find<Zelo.Pages.OverviewPage>(main) is { } ov) Snapshot.Save(await ov.SnapshotCheckup(), "checkup");
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        FanControl.ReleaseAll(); // ventoinhas de volta ao automático
        FrameMonitor.Shared.Stop();
        SensorHub.Close();
        Tray.Remove();
        base.OnExit(e);
    }

    static void OnUiError(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Write("Erro não tratado: " + e.Exception);
        e.Handled = true;
        if (Snapshot.On) return; // capturas de teste rodam fora da tela: só registra, sem janela de erro
        MessageBox.Show(Loc.T("Algo deu errado:") + "\n\n" + e.Exception.Message + "\n\n" + Loc.T("Os detalhes ficaram no arquivo de registro (página Configurações)."),
            "Zelo", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
