using System.Text.Json;
using Zelo.Core;

namespace Zelo.Services;

/// <summary>
/// Kit de formatação: guarda numa pasta (de preferência num pendrive ou outro disco) a lista de programas
/// do winget, a cópia dos drivers, os ajustes aplicados e as preferências do Zelo. Depois de formatar,
/// a mesma pasta reinstala tudo. Usa só ferramentas oficiais: winget export/import e pnputil.
/// </summary>
public static class FormatKit
{
    const string Apps = "programas.json", TweaksFile = "ajustes.json", DriversDir = "drivers", SettingsDir = "zelo";

    public record Options(bool Programs, bool Drivers, bool Tweaks, bool Settings, bool RestorePoint = false);

    public static async Task<string> ExportAsync(string folder, Options o, IProgress<(double?, string)> progress, CancellationToken ct)
    {
        Directory.CreateDirectory(folder);
        var done = new List<string>();
        if (o.Programs)
        {
            progress.Report((null, "Listando programas pelo winget…"));
            var file = Path.Combine(folder, Apps);
            var (code, outp) = await Sys.Run("winget", $"export -o \"{file}\" --source winget --accept-source-agreements --disable-interactivity", 10 * 60_000, ct);
            int n = File.Exists(file) ? CountApps(file) : 0;
            done.Add(n > 0 ? $"{n} programas que o winget conhece" : "Programas: o winget não exportou nada (" + outp.Trim().Split('\n').LastOrDefault() + ")");
            Log.Write($"Kit de formatação: winget export código {code}, {n} programas");
        }
        if (o.Drivers)
        {
            var r = await Repair.BackupDrivers(Path.Combine(folder, DriversDir), progress, ct);
            done.Add(r.Ok ? $"{r.Count} drivers" : "Drivers: " + r.Message);
        }
        if (o.Tweaks)
        {
            var ids = Tweaks.All().Where(t => t.Applied).Select(t => t.Id).ToList();
            File.WriteAllText(Path.Combine(folder, TweaksFile), JsonSerializer.Serialize(ids, new JsonSerializerOptions { WriteIndented = true }));
            done.Add($"{ids.Count} ajustes aplicados");
        }
        if (o.Settings)
        {
            var dir = Directory.CreateDirectory(Path.Combine(folder, SettingsDir)).FullName;
            foreach (var f in new[] { "settings.json", "perfis-jogos.json" })
                if (File.Exists(Paths.In(f))) File.Copy(Paths.In(f), Path.Combine(dir, f), true);
            done.Add("preferências e perfis de jogos do Zelo");
        }
        File.WriteAllText(Path.Combine(folder, "LEIA-ME.txt"),
            $"Kit de formatação do Zelo, criado em {DateTime.Now:dd/MM/yyyy HH:mm}.\r\n\r\n" +
            "Depois de formatar: instale o Zelo, abra Ferramentas > Kit de formatação > Restaurar e escolha esta pasta.\r\n\r\n" +
            "Conteúdo:\r\n- " + string.Join("\r\n- ", done) + "\r\n");
        Log.Write($"Kit de formatação exportado em {folder}");
        return "Guardado: " + string.Join(", ", done) + ".";
    }

    static int CountApps(string file)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            return doc.RootElement.GetProperty("Sources").EnumerateArray().Sum(s => s.GetProperty("Packages").GetArrayLength());
        }
        catch { return 0; }
    }

    public static (bool Programs, bool Drivers, bool Tweaks, bool Settings) Contents(string folder) => (
        File.Exists(Path.Combine(folder, Apps)),
        Directory.Exists(Path.Combine(folder, DriversDir)),
        File.Exists(Path.Combine(folder, TweaksFile)),
        Directory.Exists(Path.Combine(folder, SettingsDir)));

    public static async Task<string> ImportAsync(string folder, Options o, IProgress<(double?, string)> progress, CancellationToken ct)
    {
        var done = new List<string>();
        if (o.Drivers && Directory.Exists(Path.Combine(folder, DriversDir)))
        {
            progress.Report((null, "Instalando drivers…"));
            var r = await Repair.RestoreDrivers(Path.Combine(folder, DriversDir), progress, ct);
            done.Add(r.Ok ? "drivers instalados" : "drivers com erro");
        }
        if (o.Tweaks && File.Exists(Path.Combine(folder, TweaksFile)))
        {
            var ids = JsonSerializer.Deserialize<List<string>>(File.ReadAllText(Path.Combine(folder, TweaksFile))) ?? [];
            var todo = Tweaks.All().Where(t => ids.Contains(t.Id) && !t.Applied).ToList();
            if (todo.Count > 0 && o.RestorePoint) await RestorePoint.EnsureAsync("Zelo: antes de reaplicar ajustes do kit de formatação");
            int ok = 0;
            foreach (var t in todo)
            {
                progress.Report((null, "Ajuste: " + t.Name));
                try { await Tweaks.Apply(t); ok++; } catch (Exception e) { Log.Write($"Kit: ajuste {t.Id} falhou: {e.Message}"); }
            }
            done.Add($"{ok} ajustes reaplicados");
        }
        if (o.Settings && Directory.Exists(Path.Combine(folder, SettingsDir)))
        {
            foreach (var f in Directory.GetFiles(Path.Combine(folder, SettingsDir), "*.json"))
                File.Copy(f, Paths.In(Path.GetFileName(f)), true);
            done.Add("preferências do Zelo (valem ao abrir de novo)");
        }
        if (o.Programs && File.Exists(Path.Combine(folder, Apps)))
        {
            progress.Report((null, "Instalando programas pelo winget (pode levar bastante tempo)…"));
            var (code, outp) = await Sys.Run("winget",
                $"import -i \"{Path.Combine(folder, Apps)}\" --ignore-unavailable --ignore-versions --accept-package-agreements --accept-source-agreements --disable-interactivity",
                3 * 60 * 60_000, ct);
            Log.Write($"Kit de formatação: winget import código {code}");
            done.Add(code == 0 ? "programas instalados" : "programas: alguns não instalaram (veja o registro)");
            Log.Write("winget import:\n" + string.Join("\n", outp.Split('\n').TakeLast(30)));
        }
        Log.Write($"Kit de formatação restaurado de {folder}");
        return done.Count == 0 ? "Nada para restaurar nessa pasta." : "Feito: " + string.Join(", ", done) + ".";
    }
}
