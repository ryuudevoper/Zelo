using System.Net;
using System.Text;
using Zelo.Core;

namespace Zelo.Services;

/// <summary>Relatório em HTML para guardar ou mandar para quem vai ajudar. Fica só no PC; nada é enviado.</summary>
public static class Report
{
    public static string Html(List<InfoSection> inventory, List<Finding>? findings)
    {
        static string E(string s) => WebUtility.HtmlEncode(s);
        var sb = new StringBuilder();
        sb.Append("""
            <!DOCTYPE html><html lang="pt-BR"><head><meta charset="utf-8"><title>Relatório do PC · Zelo</title>
            <style>
            body{font-family:Segoe UI,system-ui,sans-serif;background:#0f1115;color:#e8eaf0;max-width:960px;margin:32px auto;padding:0 16px;line-height:1.45}
            h1{margin-bottom:0}.sub{color:#a2aaba}section{background:#171a21;border:1px solid #2c3240;border-radius:10px;padding:14px 18px;margin:14px 0}
            h2{font-size:16px;margin:0 0 8px}table{border-collapse:collapse;width:100%}td{padding:4px 8px;border-top:1px solid #2c3240;vertical-align:top}
            td:first-child{color:#a2aaba;width:32%}.lvl{font-weight:600}
            </style></head><body>
            """);
        sb.Append($"<h1>Relatório do PC</h1><p class=\"sub\">{E(Environment.MachineName)} · gerado em {DateTime.Now:dd/MM/yyyy HH:mm} pelo Zelo {Ui.Version}</p>");
        if (findings is { Count: > 0 })
        {
            sb.Append("<section><h2>Saúde</h2><table>");
            foreach (var f in findings)
                sb.Append($"<tr><td class=\"lvl\">{E(f.LevelText)} · {E(f.Area)}</td><td><b>{E(f.Title)}</b><br>{E(f.Detail)} {E(f.Advice)}</td></tr>");
            sb.Append("</table></section>");
        }
        foreach (var s in inventory)
        {
            sb.Append($"<section><h2>{E(s.Title)}</h2><table>");
            foreach (var i in s.Items) sb.Append($"<tr><td>{E(i.Label)}</td><td>{E(i.Value)}</td></tr>");
            sb.Append("</table></section>");
        }
        sb.Append("</body></html>");
        return sb.ToString();
    }
}
