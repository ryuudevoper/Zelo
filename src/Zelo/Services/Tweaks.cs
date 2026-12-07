using System.Text.RegularExpressions;
using Microsoft.Win32;
using Zelo.Core;

namespace Zelo.Services;

/// <summary>Um valor de registro. Default = valor do Windows de fábrica (null = o valor não existe).</summary>
public record RegVal(RegistryHive Hive, string Key, string Name, object Value, object? Default,
    RegistryValueKind Kind = RegistryValueKind.DWord)
{
    public string Id => $"{Hive}\\{Key}\\{Name}";
}

public class Tweak : Bindable
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Category { get; init; }
    public required string What { get; init; }
    public required string Why { get; init; }
    public string Downside { get; init; } = "";
    public Risk Risk { get; init; }
    public string RiskText => Levels.Text(Risk);
    public bool NeedsRestart { get; init; }
    public string RestartText => NeedsRestart ? "Vale depois de reiniciar." : "";
    public bool HasNote => Downside.Length > 0 || NeedsRestart;

    public List<RegVal> Values { get; init; } = [];
    public Func<bool>? CheckApplied { get; init; }
    public Func<Dictionary<string, string?>, Task>? ApplyCustom { get; init; }
    public Func<Dictionary<string, string?>?, Task>? RevertCustom { get; init; }
    public Func<Task>? After { get; init; }

    bool _applied;
    public bool Applied
    {
        get => _applied;
        set { Set(ref _applied, value); Raise(nameof(StateText)); Raise(nameof(CanApply)); Raise(nameof(CanRevert)); }
    }
    public string StateText => Applied ? "Aplicado" : "Não aplicado";
    public bool CanApply => !Applied;
    public bool CanRevert => Applied;
}

/// <summary>
/// Ajustes do Windows. Antes de mudar, o valor original é guardado em tweaks-backup.json;
/// "Desfazer" devolve exatamente o que estava lá. Nada aqui desliga antivírus, firewall, UAC ou Windows Update.
/// </summary>
public static class Tweaks
{
    const string BackupFile = "tweaks-backup.json";
    static Dictionary<string, Dictionary<string, string?>> _backup = Store.Load<Dictionary<string, Dictionary<string, string?>>>(BackupFile);

    const RegistryHive CU = RegistryHive.CurrentUser, LM = RegistryHive.LocalMachine;
    const string HighPerf = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";
    const string Balanced = "381b4222-f694-41f0-9685-ff5bb260df2e";

    public static List<Tweak> All()
    {
        bool laptop = HardwareInfo.HasBattery();
        var list = new List<Tweak>
        {
            // ---------- Seguros ----------
            new()
            {
                Id = "game-mode", Name = "Modo de Jogo ligado", Category = "Jogos", Risk = Risk.Seguro,
                What = "Liga o Modo de Jogo do Windows.",
                Why = "Durante o jogo, o Windows segura atualizações e tarefas de fundo e dá prioridade ao jogo.",
                Values = [new(CU, @"Software\Microsoft\GameBar", "AutoGameModeEnabled", 1, null)],
            },
            new()
            {
                Id = "game-dvr", Name = "Desligar gravação de fundo do Xbox Game Bar", Category = "Jogos", Risk = Risk.Seguro,
                What = "Desliga a gravação contínua dos últimos minutos de jogo.",
                Why = "Essa gravação usa a placa de vídeo o tempo todo e pode custar FPS.",
                Downside = "O atalho Win+Alt+G para salvar o último trecho deixa de funcionar.",
                Values =
                [
                    new(CU, @"System\GameConfigStore", "GameDVR_Enabled", 0, 1),
                    new(CU, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", 0, null),
                ],
            },
            new()
            {
                Id = "mouse-accel", Name = "Desligar aceleração do mouse", Category = "Jogos", Risk = Risk.Seguro,
                What = "Desliga \"Aumentar a precisão do ponteiro\".",
                Why = "Sem aceleração, o mesmo movimento da mão sempre leva o cursor à mesma distância. Ajuda na mira.",
                Downside = "No começo o cursor pode parecer mais lento; ajuste a sensibilidade.",
                Values =
                [
                    new(CU, @"Control Panel\Mouse", "MouseSpeed", "0", "1", RegistryValueKind.String),
                    new(CU, @"Control Panel\Mouse", "MouseThreshold1", "0", "6", RegistryValueKind.String),
                    new(CU, @"Control Panel\Mouse", "MouseThreshold2", "0", "10", RegistryValueKind.String),
                ],
                After = () => { ApplyMouseFromRegistry(); return Task.CompletedTask; },
            },
            new()
            {
                Id = "file-ext", Name = "Mostrar extensões dos arquivos", Category = "Segurança", Risk = Risk.Seguro,
                What = "O Explorador passa a mostrar .exe, .pdf, .jpg etc.",
                Why = "Ajuda a perceber golpes como \"foto.jpg.exe\".",
                Values = [new(CU, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "HideFileExt", 0, 1)],
            },
            new()
            {
                Id = "ads", Name = "Desligar sugestões e anúncios do Windows", Category = "Privacidade", Risk = Risk.Seguro,
                What = "Desliga apps sugeridos no Iniciar, dicas e instalação silenciosa de apps promocionais.",
                Why = "Menos coisa instalada sem você pedir e menos notificação.",
                Values =
                [
                    new(CU, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SilentInstalledAppsEnabled", 0, null),
                    new(CU, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SystemPaneSuggestionsEnabled", 0, null),
                    new(CU, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-338388Enabled", 0, null),
                    new(CU, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-338389Enabled", 0, null),
                    new(CU, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-353694Enabled", 0, null),
                    new(CU, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-353696Enabled", 0, null),
                ],
            },
            new()
            {
                Id = "ad-id", Name = "Desligar ID de publicidade", Category = "Privacidade", Risk = Risk.Seguro,
                What = "Desliga o identificador que apps usam para anúncios personalizados.",
                Why = "Menos rastreamento entre aplicativos.",
                Values = [new(CU, @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled", 0, 1)],
            },
            new()
            {
                Id = "telemetry", Name = "Telemetria no mínimo", Category = "Privacidade", Risk = Risk.Seguro,
                What = "Pede ao Windows para enviar só os dados de diagnóstico obrigatórios e desliga pedidos de feedback.",
                Why = "Menos dados enviados. No Home e no Pro o mínimo é o nível \"Obrigatório\"; desligar de vez só existe no Enterprise.",
                Values =
                [
                    new(LM, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry", 0, null),
                    new(LM, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "DoNotShowFeedbackNotifications", 1, null),
                ],
            },
            new()
            {
                Id = "web-search", Name = "Tirar busca na web do menu Iniciar", Category = "Interface", Risk = Risk.Seguro,
                What = "A pesquisa do Iniciar passa a procurar só no PC.",
                Why = "Resultados mais rápidos e sem mandar o que você digita para o Bing.",
                NeedsRestart = true,
                Values = [new(CU, @"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", 1, null)],
            },
            new()
            {
                Id = "copilot", Name = "Desligar Copilot e Recall", Category = "Privacidade", Risk = Risk.Seguro,
                What = "Políticas oficiais que desligam o Copilot do Windows e a gravação de tela do Recall.",
                Why = "O Recall tira fotos da tela para busca; muita gente prefere desligar. O app Copilot separado pode ser desinstalado na página Programas.",
                NeedsRestart = true,
                Values =
                [
                    new(CU, @"Software\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", 1, null),
                    new(CU, @"Software\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis", 1, null),
                    new(LM, @"SOFTWARE\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis", 1, null),
                ],
            },
            new()
            {
                Id = "end-task", Name = "\"Finalizar tarefa\" na barra de tarefas", Category = "Interface", Risk = Risk.Seguro,
                What = "Adiciona \"Finalizar tarefa\" ao clicar com o botão direito num app na barra de tarefas.",
                Why = "Fecha programa travado sem abrir o Gerenciador de Tarefas.",
                Values = [new(CU, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\TaskbarDeveloperSettings", "TaskbarEndTask", 1, null)],
            },
            new()
            {
                Id = "storage-sense", Name = "Sensor de Armazenamento ligado", Category = "Manutenção", Risk = Risk.Seguro,
                What = "Liga a limpeza automática de temporários do próprio Windows.",
                Why = "Mantém o disco limpo sozinho, sem precisar de programa rodando.",
                Values = [new(CU, @"Software\Microsoft\Windows\CurrentVersion\StorageSense\Parameters\StoragePolicy", "01", 1, 0)],
            },
            new()
            {
                Id = "do-p2p", Name = "Não compartilhar atualizações com a internet", Category = "Rede", Risk = Risk.Seguro,
                What = "A Otimização de Entrega passa a baixar só da Microsoft, sem enviar pedaços para outros PCs.",
                Why = "Economiza upload, bom em internet limitada.",
                Values = [new(LM, @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode", 0, null)],
            },

            // ---------- Moderados ----------
            new()
            {
                Id = "power-plan", Name = "Plano de energia Alto desempenho", Category = "Desempenho",
                Risk = laptop ? Risk.Moderado : Risk.Seguro,
                What = "Troca o plano de energia para Alto desempenho.",
                Why = "O processador sobe de frequência mais rápido e não entra tanto em economia. Ajuda em jogos e tarefas curtas.",
                Downside = laptop ? "Num notebook a bateria dura menos e ele esquenta mais." : "Consome um pouco mais de energia parado.",
                CheckApplied = () => ActivePlan() is string g && (g == HighPerf || g == BackupValue("power-plan", "applied")),
                ApplyCustom = async b =>
                {
                    b["original"] = ActivePlan() ?? Balanced;
                    var (code, _) = await Sys.Run("powercfg.exe", "/setactive " + HighPerf, 30_000);
                    string applied = HighPerf;
                    if (code != 0)
                    {
                        // Em PCs com "Modern Standby" o plano fica escondido: cria uma cópia dele.
                        var (_, outp) = await Sys.Run("powercfg.exe", "-duplicatescheme " + HighPerf, 30_000);
                        applied = Guid(outp) ?? throw new InvalidOperationException("O Windows não liberou o plano Alto desempenho neste PC.");
                        await Sys.Run("powercfg.exe", "/setactive " + applied, 30_000);
                    }
                    b["applied"] = applied;
                },
                RevertCustom = async b => await Sys.Run("powercfg.exe", "/setactive " + (b?.GetValueOrDefault("original") ?? Balanced), 30_000),
            },
            new()
            {
                Id = "hags", Name = "Agendamento de GPU acelerado por hardware", Category = "Jogos", Risk = Risk.Moderado,
                What = "A placa de vídeo passa a organizar a própria memória.",
                Why = "Pode reduzir um pouco a latência e é exigido pela Geração de Quadros da NVIDIA (DLSS 3+).",
                Downside = "Em alguns jogos antigos, VR ou gravação, pode causar engasgos. Se notar, desfaça.",
                NeedsRestart = true,
                Values = [new(LM, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", 2, null)],
            },
            new()
            {
                Id = "fast-startup", Name = "Desligar Inicialização Rápida", Category = "Estabilidade", Risk = Risk.Moderado,
                What = "\"Desligar\" passa a desligar de verdade, sem hibernar o sistema.",
                Why = "Resolve problemas de driver que só somem reiniciando, e é obrigatório para dual boot com Linux.",
                Downside = "O PC pode demorar alguns segundos a mais para ligar.",
                Values = [new(LM, @"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled", 0, 1)],
            },
            new()
            {
                Id = "hibernate", Name = "Desligar hibernação", Category = "Espaço", Risk = Risk.Moderado,
                What = "Desliga a hibernação e apaga o arquivo hiberfil.sys.",
                Why = $"Libera {Fmt.Bytes(HiberSize())} no disco C:.",
                Downside = "Também desliga a Inicialização Rápida. Em notebook, ele não hiberna mais com a bateria acabando.",
                CheckApplied = () => Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Power", "HibernateEnabled", 1) is 0,
                ApplyCustom = async _ => await Sys.Run("powercfg.exe", "/h off", 30_000),
                RevertCustom = async _ => await Sys.Run("powercfg.exe", "/h on", 30_000),
            },
            new()
            {
                Id = "bg-apps", Name = "Impedir apps da Loja em segundo plano", Category = "Desempenho", Risk = Risk.Moderado,
                What = "Apps da Microsoft Store não rodam mais quando estão fechados.",
                Why = "Menos processos parados gastando memória e bateria.",
                Downside = "Alguns apps (WhatsApp da Loja, Telefone, Teams novo) deixam de mostrar notificações com a janela fechada.",
                Values = [new(LM, @"SOFTWARE\Policies\Microsoft\Windows\AppPrivacy", "LetAppsRunInBackground", 2, null)],
            },
            new()
            {
                Id = "no-wu-drivers", Name = "Não instalar drivers pelo Windows Update", Category = "Estabilidade", Risk = Risk.Moderado,
                What = "O Windows Update para de trocar drivers sozinho.",
                Why = "Evita que o Windows substitua o driver de vídeo que você instalou do site da NVIDIA/AMD por um mais velho.",
                Downside = "Drivers de outros dispositivos também não vêm mais automaticamente. Use a página Drivers para procurar.",
                Values = [new(LM, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", "ExcludeWUDriversInQualityUpdate", 1, null)],
            },
            new()
            {
                Id = "sysmain", Name = "Desligar SysMain (Superfetch)", Category = "Desempenho", Risk = Risk.Moderado,
                What = "Desliga o serviço que pré-carrega programas na memória.",
                Why = "Em PCs com SSD o ganho do SysMain é pequeno, e às vezes ele causa uso alto de disco.",
                Downside = "Em PCs com HD, programas podem abrir mais devagar. Não recomendado se o Windows está num HD.",
                Values = [new(LM, @"SYSTEM\CurrentControlSet\Services\SysMain", "Start", 4, 2)],
                After = async () => await Sys.Run("sc.exe", "stop SysMain", 30_000),
            },
            new()
            {
                Id = "search-index", Name = "Desligar indexação da Pesquisa", Category = "Desempenho", Risk = Risk.Moderado,
                What = "Desliga o serviço que mantém o índice de arquivos para a busca.",
                Why = "Menos uso de disco e CPU em segundo plano, útil em PCs fracos.",
                Downside = "A busca do Iniciar e do Outlook fica bem mais lenta para achar arquivos e e-mails.",
                Values = [new(LM, @"SYSTEM\CurrentControlSet\Services\WSearch", "Start", 4, 2)],
                After = async () => await Sys.Run("sc.exe", "stop WSearch", 30_000),
            },

            // ---------- Arriscados ----------
            new()
            {
                Id = "vbs-off", Name = "Desligar Integridade de Memória (VBS/HVCI)", Category = "Desempenho", Risk = Risk.Arriscado,
                What = "Desliga a virtualização que protege o núcleo do Windows contra drivers maliciosos.",
                Why = "Em jogos, testes independentes mostram ganho de até 5–10% em alguns processadores.",
                Downside = "Reduz uma proteção importante contra malware de nível de driver. Alguns anticheats e políticas de empresa exigem isso ligado.",
                NeedsRestart = true,
                Values =
                [
                    new(LM, @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled", 0, null),
                    new(LM, @"SYSTEM\CurrentControlSet\Control\DeviceGuard", "EnableVirtualizationBasedSecurity", 0, null),
                ],
            },
            new()
            {
                Id = "spectre-off", Name = "Desligar proteções contra Spectre/Meltdown", Category = "Desempenho", Risk = Risk.Arriscado,
                What = "Desliga as correções de segurança do processador para essas falhas.",
                Why = "Em processadores antigos (Intel até a 8ª geração) o ganho pode ser perceptível em disco e rede.",
                Downside = "Um site ou programa malicioso pode ler dados de outros programas na memória. Em CPUs novas o ganho é quase zero.",
                NeedsRestart = true,
                Values =
                [
                    new(LM, @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management", "FeatureSettingsOverride", 3, null),
                    new(LM, @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management", "FeatureSettingsOverrideMask", 3, null),
                ],
            },
        };
        foreach (var t in list) t.Applied = IsApplied(t);
        return list;
    }

    static string? BackupValue(string id, string key) =>
        _backup.TryGetValue(id, out var b) ? b.GetValueOrDefault(key) : null;

    public static bool HasBackup(string id) => _backup.ContainsKey(id);

    static bool IsApplied(Tweak t)
    {
        try
        {
            if (t.CheckApplied != null) return t.CheckApplied();
            return t.Values.Count > 0 && t.Values.All(v => Same(Read(v), v.Value));
        }
        catch { return false; }
    }

    static bool Same(object? a, object b) => a != null && Convert.ToString(a) == Convert.ToString(b);

    static object? Read(RegVal v)
    {
        using var root = RegistryKey.OpenBaseKey(v.Hive, RegistryView.Registry64);
        using var k = root.OpenSubKey(v.Key);
        return k?.GetValue(v.Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
    }

    static void Write(RegVal v, object? value, RegistryValueKind kind)
    {
        using var root = RegistryKey.OpenBaseKey(v.Hive, RegistryView.Registry64);
        if (value == null)
        {
            using var k = root.OpenSubKey(v.Key, true);
            k?.DeleteValue(v.Name, false);
        }
        else
        {
            using var k = root.CreateSubKey(v.Key, true);
            k.SetValue(v.Name, value, kind);
        }
    }

    // Formato guardado: "Tipo|valor". null = o valor não existia.
    static string? Serialize(RegVal v)
    {
        using var root = RegistryKey.OpenBaseKey(v.Hive, RegistryView.Registry64);
        using var k = root.OpenSubKey(v.Key);
        var val = k?.GetValue(v.Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        if (val == null) return null;
        var kind = k!.GetValueKind(v.Name);
        string text = val switch
        {
            byte[] b => Convert.ToBase64String(b),
            string[] m => string.Join("\u0001", m),
            _ => Convert.ToString(val, System.Globalization.CultureInfo.InvariantCulture) ?? "",
        };
        return $"{kind}|{text}";
    }

    static (object Value, RegistryValueKind Kind) Deserialize(string s)
    {
        int i = s.IndexOf('|');
        var kind = Enum.Parse<RegistryValueKind>(s[..i]);
        var text = s[(i + 1)..];
        object value = kind switch
        {
            RegistryValueKind.DWord => unchecked((int)long.Parse(text)),
            RegistryValueKind.QWord => long.Parse(text),
            RegistryValueKind.Binary => Convert.FromBase64String(text),
            RegistryValueKind.MultiString => text.Split('\u0001'),
            _ => text,
        };
        return (value, kind);
    }

    public static async Task Apply(Tweak t)
    {
        var b = _backup.TryGetValue(t.Id, out var old) ? old : new Dictionary<string, string?>();
        if (t.ApplyCustom != null)
        {
            await t.ApplyCustom(b);
        }
        else
        {
            foreach (var v in t.Values)
            {
                if (!b.ContainsKey(v.Id)) b[v.Id] = Serialize(v); // guarda o original só na primeira vez
                Write(v, v.Value, v.Kind);
            }
        }
        _backup[t.Id] = b;
        Store.Save(BackupFile, _backup);
        if (t.After != null) await t.After();
        t.Applied = IsApplied(t);
        Log.Write($"Ajuste aplicado: {t.Name} ({t.Id})");
    }

    public static async Task Revert(Tweak t)
    {
        _backup.TryGetValue(t.Id, out var b);
        if (t.RevertCustom != null)
        {
            await t.RevertCustom(b);
        }
        else
        {
            foreach (var v in t.Values)
            {
                if (b != null && b.TryGetValue(v.Id, out var original))
                {
                    if (original == null) Write(v, null, v.Kind);
                    else { var (val, kind) = Deserialize(original); Write(v, val, kind); }
                }
                else
                {
                    Write(v, v.Default, v.Kind); // aplicado fora do Zelo: volta ao padrão do Windows
                }
            }
        }
        _backup.Remove(t.Id);
        Store.Save(BackupFile, _backup);
        if (t.Id is "sysmain" or "search-index")
            await Sys.Run("sc.exe", "start " + (t.Id == "sysmain" ? "SysMain" : "WSearch"), 30_000);
        if (t.Id == "mouse-accel") ApplyMouseFromRegistry();
        t.Applied = IsApplied(t);
        Log.Write($"Ajuste desfeito: {t.Name} ({t.Id})");
    }

    static void ApplyMouseFromRegistry()
    {
        using var k = Registry.CurrentUser.OpenSubKey(@"Control Panel\Mouse");
        int Get(string n, int d) => int.TryParse(k?.GetValue(n) as string, out var x) ? x : d;
        Native.ApplyMouse(Get("MouseThreshold1", 6), Get("MouseThreshold2", 10), Get("MouseSpeed", 1));
    }

    static string? ActivePlan()
    {
        // Síncrono de propósito: é chamado ao montar a lista e ao conferir o estado.
        var psi = new System.Diagnostics.ProcessStartInfo("powercfg.exe", "/getactivescheme")
        { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
        using var p = System.Diagnostics.Process.Start(psi);
        if (p == null) return null;
        var output = p.StandardOutput.ReadToEnd();
        p.WaitForExit(15_000);
        return Guid(output);
    }

    static string? Guid(string text) =>
        Regex.Match(text, "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}") is { Success: true } m
            ? m.Value.ToLowerInvariant() : null;

    static long HiberSize()
    {
        try { var f = new FileInfo(Path.Combine(Path.GetPathRoot(Environment.SystemDirectory)!, "hiberfil.sys")); return f.Exists ? f.Length : 0; }
        catch { return 0; }
    }
}
