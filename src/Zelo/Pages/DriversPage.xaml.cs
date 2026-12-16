using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Microsoft.Win32;
using Zelo.Core;
using Zelo.Services;

namespace Zelo.Pages;

public partial class DriversPage : UserControl
{
    List<WuUpdate> _updates = [];
    string _vendorUrl = "ms-settings:windowsupdate-optionalupdates";
    bool _loaded;

    public DriversPage()
    {
        InitializeComponent();
        Loaded += async (_, _) => { if (!_loaded) { _loaded = true; await Load(); } };
    }

    async Task Load()
    {
        using (Ui.Busy(Tabs, Bar, Status, "Lendo drivers…"))
        {
            var (gpus, drivers, problems) = await Task.Run(() => (HardwareInfo.Gpus(), Drivers.Installed(), Drivers.Problems()));
            GpuText.Text = gpus.Count == 0 ? "Nenhuma placa encontrada." :
                string.Join("\n", gpus.Select(g => $"{g.Name} · driver {g.DriverVersion} de {Fmt.Date(g.DriverDate)} ({Fmt.Ago(g.DriverDate)})"));
            var main = gpus.FirstOrDefault(g => g.Vendor != "Intel") ?? gpus.FirstOrDefault();
            if (main != null)
            {
                var (name, url) = Drivers.VendorPage(main.Vendor);
                VendorBtn.Content = name;
                _vendorUrl = url;
            }

            DriverGrid.ItemsSource = drivers;
            var view = CollectionViewSource.GetDefaultView(drivers);
            view.Filter = o =>
            {
                var d = (DriverRow)o;
                if (HideMs.IsChecked == true && d.IsMicrosoft) return false;
                var f = Filter.Text.Trim();
                return f.Length == 0 || d.Device.Contains(f, StringComparison.OrdinalIgnoreCase) ||
                       d.Provider.Contains(f, StringComparison.OrdinalIgnoreCase) || d.Class.Contains(f, StringComparison.OrdinalIgnoreCase);
            };
            ProblemGrid.ItemsSource = problems;
            ((TabItem)Tabs.Items[1]).Header = problems.Count > 0 ? $"Com problema ({problems.Count})" : "Com problema (0)";
            Status.Text = $"{drivers.Count} drivers · {problems.Count} dispositivo(s) com problema.";
        }
    }

    void Filter_Changed(object sender, RoutedEventArgs e) =>
        CollectionViewSource.GetDefaultView(DriverGrid.ItemsSource)?.Refresh();

    void Vendor_Click(object sender, RoutedEventArgs e) => Sys.Open(_vendorUrl);
    void DevMgmt_Click(object sender, RoutedEventArgs e) => Sys.Open("devmgmt.msc");

    async void Search_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            using (Ui.Busy(WuActions, Bar, Status, "Consultando o Windows Update (pode levar um ou dois minutos)…"))
                _updates = await Drivers.SearchUpdates();
            WuGrid.ItemsSource = _updates;
            Status.Text = _updates.Count == 0
                ? "O Windows Update não tem driver novo para este PC. Para placa de vídeo, o site do fabricante costuma ter versão mais nova."
                : $"{_updates.Count} atualização(ões) de driver disponível(is). Marque as que quer instalar.";
        }
        catch (Exception ex) { Ui.Error("Não foi possível consultar o Windows Update.", ex); }
    }

    async void Install_Click(object sender, RoutedEventArgs e)
    {
        var chosen = _updates.Where(u => u.Selected).ToList();
        if (chosen.Count == 0) { Ui.Info("Marque pelo menos uma atualização na primeira coluna."); return; }
        if (!Ui.Confirm($"Instalar {chosen.Count} driver(s) pelo Windows Update?\n\nSe algo der errado, dá para voltar no Gerenciador de Dispositivos > Propriedades > Driver > Reverter driver.")) return;
        try
        {
            if (DriverRestore.IsOn)
            {
                var err = await RestorePoint.EnsureAsync("Zelo: antes de instalar drivers");
                if (err != null && !Ui.Confirm(err + "\n\nContinuar mesmo assim?")) return;
            }
            (bool reboot, string summary) r;
            using (Ui.Busy(WuActions, Bar, Status, "Instalando…"))
                r = await Drivers.InstallUpdates(chosen, new Progress<string>(s => Status.Text = s));
            Status.Text = r.summary + (r.reboot ? " Reinicie o PC para terminar." : "");
            Ui.Info(Status.Text);
        }
        catch (Exception ex) { Ui.Error("A instalação falhou.", ex); }
    }

    async void Backup_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Escolha onde guardar a cópia dos drivers" };
        if (dlg.ShowDialog() != true) return;
        var folder = Path.Combine(dlg.FolderName, $"drivers-{Environment.MachineName}-{DateTime.Now:yyyy-MM-dd}");
        Directory.CreateDirectory(folder);
        using (Ui.Busy(Tabs, Bar, Status, "Copiando drivers…"))
        {
            var (code, _) = await Drivers.Backup(folder);
            Status.Text = code == 0
                ? $"Drivers copiados para {folder}. Para reinstalar um deles: Gerenciador de Dispositivos > Atualizar driver > Procurar no computador."
                : $"O pnputil terminou com código {code}.";
        }
        if (Directory.Exists(folder)) Sys.Open(folder);
    }
}
