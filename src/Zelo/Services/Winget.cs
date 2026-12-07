using Zelo.Core;

namespace Zelo.Services;

public class PackageRow : Pick
{
    public required string Name { get; init; }
    public required string Id { get; init; }
    public string Version { get; init; } = "";
    public string Available { get; init; } = "";
}

/// <summary>
/// Instala e atualiza programas pelo winget (gerenciador de pacotes oficial do Windows).
/// O winget não tem saída em JSON para "upgrade"/"search", então a tabela de texto é lida por coluna.
/// </summary>
public static class Winget
{
    const string Common = "--accept-source-agreements --disable-interactivity";

    public static bool Available()
    {
        var p = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\winget.exe");
        return File.Exists(p);
    }

    public static async Task<List<PackageRow>> Upgrades(CancellationToken ct = default)
    {
        var (_, output) = await Sys.Run("winget", $"upgrade --source winget {Common}", 180_000, ct);
        return ToPackages(WingetParser.Parse(output), hasAvailable: true);
    }

    public static async Task<List<PackageRow>> Search(string query, CancellationToken ct = default)
    {
        var q = query.Replace("\"", "");
        var (_, output) = await Sys.Run("winget", $"search \"{q}\" --source winget {Common}", 120_000, ct);
        return ToPackages(WingetParser.Parse(output), hasAvailable: false);
    }

    static List<PackageRow> ToPackages(List<string[]> rows, bool hasAvailable) => rows
        .Where(r => r.Length >= 3 && r[1].Length > 0)
        .Select(r => new PackageRow
        {
            Name = r[0],
            Id = r[1],
            Version = r[2],
            Available = hasAvailable && r.Length >= 4 ? r[3] : "",
        }).ToList();

    public static async Task<(bool Ok, string Output)> Upgrade(string id, CancellationToken ct = default)
    {
        var (code, output) = await Sys.Run("winget",
            $"upgrade --id \"{id}\" -e --source winget --silent --accept-package-agreements {Common}", 30 * 60_000, ct);
        Log.Write($"winget upgrade {id}: código {code}");
        return (code == 0, output);
    }

    public static async Task<(bool Ok, string Output)> Install(string id, CancellationToken ct = default)
    {
        var (code, output) = await Sys.Run("winget",
            $"install --id \"{id}\" -e --source winget --silent --accept-package-agreements {Common}", 30 * 60_000, ct);
        Log.Write($"winget install {id}: código {code}");
        return (code == 0, output);
    }
}

public static class WingetParser
{
    /// <summary>
    /// Lê a primeira tabela da saída do winget. As colunas começam onde começam as palavras do cabeçalho
    /// (a linha antes da linha de traços). Funciona com o winget em qualquer idioma.
    /// </summary>
    public static List<string[]> Parse(string output)
    {
        // O winget desenha uma animação com \r; cada linha vale pelo que vem depois do último \r.
        var lines = output.Replace("\r\n", "\n").Split('\n')
            .Select(l => { int i = l.LastIndexOf('\r'); return i >= 0 ? l[(i + 1)..] : l; })
            .ToList();

        int sep = lines.FindIndex(l => l.Trim().Length > 10 && l.Trim().All(c => c == '-'));
        if (sep < 1) return [];

        string header = lines[sep - 1];
        var starts = new List<int>();
        for (int i = 0; i < header.Length; i++)
            if (header[i] != ' ' && (i == 0 || header[i - 1] == ' ')) starts.Add(i);
        if (starts.Count < 2) return [];

        var rows = new List<string[]>();
        for (int li = sep + 1; li < lines.Count; li++)
        {
            var line = lines[li];
            if (line.Trim().Length == 0) break;     // fim da primeira tabela
            // Linha de dados tem espaço antes de cada coluna e um ID sem espaços.
            // O rodapé ("3 atualizações disponíveis.") não segue esse formato e encerra a tabela.
            if (line.Length <= starts[1] || line[starts[1] - 1] != ' ') break;
            var cells = new string[starts.Count];
            for (int c = 0; c < starts.Count; c++)
            {
                int a = starts[c];
                int b = c + 1 < starts.Count ? starts[c + 1] : line.Length;
                cells[c] = a < line.Length ? line[a..Math.Min(b, line.Length)].Trim() : "";
            }
            if (cells[1].Length == 0 || cells[1].Contains(' ')) break;
            rows.Add(cells);
        }
        return rows;
    }
}
