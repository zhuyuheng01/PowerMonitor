# PC Power Monitor（电脑实时功耗监控工具）

专为 Windows 10/11 打造的零依赖原生电脑功耗查看工具，直接读取硬件级功耗传感器，无需安装 Python、Node.js 或第三方驱动，也**无需管理员权限**即可运行。

## 核心功能

- **硬件级精确测功**
  - **CPU 功耗**：通过 Windows EMI（Intel / AMD RAPL 硬件能量计数器）读取封装总功耗（PKG）、核心功耗（PP0）、非核心/SoC 功耗、核显功耗（PP1）及 DRAM 功耗。
  - **GPU 功耗**：直接调用 NVIDIA `nvml.dll`（并自带 `nvidia-smi` 降级回退）读取实时显卡功耗、功耗上限、硬件累计耗电量（mJ）、温度、负载、频率、显存、风扇转速及 P-State。
  - **笔记本电池**：若在笔记本电脑上运行，自动读取电池充放电功率与剩余电量。
- **实测功耗 vs 整机插座估算 & 上海峰谷分时电价**
  - 清晰区分「**实测核心功耗 (CPU + GPU)**」与「**估算整机输入功耗 (插座端)**」。
  - 整机估算公式：`(CPU + GPU + 平台基础功耗) ÷ 电源转换效率`（默认平台基础功耗 35W，电源效率 88%，可在设置中调整）。
  - **内置上海居民阶梯峰谷分时电价**（峰时 `06:00–22:00` 16h / 谷时 `22:00–次日06:00` 8h），实时按当前时段动态计费，并按 24h 峰谷加权均价预估月电费：
    - **第一档（0~3120 度/年，默认）**：峰 `0.617` 元/度，谷 `0.307` 元/度（24h 均价 `0.514` 元/度）
    - **第二档（3120~4800 度/年）**：峰 `0.677` 元/度，谷 `0.337` 元/度（24h 均价 `0.564` 元/度）
    - **第三档（>4800 度/年）**：峰 `0.977` 元/度，谷 `0.487` 元/度（24h 均价 `0.814` 元/度）
    - 也支持自定义峰谷电价、峰谷时段或切换为单一平价，配置自动保存到 `settings.json`。
- **实时功耗曲线与耗电统计**
  - 支持 1 分钟 / 5 分钟 / 15 分钟时间窗口，鼠标悬停查看任意时刻精确瓦数。
  - 基于硬件能量计数器累计本次耗电量（Wh / kWh）、电费（¥），并按当前均载推算日均度数与月均电费。
- **高功耗进程排行**：动态计算 CPU 占用最高的进程，并按比例估算各进程的 CPU 功耗归因。
- **悬浮小窗模式**：一键切换为可拖动、置顶的精简 HUD 条，玩游戏或跑任务时随时盯功耗。
- **CSV 功耗记录**：支持实时记录时间戳、CPU/GPU/整机功耗和累计耗电到 `logs/` 目录，方便 Excel 或脚本分析。
- **命令行版本**：提供 `PowerMonitorCLI.exe`，支持终端实时仪表盘、单次采样、JSON 输出和 CSV 导出。

## 使用方法

### 1. 桌面图形界面（推荐）
直接双击运行：
```powershell
.\PowerMonitor.exe
```
或直接以悬浮小窗启动：
```powershell
.\PowerMonitor.exe --mini
```

### 2. 命令行终端版
```powershell
# 实时终端仪表盘（Ctrl+C 退出）
.\PowerMonitorCLI.exe

# 采样一次后输出
.\PowerMonitorCLI.exe --once

# 以 JSON 格式输出（便于脚本/自动化采集）
.\PowerMonitorCLI.exe --once --json

# 每 500ms 采样一次，共采 20 次并保存 CSV
.\PowerMonitorCLI.exe --interval 500 --count 20 --csv .\logs\bench.csv
```

### 3. 修改代码后重新编译
本项目使用 Windows 自带的 `.NET Framework 4.8` 编译器（`csc.exe`），运行下面命令即可在 1-2 秒内重新编译：
```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

## 目录结构

```text
├── PowerMonitor.exe          # 桌面 GUI 主程序（含悬浮小窗 & 托盘）
├── PowerMonitorCLI.exe       # 命令行监控与 JSON/CSV 导出工具
├── build.ps1                 # 一键编译脚本
├── README.md                 # 说明文档
└── src/
    ├── Models.cs             # 数据模型与 settings.json 配置读写
    ├── NvmlInterop.cs        # NVIDIA NVML 原生 P/Invoke 与 nvidia-smi 回退
    ├── PowerSampler.cs       # Windows RAPL/CPU/GPU/内存/电池/进程采样引擎
    ├── PowerChartControl.cs  # 自绘抗锯齿实时功耗曲线控件
    ├── MainForm.cs           # 暗色现代主界面与 CSV 记录器
    ├── MiniForm.cs           # 置顶悬浮精简小窗
    ├── SettingsDialog.cs     # 功耗估算与电价参数设置窗口
    ├── ProgramGui.cs         # GUI 入口（支持 DPI 感知）
    └── ProgramCli.cs         # CLI 入口
```
