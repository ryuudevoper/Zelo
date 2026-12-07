using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Zelo.Core;
using Zelo.Services;

namespace Zelo.Pages;

public partial class FeedbackPage : UserControl
{
    public record Attachment(string Path, string Name, long Size)
    {
        public string SizeText => Fmt.Bytes(Size);
    }

    readonly ObservableCollection<Attachment> _files = [];
    string _kind = Feedback.Kinds[0].Code;

    public FeedbackPage()
    {
        InitializeComponent();
        FileList.ItemsSource = _files;
        foreach (var (code, name) in Feedback.Kinds)
        {
            var rb = new RadioButton { Content = name, GroupName = "kind", Margin = new Thickness(0, 0, 18, 6), IsChecked = code == _kind, Style = (Style)FindResource(typeof(RadioButton)) };
            rb.Checked += (_, _) => _kind = code;
            KindPanel.Children.Add(rb);
        }
        Refresh();
    }

    void Changed(object sender, RoutedEventArgs e) => Refresh();

    void Refresh()
    {
        if (BodyCount == null) return;
        BodyCount.Text = $"{BodyBox.Text.Length}/{Feedback.MaxBody}";
        long total = _files.Sum(f => f.Size);
        FilesInfo.Text = _files.Count == 0 ? "" : $"{_files.Count}/{Feedback.MaxFiles} · {Fmt.Bytes(total)} de {Fmt.Bytes(Feedback.MaxTotal)}";
        string? miss =
            TitleBox.Text.Trim().Length < 4 ? "Escreva um título." :
            BodyBox.Text.Trim().Length < 10 ? "Descreva com um pouco mais de detalhe." :
            total > Feedback.MaxTotal ? "Os anexos passam de 8 MB." :
            Consent.IsChecked != true ? "Marque o consentimento para enviar." : null;
        Missing.Text = miss ?? "";
        SendBtn.IsEnabled = miss == null;
    }

    bool AddFile(string path)
    {
        if (_files.Count >= Feedback.MaxFiles) { Ui.Info($"No máximo {Feedback.MaxFiles} anexos."); return false; }
        if (_files.Any(f => f.Path.Equals(path, StringComparison.OrdinalIgnoreCase))) return true;
        var size = new FileInfo(path).Length;
        if (_files.Sum(f => f.Size) + size > Feedback.MaxTotal) { Ui.Info("Esse arquivo passaria do limite de 8 MB no total."); return false; }
        _files.Add(new Attachment(path, System.IO.Path.GetFileName(path), size));
        Refresh();
        return true;
    }

    void Add_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Escolha os arquivos", Multiselect = true,
            Filter = "Imagens e arquivos comuns|*.png;*.jpg;*.jpeg;*.gif;*.webp;*.txt;*.log;*.html;*.json;*.zip;*.dmp|Todos os arquivos|*.*",
        };
        if (dlg.ShowDialog() != true) return;
        foreach (var f in dlg.FileNames) if (!AddFile(f)) break;
    }

    /// <summary>Print só da janela do Zelo (não da tela inteira), salvo numa pasta temporária.</summary>
    void Shot_Click(object sender, RoutedEventArgs e)
    {
        if (Window.GetWindow(this) is not { } w) return;
        var dpi = VisualTreeHelper.GetDpi(w);
        var target = (FrameworkElement)w.Content;
        var bmp = new RenderTargetBitmap((int)(target.ActualWidth * dpi.DpiScaleX), (int)(target.ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        bmp.Render(target);
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"zelo-print-{DateTime.Now:HHmmss}.png");
        using (var fs = File.Create(path))
        {
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            enc.Save(fs);
        }
        AddFile(path);
    }

    async void Sys_Click(object sender, RoutedEventArgs e)
    {
        Status.Text = "Lendo o hardware…";
        var path = await Task.Run(Feedback.SystemSummary);
        Status.Text = "";
        AddFile(path);
    }

    void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string p } && _files.FirstOrDefault(f => f.Path == p) is { } a) { _files.Remove(a); Refresh(); }
    }

    async void Send_Click(object sender, RoutedEventArgs e)
    {
        string? err;
        using (Ui.Busy(Form, Bar, Status, "Enviando…"))
            err = await Feedback.SendAsync(_kind, TitleBox.Text, BodyBox.Text, ContactBox.Text, _files.Select(f => f.Path).ToList(), CancellationToken.None);
        if (err != null) { Status.Text = err; return; }
        Status.Text = $"Enviado às {DateTime.Now:HH:mm}. Obrigado!";
        TitleBox.Clear(); BodyBox.Clear(); ContactBox.Clear();
        _files.Clear();
        Consent.IsChecked = false;
        Refresh();
    }
}
