using System.Windows;
using System.Windows.Controls;
using Zelo.Core;
using Zelo.Services;

namespace Zelo.Pages;

public partial class StartupPage : UserControl
{
    bool _loaded;

    public StartupPage()
    {
        InitializeComponent();
        Loaded += async (_, _) => { if (!_loaded) { _loaded = true; await Load(); } };
    }

    async Task Load()
    {
        using (Ui.Busy(Actions, Bar, Status, "Lendo…"))
        {
            var list = await Task.Run(Startup.List);
            ItemsGrid.ItemsSource = list;
            Status.Text = $"{list.Count(i => i.Enabled)} ativado(s) de {list.Count}. Selecione vários com Ctrl ou Shift.";
        }
    }

    List<StartupItem> Selected() => ItemsGrid.SelectedItems.Cast<StartupItem>().ToList();

    async void Refresh_Click(object sender, RoutedEventArgs e) => await Load();

    void Toggle(bool enable)
    {
        var sel = Selected();
        if (sel.Count == 0) { Ui.Info("Selecione pelo menos um item."); return; }
        try
        {
            foreach (var i in sel) Startup.SetEnabled(i, enable);
            Status.Text = $"{sel.Count} item(ns) {(enable ? "ativado(s)" : "desativado(s)")}. Vale a partir do próximo login.";
        }
        catch (Exception ex) { Ui.Error("Não foi possível mudar.", ex); }
    }

    void Disable_Click(object sender, RoutedEventArgs e) => Toggle(false);
    void Enable_Click(object sender, RoutedEventArgs e) => Toggle(true);

    void Reveal_Click(object sender, RoutedEventArgs e)
    {
        if (ItemsGrid.SelectedItem is StartupItem i && i.Target.Length > 0) Sys.Reveal(i.Target);
    }

    async void Remove_Click(object sender, RoutedEventArgs e)
    {
        var sel = Selected();
        if (sel.Count == 0) { Ui.Info("Selecione o item."); return; }
        var ok = sel.Where(s => s.Missing).ToList();
        if (ok.Count < sel.Count &&
            !Ui.Confirm("Algum item selecionado ainda tem o programa no PC. Para esses, o melhor é \"Desativar\".\n\nRemover a entrada mesmo assim?")) return;
        try
        {
            foreach (var i in sel) Startup.Remove(i);
            await Load();
        }
        catch (Exception ex) { Ui.Error("Não foi possível remover.", ex); }
    }
}
