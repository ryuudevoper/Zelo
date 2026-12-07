using System.Diagnostics;
using Microsoft.Win32;
using Zelo.Core;

namespace Zelo.Services;

public class StartupItem : Bindable
{
    public required string Name { get; init; }
    public required string Command { get; init; }
    public required string Source { get; init; }
    public string Target { get; init; } = "";
    public string Publisher { get; init; } = "";
    public bool Missing { get; init; }
    /// <summary>Identifica a entrada entre execuções (onde está + nome do valor).</summary>
    public string Key => $"{Source}|{ValueName}";

    bool _enabled;
    public bool Enabled { get => _enabled; set { Set(ref _enabled, value); Raise(nameof(StateText)); } }
    public string StateText => Missing ? "Arquivo não existe" : Enabled ? "Ativado" : "Desativado";
    public string Note => Missing
        ? "O programa foi removido, mas a entrada ficou. Pode remover sem medo."
        : Publisher.Length == 0 ? "Sem fabricante informado no arquivo. Confira se você reconhece." : "";

    // Onde a entrada está, para ativar/desativar do mesmo jeito que o Gerenciador de Tarefas.
    internal RegistryHive Hive { get; init; }
    internal RegistryView View { get; init; }
    internal string? RunKey { get; init; }
    internal string ApprovedKey { get; init; } = "";
    internal string ValueName { get; init; } = "";
    internal string? ShortcutFile { get; init; }
}

/// <summary>
/// Programas que abrem com o Windows. Ativar/desativar usa a chave StartupApproved,
/// a mesma do Gerenciador de Tarefas: a entrada original não é apagada, então dá para voltar.
/// </summary>
public static class Startup
{
    const string Run = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
    const string Approved = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

    public static List<StartupItem> List()
    {
        var list = new List<StartupItem>();
        ReadRun(list, RegistryHive.CurrentUser, RegistryView.Registry64, "Usuário (registro)", Approved + "Run");
        ReadRun(list, RegistryHive.LocalMachine, RegistryView.Registry64, "Todos os usuários (registro)", Approved + "Run");
        ReadRun(list, RegistryHive.LocalMachine, RegistryView.Registry32, "Todos os usuários (registro 32 bits)", Approved + "Run32");
        ReadFolder(list, Environment.GetFolderPath(Environment.SpecialFolder.Startup), RegistryHive.CurrentUser, "Pasta Inicializar do usuário");
        ReadFolder(list, Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), RegistryHive.LocalMachine, "Pasta Inicializar de todos");
        return list.OrderBy(i => i.Name).ToList();
    }

    static bool IsEnabled(RegistryHive hive, string approvedKey, string name)
    {
        using var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
        using var k = root.OpenSubKey(approvedKey);
        // Sem registro em StartupApproved = ativado. Primeiro byte ímpar (03, 07) = desativado.
        return k?.GetValue(name) is not byte[] b || b.Length == 0 || (b[0] & 1) == 0;
    }

    static void ReadRun(List<StartupItem> list, RegistryHive hive, RegistryView view, string source, string approved)
    {
        using var root = RegistryKey.OpenBaseKey(hive, view);
        using var k = root.OpenSubKey(Run);
        if (k == null) return;
        foreach (var name in k.GetValueNames())
        {
            if (k.GetValue(name) is not string cmd || cmd.Trim().Length == 0) continue;
            var exe = Programs.ExePath(cmd);
            list.Add(Make(name, cmd, exe, source, hive, approved, name, view, Run, null));
        }
    }

    static void ReadFolder(List<StartupItem> list, string folder, RegistryHive hive, string source)
    {
        if (!Directory.Exists(folder)) return;
        foreach (var f in Directory.EnumerateFiles(folder).Where(f => !f.EndsWith("desktop.ini", StringComparison.OrdinalIgnoreCase)))
        {
            var target = f.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ? ShortcutTarget(f) : f;
            list.Add(Make(Path.GetFileNameWithoutExtension(f), target, target, source, hive, Approved + "StartupFolder",
                Path.GetFileName(f), RegistryView.Registry64, null, f));
        }
    }

    static StartupItem Make(string name, string cmd, string exe, string source, RegistryHive hive, string approved,
        string valueName, RegistryView view, string? runKey, string? shortcut)
    {
        bool missing = exe.Length > 0 && Path.IsPathRooted(exe) && !File.Exists(exe);
        string publisher = "";
        if (!missing && File.Exists(exe))
            try { publisher = FileVersionInfo.GetVersionInfo(exe).CompanyName?.Trim() ?? ""; } catch { }
        return new StartupItem
        {
            Name = name, Command = cmd, Source = source, Target = exe, Publisher = publisher, Missing = missing,
            Enabled = IsEnabled(hive, approved, valueName),
            Hive = hive, View = view, RunKey = runKey, ApprovedKey = approved, ValueName = valueName, ShortcutFile = shortcut,
        };
    }

    static string ShortcutTarget(string lnk)
    {
        try
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
            dynamic sc = shell.CreateShortcut(lnk);
            string t = sc.TargetPath;
            return t.Length > 0 ? t : lnk;
        }
        catch { return lnk; }
    }

    const string DisabledFile = "inicializacao-desativada.json";

    /// <summary>Entradas que o Zelo desativou e que continuam desativadas.</summary>
    public static List<StartupItem> DisabledByZelo()
    {
        var mine = Store.Load<List<string>>(DisabledFile);
        return mine.Count == 0 ? [] : List().Where(i => !i.Enabled && mine.Contains(i.Key)).ToList();
    }

    public static void SetEnabled(StartupItem item, bool enabled)
    {
        using var root = RegistryKey.OpenBaseKey(item.Hive, RegistryView.Registry64);
        using var k = root.CreateSubKey(item.ApprovedKey, true);
        var data = new byte[12];
        data[0] = (byte)(enabled ? 2 : 3);
        if (!enabled) BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()).CopyTo(data, 4);
        k.SetValue(item.ValueName, data, RegistryValueKind.Binary);
        item.Enabled = enabled;
        // Guarda o que o próprio Zelo desativou, para a Central de mudanças.
        var mine = Store.Load<List<string>>(DisabledFile);
        mine.RemoveAll(k => k == item.Key);
        if (!enabled) mine.Add(item.Key);
        Store.Save(DisabledFile, mine);
        Log.Write($"Inicialização: {(enabled ? "ativado" : "desativado")} \"{item.Name}\" ({item.Source})");
    }

    /// <summary>Remove a entrada de vez (o comando fica no registro do Zelo para poder recriar à mão).</summary>
    public static void Remove(StartupItem item)
    {
        Log.Write($"Inicialização: removida \"{item.Name}\" ({item.Source}) comando: {item.Command}");
        if (item.ShortcutFile != null) { Native.ToRecycleBin(item.ShortcutFile); return; }
        using var root = RegistryKey.OpenBaseKey(item.Hive, item.View);
        using var k = root.OpenSubKey(item.RunKey!, true);
        k?.DeleteValue(item.ValueName, false);
    }
}
