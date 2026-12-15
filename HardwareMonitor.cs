using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using LibreHardwareMonitor.Hardware;

namespace EndlessDesktop;

public static class HardwareMonitor
{
    public static volatile float CpuTemp, CpuUsage, GpuTemp, GpuUsage, RamUsagePercent, RamAvailableMb, RamTotalMb;
    public static volatile bool Available;

    private static Computer? _computer;
    private static Thread? _thread;
    private static volatile bool _running;
    private static readonly ManualResetEventSlim StopSignal = new(false);

    public static void Start()
    {
        if (_running) return;
        _running = true;
        StopSignal.Reset();
        _thread = new Thread(Loop) { IsBackground = true, Priority = ThreadPriority.BelowNormal };
        _thread.Start();
    }

    private static void Loop()
    {
        try
        {
            _computer = new Computer { IsCpuEnabled = true, IsGpuEnabled = true, IsMemoryEnabled = true };
            _computer.Open();
            Available = true;
        }
        catch (Exception ex) { Logger.Error("HardwareMonitor.Open", ex); Available = false; return; }

        var cache = new Dictionary<string, ISensor?>();
        while (_running)
        {
            try
            {
                foreach (var hw in _computer!.Hardware)
                {
                    hw.Update();
                    foreach (var sub in hw.SubHardware) sub.Update();

                    switch (hw.HardwareType)
                    {
                        case HardwareType.Cpu:
                            CpuTemp = Read(hw, cache, "cpuT", SensorType.Temperature, _ => true);
                            CpuUsage = Read(hw, cache, "cpuL", SensorType.Load, s => s.Name.Contains("Total"));
                            break;

                        case HardwareType.GpuNvidia:
                        case HardwareType.GpuAmd:
                        case HardwareType.GpuIntel:
                            GpuTemp = Read(hw, cache, "gpuT", SensorType.Temperature, s => s.Name.Contains("Core"));
                            GpuUsage = Read(hw, cache, "gpuL", SensorType.Load, s => s.Name.Contains("Core"));
                            break;

                        case HardwareType.Memory:
                            RamUsagePercent = Read(hw, cache, "ramL", SensorType.Load, s => s.Name.Contains("Memory"));
                            // Data-сенсоры LibreHardwareMonitor отдаются в GB → переводим в MB
                            float availGb = Read(hw, cache, "ramA", SensorType.Data, s => s.Name.Contains("Available"));
                            float usedGb = Read(hw, cache, "ramU", SensorType.Data, s => s.Name.Contains("Used"));
                            RamAvailableMb = availGb * 1024f;
                            RamTotalMb = (availGb + usedGb) * 1024f;
                            break;
                    }
                }
            }
            catch (Exception ex) { Logger.Error("HardwareMonitor.Update", ex); }
            StopSignal.Wait(1000);   // просыпается сразу при Stop(), а не через секунду
        }
    }

    private static float Read(IHardware hw, Dictionary<string, ISensor?> cache, string key, SensorType type, Func<ISensor, bool> filter)
    {
        // Ключ включает идентификатор устройства: при двух видеокартах (встроенная + дискретная)
        // раньше обе читали сенсор той, что попалась первой.
        string cacheKey = hw.Identifier + "|" + key;
        if (!cache.TryGetValue(cacheKey, out var s) || s == null)
        {
            s = hw.Sensors.FirstOrDefault(x => x.SensorType == type && x.Value.HasValue && filter(x));
            cache[cacheKey] = s;
        }
        return s?.Value ?? 0f;
    }

    public static void Stop()
    {
        _running = false;
        StopSignal.Set();
        _thread?.Join(500);
        try { _computer?.Close(); } catch { }
        _computer = null;
        Available = false;
    }
}