using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Zelo.Core;
using Zelo.Services;

namespace Zelo.Pages;

public partial class CrashesPage : UserControl
{
    List<CrashEvent> _all = [];

    public CrashesPage()
    {
        InitializeComponent();
        // no modo de capturas a análise roda sozinha, para a imagem mostrar o resultado
        if (Snapshot.On) Loaded += (_, _) => Run_Click(this, new RoutedEventArgs());
    }

    async void Run_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            (List<BlueScreen> Items, string? Note) dumps;
            using (Ui.Busy(Actions, Bar, Status, "Lendo o registro de eventos e os arquivos de tela azul…"))
            {
                _all = await Task.Run(() => Crashes.Timeline());
                dumps = await Task.Run(Crashes.BlueScreens);
            }
            Results.Visibility = Visibility.Visible;
            Dumps.ItemsSource = dumps.Items;
            DumpNote.Text = dumps.Note ?? (dumps.Items.Count == 0 ? "Nenhum arquivo de tela azul guardado no PC." : "");
            DumpNote.Visibility = DumpNote.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            Filter();
            ShowSummary(dumps.Items);
            Status.Text = $"Analisado às {DateTime.Now:HH:mm}.";
        }
        catch (Exception ex) { Ui.Error("A análise falhou.", ex); }
    }

    void Filter_Click(object sender, RoutedEventArgs e) => Filter();

    void Filter() => Events.ItemsSource = ShowApps.IsChecked == true ? _all : _all.Where(x => x.Kind != "Programa").ToList();

    void ShowSummary(List<BlueScreen> dumps)
    {
        int bsod = _all.Count(x => x.Kind == "Tela azul");
        int power = _all.Count(x => x.Kind == "Desligamento");
        int hw = _all.Count(x => x.Kind == "Hardware");
        int disk = _all.Count(x => x.Kind == "Disco");
        int video = _all.Count(x => x.Kind == "Vídeo");
        int apps = _all.Count(x => x.Kind == "Programa");

        // O driver que mais aparece nas telas azuis é o melhor ponto de partida.
        var top = dumps.Where(d => d.Driver != null).GroupBy(d => d.Driver!, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count()).FirstOrDefault();

        if (bsod + power + hw + disk + video == 0)
        {
            SummaryTitle.Text = "Nenhuma falha do sistema nos últimos 90 dias";
            SummaryText.Text = apps > 0 ? "Só programas que fecharam sozinhos; isso é problema do programa, não do PC." : "Sem telas azuis, desligamentos inesperados ou erros de hardware.";
        }
        else if (top != null)
        {
            SummaryTitle.Text = $"Principal suspeito: {top.Key}{Crashes.DriverHint(top.Key)}";
            SummaryText.Text = $"Apareceu em {top.Count()} de {dumps.Count} tela(s) azul(is) analisada(s). Atualize ou reinstale esse driver pelo site do fabricante. Se continuar, teste a memória e volte a BIOS ao padrão.";
        }
        else if (hw > 0)
        {
            SummaryTitle.Text = "O hardware relatou erros";
            SummaryText.Text = "Processador, memória ou placa-mãe registraram erros (WHEA). Tire overclock, undervolt e XMP para testar, confira temperaturas e rode o diagnóstico de memória.";
        }
        else if (video > 0 && bsod == 0)
        {
            SummaryTitle.Text = "O driver de vídeo está caindo";
            SummaryText.Text = "Reinstale o driver da placa de vídeo pelo site do fabricante e tire qualquer overclock da placa.";
        }
        else if (power > 0 && bsod == 0)
        {
            SummaryTitle.Text = "Desligamentos sem tela azul";
            SummaryText.Text = "Quando o PC desliga direto, sem tela azul, o mais comum é energia: queda de luz, fonte fraca ou superaquecimento. Confira as temperaturas em Histórico.";
        }
        else
        {
            SummaryTitle.Text = "Houve falhas recentes";
            SummaryText.Text = "Veja a linha do tempo abaixo. Telas azuis sem arquivo guardado não permitem apontar o driver.";
        }

        Counters.Children.Clear();
        Chips.Add(Counters, bsod, "tela(s) azul(is)", bsod > 0 ? Severity.Critico : Severity.Ok);
        Chips.Add(Counters, power, "desligamento(s)", power > 0 ? Severity.Atencao : Severity.Ok);
        Chips.Add(Counters, hw, "erro(s) de hardware", hw > 0 ? Severity.Atencao : Severity.Ok);
        Chips.Add(Counters, disk, "erro(s) de disco", disk > 0 ? Severity.Atencao : Severity.Ok);
        Chips.Add(Counters, video, "queda(s) de vídeo", video > 0 ? Severity.Atencao : Severity.Ok);
        Chips.Add(Counters, apps, "programa(s) fechado(s)", Severity.Dica);
    }

    void Reveal_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string path }) Sys.Reveal(path);
    }
}
