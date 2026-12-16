using System.Windows;
using System.Windows.Controls;
using Zelo.Core;

namespace Zelo.Controls;

/// <summary>
/// Caixa "Criar um ponto de restauração antes". Nunca vem marcada: o ponto só é criado se a pessoa escolher.
/// A escolha vale para todas as telas (Otimizações, Drivers, kit de formatação, check-up) e fica guardada.
/// </summary>
public partial class RestoreOption : UserControl
{
    public RestoreOption()
    {
        InitializeComponent();
        Loaded += (_, _) => Box.IsChecked = AppSettings.Current.RestorePointFirst;
    }

    public bool IsOn => Box.IsChecked == true;

    void Box_Click(object sender, RoutedEventArgs e)
    {
        AppSettings.Current.RestorePointFirst = Box.IsChecked == true;
        AppSettings.Current.Save();
    }
}
