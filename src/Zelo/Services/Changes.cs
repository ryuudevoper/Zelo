using System.Text.RegularExpressions;
using Zelo.Core;

namespace Zelo.Services;

/// <summary>Uma mudança que o Zelo fez no PC e que continua valendo.</summary>
public class ChangeItem : Pick
{
    public required string Area { get; init; }
    public required string Title { get; init; }
    public string Detail { get; init; } = "";
    /// <summary>Desfaz a mudança. Null = só informação (ex.: limpeza, que vai para a Lixeira).</summary>
    public Func<Task<string?>>? Undo { get; init; }
    public string UndoText => Undo == null ? "—" : "Pode desfazer";
    public bool CanUndo => Undo != null;
}

/// <summary>
/// Central de mudanças: junta num lugar tudo o que o Zelo alterou e ainda está valendo,
/// com o jeito de desfazer de cada um. As limpezas aparecem só como registro (o que era pessoal foi para a Lixeira).
/// </summary>
public static class Changes
{
    public static async Task<List<ChangeItem>> ListAsync()
    {
        var list = new List<ChangeItem>();

        await Task.Run(() =>
        {
            foreach (var t in Tweaks.All().Where(t => t.Applied && Tweaks.HasBackup(t.Id)))
                list.Add(new ChangeItem
                {
                    Area = "Otimização", Title = t.Name, Detail = Loc.T(t.RiskText) + " · " + Loc.T(t.Category),
                    Undo = async () => { await Tweaks.Revert(t); return t.Applied ? "Não voltou ao original." : null; },
                });

            foreach (var s in Startup.DisabledByZelo())
                list.Add(new ChangeItem
                {
                    Area = "Inicialização", Title = $"\"{s.Name}\" não abre com o Windows", Detail = s.Source,
                    Undo = () => { Startup.SetEnabled(s, true); return Task.FromResult<string?>(null); },
                });

            foreach (var task in Suspects.DisabledByZelo())
                list.Add(new ChangeItem
                {
                    Area = "Tarefa agendada", Title = $"Tarefa desativada: {task.TrimStart('\\')}",
                    Undo = () => Suspects.SetTaskEnabled(task, true),
                });
        });

        foreach (var d in Power.Blocked())
            list.Add(new ChangeItem
            {
                Area = "Energia", Title = $"\"{d}\" não acorda mais o PC",
                Undo = async () => await Power.AllowWake(d) ? null : "O Windows recusou (precisa de administrador).",
            });

        if (await Maintenance.IsScheduled())
            list.Add(new ChangeItem
            {
                Area = "Agendador", Title = "Manutenção semanal agendada", Detail = "Tarefa \"Zelo\\Manutenção semanal\"",
                Undo = async () => { await Maintenance.Unschedule(); return null; },
            });
        if (await Watch.IsScheduled())
            list.Add(new ChangeItem
            {
                Area = "Agendador", Title = "Vigia a cada 15 minutos", Detail = "Tarefa \"Zelo\\Vigia\"",
                Undo = async () => { await Watch.Unschedule(); return null; },
            });

        // Registro das últimas limpezas (não dá para "desfazer" cache apagado; o resto foi para a Lixeira).
        foreach (var (when, text) in RecentLog(@"Limpeza: (.+)", 30).Take(40))
            list.Add(new ChangeItem { Area = "Limpeza", Title = text, Detail = when.ToString("dd/MM/yyyy HH:mm") });
        return list;
    }

    /// <summary>Linhas do registro do Zelo que batem com o padrão, dos últimos dias, da mais nova para a mais velha.</summary>
    static IEnumerable<(DateTime When, string Text)> RecentLog(string pattern, int days)
    {
        if (!File.Exists(Log.FilePath)) yield break;
        var rx = new Regex(pattern);
        var from = DateTime.Now.AddDays(-days);
        var lines = new List<(DateTime, string)>();
        try
        {
            using var fs = new FileStream(Log.FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var r = new StreamReader(fs);
            while (r.ReadLine() is { } l)
            {
                if (l.Length < 21 || !DateTime.TryParse(l[..19], out var t) || t < from) continue;
                var m = rx.Match(l, 21);
                if (m.Success) lines.Add((t, m.Groups[1].Value));
            }
        }
        catch { }
        for (int i = lines.Count - 1; i >= 0; i--) yield return lines[i];
    }
}
