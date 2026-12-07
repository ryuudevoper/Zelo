using System.Management;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Zelo.Core;

namespace Zelo.Services;

public class RestorePointRow : Pick
{
    public int Sequence { get; init; }
    public required string Description { get; init; }
    public DateTime Created { get; init; }
    public string CreatedText => Created.ToString("dd/MM/yyyy HH:mm");
    public string AgeText => Fmt.Ago(Created);
    public int Type { get; init; }
    public string TypeText => Type switch
    {
        0 => "Instalação de programa",
        1 => "Remoção de programa",
        10 => "Instalação de driver",
        12 => "Mudança de configuração",
        13 => "Operação cancelada",
        _ => "Outro",
    };
}

/// <summary>Pontos de restauração do Windows: ver, criar e apagar os antigos.</summary>
public static class RestorePoints
{
    public static List<RestorePointRow> List() =>
        Sys.Wmi("SELECT SequenceNumber,Description,CreationTime,RestorePointType FROM SystemRestore", @"root\default")
            .Select(r => new RestorePointRow
            {
                Sequence = (int)r.L("SequenceNumber"),
                Description = r.S("Description"),
                Created = r.D("CreationTime"),
                Type = (int)r.L("RestorePointType"),
            })
            .OrderByDescending(r => r.Created).ToList();

    /// <summary>Espaço reservado e usado pelas cópias de sombra (onde os pontos ficam guardados).</summary>
    public static async Task<string> Storage()
    {
        var (code, o) = await Sys.Run("vssadmin.exe", "list shadowstorage", 20_000);
        if (code != 0) return "Não foi possível ler o espaço usado (precisa de administrador).";
        // Três linhas com tamanho: usado, alocado e máximo (o texto muda com o idioma do Windows).
        var sizes = Regex.Matches(o, @":\s*([\d.,]+\s*[KMGT]?B)\s*\((\d+)%\)").Select(m => $"{m.Groups[1].Value} ({m.Groups[2].Value}%)").ToList();
        return sizes.Count >= 3
            ? $"Usado: {sizes[0]} · Reservado: {sizes[1]} · Máximo permitido: {sizes[2]} do disco"
            : "Nenhum espaço reservado para pontos de restauração (a Proteção do Sistema pode estar desligada).";
    }

    public static Task<string?> Create(string description) => Task.Run<string?>(() =>
    {
        try
        {
            using var c = new ManagementClass(@"\\.\root\default", "SystemRestore", null);
            int code = Convert.ToInt32(c.InvokeMethod("CreateRestorePoint", [description, 12, 100]));
            Log.Write($"Ponto de restauração pedido: {description} (código {code})");
            return code == 0 ? null : $"O Windows recusou (código {code}). A Proteção do Sistema pode estar desligada no disco C:.";
        }
        catch (Exception e) { return e.Message; }
    });

    [DllImport("srclient.dll")] static extern int SRRemoveRestorePoint(int sequence);

    public static bool Delete(RestorePointRow r)
    {
        int code = SRRemoveRestorePoint(r.Sequence);
        Log.Write($"Ponto de restauração apagado: {r.Sequence} \"{r.Description}\" de {r.CreatedText} (código {code})");
        return code == 0;
    }
}
