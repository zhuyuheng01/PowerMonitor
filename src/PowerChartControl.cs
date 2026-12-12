using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PowerMonitor
{
    public sealed class PowerChartControl : Control
    {
        private readonly List<ChartSample> _samples = new List<ChartSample>();
        private int _windowSeconds = 300;
        private Point _mousePos;
        private bool _isMouseInside;

        public bool ShowWall { get; set; }
        public bool ShowMeasured { get; set; }
        public bool ShowCpu { get; set; }
        public bool ShowGpu { get; set; }

        public int WindowSeconds
        {
            get { return _windowSeconds; }
            set
            {
                _windowSeconds = Math.Max(30, Math.Min(3600, value));
                Invalidate();
            }
        }

        public static readonly Color ColorWall = Color.FromArgb(245, 158, 11);      // Amber
        public static readonly Color ColorMeasured = Color.FromArgb(56, 189, 248);  // Sky Cyan
        public static readonly Color ColorCpu = Color.FromArgb(129, 140, 248);      // Indigo
        public static readonly Color ColorGpu = Color.FromArgb(52, 211, 153);       // Emerald

        private static readonly Color BgColor = Color.FromArgb(18, 22, 31);
        private static readonly Color GridColor = Color.FromArgb(35, 43, 59);
        private static readonly Color AxisTextColor = Color.FromArgb(148, 163, 184);

        public PowerChartControl()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = BgColor;

            ShowWall = true;
            ShowMeasured = true;
            ShowCpu = true;
            ShowGpu = true;
        }

        public void AddSample(ChartSample sample)
        {
            _samples.Add(sample);

            DateTime cutoff = sample.Timestamp.AddSeconds(-3650);
            if (_samples.Count > 10 && _samples[0].Timestamp < cutoff)
            {
                int removeCount = 0;
                while (removeCount < _samples.Count && _samples[removeCount].Timestamp < cutoff)
                {
                    removeCount++;
                }
                if (removeCount > 0)
                {
                    _samples.RemoveRange(0, removeCount);
                }
            }

            Invalidate();
        }

        public void Clear()
        {
            _samples.Clear();
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            _mousePos = e.Location;
            _isMouseInside = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _isMouseInside = false;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            int w = ClientSize.Width;
            int h = ClientSize.Height;
            if (w < 100 || h < 80) return;

            using (var bgBrush = new SolidBrush(BgColor))
            {
                g.FillRectangle(bgBrush, 0, 0, w, h);
            }

            DateTime endTime = _samples.Count > 0 ? _samples[_samples.Count - 1].Timestamp : DateTime.Now;
            DateTime startTime = endTime.AddSeconds(-_windowSeconds);

            var visible = new List<ChartSample>();
            for (int i = 0; i < _samples.Count; i++)
            {
                if (_samples[i].Timestamp >= startTime)
                {
                    visible.Add(_samples[i]);
                }
            }

            float maxVal = 50f;
            foreach (var s in visible)
            {
                if (ShowWall && s.WallWatts > maxVal) maxVal = s.WallWatts;
                if (ShowMeasured && s.MeasuredWatts > maxVal) maxVal = s.MeasuredWatts;
                if (ShowCpu && s.CpuWatts > maxVal) maxVal = s.CpuWatts;
                if (ShowGpu && s.GpuWatts > maxVal) maxVal = s.GpuWatts;
            }
            float yMax = ComputeNiceYMax(maxVal * 1.18f);

            using (var axisFont = new Font("Segoe UI", 8.5f))
            using (var gridPen = new Pen(GridColor, 1f))
            using (var dashPen = new Pen(GridColor, 1f) { DashStyle = DashStyle.Dot })
            using (var textBrush = new SolidBrush(AxisTextColor))
            {
                // Dynamically measure margins so labels NEVER clip at any DPI
                string sampleYLabel = string.Format("{0:0}W", yMax);
                SizeF yLblSz = g.MeasureString(sampleYLabel, axisFont);
                int padLeft = (int)Math.Ceiling(yLblSz.Width) + UiScale.S(14);
                int padRight = UiScale.S(18);
                int padTop = (int)Math.Ceiling(yLblSz.Height / 2f) + UiScale.S(6);
                int padBottom = (int)Math.Ceiling(yLblSz.Height) + UiScale.S(10);

                Rectangle plot = new Rectangle(
                    padLeft,
                    padTop,
                    Math.Max(20, w - padLeft - padRight),
                    Math.Max(20, h - padTop - padBottom));

                // Horizontal grid & Y labels
                int ySteps = 4;
                for (int i = 0; i <= ySteps; i++)
                {
                    float frac = (float)i / ySteps;
                    float y = plot.Bottom - frac * plot.Height;
                    float val = frac * yMax;

                    g.DrawLine(i == 0 ? gridPen : dashPen, plot.Left, y, plot.Right, y);

                    string lbl = string.Format("{0:0}W", val);
                    SizeF sz = g.MeasureString(lbl, axisFont);
                    g.DrawString(lbl, axisFont, textBrush, plot.Left - sz.Width - UiScale.S(8), y - sz.Height / 2f);
                }

                // Vertical grid & X time labels
                int xSteps = 4;
                for (int i = 0; i <= xSteps; i++)
                {
                    float frac = (float)i / xSteps;
                    float x = plot.Left + frac * plot.Width;
                    if (i > 0 && i < xSteps)
                    {
                        g.DrawLine(dashPen, x, plot.Top, x, plot.Bottom);
                    }

                    DateTime t = startTime.AddSeconds(_windowSeconds * frac);
                    string tLbl = t.ToString("HH:mm:ss");
                    SizeF sz = g.MeasureString(tLbl, axisFont);
                    float tx = Math.Max(plot.Left, Math.Min(plot.Right - sz.Width, x - sz.Width / 2f));
                    g.DrawString(tLbl, axisFont, textBrush, tx, plot.Bottom + UiScale.S(5));
                }

                if (visible.Count == 0)
                {
                    using (var waitFont = new Font("Microsoft YaHei UI", 9.5f))
                    using (var waitBrush = new SolidBrush(Color.FromArgb(130, 148, 163, 184)))
                    {
                        string msg = "正在采集实时功耗数据...";
                        SizeF sz = g.MeasureString(msg, waitFont);
                        g.DrawString(msg, waitFont, waitBrush, plot.Left + (plot.Width - sz.Width) / 2f, plot.Top + (plot.Height - sz.Height) / 2f);
                    }
                    return;
                }

                PointF[] ptsWall = new PointF[visible.Count];
                PointF[] ptsMeasured = new PointF[visible.Count];
                PointF[] ptsCpu = new PointF[visible.Count];
                PointF[] ptsGpu = new PointF[visible.Count];

                for (int i = 0; i < visible.Count; i++)
                {
                    double secFromStart = (visible[i].Timestamp - startTime).TotalSeconds;
                    float x = plot.Left + (float)(Math.Max(0, Math.Min(_windowSeconds, secFromStart)) / _windowSeconds) * plot.Width;

                    ptsWall[i] = new PointF(x, ValueToY(visible[i].WallWatts, yMax, plot));
                    ptsMeasured[i] = new PointF(x, ValueToY(visible[i].MeasuredWatts, yMax, plot));
                    ptsCpu[i] = new PointF(x, ValueToY(visible[i].CpuWatts, yMax, plot));
                    ptsGpu[i] = new PointF(x, ValueToY(visible[i].GpuWatts, yMax, plot));
                }

                Region oldClip = g.Clip;
                g.SetClip(new Rectangle(plot.Left, plot.Top - UiScale.S(2), plot.Width + UiScale.S(2), plot.Height + UiScale.S(4)));

                float lineW = Math.Max(1.6f, UiScale.Sf(1.8f));
                if (ShowWall) DrawSeries(g, ptsWall, plot, ColorWall, lineW, true);
                if (ShowMeasured) DrawSeries(g, ptsMeasured, plot, ColorMeasured, lineW * 1.1f, true);
                if (ShowCpu) DrawSeries(g, ptsCpu, plot, ColorCpu, lineW * 0.9f, false);
                if (ShowGpu) DrawSeries(g, ptsGpu, plot, ColorGpu, lineW * 0.9f, false);

                g.Clip = oldClip;

                // Hover crosshair & tooltip
                if (_isMouseInside && plot.Contains(_mousePos) && visible.Count > 0)
                {
                    int nearest = 0;
                    float bestDist = float.MaxValue;
                    for (int i = 0; i < visible.Count; i++)
                    {
                        float d = Math.Abs(ptsMeasured[i].X - _mousePos.X);
                        if (d < bestDist)
                        {
                            bestDist = d;
                            nearest = i;
                        }
                    }

                    ChartSample hs = visible[nearest];
                    float hx = ptsMeasured[nearest].X;

                    using (var crossPen = new Pen(Color.FromArgb(120, 203, 213, 225), 1f) { DashStyle = DashStyle.Dash })
                    {
                        g.DrawLine(crossPen, hx, plot.Top, hx, plot.Bottom);
                    }

                    if (ShowWall) DrawDot(g, ptsWall[nearest], ColorWall);
                    if (ShowMeasured) DrawDot(g, ptsMeasured[nearest], ColorMeasured);
                    if (ShowCpu) DrawDot(g, ptsCpu[nearest], ColorCpu);
                    if (ShowGpu) DrawDot(g, ptsGpu[nearest], ColorGpu);

                    DrawTooltip(g, plot, hx, hs);
                }
            }
        }

        private static float ValueToY(float val, float yMax, Rectangle plot)
        {
            float clamped = Math.Max(0, Math.Min(yMax, val));
            return plot.Bottom - (clamped / yMax) * plot.Height;
        }

        private static void DrawSeries(Graphics g, PointF[] pts, Rectangle plot, Color color, float thickness, bool fillArea)
        {
            if (pts.Length == 1)
            {
                DrawDot(g, pts[0], color);
                return;
            }

            if (fillArea && pts.Length >= 2)
            {
                using (var path = new GraphicsPath())
                {
                    path.AddLines(pts);
                    path.AddLine(pts[pts.Length - 1].X, plot.Bottom, pts[0].X, plot.Bottom);
                    path.CloseFigure();

                    using (var grad = new LinearGradientBrush(
                        new Point(0, plot.Top),
                        new Point(0, plot.Bottom),
                        Color.FromArgb(44, color),
                        Color.FromArgb(2, color)))
                    {
                        g.FillPath(grad, path);
                    }
                }
            }

            using (var pen = new Pen(color, thickness) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawLines(pen, pts);
            }
        }

        private static void DrawDot(Graphics g, PointF p, Color c)
        {
            float rOuter = UiScale.Sf(4.5f);
            float rInner = UiScale.Sf(3.0f);
            using (var bOuter = new SolidBrush(BgColor))
            using (var bInner = new SolidBrush(c))
            {
                g.FillEllipse(bOuter, p.X - rOuter, p.Y - rOuter, rOuter * 2, rOuter * 2);
                g.FillEllipse(bInner, p.X - rInner, p.Y - rInner, rInner * 2, rInner * 2);
            }
        }

        private void DrawTooltip(Graphics g, Rectangle plot, float hx, ChartSample s)
        {
            var lines = new List<Tuple<Color, string>>();
            lines.Add(Tuple.Create(Color.FromArgb(203, 213, 225), s.Timestamp.ToString("HH:mm:ss")));
            if (ShowWall) lines.Add(Tuple.Create(ColorWall, string.Format("整机估算: {0:F1} W", s.WallWatts)));
            if (ShowMeasured) lines.Add(Tuple.Create(ColorMeasured, string.Format("实测核心: {0:F1} W", s.MeasuredWatts)));
            if (ShowCpu) lines.Add(Tuple.Create(ColorCpu, string.Format("CPU 封装: {0:F1} W", s.CpuWatts)));
            if (ShowGpu) lines.Add(Tuple.Create(ColorGpu, string.Format("GPU 功耗: {0:F1} W", s.GpuWatts)));

            using (var font = new Font("Microsoft YaHei UI", 8.5f))
            {
                float maxW = 0;
                float lineH = font.Height + UiScale.S(4);
                foreach (var l in lines)
                {
                    SizeF sz = g.MeasureString(l.Item2, font);
                    if (sz.Width > maxW) maxW = sz.Width;
                }

                float padX = UiScale.S(12);
                float padY = UiScale.S(8);
                float dotSize = UiScale.Sf(6.5f);
                float dotGap = UiScale.S(8);

                float boxW = maxW + padX * 2 + dotSize + dotGap;
                float boxH = lines.Count * lineH + padY * 2;
                float offset = UiScale.S(16);

                float boxX = hx + offset;
                if (boxX + boxW > plot.Right) boxX = hx - boxW - offset;
                if (boxX < plot.Left + UiScale.S(4)) boxX = plot.Left + UiScale.S(4);
                float boxY = plot.Top + UiScale.S(8);

                RectangleF rect = new RectangleF(boxX, boxY, boxW, boxH);
                using (var path = CreateRoundRect(rect, UiScale.Sf(7)))
                using (var bg = new SolidBrush(Color.FromArgb(238, 15, 23, 42)))
                using (var border = new Pen(Color.FromArgb(71, 85, 105), 1f))
                {
                    g.FillPath(bg, path);
                    g.DrawPath(border, path);
                }

                for (int i = 0; i < lines.Count; i++)
                {
                    float ly = boxY + padY + i * lineH;
                    if (i == 0)
                    {
                        using (var b = new SolidBrush(lines[i].Item1))
                        {
                            g.DrawString(lines[i].Item2, font, b, boxX + padX, ly);
                        }
                    }
                    else
                    {
                        using (var dot = new SolidBrush(lines[i].Item1))
                        using (var txt = new SolidBrush(Color.FromArgb(241, 245, 249)))
                        {
                            float dotY = ly + (font.Height - dotSize) / 2f;
                            g.FillEllipse(dot, boxX + padX, dotY, dotSize, dotSize);
                            g.DrawString(lines[i].Item2, font, txt, boxX + padX + dotSize + dotGap, ly);
                        }
                    }
                }
            }
        }

        private static GraphicsPath CreateRoundRect(RectangleF r, float radius)
        {
            float d = radius * 2;
            var path = new GraphicsPath();
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static float ComputeNiceYMax(float rawMax)
        {
            if (rawMax <= 40) return 40f;
            if (rawMax <= 60) return 60f;
            if (rawMax <= 80) return 80f;
            if (rawMax <= 100) return 100f;
            if (rawMax <= 160) return 160f;
            if (rawMax <= 200) return 200f;
            if (rawMax <= 300) return 300f;
            if (rawMax <= 400) return 400f;
            if (rawMax <= 600) return 600f;
            if (rawMax <= 800) return 800f;
            return (float)(Math.Ceiling(rawMax / 200.0) * 200.0);
        }
    }
}
