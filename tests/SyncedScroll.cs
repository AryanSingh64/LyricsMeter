using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using LyricsMeter;

class SyncedScroll
{
    class LookupHandler : HttpMessageHandler
    {
        internal readonly TaskCompletionSource<HttpResponseMessage> Old = new TaskCompletionSource<HttpResponseMessage>();
        internal volatile bool Requested;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (request.RequestUri.Host == "api.lyrics.ovh") { Requested = true; return Old.Task; }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("[]") });
        }
    }
    static void PumpUntil(Func<bool> ready)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!ready() && clock.ElapsedMilliseconds < 3000) { Application.DoEvents(); Thread.Sleep(10); }
        Check(ready(), "asynchronous request completed");
    }
    [DllImport("advapi32.dll")]
    static extern int RegOverridePredefKey(IntPtr key, IntPtr target);
    static readonly BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Instance;
    static void Set(object o, string name, object value) { o.GetType().GetField(name, Flags).SetValue(o, value); }
    static T Get<T>(object o, string name) { return (T)o.GetType().GetField(name, Flags).GetValue(o); }
    static object Call(object o, string name, params object[] args) { return o.GetType().GetMethod(name, Flags).Invoke(o, args); }
    static void Check(bool ok, string message) { if (!ok) throw new Exception(message); Console.WriteLine("PASS " + message); }

    [STAThread]
    static int Main()
    {
        string id = Guid.NewGuid().ToString("N");
        string key = "Software\\LyricsMeterScrollTest-" + id;
        string profile = Path.Combine(Path.GetTempPath(), "LyricsMeterScrollTest-" + id + ".json");
        IntPtr hkcu = new IntPtr(unchecked((int)0x80000001));
        using (var real = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Default))
        using (var isolated = real.CreateSubKey(key))
        {
            if (RegOverridePredefKey(hkcu, isolated.Handle.DangerousGetHandle()) != 0) return 1;
            try
            {
                typeof(UserProfile).GetField("_path", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, profile);
                Application.EnableVisualStyles();
                MainForm.SetAutoStart(true);
                Check(MainForm.IsAutoStartEnabled(), "sign-in entry created on a clean profile");
                MainForm.SetAutoStart(false);
                Check(!MainForm.IsAutoStartEnabled(), "sign-in entry removed when disabled");
                using (var form = new MainForm())
                using (var popup = new MusicPopup())
                {
                    Set(form,"_checkingMedia",true);
                    Call(form,"ToggleSettingsPopup");
                    var settings=Get<SettingsPopup>(form,"_settingsPopup");
                    var option=Get<Control>(settings,"_transport");
                    Check(option.Visible && !Get<bool>(form,"_showTransport"),"taskbar controls are opt-in");
                    var click=new MouseEventArgs(MouseButtons.Left,1,5,5,0);
                    Call(option,"OnMouseClick",click);
                    Check(Get<bool>(form,"_showTransport"),"settings enables the taskbar controls");
                    Set(form,"_showTransport",false);
                    Call(form,"LoadPreferences");
                    Check(Get<bool>(form,"_showTransport"),"taskbar control preference survives reload");
                    Call(option,"OnMouseClick",click);
                    Check(!Get<bool>(form,"_showTransport"),"settings can disable the controls");
                    settings.Hide();
                    Set(form,"_palette",ThemePalette.For(3,false));Set(form,"_isLightTaskbar",false);
                    Color darkInk=(Color)Call(form,"GetSpeedTextColor",true,false);
                    Check(ThemePalette.Contrast(darkInk,Color.FromArgb(28,28,32))>=7,"light popup themes retain readable text on a dark taskbar");
                    Set(form,"_palette",ThemePalette.For(2,false));Set(form,"_isLightTaskbar",true);
                    Color lightInk=(Color)Call(form,"GetSpeedTextColor",true,false);
                    Check(ThemePalette.Contrast(lightInk,Color.FromArgb(243,243,246))>=7,"dark popup themes retain readable text on a light taskbar");
                    using(var textBitmap=new Bitmap(320,50))using(var graphics=Graphics.FromImage(textBitmap))
                    {
                        Call(form,"DrawLyricLine",graphics,"Left lyrics",Color.White,255,0f,new RectangleF(0,0,320,50),0f,1f);
                        int left=320,right=0;
                        for(int y=0;y<50;y++)for(int x=0;x<320;x++)if(textBitmap.GetPixel(x,y).A>40){left=Math.Min(left,x);right=Math.Max(right,x);}
                        Check(right>left&&left<12,"taskbar lyric text is left aligned");
                    }
                    Set(form, "_showSpeed", false);
                    Set(form, "_showTaskbarText", false);
                    var song = new PlayingMedia { Title = "Fixture", Artist = "Test", Duration = 100, Position = 12 };
                    var lyrics = Lyrics.Parse("fixture", "[00:00]First\n[00:10]Second\n[00:30]Third\n[00:35]Fourth\n[00:50]Fifth", null);
                    Set(form, "_nowPlaying", song);
                    Set(form, "_lyrics", lyrics);
                    Set(form, "_musicPopup", popup);
                    popup.SetLyrics(lyrics);
                    Set(popup, "_seconds", 12.0);
                    Call(form, "MoveLyrics", -120);
                    Check((int)Call(form, "CurrentLyricIndex") == 2, "scroll selects third line");
                    Check((bool)typeof(MainForm).GetProperty("CanReset", Flags).GetValue(form, null), "reset remains visible");
                    song.Position = 16;
                    Check((int)Call(form, "CurrentLyricIndex") == 2, "holds selected line until its next timestamp");
                    song.Position = 17;
                    Set(popup, "_seconds", 17.0);
                    Call(popup, "UpdateLyricLine");
                    Check((int)Call(form, "CurrentLyricIndex") == 3 && Get<Label>(popup, "_lyricLine").Text == "Fourth", "both displays advance from selected timing");
                    Check((int)Call(form, "CurrentLyricIndex") == 3, "unchanged playback position holds line while paused");
                    Call(form, "MoveLyrics", 120);
                    Check((int)Call(form, "CurrentLyricIndex") == 2, "second scroll starts from the advancing line");
                    song.Position = 22;
                    Check((int)Call(form, "CurrentLyricIndex") == 3, "second adjustment continues advancing");
                    song.Position = 0;
                    Check((int)Call(form, "CurrentLyricIndex") == 1, "seek retains timing adjustment");
                    song.Position = 100;
                    Check((int)Call(form, "CurrentLyricIndex") == 4, "end of track stays within lyrics");
                    song.Position = 12;
                    Call(form, "ResetLyrics");
                    Set(popup, "_seconds", 12.0);
                    Call(popup, "UpdateLyricLine");
                    Check((int)Call(form, "CurrentLyricIndex") == 1 && Get<Label>(popup, "_lyricLine").Text == "Second", "reset restores original timing in both displays");
                    Check(!(bool)typeof(MainForm).GetProperty("CanReset", Flags).GetValue(form, null), "reset indicator clears");
                    var plain = Lyrics.Parse("fixture", null, "One\nTwo\nThree");
                    Set(form, "_lyrics", plain);
                    Call(form, "MoveLyrics", -120);
                    song.Position = 90;
                    Check((int)Call(form, "CurrentLyricIndex") == 1, "plain lyric manual browsing remains unchanged");
                    var clientField = typeof(LyricsLookup).GetField("Client", BindingFlags.NonPublic | BindingFlags.Static);
                    var previousClient = clientField.GetValue(null);
                    using (var handler = new LookupHandler())
                    using (var client = new HttpClient(handler))
                    {
                        clientField.SetValue(null, client);
                        try
                        {
                            Call(form, "SelectLyricsSource", 7); // lyrics.ovh; deliberately delayed.
                            PumpUntil(() => handler.Requested);
                            Check(Get<Lyrics>(form, "_lyrics") == null, "source change clears the previous lyrics immediately");
                            Check((string)Call(form, "CurrentLyricLine") == "Fixture", "missing lyrics display current title");
                            Call(form, "SelectLyricsSource", 1); // LRCLIB; no matches.
                            PumpUntil(() => Get<CancellationTokenSource>(form, "_lyricRequest") == null);
                            handler.Old.SetResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"lyrics\":\"Old source text\"}") });
                            for (int i = 0; i < 20; i++) { Application.DoEvents(); Thread.Sleep(10); }
                            Check(Get<Lyrics>(form, "_lyrics") == null, "late response cannot restore the old source");
                            Check((string)Call(form, "CurrentLyricLine") == "Fixture", "empty selected provider does not silently fall back");
                            var next = new PlayingMedia { Source = "Spotify", Title = "Current song", Artist = "Test", Position = 0, Duration = 100 };
                            Set(form, "_lyrics", lyrics);
                            Set(form, "_manualRow", 4);
                            Call(form, "SetNowPlaying", next);
                            PumpUntil(() => Get<CancellationTokenSource>(form, "_lyricRequest") == null);
                            Check(Get<Lyrics>(form, "_lyrics") == null && (string)Call(form, "CurrentLyricLine") == "Current song", "track change clears last song and shows new title");
                            Check(Get<int>(form, "_manualRow") == -1, "track change resets manual scrolling");
                        }
                        finally { clientField.SetValue(null, previousClient); LyricsLookup.PreferredSource = ""; }
                    }
                    Set(form, "_musicPopup", null);
                }
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
            finally
            {
                RegOverridePredefKey(hkcu, IntPtr.Zero);
                real.DeleteSubKeyTree(key);
                if (File.Exists(profile)) File.Delete(profile);
            }
        }
    }
}
