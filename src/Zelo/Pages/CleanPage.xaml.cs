using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using Zelo.Core;
using Zelo.Services;

namespace Zelo.Pages;

public partial class CleanPage : UserControl
{
    readonly List<JunkCategory> _junk = Cleaner.Categories();
    List<Leftover> _left = [];
    List<FileHit> _old = [];
    CancellationTokenSource? _cts;

    public CleanPage()
    {
        InitializeComponent();
        JunkGrid.ItemsSource = _junk;
        OldRoot.Text = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        SizeRoot.Text = Path.GetPathRoot(Environment.SystemDirectory);
        DupRoot.Text = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Tabs.SelectionChanged += async (_, e) =>
        {
            if (e.Source == Tabs && Tabs.SelectedItem is TabItem { Header: "Pontos de restauração" } && RpGrid.ItemsSource == null) await LoadRp();
        };
    }

    CancellationToken NewToken()
    {
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        return _cts.Token;
    }

    // ---------- Limpeza rápida ----------

    async void ScanJunk_Click(object sender, RoutedEventArgs e)
    {
        var ct = NewToken();
        using (Ui.Busy(JunkActions, Bar, Status, "Medindo…"))
            foreach (var c in _junk)
            {
                Status.Text = "Medindo: " + c.Name;
                try { await Cleaner.Scan(c, ct); } catch (Exception ex) { Log.Write($"Medir {c.Name}: {ex.Message}"); }
            }
        UpdateTotal();
        Status.Text = "Análise pronta. Selecione uma linha para ver as pastas exatas.";
    }

    void UpdateTotal() =>
        JunkTotal.Text = $"Marcado: {Fmt.Bytes(_junk.Where(j => j.Selected && j.Size > 0).Sum(j => j.Size))}";

    async void CleanJunk_Click(object sender, RoutedEventArgs e)
    {
        var chosen = _junk.Where(j => j.Selected).ToList();
        if (chosen.Count == 0) { Ui.Info("Marque pelo menos uma categoria."); return; }
        var risky = chosen.Where(c => c.Risk != Risk.Seguro).ToList();
        string msg = "Limpar:\n" + string.Join("\n", chosen.Select(c => $"• {c.Name} ({c.SizeText})"));
        if (risky.Count > 0)
            msg += "\n\nAtenção, estas têm efeito colateral:\n" + string.Join("\n", risky.Select(r => $"• {r.Name}: {r.Description}"));
        if (!Ui.Confirm(msg)) return;

        var ct = NewToken();
        long freed = 0; int skipped = 0;
        using (Ui.Busy(JunkActions, Bar, Status, "Limpando…"))
            foreach (var c in chosen)
            {
                Status.Text = "Limpando: " + c.Name;
                try
                {
                    var r = await Cleaner.Clean(c, ct);
                    freed += r.Freed; skipped += r.Skipped;
                    await Cleaner.Scan(c, ct);
                }
                catch (Exception ex) { Log.Write($"Limpar {c.Name}: {ex}"); }
            }
        UpdateTotal();
        Status.Text = $"Pronto: {Fmt.Bytes(freed)} liberados." + (skipped > 0 ? $" {skipped} arquivo(s) estavam em uso e ficaram." : "");
    }

    // ---------- Sobras ----------

    async void ScanLeft_Click(object sender, RoutedEventArgs e)
    {
        var ct = NewToken();
        try
        {
            using (Ui.Busy(LeftActions, Bar, Status, "Procurando…"))
                _left = await Cleaner.ScanLeftovers(new Progress<string>(s => Status.Text = s), ct);
            LeftGrid.ItemsSource = _left;
            Status.Text = _left.Count == 0
                ? "Nenhuma sobra encontrada."
                : $"{_left.Count} pasta(s) sem dono, somando {Fmt.Bytes(_left.Sum(l => l.Size))}. Nenhuma vem marcada: confira e marque as que quer tirar.";
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Ui.Error("A busca falhou.", ex); }
    }

    async void RemoveLeft_Click(object sender, RoutedEventArgs e)
    {
        var chosen = _left.Where(l => l.Selected).ToList();
        if (chosen.Count == 0) { Ui.Info("Marque as pastas que quer remover."); return; }
        if (!Ui.Confirm("Mover para a Lixeira:\n" + string.Join("\n", chosen.Take(15).Select(c => "• " + c.Path)) +
                        (chosen.Count > 15 ? $"\n… e mais {chosen.Count - 15}" : "") +
                        "\n\nSe algum programa parar de funcionar, restaure pela Lixeira.")) return;
        await Recycle(chosen.Select(c => c.Path).ToList(), LeftActions);
        _left = _left.Except(chosen.Where(c => !Directory.Exists(c.Path))).ToList();
        LeftGrid.ItemsSource = _left;
    }

    void RevealLeft_Click(object sender, RoutedEventArgs e)
    {
        if (LeftGrid.SelectedItem is Leftover l) Sys.Reveal(l.Path); else Ui.Info("Selecione uma linha.");
    }

    async Task Recycle(List<string> paths, UIElement actions)
    {
        int ok = 0;
        using (Ui.Busy(actions, Bar, Status, "Movendo para a Lixeira…"))
            foreach (var p in paths)
            {
                bool done = await Task.Run(() => Native.ToRecycleBin(p));
                Log.Write($"Lixeira: {p} → {(done ? "ok" : "falhou")}");
                if (done) ok++;
            }
        Status.Text = $"{ok} de {paths.Count} item(ns) movido(s) para a Lixeira." + (ok < paths.Count ? " Os outros estão em uso ou sem permissão." : "");
    }

    // ---------- Arquivos grandes e esquecidos ----------

    void PickOldRoot_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { InitialDirectory = OldRoot.Text };
        if (dlg.ShowDialog() == true) OldRoot.Text = dlg.FolderName;
    }

    async void ScanOld_Click(object sender, RoutedEventArgs e)
    {
        if (!Directory.Exists(OldRoot.Text)) { Ui.Info("Essa pasta não existe."); return; }
        long mb = long.TryParse(OldMb.Text, out var m) ? Math.Max(1, m) : 100;
        int days = int.TryParse(OldDays.Text, out var d) ? Math.Max(1, d) : 180;
        var ct = NewToken();
        try
        {
            using (Ui.Busy(OldActions, Bar, Status, "Procurando…"))
                _old = await Cleaner.ScanOldFiles(OldRoot.Text, mb * 1024 * 1024, days, new Progress<string>(s => Status.Text = s), ct);
            OldGrid.ItemsSource = _old;
            Status.Text = $"{_old.Count} arquivo(s), somando {Fmt.Bytes(_old.Sum(o => o.Size))}. Nenhum vem marcado.";
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Ui.Error("A busca falhou.", ex); }
    }

    async void RemoveOld_Click(object sender, RoutedEventArgs e)
    {
        var chosen = _old.Where(o => o.Selected).ToList();
        if (chosen.Count == 0) { Ui.Info("Marque os arquivos que quer remover."); return; }
        if (!Ui.Confirm($"Mover {chosen.Count} arquivo(s) ({Fmt.Bytes(chosen.Sum(c => c.Size))}) para a Lixeira?")) return;
        await Recycle(chosen.Select(c => c.Path).ToList(), OldActions);
        _old = _old.Where(o => File.Exists(o.Path)).ToList();
        OldGrid.ItemsSource = _old;
    }

    void RevealOld_Click(object sender, RoutedEventArgs e)
    {
        if (OldGrid.SelectedItem is FileHit f) Sys.Reveal(f.Path); else Ui.Info("Selecione uma linha.");
    }

    // ---------- Onde está o espaço ----------

    async Task Measure(string path)
    {
        if (!Directory.Exists(path)) { Ui.Info("Essa pasta não existe."); return; }
        SizeRoot.Text = path;
        var ct = NewToken();
        try
        {
            List<FolderSize> list;
            using (Ui.Busy(SizeActions, Bar, Status, "Medindo…"))
                list = await Cleaner.Sizes(path, new Progress<string>(s => Status.Text = s), ct);
            SizeGrid.ItemsSource = list;
            Status.Text = $"{path}: {Fmt.Bytes(list.Sum(l => l.Size))} no total.";
        }
        catch (OperationCanceledException) { }
    }

    async void Measure_Click(object sender, RoutedEventArgs e) => await Measure(SizeRoot.Text.Trim());

    async void Up_Click(object sender, RoutedEventArgs e)
    {
        var parent = Directory.GetParent(SizeRoot.Text.TrimEnd('\\'))?.FullName;
        if (parent != null) await Measure(parent);
    }

    async void SizeRoot_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) await Measure(SizeRoot.Text.Trim());
    }

    async void SizeGrid_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (SizeGrid.SelectedItem is FolderSize { IsFolder: true } f) await Measure(f.Path);
    }

    async void SizeGrid_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && SizeGrid.SelectedItem is FolderSize { IsFolder: true } f)
        {
            e.Handled = true;
            await Measure(f.Path);
        }
    }

    void OpenSize_Click(object sender, RoutedEventArgs e) =>
        Sys.Open(SizeGrid.SelectedItem is FolderSize f ? f.Path : SizeRoot.Text);

    // ---------- Duplicados ----------

    List<DupFile> _dups = [];

    void PickDupRoot_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { InitialDirectory = DupRoot.Text };
        if (dlg.ShowDialog() == true) DupRoot.Text = dlg.FolderName;
    }

    async void ScanDup_Click(object sender, RoutedEventArgs e)
    {
        if (!Directory.Exists(DupRoot.Text)) { Ui.Info("Essa pasta não existe."); return; }
        long mb = long.TryParse(DupMb.Text, out var m) ? Math.Max(0, m) : 1;
        var ct = NewToken();
        try
        {
            using (Ui.Busy(DupActions, Bar, Status, "Procurando…"))
                _dups = await Duplicates.Find(DupRoot.Text, Math.Max(1, mb * 1024 * 1024), new Progress<string>(s => Status.Text = s), ct);
            var view = System.Windows.Data.CollectionViewSource.GetDefaultView(_dups);
            view.GroupDescriptions.Clear();
            view.GroupDescriptions.Add(new System.Windows.Data.PropertyGroupDescription(nameof(DupFile.GroupText)));
            // o estilo de grupo entra só com resultado: definido desde o começo, a tabela vazia some com os títulos das colunas
            if (DupGrid.GroupStyle.Count == 0)
            {
                var header = new FrameworkElementFactory(typeof(TextBlock));
                header.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("Name"));
                header.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
                header.SetValue(FrameworkElement.MarginProperty, new Thickness(10, 12, 0, 4));
                header.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
                DupGrid.GroupStyle.Add(new GroupStyle { HeaderTemplate = new DataTemplate { VisualTree = header } });
            }
            DupGrid.ItemsSource = view;
            long wasted = _dups.GroupBy(d => d.Group).Sum(g => g.First().Size * (g.Count() - 1));
            Status.Text = _dups.Count == 0 ? "Nenhum arquivo repetido." : $"{_dups.GroupBy(d => d.Group).Count()} grupos de arquivos repetidos, {Fmt.Bytes(wasted)} em cópias.";
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Ui.Error("A busca falhou.", ex); }
    }

    void MarkDup_Click(object sender, RoutedEventArgs e) => Duplicates.MarkCopies(_dups);

    async void RemoveDup_Click(object sender, RoutedEventArgs e)
    {
        var chosen = _dups.Where(d => d.Selected).ToList();
        if (chosen.Count == 0) { Ui.Info("Marque os arquivos que quer remover (ou use \"Marcar cópias\")."); return; }
        if (chosen.GroupBy(c => c.Group).Any(g => g.Count() == _dups.Count(d => d.Group == g.Key)))
        {
            Ui.Info("Em algum grupo todas as cópias estão marcadas. Deixe pelo menos um arquivo de cada grupo.");
            return;
        }
        if (!Ui.Confirm($"Mover {chosen.Count} cópia(s) ({Fmt.Bytes(chosen.Sum(c => c.Size))}) para a Lixeira?")) return;
        await Recycle(chosen.Select(c => c.Path).ToList(), DupActions);
        _dups = _dups.Where(d => File.Exists(d.Path)).ToList();
        DupGrid.ItemsSource = null;
        Status.Text += " Procure de novo para atualizar a lista.";
    }

    void RevealDup_Click(object sender, RoutedEventArgs e)
    {
        if (DupGrid.SelectedItem is DupFile d) Sys.Reveal(d.Path); else Ui.Info("Selecione uma linha.");
    }

    // ---------- Pontos de restauração ----------

    async Task LoadRp()
    {
        using (Ui.Busy(RpActions, Bar, Status, "Lendo pontos de restauração…"))
        {
            var list = await Task.Run(RestorePoints.List);
            RpGrid.ItemsSource = list;
            RpStorage.Text = await RestorePoints.Storage();
            Status.Text = list.Count == 0 ? "Nenhum ponto de restauração (ou sem permissão de administrador)." : $"{list.Count} ponto(s) de restauração.";
        }
    }

    async void LoadRp_Click(object sender, RoutedEventArgs e) => await LoadRp();

    async void CreateRp_Click(object sender, RoutedEventArgs e)
    {
        string? err;
        using (Ui.Busy(RpActions, Bar, Status, "Criando ponto de restauração (pode levar um minuto)…"))
            err = await RestorePoints.Create($"Zelo: criado à mão em {DateTime.Now:dd/MM/yyyy HH:mm}");
        if (err != null) Ui.Info(err);
        else Ui.Info("Pedido enviado. Atenção: o Windows só cria um ponto a cada 24 horas; se já existe um de hoje, ele ignora o pedido sem avisar.");
        await LoadRp();
    }

    async void DeleteRp_Click(object sender, RoutedEventArgs e)
    {
        if (RpGrid.ItemsSource is not List<RestorePointRow> all) return;
        var chosen = all.Where(r => r.Selected).ToList();
        if (chosen.Count == 0) { Ui.Info("Marque os pontos que quer apagar."); return; }
        if (chosen.Count == all.Count &&
            !Ui.Confirm("Você marcou todos os pontos. Sem nenhum, não dá para voltar o Windows se algo der errado. Apagar mesmo assim?")) return;
        if (!Ui.Confirm($"Apagar {chosen.Count} ponto(s) de restauração? Isso não pode ser desfeito.")) return;
        int ok = chosen.Count(RestorePoints.Delete);
        Status.Text = $"{ok} de {chosen.Count} apagado(s).";
        await LoadRp();
    }

    void RpSettings_Click(object sender, RoutedEventArgs e) => Sys.Open("SystemPropertiesProtection.exe");
}
