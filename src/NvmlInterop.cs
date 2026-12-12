using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace PowerMonitor
{
    public sealed class NvmlReader : IDisposable
    {
        private const int NVML_SUCCESS = 0;
        private const uint NVML_TEMPERATURE_GPU = 0;
        private const uint NVML_CLOCK_GRAPHICS = 0;
        private const uint NVML_CLOCK_MEM = 2;

        [StructLayout(LayoutKind.Sequential)]
        private struct NvmlUtilization
        {
            public uint Gpu;
            public uint Memory;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NvmlMemory
        {
            public ulong Total;
            public ulong Free;
            public ulong Used;
        }

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlInit_v2();

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlShutdown();

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceGetCount_v2(out uint deviceCount);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceGetName(IntPtr device, StringBuilder name, uint length);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceGetPowerUsage(IntPtr device, out uint powerMw);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceGetEnforcedPowerLimit(IntPtr device, out uint limitMw);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceGetPowerManagementLimit(IntPtr device, out uint limitMw);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceGetTemperature(IntPtr device, uint sensorType, out uint temp);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceGetUtilizationRates(IntPtr device, out NvmlUtilization utilization);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceGetClockInfo(IntPtr device, uint clockType, out uint clockMhz);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceGetMemoryInfo(IntPtr device, out NvmlMemory memory);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceGetFanSpeed(IntPtr device, out uint speedPercent);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceGetPerformanceState(IntPtr device, out uint pState);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceGetTotalEnergyConsumption(IntPtr device, out ulong energyMj);

        private sealed class NvmlDeviceState
        {
            public int Index;
            public IntPtr Handle;
            public string Name;
            public bool HasPrevEnergy;
            public ulong PrevEnergyMj;
        }

        private bool _nvmlInitialized;
        private bool _fallbackToSmi;
        private readonly List<NvmlDeviceState> _devices = new List<NvmlDeviceState>();

        public bool IsAvailable { get { return _nvmlInitialized || _fallbackToSmi; } }

        public NvmlReader()
        {
            try
            {
                if (nvmlInit_v2() == NVML_SUCCESS)
                {
                    _nvmlInitialized = true;
                    uint count;
                    if (nvmlDeviceGetCount_v2(out count) == NVML_SUCCESS && count > 0)
                    {
                        for (uint i = 0; i < count; i++)
                        {
                            IntPtr handle;
                            if (nvmlDeviceGetHandleByIndex_v2(i, out handle) == NVML_SUCCESS)
                            {
                                var sb = new StringBuilder(128);
                                string name = nvmlDeviceGetName(handle, sb, (uint)sb.Capacity) == NVML_SUCCESS
                                    ? sb.ToString()
                                    : "NVIDIA GPU #" + i;

                                var state = new NvmlDeviceState
                                {
                                    Index = (int)i,
                                    Handle = handle,
                                    Name = name
                                };

                                ulong initEnergy;
                                if (nvmlDeviceGetTotalEnergyConsumption(handle, out initEnergy) == NVML_SUCCESS)
                                {
                                    state.HasPrevEnergy = true;
                                    state.PrevEnergyMj = initEnergy;
                                }

                                _devices.Add(state);
                            }
                        }
                    }
                }
            }
            catch
            {
                _nvmlInitialized = false;
                _fallbackToSmi = CheckNvidiaSmiAvailable();
            }
        }

        private static bool CheckNvidiaSmiAvailable()
        {
            try
            {
                var psi = new ProcessStartInfo("nvidia-smi", "--query-gpu=name --format=csv,noheader")
                {
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                using (var proc = Process.Start(psi))
                {
                    if (proc == null) return false;
                    string output = proc.StandardOutput.ReadToEnd();
                    proc.WaitForExit(2000);
                    return proc.ExitCode == 0 && !string.IsNullOrWhiteSpace(output);
                }
            }
            catch
            {
                return false;
            }
        }

        public List<GpuTelemetry> Sample(double intervalSeconds)
        {
            if (_nvmlInitialized)
            {
                return SampleViaNvml(intervalSeconds);
            }
            if (_fallbackToSmi)
            {
                return SampleViaNvidiaSmi(intervalSeconds);
            }
            return new List<GpuTelemetry>();
        }

        private List<GpuTelemetry> SampleViaNvml(double intervalSeconds)
        {
            var result = new List<GpuTelemetry>(_devices.Count);
            foreach (var dev in _devices)
            {
                var gpu = new GpuTelemetry
                {
                    Index = dev.Index,
                    Name = dev.Name,
                    Source = "NVML",
                    FanSpeedPercent = -1,
                    PerformanceState = -1
                };

                uint powerMw;
                if (nvmlDeviceGetPowerUsage(dev.Handle, out powerMw) == NVML_SUCCESS)
                {
                    gpu.PowerWatts = powerMw / 1000.0;
                }

                uint limitMw;
                if (nvmlDeviceGetEnforcedPowerLimit(dev.Handle, out limitMw) == NVML_SUCCESS ||
                    nvmlDeviceGetPowerManagementLimit(dev.Handle, out limitMw) == NVML_SUCCESS)
                {
                    gpu.PowerLimitWatts = limitMw / 1000.0;
                }

                uint temp;
                if (nvmlDeviceGetTemperature(dev.Handle, NVML_TEMPERATURE_GPU, out temp) == NVML_SUCCESS)
                {
                    gpu.TemperatureC = temp;
                }

                NvmlUtilization util;
                if (nvmlDeviceGetUtilizationRates(dev.Handle, out util) == NVML_SUCCESS)
                {
                    gpu.UtilizationPercent = util.Gpu;
                    gpu.MemoryUtilizationPercent = util.Memory;
                }

                uint grClock;
                if (nvmlDeviceGetClockInfo(dev.Handle, NVML_CLOCK_GRAPHICS, out grClock) == NVML_SUCCESS)
                {
                    gpu.GraphicsClockMhz = grClock;
                }

                uint memClock;
                if (nvmlDeviceGetClockInfo(dev.Handle, NVML_CLOCK_MEM, out memClock) == NVML_SUCCESS)
                {
                    gpu.MemoryClockMhz = memClock;
                }

                NvmlMemory mem;
                if (nvmlDeviceGetMemoryInfo(dev.Handle, out mem) == NVML_SUCCESS)
                {
                    gpu.MemoryUsedMb = mem.Used / (1024.0 * 1024.0);
                    gpu.MemoryTotalMb = mem.Total / (1024.0 * 1024.0);
                }

                uint fan;
                if (nvmlDeviceGetFanSpeed(dev.Handle, out fan) == NVML_SUCCESS)
                {
                    gpu.FanSpeedPercent = (int)fan;
                }

                uint pState;
                if (nvmlDeviceGetPerformanceState(dev.Handle, out pState) == NVML_SUCCESS && pState <= 15)
                {
                    gpu.PerformanceState = (int)pState;
                }

                // Hardware cumulative energy counter (millijoules -> Wh: 1 Wh = 3,600,000 mJ)
                ulong energyMj;
                bool usedHwEnergy = false;
                if (nvmlDeviceGetTotalEnergyConsumption(dev.Handle, out energyMj) == NVML_SUCCESS)
                {
                    if (dev.HasPrevEnergy && energyMj >= dev.PrevEnergyMj)
                    {
                        ulong deltaMj = energyMj - dev.PrevEnergyMj;
                        gpu.IntervalEnergyWh = deltaMj / 3600000.0;
                        usedHwEnergy = true;
                    }
                    dev.PrevEnergyMj = energyMj;
                    dev.HasPrevEnergy = true;
                }

                if (!usedHwEnergy && intervalSeconds > 0)
                {
                    gpu.IntervalEnergyWh = gpu.PowerWatts * (intervalSeconds / 3600.0);
                }

                result.Add(gpu);
            }
            return result;
        }

        private List<GpuTelemetry> SampleViaNvidiaSmi(double intervalSeconds)
        {
            var result = new List<GpuTelemetry>();
            try
            {
                var psi = new ProcessStartInfo(
                    "nvidia-smi",
                    "--query-gpu=index,name,power.draw,power.limit,temperature.gpu,utilization.gpu,utilization.memory,clocks.current.graphics,clocks.current.memory,memory.used,memory.total,fan.speed,pstate --format=csv,noheader,nounits")
                {
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };

                using (var proc = Process.Start(psi))
                {
                    if (proc == null) return result;
                    string output = proc.StandardOutput.ReadToEnd();
                    proc.WaitForExit(2000);
                    if (proc.ExitCode != 0) return result;

                    var lines = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    foreach (var line in lines)
                    {
                        var parts = line.Split(',');
                        if (parts.Length < 13) continue;

                        var gpu = new GpuTelemetry
                        {
                            Index = (int)ParseDouble(parts[0]),
                            Name = parts[1].Trim(),
                            Source = "nvidia-smi",
                            PowerWatts = ParseDouble(parts[2]),
                            PowerLimitWatts = ParseDouble(parts[3]),
                            TemperatureC = ParseDouble(parts[4]),
                            UtilizationPercent = ParseDouble(parts[5]),
                            MemoryUtilizationPercent = ParseDouble(parts[6]),
                            GraphicsClockMhz = ParseDouble(parts[7]),
                            MemoryClockMhz = ParseDouble(parts[8]),
                            MemoryUsedMb = ParseDouble(parts[9]),
                            MemoryTotalMb = ParseDouble(parts[10]),
                            FanSpeedPercent = (int)ParseDouble(parts[11], -1),
                            PerformanceState = ParsePState(parts[12])
                        };
                        if (intervalSeconds > 0)
                        {
                            gpu.IntervalEnergyWh = gpu.PowerWatts * (intervalSeconds / 3600.0);
                        }
                        result.Add(gpu);
                    }
                }
            }
            catch
            {
                // Ignore transient errors
            }
            return result;
        }

        private static double ParseDouble(string s, double fallback = 0)
        {
            double val;
            if (double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out val))
            {
                return val;
            }
            return fallback;
        }

        private static int ParsePState(string s)
        {
            s = s.Trim();
            if (s.StartsWith("P", StringComparison.OrdinalIgnoreCase))
            {
                int v;
                if (int.TryParse(s.Substring(1), out v)) return v;
            }
            return -1;
        }

        public void Dispose()
        {
            if (_nvmlInitialized)
            {
                try { nvmlShutdown(); } catch { }
                _nvmlInitialized = false;
            }
        }
    }
}
