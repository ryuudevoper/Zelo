using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Zelo.Core;
using Zelo.Services;

namespace Zelo.Pages;

public partial class DiskPage : UserControl
{
    DiskNode? _current;
    CancellationTokenSource? _cts;

    public DiskPage()
    {
        InitializeComponent();
        foreach (var d in DiskMap.Drives())
            DriveBox.Items.Add(new ComboBoxItem
            {
                Content = $"{d.Name.TrimEnd('\\')}  {(d.VolumeLabel is { Length: > 0 } l ? l + " · " : "")}{Fmt.Bytes(d.AvailableFreeSpace)} livres de {Fmt.Bytes(d.TotalSize)}",
                Tag = d.RootDirectory.FullName,
            });
        if (DriveBox.Items.Count > 0) DriveBox.SelectedIndex = 0;
        Map.Open += OpenNode;
    }

    void Scan_Click(object sender, RoutedEventArgs e)
    {
        if (DriveBox.SelectedItem is ComboBoxItem { Tag: string root }) _ = Scan(root);
    }

    void Folder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Escolha a pasta para analisar" };
        if (dlg.ShowDialog() == true) _ = Scan(dlg.FolderName);
    }

    async Task Scan(string root)
    {
        _cts = new CancellationTokenSource();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        timer.Tick += (_, _) => Status.Text = $"Lendo… {DiskMap.Counted:N0} arquivos";
        CancelBtn.Visibility = Visibility.Visible;
        try
        {
            DiskNode top;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            using (Ui.Busy(Actions, Bar, Status, "Lendo…"))
            {
                timer.Start();
                var ct = _cts.Token;
                top = await Task.Run(() => DiskMap.Scan(root, ct), ct);
            }
            Show(top);
            Status.Text = $"{top.Files:N0} arquivos, {Fmt.Bytes(top.Size)} em {sw.Elapsed.TotalSeconds:0} s." +
                          (Sys.IsAdmin ? "" : " Sem administrador algumas pastas do sistema ficam de fora.");
        }
        catch (OperationCanceledException) { Status.Text = "Análise interrompida."; }
        catch (Exception ex) { Ui.Error("A análise do disco falhou.", ex); }
        finally
        {
            timer.Stop();
            CancelBtn.Visibility = Visibility.Collapsed;
        }
    }

    void Cancel_Click(object sender, RoutedEventArgs e) => _cts?.Cancel();

    void Show(DiskNode n)
    {
        _current = n;
        Empty.Visibility = Visibility.Collapsed;
        var items = DiskMap.ForMap(n);
        Map.SetItems(items);
        List.ItemsSource = n.Children.Take(500).ToList();
        PathText.Text = $"{n.Path}  ·  {n.SizeText}";
        UpBtn.IsEnabled = n.Parent != null;
        RevealBtn.IsEnabled = true;
    }

    void OpenNode(DiskNode n)
    {
        if (n.IsDir && !n.IsGroup && n.Children.Count > 0) Show(n);
        else if (!n.IsDir) Sys.Reveal(n.Path);
    }

    void Up_Click(object sender, RoutedEventArgs e)
    {
        if (_current?.Parent is { } p) Show(p);
    }

    void Reveal_Click(object sender, RoutedEventArgs e)
    {
        if (List.SelectedItem is DiskNode sel && !sel.IsGroup) Sys.Reveal(sel.Path);
        else if (_current != null) Sys.Open(_current.Path);
    }

    void List_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (List.SelectedItem is DiskNode n) OpenNode(n);
    }

    void List_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && List.SelectedItem is DiskNode n) { OpenNode(n); e.Handled = true; }
        else if (e.Key == Key.Back && _current?.Parent is { } p) { Show(p); e.Handled = true; }
    }
}
