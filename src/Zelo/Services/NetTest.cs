using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using Zelo.Core;

namespace Zelo.Services;

public class PingResult
{
    public required string Name { get; init; }
    public required string Address { get; init; }
    public int Sent { get; init; }
    public int Lost { get; init; }
    public double Avg { get; init; }
    public double Min { get; init; }
    public double Max { get; init; }
    public double Jitter { get; init; }
    public double LossPct => Sent == 0 ? 0 : 100.0 * Lost / Sent;
    public string AvgText => Sent == Lost ? "sem resposta" : $"{Avg:0} ms";
    public string JitterText => Sent == Lost ? "—" : $"{Jitter:0.0} ms";
    public string LossText => $"{LossPct:0}%";
    public string RangeText => Sent == Lost ? "—" : $"{Min:0}–{Max:0} ms";
    public Severity Level => LossPct >= 2 || Jitter > 15 || Avg > 120 ? Severity.Atencao : Severity.Ok;
}

public class DnsResult
{
    public required string Name { get; init; }
    public required string Address { get; init; }
    public double Ms { get; init; }
    public bool Ok { get; init; }
    public bool Current { get; init; }
    public string MsText => Ok ? $"{Ms:0} ms" : "não respondeu";
    public string Note => Current ? "o que você usa hoje" : "";
}

/// <summary>
/// Teste de conexão em três pontos: roteador (gateway), internet (DNS públicos) e um servidor escolhido.
/// Comparar os três mostra onde está o problema: rede de casa, provedor ou o servidor do jogo.
/// </summary>
public static class NetTest
{
    public static string? Gateway() =>
        NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(n => n.GetIPProperties().GatewayAddresses)
            .Select(g => g.Address)
            .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !a.Equals(IPAddress.Any))?.ToString();

    /// <summary>Conexão ativa: tipo e, se for Wi-Fi, o sinal (%).</summary>
    public static async Task<(string Kind, int? Signal)> Link()
    {
        var up = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.GetIPProperties().GatewayAddresses.Count > 0)
            .FirstOrDefault();
        if (up == null) return ("Sem conexão", null);
        if (up.NetworkInterfaceType != NetworkInterfaceType.Wireless80211)
            return ($"Cabo ({up.Speed / 1_000_000} Mbps)", null);
        var (_, o) = await Sys.Run("netsh.exe", "wlan show interfaces", 10_000);
        // Linha "Sinal : 87%" (pt) ou "Signal : 87%" (en)
        var m = Regex.Match(o, @"(Sinal|Signal)\s*:\s*(\d+)%");
        return ("Wi-Fi", m.Success ? int.Parse(m.Groups[2].Value) : null);
    }

    public static async Task<PingResult> Ping(string name, string address, int count, CancellationToken ct)
    {
        var times = new List<double>();
        int lost = 0;
        using var p = new Ping();
        for (int i = 0; i < count; i++)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var r = await p.SendPingAsync(address, 1500);
                if (r.Status == IPStatus.Success) times.Add(r.RoundtripTime); else lost++;
            }
            catch { lost++; }
            await Task.Delay(150, ct);
        }
        double jitter = 0;
        for (int i = 1; i < times.Count; i++) jitter += Math.Abs(times[i] - times[i - 1]);
        if (times.Count > 1) jitter /= times.Count - 1;
        return new PingResult
        {
            Name = name, Address = address, Sent = count, Lost = lost,
            Avg = times.Count > 0 ? times.Average() : 0, Min = times.Count > 0 ? times.Min() : 0,
            Max = times.Count > 0 ? times.Max() : 0, Jitter = jitter,
        };
    }

    /// <summary>Explica o resultado: onde provavelmente está o problema.</summary>
    public static string Diagnose(PingResult? gw, PingResult net, string kind, int? signal)
    {
        var lines = new List<string>();
        bool gwBad = gw != null && gw.Level != Severity.Ok;
        bool netBad = net.Level != Severity.Ok;
        if (gwBad)
            lines.Add(kind == "Wi-Fi"
                ? "O problema está entre o PC e o roteador (Wi-Fi). Chegue mais perto do roteador, use a rede de 5 GHz ou, para jogar, prefira cabo."
                : "O problema está entre o PC e o roteador. Teste outro cabo ou outra porta do roteador e reinicie o roteador.");
        else if (netBad)
            lines.Add("A rede de casa está boa, mas a internet oscila. Provavelmente é o provedor: reinicie o modem e, se continuar, registre reclamação com os números deste teste.");
        else
            lines.Add("Conexão estável: sem perda de pacotes e com pouca variação.");
        if (kind == "Wi-Fi" && signal is int s && s < 60)
            lines.Add($"O sinal do Wi-Fi está em {s}%. Abaixo de 60% costuma dar picos de ping.");
        return string.Join(" ", lines);
    }

    // ---------- DNS ----------

    static readonly (string Name, string Ip)[] PublicDns =
    [
        ("Cloudflare", "1.1.1.1"), ("Google", "8.8.8.8"), ("Quad9", "9.9.9.9"), ("OpenDNS", "208.67.222.222"),
    ];

    public static List<string> SystemDns() =>
        NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up)
            .SelectMany(n => n.GetIPProperties().DnsAddresses)
            .Where(a => a.AddressFamily == AddressFamily.InterNetwork)
            .Select(a => a.ToString()).Distinct().ToList();

    /// <summary>Tempo médio (3 domínios) de cada servidor DNS respondendo a uma consulta de verdade.</summary>
    public static async Task<List<DnsResult>> DnsBench(CancellationToken ct)
    {
        var current = SystemDns();
        var servers = current.Select(ip => (Name: "Atual (" + ip + ")", Ip: ip))
            .Concat(PublicDns.Where(d => !current.Contains(d.Ip))).ToList();
        string[] domains = ["google.com", "microsoft.com", "steampowered.com"];
        var list = new List<DnsResult>();
        foreach (var (name, ip) in servers)
        {
            var times = new List<double>();
            foreach (var d in domains)
            {
                ct.ThrowIfCancellationRequested();
                var t = await Query(ip, d);
                if (t is double ms) times.Add(ms);
            }
            list.Add(new DnsResult
            {
                Name = name, Address = ip, Ok = times.Count > 0, Ms = times.Count > 0 ? times.Average() : 0,
                Current = current.Contains(ip),
            });
        }
        return list.OrderBy(d => d.Ok ? 0 : 1).ThenBy(d => d.Ms).ToList();
    }

    /// <summary>Consulta DNS tipo A por UDP, direto no servidor. Devolve o tempo em ms ou null.</summary>
    static async Task<double?> Query(string server, string domain)
    {
        var q = new List<byte> { 0x12, 0x34, 0x01, 0x00, 0, 1, 0, 0, 0, 0, 0, 0 };
        foreach (var label in domain.Split('.'))
        {
            q.Add((byte)label.Length);
            q.AddRange(System.Text.Encoding.ASCII.GetBytes(label));
        }
        q.AddRange([0, 0, 1, 0, 1]);
        using var udp = new UdpClient();
        try
        {
            udp.Connect(IPAddress.Parse(server), 53);
            var sw = Stopwatch.StartNew();
            await udp.SendAsync(q.ToArray());
            var recv = udp.ReceiveAsync();
            if (await Task.WhenAny(recv, Task.Delay(2000)) != recv) return null;
            var r = recv.Result.Buffer;
            return r.Length > 3 && r[0] == 0x12 && r[1] == 0x34 ? sw.Elapsed.TotalMilliseconds : null;
        }
        catch { return null; }
    }
}
