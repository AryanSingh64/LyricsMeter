using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

// Runs the release widget on the real taskbar with isolated current-user preferences.
internal static class DesktopSample
{
    [DllImport("advapi32.dll")]
    static extern int RegOverridePredefKey(IntPtr key, IntPtr replacement);
    [DllImport("user32.dll")]
    static extern bool SetProcessDPIAware();
    const BindingFlags Member = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    [STAThread]
    static int Main(string[] args)
    {
        string key = @"Software\LyricsMeter-Benchmark-" + Guid.NewGuid().ToString("N");
        var hkcu = new IntPtr(unchecked((int)0x80000001));
        using (var sandbox = Registry.CurrentUser.CreateSubKey(key))
        {
            try {
                if (RegOverridePredefKey(hkcu, sandbox.Handle.DangerousGetHandle()) != 0)
                    throw new InvalidOperationException("Cannot isolate preferences");
                using (var prefs = Registry.CurrentUser.CreateSubKey(@"Software\LyricsMeter")) {
                    prefs.SetValue("ShowTaskbarText", args[1] == "speed" ? 0 : 1);
                }
                SetProcessDPIAware();
                Application.EnableVisualStyles();
                var assembly = Assembly.LoadFrom(args[0]);
                var type = assembly.GetType("LyricsMeter.MainForm", true);
                using (var form = (Form)Activator.CreateInstance(type, true))
                using (var timer = new Timer { Interval = 1000 })
                using (var process = Process.GetCurrentProcess())
                {
                    var clock = Stopwatch.StartNew();
                    Action update = delegate {};
                    if (args[1] == "synced") {
                        var mediaType = assembly.GetType("LyricsMeter.PlayingMedia", true);
                        var media = Activator.CreateInstance(mediaType, true);
                        mediaType.GetField("Artist", Member).SetValue(media, "Benchmark");
                        mediaType.GetField("Title", Member).SetValue(media, "Test track");
                        mediaType.GetField("Duration", Member).SetValue(media, 300.0);
                        var parse = assembly.GetType("LyricsMeter.Lyrics").GetMethod("Parse", BindingFlags.Static | BindingFlags.NonPublic);
                        var lrc = string.Join("\n", Enumerable.Range(0, 60).Select(i => string.Format("[00:{0:00}]Sample line {0}",i)));
                        type.GetField("_cachedLyrics", Member).SetValue(form, parse.Invoke(null, new object[]{"Fixture", lrc, null, null}));
                        type.GetField("_cachedSong", Member).SetValue(form, mediaType.GetProperty("SongKey",Member).GetValue(media,null));
                        type.GetField("_checkingMedia", Member).SetValue(form, true);
                        var position = mediaType.GetField("Position", Member);
                        var apply = type.GetMethod("ApplyPlaybackSample", Member);
                        update = delegate {
                            position.SetValue(media, clock.Elapsed.TotalSeconds);
                            apply.Invoke(form,new[]{media});
                        };
                        update();
                    }

                    int count = 0;
                    int warmup = int.Parse(args[2]);
                    int samples = int.Parse(args[3]);
                    var playing = type.GetField("_nowPlaying", Member);
                    Console.WriteLine("seconds,cpu_ms,working_bytes,private_bytes,media");
                    timer.Tick += delegate {
                        update();
                        if (count++ >= warmup) {
                            process.Refresh();
                            Console.WriteLine(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                                "{0:F4},{1:F3},{2},{3},{4}", clock.Elapsed.TotalSeconds,
                                process.TotalProcessorTime.TotalMilliseconds, process.WorkingSet64,
                                process.PrivateMemorySize64, playing.GetValue(form) == null ? 0 : 1));
                        }
                        if (count >= warmup + samples + 1) Application.ExitThread();
                    };
                    timer.Start();
                    Application.Run();
                }
                return 0;
            } finally {
                RegOverridePredefKey(hkcu, IntPtr.Zero);
                Registry.CurrentUser.DeleteSubKeyTree(key);
            }
        }
    }
}
