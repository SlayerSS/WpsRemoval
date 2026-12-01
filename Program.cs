using System;
using System.Windows.Forms;

namespace WpsRemoval
{
    internal static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            if (args.Length >= 1 && args[0] == "--worker")
            {
                Environment.ExitCode = Removal.RunWorker(args);
                return;
            }

            L.Load();
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) =>
            {
                Logger.Error("UI", e.Exception);
                MessageBox.Show(e.Exception.Message, L.T("app.title"), MessageBoxButtons.OK, MessageBoxIcon.Error);
            };
            Logger.LogStartup();
            Application.Run(new MainForm());
        }
    }
}
