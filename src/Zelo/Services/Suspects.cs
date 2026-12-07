using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Zelo.Core;

namespace Zelo.Services;

/// <summary>Algo que roda no PC sem aparecer: tarefa agendada, serviço, processo, programa da inicialização ou extensão de navegador.</summary>
public class Suspect : Bindable
{
    public required string Kind { get; init; }
    public required string Name { get; init; }
    public string Path { get; init; } = "";
    public string Arguments { get; init; } = "";
    public Severity Level { get; init; }
    public List<string> Reasons { get; init; } = [];
    public string Signer { get; init; } = "";
    /// <summary>Caminho da tarefa agendada (para desativar) ou nome do serviço.</summary>
    public string? TaskPath { get; init; }
    public bool TaskEnabled { get; init; } = true;
    public string? Browser { get; init; }

    public string LevelText => Levels.Text(Level);
    public string ReasonText => Reasons.Count == 0 ? "Nada fora do comum" : string.Join(" · ", Reasons);
    public string SignerText => Signer.Length > 0 ? Signer : Kind == "Extensão" ? "—" : "Sem assinatura";
    public string PathText => Arguments.Length > 0 ? $"{Path} {Arguments}" : Path;
    public bool HasFile => File.Exists(Path);
}

/// <summary>
/// Procura o que roda escondido e explica por que algo chama atenção. Só lê; desativar uma tarefa
/// agendada é a única ação, sempre reversível (fica na Central de mudanças).
/// A consulta ao VirusTotal abre o navegador com o código (SHA-256) do arquivo; o arquivo nunca é enviado.
/// </summary>
public static class Suspects
{
    const string DisabledFile = "tarefas-desativadas.json";

    public static async Task<List<Suspect>> ScanAsync(IProgress<string>? progress = null)
    {
        var list = new List<Suspect>();
        progress?.Report("Lendo tarefas agendadas…");
        await Task.Run(() => Try(() => Tasks(list)));
        progress?.Report("Lendo serviços…");
        await Task.Run(() => Try(() => Services(list)));
        progress?.Report("Lendo programas da inicialização…");
        await Task.Run(() => Try(() => StartupEntries(list)));
        progress?.Report("Lendo programas abertos…");
        await Task.Run(() => Try(() => Processes(list)));
        progress?.Report("Lendo extensões dos navegadores…");
        await Task.Run(() => Try(() => Extensions(list)));
        return list.OrderByDescending(s => s.Level).ThenBy(s => s.Kind).ThenBy(s => s.Name).ToList();
    }

    static void Try(Action a)
    {
        try { a(); } catch (Exception e) { Log.Write("Programas suspeitos: " + e.Message); }
    }

    // ---------- Avaliação de um executável ----------

    static readonly string[] Scripts = ["powershell.exe", "pwsh.exe", "cmd.exe", "wscript.exe", "cscript.exe", "mshta.exe", "rundll32.exe", "regsvr32.exe", "certutil.exe", "bitsadmin.exe"];

    static string WinDir => Environment.GetFolderPath(Environment.SpecialFolder.Windows);

    static (Severity Level, List<string> Reasons, string Signer) Judge(string path, string args)
    {
        var reasons = new List<string>();
        var level = Severity.Ok;
        void Raise(Severity s, string why) { reasons.Add(why); if (s > level) level = s; }

        string file = System.IO.Path.GetFileName(path).ToLowerInvariant();
        string full = path.ToLowerInvariant();
        string a = args.ToLowerInvariant();

        if (Scripts.Contains(file))
        {
            if (a.Contains("-enc") || a.Contains("-encodedcommand") || a.Contains("frombase64string"))
                Raise(Severity.Critico, "Comando escondido em código (base64)");
            if (a.Contains("downloadstring") || a.Contains("downloadfile") || a.Contains("invoke-webrequest") || a.Contains("iwr ") || a.Contains("http://") || a.Contains("https://"))
                Raise(Severity.Atencao, "Baixa ou abre algo da internet");
            if (a.Contains("-w hidden") || a.Contains("-windowstyle hidden") || a.Contains("-window hidden") || a.Contains("//b"))
                Raise(Severity.Atencao, "Roda com a janela escondida");
            if (reasons.Count == 0 && file is "mshta.exe" or "regsvr32.exe" or "certutil.exe" or "bitsadmin.exe")
                Raise(Severity.Dica, $"Usa {file}, comum em programas maliciosos");
        }

        if (path.Length == 0) return (level, reasons, "");
        if (!File.Exists(path))
        {
            Raise(Severity.Dica, "O arquivo não existe mais (sobra de programa removido)");
            return (level, reasons, "");
        }

        string temp = System.IO.Path.GetTempPath().ToLowerInvariant();
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData).ToLowerInvariant();
        string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData).ToLowerInvariant();
        string downloads = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads").ToLowerInvariant();
        string pub = (Environment.GetEnvironmentVariable("PUBLIC") ?? @"C:\Users\Public").ToLowerInvariant();
        bool risky = full.StartsWith(temp) || full.StartsWith(downloads) || full.StartsWith(pub) || full.Contains(@"\appdata\local\temp\");
        bool userDir = full.StartsWith(local) || full.StartsWith(roaming);

        string signer = Signer(path);
        // Pasta do Windows e apps da Loja: assinados por catálogo, que a leitura simples não enxerga.
        bool system = full.StartsWith(WinDir.ToLowerInvariant() + "\\") || full.Contains(@"\windowsapps\");
        if (signer.Length == 0 && !system)
        {
            if (risky) Raise(Severity.Atencao, "Sem assinatura e roda de pasta temporária ou de downloads");
            else if (userDir) Raise(Severity.Dica, "Sem assinatura e instalado na pasta do usuário");
            else reasons.Add("Sem assinatura digital (comum em programas de código aberto)");
        }
        else if (risky)
            Raise(Severity.Dica, "Roda de pasta temporária ou de downloads");
        return (level, reasons, signer);
    }

    // ---------- Assinatura digital ----------

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct WINTRUST_FILE_INFO { public uint cbStruct; public string pcwszFilePath; public IntPtr hFile; public IntPtr pgKnownSubject; }

    [StructLayout(LayoutKind.Sequential)]
    struct WINTRUST_DATA
    {
        public uint cbStruct; public IntPtr pPolicyCallbackData, pSIPClientData; public uint dwUIChoice, fdwRevocationChecks, dwUnionChoice;
        public IntPtr pFile; public uint dwStateAction; public IntPtr hWVTStateData; public IntPtr pwszURLReference; public uint dwProvFlags, dwUIContext; public IntPtr pSignatureSettings;
    }

    [DllImport("wintrust.dll", CharSet = CharSet.Unicode)]
    static extern int WinVerifyTrust(IntPtr hwnd, [MarshalAs(UnmanagedType.LPStruct)] Guid action, ref WINTRUST_DATA data);

    static readonly Guid GenericVerify = new("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
    static readonly Dictionary<string, string> SignerCache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Nome de quem assinou, se a assinatura embutida for válida. Vazio se não tiver.</summary>
    public static string Signer(string path)
    {
        lock (SignerCache)
            if (SignerCache.TryGetValue(path, out var c)) return c;
        string result = "";
        try
        {
            var fi = new WINTRUST_FILE_INFO { cbStruct = (uint)Marshal.SizeOf<WINTRUST_FILE_INFO>(), pcwszFilePath = path };
            var pFile = Marshal.AllocHGlobal(Marshal.SizeOf<WINTRUST_FILE_INFO>());
            Marshal.StructureToPtr(fi, pFile, false);
            try
            {
                // 2 = sem interface; 0 = sem checagem de revogação (não acessa a internet); 1 = arquivo; 0x1000 = só cache de URL
                var data = new WINTRUST_DATA { cbStruct = (uint)Marshal.SizeOf<WINTRUST_DATA>(), dwUIChoice = 2, dwUnionChoice = 1, pFile = pFile, dwProvFlags = 0x1000 };
                if (WinVerifyTrust(new IntPtr(-1), GenericVerify, ref data) == 0)
                {
#pragma warning disable SYSLIB0057
                    var cert = new X509Certificate2(X509Certificate.CreateFromSignedFile(path));
#pragma warning restore SYSLIB0057
                    result = cert.GetNameInfo(X509NameType.SimpleName, false);
                }
            }
            finally { Marshal.FreeHGlobal(pFile); }
        }
        catch { result = ""; }
        lock (SignerCache) SignerCache[path] = result;
        return result;
    }

    // ---------- Tarefas agendadas ----------

    static void Tasks(List<Suspect> list)
    {
        var type = Type.GetTypeFromProgID("Schedule.Service");
        if (type == null) return;
        dynamic svc = Activator.CreateInstance(type)!;
        svc.Connect();
        void Walk(dynamic folder)
        {
            string fpath = folder.Path;
            if (fpath.StartsWith(@"\Microsoft", StringComparison.OrdinalIgnoreCase)) return;
            foreach (dynamic t in folder.GetTasks(1)) // 1 = inclui tarefas ocultas
            {
                try
                {
                    string tpath = t.Path;
                    bool enabled = t.Enabled;
                    foreach (dynamic act in t.Definition.Actions)
                    {
                        if ((int)act.Type != 0) continue; // 0 = executar programa
                        string exe = Environment.ExpandEnvironmentVariables(((string)act.Path ?? "").Trim('"'));
                        string args = act.Arguments ?? "";
                        exe = Resolve(exe);
                        var (lvl, why, signer) = Judge(exe, args);
                        if (!enabled) why.Add("Desativada");
                        list.Add(new Suspect
                        {
                            Kind = "Tarefa agendada", Name = tpath.TrimStart('\\'), Path = exe, Arguments = args,
                            Level = enabled ? lvl : Severity.Ok, Reasons = why, Signer = signer, TaskPath = tpath, TaskEnabled = enabled,
                        });
                    }
                }
                catch { }
            }
            foreach (dynamic sub in folder.GetFolders(0)) Walk(sub);
        }
        Walk(svc.GetFolder("\\"));
    }

    /// <summary>"notepad.exe" vira "C:\Windows\System32\notepad.exe" quando o programa está no PATH.</summary>
    static string Resolve(string exe)
    {
        if (exe.Length == 0 || System.IO.Path.IsPathRooted(exe)) return exe;
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
        {
            try
            {
                var p = System.IO.Path.Combine(dir.Trim(), exe);
                if (File.Exists(p)) return p;
                if (File.Exists(p + ".exe")) return p + ".exe";
            }
            catch { }
        }
        return exe;
    }

    // ---------- Serviços ----------

    static void Services(List<Suspect> list)
    {
        foreach (var s in Sys.Wmi("SELECT Name,DisplayName,PathName,StartMode,State FROM Win32_Service"))
        {
            var (exe, args) = SplitCommand(s.S("PathName"));
            if (exe.Length == 0 || exe.StartsWith(WinDir, StringComparison.OrdinalIgnoreCase)) continue; // serviços do próprio Windows
            var (lvl, why, signer) = Judge(exe, args);
            string state = s.S("State") == "Running" ? "rodando" : "parado";
            string mode = s.S("StartMode") switch { "Auto" => "inicia sozinho", "Manual" => "inicia quando pedido", "Disabled" => "desativado", var m => m };
            list.Add(new Suspect
            {
                Kind = "Serviço", Name = $"{s.S("DisplayName")} ({state}, {mode})", Path = exe, Arguments = args,
                Level = lvl, Reasons = why, Signer = signer, TaskPath = s.S("Name"),
            });
        }
    }

    /// <summary>Separa o executável dos argumentos numa linha de comando do Windows.</summary>
    public static (string Exe, string Args) SplitCommand(string cmd)
    {
        cmd = Environment.ExpandEnvironmentVariables(cmd.Trim());
        if (cmd.Length == 0) return ("", "");
        if (cmd[0] == '"')
        {
            int end = cmd.IndexOf('"', 1);
            return end > 0 ? (cmd[1..end], cmd[(end + 1)..].Trim()) : (cmd.Trim('"'), "");
        }
        int exe = cmd.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (exe > 0) return (cmd[..(exe + 4)], cmd[(exe + 4)..].Trim());
        int sp = cmd.IndexOf(' ');
        return sp > 0 ? (cmd[..sp], cmd[(sp + 1)..]) : (cmd, "");
    }

    // ---------- Inicialização ----------

    static void StartupEntries(List<Suspect> list)
    {
        foreach (var item in Startup.List().Where(i => i.Enabled))
        {
            var (exe, args) = SplitCommand(item.Command);
            exe = Resolve(exe);
            var (lvl, why, signer) = Judge(exe, args);
            list.Add(new Suspect { Kind = "Inicialização", Name = item.Name, Path = exe, Arguments = args, Level = lvl, Reasons = why, Signer = signer });
        }
    }

    // ---------- Programas abertos ----------

    static void Processes(List<Suspect> list)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in Sys.Wmi("SELECT Name,ExecutablePath FROM Win32_Process"))
        {
            var path = p.S("ExecutablePath");
            if (path.Length == 0 || !seen.Add(path) || path.StartsWith(WinDir, StringComparison.OrdinalIgnoreCase)) continue;
            var (lvl, why, signer) = Judge(path, "");
            // Programa aberto assinado e fora de pasta temporária é o normal: só entra na lista completa.
            list.Add(new Suspect { Kind = "Programa aberto", Name = p.S("Name"), Path = path, Level = lvl, Reasons = why, Signer = signer });
        }
    }

    // ---------- Extensões de navegador ----------

    static readonly (string Browser, string Dir)[] Chromium =
    [
        ("Chrome", @"Google\Chrome\User Data"), ("Edge", @"Microsoft\Edge\User Data"),
        ("Brave", @"BraveSoftware\Brave-Browser\User Data"), ("Vivaldi", @"Vivaldi\User Data"), ("Opera", @"..\Roaming\Opera Software\Opera Stable"),
    ];

    static readonly Dictionary<string, string> RiskyPerms = new()
    {
        ["webRequest"] = "vê o tráfego das páginas", ["webRequestBlocking"] = "pode alterar o tráfego", ["proxy"] = "controla o proxy",
        ["cookies"] = "lê cookies", ["history"] = "lê o histórico", ["debugger"] = "controla as páginas como depurador",
        ["nativeMessaging"] = "conversa com programas do PC", ["management"] = "controla outras extensões", ["clipboardRead"] = "lê a área de transferência",
        ["downloads"] = "gerencia downloads", ["privacy"] = "muda configurações de privacidade",
    };

    static void Extensions(List<Suspect> list)
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        foreach (var (browser, rel) in Chromium)
        {
            var root = System.IO.Path.GetFullPath(System.IO.Path.Combine(local, rel));
            if (!Directory.Exists(root)) continue;
            var profiles = Directory.Exists(System.IO.Path.Combine(root, "Extensions")) ? [root] :
                Directory.GetDirectories(root).Where(d => File.Exists(System.IO.Path.Combine(d, "Preferences"))).ToArray();
            foreach (var profile in profiles)
            {
                var ext = System.IO.Path.Combine(profile, "Extensions");
                if (!Directory.Exists(ext)) continue;
                foreach (var idDir in Directory.GetDirectories(ext))
                {
                    var verDir = Directory.GetDirectories(idDir).OrderByDescending(d => d).FirstOrDefault();
                    var manifest = verDir == null ? null : System.IO.Path.Combine(verDir, "manifest.json");
                    if (manifest == null || !File.Exists(manifest)) continue;
                    try { list.Add(ReadExtension(browser, System.IO.Path.GetFileName(profile), verDir!, manifest)); } catch { }
                }
            }
        }
    }

    static Suspect ReadExtension(string browser, string profile, string dir, string manifest)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(manifest), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        var m = doc.RootElement;
        string name = m.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
        if (name.StartsWith("__MSG_")) name = Message(dir, m, name[6..^2]) ?? name;

        var perms = new List<string>();
        foreach (var key in new[] { "permissions", "host_permissions", "optional_permissions" })
            if (m.TryGetProperty(key, out var arr) && arr.ValueKind == JsonValueKind.Array)
                perms.AddRange(arr.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!));
        if (m.TryGetProperty("content_scripts", out var cs) && cs.ValueKind == JsonValueKind.Array)
            foreach (var s in cs.EnumerateArray())
                if (s.TryGetProperty("matches", out var mt) && mt.ValueKind == JsonValueKind.Array)
                    perms.AddRange(mt.EnumerateArray().Select(x => x.GetString() ?? ""));

        bool allSites = perms.Any(p => p is "<all_urls>" or "*://*/*" or "http://*/*" or "https://*/*" or "*://*/");
        var risky = perms.Where(RiskyPerms.ContainsKey).Distinct().Select(p => RiskyPerms[p]).ToList();
        var reasons = new List<string>();
        if (allSites) reasons.Add("Acesso a todos os sites");
        reasons.AddRange(risky);
        var level = allSites && risky.Count > 0 ? Severity.Atencao : allSites || risky.Count > 1 ? Severity.Dica : Severity.Ok;
        return new Suspect
        {
            Kind = "Extensão", Name = $"{name} ({browser}{(profile is "Default" or "User Data" ? "" : ", " + profile)})",
            Path = dir, Level = level, Reasons = reasons, Browser = browser,
        };
    }

    static string? Message(string dir, JsonElement m, string key)
    {
        var loc = m.TryGetProperty("default_locale", out var dl) ? dl.GetString() : "en";
        foreach (var l in new[] { "pt_BR", "pt_PT", loc, "en" })
        {
            var f = System.IO.Path.Combine(dir, "_locales", l ?? "en", "messages.json");
            if (!File.Exists(f)) continue;
            using var doc = JsonDocument.Parse(File.ReadAllText(f));
            foreach (var p in doc.RootElement.EnumerateObject())
                if (p.Name.Equals(key, StringComparison.OrdinalIgnoreCase) && p.Value.TryGetProperty("message", out var msg))
                    return msg.GetString();
        }
        return null;
    }

    // ---------- Ações ----------

    public static string Sha256(string path)
    {
        using var s = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(s));
    }

    /// <summary>Abre a página do arquivo no VirusTotal. Só o código SHA-256 vai no endereço; o arquivo não sai do PC.</summary>
    public static void VirusTotal(string path) => Sys.Open("https://www.virustotal.com/gui/file/" + Sha256(path));

    public static async Task<string?> SetTaskEnabled(string taskPath, bool enabled)
    {
        var (code, o) = await Sys.Run("schtasks.exe", $"/Change /TN \"{taskPath}\" /{(enabled ? "ENABLE" : "DISABLE")}", 20_000, encoding: Sys.Oem);
        Log.Write($"Tarefa agendada {(enabled ? "reativada" : "desativada")}: {taskPath} (código {code})");
        if (code != 0) return o.Trim().Length > 0 ? o.Trim() : "O Windows recusou (precisa de administrador).";
        var list = Store.Load<List<string>>(DisabledFile);
        list.RemoveAll(t => t.Equals(taskPath, StringComparison.OrdinalIgnoreCase));
        if (!enabled) list.Add(taskPath);
        Store.Save(DisabledFile, list);
        return null;
    }

    public static List<string> DisabledByZelo() => Store.Load<List<string>>(DisabledFile);
}
