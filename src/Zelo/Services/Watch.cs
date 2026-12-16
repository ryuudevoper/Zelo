using System.Globalization;
using LibreHardwareMonitor.Hardware;
using Zelo.Core;

namespace Zelo.Services;

/// <summary>Uma leitura do histórico. Valores ausentes ficam null (sensor indisponível).</summary>
public record Sample(DateTime Time, float? CpuTemp, float? GpuTemp, float? CpuLoad, float? GpuLoad, float? RamPct, float? SysFreePct);

/// <summary>Estado do vigia: quando cada aviso foi mostrado pela última vez, para não repetir.</summary>
public class WatchState
{
    public Dictionary<string, DateTime> LastAlert { get; set; } = [];
    public int HotStreakCpu { get; set; }
    public int HotStreakGpu { get; set; }
}

/// <summary>
/// Histórico e avisos. Guarda uma leitura por minuto (com o Zelo aberto) ou a cada 15 minutos
/// (tarefa agendada "--vigia") em arquivos CSV por dia, na pasta de dados. Apaga o que passa de 30 dias.
/// Nada sai do PC. Avisa no canto da tela quando algo passa do limite, no máximo uma vez a cada 6 horas por assunto.
/// </summary>
public static class Watch
{
    public const string Arg = "--vigia";
    const string TaskName = @"Zelo\Vigia";
    const string StateFile = "vigia.json";
    static readonly string Dir = Paths.In("historico");
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // Limites. Ficam de propósito acima do que é normal em jogo, para não avisar à toa.
    public const float CpuHot = 95, GpuHot = 90, SysFreeLow = 5;

    public static async Task<Sample> TakeAsync()
    {
        float? cpuT = null, gpuT = null, cpuL = null, gpuL = null;
        try
        {
            var pc = await SensorHub.UpdateAsync();
            cpuT = SensorHub.Max(pc, SensorType.Temperature, HardwareType.Cpu);
            gpuT = SensorHub.Max(pc, SensorType.Temperature, HardwareType.GpuNvidia, HardwareType.GpuAmd, HardwareType.GpuIntel);
            cpuL = Load(pc, HardwareType.Cpu, "CPU Total");
            gpuL = Load(pc, null, "GPU Core", HardwareType.GpuNvidia, HardwareType.GpuAmd, HardwareType.GpuIntel);
        }
        catch (Exception e) { Log.Write("Vigia/sensores: " + e.Message); }

        float? ram = null, free = null;
        try
        {
            var m = new Native.MemoryStatus();
            if (Native.GlobalMemoryStatusEx(m)) ram = m.dwMemoryLoad;
        }
        catch { }
        try
        {
            var d = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!);
            free = (float)(100.0 * d.AvailableFreeSpace / d.TotalSize);
        }
        catch { }
        return new Sample(DateTime.Now, cpuT, gpuT, cpuL, gpuL, ram, free);
    }

    static float? Load(Computer pc, HardwareType? only, string name, params HardwareType[] hw)
    {
        var types = only is HardwareType t ? [t] : hw;
        return SensorHub.All(pc).Where(x => x.S.SensorType == SensorType.Load && types.Contains(x.Hw.HardwareType) && x.S.Name == name)
            .Select(x => x.S.Value).FirstOrDefault();
    }

    public static void Append(Sample s)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            var file = Path.Combine(Dir, s.Time.ToString("yyyy-MM-dd") + ".csv");
            if (!File.Exists(file))
            {
                File.WriteAllText(file, "hora;cpu_temp;gpu_temp;cpu_uso;gpu_uso;ram_uso;livre_sistema\n");
                Trend.Update(); // dia novo: guarda o resumo dos dias anteriores antes que o histórico de 30 dias os apague
            }
            static string F(float? v) => v is float x ? x.ToString("0.#", Inv) : "";
            File.AppendAllText(file, $"{s.Time:HH:mm:ss};{F(s.CpuTemp)};{F(s.GpuTemp)};{F(s.CpuLoad)};{F(s.GpuLoad)};{F(s.RamPct)};{F(s.SysFreePct)}\n");
            foreach (var old in Directory.GetFiles(Dir, "*.csv"))
                if (DateTime.TryParseExact(Path.GetFileNameWithoutExtension(old), "yyyy-MM-dd", Inv, DateTimeStyles.None, out var day) && day < DateTime.Today.AddDays(-30))
                    File.Delete(old);
        }
        catch (Exception e) { Log.Write("Vigia/gravar: " + e.Message); }
    }

    public static List<Sample> Load(TimeSpan span)
    {
        var from = DateTime.Now - span;
        var list = new List<Sample>();
        if (!Directory.Exists(Dir)) return list;
        for (var day = from.Date; day <= DateTime.Today; day = day.AddDays(1))
        {
            var file = Path.Combine(Dir, day.ToString("yyyy-MM-dd") + ".csv");
            if (!File.Exists(file)) continue;
            foreach (var line in File.ReadLines(file).Skip(1))
            {
                var p = line.Split(';');
                if (p.Length < 7 || !TimeSpan.TryParse(p[0], Inv, out var t)) continue;
                var when = day + t;
                if (when < from) continue;
                static float? F(string s) => float.TryParse(s, NumberStyles.Float, Inv, out var v) ? v : null;
                list.Add(new Sample(when, F(p[1]), F(p[2]), F(p[3]), F(p[4]), F(p[5]), F(p[6])));
            }
        }
        return list;
    }

    /// <summary>Confere os limites e devolve os avisos a mostrar agora (já respeitando o intervalo de 6 h).</summary>
    public static List<(string Title, string Body)> Check(Sample s, bool includeDiskHealth)
    {
        var st = Store.Load<WatchState>(StateFile);
        var alerts = new List<(string Key, string Title, string Body)>();

        // Temperatura: só avisa se ficou alta em duas leituras seguidas (um pico curto é normal).
        st.HotStreakCpu = s.CpuTemp >= CpuHot ? st.HotStreakCpu + 1 : 0;
        st.HotStreakGpu = s.GpuTemp >= GpuHot ? st.HotStreakGpu + 1 : 0;
        if (st.HotStreakCpu >= 2)
            alerts.Add(("cpu", $"Processador a {s.CpuTemp:0} °C", "Está quente demais e vai perder desempenho para se proteger. Confira a poeira, o cooler e a pasta térmica."));
        if (st.HotStreakGpu >= 2)
            alerts.Add(("gpu", $"Placa de vídeo a {s.GpuTemp:0} °C", "Está quente demais. Confira as ventoinhas da placa e o fluxo de ar do gabinete."));
        if (s.SysFreePct is float f && f < SysFreeLow)
            alerts.Add(("disk", "Disco do sistema quase cheio", $"Só {f:0.#}% livres. O Windows fica lento e atualizações podem falhar. Use a Limpeza ou o Espaço em disco do Zelo."));

        // Avisar antes: o disco do sistema vai encher em até uma semana no ritmo atual.
        if (s.SysFreePct is float fr && fr >= SysFreeLow && Trend.DiskForecast(Trend.Days(), fr, DateTime.Today) is { DaysLeft: <= 7 } fc)
            alerts.Add(("diskfill", "O disco do sistema vai encher em breve", $"No ritmo das últimas semanas, ele enche em cerca de {Math.Max(1, fc.DaysLeft)} dia(s). Veja o que está crescendo na página Espaço em disco do Zelo."));

        if (includeDiskHealth)
            foreach (var d in Sys.Wmi("SELECT FriendlyName,HealthStatus FROM MSFT_PhysicalDisk", @"root\Microsoft\Windows\Storage"))
            {
                // 0 = saudável, 1 = atenção, 2 = com problema
                if (d.L("HealthStatus") is 1 or 2)
                    alerts.Add(("health:" + d.S("FriendlyName"), "Disco com problema", $"O Windows marcou \"{d.S("FriendlyName")}\" como {(d.L("HealthStatus") == 2 ? "com falha" : "em risco")}. Faça cópia de segurança dos seus arquivos agora."));
            }

        var now = DateTime.Now;
        var show = new List<(string, string)>();
        foreach (var (key, title, body) in alerts)
        {
            if (st.LastAlert.TryGetValue(key, out var last) && now - last < TimeSpan.FromHours(6)) continue;
            st.LastAlert[key] = now;
            show.Add((title, body));
            Log.Write($"Aviso: {title}");
        }
        Store.Save(StateFile, st);
        return show;
    }

    // ---------- Tarefa agendada ----------

    public static async Task<bool> IsScheduled() => (await Sys.Run("schtasks.exe", $"/Query /TN \"{TaskName}\"", 15_000)).Code == 0;

    public static async Task<string?> Schedule()
    {
        var exe = Environment.ProcessPath ?? "";
        var (code, o) = await Sys.Run("schtasks.exe",
            $"/Create /F /TN \"{TaskName}\" /TR \"\\\"{exe}\\\" {Arg}\" /SC MINUTE /MO 15 /RL HIGHEST", 20_000);
        Log.Write($"Vigia agendado: código {code}");
        return code == 0 ? null : "O Windows não criou a tarefa (precisa de administrador): " + o.Trim();
    }

    public static async Task Unschedule()
    {
        await Sys.Run("schtasks.exe", $"/Delete /F /TN \"{TaskName}\"", 15_000);
        Log.Write("Vigia removido");
    }
}
