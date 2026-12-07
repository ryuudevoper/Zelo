using System.Diagnostics;
using System.Globalization;
using Microsoft.Win32;
using Zelo.Core;

namespace Zelo.Services;

public class ProgramEntry : Pick
{
    public required string Name { get; init; }
    public string Publisher { get; init; } = "";
    public string Version { get; init; } = "";
    public string InstallLocation { get; init; } = "";
    public string Icon { get; init; } = "";
    public string UninstallString { get; init; } = "";
    public DateTime Installed { get; init; }
    public string InstalledText => Fmt.Date(Installed);
    public long Size { get; set; }
    public string SizeText => Size > 0 ? Fmt.Bytes(Size) : "—";

    DateTime _lastUsed;
    public DateTime LastUsed { get => _lastUsed; set { Set(ref _lastUsed, value); Raise(nameof(LastUsedText)); } }
    public string LastUsedText => LastUsed == DateTime.MinValue ? "sem registro" : Fmt.Ago(LastUsed);
    public int DaysUnused => LastUsed == DateTime.MinValue ? int.MaxValue : (int)(DateTime.Now - LastUsed).TotalDays;

    /// <summary>Pasta do programa: InstallLocation ou, se faltar, a pasta do ícone.</summary>
    public string Folder
    {
        get
        {
            if (InstallLocation.Length > 0 && Directory.Exists(InstallLocation)) return InstallLocation;
            var exe = Programs.ExePath(Icon);
            var dir = exe.Length > 0 ? Path.GetDirectoryName(exe) ?? "" : "";
            return Directory.Exists(dir) && !Programs.IsSharedFolder(dir) ? dir : "";
        }
    }
}

public static class Programs
{
    const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    /// <summary>Programas instalados (como em "Aplicativos instalados"), sem atualizações e componentes do sistema.</summary>
    public static List<ProgramEntry> Installed()
    {
        var map = new Dictionary<string, ProgramEntry>(StringComparer.OrdinalIgnoreCase);
        void Read(RegistryKey root)
        {
            using var k = root.OpenSubKey(UninstallKey);
            if (k == null) return;
            foreach (var n in k.GetSubKeyNames())
            {
                try
                {
                    using var s = k.OpenSubKey(n);
                    if (s?.GetValue("DisplayName") is not string name || name.Trim().Length == 0) continue;
                    if (s.GetValue("SystemComponent") is 1 || s.GetValue("ParentKeyName") != null) continue;
                    if (s.GetValue("ReleaseType") is string rt && (rt.Contains("Update") || rt.Contains("Hotfix"))) continue;
                    var e = new ProgramEntry
                    {
                        Name = name.Trim(),
                        Publisher = (s.GetValue("Publisher") as string ?? "").Trim(),
                        Version = s.GetValue("DisplayVersion") as string ?? "",
                        InstallLocation = (s.GetValue("InstallLocation") as string ?? "").Trim().Trim('"'),
                        Icon = s.GetValue("DisplayIcon") as string ?? "",
                        UninstallString = s.GetValue("UninstallString") as string ?? "",
                        Installed = DateTime.TryParseExact(s.GetValue("InstallDate") as string, "yyyyMMdd",
                            CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : DateTime.MinValue,
                        Size = s.GetValue("EstimatedSize") is int kb ? kb * 1024L : 0,
                    };
                    map.TryAdd(e.Name + "|" + e.Version, e);
                }
                catch { /* chave protegida ou corrompida */ }
            }
        }
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            using (var hk = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view)) Read(hk);
        Read(Registry.CurrentUser);
        return map.Values.OrderBy(p => p.Name).ToList();
    }

    /// <summary>
    /// Data da última execução de cada .exe, pela pasta Prefetch do Windows.
    /// O nome no Prefetch é o nome do .exe em maiúsculas, cortado em 29 caracteres.
    /// </summary>
    public static Dictionary<string, DateTime> PrefetchTimes()
    {
        var d = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Prefetch");
        try
        {
            foreach (var f in Directory.EnumerateFiles(dir, "*.pf"))
            {
                var n = Path.GetFileName(f);
                int i = n.LastIndexOf('-');
                if (i <= 0) continue;
                var exe = n[..i];
                var t = File.GetLastWriteTime(f);
                if (!d.TryGetValue(exe, out var old) || t > old) d[exe] = t;
            }
        }
        catch (Exception e) { Log.Write("Prefetch: " + e.Message); }
        return d;
    }

    static string PrefetchName(string exe)
    {
        var n = Path.GetFileName(exe).ToUpperInvariant();
        return n.Length > 29 ? n[..29] : n;
    }

    static readonly string[] HelperExe = ["unins", "uninst", "setup", "update", "crash", "report", "helper", "install", "elevat"];

    /// <summary>Preenche LastUsed e o tamanho real olhando os .exe da pasta do programa.</summary>
    public static void FillUsage(IEnumerable<ProgramEntry> programs, CancellationToken ct)
    {
        var pf = PrefetchTimes();
        if (pf.Count == 0) return;
        foreach (var p in programs)
        {
            ct.ThrowIfCancellationRequested();
            var dir = p.Folder;
            if (dir.Length == 0) continue;
            DateTime last = DateTime.MinValue;
            try
            {
                var opt = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 2, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
                foreach (var exe in Directory.EnumerateFiles(dir, "*.exe", opt).Take(300))
                {
                    var name = Path.GetFileName(exe).ToLowerInvariant();
                    if (HelperExe.Any(name.Contains)) continue;
                    if (pf.TryGetValue(PrefetchName(exe), out var t) && t > last) last = t;
                }
            }
            catch { }
            if (last != DateTime.MinValue) p.LastUsed = last;
        }
    }

    public static bool IsSharedFolder(string dir)
    {
        var n = Path.GetFullPath(dir).TrimEnd('\\');
        return n.Equals(Environment.GetFolderPath(Environment.SpecialFolder.Windows), StringComparison.OrdinalIgnoreCase) ||
               n.Equals(Environment.SystemDirectory, StringComparison.OrdinalIgnoreCase) ||
               n.Equals(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), StringComparison.OrdinalIgnoreCase) ||
               n.Equals(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Tira o caminho do .exe de um comando como "C:\x\app.exe" -flag ou C:\x\app.exe,0.</summary>
    public static string ExePath(string command)
    {
        var c = Environment.ExpandEnvironmentVariables(command ?? "").Trim();
        if (c.Length == 0) return "";
        if (c.StartsWith('"'))
        {
            int end = c.IndexOf('"', 1);
            return end > 1 ? c[1..end] : c.Trim('"');
        }
        int exe = c.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (exe > 0) return c[..(exe + 4)];
        int comma = c.IndexOf(',');
        return comma > 0 ? c[..comma] : c.Split(' ')[0];
    }

    /// <summary>Abre o desinstalador do próprio programa (com a janela dele, para o usuário acompanhar).</summary>
    public static void Uninstall(ProgramEntry p)
    {
        var cmd = p.UninstallString.Trim();
        if (cmd.Length == 0) throw new InvalidOperationException("Esse programa não informa como ser desinstalado.");
        Log.Write($"Desinstalação aberta: {p.Name} → {cmd}");
        string file, args;
        if (cmd.StartsWith("MsiExec", StringComparison.OrdinalIgnoreCase))
        {
            file = "msiexec.exe";
            args = cmd[(cmd.IndexOf(' ') + 1)..].Replace("/I{", "/X{", StringComparison.OrdinalIgnoreCase);
        }
        else
        {
            file = ExePath(cmd);
            args = cmd.StartsWith('"') ? cmd[(cmd.IndexOf('"', 1) + 1)..].Trim() : cmd[Math.Min(cmd.Length, file.Length)..].Trim();
        }
        Process.Start(new ProcessStartInfo(file, args) { UseShellExecute = true });
    }
}
