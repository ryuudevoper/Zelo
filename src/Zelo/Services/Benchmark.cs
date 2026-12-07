using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Zelo.Core;

namespace Zelo.Services;

public class BenchResult
{
    public DateTime When { get; set; }
    public string Test { get; set; } = "";
    public double Score { get; set; }
    public string Unit { get; set; } = "";
    public string Detail { get; set; } = "";
    public string WhenText => When.ToString("dd/MM/yyyy HH:mm");
    public string ScoreText => $"{Score:N1} {Unit}";
}

/// <summary>
/// Testes rápidos para comparar o PC com ele mesmo (antes e depois de um ajuste, limpeza ou troca de peça).
/// Não são comparáveis com pontuações de outros programas.
/// </summary>
public static class Benchmark
{
    const string HistoryFile = "benchmarks.json";

    public static List<BenchResult> History() => Store.Load<List<BenchResult>>(HistoryFile);

    static BenchResult Save(BenchResult r)
    {
        var h = History();
        h.Add(r);
        Store.Save(HistoryFile, h.TakeLast(300).ToList());
        Log.Write($"Benchmark {r.Test}: {r.ScoreText} {r.Detail}");
        return r;
    }

    // Carga mista: inteiros, ponto flutuante, desvios e acesso a uma área pequena de memória.
    static long Work(DateTime until, CancellationToken ct)
    {
        long units = 0;
        Span<double> m = stackalloc double[256];
        ulong x = 88172645463325252UL;
        while (DateTime.UtcNow < until)
        {
            ct.ThrowIfCancellationRequested();
            for (int rep = 0; rep < 2000; rep++)
            {
                x ^= x << 13; x ^= x >> 7; x ^= x << 17;
                int i = (int)(x & 255);
                m[i] = Math.Sqrt(Math.Abs(m[i]) + (x >> 40)) * 1.0000001 + (i % 7 == 0 ? 1 : -0.5);
            }
            units++;
        }
        return m[0] > double.MaxValue ? 0 : units; // usa m para o compilador não remover o laço
    }

    public static Task<BenchResult> CpuSingle(CancellationToken ct) => Task.Run(() =>
    {
        var u = Work(DateTime.UtcNow.AddSeconds(5), ct);
        return Save(new BenchResult { When = DateTime.Now, Test = "Processador (1 núcleo)", Score = u / 5.0 / 100, Unit = "pontos" });
    }, ct);

    public static Task<BenchResult> CpuMulti(CancellationToken ct) => Task.Run(() =>
    {
        int n = Environment.ProcessorCount;
        var until = DateTime.UtcNow.AddSeconds(5);
        long total = 0;
        var threads = Enumerable.Range(0, n).Select(_ => new Thread(() => Interlocked.Add(ref total, Work(until, ct)))
        { IsBackground = true, Priority = ThreadPriority.AboveNormal }).ToList();
        threads.ForEach(t => t.Start());
        threads.ForEach(t => t.Join());
        ct.ThrowIfCancellationRequested();
        return Save(new BenchResult { When = DateTime.Now, Test = "Processador (todos os núcleos)", Score = total / 5.0 / 100, Unit = "pontos", Detail = $"{n} threads" });
    }, ct);

    public static Task<BenchResult> Memory(CancellationToken ct) => Task.Run(() =>
    {
        const int size = 256 * 1024 * 1024;
        var a = GC.AllocateUninitializedArray<byte>(size);
        var b = GC.AllocateUninitializedArray<byte>(size);
        a.AsSpan().Fill(1);
        a.AsSpan().CopyTo(b); // aquece
        var sw = Stopwatch.StartNew();
        long bytes = 0;
        while (sw.Elapsed.TotalSeconds < 3)
        {
            ct.ThrowIfCancellationRequested();
            a.AsSpan().CopyTo(b);
            bytes += 2L * size; // lê a e escreve b
        }
        double gbs = bytes / sw.Elapsed.TotalSeconds / 1e9;
        return Save(new BenchResult { When = DateTime.Now, Test = "Memória (cópia)", Score = gbs, Unit = "GB/s" });
    }, ct);

    const FileOptions NoBuffering = (FileOptions)0x20000000;

    /// <summary>Leitura e escrita sem cache do Windows, para medir o disco de verdade. Usa 1 GB temporário.</summary>
    public static Task<BenchResult> Disk(string folder, IProgress<string> progress, CancellationToken ct) => Task.Run(() =>
    {
        const int block = 1024 * 1024;
        const long fileSize = 1024L * 1024 * 1024;
        var drive = new DriveInfo(Path.GetPathRoot(folder)!);
        if (drive.AvailableFreeSpace < fileSize * 2) throw new IOException("Precisa de pelo menos 2 GB livres nesse disco.");
        var path = Path.Combine(folder, $"zelo-bench-{Guid.NewGuid():N}.tmp");
        unsafe
        {
            byte* buf = (byte*)NativeMemory.AlignedAlloc(block, 4096);
            try
            {
                Random.Shared.NextBytes(new Span<byte>(buf, block)); // dados aleatórios: SSD não consegue comprimir
                double writeMBs, readMBs, iops;
                using (var h = File.OpenHandle(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None, NoBuffering | FileOptions.WriteThrough))
                {
                    progress.Report("Gravando 1 GB…");
                    var sw = Stopwatch.StartNew();
                    for (long off = 0; off < fileSize; off += block)
                    {
                        ct.ThrowIfCancellationRequested();
                        RandomAccess.Write(h, new ReadOnlySpan<byte>(buf, block), off);
                    }
                    writeMBs = fileSize / sw.Elapsed.TotalSeconds / 1e6;

                    progress.Report("Lendo 1 GB…");
                    sw.Restart();
                    for (long off = 0; off < fileSize; off += block)
                    {
                        ct.ThrowIfCancellationRequested();
                        RandomAccess.Read(h, new Span<byte>(buf, block), off);
                    }
                    readMBs = fileSize / sw.Elapsed.TotalSeconds / 1e6;

                    progress.Report("Leitura aleatória de blocos de 4 KB…");
                    sw.Restart();
                    long ops = 0;
                    long blocks4k = fileSize / 4096;
                    while (sw.Elapsed.TotalSeconds < 3)
                    {
                        ct.ThrowIfCancellationRequested();
                        RandomAccess.Read(h, new Span<byte>(buf, 4096), Random.Shared.NextInt64(blocks4k) * 4096);
                        ops++;
                    }
                    iops = ops / sw.Elapsed.TotalSeconds;
                }
                return Save(new BenchResult
                {
                    When = DateTime.Now, Test = $"Disco {drive.Name}", Score = readMBs, Unit = "MB/s leitura",
                    Detail = $"Escrita {writeMBs:N0} MB/s · Aleatório 4K {iops:N0} IOPS ({iops * 4096 / 1e6:N1} MB/s)",
                });
            }
            finally
            {
                NativeMemory.AlignedFree(buf);
                try { File.Delete(path); } catch { }
            }
        }
    }, ct);
}
