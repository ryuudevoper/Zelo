using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using LibreHardwareMonitor.Hardware;
using Zelo.Core;

namespace Zelo.Services;

public record StressOptions(int Minutes, bool Cpu, bool Ram, int TempLimit);

public record StressLive(TimeSpan Elapsed, float? CpuTemp, float MaxTemp, float? CpuLoad, long RamTestedBytes, long RamErrors);

public record StressResult(TimeSpan Ran, bool Completed, string StopReason, float MaxTemp, long RamErrors, int Whea, long RamTestedBytes, string? ThrottleText = null)
{
    public bool Stable => RamErrors == 0 && Whea == 0;

    public string Verdict =>
        RamErrors > 0 ? $"Instável: {RamErrors} erro(s) de memória. A RAM devolveu dados diferentes do que foi gravado. Desfaça o XMP/EXPO ou o overclock de memória e teste de novo." :
        Whea > 0 ? $"Instável: {Whea} erro(s) de hardware (WHEA) durante o teste. Comum com overclock ou undervolt agressivo: volte um passo e teste de novo." :
        !Completed ? $"Parado antes do fim: {StopReason}. Sem erros até ali." :
        "Estável: nenhum erro de memória nem de hardware durante o teste.";
}

/// <summary>
/// Teste de estabilidade. CPU: conta pesada em todos os núcleos. RAM: grava padrões aleatórios em grande parte da
/// memória livre e confere se volta igual. Para sozinho se a CPU passar do limite de temperatura.
/// No fim, conta os erros de hardware (WHEA) que o Windows registrou durante o teste.
/// </summary>
public static class StressTest
{
    public static async Task<StressResult> Run(StressOptions o, IProgress<StressLive> progress, CancellationToken userCt)
    {
        var start = DateTime.Now;
        var sw = Stopwatch.StartNew();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(userCt);
        var ct = stop.Token;
        string reason = "";
        long ramErrors = 0, ramBytes = 0;
        float maxTemp = 0;
        var throttle = new List<ThrottleSample>();
        Log.Write($"Teste de estabilidade iniciado: {o.Minutes} min, CPU {o.Cpu}, RAM {o.Ram}, limite {o.TempLimit} °C");

        int cores = Environment.ProcessorCount;
        var workers = new List<Thread>();
        if (o.Cpu)
            for (int i = 0; i < (o.Ram ? Math.Max(1, cores - 2) : cores); i++)
                workers.Add(new Thread(() => CpuLoop(ct)) { IsBackground = true, Priority = ThreadPriority.BelowNormal });
        if (o.Ram)
        {
            long free = FreeRamBytes();
            long target = Math.Min((long)(free * 0.7), 24L << 30); // 70% da RAM livre, até 24 GB
            int threads = o.Cpu ? 2 : Math.Max(2, cores / 2);
            long perThread = target / threads;
            for (int i = 0; i < threads; i++)
            {
                int seed = i;
                workers.Add(new Thread(() => RamLoop(perThread, seed, ref ramErrors, ref ramBytes, ct)) { IsBackground = true, Priority = ThreadPriority.BelowNormal });
            }
        }
        workers.ForEach(t => t.Start());

        var end = TimeSpan.FromMinutes(o.Minutes);
        try
        {
            while (sw.Elapsed < end && !ct.IsCancellationRequested)
            {
                await Task.Delay(1000, ct);
                var pc = await SensorHub.UpdateAsync();
                var temp = SensorHub.Max(pc, SensorType.Temperature, HardwareType.Cpu);
                var load = SensorHub.All(pc).FirstOrDefault(x => x.Hw.HardwareType == HardwareType.Cpu && x.S.SensorType == SensorType.Load && x.S.Name == "CPU Total").S?.Value;
                if (temp is float t) maxTemp = Math.Max(maxTemp, t);
                // freio do processador: a cada 3 s, depois de 20 s de aquecimento, só com a CPU em carga
                if (o.Cpu && sw.Elapsed.TotalSeconds >= 20 && (int)sw.Elapsed.TotalSeconds % 3 == 0 && Throttle.LimitNow() is int lim)
                    throttle.Add(new ThrottleSample(lim, temp));
                progress.Report(new StressLive(sw.Elapsed, temp, maxTemp, load, Interlocked.Read(ref ramBytes), Interlocked.Read(ref ramErrors)));
                if (temp >= o.TempLimit) { reason = $"a CPU chegou a {temp:0} °C (limite {o.TempLimit} °C)"; stop.Cancel(); }
                if (Interlocked.Read(ref ramErrors) > 0) { reason = "erro de memória encontrado"; stop.Cancel(); }
            }
        }
        catch (OperationCanceledException) { if (reason == "") reason = "cancelado por você"; }
        finally { stop.Cancel(); }
        workers.ForEach(t => t.Join(5000));
        GC.Collect();

        int whea = await Task.Run(() => WheaSince(start));
        var result = new StressResult(sw.Elapsed, reason == "", reason, maxTemp, ramErrors, whea, ramBytes, Throttle.Explain(throttle));
        Log.Write($"Teste de estabilidade: {result.Ran:mm\\:ss}, máx. {maxTemp:0} °C, RAM {ramErrors} erros, WHEA {whea}. {result.Verdict}");
        return result;
    }

    static void CpuLoop(CancellationToken ct)
    {
        // Ponto flutuante e inteiros misturados, sem pausa: aquece e exercita a CPU inteira.
        double a = 1.0001, b = 0.9999;
        ulong x = 0x9E3779B97F4A7C15;
        while (!ct.IsCancellationRequested)
            for (int i = 0; i < 200_000; i++)
            {
                a = Math.Sqrt(a * b + 1.5) * Math.Sin(a) + Math.Cos(b);
                b = a * 0.5 + b * 0.5 + 1e-9;
                x ^= x << 13; x ^= x >> 7; x ^= x << 17;
                if (double.IsNaN(a)) a = 1.0001 + (x & 7);
            }
    }

    static void RamLoop(long bytes, int seed, ref long errors, ref long tested, CancellationToken ct)
    {
        const int chunk = 64 << 20; // 64 MB por bloco
        var blocks = new List<ulong[]>();
        try
        {
            for (long done = 0; done + chunk <= bytes && !ct.IsCancellationRequested; done += chunk)
                blocks.Add(GC.AllocateUninitializedArray<ulong>(chunk / 8));
        }
        catch (OutOfMemoryException) { /* usa o que conseguiu */ }

        ulong pass = (ulong)seed * 1_000_003;
        while (!ct.IsCancellationRequested)
        {
            pass++;
            foreach (var blk in blocks)
            {
                if (ct.IsCancellationRequested) return;
                ulong v = pass * 0x9E3779B97F4A7C15;
                for (int i = 0; i < blk.Length; i++) { v ^= v << 13; v ^= v >> 7; v ^= v << 17; blk[i] = v; }
                v = pass * 0x9E3779B97F4A7C15;
                for (int i = 0; i < blk.Length; i++)
                {
                    v ^= v << 13; v ^= v >> 7; v ^= v << 17;
                    if (blk[i] != v) Interlocked.Increment(ref errors);
                }
                Interlocked.Add(ref tested, (long)blk.Length * 8);
            }
        }
    }

    static long FreeRamBytes()
    {
        var os = Sys.Wmi("SELECT FreePhysicalMemory FROM Win32_OperatingSystem").FirstOrDefault();
        return (os?.L("FreePhysicalMemory") ?? 2_000_000) * 1024;
    }

    static int WheaSince(DateTime start)
    {
        long ms = (long)(DateTime.Now - start).TotalMilliseconds + 5000;
        var q = new EventLogQuery("System", PathType.LogName,
            $"*[System[Provider[@Name='Microsoft-Windows-WHEA-Logger'] and TimeCreated[timediff(@SystemTime) <= {ms}]]]");
        int n = 0;
        try
        {
            using var r = new EventLogReader(q);
            while (r.ReadEvent() is { } e) { e.Dispose(); n++; }
        }
        catch (Exception e) { Log.Write("WHEA: " + e.Message); }
        return n;
    }
}
