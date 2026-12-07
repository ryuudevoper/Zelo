using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Zelo.Core;
using Zelo.Services;

namespace Zelo.Pages;

public partial class GamesPage : UserControl
{
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    bool _updatingList;

    public GamesPage()
    {
        InitializeComponent();
        _timer.Tick += (_, _) => Refresh();
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible) { _timer.Stop(); return; }
            if (!FrameMonitor.Shared.Start())
            {
                NeedAdmin.Visibility = Visibility.Visible;
                NeedAdminText.Text = FrameMonitor.Shared.Error + " Use o botão \"Modo limitado\" no canto de baixo do menu.";
            }
            Refresh();
            _timer.Start();
        };
        GameActions.Changed += msg => Dispatcher.Invoke(() => { Status.Text = msg; Refresh(); LoadSessions(); LoadProfiles(); });
        OverlayWindow.Changed += () => Dispatcher.Invoke(UpdateButtons);
        LoadSessions();
        LoadProfiles();
        ShowKeys();
        UpdateButtons();
    }

    // ---------- Perfis por jogo ----------

    void LoadProfiles()
    {
        ProfileGrid.ItemsSource = null;
        ProfileGrid.ItemsSource = GameProfiles.All;
        ProfileActive.Text = GameProfiles.ActiveGame is string g ? $"Perfil em uso agora: {g}." :
            GameProfiles.All.Count == 0 ? "Nenhum perfil ainda." : "Nenhum jogo com perfil aberto agora.";
    }

    void AddRunning_Click(object sender, RoutedEventArgs e)
    {
        var pid = GameLive.Target(FrameMonitor.Shared.Apps());
        if (pid is not int p) { Ui.Info("Nenhum jogo desenhando na tela agora. Abra o jogo (precisa do Zelo como administrador) ou use \"Escolher .exe\"."); return; }
        try { using var proc = System.Diagnostics.Process.GetProcessById(p); GameProfiles.Add(proc.ProcessName); }
        catch { Ui.Info("Esse jogo já fechou."); }
        LoadProfiles();
    }

    void AddExe_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Programas|*.exe", Title = "Escolha o .exe do jogo" };
        if (dlg.ShowDialog() != true) return;
        GameProfiles.Add(Path.GetFileNameWithoutExtension(dlg.FileName));
        LoadProfiles();
    }

    void RemoveProfile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: GameProfile p } && Ui.Confirm($"Remover o perfil de {p.Exe}?"))
        {
            GameProfiles.Remove(p);
            LoadProfiles();
        }
    }

    // ---------- Overlay e atalhos ----------

    void ShowKeys()
    {
        OverlayKey.Text = AppSettings.Current.OverlayHotkey is { Length: > 0 } o ? o : "Nenhum";
        RecordKey.Text = AppSettings.Current.RecordHotkey is { Length: > 0 } r ? r : "Nenhum";
        foreach (Button b in Corners.Children)
            b.Style = (Style)FindResource((string)b.Tag == AppSettings.Current.OverlayCorner.ToString() ? "Primary" : typeof(Button));
    }

    void Key_Focus(object sender, RoutedEventArgs e) => ((TextBox)sender).Text = "Aperte a combinação…";
    void Key_Blur(object sender, RoutedEventArgs e) => ShowKeys();

    void Key_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        e.Handled = true;
        var box = (TextBox)sender;
        var key = e.Key == System.Windows.Input.Key.System ? e.SystemKey : e.Key;
        if (key == System.Windows.Input.Key.Escape) { Keyboard.ClearFocus(); return; }
        string? combo = key is System.Windows.Input.Key.Delete or System.Windows.Input.Key.Back ? ""
            : Hotkeys.Format(System.Windows.Input.Keyboard.Modifiers, key);
        if (combo == null) return; // ainda segurando só Ctrl/Alt/Shift
        if ((string)box.Tag == "overlay") AppSettings.Current.OverlayHotkey = combo;
        else AppSettings.Current.RecordHotkey = combo;
        AppSettings.Current.Save();
        KeyError.Text = Hotkeys.Apply() ?? "";
        Keyboard.ClearFocus();
        ShowKeys();
        UpdateButtons();
    }

    void OverlaySwitch_Click(object sender, RoutedEventArgs e)
    {
        if ((OverlaySwitch.IsChecked == true) != OverlayWindow.IsOpen) OverlayWindow.Toggle();
        UpdateButtons();
    }

    void Corner_Click(object sender, RoutedEventArgs e)
    {
        AppSettings.Current.OverlayCorner = int.Parse((string)((Button)sender).Tag);
        AppSettings.Current.Save();
        OverlayWindow.Reposition();
        ShowKeys();
    }

    async void Test_Click(object sender, RoutedEventArgs e)
    {
        TestBtn.IsEnabled = false;
        var task = Task.Run(() => FpsTest.RunAsync());
        for (int i = 15; i > 0 && !task.IsCompleted; i--)
        {
            TestBtn.Content = $"Medindo… {i} s";
            await Task.Delay(1000);
        }
        var path = await task;
        TestBtn.IsEnabled = true;
        TestBtn.Content = "Testar medição (15 s)";
        Status.Text = "Relatório salvo em " + path;
        Sys.Open(path);
    }

    void LoadSessions() => Sessions.ItemsSource = GameSession.All().OrderByDescending(s => s.When).ToList();

    void UpdateButtons()
    {
        OverlayBtn.Content = OverlayWindow.IsOpen ? "Esconder overlay" : "Overlay";
        OverlaySwitch.IsChecked = OverlayWindow.IsOpen;
        OverlayBtn.ToolTip = "Atalho: " + GameActions.OverlayKeys;
        RecordBtn.Content = FrameMonitor.Shared.Recording ? "Parar gravação" : "Gravar partida";
        RecordBtn.ToolTip = "Atalho: " + GameActions.RecordKeys;
        KeysHint.Text = $"Atalhos: {Show(GameActions.OverlayKeys)} overlay · {Show(GameActions.RecordKeys)} gravar";
    }

    void Refresh()
    {
        UpdateButtons();
        var m = FrameMonitor.Shared;
        if (!m.Running)
        {
            foreach (var t in new[] { FpsNow, FpsAvg, Low1, Low01, FrameTime }) t.Text = "—";
            ShowHardware(); // GPU e CPU funcionam mesmo sem a medição de FPS
            return;
        }

        var apps = m.Apps();
        var pid = GameLive.Target(apps);
        _updatingList = true;
        Apps.ItemsSource = apps;
        Apps.SelectedItem = apps.FirstOrDefault(a => a.Pid == pid);
        _updatingList = false;

        var s = pid is int p ? m.Stats(p) : null;
        string F(double v) => double.IsFinite(v) ? $"{v:0}" : "—";
        FpsNow.Text = s == null ? "—" : F(s.Fps);
        FpsAvg.Text = s == null ? "—" : F(s.Avg);
        Low1.Text = s == null ? "—" : F(s.Low1);
        Low01.Text = s == null ? "—" : F(s.Low01);
        FrameTime.Text = s == null ? "—" : $"{s.FrameTimeMs:0.0} ms";
        AvgLabel.Text = m.Recording ? "MÉDIA GRAVAÇÃO" : "MÉDIA 10 S";
        MinMax.Text = s == null ? "" : $"mín. {F(s.Min)} · máx. {F(s.Max)} FPS";
        GraphTitle.Text = s == null ? "Tempo de quadro" : $"Tempo de quadro · {s.Name}";
        Graph.SetValues(pid is int q ? m.FrameTimes(q) : []);
        if (apps.Count == 0)
            Status.Text = "Nenhum programa desenhando quadros agora. Abra um jogo (em janela, sem bordas ou tela cheia).";

        ShowHardware();
    }

    void ShowHardware()
    {
        var hw = GameLive.Hardware();
        GpuLoad.Text = Pct(hw.GpuLoad);
        GpuMore.Text = (hw.GpuClock is float c ? $"{c:0} MHz" : "") + (hw.VramMb is float v ? $" · {v / 1024:0.0} GB de VRAM" : "");
        GpuTemp.Text = Temp(hw.GpuTemp);
        GpuPower.Text = hw.GpuPower is float w ? $"{w:0} W" : "";
        CpuLoad.Text = Pct(hw.CpuLoad);
        CpuTemp.Text = Temp(hw.CpuTemp);
        CpuTempNote.Text = hw.CpuTemp == null && !SensorHub.PawnIoInstalled ? "precisa do PawnIO (página Sensores)" : "";
    }

    static string Show(string k) => k.Length > 0 ? k : "nenhum";

    static string Pct(float? v) => v is float f ? $"{f:0}%" : "—";
    static string Temp(float? v) => v is float f ? $"{f:0} °C" : "—";

    void Apps_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updatingList || Apps.SelectedItem is not PresentingApp a) return;
        GameLive.ChosenPid = a.Pid;
        GameLive.Auto = false;
        AutoPick.IsChecked = false;
        Refresh();
    }

    void AutoPick_Click(object sender, RoutedEventArgs e)
    {
        GameLive.Auto = AutoPick.IsChecked == true;
        Refresh();
    }

    void Overlay_Click(object sender, RoutedEventArgs e) { OverlayWindow.Toggle(); UpdateButtons(); }
    void Record_Click(object sender, RoutedEventArgs e) => GameActions.ToggleRecording();

    void OpenCsv_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(GameActions.CsvFolder);
        Sys.Open(GameActions.CsvFolder);
    }
}
