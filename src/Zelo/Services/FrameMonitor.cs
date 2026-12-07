using System.Diagnostics;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Session;
using Zelo.Core;

namespace Zelo.Services;

public record FrameStats(int Pid, string Name, double Fps, double Avg, double Low1, double Low01, double Min, double Max,
    double FrameTimeMs, int Frames, TimeSpan Duration);

public class PresentingApp
{
    public required int Pid { get; init; }
    public required string Name { get; init; }
    public double Fps { get; init; }
    public string FpsText => $"{Fps:0} FPS";
}

/// <summary>
/// Mede FPS do jeito do PresentMon (Intel, MIT): escuta, por ETW, os eventos que o Windows gera a cada quadro
/// apresentado (DXGI = DirectX 10/11/12, D3D9). Não injeta nada no jogo, então não mexe com anticheat.
/// Precisa de administrador. Jogos em Vulkan/OpenGL puro podem não aparecer.
/// </summary>
public sealed class FrameMonitor : IDisposable
{
    static readonly Guid Dxgi = new("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9");
    static readonly Guid D3D9 = new("783ACA0A-790E-4D7F-8451-AA850511C6B9");
    const string SessionName = "Zelo-Quadros";

    public static FrameMonitor Shared { get; } = new();

    readonly object _gate = new();
    // Por processo: horários (ms) dos últimos quadros.
    readonly Dictionary<int, Queue<double>> _recent = new();
    readonly Stopwatch _clock = Stopwatch.StartNew();
    TraceEventSession? _session;
    Thread? _thread;

    // Sessão gravada (para média, 1% e 0,1% low da partida inteira)
    int _recordPid = -1;
    readonly List<double> _recordTimes = [];
    public bool Recording => _recordPid > 0;

    public bool Running => _session != null;
    public string? Error { get; private set; }

    public bool Start()
    {
        if (_session != null) return true;
        if (!Sys.IsAdmin) { Error = "A medição de FPS precisa do Zelo aberto como administrador."; return false; }
        try
        {
            // Sobra de uma execução anterior que fechou sem limpar.
            TraceEventSession.GetActiveSession(SessionName)?.Stop(true);
            var s = new TraceEventSession(SessionName) { StopOnDispose = true };
            s.EnableProvider(Dxgi, TraceEventLevel.Informational);
            s.EnableProvider(D3D9, TraceEventLevel.Informational);
            // AllEvents recebe tudo, inclusive eventos que a biblioteca não sabe decodificar
            // (Dynamic.All só entrega os decodificados, e os do DXGI podem não vir por ali).
            s.Source.AllEvents += OnEvent;
            _session = s;
            _clock.Restart(); // mesma origem do carimbo de tempo dos eventos (início da sessão)
            _thread = new Thread(() => { try { s.Source.Process(); } catch (Exception e) { Log.Write("ETW: " + e.Message); } })
            { IsBackground = true, Name = "Zelo FPS" };
            _thread.Start();
            Log.Write("Medição de FPS iniciada");
            return true;
        }
        catch (Exception e)
        {
            Error = "Não foi possível iniciar a medição: " + e.Message;
            Log.Write(Error);
            _session = null;
            return false;
        }
    }

    public void Stop()
    {
        try { _session?.Dispose(); } catch { }
        _session = null;
    }

    public void Dispose() => Stop();

    // Contagem bruta por provedor/evento, para o relatório de teste.
    readonly Dictionary<string, long> _raw = new();
    public Dictionary<string, long> RawCounts() { lock (_gate) return new(_raw); }

    void OnEvent(TraceEvent e)
    {
        // DXGI Present_Start = 42; D3D9 Present_Start = 1
        bool present = (e.ProviderGuid == Dxgi && (int)e.ID == 42) || (e.ProviderGuid == D3D9 && (int)e.ID == 1);
        // O Windows entrega os eventos em lotes (cerca de 1 por segundo). Por isso a hora usada é o carimbo
        // de tempo do próprio evento, e não a hora em que ele chegou aqui.
        double t = e.TimeStampRelativeMSec;
        lock (_gate)
        {
            var key = $"{(e.ProviderGuid == Dxgi ? "DXGI" : e.ProviderGuid == D3D9 ? "D3D9" : e.ProviderGuid.ToString())} evento {(int)e.ID}";
            _raw[key] = _raw.GetValueOrDefault(key) + 1;
            if (!present) return;
            if (!_recent.TryGetValue(e.ProcessID, out var q)) _recent[e.ProcessID] = q = new Queue<double>();
            q.Enqueue(t);
            while (q.Count > 0 && t - q.Peek() > 10_000) q.Dequeue(); // guarda 10 s
            if (e.ProcessID == _recordPid) _recordTimes.Add(t);
        }
    }

    /// <summary>Programas que estão desenhando quadros agora (jogos, navegador, players…), do mais rápido ao mais lento.</summary>
    public List<PresentingApp> Apps()
    {
        double now = _clock.Elapsed.TotalMilliseconds;
        var list = new List<PresentingApp>();
        lock (_gate)
        {
            foreach (var (pid, q) in _recent)
            {
                if (q.Count < 2) continue;
                double last = q.Last();
                if (now - last > 3000) continue; // parou de desenhar (o lote atrasa até ~1 s)
                int n = q.Count(x => last - x < 1000);
                if (n < 2) continue;
                list.Add(new PresentingApp { Pid = pid, Name = NameOf(pid), Fps = n });
            }
        }
        return list.Where(a => a.Name != "dwm" && a.Name != "Zelo").OrderByDescending(a => a.Fps).ToList();
    }

    static readonly Dictionary<int, string> Names = new();
    static string NameOf(int pid)
    {
        if (Names.TryGetValue(pid, out var n)) return n;
        try { using var p = Process.GetProcessById(pid); n = p.ProcessName; } catch { n = $"PID {pid}"; }
        return Names[pid] = n;
    }

    /// <summary>Estatísticas dos últimos 10 s (ou da gravação, se estiver gravando esse processo).</summary>
    public FrameStats? Stats(int pid)
    {
        double[] times;
        lock (_gate)
        {
            if (Recording && pid == _recordPid && _recordTimes.Count > 2) times = _recordTimes.ToArray();
            else if (_recent.TryGetValue(pid, out var q) && q.Count > 2) times = q.ToArray();
            else return null;
        }
        return Compute(pid, NameOf(pid), times, times[^1]);
    }

    /// <summary>Tempos de quadro (ms) mais recentes, para o gráfico.</summary>
    public double[] FrameTimes(int pid, int max = 240)
    {
        lock (_gate)
        {
            if (!_recent.TryGetValue(pid, out var q) || q.Count < 2) return [];
            var t = q.ToArray();
            int start = Math.Max(1, t.Length - max);
            var r = new double[t.Length - start];
            for (int i = start; i < t.Length; i++) r[i - start] = t[i] - t[i - 1];
            return r;
        }
    }

    public static FrameStats Compute(int pid, string name, double[] times, double now)
    {
        var ft = new double[times.Length - 1];
        for (int i = 1; i < times.Length; i++) ft[i - 1] = times[i] - times[i - 1];
        double span = times[^1] - times[0];
        int lastSecond = times.Count(x => now - x < 1000); // quadros no último segundo medido
        var sorted = ft.OrderBy(x => x).ToArray();
        // "1% low" = FPS médio dos 1% piores quadros (como CapFrameX e reviews de hardware).
        // Mostra engasgos que a média esconde. Mesma ideia para 0,1%.
        double Worst(double share)
        {
            int n = Math.Max(1, (int)Math.Round(sorted.Length * share));
            return sorted.Skip(sorted.Length - n).Average();
        }
        double avg = span > 0 ? ft.Length / (span / 1000) : 0;
        return new FrameStats(pid, name,
            Fps: lastSecond,
            Avg: avg,
            Low1: 1000 / Worst(0.01),
            Low01: 1000 / Worst(0.001),
            Min: 1000 / sorted[^1],
            Max: 1000 / Math.Max(0.1, sorted[0]),
            FrameTimeMs: ft.Length > 0 ? ft.TakeLast(30).Average() : 0,
            Frames: ft.Length,
            Duration: TimeSpan.FromMilliseconds(span));
    }

    // ---------- Gravação ----------

    public void StartRecording(int pid)
    {
        lock (_gate) { _recordPid = pid; _recordTimes.Clear(); }
        Log.Write($"Gravação de FPS iniciada: {NameOf(pid)}");
    }

    /// <summary>Para a gravação e devolve o resumo e os tempos de quadro (para CSV).</summary>
    public (GameSession? Session, double[] FrameTimes) StopRecording()
    {
        double[] times; int pid;
        lock (_gate) { times = _recordTimes.ToArray(); pid = _recordPid; _recordPid = -1; _recordTimes.Clear(); }
        if (times.Length < 10) return (null, []);
        var s = Compute(pid, NameOf(pid), times, times[^1]);
        var ft = new double[times.Length - 1];
        for (int i = 1; i < times.Length; i++) ft[i - 1] = times[i] - times[i - 1];
        var session = new GameSession
        {
            When = DateTime.Now, Game = s.Name, Seconds = s.Duration.TotalSeconds,
            Avg = s.Avg, Low1 = s.Low1, Low01 = s.Low01, Min = s.Min, Max = s.Max, Frames = s.Frames,
        };
        GameSession.Add(session);
        Log.Write($"Gravação de FPS: {s.Name} {s.Duration:mm\\:ss} média {s.Avg:0.0} 1% {s.Low1:0.0}");
        return (session, ft);
    }
}

public class GameSession
{
    public DateTime When { get; set; }
    public string Game { get; set; } = "";
    public double Seconds { get; set; }
    public double Avg { get; set; }
    public double Low1 { get; set; }
    public double Low01 { get; set; }
    public double Min { get; set; }
    public double Max { get; set; }
    public int Frames { get; set; }

    public string WhenText => When.ToString("dd/MM/yyyy HH:mm");
    public string DurationText => TimeSpan.FromSeconds(Seconds).ToString(@"mm\:ss");

    const string File = "fps-sessoes.json";
    public static List<GameSession> All() => Store.Load<List<GameSession>>(File);
    public static void Add(GameSession s)
    {
        var all = All();
        all.Add(s);
        Store.Save(File, all.TakeLast(500).ToList());
    }
}
