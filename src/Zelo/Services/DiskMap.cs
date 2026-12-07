using Zelo.Core;

namespace Zelo.Services;

/// <summary>Pasta ou arquivo no mapa do disco.</summary>
public class DiskNode
{
    public required string Name { get; init; }
    public required string Path { get; init; }
    public bool IsDir { get; init; }
    public long Size { get; set; }
    public long Files { get; set; }
    public DiskNode? Parent { get; init; }
    public List<DiskNode> Children { get; } = [];
    /// <summary>Arquivos pequenos agrupados num bloco só, para o mapa não virar poeira.</summary>
    public bool IsGroup { get; init; }

    public string SizeText => Fmt.Bytes(Size);
    public string FilesText => IsDir ? $"{Files:N0} arquivos" : "";
    public string Share => Parent is { Size: > 0 } p ? $"{(double)Size / p.Size:P1}" : "";
    public string Kind => IsGroup ? "Arquivos menores" : IsDir ? "Pasta" : System.IO.Path.GetExtension(Name).TrimStart('.').ToUpperInvariant() is { Length: > 0 } e ? e : "Arquivo";
}

/// <summary>
/// Mede o que ocupa espaço numa unidade ou pasta. Lê o tamanho de cada arquivo pelo sistema de arquivos,
/// em paralelo nas pastas de cima. Não segue atalhos de pasta (junções), para não contar nada duas vezes.
/// Pastas sem permissão são puladas e contadas à parte.
/// </summary>
public static class DiskMap
{
    static readonly EnumerationOptions Opt = new()
    {
        IgnoreInaccessible = true,
        RecurseSubdirectories = false,
        AttributesToSkip = FileAttributes.ReparsePoint,
        ReturnSpecialDirectories = false,
    };

    static long _counted;
    /// <summary>Arquivos lidos até agora na varredura em andamento (a tela consulta para mostrar o progresso).</summary>
    public static long Counted => Interlocked.Read(ref _counted);

    public static DiskNode Scan(string root, CancellationToken ct)
    {
        var top = new DiskNode { Name = root, Path = root, IsDir = true };
        Interlocked.Exchange(ref _counted, 0);
        var dirs = new List<DiskNode>();
        Fill(top, dirs);
        Parallel.ForEach(dirs, new ParallelOptions { CancellationToken = ct, MaxDegreeOfParallelism = Environment.ProcessorCount },
            d => Walk(d, ct));
        Sum(top);
        return top;
    }

    /// <summary>Lê só um nível: arquivos entram direto, pastas vão para a lista.</summary>
    static void Fill(DiskNode node, List<DiskNode> dirs)
    {
        try
        {
            foreach (var info in new DirectoryInfo(node.Path).EnumerateFileSystemInfos("*", Opt))
            {
                if (info is FileInfo f)
                {
                    long len;
                    try { len = f.Length; } catch { continue; }
                    node.Children.Add(new DiskNode { Name = f.Name, Path = f.FullName, Size = len, Files = 1, Parent = node });
                    Interlocked.Increment(ref _counted);
                }
                else
                {
                    var child = new DiskNode { Name = info.Name, Path = info.FullName, IsDir = true, Parent = node };
                    node.Children.Add(child);
                    dirs.Add(child);
                }
            }
        }
        catch (Exception) { /* sem permissão ou sumiu no meio da leitura */ }
    }

    static void Walk(DiskNode node, CancellationToken ct)
    {
        var stack = new Stack<DiskNode>();
        stack.Push(node);
        var tmp = new List<DiskNode>();
        while (stack.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            var n = stack.Pop();
            tmp.Clear();
            Fill(n, tmp);
            foreach (var c in tmp) stack.Push(c);
        }
    }

    static void Sum(DiskNode n)
    {
        if (!n.IsDir) return;
        long size = 0, files = 0;
        foreach (var c in n.Children)
        {
            Sum(c);
            size += c.Size;
            files += c.Files;
        }
        n.Size = size;
        n.Files = files;
        n.Children.Sort((a, b) => b.Size.CompareTo(a.Size));
    }

    /// <summary>Filhos para o mapa: os maiores, e o resto agrupado num bloco só.</summary>
    public static List<DiskNode> ForMap(DiskNode n, int max = 60)
    {
        var list = n.Children.Where(c => c.Size > 0).ToList();
        if (list.Count <= max) return list;
        var rest = list.Skip(max - 1).ToList();
        var shown = list.Take(max - 1).ToList();
        shown.Add(new DiskNode
        {
            Name = $"{rest.Count:N0} itens menores", Path = n.Path, IsGroup = true, Parent = n,
            Size = rest.Sum(r => r.Size), Files = rest.Sum(r => r.Files),
        });
        return shown;
    }

    /// <summary>Unidades fixas com espaço total e livre.</summary>
    public static List<DriveInfo> Drives() =>
        DriveInfo.GetDrives().Where(d => d.IsReady && d.DriveType is DriveType.Fixed or DriveType.Removable).ToList();
}
