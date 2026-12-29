using System.Windows;
using System.Windows.Controls;
using Zelo.Core;
using Zelo.Services;

namespace Zelo.Pages;

public partial class TweaksPage : UserControl
{
    List<Tweak> _tweaks = [];

    public TweaksPage()
    {
        InitializeComponent();
        Loaded += async (_, _) =>
        {
            if (_tweaks.Count > 0) return;
            using (Ui.Busy(Actions, Bar, Status, "Lendo a configuração atual…"))
                _tweaks = await Task.Run(Tweaks.All); // fora da tela: algumas checagens rodam powercfg
            List.ItemsSource = _tweaks;
            Status.Text = $"{_tweaks.Count(t => t.Applied)} de {_tweaks.Count} já aplicados.";
        };
    }

    void Toggle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: Tweak t }) return;
        if (t.Applied) Revert_Click(sender, e); else Apply_Click(sender, e);
    }

    async void Apply_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: Tweak t }) return;
        if (t.Risk == Risk.Arriscado &&
            !Ui.Confirm($"\"{t.Name}\" é arriscado.\n\n{t.Downside}\n\nAplicar mesmo assim?", "Ajuste arriscado")) return;
        if (t.Risk == Risk.Moderado && t.Downside.Length > 0 &&
            !Ui.Confirm($"{t.Name}\n\nEfeito colateral: {t.Downside}\n\nAplicar?")) return;

        try
        {
            using (Ui.Busy(List, Bar, Status, "Aplicando…"))
            {
                if (MakeRestore.IsOn)
                {
                    Status.Text = "Criando ponto de restauração (pode levar um minuto)…";
                    var err = await RestorePoint.EnsureAsync("Zelo: antes de otimizações");
                    if (err != null && !Ui.Confirm(err + "\n\nContinuar sem ponto de restauração? O ajuste ainda pode ser desfeito pelo Zelo.")) return;
                }
                await Task.Run(() => Tweaks.Apply(t));
            }
            Status.Text = $"Aplicado: {t.Name}. {t.RestartText}";
        }
        catch (Exception ex) { Ui.Error("Não foi possível aplicar.", ex); }
    }

    async void Revert_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: Tweak t }) return;
        try
        {
            using (Ui.Busy(List, Bar, Status, "Desfazendo…"))
                await Task.Run(() => Tweaks.Revert(t));
            Status.Text = $"Desfeito: {t.Name}. {t.RestartText}";
        }
        catch (Exception ex) { Ui.Error("Não foi possível desfazer.", ex); }
    }

    async void RevertAll_Click(object sender, RoutedEventArgs e)
    {
        var applied = _tweaks.Where(t => t.Applied && Tweaks.HasBackup(t.Id)).ToList();
        if (applied.Count == 0) { Ui.Info("Nenhum ajuste aplicado pelo Zelo para desfazer."); return; }
        if (!Ui.Confirm($"Desfazer {applied.Count} ajuste(s) aplicados pelo Zelo?")) return;
        using (Ui.Busy(List, Bar, Status, "Desfazendo…"))
            foreach (var t in applied)
                try { await Task.Run(() => Tweaks.Revert(t)); }
                catch (Exception ex) { Log.Write($"Desfazer {t.Id}: {ex.Message}"); }
        Status.Text = "Ajustes desfeitos. Reinicie para valer tudo.";
    }
}
