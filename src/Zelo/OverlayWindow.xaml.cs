using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Zelo.Services;

namespace Zelo;

/// <summary>
/// Overlay de FPS por cima dos jogos. É uma janela comum, sempre no topo e que deixa os cliques passarem;
/// não injeta nada no jogo. Aparece em jogos em janela ou tela cheia sem bordas; em "tela cheia exclusiva" o
/// Windows não deixa outra janela ficar por cima.
/// </summary>
public partial class OverlayWindow : Window
{
    static OverlayWindow? _instance;
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(500) };

    public static bool IsOpen => _instance != null;
    public static OverlayWindow? Current => _instance;
    /// <summary>Avisa a página quando o overlay liga ou desliga (pelo botão ou pelo atalho).</summary>
    public static event Action? Changed;

    public static void Toggle()
    {
        if (_instance != null) { _instance.Close(); return; }
        // Sem administrador o overlay ainda mostra GPU e CPU; o FPS fica "—".
        FrameMonitor.Shared.Start();
        _instance = new OverlayWindow();
        _instance.Show();
        Changed?.Invoke();
    }

    /// <summary>Reposiciona no canto escolhido nas configurações.</summary>
    public static void Reposition() => _instance?.Place();

    void Place()
    {
        var area = SystemParameters.WorkArea;
        UpdateLayout();
        double w = ActualWidth > 0 ? ActualWidth : 220, h = ActualHeight > 0 ? ActualHeight : 150;
        int corner = Core.AppSettings.Current.OverlayCorner;
        Left = corner is 1 or 3 ? area.Right - w - 16 : area.Left + 16;
        Top = corner is 2 or 3 ? area.Bottom - h - 16 : area.Top + 16;
        if (Core.Snapshot.On) { Left = -20000; Top = -20000; } // modo de capturas: fora da tela
    }

    public OverlayWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => ClickThrough();
        _timer.Tick += (_, _) => { Refresh(); KeepOnTop(); };
        Loaded += (_, _) => { Refresh(); Place(); _timer.Start(); };
        SizeChanged += (_, _) => Place();
        Closed += (_, _) => { _timer.Stop(); _instance = null; Changed?.Invoke(); };
    }

    void Refresh()
    {
        var apps = FrameMonitor.Shared.Apps();
        var pid = GameLive.Target(apps);
        var s = pid is int p ? FrameMonitor.Shared.Stats(p) : null;
        AppName.Text = !FrameMonitor.Shared.Running ? "FPS precisa de administrador" : s?.Name ?? "Nenhum jogo desenhando";
        Fps.Text = s == null ? "—" : $"{s.Fps:0}";
        Ft.Text = s == null ? "—" : $"{s.FrameTimeMs:0.0} ms";
        Avg.Text = s == null ? "—" : $"{s.Avg:0} · {s.Low1:0}";
        var hw = GameLive.Hardware();
        Gpu.Text = $"{Pct(hw.GpuLoad)} · {Temp(hw.GpuTemp)}";
        Cpu.Text = $"{Pct(hw.CpuLoad)} · {Temp(hw.CpuTemp)}";
        Rec.Visibility = FrameMonitor.Shared.Recording ? Visibility.Visible : Visibility.Collapsed;
    }

    static string Pct(float? v) => v is float f ? $"{f:0}%" : "—";
    static string Temp(float? v) => v is float f ? $"{f:0} °C" : "—";

    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);

    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);

    /// <summary>Alguns jogos e apps também pedem "sempre no topo"; reafirma para o overlay continuar visível.</summary>
    void KeepOnTop()
    {
        var h = new WindowInteropHelper(this).Handle;
        const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40;
        SetWindowPos(h, new IntPtr(-1) /* HWND_TOPMOST */, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
    }

    void ClickThrough()
    {
        var h = new WindowInteropHelper(this).Handle;
        const int GWL_EXSTYLE = -20, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
        SetWindowLong(h, GWL_EXSTYLE, GetWindowLong(h, GWL_EXSTYLE) | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
    }
}
