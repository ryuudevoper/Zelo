using LibreHardwareMonitor.Hardware;
using Microsoft.Win32;
using Zelo.Core;

namespace Zelo.Services;

public class SensorRow : Bindable
{
    public required string Id { get; init; }
    public required string Hardware { get; init; }
    public required string Name { get; init; }
    public required string Kind { get; init; }
    public int Order { get; init; }

    string _value = "", _min = "", _max = "";
    public string Value { get => _value; set => Set(ref _value, value); }
    public string Min { get => _min; set => Set(ref _min, value); }
    public string Max { get => _max; set => Set(ref _max, value); }
}

/// <summary>
/// Leitura de sensores pela LibreHardwareMonitorLib (MPL-2.0).
/// Temperatura e clock da CPU precisam do driver PawnIO; GPU, discos e o resto funcionam sem ele.
/// </summary>
public static class SensorHub
{
    static Computer? _pc;
    static readonly SemaphoreSlim Gate = new(1, 1);

    public static bool PawnIoInstalled =>
        Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\PawnIO") != null;

    public static async Task<Computer> OpenAsync()
    {
        await Gate.WaitAsync();
        try
        {
            if (_pc == null)
            {
                var pc = new Computer
                {
                    IsCpuEnabled = true,
                    IsGpuEnabled = true,
                    IsMemoryEnabled = true,
                    IsMotherboardEnabled = true,
                    IsStorageEnabled = true,
                    IsControllerEnabled = true,
                    IsBatteryEnabled = true,
                };
                await Task.Run(pc.Open);
                _pc = pc;
            }
            return _pc;
        }
        finally { Gate.Release(); }
    }

    public static async Task<Computer> UpdateAsync()
    {
        var pc = await OpenAsync();
        await Gate.WaitAsync();
        try { await Task.Run(() => pc.Accept(new UpdateVisitor())); }
        finally { Gate.Release(); }
        return pc;
    }

    public static void Close()
    {
        try { _pc?.Close(); } catch { }
    }

    public static IEnumerable<(IHardware Hw, ISensor S)> All(Computer pc)
    {
        foreach (var hw in pc.Hardware)
        {
            foreach (var s in hw.Sensors) yield return (hw, s);
            foreach (var sub in hw.SubHardware)
                foreach (var s in sub.Sensors) yield return (hw, s);
        }
    }

    /// <summary>Maior valor de um tipo de sensor num tipo de hardware (ex.: temperatura da CPU).</summary>
    public static float? Max(Computer pc, SensorType type, params HardwareType[] hw) =>
        All(pc).Where(x => x.S.SensorType == type && hw.Contains(x.Hw.HardwareType) && x.S.Value is > 0 and < 150)
            .Select(x => x.S.Value).DefaultIfEmpty(null).Max();

    public static string Kind(SensorType t) => t switch
    {
        SensorType.Temperature => "Temperatura",
        SensorType.Load => "Uso",
        SensorType.Clock => "Clock",
        SensorType.Voltage => "Tensão",
        SensorType.Fan => "Ventoinha",
        SensorType.Power => "Potência",
        SensorType.Control => "Controle de ventoinha",
        SensorType.Data or SensorType.SmallData => "Dados",
        SensorType.Throughput => "Taxa",
        SensorType.Level => "Nível",
        SensorType.Current => "Corrente",
        SensorType.Energy => "Energia",
        SensorType.Frequency => "Frequência",
        _ => t.ToString(),
    };

    public static int Order(SensorType t) => t switch
    {
        SensorType.Temperature => 0, SensorType.Load => 1, SensorType.Clock => 2, SensorType.Power => 3,
        SensorType.Fan => 4, SensorType.Control => 5, SensorType.Voltage => 6, _ => 9,
    };

    public static string Format(SensorType t, float? v)
    {
        if (v is null || float.IsNaN(v.Value)) return "—";
        float x = v.Value;
        return t switch
        {
            SensorType.Temperature => $"{x:0.0} °C",
            SensorType.Load or SensorType.Control or SensorType.Level => $"{x:0.0} %",
            SensorType.Clock => $"{x:0} MHz",
            SensorType.Voltage => $"{x:0.000} V",
            SensorType.Fan => $"{x:0} RPM",
            SensorType.Power => $"{x:0.0} W",
            SensorType.Data => $"{x:0.0} GB",
            SensorType.SmallData => $"{x:0} MB",
            SensorType.Throughput => Fmt.Bytes(x) + "/s",
            SensorType.Current => $"{x:0.00} A",
            SensorType.Energy => $"{x:0} mWh",
            SensorType.Frequency => $"{x:0} Hz",
            _ => $"{x:0.##}",
        };
    }

    sealed class UpdateVisitor : IVisitor
    {
        public void VisitComputer(IComputer computer) => computer.Traverse(this);
        public void VisitHardware(IHardware hardware)
        {
            hardware.Update();
            foreach (var sub in hardware.SubHardware) sub.Accept(this);
        }
        public void VisitSensor(ISensor sensor) { }
        public void VisitParameter(IParameter parameter) { }
    }
}
