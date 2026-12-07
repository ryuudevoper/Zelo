using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Zelo.Core;
using Zelo.Services;

namespace Zelo.Pages;

public partial class ChangesPage : UserControl
{
    List<ChangeItem> _items = [];

    public ChangesPage()
    {
        InitializeComponent();
        IsVisibleChanged += async (_, _) => { if (IsVisible) await Load(); };
    }

    async Task Load()
    {
        try
        {
            using (Ui.Busy(Actions, Bar, Status, "Lendo as mudanças…"))
                _items = await Changes.ListAsync();
            var view = new ListCollectionView(_items);
            view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(ChangeItem.Area)));
            List.ItemsSource = view;
            int undoable = _items.Count(i => i.CanUndo);
            Empty.Visibility = _items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            List.Visibility = _items.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            Status.Text = undoable == 0 ? "Nada para desfazer." : $"{undoable} mudança(s) que podem ser desfeitas." +
                          (Sys.IsAdmin ? "" : " Desfazer ajustes do sistema precisa do Zelo como administrador.");
        }
        catch (Exception ex) { Ui.Error("Não foi possível ler as mudanças.", ex); }
    }

    async void Refresh_Click(object sender, RoutedEventArgs e) => await Load();

    async void UndoSel_Click(object sender, RoutedEventArgs e)
    {
        var sel = _items.Where(i => i.Selected && i.CanUndo).ToList();
        if (sel.Count == 0) { Ui.Info("Marque as mudanças que quer desfazer."); return; }
        await Undo(sel);
    }

    async void UndoAll_Click(object sender, RoutedEventArgs e)
    {
        var all = _items.Where(i => i.CanUndo).ToList();
        if (all.Count == 0) { Ui.Info("Não há mudanças para desfazer."); return; }
        if (!Ui.Confirm($"Desfazer as {all.Count} mudanças do Zelo e voltar tudo ao que era antes?\n\nLimpezas não voltam: o que era pessoal está na Lixeira.")) return;
        await Undo(all);
    }

    async Task Undo(List<ChangeItem> items)
    {
        var errors = new List<string>();
        using (Ui.Busy(Actions, Bar, Status, "Desfazendo…"))
            foreach (var i in items)
            {
                try { if (await i.Undo!() is string err) errors.Add($"{i.Title}: {err}"); }
                catch (Exception ex) { errors.Add($"{i.Title}: {ex.Message}"); }
            }
        await Load();
        Status.Text = errors.Count == 0 ? $"{items.Count} mudança(s) desfeita(s). Algumas só valem depois de reiniciar." : $"{items.Count - errors.Count} desfeita(s), {errors.Count} com erro.";
        if (errors.Count > 0) Ui.Info(string.Join("\n", errors));
    }

    void Open_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string t }) return;
        if (t.StartsWith("shell:")) System.Diagnostics.Process.Start("explorer.exe", t);
        else Sys.Open(t);
    }

    void Log_Click(object sender, RoutedEventArgs e) => Sys.Open(Log.FilePath);
}
