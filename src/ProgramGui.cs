using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PowerMonitor
{
    internal static class ProgramGui
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        private static void Main(string[] args)
        {
            try { SetProcessDPIAware(); } catch { }

            bool startMini = false;
            if (args != null)
            {
                foreach (var arg in args)
                {
                    if (string.Equals(arg, "--mini", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(arg, "-m", StringComparison.OrdinalIgnoreCase))
                    {
                        startMini = true;
                    }
                }
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm(startMini));
        }
    }
}
