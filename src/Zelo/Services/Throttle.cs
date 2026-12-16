using Zelo.Core;

namespace Zelo.Services;

/// <summary>Uma medida do freio do processador: o limite de desempenho do Windows e a temperatura naquele momento.</summary>
public record ThrottleSample(int LimitPct, float? CpuTemp);

/// <summary>
/// Por que o processador perde desempenho sob carga. O Windows informa o "limite de desempenho"
/// (100% = sem freio; menos que isso = o processador está sendo segurado pelo plano de energia,
/// pelo limite de energia da placa ou pelo calor). Junto com a temperatura dá para dizer qual é o motivo provável.
/// Só faz sentido com o PC trabalhando pesado, por isso é medido durante o teste de estabilidade.
/// </summary>
public static class Throttle
{
    /// <summary>Temperatura a partir da qual o freio é atribuído ao calor.</summary>
    public const float HotTemp = 90;

    public static int? LimitNow()
    {
        var r = Sys.Wmi("SELECT PercentPerformanceLimit FROM Win32_PerfFormattedData_Counters_ProcessorInformation WHERE Name='_Total'").FirstOrDefault();
        return r == null ? null : (int)r.L("PercentPerformanceLimit");
    }

    /// <summary>Explica as medidas feitas com o processador em carga. Null quando não houve medida.</summary>
    public static string? Explain(IReadOnlyList<ThrottleSample> s)
    {
        if (s.Count == 0) return null;
        int min = s.Min(x => x.LimitPct);
        if (min >= 98) return "Sem freio: o processador manteve o desempenho normal o tempo todo.";
        var limited = s.Where(x => x.LimitPct < 98).ToList();
        int share = (int)Math.Round(100.0 * limited.Count / s.Count);
        bool hasTemp = limited.Any(x => x.CpuTemp != null);
        float hottest = limited.Where(x => x.CpuTemp != null).Select(x => x.CpuTemp!.Value).DefaultIfEmpty(0).Max();
        if (!hasTemp)
            return $"O processador foi freado (chegou a {min}% do desempenho normal, em {share}% do teste). Sem a leitura de temperatura do processador não dá para dizer se foi calor ou limite de energia; instale o driver PawnIO pela página Sensores para o Zelo ler a temperatura.";
        if (hottest >= HotTemp)
            return $"O processador foi freado pelo calor: chegou a {min}% do desempenho normal com {hottest:0} °C, em {share}% do teste. Limpe a poeira, confira o cooler e a pasta térmica.";
        return $"O processador foi freado por limite de energia, não pelo calor: chegou a {min}% do desempenho normal a {hottest:0} °C, em {share}% do teste. Confira o plano de energia do Windows (página Energia e bateria), se o notebook está na tomada e os limites de energia da placa-mãe na BIOS.";
    }
}
