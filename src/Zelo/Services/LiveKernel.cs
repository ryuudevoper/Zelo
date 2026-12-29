using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.Text.RegularExpressions;
using Zelo.Core;

namespace Zelo.Services;

/// <summary>
/// Falhas que o Windows registra sem tela azul, como "LiveKernelEvent" no Monitor de Confiabilidade.
/// A maioria vem da placa de vídeo: o driver trava, o Windows reinicia a imagem e grava um arquivo em
/// C:\Windows\LiveKernelReports. O código (141, 117, 1A8...) é o que se pesquisa para achar a causa.
/// O mesmo episódio costuma ser relatado várias vezes, e uma tela preta gera vários códigos juntos;
/// por isso os registros são agrupados pelo horário do arquivo.
/// </summary>
public static class LiveKernel
{
    public record Raw(DateTime Reported, string Code, string File);

    static readonly Dictionary<string, (string Name, string Meaning, bool Video)> Codes = new()
    {
        ["117"] = ("VIDEO_TDR_TIMEOUT_DETECTED", "O driver de vídeo parou de responder e o Windows o reiniciou.", true),
        ["141"] = ("VIDEO_ENGINE_TIMEOUT_DETECTED", "Uma parte da placa de vídeo travou e o Windows a reiniciou.", true),
        ["1A8"] = ("VIDEO_DXGKRNL_BLACK_SCREEN_LIVEDUMP", "A tela ficou preta e o Windows guardou o estado do sistema gráfico.", true),
        ["1B8"] = ("VIDEO_MINIPORT_BLACK_SCREEN_LIVEDUMP", "A tela ficou preta e o Windows guardou o estado do driver de vídeo.", true),
        ["190"] = ("WIN32K_CRITICAL_FAILURE_LIVEDUMP", "A parte do Windows que desenha as janelas teve uma falha grave e se recuperou.", true),
        ["193"] = ("VIDEO_DXGKRNL_LIVEDUMP", "O sistema gráfico do Windows guardou um registro para diagnóstico.", true),
        ["144"] = ("BUGCODE_USB3_DRIVER", "O controlador USB 3 teve uma falha.", false),
        ["161"] = ("LIVE_SYSTEM_DUMP", "Registro do estado do sistema pedido por um programa ou pelo Windows.", false),
    };

    public static string Name(string code) => Codes.TryGetValue(code, out var c) ? c.Name : "";

    public static List<CrashEvent> Read(int days)
    {
        var raws = new List<Raw>();
        long ms = (long)TimeSpan.FromDays(days).TotalMilliseconds;
        var q = new EventLogQuery("Application", PathType.LogName,
            $"*[System[Provider[@Name='Windows Error Reporting'] and EventID=1001 and TimeCreated[timediff(@SystemTime) <= {ms}]]]") { ReverseDirection = true };
        try
        {
            using var r = new EventLogReader(q);
            while (r.ReadEvent() is { } e)
                using (e)
                {
                    string P(int i) { try { return i < e.Properties.Count ? e.Properties[i].Value?.ToString() ?? "" : ""; } catch { return ""; } }
                    if (P(2) != "LiveKernelEvent") continue;
                    string file = P(15).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? "";
                    raws.Add(new Raw(e.TimeCreated ?? DateTime.MinValue, P(5), file));
                }
        }
        catch (Exception ex) { Log.Write("Falhas/LiveKernel: " + ex.Message); }
        // O Windows às vezes registra só agora uma falha antiga: vale a data em que ela aconteceu.
        var since = DateTime.Now.AddDays(-days);
        return Group(raws).Where(e => e.When >= since).ToList();
    }

    /// <summary>Hora real do problema, tirada do nome do arquivo (WATCHDOG-20261215-0019.dmp).</summary>
    public static DateTime? FileTime(string file)
    {
        var m = Regex.Match(file, @"-(\d{8})-(\d{4})\.dmp", RegexOptions.IgnoreCase);
        return m.Success && DateTime.TryParseExact(m.Groups[1].Value + m.Groups[2].Value, "yyyyMMddHHmm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : null;
    }

    public static List<CrashEvent> Group(IEnumerable<Raw> raws)
    {
        var list = new List<CrashEvent>();
        var groups = raws
            .Where(r => r.Code.Length > 0)
            .Select(r => (When: FileTime(r.File) ?? r.Reported, Code: r.Code.Trim().ToUpperInvariant().TrimStart('0')))
            .Where(r => r.When != DateTime.MinValue && r.Code.Length > 0)
            .GroupBy(r => new DateTime(r.When.Year, r.When.Month, r.When.Day, r.When.Hour, r.When.Minute, 0));
        foreach (var g in groups)
        {
            var codes = g.Select(x => x.Code).Distinct().OrderBy(c => c == "117" || c == "141" ? 0 : 1).ThenBy(c => c).ToList();
            bool video = codes.Any(c => Codes.TryGetValue(c, out var k) && k.Video);
            string title = codes.Any(c => c is "117" or "141") ? "A placa de vídeo travou e o Windows a reiniciou"
                : codes.Any(c => c is "1A8" or "1B8") ? "Tela preta: o Windows reiniciou a imagem"
                : video ? "Falha no sistema gráfico do Windows"
                : "Falha registrada sem tela azul";
            var parts = codes.Select(c => Codes.TryGetValue(c, out var k) ? $"{c} ({k.Name}): {k.Meaning}" : $"{c}: código sem descrição no Zelo; pesquise \"LiveKernelEvent {c}\".");
            string advice = video
                ? " Reinstale ou atualize o driver de vídeo, tire overclock ou undervolt da placa e confira a temperatura e a fonte. Se acontecer só num jogo, a causa pode ser o jogo."
                : "";
            list.Add(new CrashEvent
            {
                When = g.Key, Level = video ? Severity.Atencao : Severity.Dica, Kind = video ? "Vídeo" : "Sistema",
                Title = title,
                Code = "LiveKernelEvent " + string.Join(", ", codes),
                Detail = string.Join(" ", parts) + advice,
            });
        }
        return list;
    }
}
