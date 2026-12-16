using System.IO;
using Zelo.Core;

namespace Zelo.Services;

/// <summary>Como o PC estava quando o check-up foi aplicado: base para mostrar o antes e depois.</summary>
public record CheckupRecord(DateTime When, int Score, int StartupOn, long FreeBytes, double? BootAvgSec, long Freed, int TweaksApplied);

/// <summary>Uma linha do "antes e depois": o que era, o que é agora e se melhorou.</summary>
public record Change(string Label, string Before, string After, bool Better)
{
    public string Arrow => "→";
}

/// <summary>O que o check-up encontrou e o que o Zelo pode fazer sozinho (só o que é seguro).</summary>
public class CheckupPlan
{
    public int Score { get; set; }
    public List<Finding> Problems { get; set; } = [];
    public List<JunkCategory> Junk { get; set; } = [];
    public long JunkBytes => Junk.Sum(j => Math.Max(0, j.Size));
    public List<Tweak> Tweaks { get; set; } = [];
    public List<StartupItem> StartupOn { get; set; } = [];
    public BootReport? Boot { get; set; }
    public long FreeBytes { get; set; }
}

/// <summary>
/// Check-up guiado: junta numa lista só o que estava espalhado pelas páginas (Saúde, Inicialização, Limpeza,
/// Otimizações) e aplica, com a confirmação da pessoa, só o que é seguro. Nada muda antes de a lista aparecer.
/// O ponto de restauração só é criado se a pessoa marcar a caixa.
/// </summary>
public static class Checkup
{
    const string File = "checkup.json";

    public static List<CheckupRecord> History() => Store.Load<List<CheckupRecord>>(File);
    public static CheckupRecord? Last() => History().LastOrDefault();

    public static long SystemFreeBytes()
    {
        try { return new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!).AvailableFreeSpace; } catch { return 0; }
    }

    public static async Task<CheckupPlan> Analyze(IProgress<string> progress, CancellationToken ct)
    {
        var plan = new CheckupPlan();
        progress.Report("Verificando a saúde do PC…");
        var health = await Health.RunAsync(progress);
        plan.Score = Health.Score(health);
        plan.Problems = health.Where(f => f.Level is Severity.Critico or Severity.Atencao).ToList();

        ct.ThrowIfCancellationRequested();
        progress.Report("Vendo o que abre com o Windows…");
        plan.StartupOn = await Task.Run(() => Startup.List().Where(i => i.Enabled && !i.Missing).ToList(), ct);
        plan.Boot = await Task.Run(() => Boot.Read(30), ct);

        progress.Report("Medindo o que dá para limpar com segurança…");
        // só as categorias seguras que a Limpeza rápida já marca; nada de Lixeira nem arquivos pessoais
        foreach (var c in Cleaner.Categories().Where(c => c.Risk == Risk.Seguro && c.Selected && c.Custom == null))
        {
            ct.ThrowIfCancellationRequested();
            try { await Cleaner.Scan(c, ct); } catch (Exception e) { Log.Write($"Check-up/medir {c.Name}: {e.Message}"); }
            if (c.Size > 0) plan.Junk.Add(c);
        }

        progress.Report("Conferindo as otimizações seguras…");
        plan.Tweaks = await Task.Run(() => Tweaks.All().Where(t => t.Risk == Risk.Seguro && !t.Applied).ToList(), ct);
        plan.FreeBytes = SystemFreeBytes();
        return plan;
    }

    public static async Task<(long Freed, int Applied, List<string> Errors)> Apply(
        CheckupPlan plan, bool clean, bool tweaks, bool restorePoint, IProgress<string> progress, CancellationToken ct)
    {
        var errors = new List<string>();
        if (restorePoint && tweaks && plan.Tweaks.Count > 0)
        {
            progress.Report("Criando ponto de restauração (pode levar um minuto)…");
            if (await RestorePoint.EnsureAsync("Zelo: antes do check-up") is { } err) errors.Add(err);
        }
        long freed = 0;
        if (clean)
            foreach (var c in plan.Junk)
            {
                ct.ThrowIfCancellationRequested();
                progress.Report("Limpando: " + c.Name);
                try { freed += (await Cleaner.Clean(c, ct)).Freed; }
                catch (Exception e) { errors.Add($"{c.Name}: {e.Message}"); }
            }
        int applied = 0;
        if (tweaks)
            foreach (var t in plan.Tweaks)
            {
                ct.ThrowIfCancellationRequested();
                progress.Report("Ajuste: " + t.Name);
                try { await Tweaks.Apply(t); applied++; }
                catch (Exception e) { errors.Add($"{t.Name}: {e.Message}"); }
            }

        var history = History();
        history.Add(new CheckupRecord(DateTime.Now, plan.Score, plan.StartupOn.Count, plan.FreeBytes, plan.Boot?.AverageDesktop, freed, applied));
        Store.Save(File, history.TakeLast(50).ToList());
        Log.Write($"Check-up aplicado: {Fmt.Bytes(freed)} liberados, {applied} ajuste(s), {errors.Count} erro(s).");
        return (freed, applied, errors);
    }

    /// <summary>
    /// Antes e depois desde o último check-up, só com medidas reais: tempo para ligar (inicializações depois do
    /// check-up contra a média de antes), programas que abrem com o Windows e espaço livre no disco do sistema.
    /// </summary>
    public static List<Change> SinceLast(CheckupRecord last, BootReport? boot, int startupNow, long freeNow, int? scoreNow = null)
    {
        var list = new List<Change>();
        if (scoreNow is int sc)
            list.Add(new Change("Nota da Saúde", last.Score.ToString(), sc.ToString(), sc >= last.Score));
        if (last.BootAvgSec is double before && boot != null)
        {
            var after = boot.Boots.Where(b => b.When > last.When).Take(5).ToList();
            if (after.Count > 0)
            {
                double avg = after.Average(b => b.DesktopSec);
                list.Add(new Change("Tempo para ligar", Fmt.Seconds(before), Fmt.Seconds(avg), avg <= before));
            }
        }
        if (startupNow != last.StartupOn)
            list.Add(new Change("Programas que abrem com o Windows", last.StartupOn.ToString(), startupNow.ToString(), startupNow <= last.StartupOn));
        if (last.FreeBytes > 0 && freeNow > 0 && Math.Abs(freeNow - last.FreeBytes) > 512L * 1024 * 1024)
            list.Add(new Change("Espaço livre no disco do sistema", Fmt.Bytes(last.FreeBytes), Fmt.Bytes(freeNow), freeNow >= last.FreeBytes));
        return list;
    }
}
