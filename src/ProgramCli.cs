using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace PowerMonitor
{
    internal static class ProgramCli
    {
        private static volatile bool _stopRequested;

        private static int Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;

            bool once = false;
            bool json = false;
            int intervalMs = 1000;
            int maxCount = 0;
            string csvPath = null;

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i].ToLowerInvariant();
                if (a == "-h" || a == "--help")
                {
                    PrintHelp();
                    return 0;
                }
                else if (a == "--once" || a == "-1")
                {
                    once = true;
                }
                else if (a == "--json" || a == "-j")
                {
                    json = true;
                }
                else if ((a == "--interval" || a == "-i") && i + 1 < args.Length)
                {
                    int v;
                    if (int.TryParse(args[++i], out v) && v >= 250 && v <= 60000) intervalMs = v;
                }
                else if ((a == "--count" || a == "-n") && i + 1 < args.Length)
                {
                    int v;
                    if (int.TryParse(args[++i], out v) && v > 0) maxCount = v;
                }
                else if ((a == "--csv" || a == "-o") && i + 1 < args.Length)
                {
                    csvPath = args[++i];
                }
            }

            if (once) maxCount = 1;

            Console.CancelKeyPress += (s, e) =>
            {
                e.Cancel = true;
                _stopRequested = true;
            };

            var settings = AppSettings.Load();
            using (var sampler = new PowerSampler(settings))
            {
                StreamWriter csvWriter = null;
                try
                {
                    if (!string.IsNullOrEmpty(csvPath))
                    {
                        string dir = Path.GetDirectoryName(Path.GetFullPath(csvPath));
                        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                        csvWriter = new StreamWriter(csvPath, false, new UTF8Encoding(true));
                        csvWriter.WriteLine("Timestamp,TariffPeriod,Rate_YuanPerKwh,EstimatedWall_W,MeasuredCore_W,CpuPackage_W,CpuCores_W,CpuUncore_W,CpuUtil_Pct,GpuPower_W,GpuTemp_C,GpuUtil_Pct,SessionWall_Wh,SessionCost_Yuan");
                    }

                    // Prime RAPL & CPU rate counters
                    sampler.Sample(true);
                    Thread.Sleep(Math.Min(intervalMs, 1000));

                    int count = 0;
                    while (!_stopRequested)
                    {
                        var snap = sampler.Sample(true);
                        count++;

                        if (csvWriter != null)
                        {
                            double gTemp = snap.Gpus.Count > 0 ? snap.Gpus[0].TemperatureC : 0;
                            double gUtil = snap.Gpus.Count > 0 ? snap.Gpus[0].UtilizationPercent : 0;
                            csvWriter.WriteLine(string.Format(CultureInfo.InvariantCulture,
                                "{0:yyyy-MM-dd HH:mm:ss},{1},{2:F3},{3:F2},{4:F2},{5:F2},{6:F2},{7:F2},{8:F1},{9:F2},{10:F0},{11:F0},{12:F4},{13:F5}",
                                snap.Timestamp, settings.GetPeriodCode(snap.Timestamp), snap.CurrentRateYuanPerKwh,
                                snap.EstimatedWallWatts, snap.MeasuredCoreWatts,
                                snap.Cpu.PackageWatts, snap.Cpu.CoresWatts, snap.Cpu.UncoreWatts, snap.Cpu.UtilizationPercent,
                                snap.TotalGpuWatts, gTemp, gUtil, snap.SessionWallWh, snap.SessionCostYuan));
                            csvWriter.Flush();
                        }

                        if (json)
                        {
                            Console.WriteLine(FormatJson(snap, settings));
                        }
                        else if (once || Console.IsOutputRedirected)
                        {
                            PrintCompactTable(snap, settings);
                        }
                        else
                        {
                            RenderDashboard(snap, settings, csvPath);
                        }

                        if (maxCount > 0 && count >= maxCount)
                        {
                            break;
                        }

                        int slept = 0;
                        while (slept < intervalMs && !_stopRequested)
                        {
                            int step = Math.Min(100, intervalMs - slept);
                            Thread.Sleep(step);
                            slept += step;
                        }
                    }
                }
                finally
                {
                    if (csvWriter != null) { try { csvWriter.Dispose(); } catch { } }
                }
            }

            return 0;
        }

        private static void PrintHelp()
        {
            Console.WriteLine("PC Power Monitor CLI - 电脑实时功耗命令行工具");
            Console.WriteLine();
            Console.WriteLine("用法: PowerMonitorCLI.exe [选项]");
            Console.WriteLine("  --once, -1            采样一次并输出后退出");
            Console.WriteLine("  --json, -j            以 JSON 格式输出（便于脚本解析）");
            Console.WriteLine("  --interval, -i <ms>   采样间隔毫秒数，默认 1000（250-60000）");
            Console.WriteLine("  --count, -n <num>     采样指定次数后退出");
            Console.WriteLine("  --csv, -o <file>      同时记录功耗日志到 CSV 文件");
            Console.WriteLine("  --help, -h            显示帮助");
        }

        private static void RenderDashboard(PowerSnapshot s, AppSettings cfg, string csvPath)
        {
            try
            {
                Console.Clear();
            }
            catch { }

            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.WriteLine("======================================================================");
            Console.WriteLine("  ⚡ PC Power Monitor  |  {0:yyyy-MM-dd HH:mm:ss}  |  已监测 {1:hh\\:mm\\:ss}", s.Timestamp, s.SessionDuration);
            Console.WriteLine("======================================================================");
            Console.ResetColor();

            Console.Write("  实测核心功耗 (CPU+GPU): ");
            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.Write("{0,7:F1} W", s.MeasuredCoreWatts);
            Console.ResetColor();
            Console.WriteLine("   (均 {0:F1}W / 峰 {1:F1}W / 低 {2:F1}W)", s.AvgMeasuredWatts, s.MaxMeasuredWatts, s.MinMeasuredWatts);

            Console.Write("  估算整机功耗 (插座端) : ");
            Console.ForegroundColor = ConsoleColor.Yellow;
            Console.Write("{0,7:F1} W", s.EstimatedWallWatts);
            Console.ResetColor();
            Console.WriteLine("   (平台+{0:F0}W, 电源{1:F0}%效率)", cfg.PlatformBaseWatts, cfg.PsuEfficiencyPercent);

            Console.Write("  本次累计耗电 / 电费   : ");
            Console.ForegroundColor = ConsoleColor.Green;
            Console.Write("{0:F3} Wh (¥{1:F4})", s.SessionWallWh, s.SessionCostYuan);
            Console.ResetColor();
            double kwhDay = (s.AvgWallWatts * 24.0) / 1000.0;
            Console.WriteLine("  |  {0} ¥{1:F3}/度  |  月约 ¥{2:F1} ({3})",
                s.CurrentPeriodName, s.CurrentRateYuanPerKwh, kwhDay * 30.0 * s.WeightedDailyRateYuanPerKwh, cfg.GetTariffShortSummary());

            Console.WriteLine("----------------------------------------------------------------------");
            Console.ForegroundColor = ConsoleColor.Blue;
            Console.WriteLine("  [CPU] {0} ({1}C/{2}T)", s.Cpu.Name, s.Cpu.CoreCount, s.Cpu.LogicalProcessors);
            Console.ResetColor();
            Console.WriteLine("    封装总功耗: {0,6:F1} W  {1}  占用 {2:F1}%  频率 {3:F2} GHz",
                s.Cpu.PackageWatts, MakeBar(s.Cpu.PackageWatts, 160.0, 20), s.Cpu.UtilizationPercent, s.Cpu.EffectiveClockMhz / 1000.0);
            if (s.Cpu.HasCoresSensor)
            {
                Console.WriteLine("    核心 (PP0): {0,6:F1} W  |  非核心/SoC: {1,5:F1} W  |  核显 (PP1): {2,4:F1} W",
                    s.Cpu.CoresWatts, s.Cpu.UncoreWatts, s.Cpu.IgpuWatts);
            }

            Console.WriteLine("----------------------------------------------------------------------");
            if (s.Gpus.Count > 0)
            {
                foreach (var g in s.Gpus)
                {
                    Console.ForegroundColor = ConsoleColor.Green;
                    Console.WriteLine("  [GPU #{0}] {1} ({2})", g.Index, g.Name, g.Source);
                    Console.ResetColor();
                    double lim = g.PowerLimitWatts > 0 ? g.PowerLimitWatts : 250.0;
                    Console.WriteLine("    显卡功耗  : {0,6:F1} W / {1:F0} W  {2}  负载 {3:F0}%  温度 {4:F0}°C",
                        g.PowerWatts, lim, MakeBar(g.PowerWatts, lim, 18), g.UtilizationPercent, g.TemperatureC);
                    Console.WriteLine("    核心频率  : {0:F0} MHz  |  显存: {1:F0}/{2:F0} MB  |  风扇: {3}%  |  P{4}",
                        g.GraphicsClockMhz, g.MemoryUsedMb, g.MemoryTotalMb,
                        g.FanSpeedPercent >= 0 ? g.FanSpeedPercent.ToString() : "N/A",
                        g.PerformanceState >= 0 ? g.PerformanceState.ToString() : "?");
                }
            }
            else
            {
                Console.WriteLine("  [GPU] 未检测到 NVIDIA 显卡");
            }

            if (s.TopProcesses.Count > 0)
            {
                Console.WriteLine("----------------------------------------------------------------------");
                Console.WriteLine("  [高负载进程 Top 5]");
                int take = Math.Min(5, s.TopProcesses.Count);
                for (int i = 0; i < take; i++)
                {
                    var p = s.TopProcesses[i];
                    Console.WriteLine("    {0,-24}  CPU: {1,5:F1}%   估算功耗: ~{2,4:F1} W   内存: {3,6:F0} MB",
                        Truncate(p.Name, 24), p.CpuPercent, p.EstimatedWatts, p.MemoryMb);
                }
            }

            Console.WriteLine("======================================================================");
            Console.ForegroundColor = ConsoleColor.DarkGray;
            Console.WriteLine("  内存: {0:F1}/{1:F1} GB  |  按 Ctrl+C 退出{2}",
                s.RamUsedGb, s.RamTotalGb, string.IsNullOrEmpty(csvPath) ? "" : ("  |  CSV: " + csvPath));
            Console.ResetColor();
        }

        private static void PrintCompactTable(PowerSnapshot s, AppSettings cfg)
        {
            double kwhDay = (s.EstimatedWallWatts * 24.0) / 1000.0;
            Console.WriteLine("时间: {0:yyyy-MM-dd HH:mm:ss}  [{1} ¥{2:F3}/度 | {3}]", s.Timestamp, s.CurrentPeriodName, s.CurrentRateYuanPerKwh, cfg.GetTariffShortSummary());
            Console.WriteLine("实测核心功耗 (CPU+GPU): {0:F2} W", s.MeasuredCoreWatts);
            Console.WriteLine("估算整机功耗 (插座端) : {0:F2} W  (平台基础+{1:F0}W, 电源效率{2:F0}%, 24h约{3:F2}度/月约¥{4:F1})",
                s.EstimatedWallWatts, cfg.PlatformBaseWatts, cfg.PsuEfficiencyPercent, kwhDay, kwhDay * 30.0 * s.WeightedDailyRateYuanPerKwh);
            Console.WriteLine("  CPU [{0}]: 封装 {1:F2} W (核心 {2:F2} W, 非核心/SoC {3:F2} W), 占用 {4:F1}%, 频率 {5:F2} GHz",
                s.Cpu.Name, s.Cpu.PackageWatts, s.Cpu.CoresWatts, s.Cpu.UncoreWatts, s.Cpu.UtilizationPercent, s.Cpu.EffectiveClockMhz / 1000.0);
            foreach (var g in s.Gpus)
            {
                Console.WriteLine("  GPU [{0}]: {1:F2} W / {2:F0} W, 温度 {3:F0}°C, 负载 {4:F0}%, 频率 {5:F0} MHz, 显存 {6:F0}/{7:F0} MB",
                    g.Name, g.PowerWatts, g.PowerLimitWatts, g.TemperatureC, g.UtilizationPercent, g.GraphicsClockMhz, g.MemoryUsedMb, g.MemoryTotalMb);
            }
            Console.WriteLine("  内存: {0:F1} / {1:F1} GB", s.RamUsedGb, s.RamTotalGb);
            if (s.Battery.Present)
            {
                Console.WriteLine("  电池: {0}%, {1}, 放电 {2:F1} W", s.Battery.ChargePercent, s.Battery.PowerOnline ? "接通电源" : "电池供电", s.Battery.DischargeWatts);
            }
        }

        private static string FormatJson(PowerSnapshot s, AppSettings cfg)
        {
            var sb = new StringBuilder();
            sb.Append("{");
            sb.AppendFormat(CultureInfo.InvariantCulture, "\"timestamp\":\"{0:O}\",", s.Timestamp);
            sb.AppendFormat(CultureInfo.InvariantCulture, "\"measuredCoreWatts\":{0:F2},", s.MeasuredCoreWatts);
            sb.AppendFormat(CultureInfo.InvariantCulture, "\"estimatedDcWatts\":{0:F2},", s.EstimatedDcWatts);
            sb.AppendFormat(CultureInfo.InvariantCulture, "\"estimatedWallWatts\":{0:F2},", s.EstimatedWallWatts);
            sb.AppendFormat(CultureInfo.InvariantCulture, "\"cpu\":{{\"name\":\"{0}\",\"packageWatts\":{1:F2},\"coresWatts\":{2:F2},\"uncoreWatts\":{3:F2},\"igpuWatts\":{4:F2},\"utilizationPercent\":{5:F1},\"effectiveClockMhz\":{6:F1},\"raplAvailable\":{7}}},",
                EscapeJson(s.Cpu.Name), s.Cpu.PackageWatts, s.Cpu.CoresWatts, s.Cpu.UncoreWatts, s.Cpu.IgpuWatts,
                s.Cpu.UtilizationPercent, s.Cpu.EffectiveClockMhz, s.Cpu.RaplAvailable ? "true" : "false");

            sb.Append("\"gpus\":[");
            for (int i = 0; i < s.Gpus.Count; i++)
            {
                var g = s.Gpus[i];
                if (i > 0) sb.Append(",");
                sb.AppendFormat(CultureInfo.InvariantCulture,
                    "{{\"index\":{0},\"name\":\"{1}\",\"source\":\"{2}\",\"powerWatts\":{3:0.00},\"powerLimitWatts\":{4:0.0},\"temperatureC\":{5:0.0},\"utilizationPercent\":{6:0.0},\"graphicsClockMhz\":{7:0.0},\"memoryUsedMb\":{8:0.0},\"memoryTotalMb\":{9:0.0},\"fanSpeedPercent\":{10}}}",
                    g.Index, EscapeJson(g.Name), EscapeJson(g.Source), g.PowerWatts, g.PowerLimitWatts,
                    g.TemperatureC, g.UtilizationPercent, g.GraphicsClockMhz, g.MemoryUsedMb, g.MemoryTotalMb, g.FanSpeedPercent);
            }
            sb.Append("],");
            sb.AppendFormat(CultureInfo.InvariantCulture, "\"ramUsedGb\":{0:0.00},\"ramTotalGb\":{1:0.00},", s.RamUsedGb, s.RamTotalGb);
            sb.AppendFormat(CultureInfo.InvariantCulture, "\"tariff\":{{\"usePeakValley\":{0},\"shanghaiTier\":{1},\"period\":\"{2}\",\"periodLabel\":\"{3}\",\"currentRateYuanPerKwh\":{4:F3},\"weightedDailyRateYuanPerKwh\":{5:F4},\"peakPriceYuanPerKwh\":{6:F3},\"valleyPriceYuanPerKwh\":{7:F3},\"peakStartHour\":{8},\"peakEndHour\":{9}}},",
                cfg.UsePeakValleyPricing ? "true" : "false", cfg.ShanghaiTier, cfg.GetPeriodCode(s.Timestamp), EscapeJson(s.CurrentPeriodName),
                s.CurrentRateYuanPerKwh, s.WeightedDailyRateYuanPerKwh, cfg.PeakPriceYuanPerKwh, cfg.ValleyPriceYuanPerKwh, cfg.PeakStartHour, cfg.PeakEndHour);
            sb.AppendFormat(CultureInfo.InvariantCulture, "\"settings\":{{\"platformBaseWatts\":{0:F1},\"psuEfficiencyPercent\":{1:F1}",
                cfg.PlatformBaseWatts, cfg.PsuEfficiencyPercent);
            sb.Append("}}");
            return sb.ToString();
        }

        private static string EscapeJson(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"");
        }

        private static string MakeBar(double val, double max, int width)
        {
            double frac = max > 0 ? Math.Max(0, Math.Min(1.0, val / max)) : 0;
            int filled = (int)Math.Round(frac * width);
            return "[" + new string('#', filled) + new string('-', width - filled) + "]";
        }

        private static string Truncate(string s, int maxLen)
        {
            if (string.IsNullOrEmpty(s) || s.Length <= maxLen) return s ?? "";
            return s.Substring(0, maxLen - 1) + "~";
        }
    }
}
