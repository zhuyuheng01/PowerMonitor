using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PowerMonitor
{
    public sealed class MiniForm : Form
    {
        private bool _dragging;
        private Point _dragStart;

        private double _wallW;
        private double _measuredW;
        private double _cpuW;
        private double _gpuW;
        private double _gpuTemp;
        private bool _hasGpu;

        private Rectangle _expandBtnRect;

        public event EventHandler RestoreRequested;

        public MiniForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            TopMost = true;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Size = UiScale.Sz(404, 54);
            BackColor = Color.FromArgb(15, 20, 30);
            Opacity = 0.95;
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);

            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(area.Right - Width - UiScale.S(20), area.Top + UiScale.S(18));

            UpdateRegion();

            var menu = new ContextMenuStrip();
            menu.Items.Add("展开主窗口", null, (s, e) => RequestRestore());
            menu.Items.Add("置顶开关", null, (s, e) => TopMost = !TopMost);
            ContextMenuStrip = menu;
        }

        private void UpdateRegion()
        {
            using (var path = new GraphicsPath())
            {
                int r = UiScale.S(12);
                int d = r * 2;
                path.AddArc(0, 0, d, d, 180, 90);
                path.AddArc(Width - d, 0, d, d, 270, 90);
                path.AddArc(Width - d, Height - d, d, d, 0, 90);
                path.AddArc(0, Height - d, d, d, 90, 90);
                path.CloseFigure();
                Region = new Region(path);
            }
        }

        public void UpdateSnapshot(PowerSnapshot snap)
        {
            if (snap == null) return;
            _wallW = snap.EstimatedWallWatts;
            _measuredW = snap.MeasuredCoreWatts;
            _cpuW = snap.Cpu.PackageWatts;
            _gpuW = snap.TotalGpuWatts;
            _hasGpu = snap.Gpus.Count > 0;
            _gpuTemp = _hasGpu ? snap.Gpus[0].TemperatureC : 0;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                if (_expandBtnRect.Contains(e.Location))
                {
                    RequestRestore();
                    return;
                }
                _dragging = true;
                _dragStart = e.Location;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Cursor = _expandBtnRect.Contains(e.Location) ? Cursors.Hand : Cursors.SizeAll;
            if (_dragging)
            {
                Point cur = PointToScreen(e.Location);
                Location = new Point(cur.X - _dragStart.X, cur.Y - _dragStart.Y);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _dragging = false;
        }

        protected override void OnDoubleClick(EventArgs e)
        {
            base.OnDoubleClick(e);
            RequestRestore();
        }

        private void RequestRestore()
        {
            var handler = RestoreRequested;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            using (var bg = new SolidBrush(Color.FromArgb(17, 23, 36)))
            using (var border = new Pen(Color.FromArgb(56, 72, 102), UiScale.Sf(1.5f)))
            {
                g.FillRectangle(bg, 0, 0, Width, Height);
                g.DrawRectangle(border, 1, 1, Width - 3, Height - 3);
            }

            using (var lblFont = new Font("Microsoft YaHei UI", 7.8f))
            using (var valFont = new Font("Segoe UI", 10.5f, FontStyle.Bold))
            using (var muted = new SolidBrush(Color.FromArgb(148, 163, 184)))
            using (var sepPen = new Pen(Color.FromArgb(42, 52, 72), 1f))
            {
                int btnW = UiScale.S(34);
                int padL = UiScale.S(12);
                int usableW = Width - btnW - padL * 2;
                int colW = usableW / 4;

                int x0 = padL;
                int x1 = x0 + colW;
                int x2 = x1 + colW;
                int x3 = x2 + colW;

                int sepPad = UiScale.S(10);
                DrawMetric(g, x0, colW, "整机估算", string.Format("{0:F1}W", _wallW), PowerChartControl.ColorWall, lblFont, valFont, muted);
                g.DrawLine(sepPen, x1 - UiScale.S(4), sepPad, x1 - UiScale.S(4), Height - sepPad);

                DrawMetric(g, x1 + UiScale.S(2), colW, "CPU", string.Format("{0:F1}W", _cpuW), PowerChartControl.ColorCpu, lblFont, valFont, muted);
                g.DrawLine(sepPen, x2 - UiScale.S(4), sepPad, x2 - UiScale.S(4), Height - sepPad);

                string gpuLabel = _hasGpu ? string.Format("GPU {0:F0}°C", _gpuTemp) : "GPU";
                DrawMetric(g, x2 + UiScale.S(2), colW, gpuLabel, string.Format("{0:F1}W", _gpuW), PowerChartControl.ColorGpu, lblFont, valFont, muted);
                g.DrawLine(sepPen, x3 - UiScale.S(4), sepPad, x3 - UiScale.S(4), Height - sepPad);

                DrawMetric(g, x3 + UiScale.S(2), colW, "实测核心", string.Format("{0:F1}W", _measuredW), PowerChartControl.ColorMeasured, lblFont, valFont, muted);

                int btnH = UiScale.S(30);
                _expandBtnRect = new Rectangle(Width - btnW - UiScale.S(8), (Height - btnH) / 2, btnW, btnH);
                using (var btnBg = new SolidBrush(Color.FromArgb(30, 41, 59)))
                using (var btnTxt = new SolidBrush(Color.FromArgb(203, 213, 225)))
                using (var iconFont = new Font("Segoe UI", 10f, FontStyle.Bold))
                {
                    g.FillRectangle(btnBg, _expandBtnRect);
                    var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    g.DrawString("↗", iconFont, btnTxt, _expandBtnRect, sf);
                }
            }
        }

        private void DrawMetric(Graphics g, int x, int colW, string title, string value, Color accent, Font lblFont, Font valFont, Brush muted)
        {
            int topH = lblFont.Height;
            int totalH = topH + valFont.Height;
            int startY = Math.Max(UiScale.S(3), (Height - totalH) / 2);

            g.DrawString(title, lblFont, muted, x, startY);
            using (var valBrush = new SolidBrush(accent))
            {
                g.DrawString(value, valFont, valBrush, x, startY + topH - UiScale.S(1));
            }
        }
    }
}
