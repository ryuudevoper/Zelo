using System.Diagnostics;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Session;
using Zelo.Core;

namespace Zelo.Services;

public class NetProcess
{
    public required int Pid { get; init; }
    public required string Name { get; init; }
    public long Down { get; set; }
    public long Up { get; set; }
    public double DownRate { get; set; }
    public double UpRate { get; set; }
    public string DownText => Fmt.Bytes(Down);
    public string UpText => Fmt.Bytes(Up);
    public string RateText => $"↓ {Fmt.Bytes(DownRate)}/s · ↑ {Fmt.Bytes(UpRate)}/s";
}

/// <summary>
/// Quem está usando a internet: soma os bytes enviados e recebidos por programa a partir dos eventos
/// de rede do próprio Windows (provedor Microsoft-Windows-Kernel-Network, por ETW). Só conta tamanhos;
/// não lê o conteúdo de nada. Precisa de administrador. Só mede enquanto a página está aberta.
/// </summary>
public sealed class NetUsage : IDisposable
{
    static readonly Guid KernelNetwork = new("7DD42A49-5329-4832-8DFD-43D979153A88");
    const string SessionName = "Zelo-Rede";

    readonly object _gate = new();
    readonly Dictionary<int, (long Down, long Up)> _totals = [];
    readonly Dictionary<int, (long Down, long Up)> _last = [];
    readonly Dictionary<int, string> _names = [];
    TraceEventSession? _session;
    DateTime _lastSnap = DateTime.Now;

    public string? Error { get; private set; }
    public bool Running => _session != null;

    public bool Start()
    {
        if (_session != null) return true;
        if (!Sys.IsAdmin) { Error = "Precisa do Zelo aberto como administrador."; return false; }
        try
        {
            TraceEventSession.GetActiveSession(SessionName)?.Stop(true);
            var s = new TraceEventSession(SessionName) { StopOnDispose = true };
            // 0x10 = KERNEL_NETWORK_KEYWORD_IPV4, 0x20 = IPV6
            s.EnableProvider(KernelNetwork, TraceEventLevel.Informational, 0x30);
            s.Source.AllEvents += OnEvent;
            _session = s;
            new Thread(() => { try { s.Source.Process(); } catch (Exception e) { Log.Write("Rede por programa: " + e.Message); } })
                { IsBackground = true, Name = "Zelo-Rede" }.Start();
            return true;
        }
        catch (Exception e)
        {
            Error = "Não foi possível ligar a medição: " + e.Message;
            Log.Write(Error);
            _session = null;
            return false;
        }
    }

    // Eventos de envio e recebimento (TCP e UDP, IPv4 e IPv6).
    static readonly HashSet<int> Send = [10, 26, 42, 58], Recv = [11, 27, 43, 59];

    void OnEvent(TraceEvent e)
    {
        int id = (int)e.ID;
        bool send = Send.Contains(id), recv = Recv.Contains(id);
        if (!send && !recv) return;
        int pid; long size;
        try
        {
            pid = Convert.ToInt32(e.PayloadByName("PID") ?? e.ProcessID);
            size = Convert.ToInt64(e.PayloadByName("size") ?? 0);
        }
        catch { return; }
        if (pid <= 0 || size <= 0) return;
        lock (_gate)
        {
            _totals.TryGetValue(pid, out var t);
            _totals[pid] = send ? (t.Down, t.Up + size) : (t.Down + size, t.Up);
        }
    }

    /// <summary>Totais desde o início e velocidade desde a última consulta, por programa.</summary>
    public List<NetProcess> Snapshot()
    {
        var now = DateTime.Now;
        double secs = Math.Max(0.5, (now - _lastSnap).TotalSeconds);
        _lastSnap = now;
        Dictionary<int, (long Down, long Up)> copy;
        lock (_gate) copy = new(_totals);
        var list = new List<NetProcess>();
        foreach (var (pid, t) in copy)
        {
            _last.TryGetValue(pid, out var prev);
            _last[pid] = t;
            list.Add(new NetProcess
            {
                Pid = pid, Name = NameOf(pid), Down = t.Down, Up = t.Up,
                DownRate = (t.Down - prev.Down) / secs, UpRate = (t.Up - prev.Up) / secs,
            });
        }
        // Junta processos com o mesmo nome (navegadores abrem vários).
        return list.GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => new NetProcess
            {
                Pid = g.First().Pid, Name = g.Key, Down = g.Sum(x => x.Down), Up = g.Sum(x => x.Up),
                DownRate = g.Sum(x => x.DownRate), UpRate = g.Sum(x => x.UpRate),
            })
            .OrderByDescending(p => p.DownRate + p.UpRate).ThenByDescending(p => p.Down + p.Up).ToList();
    }

    string NameOf(int pid)
    {
        if (_names.TryGetValue(pid, out var n)) return n;
        try { n = pid == 4 ? "Sistema" : Process.GetProcessById(pid).ProcessName; }
        catch { n = $"Processo {pid} (fechado)"; }
        _names[pid] = n;
        return n;
    }

    public void Stop()
    {
        try { _session?.Dispose(); } catch { }
        _session = null;
    }

    public void Dispose() => Stop();
}
