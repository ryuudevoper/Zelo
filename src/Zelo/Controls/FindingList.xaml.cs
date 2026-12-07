using System.Collections;
using System.Windows;
using System.Windows.Controls;

namespace Zelo.Controls;

public partial class FindingList : UserControl
{
    public FindingList() => InitializeComponent();

    public IEnumerable? ItemsSource { get => List.ItemsSource; set => List.ItemsSource = value; }

    void Action_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string target }) MainWindow.RunAction(target);
    }
}
