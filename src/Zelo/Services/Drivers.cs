using Zelo.Core;

namespace Zelo.Services;

public class DriverRow
{
    public required string Device { get; init; }
    public string Class { get; init; } = "";
    public string Provider { get; init; } = "";
    public string Version { get; init; } = "";
    public DateTime Date { get; init; }
    public string DateText => Fmt.Date(Date);
    public string AgeText => Fmt.Ago(Date);
    public bool Signed { get; init; }
    public string SignedText => Signed ? "Sim" : "Não";
    public string Inf { get; init; } = "";
    public bool IsMicrosoft => Provider.Contains("Microsoft", StringComparison.OrdinalIgnoreCase);
}

public record ProblemDevice(string Name, string Class, int Code, string Meaning, string Advice);

public class WuUpdate : Pick
{
    public required string Title { get; init; }
    public string Class { get; init; } = "";
    public string Maker { get; init; } = "";
    public DateTime Date { get; init; }
    public string DateText => Fmt.Date(Date);
    public long Size { get; init; }
    public string SizeText => Size > 0 ? Fmt.Bytes(Size) : "—";
    internal object Raw { get; init; } = null!;
}

/// <summary>Drivers instalados, dispositivos com problema e atualizações de driver pelo Windows Update.</summary>
public static class Drivers
{
    public static List<DriverRow> Installed() =>
        Sys.Wmi("SELECT DeviceName,DeviceClass,DriverProviderName,DriverVersion,DriverDate,IsSigned,InfName FROM Win32_PnPSignedDriver")
            .Where(d => d.S("DeviceName").Length > 0 && d.S("DriverVersion").Length > 0)
            .Select(d => new DriverRow
            {
                Device = d.S("DeviceName"),
                Class = d.S("DeviceClass"),
                Provider = d.S("DriverProviderName"),
                Version = d.S("DriverVersion"),
                Date = d.D("DriverDate"),
                Signed = d.S("IsSigned").Equals("True", StringComparison.OrdinalIgnoreCase),
                Inf = d.S("InfName"),
            })
            .OrderBy(d => d.Class).ThenBy(d => d.Device)
            .ToList();

    public static List<ProblemDevice> Problems() =>
        Sys.Wmi("SELECT Name,PNPClass,ConfigManagerErrorCode FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0")
            .Select(d => (Name: d.S("Name"), Cls: d.S("PNPClass"), Code: (int)d.L("ConfigManagerErrorCode")))
            .Where(d => d.Code != 45) // 45 = aparelho desconectado no momento (normal para pendrive, fone etc.)
            .Select(d =>
            {
                var (meaning, advice) = Explain(d.Code);
                return new ProblemDevice(d.Name.Length > 0 ? d.Name : "Dispositivo desconhecido", d.Cls, d.Code, meaning, advice);
            })
            .ToList();

    /// <summary>Tradução dos códigos do Gerenciador de Dispositivos para algo que dá para entender.</summary>
    public static (string Meaning, string Advice) Explain(int code) => code switch
    {
        1 or 3 => ("Driver configurado errado ou corrompido", "Desinstale o dispositivo no Gerenciador de Dispositivos e reinicie; depois instale o driver do fabricante."),
        10 => ("O dispositivo não conseguiu iniciar", "Atualize o driver. Se for USB, troque de porta."),
        12 => ("Conflito de recursos", "Atualize a BIOS e os drivers do chipset."),
        14 or 21 => ("Precisa reiniciar", "Reinicie o PC."),
        18 => ("O driver precisa ser reinstalado", "Reinstale o driver do fabricante."),
        19 => ("Informação de configuração danificada no registro", "Desinstale o dispositivo e reinicie."),
        22 => ("Desativado", "Foi desativado manualmente. Reative no Gerenciador de Dispositivos se precisar."),
        24 => ("Não está presente ou não funciona direito", "Confira se está bem conectado."),
        28 => ("Sem driver instalado", "Procure o driver no Windows Update (aba ao lado) ou no site do fabricante da placa-mãe/notebook."),
        31 => ("O Windows não conseguiu carregar o driver", "Atualize ou reinstale o driver."),
        39 => ("Driver corrompido ou ausente", "Reinstale o driver."),
        43 => ("O Windows parou o dispositivo porque ele relatou problema", "Comum em placa de vídeo e USB: atualize o driver; se continuar, pode ser defeito físico."),
        52 => ("Assinatura do driver não confere", "Use o driver oficial e assinado do fabricante."),
        _ => ($"Código {code}", "Abra o Gerenciador de Dispositivos para ver os detalhes."),
    };

    /// <summary>Procura drivers no Windows Update (mesmo catálogo das "atualizações opcionais").</summary>
    public static Task<List<WuUpdate>> SearchUpdates() => Task.Run(() =>
    {
        dynamic session = NewSession();
        dynamic searcher = session.CreateUpdateSearcher();
        dynamic result = searcher.Search("IsInstalled=0 and Type='Driver' and IsHidden=0");
        var list = new List<WuUpdate>();
        foreach (dynamic u in result.Updates)
        {
            DateTime date = DateTime.MinValue;
            try { date = u.DriverVerDate; } catch { }
            long size = 0;
            try { size = (long)(decimal)u.MaxDownloadSize; } catch { }
            list.Add(new WuUpdate
            {
                Title = u.Title,
                Class = Try(() => (string)u.DriverClass),
                Maker = Try(() => (string)u.DriverManufacturer),
                Date = date,
                Size = size,
                Raw = u,
            });
        }
        return list;
    });

    /// <summary>Baixa e instala as atualizações escolhidas. Devolve se precisa reiniciar.</summary>
    public static Task<(bool Reboot, string Summary)> InstallUpdates(IReadOnlyList<WuUpdate> items, IProgress<string> progress) => Task.Run(() =>
    {
        dynamic session = NewSession();
        dynamic coll = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.UpdateColl")!)!;
        foreach (var i in items)
        {
            dynamic u = i.Raw;
            if (!(bool)u.EulaAccepted) u.AcceptEula();
            coll.Add(u);
        }
        progress.Report("Baixando drivers…");
        dynamic dl = session.CreateUpdateDownloader();
        dl.Updates = coll;
        dl.Download();
        progress.Report("Instalando drivers…");
        dynamic inst = session.CreateUpdateInstaller();
        inst.Updates = coll;
        dynamic r = inst.Install();
        int ok = 0;
        for (int k = 0; k < items.Count; k++)
            if ((int)r.GetUpdateResult(k).ResultCode == 2) ok++;
        Log.Write($"Drivers instalados pelo Windows Update: {ok} de {items.Count} ({string.Join("; ", items.Select(i => i.Title))})");
        return ((bool)r.RebootRequired, $"{ok} de {items.Count} instalado(s) com sucesso.");
    });

    static dynamic NewSession()
    {
        var t = Type.GetTypeFromProgID("Microsoft.Update.Session") ?? throw new InvalidOperationException("Windows Update indisponível.");
        dynamic s = Activator.CreateInstance(t)!;
        s.ClientApplicationID = "Zelo";
        return s;
    }

    static string Try(Func<string> f) { try { return f() ?? ""; } catch { return ""; } }

    /// <summary>Exporta todos os drivers de terceiros (cópia de segurança antes de mexer).</summary>
    public static Task<(int Code, string Output)> Backup(string folder) =>
        Sys.Run("pnputil.exe", $"/export-driver * \"{folder}\"");

    public static (string Name, string Url) VendorPage(string vendor) => vendor switch
    {
        "NVIDIA" => ("Drivers NVIDIA", "https://www.nvidia.com/pt-br/drivers/"),
        "AMD" => ("Drivers AMD", "https://www.amd.com/pt/support/download/drivers.html"),
        "Intel" => ("Assistente de Driver Intel", "https://www.intel.com.br/content/www/br/pt/support/detect.html"),
        _ => ("Windows Update", "ms-settings:windowsupdate-optionalupdates"),
    };
}
