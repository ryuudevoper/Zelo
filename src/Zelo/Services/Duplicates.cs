using System.Security.Cryptography;
using Zelo.Core;

namespace Zelo.Services;

public class DupFile : Pick
{
    public required string Path { get; init; }
    public string Name => System.IO.Path.GetFileName(Path);
    public string Folder => System.IO.Path.GetDirectoryName(Path) ?? "";
    public long Size { get; init; }
    public string SizeText => Fmt.Bytes(Size);
    public DateTime Modified { get; init; }
    public string ModifiedText => Fmt.Date(Modified);
    public int Group { get; init; }
    public string GroupText { get; set; } = "";
}

/// <summary>
/// Arquivos repetidos: primeiro agrupa por tamanho, depois compara o começo do arquivo e, por fim,
/// o conteúdo inteiro (SHA-256). Só aparece o que é idêntico byte a byte; nome não importa.
/// </summary>
public static class Duplicates
{
    static readonly string Win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    static readonly string[] SkipDirs = ["AppData", "$Recycle.Bin", "System Volume Information", "node_modules", ".git"];

    public static Task<List<DupFile>> Find(string root, long minBytes, IProgress<string> progress, CancellationToken ct) => Task.Run(() =>
    {
        // 1) todos os arquivos, agrupados por tamanho
        var bySize = new Dictionary<long, List<FileInfo>>();
        var stack = new Stack<DirectoryInfo>([new DirectoryInfo(root)]);
        int seen = 0;
        while (stack.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            var dir = stack.Pop();
            if (dir.FullName.StartsWith(Win, StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                foreach (var sub in dir.EnumerateDirectories())
                    if (!sub.Attributes.HasFlag(FileAttributes.ReparsePoint) && !SkipDirs.Contains(sub.Name, StringComparer.OrdinalIgnoreCase))
                        stack.Push(sub);
                foreach (var f in dir.EnumerateFiles())
                {
                    if (++seen % 5000 == 0) progress.Report($"{seen:N0} arquivos vistos…");
                    if (f.Length < minBytes || f.Attributes.HasFlag(FileAttributes.System)) continue;
                    if (!bySize.TryGetValue(f.Length, out var l)) bySize[f.Length] = l = [];
                    l.Add(f);
                }
            }
            catch { /* pasta sem acesso */ }
        }

        // 2) mesmo tamanho → compara os primeiros 64 KB → 3) conteúdo inteiro
        var result = new List<DupFile>();
        int group = 0, checkedGroups = 0;
        var candidates = bySize.Values.Where(l => l.Count > 1).ToList();
        foreach (var sameSize in candidates.OrderByDescending(l => l[0].Length))
        {
            ct.ThrowIfCancellationRequested();
            if (++checkedGroups % 50 == 0) progress.Report($"Comparando conteúdo… {checkedGroups:N0} de {candidates.Count:N0}");
            foreach (var sameHead in sameSize.GroupBy(f => Hash(f, 64 * 1024)).Where(g => g.Key != null && g.Count() > 1))
                foreach (var same in sameHead.GroupBy(f => sameSize[0].Length <= 64 * 1024 ? sameHead.Key : Hash(f, long.MaxValue))
                                             .Where(g => g.Key != null && g.Count() > 1))
                {
                    group++;
                    var files = same.OrderBy(f => f.LastWriteTime).ToList();
                    string label = $"Grupo {group} · {files.Count} cópias · {Fmt.Bytes(files[0].Length * (files.Count - 1))} repetidos";
                    result.AddRange(files.Select(f => new DupFile
                    {
                        Path = f.FullName, Size = f.Length, Modified = f.LastWriteTime, Group = group, GroupText = label,
                    }));
                }
        }
        return result;
    }, ct);

    static string? Hash(FileInfo f, long max)
    {
        try
        {
            using var s = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16, FileOptions.SequentialScan);
            if (max == long.MaxValue) return Convert.ToHexString(SHA256.HashData(s));
            var buf = new byte[(int)Math.Min(max, f.Length)];
            int n = s.ReadAtLeast(buf, buf.Length, false);
            return Convert.ToHexString(SHA256.HashData(buf.AsSpan(0, n)));
        }
        catch { return null; } // arquivo em uso ou sem permissão
    }

    /// <summary>Marca todas as cópias de cada grupo, menos a mais antiga (provavelmente a original).</summary>
    public static void MarkCopies(IEnumerable<DupFile> files)
    {
        foreach (var g in files.GroupBy(f => f.Group))
        {
            bool first = true;
            foreach (var f in g.OrderBy(f => f.Modified)) { f.Selected = !first; first = false; }
        }
    }
}
