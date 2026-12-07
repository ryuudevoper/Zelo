using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using Zelo.Core;
using Zelo.Services;

namespace Zelo.Pages;

public partial class AppsPage : UserControl
{
    List<PackageRow> _upgrades = [], _found = [];
    List<ProgramEntry> _installed = [];

    public AppsPage() => InitializeComponent();

    bool CheckWinget()
    {
        if (Winget.Available()) return true;
        Ui.Info("O winget não foi encontrado. Instale o \"Instalador de Aplicativo\" pela Microsoft Store e tente de novo.");
        Sys.Open("ms-windows-store://pdp/?productid=9NBLGGH4NNS1");
        return false;
    }

    async void FindUpgrades_Click(object sender, RoutedEventArgs e)
    {
        if (!CheckWinget()) return;
        try
        {
            using (Ui.Busy(UpActions, Bar, Status, "Perguntando ao winget o que tem versão nova…"))
                _upgrades = await Winget.Upgrades();
            UpGrid.ItemsSource = _upgrades;
            Status.Text = _upgrades.Count == 0 ? "Tudo atualizado (entre os programas que o winget conhece)." : $"{_upgrades.Count} programa(s) com versão nova.";
        }
        catch (Exception ex) { Ui.Error("Falha ao consultar o winget.", ex); }
    }

    void MarkAll_Click(object sender, RoutedEventArgs e) => _upgrades.ForEach(u => u.Selected = true);

    async void Upgrade_Click(object sender, RoutedEventArgs e)
    {
        var chosen = _upgrades.Where(u => u.Selected).ToList();
        if (chosen.Count == 0) { Ui.Info("Marque pelo menos um programa."); return; }
        if (!Ui.Confirm($"Atualizar {chosen.Count} programa(s)? Feche-os antes, se estiverem abertos.")) return;
        int ok = 0;
        var failed = new List<string>();
        using (Ui.Busy(UpActions, Bar, Status, "Atualizando…"))
        {
            foreach (var p in chosen)
            {
                Status.Text = $"Atualizando {p.Name} ({ok + failed.Count + 1} de {chosen.Count})…";
                var (success, _) = await Winget.Upgrade(p.Id);
                if (success) ok++; else failed.Add(p.Name);
            }
        }
        Status.Text = $"{ok} atualizado(s)." + (failed.Count > 0 ? $" Falharam: {string.Join(", ", failed)} (podem estar abertos ou pedir instalação manual)." : "");
    }

    void Query_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) Search_Click(sender, e);
    }

    async void Search_Click(object sender, RoutedEventArgs e)
    {
        if (Query.Text.Trim().Length < 2 || !CheckWinget()) return;
        try
        {
            using (Ui.Busy(InActions, Bar, Status, "Buscando…"))
                _found = await Winget.Search(Query.Text.Trim());
            SearchGrid.ItemsSource = _found;
            Status.Text = $"{_found.Count} resultado(s). Confira o ID: ele mostra quem publica o programa (ex.: Mozilla.Firefox).";
        }
        catch (Exception ex) { Ui.Error("Falha na busca.", ex); }
    }

    async void Install_Click(object sender, RoutedEventArgs e)
    {
        var chosen = _found.Where(u => u.Selected).ToList();
        if (chosen.Count == 0) { Ui.Info("Marque pelo menos um programa."); return; }
        if (!Ui.Confirm("Instalar:\n" + string.Join("\n", chosen.Select(c => $"• {c.Name} ({c.Id})")) +
                        "\n\nAo instalar você aceita a licença de cada programa.")) return;
        int ok = 0;
        using (Ui.Busy(InActions, Bar, Status, "Instalando…"))
            foreach (var p in chosen)
            {
                Status.Text = $"Instalando {p.Name}…";
                if ((await Winget.Install(p.Id)).Ok) ok++;
            }
        Status.Text = $"{ok} de {chosen.Count} instalado(s).";
    }

    async void LoadInstalled_Click(object sender, RoutedEventArgs e)
    {
        using (Ui.Busy(InstActions, Bar, Status, "Lendo programas instalados e histórico de uso…"))
        {
            _installed = await Task.Run(() =>
            {
                var list = Programs.Installed();
                Programs.FillUsage(list, CancellationToken.None);
                return list;
            });
            InstGrid.ItemsSource = _installed;
            CollectionViewSource.GetDefaultView(_installed).Filter = o =>
                UnusedOnly.IsChecked != true || ((ProgramEntry)o).DaysUnused >= (int.TryParse(UnusedDays.Text, out var d) ? d : 90);
        }
        Status.Text = $"{_installed.Count} programas instalados.";
    }

    void UnusedFilter_Changed(object sender, RoutedEventArgs e)
    {
        if (_installed.Count > 0) CollectionViewSource.GetDefaultView(_installed).Refresh();
    }

    void Uninstall_Click(object sender, RoutedEventArgs e)
    {
        if (InstGrid.SelectedItem is not ProgramEntry p) { Ui.Info("Selecione um programa na lista."); return; }
        if (!Ui.Confirm($"Abrir o desinstalador de \"{p.Name}\"?\n\nDepois, use Limpeza > Sobras de programas para achar o que ele deixar para trás.")) return;
        try { Programs.Uninstall(p); }
        catch (Exception ex) { Ui.Error("Não foi possível abrir o desinstalador.", ex); }
    }

    void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        if (InstGrid.SelectedItem is ProgramEntry p && p.Folder.Length > 0) Sys.Open(p.Folder);
        else Ui.Info("Esse programa não informa a pasta de instalação.");
    }
}
