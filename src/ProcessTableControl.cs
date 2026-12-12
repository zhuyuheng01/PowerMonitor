using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PowerMonitor
{
    public sealed class ProcessTableControl : Control
    {
        private List<ProcessPowerInfo> _items = new List<ProcessPowerInfo>();

        private static readonly Color BgColor = Color.FromArgb(18, 22, 31);
        private static readonly Color HeaderBg = Color.FromArgb(24, 30, 44);
        private static readonly Color AltRowBg = Color.FromArgb(21, 26, 37);
        private static readonly Color DividerColor = Color.FromArgb(35, 43, 59);
        private static readonly Color TextPrimary = Color.FromArgb(232, 238, 248);
        private static readonly Color TextSecondary = Color.FromArgb(148, 163, 184);
        private static readonly Color AccentCpu = Color.FromArgb(129, 140, 248);
        private static readonly Color AccentWatts = Color.FromArgb(56, 189, 248);

        public ProcessTableControl()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = BgColor;
        }

        public void SetProcesses(List<ProcessPowerInfo> items)
        {
            _items = items ?? new List<ProcessPowerInfo>();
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
            if (w < 60 || h < 40) return;

            using (var bgBrush = new SolidBrush(BgColor))
            {
                g.FillRectangle(bgBrush, 0, 0, w, h);
            }

            using (var headerFont = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold))
            using (var rowFont = new Font("Segoe UI", 8.8f))
            using (var nameFont = new Font("Microsoft YaHei UI", 8.6f))
            using (var hdrBg = new SolidBrush(HeaderBg))
            using (var altBg = new SolidBrush(AltRowBg))
            using (var hdrText = new SolidBrush(TextSecondary))
            using (var primaryBrush = new SolidBrush(TextPrimary))
            using (var mutedBrush = new SolidBrush(TextSecondary))
            using (var wattsBrush = new SolidBrush(AccentWatts))
            using (var barBrush = new SolidBrush(Color.FromArgb(55, AccentCpu)))
            using (var divPen = new Pen(DividerColor, 1f))
            {
                int headerH = headerFont.Height + UiScale.S(10);
                int rowH = Math.Max(rowFont.Height, nameFont.Height) + UiScale.S(10);
                int padX = UiScale.S(8);

                // Column layout (proportional to full control width)
                int colNameW = (int)(w * 0.42);
                int colCpuW = (int)(w * 0.20);
                int colWattW = (int)(w * 0.19);
                int colMemW = w - colNameW - colCpuW - colWattW;

                int xName = 0;
                int xCpu = colNameW;
                int xWatt = xCpu + colCpuW;
                int xMem = xWatt + colWattW;

                // Header background & bottom border
                g.FillRectangle(hdrBg, 0, 0, w, headerH);
                g.DrawLine(divPen, 0, headerH - 1, w, headerH - 1);

                var sfLeft = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
                var sfRight = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };

                g.DrawString("进程名", headerFont, hdrText, new RectangleF(xName + padX, 0, colNameW - padX, headerH), sfLeft);
                g.DrawString("CPU", headerFont, hdrText, new RectangleF(xCpu, 0, colCpuW - padX, headerH), sfRight);
                g.DrawString("估算功耗", headerFont, hdrText, new RectangleF(xWatt, 0, colWattW - padX, headerH), sfRight);
                g.DrawString("内存", headerFont, hdrText, new RectangleF(xMem, 0, colMemW - padX, headerH), sfRight);

                if (_items.Count == 0)
                {
                    g.DrawString("正在统计进程负载...", nameFont, mutedBrush,
                        new RectangleF(padX, headerH + UiScale.S(10), w - padX * 2, rowH), sfLeft);
                    return;
                }

                int maxRows = Math.Max(1, (h - headerH) / rowH);
                int count = Math.Min(_items.Count, maxRows);

                for (int i = 0; i < count; i++)
                {
                    var p = _items[i];
                    int y = headerH + i * rowH;

                    if (i % 2 == 1)
                    {
                        g.FillRectangle(altBg, 0, y, w, rowH);
                    }

                    // Subtle inline CPU bar under CPU column
                    double barFrac = Math.Max(0, Math.Min(1.0, p.CpuPercent / 25.0));
                    if (barFrac > 0.01)
                    {
                        int barMaxW = colCpuW - padX;
                        int barW = Math.Max(UiScale.S(2), (int)(barMaxW * barFrac));
                        g.FillRectangle(barBrush, xCpu + (colCpuW - padX) - barW, y + UiScale.S(3), barW, rowH - UiScale.S(6));
                    }

                    g.DrawString(p.Name, nameFont, primaryBrush, new RectangleF(xName + padX, y, colNameW - padX * 1.5f, rowH), sfLeft);
                    g.DrawString(string.Format("{0:F1}%", p.CpuPercent), rowFont, primaryBrush, new RectangleF(xCpu, y, colCpuW - padX, rowH), sfRight);
                    g.DrawString(p.EstimatedWatts >= 0.05 ? string.Format("~{0:F1}W", p.EstimatedWatts) : "<0.1W",
                        rowFont, wattsBrush, new RectangleF(xWatt, y, colWattW - padX, rowH), sfRight);
                    g.DrawString(string.Format("{0:F0}M", p.MemoryMb), rowFont, mutedBrush, new RectangleF(xMem, y, colMemW - padX, rowH), sfRight);

                    g.DrawLine(divPen, 0, y + rowH - 1, w, y + rowH - 1);
                }
            }
        }
    }
}
