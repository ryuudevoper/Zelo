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
    /// <summary>Nota de 0 a 100: começa em 100 e perde 25 por item crítico, 8 por atenção e 2 por dica.</summary>
    public static int Score(IEnumerable<Finding> r)
    {
        var l = r.ToList();
        return Math.Clamp(100 - l.Count(f => f.Level == Severity.Critico) * 25 - l.Count(f => f.Level == Severity.Atencao) * 8
                              - l.Count(f => f.Level == Severity.Dica) * 2, 0, 100);
    }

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
            ("saída de vídeo", VideoOutput),
            ("conexão da placa de vídeo", GpuLink),
            ("tempo de inicialização", BootTime),
            ("temperatura em repouso", IdleTrend),
            ("previsão de disco cheio", DiskFill),
            ("quedas da placa de vídeo", VideoCrashes),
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

        // Velocidade: a do kit (pelo código do pente ou pelo que o pente informa) contra a que está em uso.
        var first = mods.FirstOrDefault();
        bool desktop = !HardwareInfo.HasBattery();
        if (first != null && desktop && first.ConfiguredSpeed > 0)
        {
            int kit = Math.Max(RatedFromPart(first.Part), first.RatedSpeed);
            string type = HardwareInfo.MemType(first.SmbiosType);
            if (kit > first.ConfiguredSpeed + 100)
                f.Add(new Finding
                {
                    Level = Severity.Atencao, Area = "Memória",
                    Title = $"Memória rodando a {first.ConfiguredSpeed} MT/s, mas o kit é de {kit} MT/s",
                    Detail = $"Pelo código do pente ({first.Maker} {first.Part}), ele foi feito para {kit} MT/s. Na velocidade atual, jogos e programas pesados perdem desempenho à toa.",
                    Advice = "Ative o perfil XMP (Intel) ou EXPO (AMD) na BIOS. Se o PC ficar instável depois, volte ao padrão. Processadores mais antigos podem limitar a velocidade.",
                });
            else if (first.SmbiosType == 26 && first.ConfiguredSpeed <= 2666 || first.SmbiosType == 34 && first.ConfiguredSpeed <= 4800)
                f.Add(new Finding
                {
                    Level = Severity.Dica, Area = "Memória",
                    Title = $"Memória {type} rodando a {first.ConfiguredSpeed} MT/s",
                    Detail = $"Essa é a velocidade padrão. Se o seu kit ({first.Maker} {first.Part}) é vendido como mais rápido, o perfil XMP/EXPO está desligado.",
                    Advice = "Ative XMP (Intel) ou EXPO (AMD) na BIOS. Se o PC ficar instável depois, volte ao padrão.",
                });
        }

        // Canais: com um pente só, ou com os dois no mesmo canal, a memória transfere metade do que poderia.
        var sticks = mods.Where(m => m.SmbiosType is 24 or 26 or 34).ToList();
        if (sticks.Count == 1)
            f.Add(new Finding
            {
                Level = Severity.Atencao, Area = "Memória", Title = "Memória em canal único (um pente só)",
                Detail = "Com dois pentes iguais a memória trabalha em dois canais e transfere quase o dobro. Em jogos e no vídeo integrado a diferença aparece bastante.",
                Advice = desktop
                    ? "Coloque um segundo pente igual (mesma capacidade e velocidade). Use os slots que o manual da placa-mãe indica para dois pentes, geralmente A2 e B2."
                    : "Se o notebook tiver um slot livre, um segundo pente igual (mesma capacidade e velocidade) ativa os dois canais.",
            });
        else if (sticks.Count >= 2)
        {
            var channels = sticks.Select(m => Channel(m.Slot) ?? Channel(m.Bank)).ToList();
            if (channels.All(c => c != null) && channels.Distinct().Count() == 1)
                f.Add(new Finding
                {
                    Level = Severity.Atencao, Area = "Memória", Title = $"Os {sticks.Count} pentes estão no mesmo canal ({channels[0]})",
                    Detail = "Assim a memória trabalha em um canal só e transfere metade do que poderia.",
                    Advice = "Desligue o PC da tomada e mude um dos pentes de slot. O manual da placa-mãe indica os slots para dois pentes, geralmente A2 e B2.",
                });
        }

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

    /// <summary>Monitor numa resolução menor que a do painel (imagem e texto borrados).</summary>
    public static bool BelowNative(Native.DisplayMode m) =>
        m.NativeWidth > 0 && m.NativeHeight > 0 && m.Width * m.Height < m.NativeWidth * m.NativeHeight;

    static Task Monitors(List<Finding> f)
    {
        var displays = Native.Displays();
        foreach (var m in displays.Where(BelowNative))
            f.Add(new Finding
            {
                Level = Severity.Atencao, Area = "Monitor",
                Title = $"{m.Monitor} está em {m.Width}×{m.Height}, mas a resolução dele é {m.NativeWidth}×{m.NativeHeight}",
                Detail = "Fora da resolução do próprio monitor, a imagem fica borrada e o texto, embaçado.",
                Advice = "Em Configurações > Vídeo > Resolução da tela, escolha a marcada como \"(Recomendado)\". Se baixou de propósito para ganhar FPS, prefira baixar a resolução dentro do jogo: o resto do Windows continua nítido.",
                ActionTarget = "ms-settings:display", ActionLabel = "Abrir configurações de vídeo",
            });
        foreach (var m in displays.Where(m => m.MaxHz > m.Hz + 5))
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

    /// <summary>
    /// Velocidade de fábrica lida do código do pente (ex.: CMK16GX4M2B3200C16, F4-3600C16D, KF432C16BB, BLS8G4D32AESBK).
    /// 0 quando o código não diz.
    /// </summary>
    public static int RatedFromPart(string part)
    {
        part = part.Trim().ToUpperInvariant();
        if (part.Length == 0) return 0;
        int[] valid = [1600, 1866, 2133, 2400, 2666, 2933, 3000, 3200, 3333, 3466, 3600, 3733, 3866, 4000, 4133, 4266, 4400, 4600, 4800,
                       5200, 5600, 6000, 6200, 6400, 6600, 6800, 7000, 7200, 7600, 8000, 8200, 8400];
        var m = System.Text.RegularExpressions.Regex.Match(part, @"(?<!\d)(\d{4})(?:C|CL|HC|J)\d");
        if (m.Success && valid.Contains(int.Parse(m.Groups[1].Value))) return int.Parse(m.Groups[1].Value);
        // Kingston Fury e HyperX: KF432C… = DDR4-3200, KF560C… = DDR5-6000
        m = System.Text.RegularExpressions.Regex.Match(part, @"^(?:KF|HX)[345](\d{2})C");
        if (m.Success) return FromCode(int.Parse(m.Groups[1].Value));
        // Crucial Ballistix: BL8G32C16…, BLS8G4D32…
        m = System.Text.RegularExpressions.Regex.Match(part, @"^BL[A-Z]?\d+G(?:[45]D)?(\d{2})[A-Z]");
        if (m.Success) return FromCode(int.Parse(m.Groups[1].Value));
        return 0;

        // código de dois dígitos: 26 = 2666, 32 = 3200, 60 = 6000
        int FromCode(int code) => valid.FirstOrDefault(v => v / 100 == code);
    }

    /// <summary>Letra do canal a partir do nome do slot ("ChannelA-DIMM0", "P0 CHANNEL B", "DIMM_A2", "B1"); null se não der para saber.</summary>
    public static string? Channel(string text)
    {
        text = text.Trim().ToUpperInvariant();
        var m = System.Text.RegularExpressions.Regex.Match(text, @"CHANNEL\s*-?\s*([A-H])\b|CHANNEL([A-H])");
        if (m.Success) return m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
        m = System.Text.RegularExpressions.Regex.Match(text, @"(?:^|DIMM[_\s-]?)([A-H])[0-3]$");
        return m.Success ? m.Groups[1].Value : null;
    }

    public static bool IsDedicatedGpu(string name) =>
        System.Text.RegularExpressions.Regex.IsMatch(name,
            @"NVIDIA|GeForce|Quadro|Radeon\s*(RX|Pro|VII|R9|R7|HD\s*\d{4})|Arc\s*\(TM\)\s*[AB]\d|Arc\s*[AB]\d",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    public static bool IsIntegratedGpu(string name) =>
        !IsDedicatedGpu(name) && System.Text.RegularExpressions.Regex.IsMatch(name,
            @"Intel.*(UHD|HD Graphics|Iris|\(R\) Graphics|Arc\(TM\) Graphics)|Radeon\s*(\(TM\)\s*)?(Vega\s*\d*\s*)?Graphics|Radeon\s*\d{3}M",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// <summary>
    /// Placa usando menos linhas do PCI Express do que aceita. Placas com um comutador PCIe interno
    /// (AMD Radeon recentes, Intel Arc) informam só a ligação interna, então ficam de fora para não errar.
    /// </summary>
    public static bool LinkProblem(Native.PciLink l) => l.Width < l.MaxWidth && !l.BehindOwnSwitch;

    static Task GpuLink(List<Finding> f)
    {
        foreach (var g in Sys.Wmi("SELECT Name,PNPDeviceID FROM Win32_VideoController"))
        {
            string name = g.S("Name"), id = g.S("PNPDeviceID");
            if (!IsDedicatedGpu(name) || !id.StartsWith(@"PCI\", StringComparison.OrdinalIgnoreCase)) continue;
            if (Native.PciLinkOf(id) is not { } link || !LinkProblem(link)) continue;
            bool bad = link.Width <= 4;
            f.Add(new Finding
            {
                Level = bad ? Severity.Atencao : Severity.Dica, Area = "Placa de vídeo",
                Title = $"{name} usando {link.Width} de {link.MaxWidth} linhas do PCI Express",
                Detail = bad
                    ? "Com 4 linhas ou menos a placa recebe dados bem mais devagar, e a perda nos jogos pode passar de 10%."
                    : "Com menos linhas a placa recebe dados mais devagar. Com 8 linhas a perda costuma ser pequena, de poucos por cento.",
                Advice = "Confira se a placa está no primeiro slot grande, o mais perto do processador, e bem encaixada. Algumas placas-mãe dividem as linhas quando há um SSD M.2 ou outra placa em certos slots: o manual mostra quais.",
            });
        }
        return Task.CompletedTask;
    }

    /// <summary>Inicialização lenta, com o que mais atrasou. O registro só pode ser lido como administrador.</summary>
    static Task BootTime(List<Finding> f) => Task.Run(() =>
    {
        var r = Boot.Read(30);
        if (r.AverageDesktop is not double avg || avg <= 60) return;
        var top = r.Delays.FirstOrDefault();
        f.Add(new Finding
        {
            Level = Severity.Atencao, Area = "Inicialização",
            Title = $"O PC leva em média {Fmt.Seconds(avg)} para chegar à área de trabalho",
            Detail = top != null
                ? $"Num PC com SSD o normal é menos de 30 s. O que mais atrasou nos últimos 30 dias: {top.Name} ({Loc.T(top.Kind).ToLowerInvariant()}), {Fmt.Seconds(top.DelaySec)} no total."
                : "Num PC com SSD o normal é menos de 30 s.",
            Advice = "Na página Inicialização estão o tempo de cada inicialização e o que atrasou. Desative o que não precisa abrir junto com o Windows.",
            ActionTarget = "page:startup", ActionLabel = "Abrir Inicialização",
        });
    });

    /// <summary>Temperatura em repouso subindo com os meses: poeira, pasta térmica seca ou ventoinha fraca.</summary>
    static Task IdleTrend(List<Finding> f) => Task.Run(() =>
    {
        foreach (var (part, before, now, since) in Trend.Rises(Trend.Update(), DateTime.Today))
            f.Add(new Finding
            {
                Level = Severity.Atencao, Area = "Temperatura",
                Title = $"{Loc.T(part)} esquenta {now - before:0} °C a mais parado do que em {since.ToString("MMMM", Loc.Culture)}",
                Detail = $"Em repouso estava perto de {before:0} °C e agora fica perto de {now:0} °C. Quando isso acontece aos poucos, a causa costuma ser poeira, pasta térmica seca ou ventoinha fraca. O calor do ambiente também pesa: no verão é normal subir alguns graus.",
                Advice = "Limpe a poeira do gabinete, das ventoinhas e dos dissipadores com o PC desligado. Se não melhorar, troque a pasta térmica ou veja se alguma ventoinha parou na página Ventoinhas.",
                ActionTarget = "page:history", ActionLabel = "Abrir Histórico",
            });
    });

    /// <summary>Placa de vídeo travando sem tela azul (LiveKernelEvent) várias vezes no último mês.</summary>
    static Task VideoCrashes(List<Finding> f) => Task.Run(() =>
    {
        var v = LiveKernel.Read(30).Where(e => e.Kind == "Vídeo").ToList();
        if (v.Count < 3) return;
        var codes = v.SelectMany(e => e.Code.Replace("LiveKernelEvent ", "").Split(", ")).Distinct().OrderBy(c => c);
        f.Add(new Finding
        {
            Level = Severity.Atencao, Area = "Placa de vídeo",
            Title = $"A placa de vídeo travou {v.Count} vezes nos últimos 30 dias",
            Detail = $"O Windows reiniciou a imagem sem dar tela azul (LiveKernelEvent {string.Join(", ", codes)}). Na página Falhas estão a data e o significado de cada código.",
            Advice = "Reinstale ou atualize o driver de vídeo, tire overclock ou undervolt da placa e confira a temperatura e a fonte. Se acontecer só num jogo, a causa pode ser o jogo.",
            ActionTarget = "page:crashes", ActionLabel = "Abrir Falhas",
        });
    });

    /// <summary>Avisa antes: pelo ritmo das últimas semanas, quando o disco do sistema vai encher.</summary>
    static Task DiskFill(List<Finding> f) => Task.Run(() =>
    {
        var d = new System.IO.DriveInfo(System.IO.Path.GetPathRoot(Environment.SystemDirectory)!);
        if (d.TotalSize <= 0) return;
        float freeNow = (float)(100.0 * d.AvailableFreeSpace / d.TotalSize);
        if (Trend.DiskForecast(Trend.Update(), freeNow, DateTime.Today) is not { } fc || fc.DaysLeft > 30) return;
        string letter = d.Name.TrimEnd('\\');
        f.Add(new Finding
        {
            Level = fc.DaysLeft <= 14 ? Severity.Atencao : Severity.Dica, Area = "Disco",
            Title = $"No ritmo atual, o {letter} enche em cerca de {Math.Max(1, fc.DaysLeft)} dias",
            Detail = $"Nas últimas semanas o espaço livre caiu de {fc.From:0}% para {freeNow:0}%, cerca de {Fmt.Bytes(fc.PctPerDay / 100 * d.TotalSize)} por dia. Com o disco do sistema cheio, o Windows fica lento e as atualizações falham.",
            Advice = "Veja na página Espaço em disco o que está crescendo, como downloads, jogos e gravações. A Limpeza rápida e Arquivos grandes e esquecidos ajudam a liberar espaço.",
            ActionTarget = "page:disk", ActionLabel = "Abrir Espaço em disco",
        });
    });

    /// <summary>Monitor ligado na saída da placa-mãe num PC de mesa que tem placa de vídeo dedicada.</summary>
    static Task VideoOutput(List<Finding> f)
    {
        if (HardwareInfo.HasBattery()) return Task.CompletedTask; // em notebook a tela interna passa pelo vídeo integrado de propósito
        var gpus = Sys.Wmi("SELECT Name FROM Win32_VideoController").Select(g => g.S("Name")).ToList();
        string? dedicated = gpus.FirstOrDefault(IsDedicatedGpu);
        if (dedicated == null) return Task.CompletedTask;
        foreach (var m in Native.Displays().Where(d => IsIntegratedGpu(d.Adapter)))
            f.Add(new Finding
            {
                Level = Severity.Atencao, Area = "Monitor",
                Title = $"{m.Monitor} está ligado na placa-mãe, não na placa de vídeo",
                Detail = $"A imagem sai pelo vídeo integrado ({m.Adapter}), mais fraco que a {dedicated}. Jogos podem rodar bem pior ou com atraso.",
                Advice = "Desligue o PC e passe o cabo do monitor para uma saída da placa de vídeo: as entradas na horizontal, mais abaixo na traseira do gabinete.",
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
