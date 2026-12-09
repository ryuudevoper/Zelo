using System.Diagnostics.Eventing.Reader;
using System.Xml.Linq;
using Zelo.Core;

namespace Zelo.Services;

/// <summary>Uma inicialização: segundos até a área de trabalho e até o PC ficar pronto para uso.</summary>
public record BootRecord(DateTime When, double DesktopSec, double ReadySec)
{
    public string WhenText => When.ToString("g", Loc.Culture);
    public string DesktopText => Fmt.Seconds(DesktopSec);
    public string ReadyText => Fmt.Seconds(ReadySec);
}

/// <summary>O que atrasou as inicializações: quanto atrasou no total, em quantas vezes e o tipo.</summary>
public record BootDelay(string Name, string Kind, double DelaySec, int Times)
{
    public string DelayText => Fmt.Seconds(DelaySec);
    public double Share { get; init; }
    public double BarWidth => Math.Max(4, Share * 240);
}

public record BootReport(List<BootRecord> Boots, List<BootDelay> Delays, bool NoAccess)
{
    public double? AverageDesktop => Boots.Count == 0 ? null : Boots.Take(5).Average(b => b.DesktopSec);
}

/// <summary>
/// Tempo de inicialização registrado pelo próprio Windows (log Diagnostics-Performance).
/// Evento 100 = uma inicialização; 101 programa, 102 driver, 103 serviço e 109 dispositivo que a deixaram mais lenta.
/// Esse log só pode ser lido como administrador.
/// </summary>
public static class Boot
{
    const string LogName = "Microsoft-Windows-Diagnostics-Performance/Operational";

    public record Raw(int Id, DateTime When, Dictionary<string, string> Data);

    public static BootReport Read(int days = 60)
    {
        var raws = new List<Raw>();
        try
        {
            var query = new EventLogQuery(LogName, PathType.LogName,
                $"*[System[(EventID=100 or EventID=101 or EventID=102 or EventID=103 or EventID=109) and TimeCreated[timediff(@SystemTime) <= {(long)days * 86_400_000}]]]")
            { ReverseDirection = true };
            using var reader = new EventLogReader(query);
            for (var e = reader.ReadEvent(); e != null; e = reader.ReadEvent())
                using (e)
                {
                    var ns = XNamespace.Get("http://schemas.microsoft.com/win/2004/08/events/event");
                    var data = XDocument.Parse(e.ToXml()).Descendants(ns + "Data")
                        .Where(d => d.Attribute("Name") != null)
                        .GroupBy(d => d.Attribute("Name")!.Value)
                        .ToDictionary(g => g.Key, g => g.First().Value);
                    raws.Add(new Raw(e.Id, e.TimeCreated ?? DateTime.MinValue, data));
                }
        }
        catch (UnauthorizedAccessException) { return new([], [], true); }
        catch (EventLogException e) when (e is EventLogNotFoundException || e.Message.Contains("acess", StringComparison.OrdinalIgnoreCase) || e.HResult == 5)
        {
            return new([], [], e is not EventLogNotFoundException);
        }
        catch (Exception e) { Log.Write("Inicialização: " + e.Message); return new([], [], false); }
        return Summarize(raws);
    }

    /// <summary>Monta o resumo a partir dos eventos (separado da leitura para poder ser testado).</summary>
    public static BootReport Summarize(IEnumerable<Raw> raws)
    {
        var list = raws.ToList();
        static double Ms(Dictionary<string, string> d, string key) =>
            d.TryGetValue(key, out var v) && double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var x) ? x : 0;

        var boots = list.Where(r => r.Id == 100)
            .Select(r => new BootRecord(r.When, Ms(r.Data, "MainPathBootTime") / 1000, Ms(r.Data, "BootTime") / 1000))
            .Where(b => b.DesktopSec > 0)
            .OrderByDescending(b => b.When)
            .ToList();

        var delays = list.Where(r => r.Id is 101 or 102 or 103 or 109)
            .Select(r =>
            {
                string name = r.Data.GetValueOrDefault("FriendlyName") is { Length: > 0 } f ? f : r.Data.GetValueOrDefault("Name") ?? "";
                double sec = Ms(r.Data, "DegradationTime") / 1000;
                string kind = r.Id switch { 101 => "Programa", 102 => "Driver", 103 => "Serviço", _ => "Dispositivo" };
                return (Name: name.Trim(), Kind: kind, Sec: sec);
            })
            .Where(x => x.Name.Length > 0 && x.Sec > 0)
            .GroupBy(x => (x.Name, x.Kind))
            .Select(g => new BootDelay(g.Key.Name, g.Key.Kind, g.Sum(x => x.Sec), g.Count()))
            .OrderByDescending(d => d.DelaySec)
            .Take(8)
            .ToList();

        double top = delays.Count > 0 ? delays[0].DelaySec : 0;
        delays = delays.Select(d => d with { Share = top > 0 ? d.DelaySec / top : 0 }).ToList();
        return new BootReport(boots, delays, false);
    }
}
