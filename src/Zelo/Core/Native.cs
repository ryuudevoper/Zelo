using System.Runtime.InteropServices;

namespace Zelo.Core;

/// <summary>Chamadas diretas ao Windows que o .NET não oferece pronto.</summary>
public static class Native
{
    // ---------- Memória ----------

    [StructLayout(LayoutKind.Sequential)]
    public class MemoryStatus
    {
        public uint dwLength = (uint)Marshal.SizeOf<MemoryStatus>();
        public uint dwMemoryLoad;
        public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GlobalMemoryStatusEx([In, Out] MemoryStatus m);

    // ---------- Lixeira ----------

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SHFILEOPSTRUCT
    {
        public IntPtr hwnd;
        public uint wFunc;
        public string pFrom;
        public string? pTo;
        public ushort fFlags;
        [MarshalAs(UnmanagedType.Bool)] public bool fAnyOperationsAborted;
        public IntPtr hNameMappings;
        public string? lpszProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHFileOperation(ref SHFILEOPSTRUCT op);

    const uint FO_DELETE = 3;
    const ushort FOF_SILENT = 0x4, FOF_NOCONFIRMATION = 0x10, FOF_ALLOWUNDO = 0x40, FOF_NOERRORUI = 0x400, FOF_WANTNUKEWARNING = 0x4000;

    /// <summary>
    /// Manda arquivo ou pasta para a Lixeira. Se for grande demais para a Lixeira,
    /// o próprio Windows avisa antes de apagar de vez (FOF_WANTNUKEWARNING).
    /// </summary>
    public static bool ToRecycleBin(string path)
    {
        var op = new SHFILEOPSTRUCT
        {
            wFunc = FO_DELETE,
            pFrom = path + "\0\0",
            fFlags = FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_SILENT | FOF_NOERRORUI | FOF_WANTNUKEWARNING,
        };
        int r = SHFileOperation(ref op);
        return r == 0 && !op.fAnyOperationsAborted;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct SHQUERYRBINFO { public int cbSize; public long i64Size; public long i64NumItems; }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHQueryRecycleBin(string? root, ref SHQUERYRBINFO info);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHEmptyRecycleBin(IntPtr hwnd, string? root, uint flags);

    public static (long Bytes, long Items) RecycleBinSize()
    {
        var info = new SHQUERYRBINFO { cbSize = Marshal.SizeOf<SHQUERYRBINFO>() };
        return SHQueryRecycleBin(null, ref info) == 0 ? (info.i64Size, info.i64NumItems) : (0, 0);
    }

    public static void EmptyRecycleBin() => SHEmptyRecycleBin(IntPtr.Zero, null, 0x1 | 0x2 | 0x4);

    // ---------- Mouse ----------

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool SystemParametersInfo(uint action, uint param, int[] vparam, uint winIni);

    /// <summary>Aplica na hora a aceleração do mouse (sem precisar sair e entrar).</summary>
    public static void ApplyMouse(int threshold1, int threshold2, int speed) =>
        SystemParametersInfo(0x0004 /*SPI_SETMOUSE*/, 0, [threshold1, threshold2, speed], 0x1 | 0x2);

    // ---------- Monitores ----------

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DISPLAY_DEVICE
    {
        public int cb;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
        public int StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public int dmFields;
        public int dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
        public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern bool EnumDisplayDevices(string? device, uint index, ref DISPLAY_DEVICE dd, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern bool EnumDisplaySettings(string device, int mode, ref DEVMODE dm);

    public record DisplayMode(string Monitor, int Width, int Height, int Hz, int MaxHz, string Adapter = "", int NativeWidth = 0, int NativeHeight = 0);

    /// <summary>Para cada monitor ligado: taxa atual e a maior taxa disponível na mesma resolução.</summary>
    public static List<DisplayMode> Displays()
    {
        var list = new List<DisplayMode>();
        var dd = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
        for (uint i = 0; EnumDisplayDevices(null, i, ref dd, 0); i++, dd.cb = Marshal.SizeOf<DISPLAY_DEVICE>())
        {
            if ((dd.StateFlags & 1) == 0) continue; // não está na área de trabalho
            var cur = new DEVMODE { dmSize = (short)Marshal.SizeOf<DEVMODE>() };
            if (!EnumDisplaySettings(dd.DeviceName, -1, ref cur)) continue;

            int max = cur.dmDisplayFrequency;
            var m = new DEVMODE { dmSize = (short)Marshal.SizeOf<DEVMODE>() };
            for (int j = 0; EnumDisplaySettings(dd.DeviceName, j, ref m); j++)
                if (m.dmPelsWidth == cur.dmPelsWidth && m.dmPelsHeight == cur.dmPelsHeight && m.dmDisplayFrequency > max)
                    max = m.dmDisplayFrequency;

            var mon = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
            string name = EnumDisplayDevices(dd.DeviceName, 0, ref mon, 0) ? mon.DeviceString : dd.DeviceName;
            // caminho do monitor (EDD_GET_DEVICE_INTERFACE_NAME) para achar o EDID no registro
            var iface = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
            var native = EnumDisplayDevices(dd.DeviceName, 0, ref iface, 1) ? Edid.ForInterface(iface.DeviceID) : null;
            list.Add(new DisplayMode(name, cur.dmPelsWidth, cur.dmPelsHeight, cur.dmDisplayFrequency, max, dd.DeviceString,
                native?.W ?? 0, native?.H ?? 0));
        }
        return list;
    }

    // ---------- Conexão PCI Express de um dispositivo ----------

    [StructLayout(LayoutKind.Sequential)]
    struct DEVPROPKEY { public Guid fmtid; public uint pid; }

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    static extern int CM_Locate_DevNodeW(out uint devInst, string deviceId, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    static extern int CM_Get_DevNode_PropertyW(uint devInst, ref DEVPROPKEY key, out uint type, byte[]? buffer, ref uint size, uint flags);

    static readonly Guid PciKeys = new("3ab22e31-8264-4b4e-9af5-a8d2d8e33e62");
    static readonly Guid DeviceKeys = new("4340a6c5-93fa-4706-972c-7b648008a5a7");

    static byte[]? Prop(uint dev, Guid fmtid, uint pid)
    {
        var key = new DEVPROPKEY { fmtid = fmtid, pid = pid };
        uint size = 0;
        CM_Get_DevNode_PropertyW(dev, ref key, out _, null, ref size, 0);
        if (size == 0) return null;
        var buf = new byte[size];
        return CM_Get_DevNode_PropertyW(dev, ref key, out _, buf, ref size, 0) == 0 ? buf : null;
    }

    static int? PropInt(uint dev, Guid fmtid, uint pid) => Prop(dev, fmtid, pid) is { Length: >= 4 } b ? BitConverter.ToInt32(b, 0) : null;
    static string PropText(uint dev, Guid fmtid, uint pid) => Prop(dev, fmtid, pid) is { } b ? System.Text.Encoding.Unicode.GetString(b).TrimEnd('\0') : "";

    /// <summary>
    /// Largura (linhas) e geração atuais e máximas do PCI Express. BehindOwnSwitch: o dispositivo logo acima é do
    /// mesmo fabricante, ou seja, um comutador PCIe dentro da própria placa (AMD Radeon recentes, Intel Arc); aí os
    /// números são da ligação interna, não do slot.
    /// </summary>
    public record PciLink(int Width, int MaxWidth, int Gen, int MaxGen, bool BehindOwnSwitch);

    static string Vendor(string pnpId)
    {
        int i = pnpId.IndexOf("VEN_", StringComparison.OrdinalIgnoreCase);
        return i >= 0 && pnpId.Length >= i + 8 ? pnpId.Substring(i + 4, 4).ToUpperInvariant() : "";
    }

    public static PciLink? PciLinkOf(string pnpDeviceId)
    {
        if (CM_Locate_DevNodeW(out uint dev, pnpDeviceId, 0) != 0) return null;
        // DEVPKEY_PciDevice_CurrentLinkSpeed (9), CurrentLinkWidth (10), MaxLinkSpeed (11), MaxLinkWidth (12)
        int? gen = PropInt(dev, PciKeys, 9), width = PropInt(dev, PciKeys, 10), maxGen = PropInt(dev, PciKeys, 11), maxWidth = PropInt(dev, PciKeys, 12);
        if (width is not > 0 || maxWidth is not > 0) return null;
        string parentId = PropText(dev, DeviceKeys, 8); // DEVPKEY_Device_Parent
        bool own = Vendor(parentId).Length > 0 && Vendor(parentId) == Vendor(pnpDeviceId);
        return new PciLink(width.Value, maxWidth.Value, gen ?? 0, maxGen ?? 0, own);
    }
}
