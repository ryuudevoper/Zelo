using System.Collections.Concurrent;
using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Controls;

namespace Zelo.Core;

/// <summary>
/// Tradução do app. O texto original (português) continua no código e nas telas; em inglês ou espanhol,
/// cada texto é trocado na hora de aparecer, pelo dicionário em Lang/en.json ou Lang/es.json.
/// Frases com valores no meio ("CPU a {0} °C agora") viram modelos. Em português nada disso roda.
/// </summary>
public static class Loc
{
    public static readonly (string Code, string Name)[] Choices =
        [("auto", "Automático (idioma do Windows)"), ("pt-BR", "Português (Brasil)"), ("en", "English"), ("es", "Español")];

    /// <summary>Idioma em uso: "pt-BR", "en" ou "es".</summary>
    public static string Lang { get; private set; } = "pt-BR";
    public static bool Active => Lang != "pt-BR";

    static readonly Dictionary<string, string> Exact = new(StringComparer.Ordinal);
    static readonly Dictionary<string, List<(Regex Rx, string To)>> ByFirstWord = new(StringComparer.Ordinal);
    static readonly List<(Regex Rx, string To)> Leading = [];
    static readonly ConcurrentDictionary<string, string> Cache = new(StringComparer.Ordinal);
    static readonly Regex Spaces = new(@"\s+", RegexOptions.Compiled);
    static readonly Regex NewSentence = new(@"[.!?]\s+[A-ZÀ-Ú•]", RegexOptions.Compiled);
    static readonly Regex Placeholder = new(@"\{(\d+)\}", RegexOptions.Compiled);

    public static string Resolve(string setting)
    {
        if (setting is "pt-BR" or "en" or "es") return setting;
        return CultureInfo.InstalledUICulture.TwoLetterISOLanguageName switch { "pt" => "pt-BR", "es" => "es", _ => "en" };
    }

    public static CultureInfo Culture => Lang switch { "en" => new CultureInfo("en-US"), "es" => new CultureInfo("es-ES"), _ => new CultureInfo("pt-BR") };

    public static void Init(string setting)
    {
        Lang = Resolve(setting);
        if (!Active) return;
        try
        {
            using var s = typeof(Loc).Assembly.GetManifestResourceStream($"Zelo.Lang.{Lang}.json");
            if (s == null) { Lang = "pt-BR"; return; }
            var dict = JsonSerializer.Deserialize<Dictionary<string, string>>(s) ?? [];
            // O modelo com mais texto fixo é tentado antes: "Disco {0}" não pode engolir "Disco {0} com só {1} livre".
            foreach (var (from, to) in dict.OrderByDescending(x => Placeholder.Replace(x.Key, "").Length))
            {
                if (string.IsNullOrWhiteSpace(to)) continue;
                var key = Norm(from);
                if (!Placeholder.IsMatch(key)) { Exact[key] = to; continue; }
                // Modelos genéricos demais ("{0} de {1}") pegariam nomes de pastas e aparelhos; ficam de fora.
                int letters = Placeholder.Replace(key, "").Count(char.IsLetter);
                if (letters < 3 || (key.StartsWith('{') && letters < 7)) continue;
                // "CPU a {0} °C agora" vira ^CPU a (.+?) °C agora$, e {0} na tradução recebe o valor.
                var pattern = "^" + Placeholder.Replace(Regex.Escape(key).Replace(@"\{", "{"), m => $"(?<p{m.Groups[1].Value}>.+?)") + "$";
                var rx = new Regex(pattern, RegexOptions.Compiled | RegexOptions.Singleline);
                var first = FirstWord(key);
                if (first == null) Leading.Add((rx, to));
                else
                {
                    if (!ByFirstWord.TryGetValue(first, out var l)) ByFirstWord[first] = l = [];
                    l.Add((rx, to));
                }
            }
        }
        catch (Exception e) { Log.Write("Tradução: " + e.Message); Lang = "pt-BR"; }
    }

    static string Norm(string s) => Spaces.Replace(s, " ").Trim();

    /// <summary>Primeira palavra antes de qualquer valor ({0}); null se o texto começa com um valor.</summary>
    static string? FirstWord(string s)
    {
        if (s.StartsWith('{')) return null;
        int end = s.IndexOfAny([' ', '{']);
        return end < 0 ? s : s[..end];
    }

    /// <summary>Traduz um texto em português. Devolve o próprio texto se não houver tradução.</summary>
    public static string T(string? pt)
    {
        if (!Active || string.IsNullOrEmpty(pt)) return pt ?? "";
        if (Cache.TryGetValue(pt, out var hit)) return hit;
        var key = Norm(pt);
        string result = pt;
        if ((Lookup(key, false) ?? BySentence(key) ?? Lookup(key)) is { } found)
            // o espaço das pontas separa partes da mesma linha ("O que faz: " + texto)
            result = pt[..(pt.Length - pt.TrimStart().Length)] + found.Trim() + pt[pt.TrimEnd().Length..];
        if (Cache.Count < 50_000) Cache[pt] = result;
        return result;
    }

    /// <summary>Procura o texto inteiro. Sem "frases", um modelo curto não engole a frase seguinte como se fosse valor.</summary>
    static string? Lookup(string key, bool frases = true)
    {
        if (key.Length == 0 || !key.Any(char.IsLetter)) return null;
        if (Exact.TryGetValue(key, out var e)) return e;
        string? first = FirstWord(key);
        if (first != null && ByFirstWord.TryGetValue(first, out var list) && Try(list, key, frases) is { } a) return a;
        return Try(Leading, key, frases);
    }

    static string? Try(List<(Regex Rx, string To)> list, string key, bool frases)
    {
        foreach (var (rx, to) in list)
        {
            var m = rx.Match(key);
            if (!m.Success || (!frases && m.Groups.Values.Skip(1).Any(g => NewSentence.IsMatch(g.Value)))) continue;
            // Os valores também passam pela tradução ("Atenção" dentro de uma frase, por exemplo).
            return Placeholder.Replace(to, p => m.Groups["p" + p.Groups[1].Value] is { Success: true } g ? (Lookup(g.Value) ?? g.Value) : p.Value);
        }
        return null;
    }

    /// <summary>Frases montadas por partes ("Feito. " + "Reinicie o PC.") são traduzidas frase por frase.</summary>
    static string? BySentence(string key)
    {
        var parts = Regex.Split(key, @"(?<=[.!?:])\s+(?=[A-ZÀ-Ú\d""(•])");
        if (parts.Length < 2) return null;
        bool any = false;
        var outp = parts.Select(p => { var t = Lookup(p); any |= t != null; return t ?? p; }).ToList();
        return any ? string.Join(" ", outp) : null;
    }

    // ---------- Troca automática nas telas ----------

    static readonly DependencyProperty HookedProperty = DependencyProperty.RegisterAttached("Hooked", typeof(bool), typeof(Loc));

    /// <summary>
    /// Liga a tradução de todo TextBlock e título de janela que aparecer. Usa o SizeChanged, que todo elemento
    /// recebe ao ser desenhado pela primeira vez (o Loaded não chega a manipuladores de classe).
    /// </summary>
    public static void Install()
    {
        if (!Active) return;
        EventManager.RegisterClassHandler(typeof(TextBlock), FrameworkElement.SizeChangedEvent, new SizeChangedEventHandler((s, _) => OnTextBlock(s)), true);
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.SizeChangedEvent, new SizeChangedEventHandler((s, _) =>
        {
            if (s is Window w && !(bool)w.GetValue(HookedProperty)) Apply(w, Window.TitleProperty);
        }), true);
        // Nome lido pelo leitor de tela (Narrador, NVDA) e dica do mouse: traduzidos na primeira vez que o elemento aparece.
        EventManager.RegisterClassHandler(typeof(FrameworkElement), FrameworkElement.SizeChangedEvent, new SizeChangedEventHandler((s, _) =>
        {
            if (s is not FrameworkElement fe || (bool)fe.GetValue(NamedProperty)) return;
            fe.SetValue(NamedProperty, true);
            Translate(fe, System.Windows.Automation.AutomationProperties.NameProperty);
            Translate(fe, System.Windows.Automation.AutomationProperties.HelpTextProperty);
            if (fe.ToolTip is string) Translate(fe, FrameworkElement.ToolTipProperty);
        }), true);
    }

    static readonly DependencyProperty NamedProperty = DependencyProperty.RegisterAttached("Named", typeof(bool), typeof(Loc));

    static void OnTextBlock(object sender)
    {
        if (sender is not TextBlock tb) return;
        if (tb.Inlines.Count > 1)
        {
            // Texto com várias partes (negrito, quebras de linha): cada Run é traduzido sozinho.
            foreach (var run in Runs(tb.Inlines).ToList()) if (!(bool)run.GetValue(HookedProperty)) Apply(run, Run.TextProperty);
            return;
        }
        if (!(bool)tb.GetValue(HookedProperty)) Apply(tb, TextBlock.TextProperty);
    }

    static IEnumerable<Run> Runs(InlineCollection inlines)
    {
        foreach (var i in inlines)
        {
            if (i is Run r) yield return r;
            else if (i is Span sp) foreach (var x in Runs(sp.Inlines)) yield return x;
        }
    }

    /// <summary>
    /// Traduz agora e a cada mudança. SetCurrentValue troca o que aparece sem desligar a ligação (binding),
    /// então valores que mudam (status, tabelas) continuam atualizando e são traduzidos de novo.
    /// </summary>
    static void Apply(DependencyObject o, DependencyProperty p)
    {
        Translate(o, p);
        if ((bool)o.GetValue(HookedProperty)) return;
        o.SetValue(HookedProperty, true);
        DependencyPropertyDescriptor.FromProperty(p, o.GetType()).AddValueChanged(o, (_, _) => Translate(o, p));
    }

    static void Translate(DependencyObject o, DependencyProperty p)
    {
        if (o.GetValue(p) is not string s || s.Length == 0) return;
        var t = T(s);
        if (!ReferenceEquals(t, s) && t != s) o.SetCurrentValue(p, t);
    }
}
