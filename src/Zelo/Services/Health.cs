using System.Diagnostics.Eventing.Reader;
using LibreHardwareMonitor.Hardware;
using Microsoft.Win32;
using Zelo.Core;

namespace Zelo.Services;

public class Finding
{
    public Severity Level { get; init; }
    public string LevelText => Levels.Text(Level);
    public required string Area { get; init; }
    public required string Title { get; init; }
    public string Detail { get; init; } = "";
    public string Advice { get; init; } = "";
    public bool HasAdvice => Advice.Length > 0;

    /// <summary>"page:clean" abre uma página do Zelo; outro texto é aberto pelo Windows (ms-settings:, https:).</summary>
    public string? ActionTarget { get; init; }
    public string ActionLabel { get; init; } = "";
    public bool HasAction => ActionTarget != null;
}

/// <summary>
/// Verificação de saúde. Cada item explica o que foi visto, por que importa e o que fazer.
/// Só leitura: nada aqui muda o PC.
/// </summary>
public static class Health
{
    public static async Task<List<Finding>> RunAsync(IProgress<string>? progress = null)
    {
        var list = new List<Finding>();
        var checks = new (string Name, Func<List<Finding>, Task> Run)[]
        {
            ("Windows", WindowsVersion),
            ("reinicialização", Restart),
            ("discos", Disks),
            ("vida útil do SSD", SsdLife),
            ("driver de vídeo", GpuDriver),
            ("espaço livre", Space),
            ("bateria", Battery),
            ("antivírus", Antivirus),
            ("eventos do sistema", Events),
            ("temperaturas", Temperatures),
            ("memória", Memory),
            ("monitores", Monitors),
            ("dispositivos", Devices),
            ("TRIM do SSD", Trim),
            ("Windows Update", UpdateAge),
            ("inicialização", StartupCount),
        };
        foreach (var (name, run) in checks)
        {
            progress?.Report($"Verificando {name}…");
            try { await run(list); }
            catch (Exception e) { Log.Write($"Saúde/{name}: {e.Message}"); }
        }
        return list.OrderByDescending(f => f.Level).ToList();
    }

    static Task WindowsVersion(List<Finding> f)
    {
        int build = Environment.OSVersion.Version.Build;
        if (build < 22000)
            f.Add(new Finding
            {
                Level = Severity.Critico, Area = "Windows", Title = "Windows 10 sem atualizações de segurança",
                Detail = "O suporte do Windows 10 terminou em outubro de 2025, e o ESU para uso doméstico acabou em outubro de 2026.",
                Advice = "Atualize para o Windows 11 se o PC for compatível. Se não for, considere o ESU pago ou trocar de sistema.",
                ActionTarget = "ms-settings:windowsupdate", ActionLabel = "Abrir Windows Update",
            });
        else if (build < 26200)
            f.Add(new Finding
            {
                Level = Severity.Atencao, Area = "Windows", Title = "Versão do Windows 11 fora do suporte",
                Detail = $"Build {build}. As edições Home e Pro das versões 23H2 e 24H2 já não recebem atualizações de segurança.",
                Advice = "Instale a versão mais recente pelo Windows Update.",
                ActionTarget = "ms-settings:windowsupdate", ActionLabel = "Abrir Windows Update",
            });
        else
            f.Add(new Finding { Level = Severity.Ok, Area = "Windows", Title = $"Windows em versão suportada (build {build})" });
        return Task.CompletedTask;
    }

    static Task Restart(List<Finding> f)
    {
        bool pending =
            Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending") != null ||
            Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired") != null;
        if (pending)
            f.Add(new Finding
            {
                Level = Severity.Atencao, Area = "Windows", Title = "Reinicialização pendente",
                Detail = "Há atualizações ou mudanças esperando o PC reiniciar para terminar.",
                Advice = "Reinicie quando puder. Enquanto isso, algumas atualizações ficam pela metade.",
            });

        var up = TimeSpan.FromMilliseconds(Environment.TickCount64);
        if (up.TotalDays > 7)
            f.Add(new Finding
            {
                Level = Severity.Dica, Area = "Windows", Title = $"PC ligado há {Fmt.Span(up)} sem reiniciar",
                Detail = "Com a Inicialização Rápida ligada, \"desligar\" não zera o sistema; só \"reiniciar\" zera.",
                Advice = "Reiniciar de vez em quando libera memória presa por drivers e aplica atualizações.",
            });
        return Task.CompletedTask;
    }

    static Task Disks(List<Finding> f)
    {
        foreach (var d in HardwareInfo.Disks())
        {
            string name = $"{d.Name} ({d.Media} {d.Bus})";
            if (d.Health != "Saudável" && d.Health != "Desconhecido")
                f.Add(new Finding
                {
                    Level = Severity.Critico, Area = "Discos", Title = $"{name}: o próprio disco relata \"{d.Health}\"",
                    Detail = "O disco avisou pelo SMART que está com problema.",
                    Advice = "Faça cópia dos arquivos importantes agora e planeje a troca do disco.",
                });
            if (d.Wear is int w && w >= 80)
                f.Add(new Finding
                {
                    Level = w >= 95 ? Severity.Critico : Severity.Atencao, Area = "Discos",
                    Title = $"{name}: {w}% da vida útil de escrita usada",
                    Detail = "Esse número vem do próprio SSD e mede quanto da escrita prevista pelo fabricante já foi usada.",
                    Advice = "Mantenha cópia de segurança em dia. Acima de 100% o SSD pode passar a funcionar só para leitura.",
                });
            if (d.ReadErrors is long re && re > 0)
                f.Add(new Finding
                {
                    Level = Severity.Atencao, Area = "Discos", Title = $"{name}: {re} erros de leitura não corrigidos",
                    Detail = "O disco não conseguiu ler alguns dados mesmo depois de tentar corrigir.",
                    Advice = "Faça cópia de segurança. Em HD, confira o cabo SATA; se o número subir, troque o disco.",
                });
            int hot = d.Bus == "NVMe" ? 70 : 55;
            if (d.Temperature is int t && t >= hot)
                f.Add(new Finding
                {
                    Level = Severity.Atencao, Area = "Discos", Title = $"{name} a {t} °C",
                    Detail = d.Bus == "NVMe" ? "SSDs NVMe reduzem a velocidade sozinhos perto de 70–80 °C." : "HDs e SSDs SATA duram mais abaixo de 50 °C.",
                    Advice = "Melhore o fluxo de ar no gabinete. Em NVMe, um dissipador simples já resolve.",
                });
            if (d.Media == "HD" && d.PowerOnHours is long h && h > 35_000)
                f.Add(new Finding
                {
                    Level = Severity.Dica, Area = "Discos", Title = $"{name}: {h:N0} horas ligado (~{h / 8760} anos)",
                    Detail = "HDs com tanto uso falham com mais frequência.",
                    Advice = "Garanta cópia de segurança dos arquivos desse disco.",
                });
            if (d.IsSystemDisk && d.Media == "HD")
                f.Add(new Finding
                {
                    Level = Severity.Dica, Area = "Discos", Title = "O Windows está num HD",
                    Detail = "HD é dezenas de vezes mais lento que SSD para abrir programas e iniciar o Windows.",
                    Advice = "Trocar por um SSD é a melhoria mais perceptível que dá para fazer nesse PC.",
                });
            if (d.Health == "Saudável" && d.Wear is not >= 80 && d.ReadErrors is not > 0)
                f.Add(new Finding
                {
                    Level = Severity.Ok, Area = "Discos",
                    Title = $"{name} saudável" + (d.Wear is int ww ? $" (desgaste {ww}%)" : "") + (d.Temperature is int tt ? $", {tt} °C" : ""),
                });
        }
        return Task.CompletedTask;
    }

    /// <summary>
    /// Quanto da escrita prevista pelo fabricante o SSD já usou (o próprio SSD informa) e quanto falta no mesmo ritmo.
    /// O total gravado vem dos sensores, quando o disco informa.
    /// </summary>
    static async Task SsdLife(List<Finding> f)
    {
        var ssds = HardwareInfo.Disks().Where(d => d.Media == "SSD" && d.Wear is int).ToList();
        if (ssds.Count == 0) return;
        Dictionary<string, float> written = [];
        try
        {
            var pc = await SensorHub.UpdateAsync();
            foreach (var hw in pc.Hardware.Where(h => h.HardwareType == HardwareType.Storage))
                if (hw.Sensors.FirstOrDefault(s => s.SensorType == SensorType.Data && s.Name.Contains("Written", StringComparison.OrdinalIgnoreCase))?.Value is float gb)
                    written[hw.Name] = gb;
        }
        catch { }
        foreach (var d in ssds)
        {
            int w = d.Wear!.Value;
            var gb = written.FirstOrDefault(x => x.Key.Contains(d.Name, StringComparison.OrdinalIgnoreCase) || d.Name.Contains(x.Key, StringComparison.OrdinalIgnoreCase)).Value;
            string wrote = gb > 0 ? $", {Fmt.Bytes(gb * 1024d * 1024 * 1024)} gravados" : "";
            string rest = "";
            if (w >= 1 && d.PowerOnHours is long h && h > 100)
            {
                double remaining = h * (100.0 - w) / w;
                rest = $"Usou {w}% em {h:N0} horas ligado. No mesmo ritmo, aguenta mais umas {remaining:N0} horas ligado " +
                       $"(perto de {remaining / 2920:0} anos usando 8 horas por dia).";
            }
            else if (w == 0) rest = "Ainda não usou nem 1% da escrita prevista pelo fabricante.";
            if (w >= 80) continue; // a verificação de discos já avisa nesse caso
            f.Add(new Finding
            {
                Level = Severity.Ok, Area = "Discos", Title = $"{d.Name}: {w}% da vida útil usada{wrote}",
                Detail = rest + " A vida útil do SSD é medida pelo total que dá para gravar (TBW); ler não gasta.",
            });
        }
    }

    /// <summary>Driver de vídeo muito antigo: avisa e leva à página oficial do fabricante.</summary>
    static Task GpuDriver(List<Finding> f)
    {
        foreach (var g in HardwareInfo.Gpus())
        {
            if (g.DriverDate == DateTime.MinValue || g.Name.Contains("Basic Display", StringComparison.OrdinalIgnoreCase)) continue;
            var age = DateTime.Now - g.DriverDate;
            var (url, who) = g.Vendor switch
            {
                "NVIDIA" => ("https://www.nvidia.com/pt-br/drivers/", "NVIDIA"),
                "AMD" => ("https://www.amd.com/pt/support/download/drivers.html", "AMD"),
                "Intel" => ("https://www.intel.com.br/content/www/br/pt/support/detect.html", "Intel"),
                _ => ("", ""),
            };
            if (age.TotalDays > 365)
                f.Add(new Finding
                {
                    Level = Severity.Atencao, Area = "Drivers", Title = $"Driver de vídeo com {Fmt.Ago(g.DriverDate)} ({g.Name})",
                    Detail = $"Versão {g.DriverVersion}, de {Fmt.Date(g.DriverDate)}. Drivers novos corrigem travamentos e melhoram o desempenho em jogos recentes.",
                    Advice = who.Length > 0 ? $"Baixe o mais recente no site da {who}. O Windows Update costuma oferecer uma versão mais antiga." : "Procure o driver mais recente no site do fabricante do PC ou da placa.",
                    ActionTarget = url.Length > 0 ? url : null, ActionLabel = $"Abrir site da {who}",
                });
            else if (age.TotalDays > 180)
                f.Add(new Finding
                {
                    Level = Severity.Dica, Area = "Drivers", Title = $"Driver de vídeo com {Fmt.Ago(g.DriverDate)} ({g.Name})",
                    Detail = $"Versão {g.DriverVersion}. Se você joga lançamentos, vale conferir se há versão nova.",
                    ActionTarget = url.Length > 0 ? url : null, ActionLabel = $"Abrir site da {who}",
                });
            else
                f.Add(new Finding { Level = Severity.Ok, Area = "Drivers", Title = $"Driver de vídeo recente ({g.Name}, {Fmt.Date(g.DriverDate)})" });
        }
        return Task.CompletedTask;
    }

    static Task Space(List<Finding> f)
    {
        foreach (var d in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady && d.TotalSize > 0))
        {
            double free = (double)d.TotalFreeSpace / d.TotalSize;
            if (free < 0.10)
                f.Add(new Finding
                {
                    Level = free < 0.05 ? Severity.Critico : Severity.Atencao, Area = "Espaço",
                    Title = $"Disco {d.Name} com só {free:P0} livre ({Fmt.Bytes(d.TotalFreeSpace)})",
                    Detail = "Com pouco espaço, atualizações falham, o arquivo de paginação não cresce e SSDs ficam mais lentos.",
                    Advice = "Deixe pelo menos 10–15% livre. A página Limpeza mostra o que dá para tirar e por quê.",
                    ActionTarget = "page:clean", ActionLabel = "Abrir Limpeza",
                });
        }
        if (Directory.Exists(@"C:\Windows.old"))
            f.Add(new Finding
            {
                Level = Severity.Dica, Area = "Espaço", Title = "Existe uma instalação anterior do Windows (Windows.old)",
                Detail = "Ela serve para voltar à versão anterior e costuma ocupar de 10 a 30 GB.",
                Advice = "Se está tudo funcionando, remova em Configurações > Armazenamento > Arquivos temporários > \"Instalação anterior do Windows\".",
                ActionTarget = "ms-settings:storagesense", ActionLabel = "Abrir Armazenamento",
            });
        return Task.CompletedTask;
    }

    static Task Battery(List<Finding> f)
    {
        const string scope = @"root\wmi";
        var design = Sys.Wmi("SELECT DesignedCapacity FROM BatteryStaticData", scope).FirstOrDefault()?.L("DesignedCapacity") ?? 0;
        var full = Sys.Wmi("SELECT FullChargedCapacity FROM BatteryFullChargedCapacity", scope).FirstOrDefault()?.L("FullChargedCapacity") ?? 0;
        if (design <= 0 || full <= 0) return Task.CompletedTask;
        var cycles = Sys.Wmi("SELECT CycleCount FROM BatteryCycleCount", scope).FirstOrDefault()?.L("CycleCount") ?? 0;
        double wear = 1 - (double)full / design;
        string cyc = cycles > 0 ? $", {cycles} ciclos" : "";
        f.Add(new Finding
        {
            Level = wear > 0.4 ? Severity.Atencao : wear > 0.2 ? Severity.Dica : Severity.Ok,
            Area = "Bateria",
            Title = $"Bateria com {Math.Max(0, wear):P0} de desgaste{cyc}",
            Detail = $"Carga total hoje: {full:N0} mWh. Quando nova: {design:N0} mWh.",
            Advice = "Para durar mais: evite ficar sempre em 100% na tomada (use o limite de carga do fabricante, se existir), evite calor e descargas até 0%.",
            ActionTarget = "cmd:powercfg /batteryreport /output \"%USERPROFILE%\\Desktop\\relatorio-bateria.html\"",
            ActionLabel = "Gerar relatório de bateria",
        });
        return Task.CompletedTask;
    }

    static Task Antivirus(List<Finding> f)
    {
        var av = Sys.Wmi("SELECT displayName,productState FROM AntiVirusProduct", @"root\SecurityCenter2");
        var on = av.Where(a => ((a.L("productState") >> 12) & 0xF) == 1).ToList();
        if (on.Count == 0)
            f.Add(new Finding
            {
                Level = Severity.Critico, Area = "Segurança", Title = "Nenhum antivírus ativo",
                Detail = "A Central de Segurança não encontrou proteção em tempo real ligada.",
                Advice = "Ligue o Microsoft Defender em Segurança do Windows.",
                ActionTarget = "windowsdefender:", ActionLabel = "Abrir Segurança do Windows",
            });
        foreach (var a in on)
        {
            bool outdated = ((a.L("productState") >> 4) & 0xF) != 0;
            f.Add(new Finding
            {
                Level = outdated ? Severity.Atencao : Severity.Ok, Area = "Segurança",
                Title = outdated ? $"{a.S("displayName")} com definições desatualizadas" : $"{a.S("displayName")} ativo e atualizado",
                Advice = outdated ? "Abra o antivírus e atualize as definições." : "",
            });
        }
        return Task.CompletedTask;
    }

    static int Count(string log, string provider, string ids, int days)
    {
        long ms = (long)TimeSpan.FromDays(days).TotalMilliseconds;
        string idFilter = ids.Length > 0 ? " and (" + string.Join(" or ", ids.Split(',').Select(i => $"EventID={i}")) + ")" : "";
        var q = new EventLogQuery(log, PathType.LogName,
            $"*[System[Provider[@Name='{provider}']{idFilter} and TimeCreated[timediff(@SystemTime) <= {ms}]]]");
        int n = 0;
        using var reader = new EventLogReader(q);
        while (reader.ReadEvent() is { } e) { e.Dispose(); n++; if (n >= 999) break; }
        return n;
    }

    static Task Events(List<Finding> f) => Task.Run(() =>
    {
        int power = Count("System", "Microsoft-Windows-Kernel-Power", "41", 30);
        if (power > 0)
            f.Add(new Finding
            {
                Level = power > 2 ? Severity.Atencao : Severity.Dica, Area = "Estabilidade",
                Title = $"{power} desligamento(s) inesperado(s) nos últimos 30 dias",
                Detail = "O Windows foi desligado sem encerrar direito: queda de energia, botão segurado, travamento ou fonte/temperatura.",
                Advice = "Se não foi você nem queda de luz: confira temperaturas, a fonte e se há overclock instável. Um nobreak ou filtro de linha protege contra quedas.",
            });

        int bsod = Count("System", "Microsoft-Windows-WER-SystemErrorReporting", "1001", 90)
                 + Count("System", "BugCheck", "1001", 90);
        if (bsod > 0)
            f.Add(new Finding
            {
                Level = Severity.Atencao, Area = "Estabilidade", Title = $"{bsod} tela(s) azul(is) nos últimos 90 dias",
                Detail = "Telas azuis quase sempre vêm de driver com defeito, memória instável ou superaquecimento.",
                Advice = "Atualize drivers de vídeo e chipset, desfaça overclock/XMP para testar e rode o Diagnóstico de Memória do Windows.",
                ActionTarget = "cmd:mdsched.exe", ActionLabel = "Diagnóstico de memória",
            });

        int whea = Count("System", "Microsoft-Windows-WHEA-Logger", "", 30);
        if (whea > 0)
            f.Add(new Finding
            {
                Level = whea > 10 ? Severity.Atencao : Severity.Dica, Area = "Estabilidade",
                Title = $"{whea} aviso(s) de erro de hardware (WHEA) em 30 dias",
                Detail = "O processador, a memória ou o PCIe relataram erros. Muitos são corrigidos sozinhos, mas indicam instabilidade.",
                Advice = "Comum com overclock, undervolt ou XMP agressivo. Teste com as configurações padrão da BIOS.",
            });

        int disk = Count("System", "disk", "7,11,51,153", 30) + Count("System", "Ntfs", "55", 30);
        if (disk > 0)
            f.Add(new Finding
            {
                Level = Severity.Atencao, Area = "Discos", Title = $"{disk} erro(s) de disco no registro do Windows em 30 dias",
                Detail = "Blocos defeituosos, falhas de leitura ou problemas no sistema de arquivos.",
                Advice = "Faça cópia de segurança e rode uma verificação do disco. Se for HD, troque o cabo SATA para testar.",
                ActionTarget = "cmd:chkdsk C: /scan", ActionLabel = "Verificar disco C:",
            });

        if (power == 0 && bsod == 0 && whea == 0 && disk == 0)
            f.Add(new Finding { Level = Severity.Ok, Area = "Estabilidade", Title = "Sem travamentos, telas azuis ou erros de hardware recentes" });
    });

    static async Task Temperatures(List<Finding> f)
    {
        var pc = await SensorHub.UpdateAsync();
        var cpu = SensorHub.Max(pc, SensorType.Temperature, HardwareType.Cpu);
        var gpu = SensorHub.Max(pc, SensorType.Temperature, HardwareType.GpuNvidia, HardwareType.GpuAmd, HardwareType.GpuIntel);

        if (cpu is null && !SensorHub.PawnIoInstalled)
            f.Add(new Finding
            {
                Level = Severity.Dica, Area = "Temperatura", Title = "Temperatura da CPU indisponível",
                Detail = "Para ler a temperatura do processador o Windows precisa do driver PawnIO (assinado e de código aberto).",
                Advice = "Instale pela página Sensores. Atenção: alguns anticheats de jogos online não aceitam drivers desse tipo.",
                ActionTarget = "page:sensors", ActionLabel = "Abrir Sensores",
            });
        if (cpu is float c)
            f.Add(new Finding
            {
                Level = c >= 90 ? Severity.Atencao : Severity.Ok, Area = "Temperatura",
                Title = $"CPU a {c:0} °C agora",
                Detail = c >= 90 ? "Muito quente para uso leve. O processador reduz a velocidade para se proteger." : "",
                Advice = c >= 90 ? "Limpe a poeira, confira se o cooler está bem preso e se a pasta térmica tem mais de 4–5 anos." : "",
            });
        if (gpu is float g)
            f.Add(new Finding
            {
                Level = g >= 85 ? Severity.Atencao : Severity.Ok, Area = "Temperatura",
                Title = $"Placa de vídeo a {g:0} °C agora",
                Detail = g >= 85 ? "Quente demais para o momento. Pode ser poeira, ventoinha parada ou fluxo de ar ruim." : "",
                Advice = g >= 85 ? "Limpe as ventoinhas da placa e do gabinete; confira a curva de ventoinha no software da placa." : "",
            });
    }

    static Task Memory(List<Finding> f)
    {
        var mods = HardwareInfo.Memory();
        long total = mods.Sum(m => m.Capacity);
        if (total > 0 && total < 8L * 1024 * 1024 * 1024)
            f.Add(new Finding
            {
                Level = Severity.Dica, Area = "Memória", Title = $"Só {Fmt.Bytes(total)} de RAM",
                Detail = "O Windows 11 com navegador aberto já usa perto de 8 GB.",
                Advice = "Aumentar para 16 GB costuma ser a segunda melhoria mais perceptível, depois do SSD.",
            });

        // Velocidade padrão JEDEC costuma indicar que o perfil XMP/EXPO está desligado na BIOS.
        var first = mods.FirstOrDefault();
        if (first != null && !HardwareInfo.HasBattery() &&
            (first.SmbiosType == 26 && first.ConfiguredSpeed is > 0 and <= 2666 ||
             first.SmbiosType == 34 && first.ConfiguredSpeed is > 0 and <= 4800))
            f.Add(new Finding
            {
                Level = Severity.Dica, Area = "Memória",
                Title = $"Memória {HardwareInfo.MemType(first.SmbiosType)} rodando a {first.ConfiguredSpeed} MT/s",
                Detail = $"Essa é a velocidade padrão. Se o seu kit ({first.Maker} {first.Part}) é vendido como mais rápido, o perfil XMP/EXPO está desligado.",
                Advice = "Ative XMP (Intel) ou EXPO (AMD) na BIOS. Se o PC ficar instável depois, volte ao padrão.",
            });

        var os = Sys.Wmi("SELECT TotalVisibleMemorySize,FreePhysicalMemory FROM Win32_OperatingSystem").FirstOrDefault();
        if (os != null && os.L("TotalVisibleMemorySize") > 0)
        {
            double used = 1 - (double)os.L("FreePhysicalMemory") / os.L("TotalVisibleMemorySize");
            if (used > 0.9)
                f.Add(new Finding
                {
                    Level = Severity.Atencao, Area = "Memória", Title = $"{used:P0} da RAM em uso agora",
                    Detail = "Com a RAM cheia o Windows passa a usar o disco, e tudo fica lento.",
                    Advice = "Veja no Gerenciador de Tarefas o que está usando mais e feche ou desative na inicialização.",
                    ActionTarget = "cmd:taskmgr.exe", ActionLabel = "Abrir Gerenciador de Tarefas",
                });
        }
        return Task.CompletedTask;
    }

    static Task Monitors(List<Finding> f)
    {
        foreach (var m in Native.Displays().Where(m => m.MaxHz > m.Hz + 5))
            f.Add(new Finding
            {
                Level = Severity.Atencao, Area = "Monitor",
                Title = $"{m.Monitor} está a {m.Hz} Hz, mas aceita {m.MaxHz} Hz",
                Detail = "Muita gente compra monitor de taxa alta e esquece de ativar no Windows.",
                Advice = "Em Configurações > Vídeo > Vídeo avançado, escolha a maior taxa de atualização.",
                ActionTarget = "ms-settings:display-advanced", ActionLabel = "Abrir vídeo avançado",
            });
        return Task.CompletedTask;
    }

    static Task Devices(List<Finding> f)
    {
        var bad = Drivers.Problems().Where(p => p.Code != 22).ToList();
        if (bad.Count > 0)
            f.Add(new Finding
            {
                Level = Severity.Atencao, Area = "Drivers", Title = $"{bad.Count} dispositivo(s) com problema",
                Detail = string.Join("; ", bad.Take(4).Select(b => $"{b.Name}: {b.Meaning}")),
                Advice = "Veja a lista completa e o que fazer na página Drivers.",
                ActionTarget = "page:drivers", ActionLabel = "Abrir Drivers",
            });
        return Task.CompletedTask;
    }

    static async Task Trim(List<Finding> f)
    {
        var (_, output) = await Sys.Run("fsutil.exe", "behavior query DisableDeleteNotify", 15_000);
        // Saída: "NTFS DisableDeleteNotify = 0  (Habilitado)". 1 = TRIM desligado.
        if (output.Contains("NTFS DisableDeleteNotify = 1"))
            f.Add(new Finding
            {
                Level = Severity.Atencao, Area = "Discos", Title = "TRIM desligado",
                Detail = "Sem TRIM o SSD fica mais lento com o tempo e se desgasta mais.",
                Advice = "Rode como administrador: fsutil behavior set DisableDeleteNotify 0",
                ActionTarget = "cmd:fsutil behavior set DisableDeleteNotify 0", ActionLabel = "Ligar TRIM",
            });
    }

    static Task UpdateAge(List<Finding> f) => Task.Run(() =>
    {
        var t = Type.GetTypeFromProgID("Microsoft.Update.Session");
        if (t == null) return;
        dynamic session = Activator.CreateInstance(t)!;
        dynamic searcher = session.CreateUpdateSearcher();
        int count = searcher.GetTotalHistoryCount();
        if (count == 0) return;
        DateTime last = DateTime.MinValue;
        foreach (dynamic h in searcher.QueryHistory(0, Math.Min(count, 50)))
            if ((int)h.ResultCode == 2 && (DateTime)h.Date > last) last = h.Date; // 2 = sucesso
        if (last != DateTime.MinValue && (DateTime.Now - last).TotalDays > 45)
            f.Add(new Finding
            {
                Level = Severity.Atencao, Area = "Windows", Title = $"Última atualização instalada há {Fmt.Ago(last.ToLocalTime())}",
                Detail = "O Windows recebe correções de segurança todo mês.",
                Advice = "Abra o Windows Update e procure atualizações.",
                ActionTarget = "ms-settings:windowsupdate", ActionLabel = "Abrir Windows Update",
            });
    });

    static Task StartupCount(List<Finding> f)
    {
        int on = Startup.List().Count(s => s.Enabled);
        if (on > 12)
            f.Add(new Finding
            {
                Level = Severity.Dica, Area = "Inicialização", Title = $"{on} programas abrem junto com o Windows",
                Detail = "Cada um atrasa o início e fica gastando memória em segundo plano.",
                Advice = "Desative os que você não usa todo dia. Dá para reativar a qualquer momento.",
                ActionTarget = "page:startup", ActionLabel = "Abrir Inicialização",
            });
        return Task.CompletedTask;
    }
}
