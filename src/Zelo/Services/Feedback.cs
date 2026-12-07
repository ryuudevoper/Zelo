using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using Zelo.Core;

namespace Zelo.Services;

/// <summary>
/// Envio de bug, sugestão ou relato para o desenvolvedor. Só acontece quando a pessoa clica em Enviar,
/// depois de marcar o consentimento. Vai para o servidor do projeto (o mesmo do Nyxz Hub), que publica
/// num canal privado do Discord. O Zelo não guarda nenhum token: quem fala com o Discord é o servidor.
/// </summary>
public static class Feedback
{
    public const string Endpoint = "https://hub.nyxz.vip/v1/feedback";
    public const int MaxFiles = 5;
    public const long MaxTotal = 8 * 1024 * 1024; // limite do Discord para anexos sem servidor impulsionado: 10 MB
    public const int MaxTitle = 120, MaxBody = 3500, MaxContact = 120;

    public static readonly (string Code, string Name)[] Kinds =
        [("bug", "Bug ou erro"), ("sugestao", "Sugestão"), ("relato", "Relato ou dúvida"), ("aviso", "Aviso ou outro")];

    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(90) };

    public static string OsText()
    {
        var v = Environment.OSVersion.Version;
        return $"Windows {(v.Build >= 22000 ? "11" : "10")} (build {v.Build})";
    }

    /// <summary>Envia. Devolve null se deu certo ou a mensagem de erro para mostrar.</summary>
    public static async Task<string?> SendAsync(string kind, string title, string body, string contact, IReadOnlyList<string> files, CancellationToken ct)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(kind), "kind");
        form.Add(new StringContent(title.Trim()), "title");
        form.Add(new StringContent(body.Trim()), "body");
        if (contact.Trim().Length > 0) form.Add(new StringContent(contact.Trim()), "contact");
        form.Add(new StringContent(Ui.Version), "app_version");
        form.Add(new StringContent(OsText()), "os");
        foreach (var f in files)
        {
            var content = new ByteArrayContent(await File.ReadAllBytesAsync(f, ct));
            content.Headers.ContentType = new MediaTypeHeaderValue(Mime(f));
            form.Add(content, "file", Path.GetFileName(f));
        }
        using var req = new HttpRequestMessage(HttpMethod.Post, Endpoint) { Content = form };
        req.Headers.UserAgent.ParseAdd($"Zelo/{Ui.Version}");
        try
        {
            using var res = await Http.SendAsync(req, ct);
            if (res.IsSuccessStatusCode) { Log.Write($"Feedback enviado ({kind}, {files.Count} anexo(s))"); return null; }
            string msg = "";
            try { msg = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct)).RootElement.GetProperty("message").GetString() ?? ""; } catch { }
            return res.StatusCode switch
            {
                HttpStatusCode.TooManyRequests => "Muitos envios seguidos. Tente de novo daqui a uma hora.",
                HttpStatusCode.RequestEntityTooLarge => "Os anexos passaram do limite. Envie menos arquivos ou arquivos menores.",
                _ => msg.Length > 0 ? msg : $"O servidor recusou o envio (código {(int)res.StatusCode}).",
            };
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { return "O servidor demorou demais para responder. Confira a internet e tente de novo."; }
        catch (HttpRequestException e) { return "Não foi possível conectar ao servidor: " + e.Message; }
    }

    static string Mime(string f) => Path.GetExtension(f).ToLowerInvariant() switch
    {
        ".png" => "image/png", ".jpg" or ".jpeg" => "image/jpeg", ".gif" => "image/gif", ".webp" => "image/webp",
        ".txt" or ".log" => "text/plain", ".html" or ".htm" => "text/html", ".json" => "application/json",
        ".zip" => "application/zip", ".dmp" => "application/octet-stream", _ => "application/octet-stream",
    };

    public static bool IsImage(string f) => Path.GetExtension(f).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".gif" or ".webp";

    /// <summary>Resumo do hardware sem nome do PC nem do usuário, para anexar se a pessoa quiser.</summary>
    public static string SystemSummary()
    {
        var lines = new List<string> { $"Zelo {Ui.Version}", OsText() };
        try
        {
            foreach (var s in HardwareInfo.Collect())
                foreach (var i in s.Items)
                {
                    // Fora: nome do computador, usuário e números de série.
                    var l = i.Label.ToLowerInvariant();
                    if (l.Contains("nome do") || l.Contains("usuário") || l.Contains("série") || l.Contains("serial")) continue;
                    lines.Add($"{s.Title} · {i.Label}: {i.Value}");
                }
        }
        catch (Exception e) { lines.Add("Falha ao ler o hardware: " + e.Message); }
        var path = Path.Combine(Path.GetTempPath(), "zelo-sistema.txt");
        File.WriteAllLines(path, lines);
        return path;
    }
}
