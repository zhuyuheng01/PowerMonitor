using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace PowerMonitor
{
    public class CpuTelemetry
    {
        public string Name { get; set; }
        public int CoreCount { get; set; }
        public int LogicalProcessors { get; set; }
        public double BaseClockMhz { get; set; }
        public double EffectiveClockMhz { get; set; }
        public double UtilizationPercent { get; set; }

        public bool RaplAvailable { get; set; }
        public double PackageWatts { get; set; }
        public double CoresWatts { get; set; }
        public double IgpuWatts { get; set; }
        public double DramWatts { get; set; }
        public double UncoreWatts { get; set; }

        public bool HasCoresSensor { get; set; }
        public bool HasIgpuSensor { get; set; }
        public bool HasDramSensor { get; set; }

        public double IntervalEnergyWh { get; set; }
    }

    public class GpuTelemetry
    {
        public int Index { get; set; }
        public string Name { get; set; }
        public string Source { get; set; }
        public double PowerWatts { get; set; }
        public double PowerLimitWatts { get; set; }
        public double TemperatureC { get; set; }
        public double UtilizationPercent { get; set; }
        public double MemoryUtilizationPercent { get; set; }
        public double GraphicsClockMhz { get; set; }
        public double MemoryClockMhz { get; set; }
        public double MemoryUsedMb { get; set; }
        public double MemoryTotalMb { get; set; }
        public int FanSpeedPercent { get; set; }
        public int PerformanceState { get; set; }
        public double IntervalEnergyWh { get; set; }
    }

    public class BatteryTelemetry
    {
        public bool Present { get; set; }
        public bool PowerOnline { get; set; }
        public int ChargePercent { get; set; }
        public double DischargeWatts { get; set; }
        public double ChargeWatts { get; set; }
        public double VoltageV { get; set; }
    }

    public class ProcessPowerInfo
    {
        public int Pid { get; set; }
        public string Name { get; set; }
        public double CpuPercent { get; set; }
        public double EstimatedWatts { get; set; }
        public double MemoryMb { get; set; }
    }

    public class PowerSnapshot
    {
        public DateTime Timestamp { get; set; }
        public double IntervalSeconds { get; set; }

        public CpuTelemetry Cpu { get; set; }
        public List<GpuTelemetry> Gpus { get; set; }
        public BatteryTelemetry Battery { get; set; }
        public List<ProcessPowerInfo> TopProcesses { get; set; }

        public double RamUsedGb { get; set; }
        public double RamTotalGb { get; set; }

        public double TotalGpuWatts { get; set; }
        public double MeasuredCoreWatts { get; set; }     // CPU Package + All GPUs
        public double EstimatedDcWatts { get; set; }      // Measured + Platform base
        public double EstimatedWallWatts { get; set; }    // EstimatedDc / PSU efficiency

        // Tariff info at sample timestamp
        public bool IsPeakPeriod { get; set; }
        public string CurrentPeriodName { get; set; }     // "峰时" / "谷时" / "平价"
        public double CurrentRateYuanPerKwh { get; set; }
        public double WeightedDailyRateYuanPerKwh { get; set; }

        // Session cumulative stats
        public TimeSpan SessionDuration { get; set; }
        public double SessionCpuWh { get; set; }
        public double SessionGpuWh { get; set; }
        public double SessionMeasuredWh { get; set; }
        public double SessionWallWh { get; set; }
        public double SessionPeakWallWh { get; set; }
        public double SessionValleyWallWh { get; set; }
        public double SessionCostYuan { get; set; }

        public double MinMeasuredWatts { get; set; }
        public double MaxMeasuredWatts { get; set; }
        public double AvgMeasuredWatts { get; set; }

        public double MinWallWatts { get; set; }
        public double MaxWallWatts { get; set; }
        public double AvgWallWatts { get; set; }

        public PowerSnapshot()
        {
            Cpu = new CpuTelemetry();
            Gpus = new List<GpuTelemetry>();
            Battery = new BatteryTelemetry();
            TopProcesses = new List<ProcessPowerInfo>();
        }
    }

    public struct ChartSample
    {
        public DateTime Timestamp;
        public float WallWatts;
        public float MeasuredWatts;
        public float CpuWatts;
        public float GpuWatts;
    }

    [DataContract]
    public class AppSettings
    {
        [DataMember]
        public double PlatformBaseWatts { get; set; }

        [DataMember]
        public double PsuEfficiencyPercent { get; set; }

        // Flat rate (used when UsePeakValleyPricing is false)
        [DataMember]
        public double ElectricityPriceYuanPerKwh { get; set; }

        // Peak / Valley Time-of-Use tariff (Shanghai residential default)
        [DataMember]
        public bool UsePeakValleyPricing { get; set; }

        // 1 = Shanghai Tier 1 (0-3120 kWh/yr), 2 = Tier 2 (3120-4800), 3 = Tier 3 (>4800), 0 = Custom
        [DataMember]
        public int ShanghaiTier { get; set; }

        [DataMember]
        public int PeakStartHour { get; set; }

        [DataMember]
        public int PeakEndHour { get; set; }

        [DataMember]
        public double PeakPriceYuanPerKwh { get; set; }

        [DataMember]
        public double ValleyPriceYuanPerKwh { get; set; }

        [DataMember]
        public int SampleIntervalMs { get; set; }

        [DataMember]
        public int ChartWindowSeconds { get; set; }

        public AppSettings()
        {
            PlatformBaseWatts = 35.0;
            PsuEfficiencyPercent = 88.0;
            UsePeakValleyPricing = true;
            ApplyShanghaiTier(1);
            SampleIntervalMs = 1000;
            ChartWindowSeconds = 300;
        }

        public void ApplyShanghaiTier(int tier)
        {
            PeakStartHour = 6;
            PeakEndHour = 22;
            ShanghaiTier = tier;
            if (tier == 1)
            {
                PeakPriceYuanPerKwh = 0.617;
                ValleyPriceYuanPerKwh = 0.307;
                ElectricityPriceYuanPerKwh = 0.617;
            }
            else if (tier == 2)
            {
                PeakPriceYuanPerKwh = 0.677;
                ValleyPriceYuanPerKwh = 0.337;
                ElectricityPriceYuanPerKwh = 0.667;
            }
            else if (tier == 3)
            {
                PeakPriceYuanPerKwh = 0.977;
                ValleyPriceYuanPerKwh = 0.487;
                ElectricityPriceYuanPerKwh = 0.917;
            }
        }

        public bool IsPeakTime(DateTime t)
        {
            int h = t.Hour;
            if (PeakStartHour == PeakEndHour) return true;
            if (PeakStartHour < PeakEndHour)
            {
                return h >= PeakStartHour && h < PeakEndHour;
            }
            // Wrap-around midnight
            return h >= PeakStartHour || h < PeakEndHour;
        }

        public int GetPeakHoursPerDay()
        {
            if (PeakStartHour == PeakEndHour) return 24;
            if (PeakStartHour < PeakEndHour) return PeakEndHour - PeakStartHour;
            return (24 - PeakStartHour) + PeakEndHour;
        }

        public double GetPriceAt(DateTime t)
        {
            if (!UsePeakValleyPricing)
            {
                return ElectricityPriceYuanPerKwh;
            }
            return IsPeakTime(t) ? PeakPriceYuanPerKwh : ValleyPriceYuanPerKwh;
        }

        public string GetPeriodLabel(DateTime t)
        {
            if (!UsePeakValleyPricing) return "平价";
            return IsPeakTime(t) ? "峰时" : "谷时";
        }

        public string GetPeriodCode(DateTime t)
        {
            if (!UsePeakValleyPricing) return "Flat";
            return IsPeakTime(t) ? "Peak" : "Valley";
        }

        public double GetWeightedDailyPrice()
        {
            if (!UsePeakValleyPricing)
            {
                return ElectricityPriceYuanPerKwh;
            }
            int peakH = GetPeakHoursPerDay();
            int valleyH = 24 - peakH;
            return (peakH * PeakPriceYuanPerKwh + valleyH * ValleyPriceYuanPerKwh) / 24.0;
        }

        public string GetTariffShortSummary()
        {
            if (!UsePeakValleyPricing)
            {
                return string.Format("平价 ¥{0:F3}/度", ElectricityPriceYuanPerKwh);
            }
            string tierPrefix = ShanghaiTier >= 1 && ShanghaiTier <= 3
                ? string.Format("沪{0}档 ", ShanghaiTier)
                : "自定义 ";
            return string.Format("{0}峰{1:F3}/谷{2:F3}", tierPrefix, PeakPriceYuanPerKwh, ValleyPriceYuanPerKwh);
        }

        public AppSettings Clone()
        {
            return new AppSettings
            {
                PlatformBaseWatts = this.PlatformBaseWatts,
                PsuEfficiencyPercent = this.PsuEfficiencyPercent,
                ElectricityPriceYuanPerKwh = this.ElectricityPriceYuanPerKwh,
                UsePeakValleyPricing = this.UsePeakValleyPricing,
                ShanghaiTier = this.ShanghaiTier,
                PeakStartHour = this.PeakStartHour,
                PeakEndHour = this.PeakEndHour,
                PeakPriceYuanPerKwh = this.PeakPriceYuanPerKwh,
                ValleyPriceYuanPerKwh = this.ValleyPriceYuanPerKwh,
                SampleIntervalMs = this.SampleIntervalMs,
                ChartWindowSeconds = this.ChartWindowSeconds
            };
        }

        public static string GetDefaultPath()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            return Path.Combine(baseDir, "settings.json");
        }

        public static AppSettings Load(string path = null)
        {
            try
            {
                string file = path ?? GetDefaultPath();
                if (!File.Exists(file))
                {
                    return new AppSettings();
                }

                string raw = File.ReadAllText(file, Encoding.UTF8);
                bool hasTouField = raw.Contains("PeakPriceYuanPerKwh");

                using (var ms = new MemoryStream(Encoding.UTF8.GetBytes(raw)))
                {
                    var ser = new DataContractJsonSerializer(typeof(AppSettings));
                    var loaded = ser.ReadObject(ms) as AppSettings;
                    if (loaded != null)
                    {
                        // Migrate legacy settings.json created before peak/valley support
                        if (!hasTouField)
                        {
                            loaded.UsePeakValleyPricing = true;
                            loaded.ApplyShanghaiTier(1);
                        }
                        loaded.Sanitize();
                        return loaded;
                    }
                }
            }
            catch
            {
                // Ignore corrupt settings and use defaults
            }
            return new AppSettings();
        }

        public void Save(string path = null)
        {
            try
            {
                Sanitize();
                string file = path ?? GetDefaultPath();
                using (var ms = new MemoryStream())
                {
                    var ser = new DataContractJsonSerializer(typeof(AppSettings));
                    ser.WriteObject(ms, this);
                    File.WriteAllText(file, Encoding.UTF8.GetString(ms.ToArray()), Encoding.UTF8);
                }
            }
            catch
            {
                // Non-fatal if directory is read-only
            }
        }

        public void Sanitize()
        {
            if (PlatformBaseWatts < 0 || PlatformBaseWatts > 500) PlatformBaseWatts = 35.0;
            if (PsuEfficiencyPercent < 50 || PsuEfficiencyPercent > 100) PsuEfficiencyPercent = 88.0;
            if (ElectricityPriceYuanPerKwh < 0 || ElectricityPriceYuanPerKwh > 20) ElectricityPriceYuanPerKwh = 0.617;
            if (PeakPriceYuanPerKwh <= 0 || PeakPriceYuanPerKwh > 20) PeakPriceYuanPerKwh = 0.617;
            if (ValleyPriceYuanPerKwh <= 0 || ValleyPriceYuanPerKwh > 20) ValleyPriceYuanPerKwh = 0.307;
            if (PeakStartHour < 0 || PeakStartHour > 23) PeakStartHour = 6;
            if (PeakEndHour < 0 || PeakEndHour > 23) PeakEndHour = 22;
            if (ShanghaiTier < 0 || ShanghaiTier > 3) ShanghaiTier = 1;
            if (SampleIntervalMs < 250 || SampleIntervalMs > 10000) SampleIntervalMs = 1000;
            if (ChartWindowSeconds < 60 || ChartWindowSeconds > 3600) ChartWindowSeconds = 300;
        }
    }
}
