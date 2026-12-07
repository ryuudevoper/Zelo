using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using Zelo.Core;

namespace Zelo.Services;

/// <summary>
/// Reparo do Windows com as ferramentas oficiais (SFC e DISM), rodando dentro do Zelo com barra de progresso
/// e resultado explicado. Backup e restauração de drivers com o pnputil.
/// </summary>
public static class Repair
{
    /// <summary>Roda um programa de console lendo a saída aos poucos e repassando o percentual.</summary>
    static async Task<(int Code, string Output)> Stream(string file, string args, Encoding enc, IProgress<(double? Pct, string Line)> progress, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(file, args)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = enc, StandardErrorEncoding = enc,
        };
        using var p = Process.Start(psi)!;
        var all = new StringBuilder();
        var line = new StringBuilder();
        var buf = new char[256];
        var pct = new Regex(@"(\d{1,3}(?:[.,]\d)?)\s?%");
        using var reg = ct.Register(() => { try { p.Kill(true); } catch { } });
        int n;
        while ((n = await p.StandardOutput.ReadAsync(buf, ct)) > 0)
        {
            for (int i = 0; i < n; i++)
            {
                char c = buf[i];
                if (c == '\0') continue; // o SFC intercala nulos na saída redirecionada
                if (c is '\r' or '\n')
                {
                    var l = line.ToString().Trim();
                    line.Clear();
                    if (l.Length == 0) continue;
                    all.AppendLine(l);
                    var m = pct.Matches(l);
                    double? v = m.Count > 0 && double.TryParse(m[^1].Groups[1].Value.Replace(',', '.'), System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : null;
                    progress.Report((v, l));
                }
                else line.Append(c);
            }
        }
        all.Append(await p.StandardError.ReadToEndAsync(ct));
        await p.WaitForExitAsync(ct);
        return (p.ExitCode, all.ToString());
    }

    public static async Task<string> Sfc(IProgress<(double?, string)> progress, CancellationToken ct)
    {
        Log.Write("SFC iniciado");
        var (code, o) = await Stream("sfc.exe", "/scannow", Encoding.Unicode, progress, ct);
        Log.Write($"SFC terminou: código {code}");
        string t = o.ToLowerInvariant();
        // Mensagens do SFC em português e inglês.
        if (t.Contains("não encontrou nenhuma violação") || t.Contains("did not find any integrity violations"))
            return "Nenhum arquivo do Windows corrompido.";
        if (t.Contains("reparou com êxito") || t.Contains("successfully repaired"))
            return "Arquivos corrompidos foram encontrados e reparados. Reinicie o PC.";
        if (t.Contains("não pôde corrigir") || t.Contains("unable to fix"))
            return "Há arquivos corrompidos que o SFC não conseguiu reparar. Rode o DISM e depois o SFC de novo.";
        if (t.Contains("reinicialização pendente") || t.Contains("pending"))
            return "Existe uma atualização esperando reinício. Reinicie o PC e rode de novo.";
        return code == 0 ? "Concluído." : $"O SFC terminou com o código {code}. Veja o registro em C:\\Windows\\Logs\\CBS\\CBS.log.";
    }

    public static async Task<string> Dism(IProgress<(double?, string)> progress, CancellationToken ct)
    {
        Log.Write("DISM RestoreHealth iniciado");
        var (code, o) = await Stream("dism.exe", "/Online /Cleanup-Image /RestoreHealth", Sys.Oem, progress, ct);
        Log.Write($"DISM terminou: código {code}");
        if (code == 0) return "Imagem do Windows conferida e reparada se precisava. Rode o SFC em seguida.";
        if (o.Contains("0x800f081f", StringComparison.OrdinalIgnoreCase) || o.Contains("0x800f0906", StringComparison.OrdinalIgnoreCase))
            return "O DISM não achou os arquivos de reparo. Confira a internet e o Windows Update e tente de novo.";
        return $"O DISM terminou com o código {code}. Veja C:\\Windows\\Logs\\DISM\\dism.log.";
    }

    public static string DefaultBackupFolder() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Zelo", $"Drivers {DateTime.Now:yyyy-MM-dd HH-mm}");

    /// <summary>Copia todos os drivers de terceiros instalados (os que não vêm com o Windows) para a pasta.</summary>
    public static async Task<(bool Ok, int Count, string Message)> BackupDrivers(string folder, IProgress<(double?, string)> progress, CancellationToken ct)
    {
        Directory.CreateDirectory(folder);
        var (code, o) = await Stream("pnputil.exe", $"/export-driver * \"{folder}\"", Sys.Oem, progress, ct);
        int count = Directory.Exists(folder) ? Directory.GetFiles(folder, "*.inf", SearchOption.AllDirectories).Length : 0;
        Log.Write($"Backup de drivers em {folder}: código {code}, {count} drivers");
        return (code == 0 && count > 0, count, code == 0 ? $"{count} drivers copiados para {folder}." : o.Trim());
    }

    /// <summary>Reinstala drivers de uma pasta de backup (todas as subpastas).</summary>
    public static async Task<(bool Ok, string Message)> RestoreDrivers(string folder, IProgress<(double?, string)> progress, CancellationToken ct)
    {
        var (code, o) = await Stream("pnputil.exe", $"/add-driver \"{Path.Combine(folder, "*.inf")}\" /subdirs /install", Sys.Oem, progress, ct);
        Log.Write($"Restauração de drivers de {folder}: código {code}");
        // 3010 = funcionou, mas precisa reiniciar.
        return (code is 0 or 3010, code == 3010 ? "Drivers instalados. Reinicie o PC para terminar." :
                                  code == 0 ? "Drivers instalados." : "Alguns drivers não foram instalados:\n" + string.Join("\n", o.Split('\n').TakeLast(8)));
    }
}
