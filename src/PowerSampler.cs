using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;

namespace PowerMonitor
{
    public sealed class PowerSampler : IDisposable
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

        private sealed class RaplDomain
        {
            public string InstanceName;
            public PerformanceCounter EnergyCounter;
            public PerformanceCounter TimeCounter;
            public PerformanceCounter PowerCounter;
            public long LastEnergyPwh;
            public long LastTimeMs;
            public bool Initialized;
            public double LastWatts;
            public double LastIntervalWh;
            public bool EverNonZero;

            public void Sample()
            {
                LastIntervalWh = 0;
                bool computedFromEnergy = false;

                if (EnergyCounter != null && TimeCounter != null)
                {
                    try
                    {
                        long curEnergy = EnergyCounter.RawValue;
                        long curTime = TimeCounter.RawValue;

                        if (Initialized)
                        {
                            long dE = curEnergy - LastEnergyPwh; // picowatt-hours (1 pWh = 3.6e-9 J = 1e-12 Wh)
                            long dT = curTime - LastTimeMs;      // milliseconds
                            if (dE >= 0 && dT > 0)
                            {
                                // Watts = (dE * 3.6e-9 J) / (dT * 1e-3 s) = dE * 3.6e-6 / dT
                                double watts = (dE * 3.6e-6) / dT;
                                if (watts >= 0 && watts < 2000)
                                {
                                    LastWatts = watts;
                                    LastIntervalWh = dE * 1e-12;
                                    computedFromEnergy = true;
                                }
                            }
                        }

                        LastEnergyPwh = curEnergy;
                        LastTimeMs = curTime;
                        Initialized = true;
                    }
                    catch
                    {
                        // Fall through to Power counter
                    }
                }

                if (!computedFromEnergy && PowerCounter != null)
                {
                    try
                    {
                        double mw = PowerCounter.NextValue();
                        if (mw >= 0 && mw < 2000000)
                        {
                            LastWatts = mw / 1000.0;
                        }
                    }
                    catch
                    {
                    }
                }

                if (LastWatts > 0.01)
                {
                    EverNonZero = true;
                }
            }

            public void Dispose()
            {
                if (EnergyCounter != null) { try { EnergyCounter.Dispose(); } catch { } }
                if (TimeCounter != null) { try { TimeCounter.Dispose(); } catch { } }
                if (PowerCounter != null) { try { PowerCounter.Dispose(); } catch { } }
            }
        }

        private readonly NvmlReader _nvml;
        private readonly List<RaplDomain> _pkgDomains = new List<RaplDomain>();
        private readonly List<RaplDomain> _pp0Domains = new List<RaplDomain>();
        private readonly List<RaplDomain> _pp1Domains = new List<RaplDomain>();
        private readonly List<RaplDomain> _dramDomains = new List<RaplDomain>();
        private readonly List<RaplDomain> _allRaplDomains = new List<RaplDomain>();

        private PerformanceCounter _cpuUtilCounter;
        private PerformanceCounter _cpuPerfCounter;

        // Static system info
        public string CpuName { get; private set; }
        public int CpuCores { get; private set; }
        public int CpuLogical { get; private set; }
        public double CpuBaseClockMhz { get; private set; }
        public bool HasRapl { get { return _pkgDomains.Count > 0; } }
        public bool HasBattery { get; private set; }

        // Session tracking
        private DateTime _sessionStart;
        private DateTime _lastSampleTime;
        private bool _hasSampled;

        private double _sessionCpuWh;
        private double _sessionGpuWh;
        private double _sessionMeasuredWh;
        private double _sessionWallWh;
        private double _sessionPeakWallWh;
        private double _sessionValleyWallWh;
        private double _sessionCostYuan;

        private double _minMeasuredW = double.MaxValue;
        private double _maxMeasuredW = 0;
        private double _sumMeasuredW = 0;

        private double _minWallW = double.MaxValue;
        private double _maxWallW = 0;
        private double _sumWallW = 0;
        private long _sampleCount = 0;

        // Process CPU delta tracking
        private Dictionary<int, TimeSpan> _prevProcCpu = new Dictionary<int, TimeSpan>();
        private DateTime _prevProcTime = DateTime.MinValue;
        private List<ProcessPowerInfo> _cachedTopProcs = new List<ProcessPowerInfo>();
        private DateTime _lastProcScanTime = DateTime.MinValue;

        private AppSettings _settings;

        public AppSettings Settings
        {
            get { return _settings; }
            set { _settings = value ?? new AppSettings(); }
        }

        public PowerSampler(AppSettings settings)
        {
            _settings = settings ?? new AppSettings();
            _nvml = new NvmlReader();
            CpuName = "Unknown CPU";
            CpuCores = Environment.ProcessorCount;
            CpuLogical = Environment.ProcessorCount;
            CpuBaseClockMhz = 3000;

            LoadStaticCpuInfo();
            InitRaplCounters();
            InitCpuCounters();
            DetectBattery();
            ResetSession();
        }

        private void LoadStaticCpuInfo()
        {
            try
            {
                using (var searcher = new ManagementObjectSearcher("SELECT Name, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed FROM Win32_Processor"))
                {
                    foreach (ManagementObject obj in searcher.Get())
                    {
                        var name = obj["Name"] as string;
                        if (!string.IsNullOrWhiteSpace(name))
                        {
                            CpuName = name.Trim();
                        }
                        if (obj["NumberOfCores"] != null) CpuCores = Convert.ToInt32(obj["NumberOfCores"]);
                        if (obj["NumberOfLogicalProcessors"] != null) CpuLogical = Convert.ToInt32(obj["NumberOfLogicalProcessors"]);
                        if (obj["MaxClockSpeed"] != null) CpuBaseClockMhz = Convert.ToDouble(obj["MaxClockSpeed"]);
                        break;
                    }
                }
            }
            catch
            {
                // Fallback values already set
            }
        }

        private void InitRaplCounters()
        {
            try
            {
                if (!PerformanceCounterCategory.Exists("Energy Meter")) return;

                var cat = new PerformanceCounterCategory("Energy Meter");
                var instances = cat.GetInstanceNames();

                foreach (var inst in instances)
                {
                    if (string.Equals(inst, "_Total", StringComparison.OrdinalIgnoreCase)) continue;

                    string upper = inst.ToUpperInvariant();
                    RaplDomain domain = CreateRaplDomain(inst);
                    if (domain == null) continue;

                    if (upper.Contains("PKG") || upper.Contains("PACKAGE") && !upper.Contains("PP0") && !upper.Contains("PP1") && !upper.Contains("DRAM"))
                    {
                        _pkgDomains.Add(domain);
                        _allRaplDomains.Add(domain);
                    }
                    else if (upper.Contains("PP0") || upper.Contains("CORE"))
                    {
                        _pp0Domains.Add(domain);
                        _allRaplDomains.Add(domain);
                    }
                    else if (upper.Contains("PP1") || upper.Contains("GFX") || upper.Contains("IGPU"))
                    {
                        _pp1Domains.Add(domain);
                        _allRaplDomains.Add(domain);
                    }
                    else if (upper.Contains("DRAM") || upper.Contains("MEM"))
                    {
                        _dramDomains.Add(domain);
                        _allRaplDomains.Add(domain);
                    }
                    else
                    {
                        domain.Dispose();
                    }
                }

                // Prime counters immediately
                foreach (var d in _allRaplDomains)
                {
                    d.Sample();
                }
            }
            catch
            {
                // Energy Meter not available on this OS/hardware
            }
        }

        private static RaplDomain CreateRaplDomain(string instanceName)
        {
            try
            {
                var d = new RaplDomain { InstanceName = instanceName };
                try { d.EnergyCounter = new PerformanceCounter("Energy Meter", "Energy", instanceName, true); } catch { }
                try { d.TimeCounter = new PerformanceCounter("Energy Meter", "Time", instanceName, true); } catch { }
                try
                {
                    d.PowerCounter = new PerformanceCounter("Energy Meter", "Power", instanceName, true);
                    d.PowerCounter.NextValue(); // prime rate counter
                }
                catch { }

                if (d.EnergyCounter == null && d.PowerCounter == null)
                {
                    d.Dispose();
                    return null;
                }
                return d;
            }
            catch
            {
                return null;
            }
        }

        private void InitCpuCounters()
        {
            try
            {
                if (PerformanceCounterCategory.Exists("Processor Information"))
                {
                    _cpuUtilCounter = new PerformanceCounter("Processor Information", "% Processor Utility", "_Total", true);
                    _cpuUtilCounter.NextValue();
                    _cpuPerfCounter = new PerformanceCounter("Processor Information", "% Processor Performance", "_Total", true);
                    _cpuPerfCounter.NextValue();
                }
            }
            catch
            {
                _cpuUtilCounter = null;
                _cpuPerfCounter = null;
            }

            if (_cpuUtilCounter == null)
            {
                try
                {
                    _cpuUtilCounter = new PerformanceCounter("Processor", "% Processor Time", "_Total", true);
                    _cpuUtilCounter.NextValue();
                }
                catch
                {
                    _cpuUtilCounter = null;
                }
            }
        }

        private void DetectBattery()
        {
            try
            {
                using (var searcher = new ManagementObjectSearcher("SELECT Name FROM Win32_Battery"))
                {
                    foreach (ManagementObject _ in searcher.Get())
                    {
                        HasBattery = true;
                        break;
                    }
                }
            }
            catch
            {
                HasBattery = false;
            }
        }

        public void ResetSession()
        {
            _sessionStart = DateTime.Now;
            _lastSampleTime = _sessionStart;
            _hasSampled = false;

            _sessionCpuWh = 0;
            _sessionGpuWh = 0;
            _sessionMeasuredWh = 0;
            _sessionWallWh = 0;
            _sessionPeakWallWh = 0;
            _sessionValleyWallWh = 0;
            _sessionCostYuan = 0;

            _minMeasuredW = double.MaxValue;
            _maxMeasuredW = 0;
            _sumMeasuredW = 0;

            _minWallW = double.MaxValue;
            _maxWallW = 0;
            _sumWallW = 0;
            _sampleCount = 0;
        }

        public PowerSnapshot Sample(bool includeProcesses = true)
        {
            DateTime now = DateTime.Now;
            double dt = _hasSampled ? (now - _lastSampleTime).TotalSeconds : 0.0;
            if (dt < 0 || dt > 60) dt = 0.0;
            _lastSampleTime = now;
            _hasSampled = true;

            var snap = new PowerSnapshot
            {
                Timestamp = now,
                IntervalSeconds = dt
            };

            // 1. CPU Telemetry & RAPL
            SampleCpu(snap, dt);

            // 2. GPU Telemetry via NVML
            snap.Gpus = _nvml.Sample(dt);
            double totalGpuW = 0;
            double gpuIntervalWh = 0;
            foreach (var g in snap.Gpus)
            {
                totalGpuW += g.PowerWatts;
                gpuIntervalWh += g.IntervalEnergyWh;
            }
            snap.TotalGpuWatts = totalGpuW;

            // 3. RAM
            SampleMemory(snap);

            // 4. Battery (if laptop)
            if (HasBattery)
            {
                SampleBattery(snap);
            }

            // 5. Totals & Wall Power Estimation
            double cpuPkgW = snap.Cpu.PackageWatts;
            snap.MeasuredCoreWatts = cpuPkgW + totalGpuW;

            double baseW = _settings.PlatformBaseWatts;
            double eff = Math.Max(0.5, Math.Min(1.0, _settings.PsuEfficiencyPercent / 100.0));

            // On battery-powered laptops, if hardware reports discharge rate, use that as system power reference
            if (snap.Battery.Present && !snap.Battery.PowerOnline && snap.Battery.DischargeWatts > snap.MeasuredCoreWatts)
            {
                snap.EstimatedDcWatts = snap.Battery.DischargeWatts;
                snap.EstimatedWallWatts = snap.Battery.DischargeWatts;
            }
            else
            {
                snap.EstimatedDcWatts = snap.MeasuredCoreWatts + baseW;
                snap.EstimatedWallWatts = snap.EstimatedDcWatts / eff;
            }

            // 6. Cumulative Session Energy & Real-time Peak/Valley Billing
            bool isPeak = _settings.IsPeakTime(now);
            double curRate = _settings.GetPriceAt(now);

            if (dt > 0)
            {
                double cpuIntervalWh = snap.Cpu.IntervalEnergyWh > 0
                    ? snap.Cpu.IntervalEnergyWh
                    : cpuPkgW * (dt / 3600.0);

                if (gpuIntervalWh <= 0 && totalGpuW > 0)
                {
                    gpuIntervalWh = totalGpuW * (dt / 3600.0);
                }

                double measuredIntervalWh = cpuIntervalWh + gpuIntervalWh;
                double overheadIntervalWh = (snap.EstimatedWallWatts - snap.MeasuredCoreWatts) * (dt / 3600.0);
                if (overheadIntervalWh < 0) overheadIntervalWh = 0;
                double wallIntervalWh = measuredIntervalWh + overheadIntervalWh;

                _sessionCpuWh += cpuIntervalWh;
                _sessionGpuWh += gpuIntervalWh;
                _sessionMeasuredWh += measuredIntervalWh;
                _sessionWallWh += wallIntervalWh;

                if (_settings.UsePeakValleyPricing)
                {
                    if (isPeak) _sessionPeakWallWh += wallIntervalWh;
                    else _sessionValleyWallWh += wallIntervalWh;
                }
                else
                {
                    _sessionPeakWallWh += wallIntervalWh;
                }

                _sessionCostYuan += (wallIntervalWh / 1000.0) * curRate;

                if (snap.MeasuredCoreWatts > 0 || snap.EstimatedWallWatts > 0)
                {
                    _sampleCount++;
                    if (snap.MeasuredCoreWatts < _minMeasuredW) _minMeasuredW = snap.MeasuredCoreWatts;
                    if (snap.MeasuredCoreWatts > _maxMeasuredW) _maxMeasuredW = snap.MeasuredCoreWatts;
                    _sumMeasuredW += snap.MeasuredCoreWatts;

                    if (snap.EstimatedWallWatts < _minWallW) _minWallW = snap.EstimatedWallWatts;
                    if (snap.EstimatedWallWatts > _maxWallW) _maxWallW = snap.EstimatedWallWatts;
                    _sumWallW += snap.EstimatedWallWatts;
                }
            }

            snap.IsPeakPeriod = isPeak;
            snap.CurrentPeriodName = _settings.GetPeriodLabel(now);
            snap.CurrentRateYuanPerKwh = curRate;
            snap.WeightedDailyRateYuanPerKwh = _settings.GetWeightedDailyPrice();

            snap.SessionDuration = now - _sessionStart;
            snap.SessionCpuWh = _sessionCpuWh;
            snap.SessionGpuWh = _sessionGpuWh;
            snap.SessionMeasuredWh = _sessionMeasuredWh;
            snap.SessionWallWh = _sessionWallWh;
            snap.SessionPeakWallWh = _sessionPeakWallWh;
            snap.SessionValleyWallWh = _sessionValleyWallWh;
            snap.SessionCostYuan = _sessionCostYuan;

            snap.MinMeasuredWatts = _sampleCount > 0 ? _minMeasuredW : snap.MeasuredCoreWatts;
            snap.MaxMeasuredWatts = _sampleCount > 0 ? _maxMeasuredW : snap.MeasuredCoreWatts;
            snap.AvgMeasuredWatts = _sampleCount > 0 ? (_sumMeasuredW / _sampleCount) : snap.MeasuredCoreWatts;

            snap.MinWallWatts = _sampleCount > 0 ? _minWallW : snap.EstimatedWallWatts;
            snap.MaxWallWatts = _sampleCount > 0 ? _maxWallW : snap.EstimatedWallWatts;
            snap.AvgWallWatts = _sampleCount > 0 ? (_sumWallW / _sampleCount) : snap.EstimatedWallWatts;

            // 7. Top processes (scan at most every 1.8s to keep CPU overhead tiny)
            if (includeProcesses)
            {
                if ((now - _lastProcScanTime).TotalSeconds >= 1.8 || _cachedTopProcs.Count == 0)
                {
                    _cachedTopProcs = SampleTopProcesses(now, snap.Cpu.CoresWatts > 0.1 ? snap.Cpu.CoresWatts : snap.Cpu.PackageWatts);
                    _lastProcScanTime = now;
                }
                snap.TopProcesses = _cachedTopProcs;
            }

            return snap;
        }

        private void SampleCpu(PowerSnapshot snap, double dt)
        {
            var cpu = snap.Cpu;
            cpu.Name = CpuName;
            cpu.CoreCount = CpuCores;
            cpu.LogicalProcessors = CpuLogical;
            cpu.BaseClockMhz = CpuBaseClockMhz;
            cpu.RaplAvailable = HasRapl;

            foreach (var d in _allRaplDomains)
            {
                d.Sample();
            }

            double pkgW = 0, pkgWh = 0;
            foreach (var d in _pkgDomains) { pkgW += d.LastWatts; pkgWh += d.LastIntervalWh; }

            double pp0W = 0;
            bool hasPp0 = false;
            foreach (var d in _pp0Domains) { pp0W += d.LastWatts; if (d.EverNonZero) hasPp0 = true; }

            double pp1W = 0;
            bool hasPp1 = false;
            foreach (var d in _pp1Domains) { pp1W += d.LastWatts; if (d.EverNonZero) hasPp1 = true; }

            double dramW = 0;
            bool hasDram = false;
            foreach (var d in _dramDomains) { dramW += d.LastWatts; if (d.EverNonZero) hasDram = true; }

            cpu.PackageWatts = pkgW;
            cpu.CoresWatts = pp0W;
            cpu.IgpuWatts = pp1W;
            cpu.DramWatts = dramW;
            cpu.HasCoresSensor = hasPp0;
            cpu.HasIgpuSensor = hasPp1;
            cpu.HasDramSensor = hasDram;
            cpu.UncoreWatts = Math.Max(0, pkgW - pp0W - pp1W);
            cpu.IntervalEnergyWh = pkgWh > 0 ? pkgWh : (dt > 0 ? pkgW * (dt / 3600.0) : 0);

            if (_cpuUtilCounter != null)
            {
                try
                {
                    double util = _cpuUtilCounter.NextValue();
                    cpu.UtilizationPercent = Math.Max(0, Math.Min(100, util));
                }
                catch { }
            }

            if (_cpuPerfCounter != null)
            {
                try
                {
                    double perf = _cpuPerfCounter.NextValue();
                    if (perf > 0 && perf < 300)
                    {
                        cpu.EffectiveClockMhz = CpuBaseClockMhz * (perf / 100.0);
                    }
                }
                catch { }
            }
            if (cpu.EffectiveClockMhz <= 0) cpu.EffectiveClockMhz = CpuBaseClockMhz;
        }

        private static void SampleMemory(PowerSnapshot snap)
        {
            try
            {
                var ms = new MEMORYSTATUSEX();
                ms.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
                if (GlobalMemoryStatusEx(ref ms))
                {
                    double totalGb = ms.ullTotalPhys / (1024.0 * 1024.0 * 1024.0);
                    double availGb = ms.ullAvailPhys / (1024.0 * 1024.0 * 1024.0);
                    snap.RamTotalGb = totalGb;
                    snap.RamUsedGb = Math.Max(0, totalGb - availGb);
                }
            }
            catch { }
        }

        private static void SampleBattery(PowerSnapshot snap)
        {
            var bat = snap.Battery;
            try
            {
                using (var s1 = new ManagementObjectSearcher("SELECT EstimatedChargeRemaining, BatteryStatus FROM Win32_Battery"))
                {
                    foreach (ManagementObject obj in s1.Get())
                    {
                        bat.Present = true;
                        if (obj["EstimatedChargeRemaining"] != null)
                            bat.ChargePercent = Convert.ToInt32(obj["EstimatedChargeRemaining"]);
                        if (obj["BatteryStatus"] != null)
                        {
                            int status = Convert.ToInt32(obj["BatteryStatus"]);
                            bat.PowerOnline = (status == 2 || status == 6 || status == 7 || status == 8 || status == 9);
                        }
                        break;
                    }
                }

                if (bat.Present)
                {
                    using (var s2 = new ManagementObjectSearcher(@"root\WMI", "SELECT DischargeRate, ChargeRate, Voltage, PowerOnline FROM BatteryStatus"))
                    {
                        foreach (ManagementObject obj in s2.Get())
                        {
                            if (obj["PowerOnline"] != null) bat.PowerOnline = Convert.ToBoolean(obj["PowerOnline"]);
                            if (obj["DischargeRate"] != null)
                            {
                                uint dr = Convert.ToUInt32(obj["DischargeRate"]);
                                if (dr < 500000) bat.DischargeWatts = dr / 1000.0;
                            }
                            if (obj["ChargeRate"] != null)
                            {
                                uint cr = Convert.ToUInt32(obj["ChargeRate"]);
                                if (cr < 500000) bat.ChargeWatts = cr / 1000.0;
                            }
                            if (obj["Voltage"] != null)
                            {
                                uint v = Convert.ToUInt32(obj["Voltage"]);
                                if (v < 100000) bat.VoltageV = v / 1000.0;
                            }
                            break;
                        }
                    }
                }
            }
            catch
            {
                // Non-fatal
            }
        }

        private List<ProcessPowerInfo> SampleTopProcesses(DateTime now, double cpuDynamicWatts)
        {
            var curMap = new Dictionary<int, TimeSpan>();
            var list = new List<ProcessPowerInfo>();
            double elapsedMs = _prevProcTime == DateTime.MinValue ? 0 : (now - _prevProcTime).TotalMilliseconds;
            int logicalCores = Math.Max(1, Environment.ProcessorCount);

            Process[] procs;
            try
            {
                procs = Process.GetProcesses();
            }
            catch
            {
                return _cachedTopProcs;
            }

            double totalCpuPct = 0;

            foreach (var p in procs)
            {
                try
                {
                    int pid = p.Id;
                    if (pid == 0 || pid == 4) continue; // Idle / System

                    TimeSpan cpuTime = p.TotalProcessorTime;
                    curMap[pid] = cpuTime;

                    double cpuPct = 0;
                    TimeSpan prevTime;
                    if (elapsedMs > 100 && _prevProcCpu.TryGetValue(pid, out prevTime))
                    {
                        double deltaMs = (cpuTime - prevTime).TotalMilliseconds;
                        if (deltaMs > 0)
                        {
                            cpuPct = Math.Min(100.0, (deltaMs / (elapsedMs * logicalCores)) * 100.0);
                            totalCpuPct += cpuPct;
                        }
                    }

                    double memMb = p.WorkingSet64 / (1024.0 * 1024.0);
                    if (cpuPct >= 0.01 || memMb >= 20.0)
                    {
                        list.Add(new ProcessPowerInfo
                        {
                            Pid = pid,
                            Name = p.ProcessName,
                            CpuPercent = cpuPct,
                            MemoryMb = memMb
                        });
                    }
                }
                catch
                {
                    // Access denied or exited process
                }
                finally
                {
                    try { p.Dispose(); } catch { }
                }
            }

            _prevProcCpu = curMap;
            _prevProcTime = now;

            if (list.Count == 0)
            {
                return _cachedTopProcs;
            }

            // Attribute dynamic CPU wattage proportionally to active CPU share
            double denom = Math.Max(totalCpuPct, 0.5);
            foreach (var item in list)
            {
                item.EstimatedWatts = item.CpuPercent > 0 ? cpuDynamicWatts * (item.CpuPercent / denom) : 0;
            }

            return list
                .OrderByDescending(x => x.CpuPercent)
                .ThenByDescending(x => x.MemoryMb)
                .Take(10)
                .ToList();
        }

        public void Dispose()
        {
            _nvml.Dispose();
            foreach (var d in _allRaplDomains) d.Dispose();
            if (_cpuUtilCounter != null) { try { _cpuUtilCounter.Dispose(); } catch { } }
            if (_cpuPerfCounter != null) { try { _cpuPerfCounter.Dispose(); } catch { } }
        }
    }
}
