using System.Runtime.InteropServices;
using LibreHardwareMonitor.Hardware;
using Zelo.Core;

namespace Zelo.Services;

public record HwLive(float? CpuLoad, float? CpuTemp, float? GpuLoad, float? GpuTemp, float? GpuClock, float? VramMb, float? GpuPower);

/// <summary>Estado compartilhado entre a página Jogos e o overlay: qual programa está sendo medido.</summary>
public static class GameLive
{
    /// <summary>Segue automaticamente o programa em primeiro plano (se ele estiver desenhando quadros).</summary>
    public static bool Auto { get; set; } = true;
    public static int? ChosenPid { get; set; }

    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);

    /// <summary>Processo alvo: o escolhido, ou o da janela em primeiro plano, ou o que mais desenha quadros.</summary>
    public static int? Target(List<PresentingApp> apps)
    {
        if (!Auto && ChosenPid is int c) return c;
        GetWindowThreadProcessId(GetForegroundWindow(), out int fg);
        if (apps.Any(a => a.Pid == fg)) return fg;
        return apps.FirstOrDefault()?.Pid ?? ChosenPid;
    }

    static DateTime _lastHw = DateTime.MinValue;
    static HwLive _hw = new(null, null, null, null, null, null, null);
    static int _busy;

    /// <summary>Últimos valores de CPU e GPU. Atualiza os sensores no máximo 1 vez por segundo.</summary>
    public static HwLive Hardware()
    {
        if ((DateTime.Now - _lastHw).TotalMilliseconds > 1000 && Interlocked.Exchange(ref _busy, 1) == 0)
        {
            _lastHw = DateTime.Now;
            _ = Task.Run(async () =>
            {
                try
                {
                    var pc = await SensorHub.UpdateAsync();
                    var all = SensorHub.All(pc).ToList();
                    float? Find(HardwareType[] hw, SensorType t, string name) =>
                        all.FirstOrDefault(x => hw.Contains(x.Hw.HardwareType) && x.S.SensorType == t &&
                                                x.S.Name.Contains(name, StringComparison.OrdinalIgnoreCase)).S?.Value;
                    var gpu = new[] { HardwareType.GpuNvidia, HardwareType.GpuAmd, HardwareType.GpuIntel };
                    var cpu = new[] { HardwareType.Cpu };
                    _hw = new HwLive(
                        Find(cpu, SensorType.Load, "CPU Total"),
                        SensorHub.Max(pc, SensorType.Temperature, HardwareType.Cpu),
                        Find(gpu, SensorType.Load, "GPU Core"),
                        Find(gpu, SensorType.Temperature, "GPU Core"),
                        Find(gpu, SensorType.Clock, "GPU Core"),
                        Find(gpu, SensorType.SmallData, "GPU Memory Used"),
                        Find(gpu, SensorType.Power, "GPU"));
                }
                catch (Exception e) { Log.Write("Sensores (jogos): " + e.Message); }
                finally { Interlocked.Exchange(ref _busy, 0); }
            });
        }
        return _hw;
    }
}
