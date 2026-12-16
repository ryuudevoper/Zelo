using System.Globalization;
using System.IO;
using Zelo.Core;

namespace Zelo.Services;

/// <summary>Resumo de um dia: temperatura típica em repouso (mediana com pouco uso) e % livre do disco do sistema.</summary>
public record DayIdle(DateTime Day, float? Cpu, float? Gpu, float? Free = null);

/// <summary>
/// Tendência da temperatura em repouso ao longo dos meses. O histórico detalhado guarda só 30 dias,
/// então cada dia vira uma linha num resumo que fica por 2 anos. Se o PC esquenta parado mais do que
/// esquentava antes, a causa costuma ser poeira, pasta térmica seca ou ventoinha fraca.
/// </summary>
public static class Trend
{
    static readonly string File_ = Paths.In("temperatura-em-repouso.csv");
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    const float CpuIdleLoad = 15, GpuIdleLoad = 10;
    const int MinSamples = 12;
    public const float Rise = 8;

    /// <summary>Mediana das temperaturas com pouco uso; null se houver poucas amostras.</summary>
    public static DayIdle Summarize(DateTime day, IEnumerable<Sample> samples)
    {
        var list = samples.ToList();
        static float? Median(List<float> v) { if (v.Count < MinSamples) return null; v.Sort(); return v[v.Count / 2]; }
        var cpu = list.Where(s => s.CpuTemp is > 0 && s.CpuLoad is < CpuIdleLoad).Select(s => s.CpuTemp!.Value).ToList();
        var gpu = list.Where(s => s.GpuTemp is > 0 && s.GpuLoad is < GpuIdleLoad).Select(s => s.GpuTemp!.Value).ToList();
        var free = list.Where(s => s.SysFreePct != null).Select(s => s.SysFreePct!.Value).OrderBy(x => x).ToList();
        return new DayIdle(day.Date, Median(cpu), Median(gpu), free.Count >= 4 ? free[free.Count / 2] : null);
    }

    /// <summary>Acrescenta ao resumo os dias completos do histórico que ainda não estão nele.</summary>
    public static List<DayIdle> Update()
    {
        var days = Load();
        try
        {
            var known = days.Select(d => d.Day).ToHashSet();
            var all = Watch.Load(TimeSpan.FromDays(31));
            var added = all.Where(s => s.Time.Date < DateTime.Today && !known.Contains(s.Time.Date))
                .GroupBy(s => s.Time.Date)
                .Select(g => Summarize(g.Key, g))
                .Where(d => d.Cpu != null || d.Gpu != null || d.Free != null)
                .ToList();
            if (added.Count == 0) return days;
            days = days.Concat(added).Where(d => d.Day >= DateTime.Today.AddYears(-2)).OrderBy(d => d.Day).ToList();
            static string F(float? v) => v is float x ? x.ToString("0.#", Inv) : "";
            File.WriteAllLines(File_, new[] { "dia;cpu_repouso;gpu_repouso;livre_sistema" }
                .Concat(days.Select(d => $"{d.Day:yyyy-MM-dd};{F(d.Cpu)};{F(d.Gpu)};{F(d.Free)}")));
        }
        catch (Exception e) { Log.Write("Tendência: " + e.Message); }
        return days;
    }

    /// <summary>O resumo diário guardado, sem atualizar (leitura rápida para o vigia).</summary>
    public static List<DayIdle> Days() => Load();

    static List<DayIdle> Load()
    {
        var list = new List<DayIdle>();
        if (!File.Exists(File_)) return list;
        foreach (var line in File.ReadLines(File_).Skip(1))
        {
            var p = line.Split(';');
            if (p.Length < 3 || !DateTime.TryParseExact(p[0], "yyyy-MM-dd", Inv, DateTimeStyles.None, out var day)) continue;
            static float? F(string s) => float.TryParse(s, NumberStyles.Float, Inv, out var v) ? v : null;
            list.Add(new DayIdle(day, F(p[1]), F(p[2]), p.Length > 3 ? F(p[3]) : null));
        }
        return list;
    }

    /// <summary>
    /// Compara os últimos 7 dias com os primeiros 14 dias guardados. Só responde com pelo menos 45 dias
    /// entre um e outro, para não confundir com um dia mais quente. Devolve (peça, antes, agora, desde quando).
    /// </summary>
    public static List<(string Part, float Before, float Now, DateTime Since)> Rises(List<DayIdle> days, DateTime today)
    {
        var result = new List<(string, float, float, DateTime)>();
        if (days.Count == 0) return result;
        var first = days.Min(d => d.Day);
        var recent = days.Where(d => d.Day > today.AddDays(-8)).ToList();
        var baseline = days.Where(d => d.Day < first.AddDays(14)).ToList();
        if ((today - first).TotalDays < 45) return result;
        static float? Median(IEnumerable<float?> v) { var l = v.Where(x => x != null).Select(x => x!.Value).OrderBy(x => x).ToList(); return l.Count < 3 ? null : l[l.Count / 2]; }
        foreach (var (part, pick) in new (string, Func<DayIdle, float?>)[] { ("Processador", d => d.Cpu), ("Placa de vídeo", d => d.Gpu) })
        {
            float? before = Median(baseline.Select(pick)), now = Median(recent.Select(pick));
            if (before is float b && now is float n && n - b >= Rise) result.Add((part, b, n, first));
        }
        return result;
    }

    /// <summary>
    /// Previsão do disco do sistema: pelo ritmo das últimas 3 semanas, em quantos dias o espaço livre chega a 2%.
    /// Precisa de pelo menos 7 dias com medida. Null quando o disco não está enchendo ou falta histórico.
    /// </summary>
    public static (int DaysLeft, double PctPerDay, float From, DateTime Since)? DiskForecast(List<DayIdle> days, float freeNow, DateTime today)
    {
        var pts = days.Where(d => d.Free != null && d.Day > today.AddDays(-22)).OrderBy(d => d.Day).ToList();
        if (pts.Count < 7 || (pts[^1].Day - pts[0].Day).TotalDays < 6) return null;
        double mx = pts.Average(d => (d.Day - today).TotalDays), my = pts.Average(d => (double)d.Free!.Value);
        double sxy = pts.Sum(d => ((d.Day - today).TotalDays - mx) * (d.Free!.Value - my));
        double sxx = pts.Sum(d => Math.Pow((d.Day - today).TotalDays - mx, 2));
        if (sxx == 0) return null;
        double slope = sxy / sxx; // % livre por dia (negativo = enchendo)
        if (slope > -0.05 || freeNow <= 2) return null;
        int left = (int)Math.Floor((freeNow - 2) / -slope);
        return (left, -slope, pts[0].Free!.Value, pts[0].Day);
    }
}
