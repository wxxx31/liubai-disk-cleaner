using System;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("留白")]
[assembly: System.Reflection.AssemblyProduct("留白")]
[assembly: System.Reflection.AssemblyDescription("留白 · 磁盘清理")]
[assembly: System.Reflection.AssemblyVersion("1.1.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.1.0.0")]

namespace DiskCleaner
{
    internal static class AppInfo
    {
        public const string Version = "1.1";
        public const string Brand = "留白";
        public const string FullName = "留白 · 磁盘清理";
    }

    internal static class Program
    {
        [STAThread]
        private static void Main(string[] arguments)
        {
            bool startInTray = false;
            if (arguments != null)
                foreach (string argument in arguments)
                    if (String.Equals(argument, "--tray", StringComparison.OrdinalIgnoreCase))
                        startInTray = true;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object sender, System.Threading.ThreadExceptionEventArgs error)
            {
                MessageBox.Show(error.Exception.Message, AppInfo.FullName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            };
            Application.Run(new MainWindow(!startInTray, null, null, startInTray));
        }
    }
}
