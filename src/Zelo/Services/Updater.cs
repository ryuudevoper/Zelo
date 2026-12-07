using System.Diagnostics;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using Zelo.Core;

namespace Zelo.Services;

public record UpdateInfo(Version Version, string Tag, string AssetName, string AssetUrl, string? SumsUrl, string Notes);

/// <summary>
/// Atualização pelo GitHub Releases. Só conecta quando o usuário pede (ou liga a opção nas Configurações).
/// Baixa o instalador (se o Zelo estiver instalado) ou o .exe avulso, confere o SHA-256 publicado junto
/// e troca a versão depois que o Zelo fecha.
/// </summary>
public static class Updater
{
    public const string Repo = "ryuudevoper/Zelo";
    static readonly HttpClient Http = CreateClient();

    static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        c.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Zelo-Atualizador", Ui.Version));
        c.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return c;
    }

    public static Version Current => Version.Parse(Ui.Version);

    /// <summary>Arquivo que vem no pacote do Nyxz Hub. Com ele, quem atualiza é o Hub, não o Zelo.</summary>
    public const string HubMarker = "atualizado-pelo-nyxz-hub.txt";

    /// <summary>Nome de quem cuida das atualizações, se não for o próprio Zelo.</summary>
    public static string? ManagedBy => File.Exists(Path.Combine(AppContext.BaseDirectory, HubMarker)) ? "Nyxz Hub" : null;

    /// <summary>Instalado pelo instalador (em Arquivos de Programas) ou avulso.</summary>
    public static bool IsInstalled =>
        (Environment.ProcessPath ?? "").StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), StringComparison.OrdinalIgnoreCase);

    /// <summary>Procura versão nova. Devolve (null, motivo) se não houver ou não der para saber.</summary>
    public static async Task<(UpdateInfo? Info, string Message)> Check()
    {
        if (ManagedBy is string m) return (null, $"Este Zelo foi instalado pelo {m}, que cuida das atualizações.");
        try
        {
            using var r = await Http.GetAsync($"https://api.github.com/repos/{Repo}/releases/latest");
            if (r.StatusCode == System.Net.HttpStatusCode.NotFound)
                return (null, "Nenhuma versão publicada ainda (ou o repositório está privado).");
            r.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
            var root = doc.RootElement;
            var tag = root.GetProperty("tag_name").GetString() ?? "";
            if (!Version.TryParse(tag.TrimStart('v', 'V'), out var v)) return (null, $"Versão publicada com nome estranho: {tag}.");
            AppSettings.Current.LastUpdateCheck = DateTime.Now;
            AppSettings.Current.Save();
            if (v <= Current) return (null, $"Você já está na versão mais nova ({Ui.Version}).");

            var assets = root.GetProperty("assets").EnumerateArray()
                .Select(a => (Name: a.GetProperty("name").GetString() ?? "", Url: a.GetProperty("browser_download_url").GetString() ?? ""))
                .ToList();
            string wanted = IsInstalled ? "-setup.exe" : "-win-x64.exe";
            var asset = assets.FirstOrDefault(a => a.Name.EndsWith(wanted, StringComparison.OrdinalIgnoreCase));
            if (asset.Url == null || asset.Url.Length == 0) return (null, $"A versão {tag} não tem o arquivo para este tipo de instalação.");
            var sums = assets.FirstOrDefault(a => a.Name.Equals("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase));
            var notes = root.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "";
            return (new UpdateInfo(v, tag, asset.Name, asset.Url, sums.Url, notes), $"Versão {tag} disponível.");
        }
        catch (Exception e)
        {
            Log.Write("Atualização: " + e.Message);
            return (null, "Não foi possível consultar o GitHub agora: " + e.Message);
        }
    }

    /// <summary>Baixa, confere e agenda a troca. Depois disso o Zelo precisa fechar.</summary>
    public static async Task Apply(UpdateInfo u, IProgress<string> progress)
    {
        var dir = Path.Combine(Path.GetTempPath(), "Zelo-atualizacao");
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, u.AssetName);

        progress.Report("Baixando " + u.AssetName + "…");
        await using (var s = await Http.GetStreamAsync(u.AssetUrl))
        await using (var f = File.Create(file))
            await s.CopyToAsync(f);

        if (u.SumsUrl == null) throw new InvalidOperationException("A versão não publicou o SHA256SUMS.txt; por segurança, a atualização foi cancelada.");
        progress.Report("Conferindo o arquivo…");
        var sums = await Http.GetStringAsync(u.SumsUrl);
        var expected = sums.Split('\n').Select(l => l.Trim().Split("  ", 2)).FirstOrDefault(p => p.Length == 2 && p[1].Trim() == u.AssetName)?[0];
        string actual;
        await using (var f = File.OpenRead(file)) actual = Convert.ToHexString(await SHA256.HashDataAsync(f)).ToLowerInvariant();
        if (expected == null || !expected.Equals(actual, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(file);
            throw new InvalidOperationException("O arquivo baixado não confere com o SHA-256 publicado. Nada foi trocado.");
        }
        Log.Write($"Atualização {u.Tag} baixada e conferida ({actual})");

        int pid = Environment.ProcessId;
        var me = Environment.ProcessPath!;
        string script = IsInstalled
            // Instalado: espera o Zelo fechar, roda o instalador em silêncio e abre a versão nova.
            ? $"Wait-Process -Id {pid} -ErrorAction SilentlyContinue; Start-Process -Wait -FilePath '{file}' -ArgumentList '/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART'; Start-Process -FilePath '{me}'"
            // Avulso: espera fechar, troca o .exe e abre de novo.
            : $"Wait-Process -Id {pid} -ErrorAction SilentlyContinue; Start-Sleep -Milliseconds 500; Move-Item -Force -LiteralPath '{file}' -Destination '{me}'; Start-Process -FilePath '{me}'";
        Process.Start(new ProcessStartInfo("powershell.exe", $"-NoProfile -WindowStyle Hidden -Command \"{script}\"")
        { UseShellExecute = false, CreateNoWindow = true });
        progress.Report("Pronto. O Zelo vai fechar e abrir na versão nova.");
    }
}
