using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using LibreHardwareMonitor.Hardware;
using Zelo.Core;
using Zelo.Services;

namespace Zelo.Pages;

public partial class SensorsPage : UserControl
{
    readonly ObservableCollection<SensorRow> _rows = [];
    readonly Dictionary<string, SensorRow> _byId = [];
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1.5) };
    readonly ICollectionView _view;
    bool _busy;

    static readonly HashSet<string> MainKinds = ["Temperatura", "Uso", "Ventoinha", "Potência", "Controle de ventoinha"];

    public SensorsPage()
    {
        InitializeComponent();
        _view = CollectionViewSource.GetDefaultView(_rows);
        _view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(SensorRow.Hardware)));
        _view.SortDescriptions.Add(new SortDescription(nameof(SensorRow.Hardware), ListSortDirection.Ascending));
        _view.SortDescriptions.Add(new SortDescription(nameof(SensorRow.Order), ListSortDirection.Ascending));
        _view.SortDescriptions.Add(new SortDescription(nameof(SensorRow.Name), ListSortDirection.Ascending));
        _view.Filter = Match;
        Grid.ItemsSource = _view;

        _timer.Tick += async (_, _) => await Tick();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) { _timer.Start(); _ = Tick(); } else _timer.Stop();
            ShowPawnBox();
        };
    }

    void ShowPawnBox() => PawnBox.Visibility = SensorHub.PawnIoInstalled ? Visibility.Collapsed : Visibility.Visible;

    bool Match(object o)
    {
        var r = (SensorRow)o;
        if (MainOnly.IsChecked == true && !MainKinds.Contains(r.Kind)) return false;
        var f = Filter.Text.Trim();
        return f.Length == 0 || r.Name.Contains(f, StringComparison.OrdinalIgnoreCase) || r.Hardware.Contains(f, StringComparison.OrdinalIgnoreCase);
    }

    void Filter_TextChanged(object sender, TextChangedEventArgs e) => _view.Refresh();
    void Filter_Changed(object sender, RoutedEventArgs e) => _view.Refresh();

    async Task Tick()
    {
        if (_busy) return;
        _busy = true;
        try
        {
            if (_rows.Count == 0) { Bar.Visibility = Visibility.Visible; Bar.IsIndeterminate = true; Status.Text = "Abrindo os sensores (a primeira vez leva alguns segundos)…"; }
            var pc = await SensorHub.UpdateAsync();
            bool added = false;
            foreach (var (hw, s) in SensorHub.All(pc))
            {
                var id = s.Identifier.ToString();
                if (!_byId.TryGetValue(id, out var row))
                {
                    row = new SensorRow
                    {
                        Id = id, Hardware = hw.Name, Name = s.Name, Kind = SensorHub.Kind(s.SensorType), Order = SensorHub.Order(s.SensorType),
                    };
                    _byId[id] = row;
                    _rows.Add(row);
                    added = true;
                }
                row.Value = SensorHub.Format(s.SensorType, s.Value);
                row.Min = SensorHub.Format(s.SensorType, s.Min);
                row.Max = SensorHub.Format(s.SensorType, s.Max);
            }
            if (added) _view.Refresh();
            Bar.Visibility = Visibility.Collapsed;
            Status.Text = $"{_rows.Count} sensores · atualizado às {DateTime.Now:HH:mm:ss}";
        }
        catch (Exception ex)
        {
            _timer.Stop();
            Bar.Visibility = Visibility.Collapsed;
            Status.Text = "Falha ao ler sensores: " + ex.Message;
            Log.Write("Sensores: " + ex);
        }
        finally { _busy = false; }
    }

    async void Pawn_Click(object sender, RoutedEventArgs e)
    {
        if (!Ui.Confirm("Instalar o driver PawnIO pelo winget (pacote namazso.PawnIO)?\n\n" +
                        "Ele permite ler temperatura e clock do processador. Alguns anticheats de jogos online podem recusar esse driver; " +
                        "se isso acontecer, desinstale em Configurações > Aplicativos.")) return;
        using (Ui.Busy(PawnBtn, Bar, Status, "Instalando PawnIO…"))
        {
            var (ok, output) = await Winget.Install("namazso.PawnIO");
            Status.Text = ok ? "PawnIO instalado. Feche e abra o Zelo para ler a CPU." : "O winget não conseguiu instalar. Detalhes no registro.";
            if (!ok) Log.Write("PawnIO: " + output);
        }
        ShowPawnBox();
    }
}
