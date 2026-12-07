using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Zelo.Core;

/// <summary>
/// Modo de capturas para desenvolvimento e para as imagens do README.
/// Com a variável ZELO_SNAPSHOT apontando para uma pasta, o app abre fora da tela,
/// salva quadros da abertura e de cada página em PNG e fecha sozinho.
/// </summary>
public static class Snapshot
{
    public static string? Dir { get; } = Environment.GetEnvironmentVariable("ZELO_SNAPSHOT");
    public static bool On => !string.IsNullOrEmpty(Dir);

    public static void Save(FrameworkElement e, string name)
    {
        if (!On || e.ActualWidth < 1) return;
        try
        {
            Directory.CreateDirectory(Dir!);
            var dpi = VisualTreeHelper.GetDpi(e);
            var rtb = new RenderTargetBitmap((int)(e.ActualWidth * dpi.DpiScaleX), (int)(e.ActualHeight * dpi.DpiScaleY),
                dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
            rtb.Render(e);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using var f = File.Create(Path.Combine(Dir!, name + ".png"));
            enc.Save(f);
        }
        catch (Exception ex) { Log.Write("Captura: " + ex.Message); }
    }

    /// <summary>Tira várias capturas nos momentos indicados (ms desde agora).</summary>
    public static void Schedule(FrameworkElement e, string prefix, params int[] times)
    {
        if (!On) return;
        foreach (var t in times)
            _ = Task.Delay(t).ContinueWith(_ => e.Dispatcher.Invoke(() => Save(e, $"{prefix}_{t:0000}")));
    }
}
