using System;
using System.Windows.Forms;

namespace CoordinateDescentWinFormsMono
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            if (args != null && args.Length > 0 && args[0] == "--self-test")
            {
                int failures = SelfTests.Run();
                Environment.ExitCode = failures == 0 ? 0 : 1;
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}
