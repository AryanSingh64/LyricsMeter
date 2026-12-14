using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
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

        internal string Description
        {
            get { return string.IsNullOrWhiteSpace(Title) ? Source :
                string.IsNullOrWhiteSpace(Artist) ? Title : Artist + " \u2014 " + Title; }
        }

        internal bool HasSong
        {
            get { return !string.IsNullOrWhiteSpace(Title); }
        }

        internal string SongKey
        {
            get { return HasSong ? Artist + "\n" + Title + "\n" + Album + "\n" + Math.Round(Duration) : null; }
        }
    }

    internal sealed class MediaMonitor : IDisposable
    {
        private GlobalSystemMediaTransportControlsSessionManager _manager;

        private GlobalSystemMediaTransportControlsSession _observed;
        private string _observedSource;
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
                string source = null;
                if (session != null)
                {
                    try { source = session.SourceAppUserModelId; } catch (Exception) { }
                    try { session.MediaPropertiesChanged += OnMetadataChanged; } catch (Exception) { }
                }
                if (!string.Equals(_observedSource, source, StringComparison.OrdinalIgnoreCase))
                {
                    _observedSource = source;
                    _metadata = null;
                }
                return true;
            }
        }

        public void Dispose()
        {
            lock (_sessionLock) { Observe(null); _disposed = true; }
        }

        internal async Task<PlayingMedia> GetNowPlayingAsync()
        {
            try
            {
                PlayingMedia media = await ReadMediaSessionAsync().ConfigureAwait(false);
                if (media != null) return media;
            }
            catch (Exception)
            {
                // The media service may be unavailable or restarting.
                _manager = null;
            }

            string app = AudioPlayback.FindAudibleApp();
            return app == null ? null : new PlayingMedia { Source = app };
        }

        internal static async Task<T> ReadOperationAsync<T>(IAsyncOperation<T> operation, CancellationToken token)
        {
            var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (token.Register(() => result.TrySetCanceled()))
            {
                operation.Completed = (op, status) => {
                    try { result.TrySetResult(op.GetResults()); }
                    catch (Exception error) { result.TrySetException(error); }
                };
                try { return await result.Task.ConfigureAwait(false); }
                finally
                {
                    if (token.IsCancellationRequested) operation.Cancel();
                    else operation.Close();
                }
            }
        }

        private async Task<PlayingMedia> ReadMediaSessionAsync()
        {
            using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3)))
            {
                if (_manager == null)
                    _manager = await ReadOperationAsync(GlobalSystemMediaTransportControlsSessionManager.RequestAsync(), timeout.Token)
                        .ConfigureAwait(false);

                var current = _manager.GetCurrentSession();
                foreach (var session in new[] { current }.Concat(_manager.GetSessions()).Where(s => s != null).Distinct())
                {
                    var media = new PlayingMedia();
                    double rate;
                    try
                    {
                        var info = session.GetPlaybackInfo();
                        if (info.PlaybackStatus != GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                            continue;
                        media.Session = session;
                        media.Source = session.SourceAppUserModelId;
                        rate = (info.PlaybackRate.HasValue && info.PlaybackRate.Value > 0) ? info.PlaybackRate.Value : 1.0;
                    }
                    catch (Exception) { continue; } // Session closed during enumeration.

                    try
                    {
                        var timeline = session.GetTimelineProperties();
                        media.Duration = Math.Max(0, (timeline.EndTime - timeline.StartTime).TotalSeconds);
                        if (timeline.LastUpdatedTime.Year > 1970)
                        {
                            double elapsed = Math.Max(0, (DateTimeOffset.UtcNow - timeline.LastUpdatedTime).TotalSeconds);
                            double position = (timeline.Position - timeline.StartTime).TotalSeconds + elapsed * rate;
                            if (media.Duration > 0) position = Math.Min(media.Duration, position);
                            media.Position = Math.Max(0, position);
                        }
                    }
                    catch (Exception) { } // Some browsers omit the playback clock.

                    bool sessionSwitched = Observe(session);
                    bool durationChanged = _lastTimelineDuration >= 0 && Math.Abs(media.Duration - _lastTimelineDuration) > 1.5;
                    _lastTimelineDuration = media.Duration;
                    bool changed = Interlocked.Exchange(ref _metadataChanged, 0) != 0;
                    if (_metadata == null || sessionSwitched || durationChanged || changed || DateTime.UtcNow >= _nextMetadata)
                    {
                        try
                        {
                            var item = await ReadOperationAsync(session.TryGetMediaPropertiesAsync(), timeout.Token).ConfigureAwait(false);
                            media.Title = item.Title;
                            media.Artist = item.Artist;
                            media.Album = item.AlbumTitle;
                            media.Artwork = item.Thumbnail;
                            media.ArtworkRevision = ++_artworkRevision;
                            if (string.IsNullOrWhiteSpace(media.Artist) && !string.IsNullOrEmpty(media.Title))
                            {
                                int split = media.Title.IndexOf(" - ", StringComparison.Ordinal);
                                if (split > 0 && split + 3 < media.Title.Length)
                                {
                                    media.Artist = LyricsLookup.StripUploadPrefix(media.Title.Substring(0, split)).Trim();
                                    media.Title = media.Title.Substring(split + 3).Trim();
                                }
                            }
                            if (!string.IsNullOrWhiteSpace(media.Title) || _metadata == null)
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
                return null;
            }
        }
    }
}
