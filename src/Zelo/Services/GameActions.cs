using System.Globalization;
using System.Text;
using Zelo.Core;

namespace Zelo.Services;

/// <summary>Ações de jogo usadas pela página e pelos atalhos globais (Ctrl+Alt+O e Ctrl+Alt+R).</summary>
public static class GameActions
{
    public static string OverlayKeys => AppSettings.Current.OverlayHotkey;
    public static string RecordKeys => AppSettings.Current.RecordHotkey;

    /// <summary>Avisa a página quando algo muda (gravação começou/terminou).</summary>
    public static event Action<string>? Changed;
    public static void Notify(string message) => Changed?.Invoke(message);

    public static string CsvFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Zelo", "FPS");

    public static void ToggleRecording()
    {
        var m = FrameMonitor.Shared;
        if (!m.Start()) { Changed?.Invoke(m.Error ?? "Não foi possível medir FPS."); return; }
        if (m.Recording)
        {
            var (session, frames) = m.StopRecording();
            if (session == null) { Changed?.Invoke("Gravação curta demais: nenhum quadro suficiente."); return; }
            var csv = SaveCsv(session, frames);
            Changed?.Invoke($"Gravação salva: {session.Game}, média {session.Avg:0} FPS, 1% low {session.Low1:0}. CSV em {csv}");
            return;
        }
        var pid = GameLive.Target(m.Apps());
        if (pid is not int p) { Changed?.Invoke("Nenhum jogo desenhando quadros agora. Abra o jogo e tente de novo."); return; }
        m.StartRecording(p);
        Changed?.Invoke($"Gravando… aperte {RecordKeys} de novo para parar.");
    }

    static string SaveCsv(GameSession s, double[] frameTimes)
    {
        try
        {
            Directory.CreateDirectory(CsvFolder);
            var safe = string.Concat(s.Game.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
            var path = Path.Combine(CsvFolder, $"{safe}-{s.When:yyyy-MM-dd_HH-mm-ss}.csv");
            var sb = new StringBuilder("quadro;tempo_ms;fps\n");
            for (int i = 0; i < frameTimes.Length; i++)
                sb.Append(i + 1).Append(';')
                  .Append(frameTimes[i].ToString("0.###", CultureInfo.InvariantCulture)).Append(';')
                  .Append((1000 / Math.Max(0.001, frameTimes[i])).ToString("0.#", CultureInfo.InvariantCulture)).Append('\n');
            File.WriteAllText(path, sb.ToString());
            return path;
        }
        catch (Exception e) { Log.Write("CSV de FPS: " + e.Message); return "(falhou)"; }
    }
}
