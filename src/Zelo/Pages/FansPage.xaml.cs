using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using Zelo.Core;
using Zelo.Services;

namespace Zelo.Pages;

public partial class FansPage : UserControl
{
    bool _loaded;

    public FansPage()
    {
        InitializeComponent();
        ShowCurves();
        Loaded += async (_, _) =>
        {
            if (_loaded) return;
            _loaded = true;
            using (Ui.Busy(FanList, Bar, Status, "Procurando ventoinhas…"))
            {
                var fans = await FanControl.Discover();
                FanList.ItemsSource = fans;
                NoFans.Visibility = fans.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                Status.Text = fans.Count == 0 ? "" : $"{fans.Count} ventoinha(s) com controle encontrado(s).";
            }
        };
    }

    void ShowCurves()
    {
        GpuPoints.ItemsSource = FanControl.Settings.Gpu.Points;
        BoardPoints.ItemsSource = FanControl.Settings.Board.Points;
        foreach (var p in FanControl.Settings.Gpu.Points.Concat(FanControl.Settings.Board.Points))
        {
            p.PropertyChanged -= Point_Changed;
            p.PropertyChanged += Point_Changed;
        }
        GpuGraph.Show(FanControl.Settings.Gpu);
        BoardGraph.Show(FanControl.Settings.Board);
    }

    void Point_Changed(object? sender, PropertyChangedEventArgs e)
    {
        FanControl.Save();
        GpuGraph.Show(FanControl.Settings.Gpu);
        BoardGraph.Show(FanControl.Settings.Board);
    }

    void ResetCurve_Click(object sender, RoutedEventArgs e)
    {
        if ((string)((Button)sender).Tag == "gpu") FanControl.Settings.Gpu = FanCurve.Default();
        else FanControl.Settings.Board = FanCurve.Default();
        FanControl.Save();
        ShowCurves();
    }

    void Toggle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox { DataContext: FanTarget t } box) return;
        bool on = box.IsChecked == true;
        if (on && !Ui.Confirm($"O Zelo vai controlar \"{t.Name}\" ({t.Hardware}) pela {t.CurveName}, com as travas de segurança.\n\n" +
                              "Se algo parecer errado, desligue aqui: a ventoinha volta ao automático na hora."))
        {
            box.IsChecked = false;
            return;
        }
        FanControl.SetEnabled(t, on);
        Status.Text = on ? $"{t.Name}: seguindo a curva." : $"{t.Name}: de volta ao automático.";
    }

    async void Test_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: FanTarget t } b) return;
        b.IsEnabled = false;
        Status.Text = $"{t.Name} a 100% por 5 segundos… ouça se acelera.";
        try { await FanControl.Test(t); Status.Text = $"Teste de {t.Name} terminado. Se ela acelerou, o controle funciona nessa ventoinha."; }
        catch (Exception ex) { Status.Text = $"Essa ventoinha não aceitou o comando: {ex.Message}"; }
        finally { b.IsEnabled = true; }
    }
}
