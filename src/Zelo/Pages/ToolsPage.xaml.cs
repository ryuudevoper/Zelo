using System.Windows;
using System.Windows.Controls;
using Zelo.Core;
using Zelo.Services;

namespace Zelo.Pages;

public partial class ToolsPage : UserControl
{
    CancellationTokenSource? _cts;

    public ToolsPage() => InitializeComponent();

    /// <summary>Roda uma tarefa longa com barra de progresso e a última linha da ferramenta no status.</summary>
    async Task<T?> Long<T>(string start, Func<IProgress<(double?, string)>, CancellationToken, Task<T>> work)
    {
        if (!Sys.IsAdmin) { Ui.Info("Precisa do Zelo aberto como administrador."); return default; }
        _cts = new CancellationTokenSource();
        Actions.IsEnabled = false;
        StopBtn.Visibility = Visibility.Visible;
        StopBtn.IsEnabled = true;
        Bar.Visibility = Visibility.Visible;
        Bar.IsIndeterminate = true;
        Status.Text = start;
        var progress = new Progress<(double? Pct, string Line)>(p =>
        {
            if (p.Pct is double v) { Bar.IsIndeterminate = false; Bar.Value = v; }
            Status.Text = p.Line.Length > 140 ? p.Line[..140] + "…" : p.Line;
        });
        try { return await work(progress, _cts.Token); }
        catch (OperationCanceledException) { Status.Text = "Interrompido."; return default; }
        finally
        {
            Actions.IsEnabled = true;
            StopBtn.Visibility = Visibility.Collapsed;
            Bar.Visibility = Visibility.Collapsed;
        }
    }

    void Stop_Click(object sender, RoutedEventArgs e) => _cts?.Cancel();

    async void Dism_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (await Long("Rodando o DISM…", Repair.Dism) is string r) { RepairResult.Text = r; Status.Text = $"DISM terminou às {DateTime.Now:HH:mm}."; }
        }
        catch (Exception ex) { Ui.Error("O DISM falhou.", ex); }
    }

    async void Sfc_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (await Long("Rodando o SFC…", Repair.Sfc) is string r) { RepairResult.Text = r; Status.Text = $"SFC terminou às {DateTime.Now:HH:mm}."; }
        }
        catch (Exception ex) { Ui.Error("O SFC falhou.", ex); }
    }

    async void Backup_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Onde guardar a cópia dos drivers (uma subpasta com a data será criada)" };
        if (dlg.ShowDialog() != true) return;
        var folder = Path.Combine(dlg.FolderName, $"Drivers {DateTime.Now:yyyy-MM-dd HH-mm}");
        try
        {
            var r = await Long("Copiando drivers…", (p, ct) => Repair.BackupDrivers(folder, p, ct));
            if (r == default) return;
            DriverResult.Text = r.Message;
            Status.Text = "";
            if (r.Ok) Sys.Open(folder);
        }
        catch (Exception ex) { Ui.Error("A cópia dos drivers falhou.", ex); }
    }

    async void Restore_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Escolha a pasta da cópia de drivers" };
        if (dlg.ShowDialog() != true) return;
        if (Directory.GetFiles(dlg.FolderName, "*.inf", SearchOption.AllDirectories).Length == 0)
        {
            Ui.Info("Essa pasta não tem drivers (arquivos .inf).");
            return;
        }
        if (!Ui.Confirm("Instalar todos os drivers dessa pasta? Só faça isso com uma cópia feita neste mesmo PC.")) return;
        try
        {
            var r = await Long("Instalando drivers…", (p, ct) => Repair.RestoreDrivers(dlg.FolderName, p, ct));
            if (r == default) return;
            DriverResult.Text = r.Message;
            Status.Text = "";
        }
        catch (Exception ex) { Ui.Error("A restauração dos drivers falhou.", ex); }
    }

    void Screen_Click(object sender, RoutedEventArgs e) => Testers.Screen();
    void Keyboard_Click(object sender, RoutedEventArgs e) => Testers.Keyboard();
    void Mouse_Click(object sender, RoutedEventArgs e) => Testers.Mouse();
    void Mic_Click(object sender, RoutedEventArgs e) => Testers.Microphone();

    void Tone_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string t }) Testers.Tone(int.Parse(t));
    }
}
