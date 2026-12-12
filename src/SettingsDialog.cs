using System;
using System.Drawing;
using System.Windows.Forms;

namespace PowerMonitor
{
    public sealed class SettingsDialog : Form
    {
        private readonly NumericUpDown _numBaseW;
        private readonly NumericUpDown _numPsuEff;
        private readonly ComboBox _cmbInterval;

        private readonly CheckBox _chkTou;
        private readonly ComboBox _cmbTier;
        private readonly NumericUpDown _numPeakPrice;
        private readonly NumericUpDown _numValleyPrice;
        private readonly NumericUpDown _numPeakStart;
        private readonly NumericUpDown _numPeakEnd;
        private readonly Label _lblBlendedHint;

        private bool _updatingUi;

        public AppSettings ResultSettings { get; private set; }

        public SettingsDialog(AppSettings current)
        {
            ResultSettings = current.Clone();

            Text = "功耗估算与上海峰谷电价设置";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = UiScale.Sz(560, 520);
            BackColor = Color.FromArgb(20, 24, 34);
            ForeColor = Color.FromArgb(235, 240, 250);
            Font = new Font("Microsoft YaHei UI", 9.0f);

            HandleCreated += (s, e) => UiScale.EnableDarkTitleBar(this);

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = UiScale.Pad(22, 16, 22, 16),
                ColumnCount = 1,
                RowCount = 6,
                BackColor = BackColor
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));   // 0: Section 1 title
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));   // 1: Section 1 grid
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));   // 2: Section 2 title
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); // 3: Section 2 grid
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));   // 4: Blended rate hint
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));   // 5: Footer buttons
            Controls.Add(root);

            // Section 1: Power Estimation
            root.Controls.Add(MakeSectionTitle("1. 整机插座功耗估算", "公式: (CPU + GPU + 平台基础功耗) ÷ 电源转换效率"), 0, 0);

            var grid1 = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                ColumnCount = 2,
                RowCount = 3,
                Margin = UiScale.Pad(0, 4, 0, 12),
                BackColor = BackColor
            };
            grid1.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 70));
            grid1.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));
            for (int i = 0; i < 3; i++) grid1.RowStyles.Add(new RowStyle(SizeType.Absolute, UiScale.S(34)));

            _numBaseW = MakeNumeric(0, 300, 1, 5, (decimal)current.PlatformBaseWatts);
            _numPsuEff = MakeNumeric(60, 100, 1, 1, (decimal)current.PsuEfficiencyPercent);

            _cmbInterval = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Anchor = AnchorStyles.Left | AnchorStyles.Right,
                BackColor = Color.FromArgb(30, 37, 52),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat
            };
            _cmbInterval.Items.AddRange(new object[] { "500 ms", "1000 ms", "2000 ms" });
            if (current.SampleIntervalMs <= 600) _cmbInterval.SelectedIndex = 0;
            else if (current.SampleIntervalMs <= 1500) _cmbInterval.SelectedIndex = 1;
            else _cmbInterval.SelectedIndex = 2;

            grid1.Controls.Add(MakeRowLabel("平台基础功耗 (主板/内存/SSD/风扇, W):"), 0, 0);
            grid1.Controls.Add(_numBaseW, 1, 0);
            grid1.Controls.Add(MakeRowLabel("电源转换效率 (80+金牌约88%, %):"), 0, 1);
            grid1.Controls.Add(_numPsuEff, 1, 1);
            grid1.Controls.Add(MakeRowLabel("采样刷新间隔:"), 0, 2);
            grid1.Controls.Add(_cmbInterval, 1, 2);
            root.Controls.Add(grid1, 0, 1);

            // Section 2: Shanghai Peak/Valley Tariff
            root.Controls.Add(MakeSectionTitle("2. 电费计价（上海居民阶梯峰谷分时）", "上海默认峰时 06:00–22:00（16h），谷时 22:00–次日06:00（8h）"), 0, 2);

            var grid2 = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 5,
                Margin = UiScale.Pad(0, 4, 0, 6),
                BackColor = BackColor
            };
            grid2.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56));
            grid2.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44));
            for (int i = 0; i < 5; i++) grid2.RowStyles.Add(new RowStyle(SizeType.Absolute, UiScale.S(34)));

            _chkTou = new CheckBox
            {
                Text = "启用峰谷分时电价（取消勾选则按峰时/平价单一电价计费）",
                Checked = current.UsePeakValleyPricing,
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                ForeColor = Color.FromArgb(241, 245, 249)
            };
            _chkTou.CheckedChanged += (s, e) => UpdateTouState();

            _cmbTier = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Anchor = AnchorStyles.Left | AnchorStyles.Right,
                BackColor = Color.FromArgb(30, 37, 52),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat
            };
            _cmbTier.Items.AddRange(new object[]
            {
                "上海第一档 (0~3120度/年: 0.617 / 0.307)",
                "上海第二档 (3120~4800度/年: 0.677 / 0.337)",
                "上海第三档 (>4800度/年: 0.977 / 0.487)",
                "自定义峰谷电价"
            });
            _cmbTier.SelectedIndex = current.ShanghaiTier >= 1 && current.ShanghaiTier <= 3 ? current.ShanghaiTier - 1 : 3;
            _cmbTier.SelectedIndexChanged += OnTierChanged;

            _numPeakPrice = MakeNumeric(0.001m, 10m, 3, 0.010m, (decimal)current.PeakPriceYuanPerKwh);
            _numValleyPrice = MakeNumeric(0.001m, 10m, 3, 0.010m, (decimal)current.ValleyPriceYuanPerKwh);

            _numPeakPrice.ValueChanged += OnManualTariffEdited;
            _numValleyPrice.ValueChanged += OnManualTariffEdited;

            var timeFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                WrapContents = false,
                Margin = Padding.Empty,
                BackColor = BackColor
            };
            _numPeakStart = MakeNumeric(0, 23, 0, 1, current.PeakStartHour);
            _numPeakStart.Width = UiScale.S(58);
            _numPeakEnd = MakeNumeric(0, 23, 0, 1, current.PeakEndHour);
            _numPeakEnd.Width = UiScale.S(58);
            _numPeakStart.ValueChanged += OnManualTariffEdited;
            _numPeakEnd.ValueChanged += OnManualTariffEdited;

            timeFlow.Controls.Add(_numPeakStart);
            timeFlow.Controls.Add(new Label { Text = ":00 至", AutoSize = true, Margin = UiScale.Pad(4, 6, 4, 0), ForeColor = Color.FromArgb(148, 163, 184) });
            timeFlow.Controls.Add(_numPeakEnd);
            timeFlow.Controls.Add(new Label { Text = ":00", AutoSize = true, Margin = UiScale.Pad(4, 6, 0, 0), ForeColor = Color.FromArgb(148, 163, 184) });

            grid2.Controls.Add(_chkTou, 0, 0);
            grid2.SetColumnSpan(_chkTou, 2);

            grid2.Controls.Add(MakeRowLabel("上海居民阶梯档位预设:"), 0, 1);
            grid2.Controls.Add(_cmbTier, 1, 1);

            grid2.Controls.Add(MakeRowLabel("峰时电价 / 单一电价 (元/度):"), 0, 2);
            grid2.Controls.Add(_numPeakPrice, 1, 2);

            grid2.Controls.Add(MakeRowLabel("谷时电价 (元/度):"), 0, 3);
            grid2.Controls.Add(_numValleyPrice, 1, 3);

            grid2.Controls.Add(MakeRowLabel("峰时段范围 (其余为谷时):"), 0, 4);
            grid2.Controls.Add(timeFlow, 1, 4);

            root.Controls.Add(grid2, 0, 3);

            _lblBlendedHint = new Label
            {
                AutoSize = true,
                ForeColor = Color.FromArgb(56, 189, 248),
                Font = new Font("Microsoft YaHei UI", 8.5f),
                Margin = UiScale.Pad(0, 2, 0, 10)
            };
            root.Controls.Add(_lblBlendedHint, 0, 4);

            // Footer buttons
            var footer = new Panel { Dock = DockStyle.Fill, Height = UiScale.S(42), BackColor = BackColor };

            var btnReset = MakeButton("恢复上海1档默认", Color.FromArgb(42, 50, 68), Color.FromArgb(226, 232, 240));
            btnReset.Dock = DockStyle.Left;
            btnReset.Click += (s, e) =>
            {
                _updatingUi = true;
                _numBaseW.Value = 35;
                _numPsuEff.Value = 88;
                _cmbInterval.SelectedIndex = 1;
                _chkTou.Checked = true;
                _cmbTier.SelectedIndex = 0;
                _numPeakPrice.Value = 0.617m;
                _numValleyPrice.Value = 0.307m;
                _numPeakStart.Value = 6;
                _numPeakEnd.Value = 22;
                _updatingUi = false;
                UpdateTouState();
            };
            footer.Controls.Add(btnReset);

            var rightBtns = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                AutoSize = true,
                WrapContents = false,
                BackColor = BackColor
            };

            var btnCancel = MakeButton("取消", Color.FromArgb(42, 50, 68), Color.FromArgb(226, 232, 240));
            btnCancel.DialogResult = DialogResult.Cancel;

            var btnSave = MakeButton("保存应用", Color.FromArgb(14, 165, 233), Color.White);
            btnSave.Click += (s, e) =>
            {
                ResultSettings.PlatformBaseWatts = (double)_numBaseW.Value;
                ResultSettings.PsuEfficiencyPercent = (double)_numPsuEff.Value;
                ResultSettings.SampleIntervalMs = _cmbInterval.SelectedIndex == 0 ? 500 : (_cmbInterval.SelectedIndex == 2 ? 2000 : 1000);
                ResultSettings.UsePeakValleyPricing = _chkTou.Checked;
                ResultSettings.ShanghaiTier = _cmbTier.SelectedIndex < 3 ? _cmbTier.SelectedIndex + 1 : 0;
                ResultSettings.PeakPriceYuanPerKwh = (double)_numPeakPrice.Value;
                ResultSettings.ValleyPriceYuanPerKwh = (double)_numValleyPrice.Value;
                ResultSettings.ElectricityPriceYuanPerKwh = (double)_numPeakPrice.Value;
                ResultSettings.PeakStartHour = (int)_numPeakStart.Value;
                ResultSettings.PeakEndHour = (int)_numPeakEnd.Value;
                ResultSettings.Sanitize();
                DialogResult = DialogResult.OK;
                Close();
            };

            rightBtns.Controls.Add(btnCancel);
            rightBtns.Controls.Add(btnSave);
            footer.Controls.Add(rightBtns);
            root.Controls.Add(footer, 0, 5);

            AcceptButton = btnSave;
            CancelButton = btnCancel;

            UpdateTouState();
        }

        private void OnTierChanged(object sender, EventArgs e)
        {
            if (_updatingUi) return;
            int idx = _cmbTier.SelectedIndex;
            if (idx >= 0 && idx <= 2)
            {
                var tmp = new AppSettings();
                tmp.ApplyShanghaiTier(idx + 1);
                _updatingUi = true;
                _numPeakPrice.Value = (decimal)tmp.PeakPriceYuanPerKwh;
                _numValleyPrice.Value = (decimal)tmp.ValleyPriceYuanPerKwh;
                _numPeakStart.Value = tmp.PeakStartHour;
                _numPeakEnd.Value = tmp.PeakEndHour;
                _updatingUi = false;
            }
            UpdateBlendedHint();
        }

        private void OnManualTariffEdited(object sender, EventArgs e)
        {
            if (_updatingUi) return;
            _updatingUi = true;
            _cmbTier.SelectedIndex = 3; // Custom
            _updatingUi = false;
            UpdateBlendedHint();
        }

        private void UpdateTouState()
        {
            bool tou = _chkTou.Checked;
            _cmbTier.Enabled = tou;
            _numValleyPrice.Enabled = tou;
            _numPeakStart.Enabled = tou;
            _numPeakEnd.Enabled = tou;
            UpdateBlendedHint();
        }

        private void UpdateBlendedHint()
        {
            var preview = new AppSettings
            {
                UsePeakValleyPricing = _chkTou.Checked,
                PeakPriceYuanPerKwh = (double)_numPeakPrice.Value,
                ValleyPriceYuanPerKwh = (double)_numValleyPrice.Value,
                ElectricityPriceYuanPerKwh = (double)_numPeakPrice.Value,
                PeakStartHour = (int)_numPeakStart.Value,
                PeakEndHour = (int)_numPeakEnd.Value
            };

            DateTime now = DateTime.Now;
            if (preview.UsePeakValleyPricing)
            {
                int peakH = preview.GetPeakHoursPerDay();
                int valleyH = 24 - peakH;
                _lblBlendedHint.Text = string.Format("当前时刻为 [{0} ¥{1:F3}/度]  |  24h加权均价: ¥{2:F3}/度 ({3}h峰 + {4}h谷)",
                    preview.GetPeriodLabel(now), preview.GetPriceAt(now), preview.GetWeightedDailyPrice(), peakH, valleyH);
            }
            else
            {
                _lblBlendedHint.Text = string.Format("当前按单一平价计费: ¥{0:F3}/度（不分峰谷时段）", preview.ElectricityPriceYuanPerKwh);
            }
        }

        private Control MakeSectionTitle(string title, string sub)
        {
            var panel = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                ColumnCount = 1,
                RowCount = 2,
                Margin = UiScale.Pad(0, 0, 0, 4),
                BackColor = BackColor
            };
            panel.Controls.Add(new Label
            {
                Text = title,
                Font = new Font("Microsoft YaHei UI", 10.2f, FontStyle.Bold),
                ForeColor = Color.FromArgb(248, 250, 252),
                AutoSize = true
            }, 0, 0);
            panel.Controls.Add(new Label
            {
                Text = sub,
                Font = new Font("Microsoft YaHei UI", 8.2f),
                ForeColor = Color.FromArgb(148, 163, 184),
                AutoSize = true,
                Margin = UiScale.Pad(0, 2, 0, 0)
            }, 0, 1);
            return panel;
        }

        private static Label MakeRowLabel(string text)
        {
            return new Label
            {
                Text = text,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = Color.FromArgb(203, 213, 225)
            };
        }

        private static NumericUpDown MakeNumeric(decimal min, decimal max, int decimals, decimal inc, decimal val)
        {
            if (val < min) val = min;
            if (val > max) val = max;
            return new NumericUpDown
            {
                Anchor = AnchorStyles.Left | AnchorStyles.Right,
                Minimum = min,
                Maximum = max,
                DecimalPlaces = decimals,
                Increment = inc,
                Value = val,
                BackColor = Color.FromArgb(30, 37, 52),
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle
            };
        }

        private static Button MakeButton(string text, Color bg, Color fg)
        {
            var btn = new Button
            {
                Text = text,
                AutoSize = true,
                MinimumSize = UiScale.Sz(88, 34),
                Padding = UiScale.Pad(12, 4, 12, 4),
                Margin = UiScale.Pad(8, 0, 0, 0),
                FlatStyle = FlatStyle.Flat,
                BackColor = bg,
                ForeColor = fg,
                Cursor = Cursors.Hand
            };
            btn.FlatAppearance.BorderSize = 0;
            return btn;
        }
    }
}
