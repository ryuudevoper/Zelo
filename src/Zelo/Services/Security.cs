using Microsoft.Win32;
using Zelo.Core;

namespace Zelo.Services;

/// <summary>Programa que usou câmera, microfone ou localização.</summary>
public class SensorUse
{
    public required string App { get; init; }
    public required string Resource { get; init; }
    public DateTime LastUsed { get; init; }
    public bool InUse { get; init; }
    public string LastText => InUse ? "Em uso agora" : LastUsed == DateTime.MinValue ? "—" : $"{LastUsed:dd/MM/yyyy HH:mm} ({Fmt.Ago(LastUsed)})";
}

/// <summary>
/// Painel de segurança: lê o estado das proteções do Windows e explica o que está desligado.
/// Não liga nem desliga nada sozinho: cada item leva à tela do Windows onde a pessoa decide.
/// </summary>
public static class Security
{
    public static async Task<List<Finding>> RunAsync()
    {
        var f = new List<Finding>();
        await Task.Run(() =>
        {
            Try(f, Defender);
            Try(f, Firewall);
            Try(f, SecureBoot);
            Try(f, Tpm);
            Try(f, BitLocker);
            Try(f, Uac);
            Try(f, CoreIsolation);
            Try(f, SmartScreen);
            Try(f, RemoteDesktop);
            Try(f, Smb1);
        });
        await Admins(f);
        return f.OrderByDescending(x => x.Level).ToList();
    }

    static void Try(List<Finding> f, Action<List<Finding>> check)
    {
        try { check(f); }
        catch (Exception e) { Log.Write($"Segurança/{check.Method.Name}: {e.Message}"); }
    }

    static object? Reg(string key, string name) => Registry.GetValue(key, name, null);

    static void Defender(List<Finding> f)
    {
        var mp = Sys.Wmi("SELECT RealTimeProtectionEnabled,AntivirusSignatureAge,IsTamperProtected,AMRunningMode FROM MSFT_MpComputerStatus", @"root\Microsoft\Windows\Defender").FirstOrDefault();
        if (mp == null) return; // outro antivírus assumiu; a página Saúde já mostra qual
        if (mp.S("AMRunningMode") is "Passive Mode" or "Passive" or "EDR Block Mode") return;
        bool rt = mp.S("RealTimeProtectionEnabled") == "True";
        long age = mp.L("AntivirusSignatureAge");
        f.Add(new Finding
        {
            Level = !rt ? Severity.Critico : age > 7 ? Severity.Atencao : Severity.Ok, Area = "Antivírus",
            Title = !rt ? "Proteção em tempo real do Defender desligada" : age > 7 ? $"Definições do Defender com {age} dias" : "Microsoft Defender ligado e atualizado",
            Detail = !rt ? "Arquivos baixados e programas não estão sendo verificados quando abrem." : "",
            Advice = !rt ? "Ligue em Segurança do Windows > Proteção contra vírus e ameaças." : age > 7 ? "Rode o Windows Update ou atualize as definições em Segurança do Windows." : "",
            ActionTarget = rt && age <= 7 ? null : "windowsdefender://threat", ActionLabel = "Abrir Segurança do Windows",
        });
        if (mp.S("IsTamperProtected") == "False")
            f.Add(new Finding
            {
                Level = Severity.Atencao, Area = "Antivírus", Title = "Proteção contra adulteração desligada",
                Detail = "Sem ela, um programa malicioso consegue desligar o Defender sozinho.",
                Advice = "Ligue em Segurança do Windows > Proteção contra vírus e ameaças > Gerenciar configurações.",
                ActionTarget = "windowsdefender://threatsettings", ActionLabel = "Abrir configurações",
            });
    }

    static void Firewall(List<Finding> f)
    {
        var off = Sys.Wmi("SELECT Name,Enabled FROM MSFT_NetFirewallProfile", @"root\StandardCimv2")
            .Where(p => p.L("Enabled") == 0).Select(p => p.S("Name") switch { "Domain" => "domínio", "Private" => "privada", "Public" => "pública", var n => n }).ToList();
        f.Add(new Finding
        {
            Level = off.Count > 0 ? Severity.Critico : Severity.Ok, Area = "Firewall",
            Title = off.Count > 0 ? $"Firewall desligado na rede {string.Join(", ", off)}" : "Firewall ligado em todas as redes",
            Detail = off.Count > 0 ? "Outros aparelhos da rede conseguem tentar conexões diretas com o PC." : "",
            Advice = off.Count > 0 ? "Se outro firewall não estiver cuidando disso, ligue o do Windows." : "",
            ActionTarget = off.Count > 0 ? "windowsdefender://network" : null, ActionLabel = "Abrir firewall",
        });
    }

    static void SecureBoot(List<Finding> f)
    {
        var v = Reg(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled");
        if (v == null)
        {
            f.Add(new Finding { Level = Severity.Dica, Area = "Inicialização", Title = "PC inicia no modo antigo (BIOS/Legacy), sem Inicialização Segura",
                Detail = "A Inicialização Segura impede que programas maliciosos carreguem antes do Windows. Exige modo UEFI.",
                Advice = "Converter para UEFI é um processo delicado (MBR2GPT). Só faça com cópia de segurança e se souber o que está fazendo." });
            return;
        }
        bool on = Convert.ToInt32(v) == 1;
        f.Add(new Finding
        {
            Level = on ? Severity.Ok : Severity.Atencao, Area = "Inicialização",
            Title = on ? "Inicialização Segura ligada" : "Inicialização Segura desligada",
            Detail = on ? "" : "Ela impede que programas maliciosos carreguem antes do Windows. Alguns jogos com anticheat (Valorant, Battlefield 6) exigem.",
            Advice = on ? "" : "Ligue na BIOS/UEFI, em Boot ou Security > Secure Boot. Procure o manual da sua placa-mãe.",
        });
    }

    static void Tpm(List<Finding> f)
    {
        if (!Sys.IsAdmin) return;
        var t = Sys.Wmi("SELECT IsEnabled_InitialValue,IsActivated_InitialValue,SpecVersion FROM Win32_Tpm", @"root\cimv2\Security\MicrosoftTpm").FirstOrDefault();
        if (t == null)
        {
            f.Add(new Finding { Level = Severity.Atencao, Area = "TPM", Title = "Chip de segurança TPM não encontrado ou desligado",
                Detail = "O TPM guarda chaves de criptografia e é exigido pelo Windows 11 e por alguns anticheats.",
                Advice = "Na BIOS, procure por TPM, fTPM (AMD) ou PTT (Intel) e ative." });
            return;
        }
        string ver = t.S("SpecVersion").Split(',').FirstOrDefault()?.Trim() ?? "";
        bool on = t.S("IsEnabled_InitialValue") == "True" && t.S("IsActivated_InitialValue") == "True";
        f.Add(new Finding
        {
            Level = on ? Severity.Ok : Severity.Atencao, Area = "TPM",
            Title = on ? $"TPM {ver} ativo" : "TPM presente, mas desativado",
            Advice = on ? "" : "Ative na BIOS (TPM, fTPM ou PTT).",
        });
    }

    static void BitLocker(List<Finding> f)
    {
        if (!Sys.IsAdmin) return;
        var sys = Path.GetPathRoot(Environment.SystemDirectory)!.TrimEnd('\\');
        var v = Sys.Wmi($"SELECT ProtectionStatus,DriveLetter FROM Win32_EncryptableVolume WHERE DriveLetter='{sys}'", @"root\cimv2\Security\MicrosoftVolumeEncryption").FirstOrDefault();
        if (v == null) return;
        bool on = v.L("ProtectionStatus") == 1;
        f.Add(new Finding
        {
            Level = on ? Severity.Ok : Severity.Dica, Area = "Criptografia",
            Title = on ? $"Disco {sys} criptografado (BitLocker)" : $"Disco {sys} sem criptografia",
            Detail = on ? "Guarde a chave de recuperação: sem ela, uma troca de placa-mãe ou atualização de BIOS pode deixar os arquivos inacessíveis." :
                          "Sem criptografia, quem pegar o disco (furto do notebook, por exemplo) lê os arquivos em outro PC.",
            Advice = on ? "Confira se a chave está salva na sua conta Microsoft (account.microsoft.com/devices/recoverykey)." :
                          "Em notebook vale a pena ligar. Antes, salve a chave de recuperação num lugar seguro.",
            ActionTarget = on ? "https://account.microsoft.com/devices/recoverykey" : "ms-settings:deviceencryption",
            ActionLabel = on ? "Ver chave de recuperação" : "Abrir criptografia",
        });
    }

    static void Uac(List<Finding> f)
    {
        const string k = @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System";
        bool lua = Convert.ToInt32(Reg(k, "EnableLUA") ?? 1) == 1;
        int prompt = Convert.ToInt32(Reg(k, "ConsentPromptBehaviorAdmin") ?? 5);
        bool silent = lua && prompt == 0;
        f.Add(new Finding
        {
            Level = !lua ? Severity.Critico : silent ? Severity.Atencao : Severity.Ok, Area = "Controle de Conta",
            Title = !lua ? "Controle de Conta de Usuário (UAC) desligado" : silent ? "UAC aprova tudo sem perguntar" : "Controle de Conta de Usuário ligado",
            Detail = !lua || silent ? "Qualquer programa ganha acesso de administrador sem você ver o aviso." : "",
            Advice = !lua || silent ? "Volte ao padrão em Painel de Controle > Contas de Usuário > Alterar configurações de Controle de Conta." : "",
            ActionTarget = !lua || silent ? "cmd:UserAccountControlSettings.exe" : null, ActionLabel = "Abrir ajuste do UAC",
        });
    }

    static void CoreIsolation(List<Finding> f)
    {
        var v = Reg(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled");
        bool on = v != null && Convert.ToInt32(v) == 1;
        f.Add(new Finding
        {
            Level = on ? Severity.Ok : Severity.Dica, Area = "Isolamento de núcleo",
            Title = on ? "Integridade de memória ligada" : "Integridade de memória desligada",
            Detail = on ? "" : "Ela impede que drivers maliciosos ou vulneráveis rodem no núcleo do Windows. O custo em jogos é pequeno nos processadores atuais.",
            Advice = on ? "" : "Ligue em Segurança do Windows > Segurança do dispositivo > Isolamento de núcleo. Se algum driver antigo for incompatível, o próprio Windows mostra qual.",
            ActionTarget = on ? null : "windowsdefender://coreisolation", ActionLabel = "Abrir isolamento de núcleo",
        });
    }

    static void SmartScreen(List<Finding> f)
    {
        var pol = Reg(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\System", "EnableSmartScreen");
        var exp = Reg(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer", "SmartScreenEnabled") as string;
        bool off = (pol != null && Convert.ToInt32(pol) == 0) || string.Equals(exp, "Off", StringComparison.OrdinalIgnoreCase);
        f.Add(new Finding
        {
            Level = off ? Severity.Atencao : Severity.Ok, Area = "SmartScreen",
            Title = off ? "SmartScreen desligado para programas" : "SmartScreen ligado",
            Detail = off ? "O Windows não avisa mais antes de abrir programas baixados desconhecidos." : "",
            Advice = off ? "Ligue em Segurança do Windows > Controle de aplicativos e do navegador." : "",
            ActionTarget = off ? "windowsdefender://appbrowser" : null, ActionLabel = "Abrir controle de aplicativos",
        });
    }

    static void RemoteDesktop(List<Finding> f)
    {
        var v = Reg(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Terminal Server", "fDenyTSConnections");
        if (v == null || Convert.ToInt32(v) == 1) return;
        f.Add(new Finding
        {
            Level = Severity.Dica, Area = "Acesso remoto", Title = "Área de Trabalho Remota ligada",
            Detail = "O PC aceita conexões remotas. É seguro na rede de casa com senha forte, mas é alvo comum se ficar exposto na internet.",
            Advice = "Se você não usa, desligue. Se usa, não abra a porta 3389 no roteador; prefira uma VPN.",
            ActionTarget = "ms-settings:remotedesktop", ActionLabel = "Abrir Área de Trabalho Remota",
        });
    }

    static void Smb1(List<Finding> f)
    {
        var v = Reg(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\mrxsmb10", "Start");
        if (v == null || Convert.ToInt32(v) == 4) return;
        f.Add(new Finding
        {
            Level = Severity.Atencao, Area = "Rede", Title = "Protocolo antigo SMB 1.0 instalado",
            Detail = "Foi por ele que o WannaCry se espalhou. Só aparelhos muito antigos (NAS ou impressoras de mais de 10 anos) ainda precisam dele.",
            Advice = "Remova em Recursos do Windows > Suporte para Compartilhamento de Arquivos SMB 1.0/CIFS.",
            ActionTarget = "cmd:optionalfeatures.exe", ActionLabel = "Abrir Recursos do Windows",
        });
    }

    static async Task Admins(List<Finding> f)
    {
        try
        {
            // S-1-5-32-544 é o grupo Administradores em qualquer idioma do Windows.
            var (code, o) = await Sys.Run("powershell.exe",
                "-NoProfile -Command \"Get-LocalGroupMember -SID S-1-5-32-544 | Where-Object PrincipalSource -ne 'ActiveDirectory' | ForEach-Object { $_.Name }; '---'; (Get-LocalUser | Where-Object { $_.SID -like '*-500' }).Enabled\"", 30_000);
            if (code != 0) return;
            var parts = o.Split("---");
            var admins = parts[0].Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
            bool builtin = parts.Length > 1 && parts[1].Trim().StartsWith("True", StringComparison.OrdinalIgnoreCase);
            f.Add(new Finding
            {
                Level = admins.Count > 2 ? Severity.Dica : Severity.Ok, Area = "Contas",
                Title = $"{admins.Count} conta(s) de administrador",
                Detail = string.Join(", ", admins.Select(a => a.Contains('\\') ? a[(a.IndexOf('\\') + 1)..] : a)),
                Advice = admins.Count > 2 ? "Cada conta de administrador a mais é uma porta a mais. Contas que só usam o PC podem ser comuns." : "",
                ActionTarget = admins.Count > 2 ? "ms-settings:otherusers" : null, ActionLabel = "Abrir contas",
            });
            if (builtin)
                f.Add(new Finding
                {
                    Level = Severity.Atencao, Area = "Contas", Title = "Conta \"Administrador\" interna ativada",
                    Detail = "Essa conta escondida não passa pelo aviso do UAC. Ela vem desativada de fábrica.",
                    Advice = "Desative com o comando \"net user Administrador /active:no\" num terminal de administrador.",
                });
        }
        catch (Exception e) { Log.Write("Segurança/contas: " + e.Message); }
    }

    // ---------- Privacidade: quem usou câmera, microfone e localização ----------

    public static List<SensorUse> SensorUses()
    {
        var list = new List<SensorUse>();
        foreach (var (cap, name) in new[] { ("webcam", "Câmera"), ("microphone", "Microfone"), ("location", "Localização") })
        {
            const string root = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\";
            using var key = Registry.CurrentUser.OpenSubKey(root + cap);
            if (key == null) continue;
            void Read(RegistryKey k, string app)
            {
                long start = Convert.ToInt64(k.GetValue("LastUsedTimeStart") ?? 0L);
                long stop = Convert.ToInt64(k.GetValue("LastUsedTimeStop") ?? 0L);
                if (start <= 0) return;
                list.Add(new SensorUse
                {
                    App = app, Resource = name, InUse = stop == 0 || stop < start,
                    LastUsed = DateTime.FromFileTime(stop > 0 ? stop : start),
                });
            }
            foreach (var sub in key.GetSubKeyNames().Where(n => n != "NonPackaged"))
                using (var k = key.OpenSubKey(sub)) if (k != null) Read(k, Friendly(sub));
            using var np = key.OpenSubKey("NonPackaged");
            if (np != null)
                foreach (var sub in np.GetSubKeyNames())
                    using (var k = np.OpenSubKey(sub)) if (k != null) Read(k, Path.GetFileName(sub.Replace('#', '\\')));
        }
        return list.OrderByDescending(u => u.InUse).ThenByDescending(u => u.LastUsed).ToList();
    }

    /// <summary>"Microsoft.WindowsCamera_8wekyb3d8bbwe" vira "WindowsCamera".</summary>
    static string Friendly(string package)
    {
        var n = package.Split('_')[0];
        int dot = n.LastIndexOf('.');
        return dot > 0 ? n[(dot + 1)..] : n;
    }
}
