using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Windows.Threading;
using Zelo.Core;

namespace Zelo.Services;

public class GameProfile : Bindable
{
    string _exe = "", _close = "";
    bool _high = true, _overlay = true, _enabled = true;

    /// <summary>Nome do processo do jogo, sem ".exe" (ex.: "cs2", "valorant").</summary>
    public string Exe { get => _exe; set { if (Set(ref _exe, value.Trim().Replace(".exe", "", StringComparison.OrdinalIgnoreCase))) GameProfiles.Save(); } }
    public bool Enabled { get => _enabled; set { if (Set(ref _enabled, value)) GameProfiles.Save(); } }
    public bool HighPerformance { get => _high; set { if (Set(ref _high, value)) GameProfiles.Save(); } }
    public bool Overlay { get => _overlay; set { if (Set(ref _overlay, value)) GameProfiles.Save(); } }
    /// <summary>Programas para fechar enquanto o jogo roda, separados por vírgula (ex.: "OneDrive, Teams").</summary>
    public string CloseApps { get => _close; set { if (Set(ref _close, value)) GameProfiles.Save(); } }
}

/// <summary>
/// Perfis por jogo. A cada 3 s o Zelo olha se algum jogo com perfil abriu. Quando abre: plano de energia de alto
/// desempenho, overlay e fechamento dos programas escolhidos. Quando o jogo fecha, tudo volta como estava,
/// inclusive reabrindo os programas que foram fechados. Funciona enquanto o Zelo estiver aberto.
/// </summary>
public static class GameProfiles
{
    const string File = "perfis-jogos.json";
    const string HighPerf = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";

    static List<GameProfile>? _all;
    static bool _loading;
    public static List<GameProfile> All
    {
        get
        {
            if (_all != null) return _all;
            _loading = true;
            _all = Store.Load<List<GameProfile>>(File);
            _loading = false;
            return _all;
        }
    }

    public static void Save() { if (!_loading && _all != null) Store.Save(File, _all); }

    public static void Add(string exe)
    {
        exe = exe.Trim().Replace(".exe", "", StringComparison.OrdinalIgnoreCase);
        if (exe.Length == 0 || All.Any(p => p.Exe.Equals(exe, StringComparison.OrdinalIgnoreCase))) return;
        _loading = true;
        All.Add(new GameProfile { Exe = exe });
        _loading = false;
        Save();
    }

    public static void Remove(GameProfile p) { All.Remove(p); Save(); }

    // ---------- Vigia ----------

    static readonly DispatcherTimer Timer = new() { Interval = TimeSpan.FromSeconds(3) };
    static GameProfile? _active;
    static string? _previousPlan;
    static bool _overlayByUs;
    static readonly List<string> Closed = [];

    public static string? ActiveGame => _active?.Exe;

    public static void StartWatching()
    {
        Timer.Tick += (_, _) => Check();
        Timer.Start();
    }

    static void Check()
    {
        try
        {
            if (_active != null)
            {
                if (!Running(_active.Exe)) Deactivate();
                return;
            }
            foreach (var p in All.Where(p => p.Enabled && p.Exe.Length > 0))
                if (Running(p.Exe)) { Activate(p); break; }
        }
        catch (Exception e) { Log.Write("Perfis por jogo: " + e.Message); }
    }

    static void Activate(GameProfile p)
    {
        _active = p;
        var done = new List<string>();
        if (p.HighPerformance)
        {
            _previousPlan = ActivePlan();
            if (_previousPlan != HighPerf && Run("powercfg.exe", "/setactive " + HighPerf) == 0) done.Add("alto desempenho");
            else _previousPlan = null;
        }
        if (p.Overlay && !OverlayWindow.IsOpen) { OverlayWindow.Toggle(); _overlayByUs = true; done.Add("overlay"); }

        Closed.Clear();
        foreach (var name in p.CloseApps.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            foreach (var proc in Process.GetProcessesByName(name.Replace(".exe", "", StringComparison.OrdinalIgnoreCase)))
            {
                try
                {
                    var path = proc.MainModule?.FileName;
                    if (!proc.CloseMainWindow() || !proc.WaitForExit(3000)) proc.Kill(true);
                    if (path != null && !Closed.Contains(path)) Closed.Add(path);
                    done.Add("fechou " + name);
                }
                catch (Exception e) { Log.Write($"Perfis: não fechou {name}: {e.Message}"); }
                finally { proc.Dispose(); }
            }
        Log.Write($"Perfil de jogo ativado: {p.Exe} ({string.Join(", ", done)})");
        GameActions.Notify($"{p.Exe} abriu: perfil aplicado ({(done.Count > 0 ? string.Join(", ", done) : "nada a mudar")}).");
    }

    static void Deactivate()
    {
        var p = _active!;
        _active = null;
        if (_previousPlan != null) Run("powercfg.exe", "/setactive " + _previousPlan);
        _previousPlan = null;
        if (_overlayByUs && OverlayWindow.IsOpen) OverlayWindow.Toggle();
        _overlayByUs = false;
        foreach (var path in Closed)
            try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true, WindowStyle = ProcessWindowStyle.Minimized }); }
            catch (Exception e) { Log.Write($"Perfis: não reabriu {path}: {e.Message}"); }
        int reopened = Closed.Count;
        Closed.Clear();
        Log.Write($"Perfil de jogo desfeito: {p.Exe}");
        GameActions.Notify($"{p.Exe} fechou: tudo voltou ao normal" + (reopened > 0 ? $" ({reopened} programa(s) reaberto(s))." : "."));
    }

    static bool Running(string name)
    {
        var ps = Process.GetProcessesByName(name);
        foreach (var p in ps) p.Dispose();
        return ps.Length > 0;
    }

    static int Run(string file, string args)
    {
        using var proc = Process.Start(new ProcessStartInfo(file, args) { UseShellExecute = false, CreateNoWindow = true });
        proc!.WaitForExit(15_000);
        return proc.ExitCode;
    }

    static string? ActivePlan()
    {
        using var proc = Process.Start(new ProcessStartInfo("powercfg.exe", "/getactivescheme")
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true });
        var o = proc!.StandardOutput.ReadToEnd();
        proc.WaitForExit(15_000);
        var m = Regex.Match(o, "[0-9a-fA-F]{8}-[0-9a-fA-F-]{27}");
        return m.Success ? m.Value.ToLowerInvariant() : null;
    }
}
