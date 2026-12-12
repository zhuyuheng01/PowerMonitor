using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PowerMonitor
{
    internal static class UiScale
    {
        private static float _scale = -1f;

        public static float Factor
        {
            get
            {
                if (_scale <= 0f)
                {
                    try
                    {
                        using (var g = Graphics.FromHwnd(IntPtr.Zero))
                        {
                            _scale = Math.Max(1.0f, g.DpiX / 96.0f);
                        }
                    }
                    catch
                    {
                        _scale = 1.0f;
                    }
                }
                return _scale;
            }
        }

        public static int S(int px96)
        {
            return (int)Math.Round(px96 * Factor);
        }

        public static float Sf(float px96)
        {
            return px96 * Factor;
        }

        public static Padding Pad(int left, int top, int right, int bottom)
        {
            return new Padding(S(left), S(top), S(right), S(bottom));
        }

        public static Padding Pad(int all)
        {
            int v = S(all);
            return new Padding(v);
        }

        public static Size Sz(int w, int h)
        {
            return new Size(S(w), S(h));
        }

        // Enable Windows 10/11 dark title bar
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1 = 19;
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        public static void EnableDarkTitleBar(Form form)
        {
            if (form == null || !form.IsHandleCreated) return;
            try
            {
                int useDark = 1;
                if (DwmSetWindowAttribute(form.Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref useDark, sizeof(int)) != 0)
                {
                    DwmSetWindowAttribute(form.Handle, DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1, ref useDark, sizeof(int));
                }
            }
            catch
            {
                // Ignore on older Windows versions
            }
        }
    }
}
