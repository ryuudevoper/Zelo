using System.Diagnostics;
using Microsoft.Win32;
using Zelo.Core;

namespace Zelo.Services;

/// <summary>Uma pasta (ou padrão de arquivos) que pode ser limpa. MinAgeDays protege arquivos em uso agora.</summary>
public record Target(string Dir, string Pattern = "*", bool Recurse = true, int MinAgeDays = 0);

public class JunkCategory : Pick
{
    public required string Name { get; init; }
    public required string Description { get; init; }
    public Risk Risk { get; init; }
    public string RiskText => Levels.Text(Risk);
    public List<Target> Targets { get; init; } = [];
    public string[] StopServices { get; init; } = [];
    /// <summary>Limpeza especial (Lixeira, DISM). Quando existe, ignora Targets.</summary>
    public Func<Task<string>>? Custom { get; init; }
    public Func<long>? CustomSize { get; init; }

    long _size = -1; int _files;
    public long Size { get => _size; set { Set(ref _size, value); Raise(nameof(SizeText)); } }
    public int Files { get => _files; set { Set(ref _files, value); Raise(nameof(SizeText)); } }
    public string SizeText => Custom != null && CustomSize == null ? "—" : Size < 0 ? "…" : Fmt.Bytes(Size);
    public string Where => Custom != null ? "" : string.Join("\n", Targets.Select(t => Path.Combine(t.Dir, t.Pattern == "*" ? "" : t.Pattern)).Distinct());
}

public class Leftover : Pick
{
    public required string Name { get; init; }
    public required string Path { get; init; }
    public long Size { get; init; }
    public string SizeText => Fmt.Bytes(Size);
    public DateTime LastWrite { get; init; }
    public string AgeText => Fmt.Ago(LastWrite);
    public required string Reason { get; init; }
    public required string Confidence { get; init; }
}

public class FileHit : Pick
{
    public required string Path { get; init; }
    public string Name => System.IO.Path.GetFileName(Path);
    public string Folder => System.IO.Path.GetDirectoryName(Path) ?? "";
    public long Size { get; init; }
    public string SizeText => Fmt.Bytes(Size);
    public DateTime LastUse { get; init; }
    public string AgeText => Fmt.Ago(LastUse);
    public required string Reason { get; init; }
}

public class FolderSize
{
    public required string Path { get; init; }
    public string Name => System.IO.Path.GetFileName(Path.TrimEnd('\\')) is { Length: > 0 } n ? n : Path;
    public long Size { get; init; }
    public string SizeText => Fmt.Bytes(Size);
    public double Share { get; init; }
    public string ShareText => $"{Share:P0}";
    public int Files { get; init; }
    public bool IsFolder { get; init; }
    public string Kind => IsFolder ? "Pasta" : "Arquivos soltos";
}

public static class Cleaner
{
    static readonly string Win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    static readonly string Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    static readonly string Roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    static readonly string ProgData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
    static readonly string SysDrive = Path.GetPathRoot(Win) ?? @"C:\";

    static EnumerationOptions Opt(bool recurse) => new()
    {
        RecurseSubdirectories = recurse,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint, // nunca segue atalhos de pasta (junctions) para fora do alvo
    };

    // ---------------- Limpeza rápida ----------------

    public static List<JunkCategory> Categories() =>
    [
        new()
        {
            Name = "Arquivos temporários do usuário", Risk = Risk.Seguro, Selected = true,
            Description = "Sobras que programas criam e esquecem de apagar. Só remove arquivos com mais de 1 dia; os que estiverem em uso são pulados.",
            Targets = [new(Path.GetTempPath(), MinAgeDays: 1)],
        },
        new()
        {
            Name = "Arquivos temporários do Windows", Risk = Risk.Seguro, Selected = true,
            Description = "Mesma ideia, na pasta do sistema. Só arquivos com mais de 1 dia.",
            Targets = [new(Path.Combine(Win, "Temp"), MinAgeDays: 1)],
        },
        new()
        {
            Name = "Cache de miniaturas", Risk = Risk.Seguro, Selected = true,
            Description = "Miniaturas de fotos e vídeos do Explorador. O Windows recria quando você abrir as pastas.",
            Targets = [new(Path.Combine(Local, @"Microsoft\Windows\Explorer"), "thumbcache_*.db", false)],
        },
        new()
        {
            Name = "Relatórios de erro", Risk = Risk.Seguro, Selected = true,
            Description = "Relatórios que o Windows guarda quando um programa trava. Já foram enviados ou não servem mais.",
            Targets =
            [
                new(Path.Combine(ProgData, @"Microsoft\Windows\WER\ReportArchive")),
                new(Path.Combine(ProgData, @"Microsoft\Windows\WER\ReportQueue")),
                new(Path.Combine(Local, @"Microsoft\Windows\WER")),
                new(Path.Combine(Local, "CrashDumps")),
            ],
        },
        new()
        {
            Name = "Cache dos navegadores", Risk = Risk.Seguro, Selected = true,
            Description = "Cópias de páginas e imagens do Chrome, Edge, Brave, Opera, Vivaldi e Firefox. NÃO apaga senhas, histórico nem logins. Feche os navegadores antes para limpar tudo.",
            Targets = BrowserCaches(),
        },
        new()
        {
            Name = "Instaladores de driver já extraídos", Risk = Risk.Seguro, Selected = true,
            Description = "Pastas C:\\AMD, C:\\NVIDIA e C:\\Intel que os instaladores de driver deixam. O driver instalado não depende delas.",
            Targets = [new(Path.Combine(SysDrive, "AMD")), new(Path.Combine(SysDrive, "NVIDIA")), new(Path.Combine(SysDrive, "Intel"))],
        },
        new()
        {
            Name = "Logs antigos do Windows", Risk = Risk.Seguro,
            Description = "Registros de instalação e manutenção com mais de 30 dias.",
            Targets = [new(Path.Combine(Win, "Logs"), "*.log", true, 30), new(Path.Combine(Win, "Logs"), "*.etl", true, 30)],
        },
        new()
        {
            Name = "Cache de downloads do Windows Update", Risk = Risk.Moderado,
            Description = "Arquivos de atualizações já baixadas. Se houver uma atualização no meio do caminho, ela será baixada de novo. Para e religa o serviço do Windows Update.",
            Targets = [new(Path.Combine(Win, @"SoftwareDistribution\Download"))],
            StopServices = ["wuauserv", "bits"],
        },
        new()
        {
            Name = "Cache da Otimização de Entrega", Risk = Risk.Seguro,
            Description = "Pedaços de atualizações guardados para compartilhar com outros PCs. O Windows não precisa deles.",
            Targets = [new(Path.Combine(Win, @"ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache"))],
            StopServices = ["DoSvc"],
        },
        new()
        {
            Name = "Cache de shaders (DirectX, NVIDIA, AMD)", Risk = Risk.Moderado,
            Description = "Shaders já compilados dos jogos. Libera espaço, mas os jogos podem engasgar nas primeiras partidas enquanto recompilam. Útil quando um jogo começa a travar depois de atualizar o driver.",
            Targets =
            [
                new(Path.Combine(Local, "D3DSCache")),
                new(Path.Combine(Local, @"NVIDIA\DXCache")), new(Path.Combine(Local, @"NVIDIA\GLCache")),
                new(Path.Combine(Local, @"AMD\DxCache")), new(Path.Combine(Local, @"AMD\DxcCache")), new(Path.Combine(Local, @"AMD\VkCache")),
            ],
        },
        new()
        {
            Name = "Despejos de memória (telas azuis)", Risk = Risk.Moderado,
            Description = "Arquivos gravados quando o Windows dá tela azul. Apaga o despejo grande (MEMORY.DMP) e os pequenos com mais de 90 dias; os recentes ficam, porque a página Falhas usa para apontar o driver culpado.",
            Targets =
            [
                new(Path.Combine(Win, "Minidump"), "*", true, 90),
                new(Win, "MEMORY.DMP", false),
                new(Path.Combine(Win, "LiveKernelReports"), "*.dmp"),
            ],
        },
        new()
        {
            Name = "Lixeira", Risk = Risk.Moderado,
            Description = "Esvazia a Lixeira de todos os discos. Depois disso não dá para recuperar os arquivos.",
            CustomSize = () => Native.RecycleBinSize().Bytes,
            Custom = () => { Native.EmptyRecycleBin(); return Task.FromResult("Lixeira esvaziada."); },
        },
        new()
        {
            Name = "Limpeza de componentes do Windows (WinSxS)", Risk = Risk.Moderado,
            Description = "Remove versões antigas de componentes substituídos por atualizações, usando a ferramenta oficial (DISM). Depois não dá para desinstalar as atualizações já instaladas. Pode levar vários minutos.",
            Custom = async () =>
            {
                var (code, _) = await Sys.Run("dism.exe", "/Online /Cleanup-Image /StartComponentCleanup /Quiet");
                return code == 0 ? "Limpeza de componentes concluída." : $"O DISM terminou com código {code}.";
            },
        },
    ];

    static List<Target> BrowserCaches()
    {
        var list = new List<Target>();
        string[] chromium =
        [
            @"Google\Chrome\User Data", @"Microsoft\Edge\User Data", @"BraveSoftware\Brave-Browser\User Data",
            @"Vivaldi\User Data", @"Chromium\User Data",
        ];
        foreach (var root in chromium.Select(c => Path.Combine(Local, c)).Where(Directory.Exists))
            foreach (var profile in SafeDirs(root).Where(p => File.Exists(Path.Combine(p, "Preferences"))))
                foreach (var sub in new[] { "Cache", "Code Cache", "GPUCache", @"Service Worker\CacheStorage" })
                    list.Add(new(Path.Combine(profile, sub)));
        foreach (var opera in new[] { @"Opera Software\Opera Stable", @"Opera Software\Opera GX Stable" })
            list.Add(new(Path.Combine(Local, opera, "Cache")));
        var ff = Path.Combine(Local, @"Mozilla\Firefox\Profiles");
        foreach (var p in SafeDirs(ff)) list.Add(new(Path.Combine(p, "cache2")));
        return list;
    }

    static IEnumerable<string> SafeDirs(string dir)
    {
        try { return Directory.Exists(dir) ? Directory.GetDirectories(dir) : []; } catch { return []; }
    }

    static bool Old(FileInfo f, int days) => days <= 0 || f.LastWriteTime < DateTime.Now.AddDays(-days);

    static IEnumerable<FileInfo> Files(Target t)
    {
        if (!Directory.Exists(t.Dir)) return [];
        try { return new DirectoryInfo(t.Dir).EnumerateFiles(t.Pattern, Opt(t.Recurse)).Where(f => Old(f, t.MinAgeDays)); }
        catch { return []; }
    }

    public static Task Scan(JunkCategory c, CancellationToken ct) => Task.Run(() =>
    {
        if (c.Custom != null) { c.Size = c.CustomSize?.Invoke() ?? 0; return; }
        long size = 0; int n = 0;
        foreach (var t in c.Targets)
            foreach (var f in Files(t))
            {
                ct.ThrowIfCancellationRequested();
                try { size += f.Length; n++; } catch { }
            }
        c.Size = size; c.Files = n;
    }, ct);

    /// <summary>Apaga os arquivos da categoria. Arquivos em uso são pulados e contados.</summary>
    public static async Task<(long Freed, int Skipped, string? Note)> Clean(JunkCategory c, CancellationToken ct)
    {
        if (c.Custom != null)
        {
            long before = c.CustomSize?.Invoke() ?? 0;
            var note = await c.Custom();
            Log.Write($"Limpeza: {c.Name} → {note}");
            return (before, 0, note);
        }

        foreach (var s in c.StopServices) await Sys.Run("net.exe", $"stop {s} /y", 60_000, ct);
        try
        {
            return await Task.Run(() =>
            {
                long freed = 0; int skipped = 0;
                foreach (var t in c.Targets)
                {
                    foreach (var f in Files(t).ToList())
                    {
                        ct.ThrowIfCancellationRequested();
                        try
                        {
                            long len = f.Length;
                            if (f.IsReadOnly) f.IsReadOnly = false;
                            f.Delete();
                            freed += len;
                        }
                        catch { skipped++; }
                    }
                    if (t.Recurse) RemoveEmptyDirs(t.Dir);
                }
                Log.Write($"Limpeza: {c.Name} → {Fmt.Bytes(freed)} liberados, {skipped} arquivo(s) em uso pulados");
                return (freed, skipped, (string?)null);
            }, ct);
        }
        finally
        {
            foreach (var s in c.StopServices) await Sys.Run("net.exe", $"start {s}", 60_000);
        }
    }

    /// <summary>Remove subpastas vazias (a pasta raiz fica).</summary>
    static void RemoveEmptyDirs(string root)
    {
        if (!Directory.Exists(root)) return;
        try
        {
            foreach (var d in Directory.EnumerateDirectories(root, "*", Opt(true)).OrderByDescending(d => d.Length))
                try { if (!Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d); } catch { }
        }
        catch { }
    }

    // ---------------- Sobras de programas desinstalados ----------------

    static readonly HashSet<string> KnownSystem = new(StringComparer.OrdinalIgnoreCase)
    {
        "microsoft", "windows", "windowsapps", "commonfiles", "packagecache", "packages", "temp", "microsoftnet", "dotnet",
        "internetexplorer", "msbuild", "referenceassemblies", "windowsdefender", "windowsdefenderadvancedthreatprotection",
        "windowsmail", "windowsmediaplayer", "windowsnt", "windowsphotoviewer", "windowspowershell", "windowssidebar",
        "modifiablewindowsapps", "uninstallinformation", "usoshared", "usoprivate", "ssh", "softwaredistribution", "comms",
        "connecteddevicesplatform", "d3dscache", "crashdumps", "peernetworking", "programs", "virtualstore", "publishers",
        "placeholdertilelogofolder", "history", "applicationdata", "desktop", "documents", "startmenu", "templates",
        "favorites", "start menu", "nvidia", "nvidiacorporation", "amd", "ati", "intel", "realtek", "regid19910898microsoftcom",
        "microsoftedge", "edgeupdate", "google", "mozilla", "package", "identities", "adobe", "apple", "applecomputer",
        "fontcache", "gamebar", "xbox", "onedrive", "teams", "msteams", "squirreltemp", "elevateddiagnostics", "deliveryoptimization",
        // Pastas de ferramentas que não aparecem em "Aplicativos instalados", mas são usadas.
        "pip", "npm", "npmcache", "nugetpackages", "nuget", "pypa", "wsl", "zelo",
    };

    /// <summary>Deixa só letras e números em minúsculas: "Mozilla Firefox (x64)" → "mozillafirefoxx64".</summary>
    public static string Norm(string s) => new(s.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());

    /// <summary>
    /// Decide se o nome de uma pasta corresponde a algum programa instalado.
    /// Erra para o lado seguro: na dúvida considera "instalado" e não sugere apagar.
    /// </summary>
    public static bool MatchesInstalled(string folderName, IReadOnlyCollection<string> tokens)
    {
        var f = Norm(folderName);
        if (f.Length < 3 || KnownSystem.Contains(f)) return true;
        foreach (var t in tokens)
        {
            if (t.Length < 3) continue;
            if (t == f) return true;
            if (f.Length >= 4 && t.Contains(f)) return true;
            if (t.Length >= 4 && f.Contains(t)) return true;
        }
        return false;
    }

    static HashSet<string> InstalledTokens(List<ProgramEntry> programs)
    {
        var set = new HashSet<string>();
        void Add(string s) { var n = Norm(s); if (n.Length >= 3) set.Add(n); }
        foreach (var p in programs)
        {
            Add(p.Name);
            Add(p.Publisher);
            var first = p.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
            if (first.Length >= 4) Add(first);
            var pubFirst = p.Publisher.Split(' ', ',', '.').FirstOrDefault() ?? "";
            if (pubFirst.Length >= 4) Add(pubFirst);
            if (p.Folder.Length > 0) Add(Path.GetFileName(p.Folder.TrimEnd('\\')));
        }

        // Apps da Microsoft Store não aparecem na lista de desinstalação: usa o nome do pacote.
        try
        {
            using var repo = Registry.CurrentUser.OpenSubKey(
                @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages");
            foreach (var full in repo?.GetSubKeyNames() ?? [])
            {
                var name = full.Split('_')[0];                       // Editora.App_versão_arquitetura_..._id
                foreach (var part in name.Split('.')) if (part.Length >= 4 && !part.Any(char.IsDigit)) Add(part);
                using var k = repo!.OpenSubKey(full);
                if (k?.GetValue("DisplayName") is string dn && !dn.StartsWith('@')) Add(dn);
            }
        }
        catch { }

        // Atalhos do menu Iniciar pegam programas portáteis e instaladores que não se registram.
        foreach (var menu in new[]
                 {
                     Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu),
                     Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
                 })
        {
            try
            {
                foreach (var lnk in Directory.EnumerateFiles(menu, "*.lnk", Opt(true)))
                {
                    Add(Path.GetFileNameWithoutExtension(lnk));
                    Add(Path.GetFileName(Path.GetDirectoryName(lnk) ?? ""));
                }
            }
            catch { }
        }
        set.Remove(Norm("Programs")); set.Remove(Norm("Programas")); set.Remove(Norm("Startup")); set.Remove(Norm("Inicializar"));
        return set;
    }

    /// <summary>Pastas só aparecem se nenhum arquivo dentro mudou nesse tempo.</summary>
    public const int MinIdleDays = 90;

    static readonly string[] PersonalHints =
        ["save", "saves", "savegame", "saved", "world", "worlds", "profile", "profiles", "screenshot", "screenshots", "backup", "backups", "replays", "userdata"];

    /// <summary>Caminho relativo que sugere dados do usuário (saves de jogo, perfis, capturas).</summary>
    public static bool LooksPersonal(string relativePath) =>
        relativePath.Split('\\', StringSplitOptions.RemoveEmptyEntries).SkipLast(1)
            .Any(part => PersonalHints.Contains(part.Trim().ToLowerInvariant()));

    /// <summary>Pastas usadas agora: programas abertos, serviços e itens de inicialização.</summary>
    static List<string> InUsePaths(List<ProgramEntry> programs)
    {
        var paths = new List<string>();
        foreach (var p in Process.GetProcesses())
        {
            try { if (p.MainModule?.FileName is string f) paths.Add(f); } catch { }
            finally { p.Dispose(); }
        }
        using (var svc = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services"))
            if (svc != null)
                foreach (var n in svc.GetSubKeyNames())
                    try { using var k = svc.OpenSubKey(n); if (k?.GetValue("ImagePath") is string ip) paths.Add(Programs.ExePath(ip)); } catch { }
        paths.AddRange(Startup.List().Select(s => s.Target));
        paths.AddRange(programs.Select(p => p.Folder).Where(f => f.Length > 0));
        return paths.Where(p => p.Length > 3).ToList();
    }

    static IEnumerable<string> LeftoverRoots()
    {
        yield return Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        yield return ProgData;
        yield return Roaming;
        yield return Local;
        yield return Path.Combine(Path.GetDirectoryName(Local)!, "LocalLow");
        yield return Path.Combine(Local, "Programs");
    }

    public static Task<List<Leftover>> ScanLeftovers(IProgress<string> progress, CancellationToken ct) => Task.Run(() =>
    {
        progress.Report("Lendo programas instalados…");
        var programs = Programs.Installed();
        var tokens = InstalledTokens(programs);
        var inUse = InUsePaths(programs);
        var result = new List<Leftover>();

        foreach (var root in LeftoverRoots().Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            progress.Report("Procurando em " + root);
            DirectoryInfo[] dirs;
            try { dirs = new DirectoryInfo(root).GetDirectories(); } catch { continue; }
            foreach (var d in dirs)
            {
                ct.ThrowIfCancellationRequested();
                if (d.Attributes.HasFlag(FileAttributes.ReparsePoint) || d.Attributes.HasFlag(FileAttributes.System)) continue;
                if (MatchesInstalled(d.Name, tokens)) continue;
                var full = d.FullName.TrimEnd('\\') + "\\";
                if (inUse.Any(p => p.StartsWith(full, StringComparison.OrdinalIgnoreCase))) continue;

                long size = 0; DateTime newest = d.LastWriteTime; int files = 0;
                bool personal = false;
                try
                {
                    foreach (var f in d.EnumerateFiles("*", Opt(true)))
                    {
                        size += f.Length; files++;
                        if (f.LastWriteTime > newest) newest = f.LastWriteTime;
                        if (!personal && LooksPersonal(f.FullName[d.FullName.Length..])) personal = true;
                    }
                }
                catch { }
                int days = (int)(DateTime.Now - newest).TotalDays;
                if (days < MinIdleDays) continue; // mexido há pouco tempo: provavelmente ainda é usado

                string reason = $"Nenhum programa instalado tem nome, fabricante ou pasta parecidos com \"{d.Name}\", nada aberto agora usa essa pasta, " +
                                $"e nenhum arquivo dela muda há {Fmt.Ago(newest)}. {files} arquivo(s).";
                if (personal)
                    reason += " CUIDADO: parece ter saves, mundos, perfis ou capturas. Se for de um jogo que você ainda joga, não apague.";
                result.Add(new Leftover
                {
                    Name = d.Name,
                    Path = d.FullName,
                    Size = size,
                    LastWrite = newest,
                    Confidence = personal ? "Baixa" : days > 365 ? "Alta" : "Média",
                    Reason = reason,
                });
            }
        }
        return result.OrderByDescending(r => r.Size).ToList();
    }, ct);

    // ---------------- Arquivos grandes e esquecidos ----------------

    static readonly string[] SkipUserDirs = ["AppData", "OneDrive", "source", ".nuget", ".vscode", ".cache", "node_modules"];
    static readonly string[] Installers = [".exe", ".msi", ".iso", ".zip", ".rar", ".7z"];

    public static Task<List<FileHit>> ScanOldFiles(string root, long minBytes, int days, IProgress<string> progress, CancellationToken ct) => Task.Run(() =>
    {
        var limit = DateTime.Now.AddDays(-days);
        var downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        var hits = new List<FileHit>();
        var stack = new Stack<DirectoryInfo>();
        stack.Push(new DirectoryInfo(root));
        int seen = 0;
        while (stack.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            var dir = stack.Pop();
            try
            {
                foreach (var sub in dir.EnumerateDirectories())
                    if (!sub.Attributes.HasFlag(FileAttributes.ReparsePoint) && !sub.Attributes.HasFlag(FileAttributes.System) &&
                        !SkipUserDirs.Contains(sub.Name, StringComparer.OrdinalIgnoreCase) && !sub.Name.StartsWith('$'))
                        stack.Push(sub);
                foreach (var f in dir.EnumerateFiles())
                {
                    if (++seen % 2000 == 0) progress.Report($"{seen:N0} arquivos vistos…");
                    if (f.Attributes.HasFlag(FileAttributes.System)) continue;
                    // Usa a data mais recente entre escrita e acesso: se o Windows registra acesso, isso protege arquivos que você abre.
                    var lastUse = f.LastWriteTime > f.LastAccessTime ? f.LastWriteTime : f.LastAccessTime;
                    bool inDownloads = f.FullName.StartsWith(downloads, StringComparison.OrdinalIgnoreCase);
                    if (inDownloads && Installers.Contains(f.Extension.ToLowerInvariant()) && f.Length > 1_000_000 && lastUse < DateTime.Now.AddDays(-30))
                        hits.Add(new FileHit
                        {
                            Path = f.FullName, Size = f.Length, LastUse = lastUse,
                            Reason = $"Instalador ou arquivo compactado baixado há {Fmt.Ago(lastUse)}. Depois de instalado/extraído, normalmente não precisa mais dele.",
                        });
                    else if (f.Length >= minBytes && lastUse < limit)
                        hits.Add(new FileHit
                        {
                            Path = f.FullName, Size = f.Length, LastUse = lastUse,
                            Reason = $"Ocupa {Fmt.Bytes(f.Length)} e não é aberto nem alterado há {Fmt.Ago(lastUse)}.",
                        });
                }
            }
            catch { /* pasta sem acesso */ }
        }
        return hits.OrderByDescending(h => h.Size).Take(3000).ToList();
    }, ct);

    // ---------------- Onde está o espaço ----------------

    public static Task<List<FolderSize>> Sizes(string root, IProgress<string> progress, CancellationToken ct) => Task.Run(() =>
    {
        var list = new List<FolderSize>();
        DirectoryInfo di = new(root);
        DirectoryInfo[] dirs;
        try { dirs = di.GetDirectories(); } catch { dirs = []; }
        var bag = new System.Collections.Concurrent.ConcurrentBag<FolderSize>();
        Parallel.ForEach(dirs.Where(d => !d.Attributes.HasFlag(FileAttributes.ReparsePoint)),
            new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = ct }, d =>
            {
                progress.Report("Medindo " + d.FullName);
                long s = 0; int n = 0;
                try { foreach (var f in d.EnumerateFiles("*", Opt(true))) { s += f.Length; n++; } } catch { }
                bag.Add(new FolderSize { Path = d.FullName, Size = s, Files = n, IsFolder = true });
            });
        list.AddRange(bag);
        long loose = 0; int ln = 0;
        try { foreach (var f in di.EnumerateFiles("*", Opt(false))) { loose += f.Length; ln++; } } catch { }
        if (ln > 0) list.Add(new FolderSize { Path = root, Size = loose, Files = ln, IsFolder = false });
        long total = Math.Max(1, list.Sum(x => x.Size));
        return list.Select(x => new FolderSize { Path = x.Path, Size = x.Size, Files = x.Files, IsFolder = x.IsFolder, Share = (double)x.Size / total })
            .OrderByDescending(x => x.Size).ToList();
    }, ct);
}
