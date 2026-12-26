using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace LyricsMeter
{
    static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string className, string title);

        [DllImport("user32.dll")]
        private static extern IntPtr OpenDesktop(string lpszDesktop, uint dwFlags, bool fInherit, uint dwDesiredAccess);

        [DllImport("user32.dll")]
        private static extern bool SetThreadDesktop(IntPtr hDesktop);

        [DllImport("user32.dll")]
        private static extern bool CloseDesktop(IntPtr hDesktop);

        [STAThread]
        static void Main()
        {
            try
            {
                SetProcessDPIAware();
            }
            catch {}

            // Keep both the legacy and current mutexes so neither NetSpeedLite nor another LyricsMeter runs a second widget.
            bool createdLegacy;
            bool createdNew;
            using (Mutex legacyMutex = new Mutex(true, "NetSpeedLite_SingleInstance_Mutex_Global", out createdLegacy))
            using (Mutex mutex = new Mutex(true, "LyricsMeter_SingleInstance_Mutex_Global", out createdNew))
            {
                if (!createdLegacy || !createdNew)
                {
                    return; // Already running
                }

                // Run UI message pump on a clean STA thread attached to the interactive 'Default' desktop
                Thread uiThread = new Thread(() =>
                {
                    IntPtr hDesk = IntPtr.Zero;
                    try
                    {
                        hDesk = OpenDesktop("Default", 0, false, 0x01FF);
                        if (hDesk != IntPtr.Zero)
                        {
                            SetThreadDesktop(hDesk);
                        }
                    }
                    catch {}

                    try
                    {
                        // Explorer may still be building the taskbar at sign-in.
                        for (int i = 0; i < 120 && FindWindow("Shell_TrayWnd", null) == IntPtr.Zero; i++)
                            Thread.Sleep(250);
                        Application.EnableVisualStyles();
                        Application.SetCompatibleTextRenderingDefault(false);
                        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                        Application.ThreadException += (s, e) => AppLog.Error("UIThread", e.Exception);
                        AppDomain.CurrentDomain.UnhandledException += (s, e) =>
                        {
                            var ex = e.ExceptionObject as Exception;
                            if (ex != null) AppLog.Error("AppDomain", ex);
                            else AppLog.Error("AppDomain", Convert.ToString(e.ExceptionObject));
                        };
                        System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (s, e) =>
                        {
                            AppLog.Error("TaskScheduler", e.Exception);
                            e.SetObserved();
                        };
                        AppLog.Info("Startup", "Starting LyricsMeter v" + UpdateClient.Current.ToString(3) + " | " + AppLog.WindowsVersionSummary());
                        Application.Run(new MainForm());
                    }
                    finally
                    {
                        if (hDesk != IntPtr.Zero)
                        {
                            try { CloseDesktop(hDesk); } catch {}
                        }
                    }
                });

                uiThread.SetApartmentState(ApartmentState.STA);
                uiThread.IsBackground = false;
                uiThread.Start();
                uiThread.Join();
            }
        }
    }
}
