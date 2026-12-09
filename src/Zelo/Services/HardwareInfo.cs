using System.Net.NetworkInformation;
using Microsoft.Win32;
using Zelo.Core;

namespace Zelo.Services;

public record InfoItem(string Label, string Value);
public record InfoSection(string Title, List<InfoItem> Items);

public record MemModule(long Capacity, int RatedSpeed, int ConfiguredSpeed, string Maker, string Part, int SmbiosType, string Slot, string Bank = "");

public record DiskInfo(string Name, string Media, string Bus, long Size, string Health,
    int? Temperature, int? Wear, long? PowerOnHours, long? ReadErrors, bool IsSystemDisk);

public record GpuInfo(string Name, string Vendor, string DriverVersion, DateTime DriverDate, long Vram);

/// <summary>Números principais para os cartões de destaque da Visão geral.</summary>
public record Summary(string Cpu, string CpuDetail, string Gpu, string GpuDetail,
    long RamTotal, double RamUsedPct, string DiskName, string DiskDetail, double DiskUsedPct, string Windows, string Uptime);

/// <summary>Inventário do PC. Lê WMI, registro e APIs do Windows; não muda nada.</summary>
public static class HardwareInfo
{
    /// <summary>Leitura feita durante a tela de abertura, para a Visão geral abrir pronta.</summary>
    public static Task<(List<InfoSection> Sections, Summary Summary)>? Preload { get; set; }

    public static Summary GetSummary()
    {
        var cpu = Sys.Wmi("SELECT Name,NumberOfCores,NumberOfLogicalProcessors FROM Win32_Processor").FirstOrDefault();
        var gpu = Gpus().FirstOrDefault(g => g.Vendor is "NVIDIA" or "AMD") ?? Gpus().FirstOrDefault();
        var os = Sys.Wmi("SELECT Caption,TotalVisibleMemorySize,FreePhysicalMemory FROM Win32_OperatingSystem").FirstOrDefault();
        long total = Memory().Sum(m => m.Capacity);
        double ramUsed = 0;
        if (os != null && os.L("TotalVisibleMemorySize") > 0)
            ramUsed = 100 * (1 - (double)os.L("FreePhysicalMemory") / os.L("TotalVisibleMemorySize"));
        var sys = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\");
        double diskUsed = sys.IsReady && sys.TotalSize > 0 ? 100 * (1 - (double)sys.TotalFreeSpace / sys.TotalSize) : 0;
        var disk = Disks().FirstOrDefault(d => d.IsSystemDisk);
        return new Summary(
            cpu?.S("Name") ?? "—",
            cpu == null ? "" : $"{cpu.L("NumberOfCores")} núcleos · {cpu.L("NumberOfLogicalProcessors")} threads",
            gpu?.Name ?? "—",
            gpu == null ? "" : (gpu.Vram > 0 ? Fmt.Bytes(gpu.Vram) + " · " : "") + "driver " + gpu.DriverVersion,
            total, ramUsed,
            disk?.Name ?? sys.Name,
            sys.IsReady ? $"{Fmt.Bytes(sys.TotalFreeSpace)} livres de {Fmt.Bytes(sys.TotalSize)}" : "",
            diskUsed,
            os?.S("Caption").Replace("Microsoft ", "") ?? "Windows",
            Fmt.Span(TimeSpan.FromMilliseconds(Environment.TickCount64)));
    }

    public static List<InfoSection> Collect()
    {
        var r = new List<InfoSection>();
        Safe(r, SystemSection);
        Safe(r, () => Sys.Wmi("SELECT Name,NumberOfCores,NumberOfLogicalProcessors,MaxClockSpeed,SocketDesignation FROM Win32_Processor")
            .Select(c => new InfoSection("Processador",
            [
                new("Modelo", c.S("Name")),
                new("Núcleos / threads", $"{c.L("NumberOfCores")} / {c.L("NumberOfLogicalProcessors")}"),
                new("Clock base", $"{c.L("MaxClockSpeed")} MHz"),
                new("Soquete", c.S("SocketDesignation")),
            ])).FirstOrDefault());
        Safe(r, BoardSection);
        Safe(r, MemorySection);
        foreach (var g in Gpus())
            r.Add(new InfoSection("Placa de vídeo",
            [
                new("Modelo", g.Name),
                new("Memória de vídeo", g.Vram > 0 ? Fmt.Bytes(g.Vram) : "—"),
                new("Driver", g.DriverVersion),
                new("Data do driver", $"{Fmt.Date(g.DriverDate)} ({Fmt.Ago(g.DriverDate)})"),
            ]));
        Safe(r, DisplaySection);
        Safe(r, DiskSection);
        Safe(r, VolumeSection);
        Safe(r, NetworkSection);
        return r;
    }

    static void Safe(List<InfoSection> list, Func<InfoSection?> f)
    {
        try { var s = f(); if (s != null && s.Items.Count > 0) list.Add(s); }
        catch (Exception e) { Log.Write("Inventário: " + e.Message); }
    }

    static InfoSection SystemSection()
    {
        var items = new List<InfoItem>();
        using var cv = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
        var os = Sys.Wmi("SELECT Caption,BuildNumber,LastBootUpTime,InstallDate FROM Win32_OperatingSystem").FirstOrDefault();
        if (os != null)
        {
            items.Add(new("Windows", $"{os.S("Caption")} {cv?.GetValue("DisplayVersion")}".Trim()));
            items.Add(new("Build", $"{os.S("BuildNumber")}.{cv?.GetValue("UBR")}"));
            var boot = os.D("LastBootUpTime");
            if (boot != DateTime.MinValue) items.Add(new("Ligado há", Fmt.Span(DateTime.Now - boot)));
            var inst = os.D("InstallDate");
            if (inst != DateTime.MinValue) items.Add(new("Windows instalado em", Fmt.Date(inst)));
        }
        items.Add(new("Nome do PC", Environment.MachineName));
        items.Add(new("Secure Boot", SecureBoot()));
        items.Add(new("TPM", Tpm()));
        return new InfoSection("Sistema", items);
    }

    public static string SecureBoot()
    {
        var v = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled", null);
        return v switch { 1 => "Ligado", 0 => "Desligado", _ => "Não suportado (BIOS legado)" };
    }

    static string Tpm()
    {
        var t = Sys.Wmi("SELECT SpecVersion FROM Win32_Tpm", @"root\cimv2\Security\MicrosoftTpm").FirstOrDefault();
        return t == null ? "Não encontrado" : "Versão " + t.S("SpecVersion").Split(',')[0];
    }

    static InfoSection BoardSection()
    {
        var items = new List<InfoItem>();
        var b = Sys.Wmi("SELECT Manufacturer,Product FROM Win32_BaseBoard").FirstOrDefault();
        if (b != null) items.Add(new("Placa-mãe", $"{b.S("Manufacturer")} {b.S("Product")}"));
        var bios = Sys.Wmi("SELECT SMBIOSBIOSVersion,ReleaseDate FROM Win32_BIOS").FirstOrDefault();
        if (bios != null)
        {
            var d = bios.D("ReleaseDate");
            items.Add(new("BIOS", $"{bios.S("SMBIOSBIOSVersion")} · {Fmt.Date(d)} ({Fmt.Ago(d)})"));
        }
        return new InfoSection("Placa-mãe", items);
    }

    public static List<MemModule> Memory() =>
        Sys.Wmi("SELECT Capacity,Speed,ConfiguredClockSpeed,Manufacturer,PartNumber,SMBIOSMemoryType,DeviceLocator,BankLabel FROM Win32_PhysicalMemory")
            .Select(m => new MemModule(m.L("Capacity"), (int)m.L("Speed"), (int)m.L("ConfiguredClockSpeed"),
                m.S("Manufacturer"), m.S("PartNumber"), (int)m.L("SMBIOSMemoryType"), m.S("DeviceLocator"), m.S("BankLabel")))
            .ToList();

    public static string MemType(int smbios) => smbios switch { 24 => "DDR3", 26 => "DDR4", 34 => "DDR5", 35 => "LPDDR5", 30 => "LPDDR4", _ => "" };

    static InfoSection MemorySection()
    {
        var mods = Memory();
        var items = new List<InfoItem> { new("Total", Fmt.Bytes(mods.Sum(m => m.Capacity))) };
        var slots = Sys.Wmi("SELECT MemoryDevices FROM Win32_PhysicalMemoryArray").Sum(a => a.L("MemoryDevices"));
        if (slots > 0) items.Add(new("Pentes / slots", $"{mods.Count} de {slots}"));
        // O nome do slot (DeviceLocator) se repete em muitas placas ("DIMM 0" duas vezes), então numera.
        for (int i = 0; i < mods.Count; i++)
        {
            var m = mods[i];
            items.Add(new($"Pente {i + 1}", $"{Fmt.Bytes(m.Capacity)} {MemType(m.SmbiosType)} · {m.ConfiguredSpeed} MT/s · {m.Maker} {m.Part}".Trim()));
        }
        return new InfoSection("Memória RAM", items);
    }

    public static List<GpuInfo> Gpus()
    {
        var vram = GpuVram();
        return Sys.Wmi("SELECT Name,DriverVersion,DriverDate,PNPDeviceID FROM Win32_VideoController")
            .Select(g =>
            {
                var id = g.S("PNPDeviceID").ToUpperInvariant();
                string vendor = id.Contains("VEN_10DE") ? "NVIDIA" : id.Contains("VEN_1002") ? "AMD" : id.Contains("VEN_8086") ? "Intel" : "Outro";
                vram.TryGetValue(g.S("Name"), out var mem);
                return new GpuInfo(g.S("Name"), vendor, g.S("DriverVersion"), g.D("DriverDate"), mem);
            })
            .Where(g => g.Vendor != "Outro" || g.Vram > 0) // ignora adaptadores virtuais (área de trabalho remota etc.)
            .ToList();
    }

    /// <summary>A memória de vídeo correta (acima de 4 GB) só aparece no registro do driver.</summary>
    static Dictionary<string, long> GpuVram()
    {
        var d = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        using var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
        if (k == null) return d;
        foreach (var n in k.GetSubKeyNames().Where(n => n.All(char.IsDigit)))
        {
            try
            {
                using var s = k.OpenSubKey(n);
                if (s?.GetValue("DriverDesc") is not string desc) continue;
                long v = s.GetValue("HardwareInformation.qwMemorySize") switch
                {
                    long l => l,
                    byte[] b when b.Length >= 8 => BitConverter.ToInt64(b, 0),
                    int i => (uint)i,
                    _ => 0,
                };
                if (v > 0) d[desc] = v;
            }
            catch { /* subchaves protegidas */ }
        }
        return d;
    }

    static InfoSection DisplaySection() => new("Monitores",
        Native.Displays().Select(m => new InfoItem(m.Monitor,
            $"{m.Width}×{m.Height} a {m.Hz} Hz" + (m.MaxHz > m.Hz ? $" (aceita até {m.MaxHz} Hz)" : ""))).ToList());

    public static List<DiskInfo> Disks()
    {
        const string scope = @"root\Microsoft\Windows\Storage";
        var rel = Sys.Wmi("SELECT DeviceId,Temperature,Wear,PowerOnHours,ReadErrorsUncorrected FROM MSFT_StorageReliabilityCounter", scope)
            .GroupBy(x => x.S("DeviceId")).ToDictionary(g => g.Key, g => g.First());
        int sysDisk = SystemDiskNumber();

        return Sys.Wmi("SELECT DeviceId,FriendlyName,MediaType,BusType,Size,HealthStatus FROM MSFT_PhysicalDisk", scope).Select(p =>
        {
            var id = p.S("DeviceId");
            rel.TryGetValue(id, out var r);
            int? Int(string prop) { if (r == null || r[prop] == null) return null; return (int)r.L(prop); }
            long? Long(string prop) { if (r == null || r[prop] == null) return null; return r.L(prop); }
            string media = p.L("MediaType") switch { 3 => "HD", 4 => "SSD", 5 => "SCM", _ => "Desconhecido" };
            string bus = p.L("BusType") switch { 7 => "USB", 11 => "SATA", 17 => "NVMe", 8 => "RAID", 10 => "SAS", 12 => "SD", _ => "Outro" };
            if (bus == "NVMe" && media == "Desconhecido") media = "SSD";
            string health = p.L("HealthStatus") switch { 0 => "Saudável", 1 => "Alerta", 2 => "Com defeito", _ => "Desconhecido" };
            return new DiskInfo(p.S("FriendlyName"), media, bus, p.L("Size"), health,
                Int("Temperature") is > 0 and var t ? t : null, Int("Wear"), Long("PowerOnHours"), Long("ReadErrorsUncorrected"),
                int.TryParse(id, out var n) && n == sysDisk);
        }).ToList();
    }

    static int SystemDiskNumber()
    {
        var letter = Path.GetPathRoot(Environment.SystemDirectory)?.TrimEnd('\\', ':') ?? "C";
        var part = Sys.Wmi($"SELECT DiskNumber FROM MSFT_Partition WHERE DriveLetter='{letter}'", @"root\Microsoft\Windows\Storage").FirstOrDefault();
        return part == null ? -1 : (int)part.L("DiskNumber");
    }

    static InfoSection DiskSection() => new("Discos",
        Disks().Select(d => new InfoItem(d.Name,
            $"{d.Media} {d.Bus} · {Fmt.Bytes(d.Size)} · {d.Health}" +
            (d.Wear is int w ? $" · desgaste {w}%" : "") +
            (d.Temperature is int t ? $" · {t} °C" : "") +
            (d.IsSystemDisk ? " · disco do Windows" : ""))).ToList());

    static InfoSection VolumeSection() => new("Partições",
        DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).Select(d =>
        {
            double free = d.TotalSize == 0 ? 0 : (double)d.TotalFreeSpace / d.TotalSize;
            return new InfoItem($"{d.Name} {d.VolumeLabel}".Trim(),
                $"{Fmt.Bytes(d.TotalFreeSpace)} livres de {Fmt.Bytes(d.TotalSize)} ({free:P0}) · {d.DriveFormat}");
        }).ToList());

    static InfoSection NetworkSection() => new("Rede",
        NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up &&
                        n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel))
            .Select(n => new InfoItem(n.Name, $"{n.Description} · {(n.Speed > 0 ? n.Speed / 1_000_000 + " Mbps" : "—")}"))
            .ToList());

    public static bool HasBattery() => Sys.Wmi("SELECT Name FROM Win32_Battery").Count > 0;
}
