using System.Diagnostics.Eventing.Reader;
using System.Text;
using Zelo.Core;

namespace Zelo.Services;

/// <summary>Um acontecimento na linha do tempo de falhas.</summary>
public class CrashEvent
{
    public DateTime When { get; init; }
    public Severity Level { get; init; }
    public required string Kind { get; init; }
    public required string Title { get; init; }
    public string Detail { get; init; } = "";
    /// <summary>Código para pesquisar o problema (ex.: "LiveKernelEvent 141", "Display 4101", "0x00000116").</summary>
    public string Code { get; init; } = "";
    public string WhenText => When.ToString("dd/MM/yyyy HH:mm");
}

/// <summary>Uma tela azul lida do arquivo de despejo (minidump) que o Windows grava em C:\Windows\Minidump.</summary>
public class BlueScreen
{
    public DateTime When { get; init; }
    public required string File { get; init; }
    public uint Code { get; init; }
    public ulong[] Params { get; init; } = new ulong[4];
    /// <summary>Driver que provavelmente causou, pelo endereço da falha ou pela pilha. Pode ser null.</summary>
    public string? Driver { get; init; }
    /// <summary>Outros drivers que apareceram na pilha da falha.</summary>
    public List<string> OnStack { get; init; } = [];

    public string CodeText => $"0x{Code:X8}";
    public string Name => Crashes.CodeName(Code);
    public string Meaning => Crashes.CodeMeaning(Code);
    public string WhenText => When.ToString("dd/MM/yyyy HH:mm");
    public string DriverText => Driver == null ? "Não deu para identificar" : $"{Driver}{Crashes.DriverHint(Driver)}";
    public string StackText => OnStack.Count == 0 ? "" : "Também na pilha: " + string.Join(", ", OnStack);
}

/// <summary>
/// "Por que meu PC travou?": junta telas azuis, desligamentos inesperados, erros de hardware, de disco
/// e programas que fecharam sozinhos numa linha do tempo, e lê os minidumps para apontar o driver.
/// Só leitura. A leitura do minidump segue o mesmo princípio do BlueScreenView: compara o endereço
/// da falha e os endereços da pilha com a lista de drivers carregados que o próprio arquivo guarda.
/// </summary>
public static class Crashes
{
    public const string DumpFolder = @"C:\Windows\Minidump";

    // ---------- Linha do tempo ----------

    public static List<CrashEvent> Timeline(int days = 90)
    {
        var list = new List<CrashEvent>();
        void Read(string log, string xpathProviders, Func<EventRecord, CrashEvent?> map, int max = 300)
        {
            long ms = (long)TimeSpan.FromDays(days).TotalMilliseconds;
            var q = new EventLogQuery(log, PathType.LogName,
                $"*[System[({xpathProviders}) and TimeCreated[timediff(@SystemTime) <= {ms}]]]") { ReverseDirection = true };
            try
            {
                using var r = new EventLogReader(q);
                int n = 0;
                while (r.ReadEvent() is { } e && n < max)
                {
                    using (e)
                        if (map(e) is { } c) { list.Add(c); n++; }
                }
            }
            catch (Exception ex) { Log.Write($"Falhas/{log}: {ex.Message}"); }
        }

        Read("System", "Provider[@Name='Microsoft-Windows-Kernel-Power'] and EventID=41", e => new CrashEvent
        {
            When = e.TimeCreated ?? DateTime.MinValue, Level = Severity.Atencao, Kind = "Desligamento",
            Title = "Desligou sem encerrar",
            Detail = Prop(e, 0) is "0" or "" ? "Sem tela azul registrada: queda de energia, botão segurado, travamento total ou fonte." :
                     $"Junto com uma tela azul (código 0x{ParseUlong(Prop(e, 0)):X}).",
        });
        Read("System", "Provider[@Name='Microsoft-Windows-WER-SystemErrorReporting' or @Name='BugCheck'] and EventID=1001", e => new CrashEvent
        {
            When = e.TimeCreated ?? DateTime.MinValue, Level = Severity.Critico, Kind = "Tela azul",
            Title = "Tela azul",
            Code = BugCheckFromText(Describe(e)) is uint bc ? $"0x{bc:X8}" : "",
            Detail = BugCheckFromText(Describe(e)) is uint c ? $"{CodeName(c)} (0x{c:X8}). {CodeMeaning(c)}" : "Veja a lista de telas azuis abaixo para o detalhe.",
        });
        Read("System", "Provider[@Name='Microsoft-Windows-WHEA-Logger']", e => new CrashEvent
        {
            When = e.TimeCreated ?? DateTime.MinValue, Level = e.Level <= 2 ? Severity.Critico : Severity.Atencao, Kind = "Hardware",
            Title = "Erro de hardware (WHEA)",
            Detail = FirstLine(Describe(e)),
        }, 100);
        Read("System", "(Provider[@Name='disk'] and (EventID=7 or EventID=11 or EventID=51 or EventID=153)) or (Provider[@Name='Ntfs'] and EventID=55)", e => new CrashEvent
        {
            When = e.TimeCreated ?? DateTime.MinValue, Level = Severity.Atencao, Kind = "Disco",
            Title = "Erro de disco", Detail = FirstLine(Describe(e)),
        }, 100);
        Read("System", "Provider[@Name='Display'] and EventID=4101", e => new CrashEvent
        {
            When = e.TimeCreated ?? DateTime.MinValue, Level = Severity.Atencao, Kind = "Vídeo",
            Title = "O driver de vídeo parou e se recuperou",
            Code = "Display 4101",
            Detail = (FirstLine(Describe(e)) is { Length: > 0 } d ? d + " " : "") +
                     "A tela piscou ou ficou preta por um instante. Comum com driver de vídeo com defeito, overclock da placa ou temperatura alta.",
        }, 100);
        // Erros que o driver da NVIDIA grava no registro do sistema (o número do evento é o que se pesquisa).
        Read("System", "Provider[@Name='nvlddmkm']", e => new CrashEvent
        {
            When = e.TimeCreated ?? DateTime.MinValue, Level = Severity.Atencao, Kind = "Vídeo",
            Title = "Erro do driver da NVIDIA",
            Code = $"nvlddmkm {e.Id}",
            Detail = FirstLine(Describe(e)),
        }, 100);
        // Falhas sem tela azul (LiveKernelEvent), quase sempre da placa de vídeo.
        list.AddRange(LiveKernel.Read(days));
        Read("Application", "Provider[@Name='Application Error'] and EventID=1000", e => new CrashEvent
        {
            When = e.TimeCreated ?? DateTime.MinValue, Level = Severity.Dica, Kind = "Programa",
            Title = $"{Prop(e, 0)} fechou sozinho",
            Detail = Prop(e, 3) is { Length: > 0 } mod ? $"Falhou em {mod}." : "",
        });
        Read("Application", "Provider[@Name='Application Hang'] and EventID=1002", e => new CrashEvent
        {
            When = e.TimeCreated ?? DateTime.MinValue, Level = Severity.Dica, Kind = "Programa",
            Title = $"{Prop(e, 0)} parou de responder",
            Detail = "Foi fechado enquanto estava travado.",
        });

        return list.Where(e => e.When != DateTime.MinValue).OrderByDescending(e => e.When).ToList();
    }

    static string Prop(EventRecord e, int i)
    {
        try { return i < e.Properties.Count ? e.Properties[i].Value?.ToString() ?? "" : ""; } catch { return ""; }
    }

    static string Describe(EventRecord e)
    {
        try { return e.FormatDescription() ?? ""; } catch { return ""; }
    }

    static string FirstLine(string s) => s.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? "";

    static ulong ParseUlong(string s) => ulong.TryParse(s, out var v) ? v : 0;

    static uint? BugCheckFromText(string s)
    {
        var m = System.Text.RegularExpressions.Regex.Match(s, @"0x([0-9a-fA-F]{8})");
        return m.Success ? Convert.ToUInt32(m.Groups[1].Value, 16) : null;
    }

    // ---------- Minidumps ----------

    /// <summary>Lê os minidumps. Precisa de administrador (a pasta é protegida).</summary>
    public static (List<BlueScreen> Items, string? Note) BlueScreens()
    {
        var list = new List<BlueScreen>();
        if (!Directory.Exists(DumpFolder)) return (list, null);
        string[] files;
        try { files = Directory.GetFiles(DumpFolder, "*.dmp"); }
        catch (UnauthorizedAccessException) { return (list, "Para ler os arquivos das telas azuis o Zelo precisa estar aberto como administrador."); }
        foreach (var f in files.OrderByDescending(File.GetLastWriteTime).Take(30))
        {
            try { if (ReadDump(f) is { } b) list.Add(b); }
            catch (Exception e) { Log.Write($"Minidump {Path.GetFileName(f)}: {e.Message}"); }
        }
        return (list, null);
    }

    /// <summary>Lê o cabeçalho (código e parâmetros) e, se der, a lista de drivers e a pilha do despejo de 64 bits.</summary>
    public static BlueScreen? ReadDump(string path)
    {
        var d = File.ReadAllBytes(path);
        if (d.Length < 0x2100 || Encoding.ASCII.GetString(d, 0, 8) != "PAGEDU64") return null;
        uint code = BitConverter.ToUInt32(d, 0x38);
        var p = new ulong[4];
        for (int i = 0; i < 4; i++) p[i] = BitConverter.ToUInt64(d, 0x40 + i * 8);

        var drivers = Drivers(d);
        string? culprit = null;
        var onStack = new List<string>();
        if (drivers.Count > 0)
        {
            // 1) Endereço da falha nos parâmetros (para os códigos em que ele está lá).
            if (FaultParam(code) is int fp && Find(drivers, p[fp]) is { } byParam && !IsCore(byParam)) culprit = byParam;
            // 2) Endereços na pilha da falha: o primeiro driver de fora do núcleo do Windows.
            var stack = CallStack(d);
            foreach (var v in stack)
                if (Find(drivers, v) is { } name && !IsCore(name) && !onStack.Contains(name, StringComparer.OrdinalIgnoreCase))
                    onStack.Add(name);
            culprit ??= onStack.FirstOrDefault();
            if (culprit != null) onStack.RemoveAll(n => n.Equals(culprit, StringComparison.OrdinalIgnoreCase));
            if (onStack.Count > 5) onStack = onStack.Take(5).ToList();
        }
        return new BlueScreen
        {
            When = File.GetLastWriteTime(path), File = path, Code = code, Params = p,
            Driver = culprit, OnStack = onStack,
        };
    }

    record struct DriverRange(string Name, ulong Base, ulong Size);

    const int Triage = 0x2000; // o despejo de 64 bits tem 2 páginas de cabeçalho antes da parte de "triagem"

    static List<DriverRange> Drivers(byte[] d)
    {
        var result = new List<DriverRange>();
        if (d.Length < Triage + 0x60) return result;
        uint driverList = U32(d, Triage + 0x30), count = U32(d, Triage + 0x34);
        uint pool = U32(d, Triage + 0x38), poolSize = U32(d, Triage + 0x3C);
        // Os deslocamentos podem ser contados do início do arquivo ou da parte de triagem; testa os dois.
        foreach (int baseOff in new[] { Triage, 0 })
        {
            long list = baseOff + driverList, strings = baseOff + pool;
            if (count is 0 or > 2000 || list <= 0 || strings <= 0 || strings + poolSize > d.Length) continue;
            // O tamanho de cada entrada muda entre versões do Windows: acha o que faz todos os nomes caírem no bloco de textos.
            for (int stride = 0x60; stride <= 0x200; stride += 8)
            {
                if (list + stride * count > d.Length) break;
                bool ok = true;
                for (int i = 0; i < count && ok; i++)
                {
                    uint nameOff = U32(d, (int)(list + i * stride));
                    long abs = baseOff + nameOff;
                    ok = abs >= strings && abs < strings + poolSize;
                }
                if (!ok) continue;
                for (int i = 0; i < count; i++)
                {
                    int e = (int)(list + i * stride);
                    long abs = baseOff + U32(d, e);
                    int len = (int)U32(d, (int)abs);
                    if (len <= 0 || len > 260 || abs + 4 + len * 2 > d.Length) continue;
                    string name = Encoding.Unicode.GetString(d, (int)abs + 4, len * 2);
                    ulong dllBase = BitConverter.ToUInt64(d, e + 8 + 0x30);
                    uint size = U32(d, e + 8 + 0x40);
                    if (dllBase != 0 && size != 0) result.Add(new DriverRange(Path.GetFileName(name), dllBase, size));
                }
                if (result.Count > 0) return result;
            }
        }
        return result;
    }

    static List<ulong> CallStack(byte[] d)
    {
        var r = new List<ulong>();
        uint off = U32(d, Triage + 0x28), size = U32(d, Triage + 0x2C);
        foreach (int baseOff in new[] { Triage, 0 })
        {
            long start = baseOff + off;
            if (size == 0 || size > 1 << 20 || start <= 0 || start + size > d.Length) continue;
            for (long i = start; i + 8 <= start + size; i += 8)
            {
                ulong v = BitConverter.ToUInt64(d, (int)i);
                if (v >> 48 == 0xFFFF) r.Add(v); // só endereços do núcleo
            }
            if (r.Count > 0) break;
        }
        return r;
    }

    static string? Find(List<DriverRange> drivers, ulong addr)
    {
        foreach (var x in drivers)
            if (addr >= x.Base && addr < x.Base + x.Size) return x.Name;
        return null;
    }

    static uint U32(byte[] d, int off) => off >= 0 && off + 4 <= d.Length ? BitConverter.ToUInt32(d, off) : 0;

    static readonly HashSet<string> Core = new(StringComparer.OrdinalIgnoreCase)
        { "ntoskrnl.exe", "ntkrnlmp.exe", "ntkrnlpa.exe", "ntkrpamp.exe", "hal.dll", "kdcom.dll", "ci.dll", "cng.sys", "fltmgr.sys", "msrpc.sys", "Wdf01000.sys" };

    static bool IsCore(string name) => Core.Contains(name);

    /// <summary>Em qual parâmetro (0 a 3) o Windows guarda o endereço onde a falha aconteceu.</summary>
    static int? FaultParam(uint code) => code switch
    {
        0x0A or 0xD1 or 0xD5 or 0xD6 => 3,
        0x50 => 2,
        0x1E or 0x1000007E or 0x7E or 0x1000008E or 0x8E or 0x3B or 0xC4 => 1,
        _ => null,
    };

    // ---------- Textos ----------

    public static string CodeName(uint code) => code switch
    {
        0x0A => "IRQL_NOT_LESS_OR_EQUAL",
        0x1A => "MEMORY_MANAGEMENT",
        0x1E => "KMODE_EXCEPTION_NOT_HANDLED",
        0x24 => "NTFS_FILE_SYSTEM",
        0x3B => "SYSTEM_SERVICE_EXCEPTION",
        0x50 => "PAGE_FAULT_IN_NONPAGED_AREA",
        0x7A => "KERNEL_DATA_INPAGE_ERROR",
        0x7B => "INACCESSIBLE_BOOT_DEVICE",
        0x7E or 0x1000007E => "SYSTEM_THREAD_EXCEPTION_NOT_HANDLED",
        0x7F => "UNEXPECTED_KERNEL_MODE_TRAP",
        0x8E or 0x1000008E => "KERNEL_MODE_EXCEPTION_NOT_HANDLED",
        0x9F => "DRIVER_POWER_STATE_FAILURE",
        0xA0 => "INTERNAL_POWER_ERROR",
        0xC2 => "BAD_POOL_CALLER",
        0xC4 => "DRIVER_VERIFIER_DETECTED_VIOLATION",
        0xD1 => "DRIVER_IRQL_NOT_LESS_OR_EQUAL",
        0xEF => "CRITICAL_PROCESS_DIED",
        0xF4 => "CRITICAL_OBJECT_TERMINATION",
        0x101 => "CLOCK_WATCHDOG_TIMEOUT",
        0x109 => "CRITICAL_STRUCTURE_CORRUPTION",
        0x10E => "VIDEO_MEMORY_MANAGEMENT_INTERNAL",
        0x116 => "VIDEO_TDR_FAILURE",
        0x117 => "VIDEO_TDR_TIMEOUT_DETECTED",
        0x119 => "VIDEO_SCHEDULER_INTERNAL_ERROR",
        0x124 => "WHEA_UNCORRECTABLE_ERROR",
        0x133 => "DPC_WATCHDOG_VIOLATION",
        0x139 => "KERNEL_SECURITY_CHECK_FAILURE",
        0x13A => "KERNEL_MODE_HEAP_CORRUPTION",
        0x144 => "BUGCODE_USB3_DRIVER",
        0x154 => "UNEXPECTED_STORE_EXCEPTION",
        0x15F => "CONNECTED_STANDBY_WATCHDOG_TIMEOUT_LIVEDUMP",
        0x19 => "BAD_POOL_HEADER",
        0x3D => "INTERRUPT_EXCEPTION_NOT_HANDLED",
        0xFC => "ATTEMPTED_EXECUTE_OF_NOEXECUTE_MEMORY",
        0x1E0 or 0x1E1 => "HYPERVISOR_ERROR",
        _ => "Código pouco comum",
    };

    public static string CodeMeaning(uint code) => code switch
    {
        0x0A or 0xD1 => "Um driver acessou memória que não podia. Quase sempre é driver: rede, Wi-Fi, vídeo ou antivírus.",
        0x1A or 0x19 or 0xC2 or 0x13A => "A memória do sistema ficou corrompida. Suspeite primeiro da RAM (ou de XMP/overclock) e depois de drivers.",
        0x1E or 0x7E or 0x1000007E or 0x8E or 0x1000008E or 0x3B => "Um driver causou um erro que o Windows não conseguiu tratar. O driver apontado é o principal suspeito.",
        0x24 or 0x7A or 0x154 => "Falha ao ler o disco. Confira a saúde do SSD/HD e o cabo, e faça cópia de segurança.",
        0x50 => "Acesso a memória inválida. Comum com RAM instável, driver com defeito ou antivírus.",
        0x7B => "O Windows não achou o disco de inicialização. Costuma ser mudança de modo do disco (AHCI/RAID) na BIOS ou disco com defeito.",
        0x7F or 0x101 or 0x124 => "O próprio hardware relatou erro: processador, memória ou placa-mãe. Volte a BIOS ao padrão (sem overclock, undervolt ou XMP) e confira temperaturas.",
        0x9F or 0xA0 or 0x15F => "Um driver não respondeu ao entrar ou sair da suspensão. Atualize drivers de chipset, rede e vídeo.",
        0xC4 => "O Verificador de Driver do Windows pegou um driver com defeito. Se você não ligou o verificador, desligue com \"verifier /reset\".",
        0xEF or 0xF4 => "Um processo essencial do Windows fechou. Pode ser arquivo do sistema corrompido (rode SFC e DISM) ou disco com erro.",
        0x109 => "Algo alterou o núcleo do Windows. Pode ser RAM com defeito, driver mal feito ou programa de trapaça/rootkit.",
        0x10E or 0x116 or 0x117 or 0x119 => "A placa de vídeo parou de responder. Reinstale o driver de vídeo, tire overclock da placa e confira a temperatura e a fonte.",
        0x133 => "Um driver ficou tempo demais ocupando o processador. Muito comum com driver de SSD/armazenamento, rede ou firmware desatualizado.",
        0x139 => "Uma estrutura do sistema foi corrompida. Costuma ser driver com defeito; às vezes, RAM.",
        0x144 => "Problema com controlador ou aparelho USB 3. Tente outra porta e atualize o chipset.",
        0xFC => "Um driver tentou executar código numa área proibida. Atualize ou remova o driver apontado.",
        0x3D => "Uma interrupção de hardware não foi tratada. Costuma ser driver ou dispositivo com defeito.",
        0x1E0 or 0x1E1 => "Falha na virtualização. Se usa máquinas virtuais ou o WSL, atualize-os e confira a BIOS.",
        _ => "Procure o código no site da Microsoft (\"bug check code reference\") para o detalhe.",
    };

    /// <summary>Uma pista em português para drivers conhecidos.</summary>
    public static string DriverHint(string driver)
    {
        var d = driver.ToLowerInvariant();
        string? who =
            d.StartsWith("nvlddmkm") || d.StartsWith("nvhda") ? "driver de vídeo NVIDIA" :
            d.StartsWith("atikmdag") || d.StartsWith("amdkmdag") || d.StartsWith("atikmpag") ? "driver de vídeo AMD" :
            d.StartsWith("igdkmd") || d.StartsWith("igdkmdn") ? "driver de vídeo Intel" :
            d.StartsWith("dxgkrnl") || d.StartsWith("dxgmms") || d.StartsWith("watchdog") ? "parte de vídeo do Windows (geralmente causada pelo driver da placa)" :
            d.StartsWith("netwtw") || d.StartsWith("netwbw") || d.StartsWith("netwlv") ? "Wi-Fi Intel" :
            d.StartsWith("rt640") || d.StartsWith("rtwlane") || d.StartsWith("rtux") || d.StartsWith("rtkvhd") ? "placa de rede ou som Realtek" :
            d.StartsWith("e1d") || d.StartsWith("e1r") || d.StartsWith("e2f") ? "rede cabeada Intel" :
            d.StartsWith("tcpip") || d.StartsWith("ndis") || d.StartsWith("netio") ? "rede do Windows (geralmente causada por driver de rede, VPN ou antivírus)" :
            d.StartsWith("storport") || d.StartsWith("stornvme") || d.StartsWith("storahci") || d.StartsWith("iastor") ? "armazenamento (SSD/HD ou controlador)" :
            d.StartsWith("ntfs") ? "sistema de arquivos (disco)" :
            d.StartsWith("usbxhci") || d.StartsWith("ucx01000") || d.StartsWith("usbhub") ? "USB" :
            d.StartsWith("wdfilter") || d.StartsWith("wdboot") ? "Microsoft Defender" :
            d.StartsWith("vgk") ? "anticheat Vanguard (Riot)" :
            d.StartsWith("easyanticheat") || d.StartsWith("eac") ? "anticheat EasyAntiCheat" :
            d.StartsWith("beservice") || d.StartsWith("bedaisy") ? "anticheat BattlEye" :
            d.StartsWith("klif") || d.StartsWith("kl1") ? "antivírus Kaspersky" :
            d.StartsWith("aswsp") || d.StartsWith("aswarpot") || d.StartsWith("aswsnx") ? "antivírus Avast/AVG" :
            d.StartsWith("winring0") ? "WinRing0 (programas de monitoramento antigos)" :
            d.StartsWith("rzudd") || d.StartsWith("rzdev") ? "periféricos Razer" :
            d.StartsWith("lgcore") || d.StartsWith("lghub") ? "periféricos Logitech" :
            d.StartsWith("vboxdrv") || d.StartsWith("vmx86") || d.StartsWith("vmci") ? "máquina virtual (VirtualBox/VMware)" :
            null;
        return who == null ? "" : $" · {who}";
    }
}
