using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using Windows.Foundation;
using Windows.Media.Control;

namespace LyricsMeter
{
    internal sealed class PlayingMedia
    {
        internal string Source, Artist, Title, Album;
        internal GlobalSystemMediaTransportControlsSession Session;
        internal Windows.Storage.Streams.IRandomAccessStreamReference Artwork;
        internal long ArtworkRevision;
        internal double Duration;
        internal double? Position;
        internal bool IsPlaying;

        internal bool IsBrowser
        {
            get { return Regex.IsMatch(Source ?? "", "chrome|msedge|edge|firefox|brave|opera|vivaldi|browser|youtube|instagram|tiktok", RegexOptions.IgnoreCase); }
        }

        internal string AppName
        {
            get
            {
                string source = Source ?? "Media";
                string[] ids = { "instagram", "tiktok", "youtubemusic", "youtube", "spotify", "applemusic", "itunes", "zunemusic", "wmplayer", "vlc", "foobar2000", "musicbee", "aimp", "potplayer", "winamp", "mpv", "mpc-hc", "mpc-be", "chrome", "msedge", "firefox", "brave", "opera", "vivaldi" };
                string[] names = { "Instagram", "TikTok", "YouTube Music", "YouTube", "Spotify", "Apple Music", "Apple Music", "Media Player", "Windows Media Player", "VLC", "foobar2000", "MusicBee", "AIMP", "PotPlayer", "Winamp", "mpv", "MPC-HC", "MPC-BE", "Chrome", "Edge", "Firefox", "Brave", "Opera", "Vivaldi" };
                for (int i = 0; i < ids.Length; i++)
                    if (source.IndexOf(ids[i], StringComparison.OrdinalIgnoreCase) >= 0) return names[i];
                return source;
            }
        }

        internal string DisplayTitle { get { return HasSong ? LyricsLookup.DisplaySongTitle(this) : AppName; } }

        internal string Description
        {
            get { return !HasSong ? AppName :
                string.IsNullOrWhiteSpace(Artist) ? Title : Artist + " \u2014 " + Title; }
        }

        internal bool HasSong
        {
            get
            {
                if (string.IsNullOrWhiteSpace(Title)) return false;
                if (!IsBrowser) return true;
                string context = (Source ?? "") + " " + Title + " " + Artist;
                if (Regex.IsMatch(context, @"instagram|tiktok|#shorts|\b(reels?|tutorial|podcast|interview|reaction|review|gameplay|vlog|how to|news)\b", RegexOptions.IgnoreCase)) return false;
                bool credits = Regex.IsMatch(Title, @"\S\s+[-–—]\s+\S");
                bool music = Regex.IsMatch(Title, @"\b(official (music video|video|audio)|lyric video|lyrics|visuali[sz]er)\b", RegexOptions.IgnoreCase);
                bool musicService = Regex.IsMatch(Source ?? "", "youtube.?music", RegexOptions.IgnoreCase);
                return credits || (!string.IsNullOrWhiteSpace(Artist) && (music || musicService || !string.IsNullOrWhiteSpace(Album)));
            }
        }

        internal string SongKey
        {
            get { return HasSong ? Source + "\n" + Artist + "\n" + Title + "\n" + Album + "\n" + Math.Round(Duration) : null; }
        }
    }

    internal sealed class MediaMonitor : IDisposable
    {
        private GlobalSystemMediaTransportControlsSessionManager _manager;

        private GlobalSystemMediaTransportControlsSession _observed;
        private PlayingMedia _metadata;
        private DateTime _nextMetadata;
        private double _lastTimelineDuration = -1;
        private int _metadataChanged;
        private long _artworkRevision;
        private bool _disposed;
        private readonly object _sessionLock = new object();

        private void OnMetadataChanged(GlobalSystemMediaTransportControlsSession sender, MediaPropertiesChangedEventArgs args)
        {
            Interlocked.Exchange(ref _metadataChanged, 1);
        }

        private bool Observe(GlobalSystemMediaTransportControlsSession session)
        {
            lock (_sessionLock)
            {
                if (_disposed || _observed == session) return false;
                if (_observed != null) { try { _observed.MediaPropertiesChanged -= OnMetadataChanged; } catch (Exception) { } }
                _observed = session;
                if (session != null)
                {
                    try { session.MediaPropertiesChanged += OnMetadataChanged; } catch (Exception) { }
                }
                _metadata = null;
                _lastTimelineDuration = -1;
                return true;
            }
        }

        public void Dispose()
        {
            lock (_sessionLock) { Observe(null); _disposed = true; }
        }

        internal async Task<PlayingMedia> GetNowPlayingAsync(bool includePaused = false)
        {
            PlayingMedia sessionMedia = null;
            try
            {
                sessionMedia = await ReadMediaSessionAsync(includePaused).ConfigureAwait(false);
                if (sessionMedia != null && sessionMedia.IsPlaying) return sessionMedia;
            }
            catch (Exception)
            {
                // The media service may be unavailable or restarting.
                _manager = null;
            }

            // Only fall back to audible-process detection when no SMTC session is playing.
            // If we already hold a paused SMTC song, only yield to a real local player
            // (VLC, foobar2000, MusicBee, etc.) that has an actual track title — never let
            // Discord/notification sounds steal focus from a paused song.
            int pid;
            string app = AudioPlayback.FindAudibleApp(out pid);
            if (app != null)
            {
                var local = TryBuildLocalMedia(app, pid);
                if (local != null) { local.IsPlaying = true; return local; }
                if (sessionMedia == null) return new PlayingMedia { Source = app, IsPlaying = true };
            }
            return sessionMedia;
        }

        private static readonly Regex LocalPlayerNames = new Regex(
            @"^(?:vlc|wmplayer|foobar2000|musicbee|aimp|potplayermini64|potplayermini|potplayer|winamp|mpv|smplayer|mpc-hc64|mpc-hc|mpc-be64|mpc-be|microsoft\.media\.player|groove|mediaplayer)$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex PlayerWindowSuffix = new Regex(
            @"(?:\s*[-\u2013\u2014|]\s*(?:vlc media player|windows media player|musicbee|aimp|potplayer|winamp|mpv|smplayer|mpc-hc|mpc-be|media player)|\s*\[foobar2000[^\]]*\]|\s*-\s*foobar2000)\s*$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static PlayingMedia TryBuildLocalMedia(string processName, int pid)
        {
            if (string.IsNullOrWhiteSpace(processName) || pid <= 0 || !LocalPlayerNames.IsMatch(processName)) return null;
            try
            {
                using (var proc = System.Diagnostics.Process.GetProcessById(pid))
                {
                    string raw = (proc.MainWindowTitle ?? "").Trim();
                    if (raw.Length == 0) return null;
                    string cleaned = PlayerWindowSuffix.Replace(raw, "").Trim();
                    cleaned = LyricsLookup.CleanLocalFilename(cleaned);
                    if (cleaned.Length == 0 || Regex.IsMatch(cleaned, @"^(?:vlc|foobar2000|musicbee|aimp|potplayer|winamp|windows media player|media player|mpv)$", RegexOptions.IgnoreCase))
                        return null;
                    string artist = "", title = cleaned;
                    int split = cleaned.IndexOf(" - ", StringComparison.Ordinal);
                    if (split > 0 && split + 3 < cleaned.Length)
                    {
                        artist = LyricsLookup.StripUploadPrefix(cleaned.Substring(0, split)).Trim();
                        title = cleaned.Substring(split + 3).Trim();
                    }
                    return new PlayingMedia { Source = processName, Artist = artist, Title = title };
                }
            }
            catch (Exception) { return null; }
        }

        internal static async Task<T> ReadOperationAsync<T>(IAsyncOperation<T> operation, CancellationToken token)
        {
            var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (token.Register(() =>
            {
                try { operation.Cancel(); } catch (Exception) { }
                result.TrySetCanceled();
            }))
            {
                operation.Completed = (op, status) =>
                {
                    if (status == AsyncStatus.Canceled) { result.TrySetCanceled(); return; }
                    try { result.TrySetResult(op.GetResults()); }
                    catch (Exception error) { result.TrySetException(error); }
                };
                try { return await result.Task.ConfigureAwait(false); }
                finally
                {
                    if (token.IsCancellationRequested)
                    {
                        try { operation.Cancel(); } catch (Exception) { }
                    }
                    else
                    {
                        try { if (operation.Status != AsyncStatus.Started) operation.Close(); } catch (Exception) { }
                    }
                }
            }
        }

        private async Task<PlayingMedia> ReadMediaSessionAsync(bool includePaused)
        {
            using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3)))
            {
                if (_manager == null)
                    _manager = await ReadOperationAsync(GlobalSystemMediaTransportControlsSessionManager.RequestAsync(), timeout.Token)
                        .ConfigureAwait(false);

                var current = _manager.GetCurrentSession();
                var sessions = new[] { current }.Concat(_manager.GetSessions()).Where(s => s != null).Distinct().ToArray();

                GlobalSystemMediaTransportControlsSession observedSession;
                bool observedHasSong;
                lock (_sessionLock)
                {
                    observedSession = _observed;
                    observedHasSong = _metadata != null && _metadata.HasSong;
                }

                // Collect active session states once so we never jump away on pause.
                GlobalSystemMediaTransportControlsSession observedPlaying = null;
                GlobalSystemMediaTransportControlsSession observedPaused = null;
                GlobalSystemMediaTransportControlsSession otherPlaying = null;
                GlobalSystemMediaTransportControlsSession otherPaused = null;
                for (int i = 0; i < sessions.Length; i++)
                {
                    var s = sessions[i];
                    try
                    {
                        var status = s.GetPlaybackInfo().PlaybackStatus;
                        bool isObs = (observedSession != null && s == observedSession);
                        if (status == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                        {
                            if (isObs) observedPlaying = s;
                            else if (otherPlaying == null) otherPlaying = s;
                        }
                        else if (status == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused)
                        {
                            if (isObs) observedPaused = s;
                            else if (otherPaused == null) otherPaused = s;
                        }
                    }
                    catch (Exception) { } // Session closed during enumeration.
                }

                // Priority order (sticky source):
                // 1. Keep current session if it is Playing (track changes update in place).
                // 2. Switch immediately if another session starts Playing.
                // 3. Keep current session if it is still open & Paused (never lose focus on pause!).
                // 4. Only if current session closed/stopped, fall back to another open Paused session.
                GlobalSystemMediaTransportControlsSession chosen = observedPlaying;
                bool chosenPaused = false;
                if (chosen == null && otherPlaying != null)
                {
                    // Avoid letting a stray non-song chat/voice app steal focus from a paused song.
                    string otherId = "";
                    try { otherId = otherPlaying.SourceAppUserModelId ?? ""; } catch (Exception) { }
                    bool looksLikeChatNoise = otherId.IndexOf("discord", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (observedPaused != null && observedHasSong && looksLikeChatNoise)
                    {
                        chosen = observedPaused;
                        chosenPaused = true;
                    }
                    else
                    {
                        chosen = otherPlaying;
                    }
                }
                else if (chosen == null && observedPaused != null)
                {
                    chosen = observedPaused;
                    chosenPaused = true;
                }
                else if (chosen == null && otherPaused != null && (includePaused || observedSession != null))
                {
                    chosen = otherPaused;
                    chosenPaused = true;
                }

                if (chosen == null)
                {
                    Observe(null);
                    return null;
                }

                var media = new PlayingMedia { IsPlaying = !chosenPaused };
                double rate = 1.0;
                try
                {
                    var info = chosen.GetPlaybackInfo();
                    media.Session = chosen;
                    media.Source = chosen.SourceAppUserModelId;
                    rate = (info.PlaybackRate.HasValue && info.PlaybackRate.Value > 0) ? info.PlaybackRate.Value : 1.0;
                }
                catch (Exception)
                {
                    Observe(null);
                    return null;
                }

                try
                {
                    var timeline = chosen.GetTimelineProperties();
                    media.Duration = Math.Max(0, (timeline.EndTime - timeline.StartTime).TotalSeconds);
                    if (timeline.LastUpdatedTime.Year > 1970)
                    {
                        double elapsed = Math.Max(0, (DateTimeOffset.UtcNow - timeline.LastUpdatedTime).TotalSeconds);
                        double position = (timeline.Position - timeline.StartTime).TotalSeconds + (chosenPaused ? 0 : elapsed * rate);
                        if (media.Duration > 0) position = Math.Min(media.Duration, position);
                        media.Position = Math.Max(0, position);
                    }
                }
                catch (Exception) { } // Some browsers omit the playback clock.

                bool sessionSwitched = Observe(chosen);
                if (sessionSwitched) AppLog.InfoOncePerMinute("media_sw_" + (media.Source ?? ""), "Media", "Active session: " + media.AppName + (chosenPaused ? " (paused)" : " (playing)"));
                bool durationChanged = _lastTimelineDuration >= 0 && Math.Abs(media.Duration - _lastTimelineDuration) > 1.5;
                _lastTimelineDuration = media.Duration;
                bool changed = Interlocked.Exchange(ref _metadataChanged, 0) != 0;
                if (sessionSwitched || durationChanged || changed) _metadata = null;
                if (_metadata == null || sessionSwitched || durationChanged || changed || DateTime.UtcNow >= _nextMetadata)
                {
                    try
                    {
                        var item = await ReadOperationAsync(chosen.TryGetMediaPropertiesAsync(), timeout.Token).ConfigureAwait(false);
                        media.Title = item.Title;
                        media.Artist = item.Artist;
                        media.Album = item.AlbumTitle;
                        media.Artwork = item.Thumbnail;
                        media.ArtworkRevision = ++_artworkRevision;
                        if (!media.IsBrowser && !string.IsNullOrEmpty(media.Title))
                        {
                            media.Title = LyricsLookup.CleanLocalFilename(media.Title);
                            if (string.IsNullOrWhiteSpace(media.Artist))
                            {
                                int split = media.Title.IndexOf(" - ", StringComparison.Ordinal);
                                if (split > 0 && split + 3 < media.Title.Length)
                                {
                                    media.Artist = LyricsLookup.StripUploadPrefix(media.Title.Substring(0, split)).Trim();
                                    media.Title = media.Title.Substring(split + 3).Trim();
                                }
                            }
                        }
                        _metadata = media;
                        _nextMetadata = DateTime.UtcNow.AddSeconds(media.HasSong ? 3 : 1);
                    }
                    catch (Exception) { }
                }
                if (_metadata != null && _metadata != media)
                {
                    media.Title = _metadata.Title; media.Artist = _metadata.Artist;
                    media.Album = _metadata.Album; media.Artwork = _metadata.Artwork;
                    media.ArtworkRevision = _metadata.ArtworkRevision;
                }
                return media;
            }
        }
    }
}
