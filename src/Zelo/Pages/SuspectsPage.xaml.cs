using System.Windows;
using System.Windows.Controls;
using Zelo.Core;
using Zelo.Services;

namespace Zelo.Pages;

public partial class SuspectsPage : UserControl
{
    List<Suspect> _all = [];
    const string AllKinds = "Todos os tipos";

    public SuspectsPage() => InitializeComponent();

    async void Scan_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            using (Ui.Busy(Actions, Bar, Status, "Procurando…"))
                _all = await Suspects.ScanAsync(new Progress<string>(s => Status.Text = s));
            Empty.Visibility = Visibility.Collapsed;
            List.Visibility = Visibility.Visible;
            Top.Visibility = Visibility.Visible;
            var kinds = _all.Select(s => s.Kind).Distinct().OrderBy(k => k).ToList();
            KindBox.ItemsSource = new[] { AllKinds }.Concat(kinds).ToList();
            KindBox.SelectedIndex = 0;
            Counters.Children.Clear();
            Chips.Add(Counters, _all.Count(s => s.Level == Severity.Critico), "grave(s)", Severity.Critico);
            Chips.Add(Counters, _all.Count(s => s.Level == Severity.Atencao), "para conferir", Severity.Atencao);
            Chips.Add(Counters, _all.Count(s => s.Level == Severity.Dica), "fora do comum", Severity.Dica);
            Chips.Add(Counters, _all.Count(s => s.Level == Severity.Ok), "normais", Severity.Ok);
            Filter();
            int flagged = _all.Count(s => s.Level >= Severity.Atencao);
            Status.Text = (flagged == 0 ? "Nada grave encontrado." : $"{flagged} item(ns) para conferir. Na dúvida, veja no VirusTotal antes de mexer.") +
                          (Sys.IsAdmin ? "" : " Sem administrador alguns serviços e programas ficam de fora.");
        }
        catch (Exception ex) { Ui.Error("A procura falhou.", ex); }
    }

    void Filter_Click(object sender, RoutedEventArgs e) => Filter();
    void Kind_Changed(object sender, SelectionChangedEventArgs e) => Filter();

    void Filter()
    {
        if (List == null) return;
        string kind = KindBox.SelectedItem as string ?? AllKinds;
        List.ItemsSource = _all.Where(s => (ShowAll.IsChecked == true || s.Level != Severity.Ok) && (kind == AllKinds || s.Kind == kind)).ToList();
    }

    Suspect? Sel => List.SelectedItem as Suspect;

    void List_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var s = Sel;
        RowActions.IsEnabled = s != null;
        if (s == null) return;
        TaskBtn.Visibility = s.Kind == "Tarefa agendada" ? Visibility.Visible : Visibility.Collapsed;
        TaskBtn.Content = s.TaskEnabled ? "Desativar tarefa" : "Reativar tarefa";
        OpenBtn.Visibility = s.Kind is "Serviço" or "Extensão" or "Inicialização" ? Visibility.Visible : Visibility.Collapsed;
        OpenBtn.Content = s.Kind switch { "Serviço" => "Abrir Serviços", "Extensão" => "Abrir extensões do navegador", _ => "Abrir Inicialização" };
    }

    void Vt_Click(object sender, RoutedEventArgs e)
    {
        if (Sel is not { } s) return;
        if (!s.HasFile) { Ui.Info(s.Kind == "Extensão" ? "Extensões não são um arquivo único; confira o nome dela na loja do navegador." : "O arquivo não existe mais."); return; }
        try { Suspects.VirusTotal(s.Path); }
        catch (Exception ex) { Ui.Error("Não foi possível ler o arquivo.", ex); }
    }

    void Reveal_Click(object sender, RoutedEventArgs e)
    {
        if (Sel is not { } s) return;
        if (Directory.Exists(s.Path)) Sys.Open(s.Path);
        else Sys.Reveal(s.Path);
    }

    async void Task_Click(object sender, RoutedEventArgs e)
    {
        if (Sel is not { TaskPath: string tp } s) return;
        bool enable = !s.TaskEnabled;
        if (!enable && !Ui.Confirm($"Desativar a tarefa \"{s.Name}\"?\n\nEla deixa de rodar, mas continua lá. Dá para reativar aqui ou na Central de mudanças.")) return;
        if (await Suspects.SetTaskEnabled(tp, enable) is string err) { Ui.Info(err); return; }
        Status.Text = enable ? "Tarefa reativada." : "Tarefa desativada. Para desfazer, use a Central de mudanças.";
        Scan_Click(this, new RoutedEventArgs());
    }

    void Open_Click(object sender, RoutedEventArgs e)
    {
        if (Sel is not { } s) return;
        switch (s.Kind)
        {
            case "Serviço": Sys.Open("services.msc"); break;
            case "Inicialização": MainWindow.Go("startup"); break;
            case "Extensão":
                var (exe, page) = s.Browser switch
                {
                    "Edge" => ("msedge.exe", "edge://extensions"), "Brave" => ("brave.exe", "brave://extensions"),
                    "Opera" => ("opera.exe", "opera://extensions"), "Vivaldi" => ("vivaldi.exe", "vivaldi://extensions"),
                    _ => ("chrome.exe", "chrome://extensions"),
                };
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe, page) { UseShellExecute = true }); }
                catch { Ui.Info($"Abra o navegador e digite {page} na barra de endereço."); }
                break;
        }
    }
}
