using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace LyricsMeter
{
    internal static class AppLog
    {
        private const int MaxLogBytes = 256 * 1024;
        private const string IssuesUrl = "https://github.com/AryanSingh64/LyricsMeter/issues/new";
        private static readonly object Sync = new object();
        private static readonly Queue<string> Ring = new Queue<string>();
        private const int MaxRingLines = 160;
        private static string _lastInfoKey;
        private static long _lastInfoTicks;

        internal static string LogDirectory
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "LyricsMeter", "logs");
            }
        }

        internal static string LogPath
        {
            get { return Path.Combine(LogDirectory, "lyricsmeter.log"); }
        }

        internal static string ReportPath
        {
            get { return Path.Combine(LogDirectory, "LyricsMeter-report.txt"); }
        }

        internal static void Info(string category, string message)
        {
            Write("INFO", category, message);
        }

        internal static void InfoOncePerMinute(string key, string category, string message)
        {
            long now = Stopwatch.GetTimestamp();
            lock (Sync)
            {
                if (key == _lastInfoKey && (now - _lastInfoTicks) < Stopwatch.Frequency * 60)
                    return;
                _lastInfoKey = key;
                _lastInfoTicks = now;
            }
            Write("INFO", category, message);
        }

        internal static void Warn(string category, string message)
        {
            Write("WARN", category, message);
        }

        internal static void Error(string category, Exception ex)
        {
            if (ex == null) return;
            Write("ERROR", category, ex.GetType().Name + ": " + ex.Message +
                (string.IsNullOrEmpty(ex.StackTrace) ? "" : " | " + FirstLine(ex.StackTrace)));
        }

        internal static void Error(string category, string message)
        {
            Write("ERROR", category, message);
        }

        private static string FirstLine(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            int nl = text.IndexOfAny(new[] { '\r', '\n' });
            return (nl >= 0 ? text.Substring(0, nl) : text).Trim();
        }

        private static string Redact(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            try
            {
                string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (!string.IsNullOrEmpty(profile))
                    text = ReplaceIgnoreCase(text, profile, "%USERPROFILE%");
                string user = Environment.UserName;
                if (!string.IsNullOrEmpty(user) && user.Length >= 3)
                    text = ReplaceIgnoreCase(text, "\\" + user + "\\", "\\<user>\\");
            }
            catch { }
            return text;
        }

        private static string ReplaceIgnoreCase(string input, string search, string replacement)
        {
            int idx = input.IndexOf(search, StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return input;
            var sb = new StringBuilder(input.Length);
            int pos = 0;
            while (idx >= 0)
            {
                sb.Append(input, pos, idx - pos);
                sb.Append(replacement);
                pos = idx + search.Length;
                idx = input.IndexOf(search, pos, StringComparison.OrdinalIgnoreCase);
            }
            sb.Append(input, pos, input.Length - pos);
            return sb.ToString();
        }

        private static void Write(string level, string category, string message)
        {
            string line = string.Format("{0:yyyy-MM-dd HH:mm:ss.fff} [{1}] [{2}] {3}",
                DateTime.Now, level, category ?? "App", Redact(message ?? ""));
            lock (Sync)
            {
                Ring.Enqueue(line);
                while (Ring.Count > MaxRingLines) Ring.Dequeue();
                try
                {
                    Directory.CreateDirectory(LogDirectory);
                    string path = LogPath;
                    if (File.Exists(path))
                    {
                        var fi = new FileInfo(path);
                        if (fi.Length > MaxLogBytes)
                        {
                            string bak = path + ".old";
                            if (File.Exists(bak)) File.Delete(bak);
                            File.Move(path, bak);
                        }
                    }
                    File.AppendAllText(path, line + Environment.NewLine, Encoding.UTF8);
                }
                catch { }
            }
        }

        internal static string WindowsVersionSummary()
        {
            string product = "Windows";
            string build = "";
            string disp = "";
            string ubr = "";
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    if (k != null)
                    {
                        product = Convert.ToString(k.GetValue("ProductName", product));
                        build = Convert.ToString(k.GetValue("CurrentBuild", ""));
                        disp = Convert.ToString(k.GetValue("DisplayVersion", ""));
                        ubr = Convert.ToString(k.GetValue("UBR", ""));
                    }
                }
            }
            catch { }
            return string.Format("{0} {1} (build {2}.{3}) OS={4}",
                product, disp, build, ubr, Environment.OSVersion.Version).Trim();
        }

        internal static string BuildReport(string extraState)
        {
            var sb = new StringBuilder();
            sb.AppendLine("LyricsMeter Diagnostic Report");
            sb.AppendLine("===========================");
            sb.AppendLine("Generated: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("Version:   v" + UpdateClient.Current.ToString(3));
            sb.AppendLine("Windows:   " + WindowsVersionSummary());
            sb.AppendLine("Arch:      " + (Environment.Is64BitProcess ? "x64" : "x86") + " process on " + (Environment.Is64BitOperatingSystem ? "x64" : "x86") + " OS");
            sb.AppendLine(".NET:      " + Environment.Version);
            try
            {
                var screens = Screen.AllScreens;
                sb.AppendLine("Monitors:  " + screens.Length);
                for (int i = 0; i < screens.Length; i++)
                {
                    var s = screens[i];
                    sb.AppendLine(string.Format("  [{0}] primary={1} bounds={2} work={3}",
                        i, s.Primary, s.Bounds, s.WorkingArea));
                }
            }
            catch { }
            try
            {
                using (var p = Process.GetCurrentProcess())
                {
                    sb.AppendLine(string.Format("Memory:    WS={0:0.0}MB Private={1:0.0}MB PeakWS={2:0.0}MB",
                        p.WorkingSet64 / 1048576.0, p.PrivateMemorySize64 / 1048576.0, p.PeakWorkingSet64 / 1048576.0));
                }
            }
            catch { }
            if (!string.IsNullOrEmpty(extraState))
            {
                sb.AppendLine();
                sb.AppendLine("Current State");
                sb.AppendLine("-------------");
                sb.AppendLine(Redact(extraState));
            }
            sb.AppendLine();
            sb.AppendLine("Recent Log");
            sb.AppendLine("----------");
            lock (Sync)
            {
                if (Ring.Count == 0 && File.Exists(LogPath))
                {
                    try
                    {
                        string[] lines = File.ReadAllLines(LogPath);
                        int start = Math.Max(0, lines.Length - MaxRingLines);
                        for (int i = start; i < lines.Length; i++) sb.AppendLine(lines[i]);
                    }
                    catch { }
                }
                else
                {
                    foreach (string l in Ring) sb.AppendLine(l);
                }
            }
            return sb.ToString();
        }

        internal static void SendToDeveloper(IWin32Window owner, string extraState)
        {
            string report = BuildReport(extraState);
            string savedPath = ReportPath;
            try
            {
                Directory.CreateDirectory(LogDirectory);
                File.WriteAllText(savedPath, report, Encoding.UTF8);
            }
            catch { }
            bool copied = false;
            try
            {
                Clipboard.SetText(report);
                copied = true;
            }
            catch { }

            string title = Uri.EscapeDataString("Bug report (v" + UpdateClient.Current.ToString(3) + ")");
            string shortBody = report.Length > 1500 ? report.Substring(0, 1500) + "\r\n...(full report copied to clipboard — press Ctrl+V to replace)..." : report;
            string body = Uri.EscapeDataString("### What happened?\r\n\r\n### Diagnostics\r\n```\r\n" + shortBody + "\r\n```");
            string url = IssuesUrl + "?title=" + title + "&body=" + body;

            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception ex) { Error("SendLogs", ex); }

            string msg = (copied ? "Diagnostic report copied to your clipboard.\n" : "")
                + "Saved to:\n" + savedPath
                + "\n\nGitHub issue page opened — paste (Ctrl+V) the full log if needed.\nOpen the logs folder too?";
            try
            {
                var res = MessageBox.Show(owner, msg, "LyricsMeter — Send Logs", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                if (res == DialogResult.Yes && File.Exists(savedPath))
                    Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + savedPath + "\"") { UseShellExecute = true });
            }
            catch { }
        }
    }
}
