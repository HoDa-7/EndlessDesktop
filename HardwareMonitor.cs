using System;
using System.Linq;
using System.Threading;
using LibreHardwareMonitor.Hardware;

namespace EndlessDesktop;

public static class HardwareMonitor
{
    public static volatile float CpuTemp = 0;
    public static volatile float CpuUsage = 0;
    public static volatile float GpuTemp = 0;
    public static volatile float GpuUsage = 0;
    public static volatile float RamUsagePercent = 0;
    public static volatile float RamAvailableMb = 0;

    private static Computer? _computer;
    private static Thread? _updateThread;
    private static bool _isRunning = false;

    public static void Start()
    {
        if (_isRunning) return;
        _isRunning = true;

        _updateThread = new Thread(() =>
        {
            try
            {
                _computer = new Computer { IsCpuEnabled = true, IsGpuEnabled = true, IsMemoryEnabled = true };
                _computer.Open();
            }
            catch { return; }

            while (_isRunning)
            {
                if (_computer != null)
                {
                    try
                    {
                        foreach (var hardware in _computer.Hardware)
                        {
                            hardware.Update();
                            foreach (var subHardware in hardware.SubHardware) subHardware.Update();

                            if (hardware.HardwareType == HardwareType.Cpu)
                            {
                                var temp = hardware.Sensors.FirstOrDefault(s => s.SensorType == SensorType.Temperature && s.Value.HasValue);
                                if (temp != null) CpuTemp = temp.Value ?? 0;

                                var load = hardware.Sensors.FirstOrDefault(s => s.SensorType == SensorType.Load && s.Name.Contains("Total") && s.Value.HasValue);
                                if (load != null) CpuUsage = load.Value ?? 0;
                            }
                            else if (hardware.HardwareType == HardwareType.GpuNvidia || hardware.HardwareType == HardwareType.GpuAmd)
                            {
                                var temp = hardware.Sensors.FirstOrDefault(s => s.SensorType == SensorType.Temperature && s.Name.Contains("Core") && s.Value.HasValue);
                                if (temp != null) GpuTemp = temp.Value ?? 0;

                                var load = hardware.Sensors.FirstOrDefault(s => s.SensorType == SensorType.Load && s.Name.Contains("Core") && s.Value.HasValue);
                                if (load != null) GpuUsage = load.Value ?? 0;
                            }
                            else if (hardware.HardwareType == HardwareType.Memory)
                            {
                                var used = hardware.Sensors.FirstOrDefault(s => s.SensorType == SensorType.Load && s.Name.Contains("Memory") && s.Value.HasValue);
                                if (used != null) RamUsagePercent = used.Value ?? 0;

                                var avail = hardware.Sensors.FirstOrDefault(s => s.SensorType == SensorType.Data && s.Name.Contains("Available") && s.Value.HasValue);
                                if (avail != null) RamAvailableMb = avail.Value ?? 0;
                            }
                        }
                    }
                    catch { }
                }
                Thread.Sleep(1000);
            }
        })
        { IsBackground = true, Priority = ThreadPriority.BelowNormal };

        _updateThread.Start();
    }

    public static void Stop()
    {
        _isRunning = false;
        _updateThread?.Join(500);
        try { _computer?.Close(); } catch { }
        _computer = null;
    }
}