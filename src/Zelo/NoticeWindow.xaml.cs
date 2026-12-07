using System.Diagnostics;
using System.Windows;
using Zelo.Core;

namespace Zelo;

/// <summary>Aviso no canto inferior direito (usado pela manutenção agendada). Fecha sozinho em 20 s.</summary>
public partial class NoticeWindow : Window
{
    public NoticeWindow(string title, string body)
    {
        InitializeComponent();
        TitleText.Text = title;
        BodyText.Text = body;
        SourceInitialized += (_, _) => Chrome.Rounded(this);
        Loaded += (_, _) =>
        {
            var a = SystemParameters.WorkArea;
            Left = a.Right - ActualWidth - 16;
            Top = a.Bottom - ActualHeight - 16;
        };
        var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        t.Tick += (_, _) => { t.Stop(); Close(); };
        t.Start();
    }

    void Close_Click(object sender, RoutedEventArgs e) => Close();

    void Open_Click(object sender, RoutedEventArgs e)
    {
        // Com o Zelo já aberto, só traz a janela para a frente; senão abre o app.
        if (Application.Current.MainWindow is MainWindow main) { main.WindowState = WindowState.Normal; main.Activate(); }
        else try { Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true }); } catch { }
        Close();
    }
}
