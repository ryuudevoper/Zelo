using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Management;
using System.Runtime.CompilerServices;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace Zelo.Core;

public enum Risk { Seguro, Moderado, Arriscado }
public enum Severity { Ok, Dica, Atencao, Critico }

/// <summary>Pasta de dados do app: registros, cópias de segurança dos ajustes e histórico.</summary>
public static class Paths
{
    public static string Data { get; } = Make(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Zelo"));

    static string Make(string p) { Directory.CreateDirectory(p); return p; }
    public static string In(string name) => Path.Combine(Data, name);
}

/// <summary>Registro simples em texto. Toda ação que muda algo no PC passa por aqui.</summary>
public static class Log
{
    static readonly object Gate = new();
    public static string FilePath => Paths.In("zelo.log");

    public static void Write(string msg)
    {
        try
        {
            lock (Gate)
                File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {msg}{Environment.NewLine}");
        }
        catch { /* registro nunca derruba o app */ }
    }
}

public static class Store
{
    static readonly JsonSerializerOptions Opt = new() { WriteIndented = true };

    public static T Load<T>(string name) where T : new()
    {
        try
        {
            var p = Paths.In(name);
            if (File.Exists(p)) return JsonSerializer.Deserialize<T>(File.ReadAllText(p), Opt) ?? new T();
        }
        catch (Exception e) { Log.Write($"Falha ao ler {name}: {e.Message}"); }
        return new T();
    }

    public static void Save<T>(string name, T value)
    {
        var p = Paths.In(name);
        var tmp = p + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(value, Opt));
        File.Move(tmp, p, true);
    }
}

public static class Fmt
{
    static readonly string[] Units = ["B", "KB", "MB", "GB", "TB"];

    public static string Bytes(double b)
    {
        if (b < 0) return "—";
        int i = 0;
        while (b >= 1024 && i < Units.Length - 1) { b /= 1024; i++; }
        return i == 0 ? $"{b:0} {Units[i]}" : $"{b:0.0} {Units[i]}";
    }

    static string Plural(int n, string one, string many) => n == 1 ? $"1 {one}" : $"{n} {many}";

    public static string Ago(DateTime t)
    {
        if (t == DateTime.MinValue || t.Year < 1990) return "—";
        var d = DateTime.Now - t;
        if (d.TotalDays >= 365) return Plural((int)(d.TotalDays / 365), "ano", "anos");
        if (d.TotalDays >= 30) return Plural((int)(d.TotalDays / 30), "mês", "meses");
        if (d.TotalDays >= 1) return Plural((int)d.TotalDays, "dia", "dias");
        if (d.TotalHours >= 1) return Plural((int)d.TotalHours, "hora", "horas");
        return "agora há pouco";
    }

    public static string Span(TimeSpan d) =>
        d.TotalDays >= 1 ? $"{(int)d.TotalDays} d {d.Hours} h" : $"{d.Hours} h {d.Minutes} min";

    /// <summary>"42 s" ou "1 min 10 s".</summary>
    public static string Seconds(double s)
    {
        int t = (int)Math.Round(s);
        return t < 60 ? $"{t} s" : t % 60 == 0 ? $"{t / 60} min" : $"{t / 60} min {t % 60} s";
    }

    public static string Date(DateTime t) => t == DateTime.MinValue || t.Year < 1990 ? "—" : t.ToString("dd/MM/yyyy");
}

public static class Sys
{
    public static bool IsAdmin { get; } =
        new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

    public static List<ManagementBaseObject> Wmi(string query, string scope = @"root\cimv2")
    {
        var list = new List<ManagementBaseObject>();
        try
        {
            using var s = new ManagementObjectSearcher(scope, query);
            foreach (var o in s.Get()) list.Add(o);
        }
        catch (Exception e) { Log.Write($"WMI falhou ({scope}: {query}): {e.Message}"); }
        return list;
    }

    public static string S(this ManagementBaseObject o, string p)
    {
        try { return o[p]?.ToString()?.Trim() ?? ""; } catch { return ""; }
    }

    public static long L(this ManagementBaseObject o, string p)
    {
        try { return Convert.ToInt64(o[p] ?? 0L, CultureInfo.InvariantCulture); } catch { return 0; }
    }

    public static DateTime D(this ManagementBaseObject o, string p)
    {
        var s = o.S(p);
        if (s.Length < 14) return DateTime.MinValue;
        try { return ManagementDateTimeConverter.ToDateTime(s); } catch { return DateTime.MinValue; }
    }

    /// <summary>Roda um programa sem janela e devolve código de saída e texto.</summary>
    public static async Task<(int Code, string Output)> Run(string file, string args, int timeoutMs = 30 * 60_000,
        CancellationToken ct = default, Encoding? encoding = null)
    {
        var psi = new ProcessStartInfo(file, args)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = encoding ?? Encoding.UTF8,
            StandardErrorEncoding = encoding ?? Encoding.UTF8,
        };
        using var p = Process.Start(psi) ?? throw new InvalidOperationException("Não foi possível iniciar " + file);
        var output = p.StandardOutput.ReadToEndAsync(ct);
        var error = p.StandardError.ReadToEndAsync(ct);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeoutMs);
        try { await p.WaitForExitAsync(cts.Token); }
        catch (OperationCanceledException) { try { p.Kill(true); } catch { } throw; }
        return (p.ExitCode, await output + await error);
    }

    /// <summary>Codificação dos programas de console antigos (powercfg, DISM...): página OEM, 850 no Brasil.</summary>
    public static Encoding Oem
    {
        get
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            try { return Encoding.GetEncoding(CultureInfo.InstalledUICulture.TextInfo.OEMCodePage); }
            catch { return Encoding.UTF8; }
        }
    }

    /// <summary>Abre um console visível que fica aberto no fim (para SFC, DISM etc.).</summary>
    public static void Console(string command) =>
        Process.Start(new ProcessStartInfo("cmd.exe", "/k " + command) { UseShellExecute = true });

    public static void Open(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
        catch (Exception e) { Ui.Error("Não foi possível abrir " + target, e); }
    }

    public static void Reveal(string path)
    {
        if (File.Exists(path) || Directory.Exists(path))
            Process.Start("explorer.exe", $"/select,\"{path}\"");
        else
            Ui.Info("Esse caminho não existe mais:\n" + path);
    }
}

public abstract class Bindable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        Raise(name!);
        return true;
    }

    protected void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>Linha de tabela que pode ser marcada pelo usuário.</summary>
public abstract class Pick : Bindable
{
    bool _selected;
    public bool Selected { get => _selected; set => Set(ref _selected, value); }
}

public static class Ui
{
    public static string Version =>
        typeof(Ui).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

    public static bool Confirm(string text, string title = "Confirmar") =>
        MessageBox.Show(Loc.T(text), Loc.T(title), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;

    public static void Info(string text, string title = "Zelo") =>
        MessageBox.Show(Loc.T(text), title, MessageBoxButton.OK, MessageBoxImage.Information);

    public static void Error(string what, Exception e)
    {
        Log.Write($"{what}: {e}");
        MessageBox.Show($"{Loc.T(what)}\n\n{e.Message}", "Zelo", MessageBoxButton.OK, MessageBoxImage.Error);
    }

    /// <summary>Mostra "trabalhando" na página e trava os botões até o using terminar.</summary>
    public static IDisposable Busy(UIElement actions, System.Windows.Controls.ProgressBar bar,
        System.Windows.Controls.TextBlock status, string message)
    {
        actions.IsEnabled = false;
        // Com animações desligadas a barra deslizante não aparece; o texto de status continua informando.
        bar.Visibility = AppSettings.Animate ? Visibility.Visible : Visibility.Collapsed;
        bar.IsIndeterminate = true;
        status.Text = message;
        return new Done(() =>
        {
            actions.IsEnabled = true;
            bar.Visibility = Visibility.Collapsed;
        });
    }

    sealed class Done(Action a) : IDisposable { public void Dispose() => a(); }
}

/// <summary>Converte Risk ou Severity na cor do selo. A palavra sempre aparece junto.</summary>
public class LevelBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        string key = value switch
        {
            Risk.Seguro or Severity.Ok => "Ok",
            Risk.Moderado or Severity.Atencao => "Warn",
            Risk.Arriscado or Severity.Critico => "Bad",
            _ => "Info",
        };
        return Application.Current.Resources[key] as Brush ?? Brushes.Gray;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public static class Levels
{
    public static string Text(Risk r) => r switch
    {
        Risk.Seguro => "Seguro",
        Risk.Moderado => "Moderado",
        _ => "Arriscado",
    };

    public static string Text(Severity s) => s switch
    {
        Severity.Ok => "OK",
        Severity.Dica => "Dica",
        Severity.Atencao => "Atenção",
        _ => "Crítico",
    };
}

public static class RestorePoint
{
    static bool _done;

    /// <summary>Cria um ponto de restauração uma vez por sessão. Devolve null se deu certo, ou o motivo da falha.</summary>
    public static Task<string?> EnsureAsync(string description) => Task.Run<string?>(() =>
    {
        if (_done) return null;
        try
        {
            using var c = new ManagementClass(@"\\.\root\default", "SystemRestore", null);
            var r = c.InvokeMethod("CreateRestorePoint", [description, 12, 100]);
            int code = System.Convert.ToInt32(r);
            if (code == 0)
            {
                _done = true;
                Log.Write("Ponto de restauração pedido: " + description);
                return null;
            }
            return $"O Windows recusou o ponto de restauração (código {code}). A Proteção do Sistema pode estar desligada no disco C:.";
        }
        catch (Exception e)
        {
            return "Não foi possível criar o ponto de restauração: " + e.Message;
        }
    });
}
