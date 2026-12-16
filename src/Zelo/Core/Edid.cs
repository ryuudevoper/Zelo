using Microsoft.Win32;

namespace Zelo.Core;

/// <summary>
/// Resolução nativa do monitor, lida do EDID (os dados que o próprio monitor manda para o PC).
/// Não dá para usar a maior resolução da lista do Windows: com VSR (AMD) ou DSR (NVIDIA) ligados,
/// a lista ganha resoluções maiores que a do painel.
/// </summary>
public static class Edid
{
    /// <summary>Resolução preferida (a do painel), do primeiro bloco de tempo detalhado do EDID.</summary>
    public static (int W, int H)? Preferred(byte[] edid)
    {
        if (edid.Length < 128 || edid[0] != 0x00 || edid[1] != 0xFF) return null;
        int pixelClock = edid[54] | edid[55] << 8;
        if (pixelClock == 0) return null; // o primeiro bloco não é de tempo
        int w = edid[56] | (edid[58] & 0xF0) << 4;
        int h = edid[59] | (edid[61] & 0xF0) << 4;
        return w > 0 && h > 0 ? (w, h) : null;
    }

    /// <summary>
    /// Lê o EDID pelo caminho do monitor (ex.: \\?\DISPLAY#GSM5B7F#5&amp;2a7b5e0&amp;0&amp;UID4353#{e6f07b5f-...}).
    /// </summary>
    public static (int W, int H)? ForInterface(string interfaceName)
    {
        var parts = interfaceName.Split('#');
        if (parts.Length < 3) return null;
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Enum\DISPLAY\{parts[1]}\{parts[2]}\Device Parameters");
            return key?.GetValue("EDID") is byte[] e ? Preferred(e) : null;
        }
        catch { return null; }
    }
}
