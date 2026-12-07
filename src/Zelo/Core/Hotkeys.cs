using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace Zelo.Core;

/// <summary>
/// Atalhos globais (funcionam com o jogo em primeiro plano). Ficam salvos nas configurações
/// como texto, por exemplo "Ctrl+Alt+O", e podem ser trocados na página Jogos e FPS.
/// </summary>
public static class Hotkeys
{
    public const int OverlayId = 1, RecordId = 2;

    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);

    const uint MOD_ALT = 0x1, MOD_CONTROL = 0x2, MOD_SHIFT = 0x4, MOD_WIN = 0x8, MOD_NOREPEAT = 0x4000;

    static IntPtr _hwnd;
    static readonly Dictionary<int, Action> Actions = new();

    public static void Attach(Window w, Action overlay, Action record)
    {
        _hwnd = new WindowInteropHelper(w).Handle;
        Actions[OverlayId] = overlay;
        Actions[RecordId] = record;
        HwndSource.FromHwnd(_hwnd)?.AddHook((IntPtr hwnd, int msg, IntPtr wp, IntPtr lp, ref bool handled) =>
        {
            if (msg == 0x0312 && Actions.TryGetValue(wp.ToInt32(), out var a)) { a(); handled = true; } // WM_HOTKEY
            return IntPtr.Zero;
        });
        Apply();
    }

    /// <summary>Registra os atalhos das configurações. Devolve a mensagem de erro, se algum estiver em uso.</summary>
    public static string? Apply()
    {
        if (_hwnd == IntPtr.Zero) return null;
        var s = AppSettings.Current;
        var errors = new List<string>();
        foreach (var (id, text) in new[] { (OverlayId, s.OverlayHotkey), (RecordId, s.RecordHotkey) })
        {
            UnregisterHotKey(_hwnd, id);
            if (string.IsNullOrWhiteSpace(text)) continue;
            if (!TryParse(text, out var mods, out var vk) || !RegisterHotKey(_hwnd, id, mods | MOD_NOREPEAT, vk))
                errors.Add(text);
        }
        if (errors.Count == 0) return null;
        var msg = $"Atalho já usado por outro programa: {string.Join(", ", errors)}. Escolha outra combinação.";
        Log.Write(msg);
        return msg;
    }

    public static bool TryParse(string text, out uint mods, out uint vk)
    {
        mods = 0; vk = 0;
        foreach (var part in text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            switch (part.ToLowerInvariant())
            {
                case "ctrl": mods |= MOD_CONTROL; break;
                case "alt": mods |= MOD_ALT; break;
                case "shift": mods |= MOD_SHIFT; break;
                case "win": mods |= MOD_WIN; break;
                default:
                    var name = part.Length == 1 && char.IsDigit(part[0]) ? "D" + part : part;
                    if (!Enum.TryParse<Key>(name, true, out var key)) return false;
                    vk = (uint)KeyInterop.VirtualKeyFromKey(key);
                    break;
            }
        }
        return vk != 0;
    }

    /// <summary>Monta o texto a partir do que foi apertado. Null se a combinação não serve.</summary>
    public static string? Format(ModifierKeys m, Key k)
    {
        if (k is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift
            or Key.LWin or Key.RWin or Key.None or Key.System) return null;
        bool fkey = k >= Key.F1 && k <= Key.F24;
        if (m == ModifierKeys.None && !fkey) return null; // só letra sem Ctrl/Alt atrapalharia a digitação
        var parts = new List<string>();
        if (m.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (m.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (m.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (m.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        var name = k.ToString();
        if (name.Length == 2 && name[0] == 'D' && char.IsDigit(name[1])) name = name[1..];
        parts.Add(name);
        return string.Join("+", parts);
    }
}
