using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Zelo.Core;

namespace Zelo.Services;

/// <summary>Testes de periféricos: tela, teclado, mouse, som e microfone. Nada é gravado nem enviado.</summary>
public static class Testers
{
    static Window Base(string title, double w, double h)
    {
        var win = new Window
        {
            Title = title, Width = w, Height = h, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = Application.Current.MainWindow, Background = (Brush)Application.Current.FindResource("Bg"),
            Foreground = (Brush)Application.Current.FindResource("Text"), FontFamily = (FontFamily)Application.Current.FindResource("UiFont"),
            FontSize = 14, ResizeMode = ResizeMode.CanResize, ShowInTaskbar = false,
        };
        win.SourceInitialized += (_, _) => Chrome.DarkTitleBar(win);
        return win;
    }

    static TextBlock Hint(string s) => new() { Text = s, TextWrapping = TextWrapping.Wrap, Foreground = (Brush)Application.Current.FindResource("Muted"), Margin = new Thickness(0, 0, 0, 14) };

    // ---------- Tela ----------

    /// <summary>Tela cheia em cores sólidas, para achar pixels mortos ou presos e manchas de luz.</summary>
    public static void Screen()
    {
        var colors = new (Color C, string Name)[]
        {
            (Colors.Black, "Preto: procure pontos acesos (pixel preso) e vazamento de luz nas bordas"),
            (Colors.White, "Branco: procure pontos escuros (pixel morto) e manchas"),
            (Color.FromRgb(255, 0, 0), "Vermelho"), (Color.FromRgb(0, 255, 0), "Verde"), (Color.FromRgb(0, 0, 255), "Azul"),
            (Color.FromRgb(128, 128, 128), "Cinza: procure faixas e diferenças de brilho"),
        };
        int i = 0;
        var label = new TextBlock { FontSize = 16, Margin = new Thickness(24), Padding = new Thickness(12, 8, 12, 8), Background = new SolidColorBrush(Color.FromArgb(200, 20, 20, 24)), Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        var grid = new Grid();
        grid.Children.Add(label);
        var w = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, WindowState = WindowState.Maximized, Topmost = true, Content = grid, Cursor = Cursors.None };
        var hide = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        hide.Tick += (_, _) => { hide.Stop(); label.Visibility = Visibility.Collapsed; };
        void Show()
        {
            w.Background = new SolidColorBrush(colors[i].C);
            label.Text = $"{colors[i].Name}\nClique ou espaço: próxima cor · Esc: sair";
            label.Visibility = Visibility.Visible;
            hide.Stop(); hide.Start();
        }
        void Next(int d) { i = (i + d + colors.Length) % colors.Length; Show(); }
        w.MouseLeftButtonUp += (_, _) => Next(1);
        w.MouseRightButtonUp += (_, _) => Next(-1);
        w.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) w.Close();
            else if (e.Key is Key.Space or Key.Right or Key.Enter) Next(1);
            else if (e.Key is Key.Left or Key.Back) Next(-1);
        };
        Show();
        w.Show();
    }

    // ---------- Teclado ----------

    static readonly Dictionary<Key, string> Labels = new()
    {
        [Key.Escape] = "Esc", [Key.Back] = "Backspace", [Key.Tab] = "Tab", [Key.Return] = "Enter", [Key.Capital] = "Caps",
        [Key.LeftShift] = "Shift", [Key.RightShift] = "Shift dir.", [Key.LeftCtrl] = "Ctrl", [Key.RightCtrl] = "Ctrl dir.",
        [Key.LeftAlt] = "Alt", [Key.RightAlt] = "Alt Gr", [Key.LWin] = "Win", [Key.RWin] = "Win dir.", [Key.Apps] = "Menu",
        [Key.Space] = "Espaço", [Key.Oem3] = "'", [Key.OemMinus] = "-", [Key.OemPlus] = "=", [Key.Oem4] = "´", [Key.Oem6] = "[",
        [Key.Oem1] = "Ç", [Key.Oem7] = "~", [Key.Oem5] = "]", [Key.Oem102] = "\\", [Key.OemComma] = ",", [Key.OemPeriod] = ".",
        [Key.Oem2] = ";", [Key.AbntC1] = "/", [Key.Snapshot] = "PrtSc", [Key.Scroll] = "ScrLk", [Key.Pause] = "Pause",
        [Key.Insert] = "Ins", [Key.Home] = "Home", [Key.PageUp] = "PgUp", [Key.Delete] = "Del", [Key.End] = "End", [Key.PageDown] = "PgDn",
        [Key.Up] = "↑", [Key.Down] = "↓", [Key.Left] = "←", [Key.Right] = "→", [Key.NumLock] = "Num", [Key.Divide] = "Num /",
        [Key.Multiply] = "Num *", [Key.Subtract] = "Num -", [Key.Add] = "Num +", [Key.Decimal] = "Num ,", [Key.AbntC2] = "Num .",
    };

    static string LabelOf(Key k) =>
        Labels.TryGetValue(k, out var l) ? l :
        k is >= Key.D0 and <= Key.D9 ? ((int)(k - Key.D0)).ToString() :
        k is >= Key.NumPad0 and <= Key.NumPad9 ? "Num " + (int)(k - Key.NumPad0) : k.ToString();

    public static void Keyboard()
    {
        Key[][] rows =
        [
            [Key.Escape, Key.F1, Key.F2, Key.F3, Key.F4, Key.F5, Key.F6, Key.F7, Key.F8, Key.F9, Key.F10, Key.F11, Key.F12, Key.Snapshot, Key.Scroll, Key.Pause],
            [Key.Oem3, Key.D1, Key.D2, Key.D3, Key.D4, Key.D5, Key.D6, Key.D7, Key.D8, Key.D9, Key.D0, Key.OemMinus, Key.OemPlus, Key.Back, Key.Insert, Key.Home, Key.PageUp],
            [Key.Tab, Key.Q, Key.W, Key.E, Key.R, Key.T, Key.Y, Key.U, Key.I, Key.O, Key.P, Key.Oem4, Key.Oem6, Key.Return, Key.Delete, Key.End, Key.PageDown],
            [Key.Capital, Key.A, Key.S, Key.D, Key.F, Key.G, Key.H, Key.J, Key.K, Key.L, Key.Oem1, Key.Oem7, Key.Oem5],
            [Key.LeftShift, Key.Oem102, Key.Z, Key.X, Key.C, Key.V, Key.B, Key.N, Key.M, Key.OemComma, Key.OemPeriod, Key.Oem2, Key.AbntC1, Key.RightShift, Key.Up],
            [Key.LeftCtrl, Key.LWin, Key.LeftAlt, Key.Space, Key.RightAlt, Key.Apps, Key.RightCtrl, Key.Left, Key.Down, Key.Right],
            [Key.NumLock, Key.Divide, Key.Multiply, Key.Subtract, Key.NumPad7, Key.NumPad8, Key.NumPad9, Key.Add, Key.NumPad4, Key.NumPad5, Key.NumPad6, Key.NumPad1, Key.NumPad2, Key.NumPad3, Key.NumPad0, Key.Decimal],
        ];
        var tiles = new Dictionary<Key, Border>();
        var panel = new StackPanel();
        var faint = (Brush)Application.Current.FindResource("Panel2");
        var line = (Brush)Application.Current.FindResource("Line2");
        var done = new SolidColorBrush(Color.FromRgb(0x4A, 0x4E, 0x58));
        var down = new SolidColorBrush(Color.FromRgb(0xE6, 0xE7, 0xEA));
        Border Tile(Key k)
        {
            var t = new Border
            {
                MinWidth = k == Key.Space ? 240 : 46, Height = 38, Margin = new Thickness(0, 0, 5, 5), CornerRadius = new CornerRadius(6),
                Background = faint, BorderBrush = line, BorderThickness = new Thickness(1), Padding = new Thickness(6, 0, 6, 0),
                Child = new TextBlock { Text = LabelOf(k), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, FontSize = 12 },
            };
            tiles[k] = t;
            return t;
        }
        foreach (var r in rows)
        {
            var wp = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
            foreach (var k in r) wp.Children.Add(Tile(k));
            panel.Children.Add(wp);
        }
        var extra = new WrapPanel();
        var count = new TextBlock { FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 6) };
        var root = new StackPanel { Margin = new Thickness(24) };
        root.Children.Add(Hint("Pressione cada tecla. Ela fica clara enquanto está pressionada e cinza depois de testada. Teclas que não estão no desenho aparecem embaixo. A tecla Windows e algumas combinações o próprio Windows intercepta."));
        root.Children.Add(panel);
        root.Children.Add(count);
        root.Children.Add(extra);
        var w = Base("Teste de teclado", 1080, 560);
        w.Content = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var tested = new HashSet<Key>();
        void Mark(Key k, bool isDown)
        {
            if (k is Key.None or Key.ImeProcessed or Key.DeadCharProcessed) return;
            if (!tiles.TryGetValue(k, out var t)) { t = Tile(k); extra.Children.Add(t); }
            t.Background = isDown ? down : done;
            ((TextBlock)t.Child).Foreground = isDown ? Brushes.Black : (Brush)Application.Current.FindResource("Text");
            tested.Add(k);
            count.Text = $"{tested.Count} teclas testadas";
        }
        w.PreviewKeyDown += (_, e) => { Mark(e.Key == Key.System ? e.SystemKey : e.Key, true); e.Handled = true; };
        w.PreviewKeyUp += (_, e) => { Mark(e.Key == Key.System ? e.SystemKey : e.Key, false); e.Handled = true; };
        w.Show();
    }

    // ---------- Mouse ----------

    [StructLayout(LayoutKind.Sequential)]
    struct RAWINPUTDEVICE { public ushort UsagePage, Usage; public uint Flags; public IntPtr Target; }

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] devices, uint count, uint size);

    /// <summary>Taxa de atualização real do mouse (pela entrada bruta do Windows) e teste dos botões e da roda.</summary>
    public static void Mouse()
    {
        var rate = new TextBlock { FontSize = 30, FontWeight = FontWeights.SemiBold, Text = "— Hz" };
        var best = new TextBlock { Foreground = (Brush)Application.Current.FindResource("Muted"), Margin = new Thickness(0, 2, 0, 16) };
        var buttons = new TextBlock { TextWrapping = TextWrapping.Wrap, LineHeight = 22 };
        var area = new Border
        {
            Height = 220, CornerRadius = new CornerRadius(10), Background = (Brush)Application.Current.FindResource("Panel"),
            BorderBrush = (Brush)Application.Current.FindResource("Line2"), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 16),
            Child = new TextBlock { Text = "Mexa o mouse rápido em círculos aqui dentro, clique com cada botão e gire a roda", Foreground = (Brush)Application.Current.FindResource("Muted"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
        var root = new StackPanel { Margin = new Thickness(24) };
        root.Children.Add(Hint("A taxa é quantas vezes por segundo o mouse informa a posição. Mouses comuns: 125 Hz. Mouses gamer: 500, 1000 Hz ou mais. Use o maior valor medido enquanto mexe rápido."));
        root.Children.Add(rate);
        root.Children.Add(best);
        root.Children.Add(area);
        root.Children.Add(buttons);
        var w = Base("Teste de mouse", 620, 640);
        w.Content = root;

        int events = 0, max = 0;
        var counts = new Dictionary<string, int> { ["Esquerdo"] = 0, ["Direito"] = 0, ["Meio (roda)"] = 0, ["Lateral 1 (voltar)"] = 0, ["Lateral 2 (avançar)"] = 0, ["Roda para cima"] = 0, ["Roda para baixo"] = 0, ["Clique duplo"] = 0 };
        void ShowButtons() => buttons.Text = string.Join("\n", counts.Select(c => $"{(c.Value > 0 ? "OK " : "·  ")} {c.Key}: {c.Value}"));
        ShowButtons();
        area.MouseDown += (_, e) =>
        {
            string b = e.ChangedButton switch { MouseButton.Left => "Esquerdo", MouseButton.Right => "Direito", MouseButton.Middle => "Meio (roda)", MouseButton.XButton1 => "Lateral 1 (voltar)", _ => "Lateral 2 (avançar)" };
            counts[b]++;
            if (e.ClickCount == 2) counts["Clique duplo"]++;
            ShowButtons();
            e.Handled = true;
        };
        area.MouseWheel += (_, e) => { counts[e.Delta > 0 ? "Roda para cima" : "Roda para baixo"]++; ShowButtons(); };

        var tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        tick.Tick += (_, _) =>
        {
            int hz = events * 4;
            events = 0;
            rate.Text = hz > 0 ? $"{hz} Hz" : "— Hz";
            if (hz > max) max = hz;
            best.Text = max > 0 ? $"Maior medido: {max} Hz" : "";
        };
        w.SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(w).Handle;
            // Página 1, uso 2 = mouse. RIDEV_INPUTSINK (0x100): recebe mesmo sem foco.
            RegisterRawInputDevices([new RAWINPUTDEVICE { UsagePage = 1, Usage = 2, Flags = 0x100, Target = hwnd }], 1, (uint)Marshal.SizeOf<RAWINPUTDEVICE>());
            HwndSource.FromHwnd(hwnd).AddHook((IntPtr h, int msg, IntPtr wp, IntPtr lp, ref bool handled) =>
            {
                if (msg == 0x00FF && area.IsMouseOver) events++; // WM_INPUT
                return IntPtr.Zero;
            });
        };
        w.Closed += (_, _) =>
        {
            tick.Stop();
            // RIDEV_REMOVE (0x1) desliga a entrada bruta.
            RegisterRawInputDevices([new RAWINPUTDEVICE { UsagePage = 1, Usage = 2, Flags = 0x1, Target = IntPtr.Zero }], 1, (uint)Marshal.SizeOf<RAWINPUTDEVICE>());
        };
        tick.Start();
        w.Show();
    }

    // ---------- Som ----------

    /// <summary>Toca um tom de 440 Hz no canal pedido: -1 esquerdo, 1 direito, 0 os dois.</summary>
    public static void Tone(int channel)
    {
        const int rate = 44100;
        int samples = (int)(rate * 1.2);
        using var ms = new MemoryStream();
        using (var w = new BinaryWriter(ms, System.Text.Encoding.ASCII, leaveOpen: true))
        {
            int data = samples * 4;
            w.Write("RIFF"u8); w.Write(36 + data); w.Write("WAVE"u8);
            w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(rate); w.Write(rate * 4); w.Write((short)4); w.Write((short)16);
            w.Write("data"u8); w.Write(data);
            for (int i = 0; i < samples; i++)
            {
                double fade = Math.Min(1, Math.Min(i, samples - i) / (rate * 0.03)); // sem estalo no começo e no fim
                short v = (short)(Math.Sin(2 * Math.PI * 440 * i / rate) * 9000 * fade);
                w.Write(channel <= 0 ? v : (short)0);
                w.Write(channel >= 0 ? v : (short)0);
            }
        }
        ms.Position = 0;
        new SoundPlayer(ms).Play();
    }

    // ---------- Microfone ----------

    [StructLayout(LayoutKind.Sequential)]
    struct WAVEFORMATEX { public ushort Tag, Channels; public uint Rate, BytesPerSec; public ushort Align, Bits, Size; }

    [StructLayout(LayoutKind.Sequential)]
    struct WAVEHDR { public IntPtr Data; public uint BufferLength, BytesRecorded; public IntPtr User; public uint Flags, Loops; public IntPtr Next, Reserved; }

    [DllImport("winmm.dll")] static extern int waveInOpen(out IntPtr h, uint device, ref WAVEFORMATEX fmt, IntPtr cb, IntPtr inst, uint flags);
    [DllImport("winmm.dll")] static extern int waveInPrepareHeader(IntPtr h, IntPtr hdr, uint size);
    [DllImport("winmm.dll")] static extern int waveInUnprepareHeader(IntPtr h, IntPtr hdr, uint size);
    [DllImport("winmm.dll")] static extern int waveInAddBuffer(IntPtr h, IntPtr hdr, uint size);
    [DllImport("winmm.dll")] static extern int waveInStart(IntPtr h);
    [DllImport("winmm.dll")] static extern int waveInReset(IntPtr h);
    [DllImport("winmm.dll")] static extern int waveInClose(IntPtr h);

    /// <summary>Medidor de nível do microfone padrão. O som só é medido, nunca gravado.</summary>
    public static void Microphone()
    {
        var bar = new ProgressBar { Height = 14, Maximum = 100, Margin = new Thickness(0, 6, 0, 8) };
        var db = new TextBlock { FontSize = 26, FontWeight = FontWeights.SemiBold, Text = "—" };
        var note = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = (Brush)Application.Current.FindResource("Muted") };
        var root = new StackPanel { Margin = new Thickness(24) };
        root.Children.Add(Hint("Fale normalmente. A barra deve se mexer e ficar entre a metade e três quartos. O som é só medido aqui: nada é gravado nem salvo."));
        root.Children.Add(db);
        root.Children.Add(bar);
        root.Children.Add(note);
        var w = Base("Teste de microfone", 520, 300);
        w.Content = root;

        const int rate = 44100, bufBytes = rate / 20 * 2, n = 4; // 50 ms por buffer, mono 16 bits
        var fmt = new WAVEFORMATEX { Tag = 1, Channels = 1, Rate = rate, BytesPerSec = rate * 2, Align = 2, Bits = 16 };
        uint hdrSize = (uint)Marshal.SizeOf<WAVEHDR>();
        int flagsOff = (int)Marshal.OffsetOf<WAVEHDR>(nameof(WAVEHDR.Flags));
        int recOff = (int)Marshal.OffsetOf<WAVEHDR>(nameof(WAVEHDR.BytesRecorded));
        if (waveInOpen(out var h, 0xFFFFFFFF, ref fmt, IntPtr.Zero, IntPtr.Zero, 0) != 0)
        {
            note.Text = "Nenhum microfone disponível, ou o acesso está bloqueado em Configurações > Privacidade > Microfone (\"Permitir que aplicativos da área de trabalho acessem o microfone\").";
            w.Show();
            return;
        }
        var hdrs = new IntPtr[n];
        for (int i = 0; i < n; i++)
        {
            hdrs[i] = Marshal.AllocHGlobal((int)hdrSize);
            Marshal.StructureToPtr(new WAVEHDR { Data = Marshal.AllocHGlobal(bufBytes), BufferLength = bufBytes }, hdrs[i], false);
            waveInPrepareHeader(h, hdrs[i], hdrSize);
            waveInAddBuffer(h, hdrs[i], hdrSize);
        }
        waveInStart(h);
        double peakHold = 0;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        timer.Tick += (_, _) =>
        {
            foreach (var hp in hdrs)
            {
                if ((Marshal.ReadInt32(hp, flagsOff) & 1) == 0) continue; // WHDR_DONE
                var hdr = Marshal.PtrToStructure<WAVEHDR>(hp);
                int len = Marshal.ReadInt32(hp, recOff);
                int peak = 0;
                for (int i = 0; i + 1 < len; i += 2) peak = Math.Max(peak, Math.Abs((int)Marshal.ReadInt16(hdr.Data, i)));
                double level = peak / 32768.0;
                peakHold = Math.Max(level, peakHold * 0.9);
                Marshal.WriteInt32(hp, flagsOff, 2); // WHDR_PREPARED: devolve o buffer para a fila
                waveInAddBuffer(h, hp, hdrSize);
            }
            double dbfs = peakHold > 0 ? 20 * Math.Log10(peakHold) : -90;
            db.Text = dbfs <= -60 ? "Silêncio" : $"{dbfs:0} dB";
            bar.Value = Math.Clamp((dbfs + 60) / 60 * 100, 0, 100);
            note.Text = dbfs > -3 ? "Muito alto: está distorcendo. Baixe o volume do microfone." :
                        dbfs < -45 && peakHold > 0 ? "Muito baixo. Aumente o volume do microfone em Configurações > Sistema > Som." : "";
        };
        timer.Start();
        w.Closed += (_, _) =>
        {
            timer.Stop();
            waveInReset(h);
            foreach (var hp in hdrs)
            {
                waveInUnprepareHeader(h, hp, hdrSize);
                Marshal.FreeHGlobal(Marshal.PtrToStructure<WAVEHDR>(hp).Data);
                Marshal.FreeHGlobal(hp);
            }
            waveInClose(h);
        };
        w.Show();
    }
}
