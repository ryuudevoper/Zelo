using Zelo.Core;

namespace Zelo.Services;

public class MaintenanceRun
{
    public DateTime When { get; set; }
    public long Freed { get; set; }
    public int Critical { get; set; }
    public int Warnings { get; set; }
    public string Summary => $"{When:dd/MM/yyyy HH:mm}: {Fmt.Bytes(Freed)} liberados · {Critical} crítico(s) · {Warnings} atenção";
}

/// <summary>
/// Manutenção semanal pelo Agendador de Tarefas do Windows ("Zelo.exe --manutencao").
/// Só faz o que é seguro: as categorias de limpeza marcadas como "Seguro" e a verificação de saúde (só leitura).
/// No fim mostra um aviso no canto da tela com o resumo.
/// </summary>
public static class Maintenance
{
    public const string Arg = "--manutencao";
    const string TaskName = @"Zelo\Manutenção semanal";
    const string HistoryFile = "manutencao.json";

    public static readonly (string Code, string Name)[] Days =
        [("SUN", "Dom"), ("MON", "Seg"), ("TUE", "Ter"), ("WED", "Qua"), ("THU", "Qui"), ("FRI", "Sex"), ("SAT", "Sáb")];

    public static List<MaintenanceRun> History() => Store.Load<List<MaintenanceRun>>(HistoryFile);

    public static async Task<bool> IsScheduled() => (await Sys.Run("schtasks.exe", $"/Query /TN \"{TaskName}\"", 15_000)).Code == 0;

    /// <summary>Cria (ou troca) a tarefa semanal. Devolve null se deu certo, ou o motivo.</summary>
    public static async Task<string?> Schedule(string day, string time)
    {
        if (!TimeSpan.TryParse(time, out var t) || t.TotalHours >= 24) return "Horário inválido. Use o formato 12:00.";
        var exe = Environment.ProcessPath ?? "";
        var (code, o) = await Sys.Run("schtasks.exe",
            $"/Create /F /TN \"{TaskName}\" /TR \"\\\"{exe}\\\" {Arg}\" /SC WEEKLY /D {day} /ST {t:hh\\:mm} /RL HIGHEST", 20_000);
        Log.Write($"Manutenção agendada ({day} {t:hh\\:mm}): código {code}");
        return code == 0 ? null : "O Windows não criou a tarefa (precisa de administrador): " + o.Trim();
    }

    public static async Task Unschedule()
    {
        await Sys.Run("schtasks.exe", $"/Delete /F /TN \"{TaskName}\"", 15_000);
        Log.Write("Manutenção agendada removida");
    }

    /// <summary>Roda a manutenção: limpeza segura + verificação de saúde.</summary>
    public static async Task<MaintenanceRun> RunAsync()
    {
        long freed = 0;
        foreach (var c in Cleaner.Categories().Where(c => c.Risk == Risk.Seguro && c.Selected && c.Custom == null))
        {
            try { freed += (await Cleaner.Clean(c, CancellationToken.None)).Freed; }
            catch (Exception e) { Log.Write($"Manutenção/{c.Name}: {e.Message}"); }
        }
        var findings = await Health.RunAsync();
        var run = new MaintenanceRun
        {
            When = DateTime.Now, Freed = freed,
            Critical = findings.Count(f => f.Level == Severity.Critico),
            Warnings = findings.Count(f => f.Level == Severity.Atencao),
        };
        var h = History();
        h.Add(run);
        Store.Save(HistoryFile, h.TakeLast(100).ToList());
        Log.Write("Manutenção: " + run.Summary);
        return run;
    }
}
