using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace PowerMonitor
{
    public sealed class MainForm : Form
    {
        // Palette
        private static readonly Color BgRoot = Color.FromArgb(12, 16, 24);
        private static readonly Color BgCard = Color.FromArgb(18, 22, 31);
        private static readonly Color BorderCard = Color.FromArgb(36, 44, 61);
        private static readonly Color TextPrimary = Color.FromArgb(241, 245, 249);
        private static readonly Color TextSecondary = Color.FromArgb(148, 163, 184);
        private static readonly Color TextMuted = Color.FromArgb(100, 116, 139);
        private static readonly Color BtnBg = Color.FromArgb(30, 38, 54);
        private static readonly Color BtnActiveBg = Color.FromArgb(14, 116, 144);

        private readonly AppSettings _settings;
        private readonly PowerSampler _sampler;
        private readonly Timer _timer;

        private MiniForm _miniForm;
        private NotifyIcon _trayIcon;

        // CSV recorder
        private StreamWriter _csvWriter;
        private string _csvPath;
        private bool _isRecording;

        // Header controls
        private Label _lblHardware;
        private Button _btnMini;
        private Button _btnRecord;
        private Button _btnReset;
        private Button _btnSettings;

        // Hero KPI labels
        private Label _lblMeasuredVal, _lblMeasuredSub;
        private Label _lblWallVal, _lblWallSub;
        private Label _lblEnergyVal, _lblEnergySub;
        private Label _lblForecastVal, _lblForecastSub;

        // Chart & toggles
        private PowerChartControl _chart;
        private Button _btnWin1m, _btnWin5m, _btnWin15m;
        private CheckBox _chkWall, _chkMeasured, _chkCpu, _chkGpu;

        // CPU Detail controls
        private Label _lblCpuName, _lblCpuPkg, _lblCpuBreakdown, _lblCpuLoadFreq, _lblCpuSensorHint;
        private MeterBar _barCpuPkg;

        // GPU Detail controls
        private Label _lblGpuName, _lblGpuPower, _lblGpuStats, _lblGpuClocksMem, _lblGpuExtra;
        private MeterBar _barGpuPower;

        // Process panel
        private ProcessTableControl _procTable;
        private Label _lblSystemFooter;

        private readonly bool _startMinimizedToMini;

        public MainForm(bool startMini = false)
        {
            _startMinimizedToMini = startMini;
            _settings = AppSettings.Load();
            _sampler = new PowerSampler(_settings);

            Text = "PC Power Monitor — 电脑实时功耗监控";
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = BgRoot;
            ForeColor = TextPrimary;
            Font = new Font("Microsoft YaHei UI", 9.0f);
            DoubleBuffered = true;

            Rectangle workArea = Screen.PrimaryScreen.WorkingArea;
            int initW = Math.Min(UiScale.S(1160), (int)(workArea.Width * 0.90));
            int initH = Math.Min(UiScale.S(780), (int)(workArea.Height * 0.90));
            int minW = Math.Min(UiScale.S(960), (int)(workArea.Width * 0.80));
            int minH = Math.Min(UiScale.S(660), (int)(workArea.Height * 0.80));
            MinimumSize = new Size(minW, minH);
            Size = new Size(initW, initH);

            HandleCreated += (s, e) => UiScale.EnableDarkTitleBar(this);

            BuildUi();
            InitTrayIcon();

            _timer = new Timer { Interval = 300 };
            _timer.Tick += OnSampleTick;

            Load += (s, e) =>
            {
                _sampler.Sample(true); // prime hardware rate deltas
                _timer.Start();
                if (_startMinimizedToMini)
                {
                    SwitchToMiniMode();
                }
            };

            FormClosing += OnFormClosing;
        }

        private void BuildUi()
        {
            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = UiScale.Pad(16, 12, 16, 10),
                BackColor = BgRoot,
                ColumnCount = 1,
                RowCount = 5
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));                // 0: Header
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, UiScale.S(126))); // 1: Hero KPIs
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 55));              // 2: Chart
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 45));              // 3: Bottom details
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));                // 4: Footer
            Controls.Add(root);

            root.Controls.Add(BuildHeader(), 0, 0);
            root.Controls.Add(BuildKpiStrip(), 0, 1);
            root.Controls.Add(BuildChartCard(), 0, 2);
            root.Controls.Add(BuildDetailsRow(), 0, 3);

            _lblSystemFooter = new Label
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                Padding = UiScale.Pad(2, 6, 0, 0),
                ForeColor = TextSecondary,
                Font = new Font("Microsoft YaHei UI", 8.2f),
                Text = "正在初始化硬件传感器..."
            };
            root.Controls.Add(_lblSystemFooter, 0, 4);
        }

        private Control BuildHeader()
        {
            var header = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                ColumnCount = 2,
                RowCount = 1,
                Margin = UiScale.Pad(0, 0, 0, 8),
                BackColor = BgRoot
            };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            header.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var titleStack = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                ColumnCount = 1,
                RowCount = 2,
                Margin = Padding.Empty,
                BackColor = BgRoot
            };
            titleStack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            titleStack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            titleStack.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var lblTitle = new Label
            {
                Text = "⚡ 电脑功耗实时监控",
                Font = new Font("Microsoft YaHei UI", 13.5f, FontStyle.Bold),
                ForeColor = TextPrimary,
                AutoSize = true,
                Margin = UiScale.Pad(0, 0, 0, 3)
            };

            _lblHardware = new Label
            {
                Text = _sampler.CpuName,
                Font = new Font("Segoe UI", 8.8f),
                ForeColor = TextSecondary,
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoEllipsis = true,
                Margin = Padding.Empty
            };

            titleStack.Controls.Add(lblTitle, 0, 0);
            titleStack.Controls.Add(_lblHardware, 0, 1);

            var btnFlow = new FlowLayoutPanel
            {
                AutoSize = true,
                Anchor = AnchorStyles.Right,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Margin = UiScale.Pad(12, 4, 0, 0),
                BackColor = BgRoot
            };

            _btnMini = MakeToolbarButton("悬浮小窗", BtnBg);
            _btnMini.Click += (s, e) => SwitchToMiniMode();

            _btnRecord = MakeToolbarButton("开始记录 CSV", BtnBg);
            _btnRecord.Click += (s, e) => ToggleCsvRecording();

            _btnReset = MakeToolbarButton("重置统计", BtnBg);
            _btnReset.Click += (s, e) =>
            {
                _sampler.ResetSession();
                _chart.Clear();
            };

            _btnSettings = MakeToolbarButton("⚙ 参数设置", BtnBg);
            _btnSettings.Click += (s, e) => OpenSettings();

            btnFlow.Controls.Add(_btnMini);
            btnFlow.Controls.Add(_btnRecord);
            btnFlow.Controls.Add(_btnReset);
            btnFlow.Controls.Add(_btnSettings);

            header.Controls.Add(titleStack, 0, 0);
            header.Controls.Add(btnFlow, 1, 0);
            return header;
        }

        private Control BuildKpiStrip()
        {
            var grid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 4,
                RowCount = 1,
                Margin = UiScale.Pad(0, 0, 0, 10),
                BackColor = BgRoot
            };
            for (int i = 0; i < 4; i++) grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            grid.Controls.Add(MakeKpiCard("实测核心功耗 (CPU+GPU)", PowerChartControl.ColorMeasured, out _lblMeasuredVal, out _lblMeasuredSub, UiScale.Pad(0, 0, 6, 0)), 0, 0);
            grid.Controls.Add(MakeKpiCard("估算整机输入功耗 (插座)", PowerChartControl.ColorWall, out _lblWallVal, out _lblWallSub, UiScale.Pad(4, 0, 6, 0)), 1, 0);
            grid.Controls.Add(MakeKpiCard("本次累计耗电 & 电费", Color.FromArgb(52, 211, 153), out _lblEnergyVal, out _lblEnergySub, UiScale.Pad(4, 0, 6, 0)), 2, 0);
            grid.Controls.Add(MakeKpiCard("按当前均载预估电费", Color.FromArgb(192, 132, 252), out _lblForecastVal, out _lblForecastSub, UiScale.Pad(4, 0, 0, 0)), 3, 0);

            return grid;
        }

        private Panel MakeKpiCard(string title, Color accent, out Label valLabel, out Label subLabel, Padding margin)
        {
            var card = new BorderedPanel
            {
                Dock = DockStyle.Fill,
                BackColor = BgCard,
                BorderColor = BorderCard,
                AccentColor = accent,
                Margin = margin,
                Padding = UiScale.Pad(14, 10, 12, 8)
            };

            var inner = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                BackColor = BgCard,
                Margin = Padding.Empty
            };
            inner.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            inner.RowStyles.Add(new RowStyle(SizeType.Percent, 26));
            inner.RowStyles.Add(new RowStyle(SizeType.Percent, 48));
            inner.RowStyles.Add(new RowStyle(SizeType.Percent, 26));

            var lblTitle = new Label
            {
                Text = title,
                UseMnemonic = false,
                ForeColor = TextSecondary,
                Font = new Font("Microsoft YaHei UI", 8.5f),
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true
            };

            valLabel = new Label
            {
                Text = "-- W",
                ForeColor = accent,
                Font = new Font("Segoe UI", 19.5f, FontStyle.Bold),
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true
            };

            subLabel = new Label
            {
                Text = "等待采样...",
                ForeColor = TextSecondary,
                Font = new Font("Microsoft YaHei UI", 8.0f),
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true
            };

            inner.Controls.Add(lblTitle, 0, 0);
            inner.Controls.Add(valLabel, 0, 1);
            inner.Controls.Add(subLabel, 0, 2);
            card.Controls.Add(inner);
            return card;
        }

        private Control BuildChartCard()
        {
            var card = new BorderedPanel
            {
                Dock = DockStyle.Fill,
                BackColor = BgCard,
                BorderColor = BorderCard,
                Margin = UiScale.Pad(0, 0, 0, 10),
                Padding = UiScale.Pad(14, 10, 14, 10)
            };

            var inner = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                BackColor = BgCard
            };
            inner.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            inner.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            inner.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            // 3-column chart header: Title | Legend checkboxes | Time window pills
            var topBar = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                ColumnCount = 3,
                RowCount = 1,
                Margin = UiScale.Pad(0, 0, 0, 6),
                BackColor = BgCard
            };
            topBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            topBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            topBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            topBar.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var lblTitle = new Label
            {
                Text = "实时功耗曲线",
                Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold),
                ForeColor = TextPrimary,
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Margin = UiScale.Pad(0, 3, 18, 0)
            };

            var legendFlow = new FlowLayoutPanel
            {
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                WrapContents = false,
                Margin = UiScale.Pad(0, 2, 0, 0),
                BackColor = BgCard
            };

            _chkWall = MakeSeriesCheck("整机估算", PowerChartControl.ColorWall, true);
            _chkMeasured = MakeSeriesCheck("实测核心", PowerChartControl.ColorMeasured, true);
            _chkCpu = MakeSeriesCheck("CPU", PowerChartControl.ColorCpu, true);
            _chkGpu = MakeSeriesCheck("GPU", PowerChartControl.ColorGpu, true);

            _chkWall.CheckedChanged += (s, e) => { _chart.ShowWall = _chkWall.Checked; _chart.Invalidate(); };
            _chkMeasured.CheckedChanged += (s, e) => { _chart.ShowMeasured = _chkMeasured.Checked; _chart.Invalidate(); };
            _chkCpu.CheckedChanged += (s, e) => { _chart.ShowCpu = _chkCpu.Checked; _chart.Invalidate(); };
            _chkGpu.CheckedChanged += (s, e) => { _chart.ShowGpu = _chkGpu.Checked; _chart.Invalidate(); };

            legendFlow.Controls.Add(_chkWall);
            legendFlow.Controls.Add(_chkMeasured);
            legendFlow.Controls.Add(_chkCpu);
            legendFlow.Controls.Add(_chkGpu);

            var winFlow = new FlowLayoutPanel
            {
                AutoSize = true,
                Anchor = AnchorStyles.Right,
                WrapContents = false,
                Margin = Padding.Empty,
                BackColor = BgCard
            };
            _btnWin1m = MakeSmallPill("1分钟", 60);
            _btnWin5m = MakeSmallPill("5分钟", 300);
            _btnWin15m = MakeSmallPill("15分钟", 900);
            winFlow.Controls.Add(_btnWin1m);
            winFlow.Controls.Add(_btnWin5m);
            winFlow.Controls.Add(_btnWin15m);

            topBar.Controls.Add(lblTitle, 0, 0);
            topBar.Controls.Add(legendFlow, 1, 0);
            topBar.Controls.Add(winFlow, 2, 0);

            _chart = new PowerChartControl
            {
                Dock = DockStyle.Fill,
                WindowSeconds = _settings.ChartWindowSeconds
            };
            HighlightWindowButton(_settings.ChartWindowSeconds);

            inner.Controls.Add(topBar, 0, 0);
            inner.Controls.Add(_chart, 0, 1);
            card.Controls.Add(inner);
            return card;
        }

        private CheckBox MakeSeriesCheck(string text, Color c, bool isChecked)
        {
            return new CheckBox
            {
                Text = "● " + text,
                Checked = isChecked,
                AutoSize = true,
                ForeColor = c,
                Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold),
                Margin = UiScale.Pad(0, 1, 14, 0),
                Cursor = Cursors.Hand
            };
        }

        private Button MakeSmallPill(string text, int seconds)
        {
            var btn = new Button
            {
                Text = text,
                AutoSize = true,
                MinimumSize = UiScale.Sz(62, 26),
                Padding = UiScale.Pad(8, 2, 8, 2),
                FlatStyle = FlatStyle.Flat,
                BackColor = BtnBg,
                ForeColor = TextSecondary,
                Font = new Font("Microsoft YaHei UI", 8.2f),
                Margin = UiScale.Pad(6, 0, 0, 0),
                Cursor = Cursors.Hand
            };
            btn.FlatAppearance.BorderSize = 0;
            btn.Click += (s, e) =>
            {
                _chart.WindowSeconds = seconds;
                _settings.ChartWindowSeconds = seconds;
                _settings.Save();
                HighlightWindowButton(seconds);
            };
            return btn;
        }

        private void HighlightWindowButton(int seconds)
        {
            SetPillActive(_btnWin1m, seconds == 60);
            SetPillActive(_btnWin5m, seconds == 300);
            SetPillActive(_btnWin15m, seconds == 900);
        }

        private static void SetPillActive(Button btn, bool active)
        {
            if (btn == null) return;
            btn.BackColor = active ? BtnActiveBg : BtnBg;
            btn.ForeColor = active ? Color.White : TextSecondary;
        }

        private Control BuildDetailsRow()
        {
            var grid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                RowCount = 1,
                Margin = Padding.Empty,
                BackColor = BgRoot
            };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 31));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 36));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            grid.Controls.Add(BuildCpuCard(), 0, 0);
            grid.Controls.Add(BuildGpuCard(), 1, 0);
            grid.Controls.Add(BuildProcessCard(), 2, 0);

            return grid;
        }

        private Control BuildCpuCard()
        {
            var card = new BorderedPanel
            {
                Dock = DockStyle.Fill,
                BackColor = BgCard,
                BorderColor = BorderCard,
                Margin = UiScale.Pad(0, 0, 6, 0),
                Padding = UiScale.Pad(14, 12, 14, 10)
            };

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 6,
                BackColor = BgCard
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));              // 0: Header
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));              // 1: Model
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));              // 2: Big Watts
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, UiScale.S(18))); // 3: Bar
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));          // 4: Details
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));              // 5: Hint

            var lblHeader = new Label
            {
                Text = "CPU 处理器功耗 (RAPL)",
                Font = new Font("Microsoft YaHei UI", 9.6f, FontStyle.Bold),
                ForeColor = PowerChartControl.ColorCpu,
                AutoSize = true,
                Margin = UiScale.Pad(0, 0, 0, 2)
            };

            _lblCpuName = new Label
            {
                Text = _sampler.CpuName,
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = TextSecondary,
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoEllipsis = true,
                Margin = UiScale.Pad(0, 0, 0, 4)
            };

            _lblCpuPkg = new Label
            {
                Text = "-- W",
                Font = new Font("Segoe UI", 17.5f, FontStyle.Bold),
                ForeColor = TextPrimary,
                AutoSize = true,
                Margin = UiScale.Pad(0, 0, 0, 4)
            };

            _barCpuPkg = new MeterBar
            {
                Dock = DockStyle.Fill,
                BarColor = PowerChartControl.ColorCpu,
                Margin = UiScale.Pad(0, 4, 0, 6)
            };

            var detailsStack = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                BackColor = BgCard,
                Margin = UiScale.Pad(0, 4, 0, 4)
            };
            detailsStack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            detailsStack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            detailsStack.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            _lblCpuBreakdown = new Label
            {
                Text = "核心 (PP0): -- W   |   非核心/SoC: -- W\n本次 CPU 耗电: -- Wh",
                Font = new Font("Microsoft YaHei UI", 8.8f),
                ForeColor = Color.FromArgb(203, 213, 225),
                AutoSize = true,
                Margin = UiScale.Pad(0, 2, 0, 8)
            };

            _lblCpuLoadFreq = new Label
            {
                Text = "CPU 占用: -- %   |   等效频率: -- GHz",
                Font = new Font("Microsoft YaHei UI", 8.5f),
                ForeColor = TextSecondary,
                AutoSize = true,
                Margin = Padding.Empty
            };

            detailsStack.Controls.Add(_lblCpuBreakdown, 0, 0);
            detailsStack.Controls.Add(_lblCpuLoadFreq, 0, 1);

            _lblCpuSensorHint = new Label
            {
                Text = _sampler.HasRapl ? "数据源: Windows EMI (RAPL 硬件计数器)" : "提示: 当前平台未公开 RAPL 计数器",
                Font = new Font("Microsoft YaHei UI", 7.8f),
                ForeColor = TextMuted,
                AutoSize = true,
                Margin = UiScale.Pad(0, 4, 0, 0)
            };

            layout.Controls.Add(lblHeader, 0, 0);
            layout.Controls.Add(_lblCpuName, 0, 1);
            layout.Controls.Add(_lblCpuPkg, 0, 2);
            layout.Controls.Add(_barCpuPkg, 0, 3);
            layout.Controls.Add(detailsStack, 0, 4);
            layout.Controls.Add(_lblCpuSensorHint, 0, 5);
            card.Controls.Add(layout);

            return card;
        }

        private Control BuildGpuCard()
        {
            var card = new BorderedPanel
            {
                Dock = DockStyle.Fill,
                BackColor = BgCard,
                BorderColor = BorderCard,
                Margin = UiScale.Pad(4, 0, 6, 0),
                Padding = UiScale.Pad(14, 12, 14, 10)
            };

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 6,
                BackColor = BgCard
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, UiScale.S(18)));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var lblHeader = new Label
            {
                Text = "GPU 独立显卡功耗 (NVML)",
                Font = new Font("Microsoft YaHei UI", 9.6f, FontStyle.Bold),
                ForeColor = PowerChartControl.ColorGpu,
                AutoSize = true,
                Margin = UiScale.Pad(0, 0, 0, 2)
            };

            _lblGpuName = new Label
            {
                Text = "检测显卡中...",
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = TextSecondary,
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoEllipsis = true,
                Margin = UiScale.Pad(0, 0, 0, 4)
            };

            _lblGpuPower = new Label
            {
                Text = "-- W",
                Font = new Font("Segoe UI", 17.5f, FontStyle.Bold),
                ForeColor = TextPrimary,
                AutoSize = true,
                Margin = UiScale.Pad(0, 0, 0, 4)
            };

            _barGpuPower = new MeterBar
            {
                Dock = DockStyle.Fill,
                BarColor = PowerChartControl.ColorGpu,
                Margin = UiScale.Pad(0, 4, 0, 6)
            };

            var detailsStack = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                BackColor = BgCard,
                Margin = UiScale.Pad(0, 4, 0, 4)
            };
            detailsStack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            detailsStack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            detailsStack.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            _lblGpuStats = new Label
            {
                Text = "温度: -- °C   |   负载: -- %   |   风扇: -- %",
                Font = new Font("Microsoft YaHei UI", 8.8f),
                ForeColor = Color.FromArgb(203, 213, 225),
                AutoSize = true,
                Margin = UiScale.Pad(0, 2, 0, 8)
            };

            _lblGpuClocksMem = new Label
            {
                Text = "核心频率: -- MHz\n显存占用: -- / -- MB",
                Font = new Font("Microsoft YaHei UI", 8.5f),
                ForeColor = TextSecondary,
                AutoSize = true,
                Margin = Padding.Empty
            };

            detailsStack.Controls.Add(_lblGpuStats, 0, 0);
            detailsStack.Controls.Add(_lblGpuClocksMem, 0, 1);

            _lblGpuExtra = new Label
            {
                Text = "数据源: NVIDIA NVML 硬件传感器",
                Font = new Font("Microsoft YaHei UI", 7.8f),
                ForeColor = TextMuted,
                AutoSize = true,
                Margin = UiScale.Pad(0, 4, 0, 0)
            };

            layout.Controls.Add(lblHeader, 0, 0);
            layout.Controls.Add(_lblGpuName, 0, 1);
            layout.Controls.Add(_lblGpuPower, 0, 2);
            layout.Controls.Add(_barGpuPower, 0, 3);
            layout.Controls.Add(detailsStack, 0, 4);
            layout.Controls.Add(_lblGpuExtra, 0, 5);
            card.Controls.Add(layout);

            return card;
        }

        private Control BuildProcessCard()
        {
            var card = new BorderedPanel
            {
                Dock = DockStyle.Fill,
                BackColor = BgCard,
                BorderColor = BorderCard,
                Margin = UiScale.Pad(4, 0, 0, 0),
                Padding = UiScale.Pad(14, 12, 14, 10)
            };

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                BackColor = BgCard
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var lblHeader = new Label
            {
                Text = "高负载进程排行 (CPU 功耗归因)",
                Font = new Font("Microsoft YaHei UI", 9.6f, FontStyle.Bold),
                ForeColor = Color.FromArgb(248, 250, 252),
                AutoSize = true,
                Margin = UiScale.Pad(0, 0, 0, 8)
            };

            _procTable = new ProcessTableControl
            {
                Dock = DockStyle.Fill,
                Margin = Padding.Empty
            };

            layout.Controls.Add(lblHeader, 0, 0);
            layout.Controls.Add(_procTable, 0, 1);
            card.Controls.Add(layout);
            return card;
        }

        private static Button MakeToolbarButton(string text, Color bg)
        {
            var btn = new Button
            {
                Text = text,
                AutoSize = true,
                MinimumSize = UiScale.Sz(84, 32),
                Padding = UiScale.Pad(10, 4, 10, 4),
                Margin = UiScale.Pad(8, 0, 0, 0),
                FlatStyle = FlatStyle.Flat,
                BackColor = bg,
                ForeColor = TextPrimary,
                Font = new Font("Microsoft YaHei UI", 8.6f),
                Cursor = Cursors.Hand
            };
            btn.FlatAppearance.BorderColor = BorderCard;
            btn.FlatAppearance.BorderSize = 1;
            return btn;
        }

        private void InitTrayIcon()
        {
            var menu = new ContextMenuStrip();
            menu.Items.Add("显示主窗口", null, (s, e) => RestoreFromMiniOrTray());
            menu.Items.Add("悬浮小窗模式", null, (s, e) => SwitchToMiniMode());
            menu.Items.Add("-");
            menu.Items.Add("退出", null, (s, e) => Close());

            _trayIcon = new NotifyIcon
            {
                Text = "电脑功耗监控",
                Icon = CreateLightningIcon(),
                ContextMenuStrip = menu,
                Visible = true
            };
            _trayIcon.DoubleClick += (s, e) => RestoreFromMiniOrTray();
        }

        private static Icon CreateLightningIcon()
        {
            using (var bmp = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var bg = new SolidBrush(Color.FromArgb(14, 165, 233)))
                {
                    g.FillEllipse(bg, 2, 2, 28, 28);
                }
                Point[] bolt = new[]
                {
                    new Point(18, 5),
                    new Point(9, 17),
                    new Point(16, 17),
                    new Point(13, 27),
                    new Point(23, 14),
                    new Point(16, 14)
                };
                using (var fg = new SolidBrush(Color.FromArgb(254, 240, 138)))
                {
                    g.FillPolygon(fg, bolt);
                }
                return Icon.FromHandle(bmp.GetHicon());
            }
        }

        private void OnSampleTick(object sender, EventArgs e)
        {
            if (_timer.Interval != _settings.SampleIntervalMs)
            {
                _timer.Interval = _settings.SampleIntervalMs;
            }
            PowerSnapshot snap = _sampler.Sample(true);

            _chart.AddSample(new ChartSample
            {
                Timestamp = snap.Timestamp,
                WallWatts = (float)snap.EstimatedWallWatts,
                MeasuredWatts = (float)snap.MeasuredCoreWatts,
                CpuWatts = (float)snap.Cpu.PackageWatts,
                GpuWatts = (float)snap.TotalGpuWatts
            });

            UpdateUi(snap);

            if (_miniForm != null && !_miniForm.IsDisposed && _miniForm.Visible)
            {
                _miniForm.UpdateSnapshot(snap);
            }

            if (_isRecording && _csvWriter != null)
            {
                WriteCsvRow(snap);
            }

            if (_trayIcon != null)
            {
                string tip = string.Format("整机:{0:F1}W | CPU:{1:F1}W | GPU:{2:F1}W",
                    snap.EstimatedWallWatts, snap.Cpu.PackageWatts, snap.TotalGpuWatts);
                if (tip.Length > 63) tip = tip.Substring(0, 63);
                _trayIcon.Text = tip;
            }
        }

        private void UpdateUi(PowerSnapshot snap)
        {
            string gpuTitle = snap.Gpus.Count > 0 ? snap.Gpus[0].Name : "无独立显卡";
            _lblHardware.Text = string.Format("{0} ({1}C/{2}T)  •  {3}  •  内存 {4:F1}/{5:F1} GB",
                snap.Cpu.Name, snap.Cpu.CoreCount, snap.Cpu.LogicalProcessors, gpuTitle, snap.RamUsedGb, snap.RamTotalGb);

            // Hero 1: Measured Core Power
            _lblMeasuredVal.Text = string.Format("{0:F1} W", snap.MeasuredCoreWatts);
            _lblMeasuredSub.Text = string.Format("均 {0:F1}W  |  峰 {1:F1}W  |  低 {2:F1}W",
                snap.AvgMeasuredWatts, snap.MaxMeasuredWatts, snap.MinMeasuredWatts);

            // Hero 2: Estimated Wall Power
            _lblWallVal.Text = string.Format("{0:F1} W", snap.EstimatedWallWatts);
            if (snap.Battery.Present && !snap.Battery.PowerOnline)
            {
                _lblWallSub.Text = string.Format("电池供电 {0}%  |  放电 {1:F1}W", snap.Battery.ChargePercent, snap.Battery.DischargeWatts);
            }
            else
            {
                _lblWallSub.Text = string.Format("含平台+{0:F0}W / 电源{1:F0}%效率  (峰 {2:F0}W)",
                    _settings.PlatformBaseWatts, _settings.PsuEfficiencyPercent, snap.MaxWallWatts);
            }

            // Hero 3: Session Energy & Cost (real-time peak/valley billing)
            string energyStr = snap.SessionWallWh >= 1000
                ? string.Format("{0:F3} kWh", snap.SessionWallWh / 1000.0)
                : string.Format("{0:F2} Wh", snap.SessionWallWh);
            _lblEnergyVal.Text = energyStr;
            _lblEnergySub.Text = string.Format("电费 ¥{0:F4}  |  {1} ¥{2:F3}/度  |  {3:hh\\:mm\\:ss}",
                snap.SessionCostYuan, snap.CurrentPeriodName, snap.CurrentRateYuanPerKwh, snap.SessionDuration);

            // Hero 4: Projected Daily & Monthly Cost (24h peak/valley weighted)
            double avgWallW = snap.AvgWallWatts > 0 ? snap.AvgWallWatts : snap.EstimatedWallWatts;
            double kwhPerDay = (avgWallW * 24.0) / 1000.0;
            double costPerMonth = kwhPerDay * 30.0 * snap.WeightedDailyRateYuanPerKwh;
            _lblForecastVal.Text = string.Format("¥{0:F1} /月", costPerMonth);
            _lblForecastSub.Text = string.Format("24h约 {0:F2}度  |  {1}",
                kwhPerDay, _settings.GetTariffShortSummary());

            // CPU Card
            _lblCpuPkg.Text = string.Format("{0:F1} W", snap.Cpu.PackageWatts);
            _barCpuPkg.Fraction = Math.Min(1.0, snap.Cpu.PackageWatts / 160.0);

            var sbCpu = new StringBuilder();
            if (snap.Cpu.HasCoresSensor)
            {
                sbCpu.AppendFormat("核心 (PP0): {0:F1} W   |   非核心/SoC: {1:F1} W", snap.Cpu.CoresWatts, snap.Cpu.UncoreWatts);
            }
            else
            {
                sbCpu.AppendFormat("封装总功耗 (PKG): {0:F1} W", snap.Cpu.PackageWatts);
            }
            if (snap.Cpu.HasIgpuSensor) sbCpu.AppendFormat("\n核显 (PP1): {0:F1} W", snap.Cpu.IgpuWatts);
            if (snap.Cpu.HasDramSensor) sbCpu.AppendFormat("   |   DRAM: {0:F1} W", snap.Cpu.DramWatts);
            sbCpu.AppendFormat("\n本次 CPU 耗电: {0:F2} Wh", snap.SessionCpuWh);
            _lblCpuBreakdown.Text = sbCpu.ToString();

            _lblCpuLoadFreq.Text = string.Format("CPU 占用: {0:F1}%   |   等效频率: {1:F2} GHz",
                snap.Cpu.UtilizationPercent, snap.Cpu.EffectiveClockMhz / 1000.0);

            // GPU Card
            if (snap.Gpus.Count > 0)
            {
                var g = snap.Gpus[0];
                _lblGpuName.Text = snap.Gpus.Count == 1 ? g.Name : string.Format("{0} (+{1} 块)", g.Name, snap.Gpus.Count - 1);
                if (g.PowerLimitWatts > 0)
                {
                    _lblGpuPower.Text = string.Format("{0:F1} W  / {1:F0} W", g.PowerWatts, g.PowerLimitWatts);
                    _barGpuPower.Fraction = Math.Min(1.0, g.PowerWatts / g.PowerLimitWatts);
                }
                else
                {
                    _lblGpuPower.Text = string.Format("{0:F1} W", g.PowerWatts);
                    _barGpuPower.Fraction = Math.Min(1.0, g.PowerWatts / 250.0);
                }

                string fanTxt = g.FanSpeedPercent >= 0 ? g.FanSpeedPercent + "%" : "N/A";
                string pStateTxt = g.PerformanceState >= 0 ? "P" + g.PerformanceState : "-";
                _lblGpuStats.Text = string.Format("温度: {0:F0}°C   |   负载: {1:F0}%   |   风扇: {2}   |   {3}",
                    g.TemperatureC, g.UtilizationPercent, fanTxt, pStateTxt);
                _lblGpuClocksMem.Text = string.Format("频率: 核心 {0:F0} MHz / 显存 {1:F0} MHz\n显存: {2:F0} / {3:F0} MB   |   本次耗电: {4:F2} Wh",
                    g.GraphicsClockMhz, g.MemoryClockMhz, g.MemoryUsedMb, g.MemoryTotalMb, snap.SessionGpuWh);
                _lblGpuExtra.Text = "数据源: " + g.Source + " 硬件传感器";
            }
            else
            {
                _lblGpuName.Text = "未检测到支持的 NVIDIA 显卡";
                _lblGpuPower.Text = "0.0 W";
                _barGpuPower.Fraction = 0;
                _lblGpuStats.Text = "如果使用核显，功耗已包含在 CPU 封装中";
                _lblGpuClocksMem.Text = "";
            }

            // Custom dark process table
            _procTable.SetProcesses(snap.TopProcesses);

            // Footer
            string recStatus = _isRecording ? ("● 正在记录 CSV: " + Path.GetFileName(_csvPath)) : "未记录日志";
            string tariffFooter = _settings.UsePeakValleyPricing
                ? string.Format("当前{0} ({1:00}:00-{2:00}:00峰) ¥{3:F3}/度, 24h均价 ¥{4:F3}/度",
                    snap.CurrentPeriodName, _settings.PeakStartHour, _settings.PeakEndHour, snap.CurrentRateYuanPerKwh, snap.WeightedDailyRateYuanPerKwh)
                : string.Format("单一电价 ¥{0:F3}/度", snap.CurrentRateYuanPerKwh);
            _lblSystemFooter.Text = string.Format("{0}   |   采样: {1}ms   |   {2}",
                tariffFooter, _settings.SampleIntervalMs, recStatus);
        }

        private void SwitchToMiniMode()
        {
            if (_miniForm == null || _miniForm.IsDisposed)
            {
                _miniForm = new MiniForm();
                _miniForm.RestoreRequested += (s, e) => RestoreFromMiniOrTray();
            }
            Hide();
            _miniForm.Show();
            _miniForm.BringToFront();
        }

        private void RestoreFromMiniOrTray()
        {
            if (_miniForm != null && !_miniForm.IsDisposed)
            {
                _miniForm.Hide();
            }
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
        }

        private void ToggleCsvRecording()
        {
            if (!_isRecording)
            {
                try
                {
                    string logDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs");
                    Directory.CreateDirectory(logDir);
                    _csvPath = Path.Combine(logDir, "power_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".csv");
                    _csvWriter = new StreamWriter(_csvPath, false, new UTF8Encoding(true));
                    _csvWriter.WriteLine("Timestamp,TariffPeriod,Rate_YuanPerKwh,EstimatedWall_W,MeasuredCore_W,CpuPackage_W,CpuCores_W,CpuUncore_W,CpuUtil_Pct,GpuPower_W,GpuTemp_C,GpuUtil_Pct,SessionWall_Wh,SessionCost_Yuan");
                    _csvWriter.Flush();
                    _isRecording = true;
                    _btnRecord.Text = "⏹ 停止记录";
                    _btnRecord.BackColor = Color.FromArgb(185, 28, 28);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("无法创建 CSV 文件: " + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            else
            {
                StopCsvRecording();
                MessageBox.Show("功耗日志已保存至:\n" + _csvPath, "记录完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void WriteCsvRow(PowerSnapshot s)
        {
            try
            {
                double gTemp = s.Gpus.Count > 0 ? s.Gpus[0].TemperatureC : 0;
                double gUtil = s.Gpus.Count > 0 ? s.Gpus[0].UtilizationPercent : 0;
                _csvWriter.WriteLine(string.Format(CultureInfo.InvariantCulture,
                    "{0:yyyy-MM-dd HH:mm:ss},{1},{2:F3},{3:F2},{4:F2},{5:F2},{6:F2},{7:F2},{8:F1},{9:F2},{10:F0},{11:F0},{12:F4},{13:F5}",
                    s.Timestamp, _settings.GetPeriodCode(s.Timestamp), s.CurrentRateYuanPerKwh,
                    s.EstimatedWallWatts, s.MeasuredCoreWatts,
                    s.Cpu.PackageWatts, s.Cpu.CoresWatts, s.Cpu.UncoreWatts, s.Cpu.UtilizationPercent,
                    s.TotalGpuWatts, gTemp, gUtil, s.SessionWallWh, s.SessionCostYuan));
                _csvWriter.Flush();
            }
            catch { }
        }

        private void StopCsvRecording()
        {
            _isRecording = false;
            if (_csvWriter != null)
            {
                try { _csvWriter.Flush(); _csvWriter.Dispose(); } catch { }
                _csvWriter = null;
            }
            if (_btnRecord != null && !_btnRecord.IsDisposed)
            {
                _btnRecord.Text = "开始记录 CSV";
                _btnRecord.BackColor = BtnBg;
            }
        }

        private void OpenSettings()
        {
            using (var dlg = new SettingsDialog(_settings))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _settings.PlatformBaseWatts = dlg.ResultSettings.PlatformBaseWatts;
                    _settings.PsuEfficiencyPercent = dlg.ResultSettings.PsuEfficiencyPercent;
                    _settings.ElectricityPriceYuanPerKwh = dlg.ResultSettings.ElectricityPriceYuanPerKwh;
                    _settings.UsePeakValleyPricing = dlg.ResultSettings.UsePeakValleyPricing;
                    _settings.ShanghaiTier = dlg.ResultSettings.ShanghaiTier;
                    _settings.PeakStartHour = dlg.ResultSettings.PeakStartHour;
                    _settings.PeakEndHour = dlg.ResultSettings.PeakEndHour;
                    _settings.PeakPriceYuanPerKwh = dlg.ResultSettings.PeakPriceYuanPerKwh;
                    _settings.ValleyPriceYuanPerKwh = dlg.ResultSettings.ValleyPriceYuanPerKwh;
                    _settings.SampleIntervalMs = dlg.ResultSettings.SampleIntervalMs;
                    _settings.Save();
                    _timer.Interval = _settings.SampleIntervalMs;
                }
            }
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            StopCsvRecording();
            _timer.Stop();
            _timer.Dispose();
            _sampler.Dispose();

            if (_miniForm != null && !_miniForm.IsDisposed)
            {
                _miniForm.Close();
                _miniForm.Dispose();
            }

            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
            }
        }

        private sealed class BorderedPanel : Panel
        {
            public Color BorderColor { get; set; }
            public Color AccentColor { get; set; }

            public BorderedPanel()
            {
                BorderColor = Color.FromArgb(36, 44, 61);
                AccentColor = Color.Transparent;
                DoubleBuffered = true;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                using (var pen = new Pen(BorderColor, 1f))
                {
                    e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
                }
                if (AccentColor != Color.Transparent)
                {
                    using (var brush = new SolidBrush(AccentColor))
                    {
                        e.Graphics.FillRectangle(brush, 0, 0, Width, UiScale.S(3));
                    }
                }
            }
        }

        private sealed class MeterBar : Control
        {
            private double _fraction;
            public Color BarColor { get; set; }

            public double Fraction
            {
                get { return _fraction; }
                set
                {
                    double clamped = Math.Max(0.0, Math.Min(1.0, value));
                    if (Math.Abs(clamped - _fraction) > 0.002)
                    {
                        _fraction = clamped;
                        Invalidate();
                    }
                }
            }

            public MeterBar()
            {
                DoubleBuffered = true;
                BarColor = Color.FromArgb(56, 189, 248);
                Height = UiScale.S(8);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (var track = new SolidBrush(Color.FromArgb(30, 41, 59)))
                using (var fill = new SolidBrush(BarColor))
                {
                    e.Graphics.FillRectangle(track, 0, 0, Width, Height);
                    int fillW = (int)(Width * _fraction);
                    if (fillW > 0)
                    {
                        e.Graphics.FillRectangle(fill, 0, 0, fillW, Height);
                    }
                }
            }
        }
    }
}
