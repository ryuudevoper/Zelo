using System.Diagnostics.Eventing.Reader;
using System.Xml.Linq;
using Zelo.Core;

namespace Zelo.Services;

public class BatteryInfo
{
    public string Name { get; init; } = "";
    public string Chemistry { get; init; } = "";
    public long Design { get; init; }
    public long Full { get; init; }
    public long Cycles { get; init; }
    public TimeSpan? RuntimeFull { get; init; }
    public TimeSpan? RuntimeDesign { get; init; }
    public List<(DateTime Day, long Full)> Capacity { get; init; } = [];
    public double Wear => Design > 0 ? Math.Max(0, 1 - (double)Full / Design) : 0;
}

public class WakeEvent
{
    public DateTime When { get; init; }
    public required string Source { get; init; }
    public string WhenText => When.ToString("dd/MM/yyyy HH:mm");
}

public class WakeDevice : Pick
{
    public required string Name { get; init; }
}

public class PowerRequest
{
    public required string Kind { get; init; }
    public required string Who { get; init; }
    public string Reason { get; init; } = "";
}

/// <summary>
/// Energia e bateria: desgaste da bateria pelo relatório oficial do Windows (powercfg /batteryreport),
/// o que acordou o PC, o que pode acordá-lo e o que está impedindo a suspensão.
/// </summary>
public static class Power
{
    public static async Task<BatteryInfo?> BatteryAsync()
    {
        var file = Path.Combine(Path.GetTempPath(), "zelo-bateria.xml");
        try
        {
            var (code, _) = await Sys.Run("powercfg.exe", $"/batteryreport /xml /output \"{file}\"", 60_000, encoding: Sys.Oem);
            if (code != 0 || !File.Exists(file)) return null;
            var doc = XDocument.Load(file);
            XNamespace ns = doc.Root!.GetDefaultNamespace();
            var b = doc.Descendants(ns + "Battery").FirstOrDefault();
            if (b == null) return null;
            long L(XElement? e, string n) => long.TryParse(e?.Element(ns + n)?.Value, out var v) ? v : 0;
            var hist = doc.Descendants(ns + "HistoryEntry")
                .Select(h => (Day: DateTime.TryParse((string?)h.Attribute("LocalStartDate") ?? (string?)h.Attribute("StartDate"), out var d) ? d : DateTime.MinValue,
                              Full: long.TryParse((string?)h.Attribute("FullChargeCapacity"), out var f) ? f : 0))
                .Where(h => h.Day != DateTime.MinValue && h.Full > 0).ToList();
            var est = doc.Descendants(ns + "RuntimeEstimates").FirstOrDefault();
            TimeSpan? Run(string node)
            {
                var v = est?.Element(ns + node)?.Element(ns + "ActiveRuntime")?.Value;
                try { return v is { Length: > 0 } ? System.Xml.XmlConvert.ToTimeSpan(v) : null; } catch { return null; }
            }
            return new BatteryInfo
            {
                Name = $"{b.Element(ns + "Manufacturer")?.Value} {b.Element(ns + "Id")?.Value}".Trim(),
                Chemistry = b.Element(ns + "Chemistry")?.Value switch { "LION" or "Li-I" => "íon de lítio", "LiP" => "polímero de lítio", var c => c ?? "" },
                Design = L(b, "DesignCapacity"), Full = L(b, "FullChargeCapacity"), Cycles = L(b, "CycleCount"),
                RuntimeFull = Run("FullChargeCapacity"), RuntimeDesign = Run("DesignCapacity"),
                Capacity = hist,
            };
        }
        catch (Exception e) { Log.Write("Bateria: " + e.Message); return null; }
        finally { try { File.Delete(file); } catch { } }
    }

    /// <summary>O que acordou o PC nos últimos dias (evento 1 do Power-Troubleshooter).</summary>
    public static List<WakeEvent> Wakes(int days = 14)
    {
        var list = new List<WakeEvent>();
        long ms = (long)TimeSpan.FromDays(days).TotalMilliseconds;
        var q = new EventLogQuery("System", PathType.LogName,
            $"*[System[Provider[@Name='Microsoft-Windows-Power-Troubleshooter'] and EventID=1 and TimeCreated[timediff(@SystemTime) <= {ms}]]]") { ReverseDirection = true };
        try
        {
            using var r = new EventLogReader(q);
            while (r.ReadEvent() is { } e && list.Count < 100)
                using (e)
                {
                    string text = "";
                    try { text = e.FormatDescription() ?? ""; } catch { }
                    // A última linha é "Origem da Ativação: ..." (ou "Wake Source: ..." em inglês).
                    var line = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                        .LastOrDefault(l => l.Contains(':')) ?? "";
                    var src = line.Contains(':') ? line[(line.IndexOf(':') + 1)..].Trim() : "";
                    list.Add(new WakeEvent { When = e.TimeCreated ?? DateTime.MinValue, Source = Explain(src) });
                }
        }
        catch (Exception ex) { Log.Write("Ativações: " + ex.Message); }
        return list;
    }

    static string Explain(string s)
    {
        if (s.Length == 0) return "Não informado";
        if (s.Contains("Power Button", StringComparison.OrdinalIgnoreCase) || s.Contains("Botão", StringComparison.OrdinalIgnoreCase)) return "Botão de energia";
        if (s.Contains("Timer", StringComparison.OrdinalIgnoreCase) || s.Contains("Temporizador", StringComparison.OrdinalIgnoreCase)) return s + " (tarefa agendada)";
        return s;
    }

    public static async Task<List<WakeDevice>> WakeArmedAsync()
    {
        var (_, o) = await Sys.Run("powercfg.exe", "/devicequery wake_armed", 20_000, encoding: Sys.Oem);
        return o.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(l => l.Length > 0 && !l.Equals("NONE", StringComparison.OrdinalIgnoreCase) && !l.StartsWith("Nenhum", StringComparison.OrdinalIgnoreCase))
            .Select(l => new WakeDevice { Name = l }).ToList();
    }

    /// <summary>Impede o aparelho de acordar o PC. Registrado; desfaz com <see cref="AllowWake"/>.</summary>
    public static async Task<bool> BlockWake(string device)
    {
        var (code, o) = await Sys.Run("powercfg.exe", $"/devicedisablewake \"{device}\"", 20_000, encoding: Sys.Oem);
        Log.Write($"Ativação bloqueada para \"{device}\": código {code} {o.Trim()}");
        if (code == 0)
        {
            var list = Store.Load<List<string>>("ativacao-bloqueada.json");
            if (!list.Contains(device)) list.Add(device);
            Store.Save("ativacao-bloqueada.json", list);
        }
        return code == 0;
    }

    public static List<string> Blocked() => Store.Load<List<string>>("ativacao-bloqueada.json");

    public static async Task<bool> AllowWake(string device)
    {
        var (code, o) = await Sys.Run("powercfg.exe", $"/deviceenablewake \"{device}\"", 20_000, encoding: Sys.Oem);
        Log.Write($"Ativação liberada para \"{device}\": código {code} {o.Trim()}");
        if (code == 0) Store.Save("ativacao-bloqueada.json", Blocked().Where(d => d != device).ToList());
        return code == 0;
    }

    /// <summary>Programas e drivers que estão impedindo a tela de apagar ou o PC de suspender (precisa de administrador).</summary>
    public static async Task<List<PowerRequest>> RequestsAsync()
    {
        var list = new List<PowerRequest>();
        if (!Sys.IsAdmin) return list;
        var (_, o) = await Sys.Run("powercfg.exe", "/requests", 20_000, encoding: Sys.Oem);
        string section = "";
        PowerRequest? last = null;
        foreach (var raw in o.Split('\n'))
        {
            var l = raw.Trim();
            if (l.Length == 0) { last = null; continue; }
            if (l.EndsWith(':') && l == l.ToUpperInvariant()) { section = l.TrimEnd(':'); last = null; continue; }
            if (l.StartsWith('['))
            {
                var who = l[(l.IndexOf(']') + 1)..].Trim();
                last = new PowerRequest { Kind = SectionName(section), Who = Path.GetFileName(who.Replace("\\Device\\HarddiskVolume", "\\")) is { Length: > 0 } n ? n : who };
                list.Add(last);
            }
            else if (last != null && last.Reason.Length == 0)
            {
                list[^1] = new PowerRequest { Kind = last.Kind, Who = last.Who, Reason = l };
                last = list[^1];
            }
        }
        return list;
    }

    static string SectionName(string s) => s.ToUpperInvariant() switch
    {
        "DISPLAY" or "VÍDEO" or "VIDEO" or "EXIBIÇÃO" or "TELA" => "Mantém a tela ligada",
        "SYSTEM" or "SISTEMA" => "Impede a suspensão",
        "AWAYMODE" => "Modo ausente",
        "EXECUTION" or "EXECUÇÃO" => "Mantém rodando",
        "PERFBOOST" => "Aumento de desempenho",
        "ACTIVELOCKSCREEN" => "Tela de bloqueio ativa",
        _ => s,
    };

    public static async Task<string> PlanAsync()
    {
        var (_, o) = await Sys.Run("powercfg.exe", "/getactivescheme", 10_000, encoding: Sys.Oem);
        int a = o.LastIndexOf('('), b = o.LastIndexOf(')');
        return a >= 0 && b > a ? o[(a + 1)..b] : "—";
    }
}
