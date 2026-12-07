using LibreHardwareMonitor.Hardware;
using Zelo.Core;

namespace Zelo.Services;

public class CurvePoint : Bindable
{
    int _temp, _pct;
    public int Temp { get => _temp; set => Set(ref _temp, Math.Clamp(value, 0, 110)); }
    public int Percent { get => _pct; set => Set(ref _pct, Math.Clamp(value, 0, 100)); }
}

public class FanCurve
{
    public List<CurvePoint> Points { get; set; } = [];

    public static FanCurve Default() => new()
    {
        Points =
        [
            new() { Temp = 35, Percent = 30 }, new() { Temp = 50, Percent = 40 }, new() { Temp = 65, Percent = 60 },
            new() { Temp = 75, Percent = 80 }, new() { Temp = 85, Percent = 100 },
        ],
    };

    /// <summary>Velocidade (%) para uma temperatura, ligando os pontos por retas.</summary>
    public double Eval(double temp)
    {
        var p = Points.OrderBy(x => x.Temp).ToList();
        if (p.Count == 0) return 100;
        if (temp <= p[0].Temp) return p[0].Percent;
        for (int i = 1; i < p.Count; i++)
            if (temp <= p[i].Temp)
                return p[i - 1].Percent + (p[i].Percent - p[i - 1].Percent) * (temp - p[i - 1].Temp) / Math.Max(1, p[i].Temp - p[i - 1].Temp);
        return p[^1].Percent;
    }
}

public class FanSettings
{
    public FanCurve Gpu { get; set; } = FanCurve.Default();
    public FanCurve Board { get; set; } = FanCurve.Default();
    /// <summary>Identificadores dos controles que o usuário pediu para o Zelo comandar.</summary>
    public List<string> Enabled { get; set; } = [];
}

public class FanTarget : Bindable
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Hardware { get; init; }
    public bool IsGpu { get; init; }
    internal IControl Control { get; init; } = null!;

    bool _on;
    string _now = "—", _temp = "—";
    public bool On { get => _on; set => Set(ref _on, value); }
    public string Now { get => _now; set => Set(ref _now, value); }
    public string TempText { get => _temp; set => Set(ref _temp, value); }
    public string CurveName => IsGpu ? "curva da placa de vídeo" : "curva do gabinete/CPU";
    internal double Applied { get; set; } = -1;
}

/// <summary>
/// Curva de ventoinha com travas de segurança, usando os controles que a LibreHardwareMonitor expõe
/// (placa de vídeo e, com o driver PawnIO, as ventoinhas da placa-mãe).
/// Travas: acima de 80 °C nunca abaixo de 70%; acima de 88 °C sempre 100%; sem leitura de temperatura,
/// devolve o controle ao automático. Ao fechar o Zelo (ou se ele travar e o Windows fechar), volta ao automático.
/// </summary>
public static class FanControl
{
    const string File = "ventoinhas.json";
    public static FanSettings Settings { get; } = Store.Load<FanSettings>(File);
    public static void Save() => Store.Save(File, Settings);

    static readonly List<FanTarget> Targets = [];
    static System.Windows.Threading.DispatcherTimer? _timer;

    public static async Task<List<FanTarget>> Discover()
    {
        var pc = await SensorHub.UpdateAsync();
        Targets.Clear();
        foreach (var (hw, s) in SensorHub.All(pc))
        {
            if (s.SensorType != SensorType.Control || s.Control == null) continue;
            var id = s.Identifier.ToString();
            Targets.Add(new FanTarget
            {
                Id = id, Name = s.Name, Hardware = hw.Name, Control = s.Control,
                IsGpu = hw.HardwareType is HardwareType.GpuAmd or HardwareType.GpuNvidia or HardwareType.GpuIntel,
                On = Settings.Enabled.Contains(id),
            });
        }
        EnsureLoop();
        return Targets;
    }

    public static void SetEnabled(FanTarget t, bool on)
    {
        t.On = on;
        Settings.Enabled.Remove(t.Id);
        if (on) Settings.Enabled.Add(t.Id);
        else Release(t);
        Save();
        Log.Write($"Ventoinha {t.Hardware} / {t.Name}: {(on ? "curva do Zelo" : "automático")}");
    }

    static void EnsureLoop()
    {
        if (_timer != null) return;
        _timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        _timer.Tick += async (_, _) => await Tick();
        _timer.Start();
        AppDomain.CurrentDomain.ProcessExit += (_, _) => ReleaseAll();
        System.Windows.Application.Current.Exit += (_, _) => ReleaseAll();
    }

    /// <summary>Velocidade final depois das travas de segurança.</summary>
    public static double Safe(double curve, double temp)
    {
        double v = curve;
        if (temp >= 88) v = 100;
        else if (temp >= 80) v = Math.Max(v, 70);
        else if (temp >= 50) v = Math.Max(v, 25);
        return Math.Clamp(v, 0, 100);
    }

    static async Task Tick()
    {
        if (!Targets.Any(t => t.On)) { UpdateReadings(await SensorHub.UpdateAsync()); return; }
        var pc = await SensorHub.UpdateAsync();
        UpdateReadings(pc);
        var gpuTemp = SensorHub.Max(pc, SensorType.Temperature, HardwareType.GpuAmd, HardwareType.GpuNvidia, HardwareType.GpuIntel);
        var cpuTemp = SensorHub.Max(pc, SensorType.Temperature, HardwareType.Cpu);
        foreach (var t in Targets.Where(t => t.On))
        {
            var temp = t.IsGpu ? gpuTemp : cpuTemp;
            if (temp is not float c) { Release(t); t.Now = "automático (sem temperatura)"; continue; }
            double want = Safe((t.IsGpu ? Settings.Gpu : Settings.Board).Eval(c), c);
            // Sobe na hora; desce devagar (5% por passo) para a ventoinha não ficar "respirando".
            double v = t.Applied < 0 || want >= t.Applied ? want : Math.Max(want, t.Applied - 5);
            v = Math.Clamp(v, t.Control.MinSoftwareValue, t.Control.MaxSoftwareValue);
            try { t.Control.SetSoftware((float)v); t.Applied = v; }
            catch (Exception e) { Log.Write($"Ventoinha {t.Name}: {e.Message}"); Release(t); }
        }
    }

    static void UpdateReadings(Computer pc)
    {
        var all = SensorHub.All(pc).ToList();
        foreach (var t in Targets)
        {
            var ctl = all.FirstOrDefault(x => x.S.Identifier.ToString() == t.Id).S;
            var hwName = t.Hardware;
            var rpm = all.FirstOrDefault(x => x.Hw.Name == hwName && x.S.SensorType == SensorType.Fan).S?.Value;
            var temp = all.Where(x => x.Hw.Name == hwName && x.S.SensorType == SensorType.Temperature).Select(x => x.S.Value).FirstOrDefault();
            t.Now = $"{(ctl?.Value is float p ? $"{p:0}%" : "—")}{(rpm is float r ? $" · {r:0} RPM" : "")}" + (t.On ? "" : " (automático)");
            t.TempText = temp is float c ? $"{c:0} °C" : "—";
        }
    }

    static void Release(FanTarget t)
    {
        try { t.Control.SetDefault(); } catch { }
        t.Applied = -1;
    }

    public static void ReleaseAll()
    {
        foreach (var t in Targets) Release(t);
    }

    /// <summary>100% por 5 s e volta: confirma que o controle funciona nessa ventoinha.</summary>
    public static async Task Test(FanTarget t)
    {
        bool wasOn = t.On;
        t.On = false;
        try
        {
            t.Control.SetSoftware(100);
            await Task.Delay(5000);
        }
        finally
        {
            Release(t);
            t.On = wasOn;
        }
    }
}
