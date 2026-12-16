using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using LyricsMeter;

class MediaRecognition
{
    static void Check(bool value, string message)
    {
        if (!value) throw new Exception(message);
        Console.WriteLine("PASS " + message);
    }
    static object Call(string name, params object[] args)
    {
        return typeof(LyricsLookup).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, args);
    }
    [STAThread] static int Main(string[] args)
    {
        try
        {
            var song = new PlayingMedia { Source = "chrome", Title = "# Tame Impala - Loser (Official Video)", Artist = "Upload channel", Duration = 260 };
            Check(song.HasSong, "YouTube music video is a song candidate");
            string lead = (string)Call("LeadArtist", song);
            Check(lead == "Tame Impala", "upload channel does not replace credited artist");
            Check((string)Call("PrimaryTitle", song, lead) == "Loser", "video metadata removed from song title");
            foreach (string title in new[] { "How to Make Your First Music Video", "Windows - tutorial", "A day in my life", "Artist - Track #shorts", "Artist - Track reaction" })
            {
                var video = new PlayingMedia { Source = "chrome", Title = title, Artist = "Some channel" };
                Check(!video.HasSong && video.DisplayTitle == "Chrome", "non-music shows app: " + title);
                Check(LyricsLookup.FindAsync(video, CancellationToken.None).GetAwaiter().GetResult() == null, "non-music skips lookup");
            }
            Check(!new PlayingMedia { Source = "Instagram", Title = "Artist - Track" }.HasSong, "Instagram never triggers a song search");
            Check(new PlayingMedia { Source = "Spotify.exe", Title = "Loser", Artist = "Tame Impala" }.HasSong, "native music metadata still works");
            Check(song.DisplayTitle == "Loser", "recognized song without lyrics falls back to clean title");
            Check(new PlayingMedia { Source = "YouTubeMusic", Title = "Loser", Artist = "Tame Impala" }.HasSong, "YouTube Music metadata supported");

            // Ranking must reject partial titles and the uploader's name as artist.
            Type recordType = typeof(LyricsLookup).GetNestedType("Record", BindingFlags.NonPublic);
            Array records = Array.CreateInstance(recordType, 3);
            string[] titles = { "Loser", "Loser", "Loser Remix" };
            string[] artists = { "Tame Impala", "Upload channel", "Tame Impala" };
            for (int i = 0; i < 3; i++)
            {
                object record = Activator.CreateInstance(recordType, true);
                recordType.GetProperty("trackName").SetValue(record, titles[i], null);
                recordType.GetProperty("artistName").SetValue(record, artists[i], null);
                recordType.GetProperty("hasSyncedLyrics").SetValue(record, true, null);
                records.SetValue(record, i);
            }
            Check(((Array)Call("Rank", records, new[] { "Loser" }, song, lead, true)).Length == 1, "browser requires exact title and credited artist");
            using (var popup = new FlyoutForm())
            {
                var unused = popup.Handle;
                double[] down = { 10000, 50000, 45000, 15000, 60000, 30000 };
                double[] up = { 4000, 20000, 8000, 10000, 1000, 7000 };
                popup.Render(null, 1200000, 64000, 2500000, 128000, 124000000, 4500000, false, down, up, 0);
                using (var bitmap = new Bitmap(popup.Width, popup.Height))
                {
                    popup.DrawToBitmap(bitmap, popup.ClientRectangle);
                    bitmap.Save(Path.Combine(Path.GetTempPath(), "LyricsMeter-network-preview.png"));
                    Check(bitmap.GetPixel(popup.Width / 2, popup.Height - 10).ToArgb() == Color.Black.ToArgb(), "network card has clean black footer");
                }
            }
            if (args.Length > 0 && args[0] == "--live")
            {
                using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(40)))
                    Check(System.Threading.Tasks.Task.Run(() => LyricsLookup.FindAsync(song, timeout.Token)).GetAwaiter().GetResult() != null, "live YouTube-format lyrics lookup");
            }
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}
