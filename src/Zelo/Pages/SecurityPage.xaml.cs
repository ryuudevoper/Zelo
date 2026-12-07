using System.Windows;
using System.Windows.Controls;
using Zelo.Core;
using Zelo.Services;

namespace Zelo.Pages;

public partial class SecurityPage : UserControl
{
    public SecurityPage()
    {
        InitializeComponent();
        Loaded += (_, _) => { if (Items.ItemsSource == null) Run_Click(this, new RoutedEventArgs()); };
    }

    async void Run_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            using (Ui.Busy(Actions, Bar, Status, "Verificando as proteções…"))
            {
                var r = await Security.RunAsync();
                Items.ItemsSource = r;
                Counters.Children.Clear();
                Chips.Add(Counters, r.Count(x => x.Level == Severity.Critico), "crítico(s)", Severity.Critico);
                Chips.Add(Counters, r.Count(x => x.Level == Severity.Atencao), "atenção", Severity.Atencao);
                Chips.Add(Counters, r.Count(x => x.Level == Severity.Dica), "dica(s)", Severity.Dica);
                Chips.Add(Counters, r.Count(x => x.Level == Severity.Ok), "OK", Severity.Ok);
                Uses.ItemsSource = await Task.Run(Security.SensorUses);
            }
            Status.Text = $"Verificado às {DateTime.Now:HH:mm}." + (Sys.IsAdmin ? "" : " TPM e BitLocker só aparecem com o Zelo aberto como administrador.");
        }
        catch (Exception ex) { Ui.Error("A verificação de segurança falhou.", ex); }
    }

    void Open_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string t }) Sys.Open(t);
    }
}
