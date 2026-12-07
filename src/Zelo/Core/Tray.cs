using System.Windows;
using Forms = System.Windows.Forms;

namespace Zelo.Core;

/// <summary>
/// Ícone do Zelo ao lado do relógio. Mostra as temperaturas ao passar o mouse e dá acesso rápido
/// ao overlay de FPS e ao histórico. Com "Fechar para a bandeja", fechar a janela só a esconde
/// e o histórico e os avisos continuam.
/// </summary>
public static class Tray
{
    static Forms.NotifyIcon? _icon;
    static bool _hintShown;
    public static bool Exiting { get; private set; }

    public static void Init(Window main)
    {
        if (_icon != null || !AppSettings.Current.TrayIcon) return;
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add(Loc.T("Abrir o Zelo"), null, (_, _) => Show(main));
        menu.Items.Add(Loc.T("Overlay de FPS"), null, (_, _) => main.Dispatcher.Invoke(OverlayWindow.Toggle));
        menu.Items.Add(Loc.T("Histórico de temperaturas"), null, (_, _) => { Show(main); main.Dispatcher.Invoke(() => MainWindow.Go("history")); });
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(Loc.T("Sair"), null, (_, _) => main.Dispatcher.Invoke(Exit));
        _icon = new Forms.NotifyIcon
        {
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!),
            Text = "Zelo",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) Show(main); };
        main.Closing += (_, e) =>
        {
            if (Exiting || !AppSettings.Current.CloseToTray) return;
            e.Cancel = true;
            main.Hide();
            if (!_hintShown)
            {
                _hintShown = true;
                _icon.ShowBalloonTip(4000, Loc.T("O Zelo continua aberto"), Loc.T("O histórico e os avisos seguem funcionando. Para fechar de vez, use Sair no ícone ao lado do relógio."), Forms.ToolTipIcon.None);
            }
        };
    }

    static void Show(Window w) => w.Dispatcher.Invoke(() =>
    {
        w.Show();
        if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal;
        w.Activate();
    });

    /// <summary>Atualiza o texto ao passar o mouse (limite do Windows: 127 caracteres).</summary>
    public static void Update(float? cpu, float? gpu)
    {
        if (_icon == null) return;
        var parts = new List<string> { "Zelo" };
        if (cpu is float c) parts.Add($"CPU {c:0} °C");
        if (gpu is float g) parts.Add(Loc.T("vídeo") + $" {g:0} °C");
        _icon.Text = string.Join(" · ", parts);
    }

    public static void Remove()
    {
        if (_icon == null) return;
        _icon.Visible = false;
        _icon.Dispose();
        _icon = null;
    }

    public static void Exit()
    {
        Exiting = true;
        Remove();
        Application.Current.Shutdown();
    }
}
