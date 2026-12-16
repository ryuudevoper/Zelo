using System.Runtime.InteropServices;
using System.Text.Json;
using Zelo.Core;

namespace Zelo.Services;

/// <summary>
/// Linha de comando, para quem quer automatizar. O Zelo é um app de janela, então a saída vai para o
/// terminal que o chamou. No PowerShell use: Zelo.exe --saude | Out-Host  (assim o terminal espera terminar).
/// </summary>
public static class Cli
{
    static readonly JsonSerializerOptions Json = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping, WriteIndented = true };

    static readonly string[] Commands = ["--ajuda", "--saude", "--falhas", "--seguranca", "--limpar-seguro", "--relatorio", "--backup-drivers", "--inicializacao"];

    public static bool Wants(string[] args) => args.Any(a => Commands.Contains(a, StringComparer.OrdinalIgnoreCase) || a is "-h" or "/?" or "--help");

    [DllImport("kernel32.dll")] static extern bool AttachConsole(int pid);

    public static async Task<int> RunAsync(string[] args)
    {
        // Sem redirecionamento, escreve no console de quem chamou.
        if (!Console.IsOutputRedirected) AttachConsole(-1);
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        Console.WriteLine();
        string cmd = args.First(a => a.StartsWith('-') || a == "/?").ToLowerInvariant();
        string? arg = args.SkipWhile(a => !a.Equals(cmd, StringComparison.OrdinalIgnoreCase)).Skip(1).FirstOrDefault(a => !a.StartsWith("--"));
        bool json = args.Contains("--json", StringComparer.OrdinalIgnoreCase);
        try
        {
            switch (cmd)
            {
                case "--saude":
                {
                    var f = await Health.RunAsync();
                    if (json) Console.WriteLine(JsonSerializer.Serialize(f.Select(x => new { nivel = x.LevelText, area = x.Area, titulo = x.Title, detalhe = x.Detail, conselho = x.Advice }), Json));
                    else foreach (var x in f) Console.WriteLine($"[{x.LevelText}] {x.Area}: {x.Title}{(x.Advice.Length > 0 ? "\n    " + x.Advice : "")}");
                    return f.Any(x => x.Level == Severity.Critico) ? 2 : f.Any(x => x.Level == Severity.Atencao) ? 1 : 0;
                }
                case "--inicializacao":
                {
                    var r = Boot.Read(30);
                    if (json) Console.WriteLine(JsonSerializer.Serialize(new
                    {
                        sem_acesso = r.NoAccess,
                        inicializacoes = r.Boots.Select(b => new { quando = b.When, area_de_trabalho_s = Math.Round(b.DesktopSec, 1), pronto_s = Math.Round(b.ReadySec, 1) }),
                        atrasos = r.Delays.Select(d => new { nome = d.Name, tipo = d.Kind, atraso_s = Math.Round(d.DelaySec, 1), vezes = d.Times }),
                    }, Json));
                    else if (r.NoAccess) Console.WriteLine("Precisa de administrador para ler o registro de inicialização.");
                    else
                    {
                        Console.WriteLine($"{r.Boots.Count} inicialização(ões) nos últimos 30 dias.");
                        foreach (var b in r.Boots.Take(10)) Console.WriteLine($"{b.WhenText}  área de trabalho {b.DesktopText} · pronto {b.ReadyText}");
                        foreach (var d in r.Delays) Console.WriteLine($"Atraso: {d.Name} ({d.Kind}) {d.DelayText} em {d.Times} vez(es)");
                    }
                    return r.NoAccess ? 3 : 0;
                }
                case "--seguranca":
                {
                    var f = await Security.RunAsync();
                    if (json) Console.WriteLine(JsonSerializer.Serialize(f.Select(x => new { nivel = x.LevelText, area = x.Area, titulo = x.Title, conselho = x.Advice }), Json));
                    else foreach (var x in f) Console.WriteLine($"[{x.LevelText}] {x.Area}: {x.Title}");
                    return f.Any(x => x.Level == Severity.Critico) ? 2 : 0;
                }
                case "--falhas":
                {
                    var t = Crashes.Timeline().Where(e => e.Kind != "Programa").ToList();
                    var (dumps, note) = Crashes.BlueScreens();
                    if (json) Console.WriteLine(JsonSerializer.Serialize(new
                    {
                        eventos = t.Select(e => new { quando = e.When, tipo = e.Kind, titulo = e.Title, detalhe = e.Detail }),
                        telas_azuis = dumps.Select(d => new { quando = d.When, codigo = d.CodeText, nome = d.Name, driver = d.Driver, arquivo = d.File }),
                    }, Json));
                    else
                    {
                        Console.WriteLine($"{t.Count} falha(s) do sistema em 90 dias.");
                        foreach (var e in t.Take(30)) Console.WriteLine($"{e.WhenText}  {e.Kind,-12} {e.Title}{(e.Code.Length > 0 ? $" [{e.Code}]" : "")}");
                        foreach (var d in dumps) Console.WriteLine($"Tela azul {d.WhenText}: {d.Name} ({d.CodeText}) · driver: {d.Driver ?? "não identificado"}");
                        if (note != null) Console.WriteLine(note);
                    }
                    return t.Count > 0 ? 1 : 0;
                }
                case "--limpar-seguro":
                {
                    long total = 0;
                    foreach (var c in Cleaner.Categories().Where(c => c.Risk == Risk.Seguro && c.Selected && c.Custom == null))
                    {
                        try
                        {
                            var r = await Cleaner.Clean(c, CancellationToken.None);
                            total += r.Freed;
                            Console.WriteLine($"{c.Name}: {Fmt.Bytes(r.Freed)}");
                        }
                        catch (Exception e) { Console.WriteLine($"{c.Name}: falhou ({e.Message})"); }
                    }
                    Console.WriteLine($"Total liberado: {Fmt.Bytes(total)}");
                    return 0;
                }
                case "--relatorio":
                {
                    var path = Path.GetFullPath(arg ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), $"Relatorio do PC {DateTime.Now:yyyy-MM-dd}.html"));
                    var inv = await Task.Run(HardwareInfo.Collect);
                    var f = await Health.RunAsync();
                    await File.WriteAllTextAsync(path, Report.Html(inv, f));
                    Console.WriteLine("Relatório salvo em " + path);
                    return 0;
                }
                case "--backup-drivers":
                {
                    if (!Sys.IsAdmin) { Console.WriteLine("Precisa de um terminal aberto como administrador."); return 3; }
                    var folder = Path.GetFullPath(arg ?? Repair.DefaultBackupFolder());
                    var r = await Repair.BackupDrivers(folder, new Progress<(double?, string)>(_ => { }), CancellationToken.None);
                    Console.WriteLine(r.Message);
                    return r.Ok ? 0 : 1;
                }
                default:
                    Help();
                    return 0;
            }
        }
        catch (Exception e)
        {
            Console.WriteLine("Erro: " + e.Message);
            Log.Write("Linha de comando: " + e);
            return 4;
        }
    }

    static void Help() => Console.WriteLine($"""
        Zelo {Ui.Version} · linha de comando

          --saude [--json]          Verificação de saúde. Código de saída: 0 ok, 1 atenção, 2 crítico.
          --seguranca [--json]      Estado das proteções do Windows.
          --falhas [--json]         Telas azuis, desligamentos e erros de hardware dos últimos 90 dias.
          --limpar-seguro           Limpeza só das categorias marcadas como "Seguro".
          --relatorio [arquivo]     Relatório HTML do PC (padrão: na Área de Trabalho).
          --backup-drivers [pasta]  Cópia dos drivers de terceiros (precisa de administrador).
          --inicializacao [--json]  Tempo das inicializações e o que atrasou (precisa de administrador).
          --ajuda                   Esta lista.

        Algumas leituras (temperatura, telas azuis, TPM) só aparecem num terminal de administrador.
        No PowerShell, use "Zelo.exe --saude | Out-Host" para o terminal esperar o resultado.
        """);
}
