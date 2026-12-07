using System.Text;
using Zelo.Core;

namespace Zelo.Services;

/// <summary>
/// Teste da medição de FPS: "Zelo.exe --teste-fps". Mede por 15 segundos tudo o que está desenhando na tela
/// e grava um relatório em Documentos\Zelo\FPS\teste-fps.txt, para comparar com o contador do próprio jogo.
/// </summary>
public static class FpsTest
{
    public const string Arg = "--teste-fps";

    public static async Task<string> RunAsync(int seconds = 15)
    {
        var m = FrameMonitor.Shared;
        var sb = new StringBuilder();
        sb.AppendLine($"Teste de medição de FPS do Zelo {Ui.Version} · {DateTime.Now:dd/MM/yyyy HH:mm:ss}");
        sb.AppendLine($"Administrador: {(Sys.IsAdmin ? "sim" : "não")}");
        sb.AppendLine();
        if (!m.Start())
        {
            sb.AppendLine("Não foi possível iniciar: " + m.Error);
            return Save(sb);
        }

        // Guarda o melhor retrato de cada programa ao longo do teste.
        var best = new Dictionary<int, FrameStats>();
        for (int i = 0; i < seconds; i++)
        {
            await Task.Delay(1000);
            foreach (var a in m.Apps())
                if (m.Stats(a.Pid) is { } st) best[a.Pid] = st;
        }

        sb.AppendLine($"Programas que desenharam quadros nos {seconds} s (últimos 10 s de cada um):");
        if (best.Count == 0) sb.AppendLine("  nenhum");
        foreach (var s in best.Values.OrderByDescending(s => s.Avg))
            sb.AppendLine($"  {s.Name,-28} PID {s.Pid,-7} média {s.Avg,6:0.0} FPS · 1% low {s.Low1,6:0.0} · 0,1% low {s.Low01,6:0.0} · " +
                          $"tempo de quadro {s.FrameTimeMs,5:0.00} ms · {s.Frames} quadros em {s.Duration.TotalSeconds:0.0} s");
        sb.AppendLine();
        sb.AppendLine("Eventos recebidos do Windows (para diagnóstico):");
        foreach (var (k, v) in m.RawCounts().OrderByDescending(x => x.Value))
            sb.AppendLine($"  {k,-30} {v,10:N0}");
        sb.AppendLine();
        sb.AppendLine("Compare a \"média\" do seu jogo com o contador de FPS dele (ou do Steam/driver) no mesmo momento.");
        return Save(sb);
    }

    static string Save(StringBuilder sb)
    {
        Directory.CreateDirectory(GameActions.CsvFolder);
        var path = Path.Combine(GameActions.CsvFolder, "teste-fps.txt");
        File.WriteAllText(path, sb.ToString());
        Log.Write("Teste de FPS salvo em " + path);
        return path;
    }
}
