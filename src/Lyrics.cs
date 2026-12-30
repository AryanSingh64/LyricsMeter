using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Xml;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace LyricsMeter
{
    internal sealed class Lyrics
    {
        internal readonly SortedList<double, string> Lines = new SortedList<double, string>();
        internal string Text;
        internal string Provider;
        internal string Source;
        internal string[] Rows;

        private static readonly Regex Timestamp = new Regex(@"\[(\d{1,4}):([0-5]\d(?:[.:]\d{1,3})?)\]");
        private static readonly Regex Offset = new Regex(@"\[offset:\s*([+-]?\d+)\]", RegexOptions.IgnoreCase);

        private static readonly Regex PlaceholderLine = new Regex(
            @"(?:没有填词|纯音乐|暂无歌词|请您欣赏|请欣赏|此歌曲|该歌曲|无歌词|纯音乐请欣赏|纯\s*音\s*乐|^\s*(?:no\s+lyrics?(?:\s+(?:available|found))?|instrumental(?:\s+track|\s+version)?|music\s+only)\s*$|(?:作\s*[词詞曲]|编\s*曲|制\s*作\s*人|混\s*音|母\s*带|录\s*音)\s*[:：])",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        internal static bool IsPlaceholder(string line)
        {
            if (string.IsNullOrWhiteSpace(line)) return true;
            return PlaceholderLine.IsMatch(line.Trim());
        }

        internal static bool ContainsCjk(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            foreach (char ch in text)
                if ((ch >= '\u4E00' && ch <= '\u9FFF') || (ch >= '\u3400' && ch <= '\u4DBF') || (ch >= '\u3040' && ch <= '\u30FF'))
                    return true;
            return false;
        }

        internal static bool IsCjkOnly(Lyrics lyrics)
        {
            if (lyrics == null || lyrics.Rows == null || lyrics.Rows.Length == 0) return false;
            int cjk = 0, latin = 0;
            foreach (string row in lyrics.Rows)
            {
                if (string.IsNullOrWhiteSpace(row)) continue;
                foreach (char ch in row)
                {
                    if ((ch >= '\u4E00' && ch <= '\u9FFF') || (ch >= '\u3400' && ch <= '\u4DBF')) cjk++;
                    else if ((ch >= 'a' && ch <= 'z') || (ch >= 'A' && ch <= 'Z')) latin++;
                }
            }
            return cjk > 0 && latin == 0;
        }

        internal static Lyrics Parse(string provider, string synced, string plain, string translated = null)
        {
            var lyrics = new Lyrics { Source = provider, Provider = "LyricsMeter", Text = (plain ?? "").Trim() };
            AddLines(lyrics.Lines, synced, false);
            AddLines(lyrics.Lines, translated, true);
            if (lyrics.Lines.Count > 0 && (lyrics.Text.Length == 0 || !string.IsNullOrWhiteSpace(translated)))
                lyrics.Text = string.Join(Environment.NewLine, lyrics.Lines.Values);
            if (string.IsNullOrWhiteSpace(lyrics.Text)) return null;
            lyrics.Rows = lyrics.Lines.Count > 0 ? lyrics.Lines.Values.ToArray()
                : lyrics.Text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(row => row.Trim()).Where(row => row.Length > 0 && !IsPlaceholder(row)).ToArray();
            if (lyrics.Rows.Length == 0) return null;
            lyrics.Text = string.Join(Environment.NewLine, lyrics.Rows);
            return lyrics;
        }

        private static void AddLines(SortedList<double, string> lines, string lrc, bool translation)
        {
            if (string.IsNullOrWhiteSpace(lrc)) return;
            int offset;
            int.TryParse(Offset.Match(lrc).Groups[1].Value, out offset);
            foreach (string line in lrc.Split('\n'))
            {
                var stamps = Timestamp.Matches(line);
                string words = Timestamp.Replace(line, "").Trim();
                foreach (Match stamp in stamps)
                {
                    double time = 60 * int.Parse(stamp.Groups[1].Value)
                        + double.Parse(stamp.Groups[2].Value.Replace(':', '.'), CultureInfo.InvariantCulture) - offset / 1000.0;
                    if (words.Length == 0 || IsPlaceholder(words)) continue; // skip instrumental gaps & provider placeholders
                    if (!translation) lines[time] = words;
                    else if (lines.ContainsKey(time) && words.Length > 0 && lines[time] != words)
                        lines[time] += " / " + words;
                }
            }
        }

        internal int IndexAt(double? position)
        {
            if (Lines.Count == 0 || !position.HasValue)
                return 0;
            int lo = 0, hi = Lines.Count;
            while (lo < hi)
            {
                int mid = lo + (hi - lo) / 2;
                if (Lines.Keys[mid] <= position.Value) lo = mid + 1;
                else hi = mid;
            }
            return lo - 1;
        }

        /// <summary>
        /// Rebuilds an LRC body from the parsed timings so a lookup can be cached
        /// on disk and replayed later without another network round trip.
        /// </summary>
        internal string ToLrc()
        {
            if (Lines.Count == 0) return null;
            var builder = new StringBuilder();
            foreach (var line in Lines)
            {
                double seconds = Math.Max(0, line.Key);
                int minutes = (int)(seconds / 60);
                double rest = seconds - minutes * 60;
                builder.AppendFormat(CultureInfo.InvariantCulture, "[{0}:{1:00}.{2:00}]", minutes, (int)rest,
                    (int)Math.Round((rest - Math.Floor(rest)) * 100));
                builder.AppendLine(line.Value);
            }
            return builder.ToString();
        }
    }

    internal static class LyricsLookup
    {
        private static readonly HttpClient Client = new HttpClient { Timeout = TimeSpan.FromSeconds(12), MaxResponseContentBufferSize = 2097152 };

        static LyricsLookup()
        {
            System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
            Client.DefaultRequestHeaders.UserAgent.ParseAdd("LyricsMeter/0.2");
        }

        internal static string PreferredSource = "";

        internal static readonly string[] SourceNames = new string[]
        {
            "Auto", "LRCLIB", "NetEase", "Unison", "LRC.RED", "KuGou", "Kanojo", "lyrics.ovh", "Saavn", "Musixmatch"
        };

        internal static async Task<Lyrics> FindAsync(PlayingMedia song, CancellationToken token)
        {
            return await FindAsync(song, token, PreferredSource);
        }

        internal static string DisplaySongTitle(PlayingMedia song)
        {
            string title = PrimaryTitle(song, LeadArtist(song));
            return string.IsNullOrWhiteSpace(title) ? song.Title : title;
        }

        internal static async Task<Lyrics> FindAsync(PlayingMedia song, CancellationToken token, string selectedSource)
        {
            if (song == null || !song.HasSong) return null;
            string leadArtist = LeadArtist(song);
            string[] titles = TitleCandidates(song, leadArtist);
            string[] artists = ArtistCandidates(song, leadArtist);
            string songTitle = PrimaryTitle(song, leadArtist);

            // Never return or cache a CJK-only lyric result for a non-CJK track/video.
            bool queryHasCjk = Lyrics.ContainsCjk(song.Title) || Lyrics.ContainsCjk(song.Artist);

            // Resolve canonical (trackName, artistName) first for browser/YouTube uploads or
            // ambiguous metadata so we never hallucinate lyrics or mismatch artists.
            string queryTitle = songTitle;
            string queryArtist = leadArtist;
            if (song.IsBrowser || string.IsNullOrWhiteSpace(leadArtist))
            {
                var resolved = await ResolveCanonicalTrackAsync(song, songTitle, leadArtist, token);
                if (resolved != null)
                {
                    queryTitle = resolved.TrackName;
                    queryArtist = resolved.ArtistName;
                    song = new PlayingMedia
                    {
                        Source = song.Source,
                        Title = queryTitle,
                        Artist = queryArtist,
                        Album = !string.IsNullOrWhiteSpace(resolved.AlbumName) ? resolved.AlbumName : song.Album,
                        Duration = song.Duration > 0 ? song.Duration : resolved.DurationSec
                    };
                    leadArtist = LeadArtist(song);
                    if (string.IsNullOrWhiteSpace(leadArtist)) leadArtist = queryArtist;
                    titles = new[] { queryTitle };
                    artists = new[] { leadArtist };
                    songTitle = queryTitle;
                    queryHasCjk = Lyrics.ContainsCjk(queryTitle) || Lyrics.ContainsCjk(queryArtist);
                }
                else if (song.IsBrowser)
                {
                    // Browser video didn't match a verified recording and lacks strict title+artist credit
                    if (string.IsNullOrWhiteSpace(leadArtist) || string.IsNullOrWhiteSpace(songTitle)) return null;
                    var yt = await FindLrclibAsync(song, new[] { songTitle }, new[] { leadArtist }, leadArtist, token);
                    return RejectBadLyric(yt, queryHasCjk);
                }
            }

            // Browser metadata may describe any video. Never reuse loose cached
            // matches or title-only fallbacks without a verified track identity.
            if (song.IsBrowser && string.IsNullOrEmpty(selectedSource))
            {
                if (string.IsNullOrWhiteSpace(leadArtist) || string.IsNullOrWhiteSpace(songTitle)) return null;
                var yt = await FindLrclibAsync(song, new[] { songTitle }, new[] { leadArtist }, leadArtist, token);
                return RejectBadLyric(yt, queryHasCjk);
            }

            // Manual source selection is exclusive. Only Auto may fall back.
            string preferred = selectedSource ?? "";
            if (preferred.Length > 0)
            {
                Lyrics chosen = null;
                try { chosen = await FindFromAsync(preferred, song, songTitle, leadArtist, token); }
                catch (OperationCanceledException) { throw; }
                catch (Exception) { }
                return RejectBadLyric(chosen, queryHasCjk);
            }
            else
            {
                // Replay what this listener already got for this artist instead of
                // walking every provider again.
                Lyrics cached = RejectBadLyric(UserProfile.CachedLyrics(CacheKey(song), ""), queryHasCjk);
                if (cached != null) return cached;

                // Learn the artist: the source that answered last time goes first.
                string learned = UserProfile.LearnedSource(leadArtist);
                if (learned.Length > 0 && learned != "Auto")
                {
                    Lyrics chosen = null;
                    try { chosen = await FindFromAsync(learned, song, songTitle, leadArtist, token); }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception) { }
                    if (chosen != null && chosen.Lines.Count > 0)
                    {
                        UserProfile.RememberSource(leadArtist, learned);
                        UserProfile.StoreLyrics(CacheKey(song), chosen);
                        return chosen;
                    }
                }
            }

            Lyrics lrclib = await FindLrclibAsync(song, titles, artists, leadArtist, token);
            Lyrics best = lrclib != null && lrclib.Lines.Count > 0 ? lrclib : null;
            Lyrics plain = lrclib != null && lrclib.Lines.Count == 0 ? lrclib : null;

            // A handful of timed rows on a multi-minute track is almost always a
            // partial community upload; keep looking and prefer the fuller result.
            if (best != null && !IsSparse(best, song.Duration)) return Remember(song, leadArtist, best);

            var community = await FirstTimedAsync(
                ct => FindUnisonAsync(song, songTitle, leadArtist, ct),
                ct => FindBiniAsync(song, songTitle, leadArtist, ct), token);
            if (community != null && community.Lines.Count > 0) best = Better(best, community);
            else if (plain == null && community != null) plain = community;
            var alternate = await FirstTimedAsync(
                ct => FindKuGouAsync(song, songTitle, leadArtist, ct),
                ct => FindCatalogLyricsAsync(song, songTitle, leadArtist, ct), token);
            if (alternate != null && alternate.Lines.Count > 0) best = Better(best, alternate);
            else if (plain == null && alternate != null) plain = alternate;

            if (best == null || IsSparse(best, song.Duration))
            {
                // Songs in the NetEase catalogue can have transliterated titles and
                // often carry complete timings where LRCLIB only has a stub.
                var netease = await FindNetEaseAsync(song, songTitle, leadArtist, token);
                if (netease != null && netease.Lines.Count > 0) best = Better(best, netease);
                else if (plain == null) plain = netease;
            }
            if (plain == null) plain = await FindOvhAsync(song, songTitle, leadArtist, token);
            if (best != null) return Remember(song, leadArtist, best);
            if (plain != null) return Remember(song, leadArtist, plain);
            var saavn = await FindSaavnAsync(songTitle, song.Artist, leadArtist, token);
            if (saavn != null) return Remember(song, leadArtist, saavn);
            // Only consult the classical corpus when no modern artist credit exists (prevents wrong-artist hits)
            if (string.IsNullOrWhiteSpace(leadArtist))
                return Remember(song, leadArtist, await FindCompositionAsync(songTitle, token));
            return null;
        }

        [DataContract]
        private sealed class ItunesResponse { [DataMember] public ItunesTrack[] results { get; set; } }
        [DataContract]
        private sealed class ItunesTrack
        {
            [DataMember] public string trackName { get; set; }
            [DataMember] public string artistName { get; set; }
            [DataMember] public string collectionName { get; set; }
            [DataMember] public double trackTimeMillis { get; set; }
        }
        private sealed class CanonicalTrack
        {
            internal string TrackName;
            internal string ArtistName;
            internal string AlbumName;
            internal double DurationSec;
        }

        /// <summary>
        /// Resolves a noisy YouTube/local upload title into a verified canonical (Title, Artist)
        /// via the free iTunes Search catalog before querying lyrics providers. Prevents
        /// hallucinated lyrics on non-music videos and eliminates artist mismatches.
        /// </summary>
        private static async Task<CanonicalTrack> ResolveCanonicalTrackAsync(PlayingMedia song, string title, string artist, CancellationToken token)
        {
            if (string.IsNullOrWhiteSpace(title)) return null;
            string term = string.IsNullOrWhiteSpace(artist) ? title : (title + " " + artist);
            var resp = await ReadAsync<ItunesResponse>(
                "https://itunes.apple.com/search?entity=song&limit=6&term=" + Uri.EscapeDataString(term), token);
            if (resp == null || resp.results == null) return null;

            CanonicalTrack best = null;
            double bestDiff = double.MaxValue;
            foreach (var r in resp.results)
            {
                if (r == null || string.IsNullOrWhiteSpace(r.trackName) || string.IsNullOrWhiteSpace(r.artistName)) continue;
                string rTitle = CleanTitle(r.trackName);
                bool titleOk = Same(rTitle, title);
                if (!titleOk) continue;
                if (!string.IsNullOrWhiteSpace(artist) && !ArtistMatches(r.artistName, song.Artist, artist)) continue;
                double durSec = r.trackTimeMillis > 0 ? r.trackTimeMillis / 1000.0 : 0;
                double diff = (song.Duration > 0 && durSec > 0) ? Math.Abs(song.Duration - durSec) : 0;
                if (song.Duration > 0 && durSec > 0 && diff > 45.0) continue;
                if (diff < bestDiff)
                {
                    bestDiff = diff;
                    best = new CanonicalTrack
                    {
                        TrackName = rTitle.Length > 0 ? rTitle : r.trackName.Trim(),
                        ArtistName = r.artistName.Trim(),
                        AlbumName = (r.collectionName ?? "").Trim(),
                        DurationSec = durSec
                    };
                }
            }
            if (best != null)
                AppLog.InfoOncePerMinute("canon_" + best.ArtistName + "_" + best.TrackName, "Lyrics",
                    "Resolved: " + best.ArtistName + " - " + best.TrackName);
            return best;
        }

        /// <summary>
        /// Keeps what worked for this listener: the source is remembered per artist
        /// and the lyrics are cached so the next play is instant.
        /// </summary>
        private static Lyrics RejectBadLyric(Lyrics lyrics, bool queryHasCjk)
        {
            if (lyrics == null || lyrics.Rows == null || lyrics.Rows.Length == 0) return null;
            if (!queryHasCjk && Lyrics.IsCjkOnly(lyrics)) return null;
            return lyrics;
        }

        private static Lyrics Remember(PlayingMedia song, string leadArtist, Lyrics lyrics)
        {
            bool queryHasCjk = song != null && (Lyrics.ContainsCjk(song.Title) || Lyrics.ContainsCjk(song.Artist));
            lyrics = RejectBadLyric(lyrics, queryHasCjk);
            if (lyrics == null) return null;
            UserProfile.RememberSource(leadArtist, lyrics.Source);
            UserProfile.StoreLyrics(CacheKey(song), lyrics);
            return lyrics;
        }

        /// <summary>
        /// Identity of a song independent of the upload title it arrived with, so
        /// "Song (Video) | Prod. by X" and "Song" share one cached result.
        /// </summary>
        internal static string CacheKey(PlayingMedia song)
        {
            string lead = LeadArtist(song);
            string title = PrimaryTitle(song, lead);
            return UserProfile.ArtistKey(lead) + "|" + UserProfile.ArtistKey(title);
        }

        private static bool IsSparse(Lyrics lyrics, double duration)
        {
            return lyrics != null && lyrics.Lines.Count > 0 && lyrics.Lines.Count < 12 && duration > 150;
        }

        private static Lyrics Better(Lyrics left, Lyrics right)
        {
            if (left == null) return right;
            if (right == null) return left;
            if (left.Lines.Count == 0 && right.Lines.Count > 0) return right;
            if (right.Lines.Count == 0) return left;
            return right.Lines.Count > left.Lines.Count ? right : left;
        }

        private static async Task<Lyrics> FindFromAsync(string source, PlayingMedia song, string title, string lead, CancellationToken token)
        {
            if (song.IsBrowser)
            {
                if (string.IsNullOrWhiteSpace(lead)) return null;
                // Keep uploader names and alternative title fragments out of manual searches.
                song = new PlayingMedia { Source = song.Source, Title = title, Artist = lead, Duration = song.Duration };
                if (source == "LRCLIB") return await FindLrclibAsync(song, new[] { title }, new[] { lead }, lead, token);
                if (source == "Musixmatch") return null; // This legacy option has no verified recording metadata.
            }
            switch (source)
            {
                case "LRCLIB": return await FindLrclibAsync(song, TitleCandidates(song, lead),
                    ArtistCandidates(song, lead), lead, token);
                case "NetEase": return await FindNetEaseAsync(song, title, lead, token);
                case "Unison": return await FindUnisonAsync(song, title, lead, token);
                case "LRC.RED": return await FindBiniAsync(song, title, lead, token);
                case "KuGou": return await FindKuGouAsync(song, title, lead, token);
                case "Kanojo": return await FindCatalogLyricsAsync(song, title, lead, token);
                case "lyrics.ovh": return await FindOvhAsync(song, title, lead, token);
                case "Saavn": return await FindSaavnAsync(title, song.Artist, lead, token);
                case "Musixmatch": return await FindCompositionAsync(title, token);
            }
            return null;
        }

        private static async Task<Lyrics> FindLrclibAsync(PlayingMedia song, string[] titles, string[] artists, string leadArtist, CancellationToken token)
        {
            const string searchApi = "https://lrclib.net/api/v2/search?track_name=";
            var matches = new List<Record>();
            var seen = new HashSet<long>();
            foreach (string candidate in titles)
            {
                token.ThrowIfCancellationRequested();
                string query = Uri.EscapeDataString(candidate);
                // Try every spelling of the artist before falling back to a title-only
                // search: collab uploads name the song one way and the artist another.
                foreach (string artist in artists)
                {
                    AddRecords(matches, seen, await ReadAsync<Record[]>(searchApi + query +
                        "&artist_name=" + Uri.EscapeDataString(artist), token));
                    if (Rank(matches, titles, song, leadArtist, true).Any()) break;
                }
                if (Rank(matches, titles, song, leadArtist, true).Any()) break;
                // Only fall back to title-only LRCLIB search when we have NO artist credit at all.
                if (string.IsNullOrWhiteSpace(leadArtist))
                {
                    AddRecords(matches, seen, await ReadAsync<Record[]>(searchApi + query, token));
                    if (Rank(matches, titles, song, leadArtist, true).Any()) break;
                }
            }
            Record[] found = matches.ToArray();
            var ranked = Rank(found, titles, song, leadArtist, true).Take(3).ToArray();
            // Never return wrong-artist lyrics when an artist credit is known!
            if (ranked.Length == 0 && !song.IsBrowser && string.IsNullOrWhiteSpace(leadArtist))
                ranked = Rank(found, titles, song, leadArtist, false).Take(3).ToArray();

            Lyrics plain = null;
            foreach (var hit in ranked)
            {
                var record = await ReadAsync<Record>("https://lrclib.net/api/get/" + hit.id, token);
                if (record == null) continue;
                // Verify both title AND artist strictly before accepting any LRCLIB record.
                if (song.IsBrowser && (!Same(CleanTitle(record.trackName), titles[0]) ||
                    !ArtistMatches(record.artistName, leadArtist, leadArtist))) continue;
                if (!string.IsNullOrWhiteSpace(leadArtist) && !ArtistMatches(record.artistName, song.Artist, leadArtist)) continue;
                // Keep timed lyrics even when the listed duration differs: videos and
                // remasters routinely run 30-60s longer than the album track, and an
                // offset lyric is far more useful than a frozen unsynced block.
                var lyrics = Lyrics.Parse("LRCLIB", record.syncedLyrics, record.plainLyrics);
                if (lyrics == null) continue;
                if (lyrics.Lines.Count > 0) return lyrics;
                plain = plain ?? lyrics;
            }
            return plain;
        }

        private static async Task<Lyrics> FindOvhAsync(PlayingMedia song, string title, string lead, CancellationToken token)
        {
            var response = await ReadAsync<Record>("https://api.lyrics.ovh/v1/" + Uri.EscapeDataString(lead) + "/" + Uri.EscapeDataString(title), token);
            return response == null ? null : Lyrics.Parse("lyrics.ovh", null, response.lyrics);
        }

        private static async Task<Lyrics> FirstTimedAsync(Func<CancellationToken, Task<Lyrics>> first,
            Func<CancellationToken, Task<Lyrics>> second, CancellationToken token)
        {
            using (var batch = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                var a = first(batch.Token);
                var b = second(batch.Token);
                var ready = await Task.WhenAny(a, b).ConfigureAwait(false);
                var other = ready == a ? b : a;
                var result = await ready.ConfigureAwait(false);
                if (result != null && result.Lines.Count > 0)
                {
                    batch.Cancel();
                    try { await other.ConfigureAwait(false); } catch (OperationCanceledException) { }
                    return result;
                }
                return await other.ConfigureAwait(false) ?? result;
            }
        }

        private static async Task<Lyrics> FindCatalogLyricsAsync(PlayingMedia media, string title, string artist, CancellationToken token)
        {
            string url = "https://lrc.kanojo.eu.org/get?track=" + Uri.EscapeDataString(title) +
                "&artist=" + Uri.EscapeDataString(artist) + "&album=" + Uri.EscapeDataString(media.Album ?? "") +
                "&duration=" + Math.Round(media.Duration).ToString(CultureInfo.InvariantCulture);
            var data = await ReadAsync<CatalogLyrics>(url, token);
            if (data == null || data.lines == null) return null;
            var text = new StringBuilder();
            var timed = new StringBuilder();
            foreach (var row in data.lines)
            {
                if (row == null || string.IsNullOrWhiteSpace(row.words) ||
                    Regex.IsMatch(row.words, @"^(?:\[[^\]]*\]\s*)*(?:\u4f5c\s*[\u66f2\u8bcd\u8a5e]|\u7f16\u66f2|Written by|Composed by)\s*[:\uff1a]", RegexOptions.IgnoreCase)) continue;
                text.AppendLine(row.words.Trim());
                long ms;
                if (data.isSynced && long.TryParse(row.startTimeMs, out ms) && ms >= 0 && ms < 86400000)
                    timed.AppendFormat(CultureInfo.InvariantCulture, "[{0}:{1:00}.{2:000}]{3}\n", ms / 60000, ms / 1000 % 60, ms % 1000, row.words.Trim());
            }
            return Lyrics.Parse(data.providerLyricsDisplayName ?? "Lyrics API", timed.ToString(), text.ToString());
        }

        [DataContract]
        private sealed class CatalogLyrics
        {
            [DataMember] public CatalogLine[] lines { get; set; }
            [DataMember] public bool isSynced { get; set; }
            [DataMember] public string providerLyricsDisplayName { get; set; }
        }
        [DataContract]
        private sealed class CatalogLine
        {
            [DataMember] public string words { get; set; }
            [DataMember] public string startTimeMs { get; set; }
        }

        private sealed class RankedRecord
        {
            internal Record Record;
            internal int TitleScore;
            internal int ArtistScore;
            internal int SyncScore;
            internal double DurationDiff;
        }

        private static Record[] Rank(IEnumerable<Record> rows, string[] titles, PlayingMedia song, string lead, bool requireArtist)
        {
            var ranked = new List<RankedRecord>();
            foreach (Record record in rows ?? new Record[0])
            {
                if (record == null || (!record.hasPlainLyrics && !record.hasSyncedLyrics)) continue;
                string clean = CleanTitle(record.trackName);
                int titleScore = 0;
                foreach (string title in titles)
                {
                    if (Same(clean, title)) { titleScore = 3; break; }
                    if (Similar(clean, title)) titleScore = 1;
                }
                if (titleScore == 0) continue;
                if (song.IsBrowser && titleScore != 3) continue;
                bool artistOk = ArtistMatches(record.artistName, song.Artist, lead);
                if (song.IsBrowser) artistOk = ArtistMatches(record.artistName, lead, lead);
                if (requireArtist && !artistOk) continue;
                double diff = (song.Duration > 0 && record.duration > 0)
                    ? Math.Abs(song.Duration - record.duration) : double.MaxValue;
                ranked.Add(new RankedRecord {
                    Record = record, TitleScore = titleScore, ArtistScore = artistOk ? 1 : 0,
                    SyncScore = record.hasSyncedLyrics ? 1 : 0, DurationDiff = diff });
            }
            ranked.Sort(delegate(RankedRecord a, RankedRecord b)
            {
                int order = b.TitleScore.CompareTo(a.TitleScore);
                if (order != 0) return order;
                order = b.ArtistScore.CompareTo(a.ArtistScore);
                if (order != 0) return order;
                order = b.SyncScore.CompareTo(a.SyncScore);
                if (order != 0) return order;
                return a.DurationDiff.CompareTo(b.DurationDiff);
            });
            var result = new List<Record>(ranked.Count);
            foreach (RankedRecord item in ranked) result.Add(item.Record);
            return result.ToArray();
        }

        private static void AddRecords(List<Record> list, HashSet<long> seen, Record[] rows)
        {
            if (rows == null) return;
            foreach (Record record in rows)
            {
                if (record == null) continue;
                if (record.id > 0 && !seen.Add(record.id)) continue;
                list.Add(record);
            }
        }

        private static bool CompatibleDuration(double played, double listed)
        {
            return played <= 0 || listed <= 0 || Math.Abs(played - listed) <= 5;
        }

        private static async Task<Lyrics> FindBiniAsync(PlayingMedia song, string title, string lead, CancellationToken token)
        {
            var found = await ReadAsync<BiniSearch>("https://lyrics-api.binimum.org/getLyrics?track=" +
                Uri.EscapeDataString(title) + "&artist=" + Uri.EscapeDataString(lead), token);
            if (found == null || found.results == null) return null;
            var record = found.results
                .Where(r => r != null && RecordingMatches(song, title, lead,
                    r.track_name, r.artist_name, r.duration) && Regex.IsMatch(r.isrc ?? "", "^[A-Za-z0-9]{12}$"))
                .OrderBy(r => DurationDistance(song.Duration, r.duration))
                .FirstOrDefault();
            if (record == null) return null;
            try
            {
                using (var response = await Client.GetAsync("https://lrc.red/s/" + record.isrc + ".ttml", token).ConfigureAwait(false))
                {
                    if (!response.IsSuccessStatusCode) return null;
                    return ParseTtml(await response.Content.ReadAsStringAsync().ConfigureAwait(false), "LRC.RED");
                }
            }
            catch (HttpRequestException) { return null; }
            catch (OperationCanceledException) { token.ThrowIfCancellationRequested(); return null; }
        }

        [DataContract]
        private sealed class BiniSearch { [DataMember] public BiniSong[] results { get; set; } }
        [DataContract]
        private sealed class BiniSong
        {
            [DataMember] public string track_name { get; set; }
            [DataMember] public string artist_name { get; set; }
            [DataMember] public double duration { get; set; }
            [DataMember] public string isrc { get; set; }
        }

        private static async Task<Lyrics> FindNetEaseAsync(PlayingMedia song, string cleanTitle, string leadArtist, CancellationToken token)
        {
            var search = await ReadAsync<Search>("https://music.163.com/api/search/get/web", token,
                new Dictionary<string, string> { { "s", cleanTitle + " " + leadArtist }, { "type", "1" }, { "limit", "10" } });
            if (search == null || search.result == null || search.result.songs == null) return null;
            var match = search.result.songs
                .Where(s => s != null && Same(s.name, cleanTitle) &&
                    s.artists != null && s.artists.Any(a => a != null && (Same(a.name, song.Artist) || Same(a.name, leadArtist))) &&
                    (song.Duration <= 0 || s.duration <= 0 || Math.Abs(song.Duration - s.duration / 1000.0) <= 90))
                .OrderBy(s => DurationDistance(song.Duration, s.duration / 1000.0))
                .FirstOrDefault();
            if (match == null) return null;
            var data = await ReadAsync<NetLyrics>("https://music.163.com/api/song/lyric?id=" + match.id + "&lv=-1&tv=-1", token);
            if (data == null || data.lrc == null) return null;
            return Lyrics.Parse("NetEase", data.lrc.lyric, null, data.tlyric == null ? null : data.tlyric.lyric);
        }

        private static double DurationDistance(double played, double listed)
        {
            return (played > 0 && listed > 0) ? Math.Abs(played - listed) : 9999.0;
        }

        private static bool RecordingMatches(PlayingMedia media, string title, string lead, string name, string artist, double duration)
        {
            return Same(CleanTitle(name), title) && ArtistMatches(artist, media.Artist, lead) &&
                (duration <= 0 || media.Duration <= 0 || Math.Abs(duration - media.Duration) <= 90);
        }

        private static async Task<Lyrics> FindKuGouAsync(PlayingMedia media, string title, string lead, CancellationToken token)
        {
            const string api = "https://lyrics.kugou.com/";
            string query = Uri.EscapeDataString(title + " " + lead);
            var search = await ReadAsync<KuSearch>(api + "search?ver=1&man=yes&client=pc&keyword=" + query + "&duration=0", token);
            if (search == null || search.candidates == null) return null;
            var hit = search.candidates
                .Where(k => k != null && RecordingMatches(media, title, lead, k.song, k.singer, k.duration / 1000.0))
                .OrderBy(k => DurationDistance(media.Duration, k.duration / 1000.0))
                .FirstOrDefault();
            if (hit == null || string.IsNullOrEmpty(hit.accesskey)) return null;
            var result = await ReadAsync<KuDownload>(api + "download?ver=1&client=pc&fmt=lrc&charset=utf8&id=" +
                Uri.EscapeDataString(hit.id) + "&accesskey=" + Uri.EscapeDataString(hit.accesskey), token);
            if (result == null || string.IsNullOrWhiteSpace(result.content)) return null;
            try { return Lyrics.Parse("KuGou", Encoding.UTF8.GetString(Convert.FromBase64String(result.content)), null); }
            catch (FormatException) { return null; }
        }

        private static async Task<Lyrics> FindUnisonAsync(PlayingMedia media, string title, string lead, CancellationToken token)
        {
            const string api = "https://unison.betterlyrics.org/lyrics/";
            var search = await ReadAsync<UnisonResult<UnisonSong[]>>(api + "search?q=" + Uri.EscapeDataString(title + " " + lead), token);
            if (search == null || search.data == null) return null;
            Lyrics plain = null;
            foreach (var hit in search.data.Where(u => u != null &&
                RecordingMatches(media, title, lead, u.song, u.artist, u.duration))
                .OrderBy(u => u.format == "plain")
                .ThenBy(u => DurationDistance(media.Duration, u.duration))
                .Take(3))
            {
                var record = await ReadAsync<UnisonResult<UnisonSong>>(api + hit.id, token);
                if (record == null || record.data == null || string.IsNullOrWhiteSpace(record.data.lyrics)) continue;
                var item = record.data;
                Lyrics lyrics = null;
                if (item.format == "ttml") lyrics = ParseTtml(item.lyrics);
                if (item.format == "lrc") lyrics = Lyrics.Parse("Unison", item.lyrics, null);
                if (item.format == "plain") plain = Lyrics.Parse("Unison", null, item.lyrics);
                if (lyrics != null) return lyrics;
            }
            return plain;
        }

        private static Lyrics ParseTtml(string xml, string provider = "Unison")
        {
            var document = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
            try
            {
                using (var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings {
                    DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 2097152 }))
                    document.Load(reader);
            }
            catch (XmlException) { return null; }
            var lrc = new StringBuilder();
            foreach (XmlElement p in document.SelectNodes("//*[local-name()='body']//*[local-name()='p' and @begin]"))
            {
                double seconds = 0;
                string clock = (p.GetAttribute("begin") ?? "").Trim();
                if (clock.EndsWith("ms", StringComparison.OrdinalIgnoreCase))
                {
                    double ms;
                    if (!double.TryParse(clock.Substring(0, clock.Length - 2), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out ms)) continue;
                    seconds = ms / 1000.0;
                }
                else
                {
                    string[] parts = clock.TrimEnd('s', 'S').Split(':');
                    bool valid = parts.Length <= 3;
                    foreach (string part in parts)
                    {
                        double n;
                        if (!double.TryParse(part, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out n))
                        { valid = false; break; }
                        seconds = seconds * 60 + n;
                    }
                    if (!valid) continue;
                }
                if (seconds > 86400) continue;
                long millis = (long)Math.Round(seconds * 1000);
                lrc.AppendFormat(CultureInfo.InvariantCulture, "[{0}:{1:00}.{2:000}]", millis / 60000, millis / 1000 % 60, millis % 1000);
                lrc.AppendLine(Regex.Replace(p.InnerText, @"\s+", " ").Trim());
            }
            return Lyrics.Parse(provider, lrc.ToString(), null);
        }

        [DataContract]
        private sealed class KuSearch { [DataMember] public KuSong[] candidates { get; set; } }
        [DataContract]
        private sealed class KuSong
        {
            [DataMember] public string id { get; set; }
            [DataMember] public string accesskey { get; set; }
            [DataMember] public string singer { get; set; }
            [DataMember] public string song { get; set; }
            [DataMember] public double duration { get; set; }
        }
        [DataContract]
        private sealed class KuDownload { [DataMember] public string content { get; set; } }
        [DataContract]
        private sealed class UnisonResult<T> { [DataMember] public T data { get; set; } }
        [DataContract]
        private sealed class UnisonSong
        {
            [DataMember] public long id { get; set; }
            [DataMember] public string song { get; set; }
            [DataMember] public string artist { get; set; }
            [DataMember] public string format { get; set; }
            [DataMember] public string lyrics { get; set; }
            [DataMember] public double duration { get; set; }
        }

        private static readonly Regex BracketGroup = new Regex(
            @"[\(\[\{\uFF08\uFF3B\u3010]\s*([^\)\]\}\uFF09\uFF3D\u3011]*?)\s*[\)\]\}\uFF09\uFF3D\u3011]",
            RegexOptions.Compiled);
        private static readonly Regex NoiseToken = new Regex(
            @"^(?:official|music|lyric|lyrics|video|audio|visuali[sz]er|mv|m|v|hd|hq|4k|8k|1080p|720p|60fps|remaster|remastered|deluxe|edition|explicit|clean|radio|edit|version|single|album|extended|mix|acoustic|live|performance|session|sessions|cover|karaoke|instrumental|demo|bonus|track|soundtrack|ost|theme|original|premiere|teaser|trailer|clip|officiel|oficial|letra|legendado|ft|feat|featuring|with|prod|by|from|the|full|mp3|flac)$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex StrongNoise = new Regex(
            @"\b(?:official|remaster(?:ed)?|deluxe|explicit|visuali[sz]er|karaoke|instrumental|soundtrack|teaser|trailer|premiere|lyric(?:s|\s+video)?|music\s+video|m/?v|hd|hq|4k|8k|acoustic|cover|demo|remix)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex NoisePrefix = new Regex(
            @"^(?:feat\.?|ft\.?|featuring|with|prod\.?|prod\s+by|directed\s+by|dir\.?|live\b|from\b|recorded\b|performed\b|remaster(?:ed)?\b)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex TrailingNoise = new Regex(
            @"(?:\s*[-\u2013\u2014|]\s*|\s+)(?:official\s+(?:(?:music|lyric|video|audio)\s+)*(?:video|audio)|music\s+video|lyric\s+video|lyrics?|audio|visuali[sz]er|m/?v|hd|hq|4k|8k|remaster(?:ed)?(?:\s+\d{4})?|deluxe(?:\s+edition)?|explicit|clean|radio\s+edit|extended\s+mix)\s*$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);
        // YouTube upload titles carry their metadata after a pipe: "Song | Prod. by X | NO FORMULA".
        private static readonly Regex CreditSegment = new Regex(
            @"^(?:prod(?:uced)?\b.*|mix(?:ed)?\b.*|master(?:ed)?\b.*|record(?:ed)?\b.*|direct(?:ed)?\b.*|shot\b.*|out\s+now\b.*|official\b.*|music\s+video\b.*|lyric(?:s)?\b.*|visuali[sz]er\b.*|audio\b.*|video\b.*|mv\b.*|m/?v\b.*|hd\b.*|hq\b.*|4k\b.*|1080p?\b.*|720p?\b.*|remaster(?:ed)?\b.*|explicit\b.*|clean\b.*|full\s+(?:song|audio|video|album)\b.*|featuring\b.*|feat\.?\b.*|ft\.?\b.*|with\b.*|starring\b.*|cover\b.*|live\b.*|session\b.*|preserved\s+by\b.*|label\b.*|copyright\b.*|\d{4}\b.*|no\s+formula\b.*)$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        internal static string StripUploadPrefix(string text)
        {
            return Regex.Replace(text, @"^\s*(?:#+\s+|\(\d+\)\s+)", "");
        }

        private static readonly Regex AudioExtension = new Regex(@"\.(?:mp3|flac|wav|m4a|aac|ogg|opus|wma|alac|aiff|ape)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex LeadingTrackNumber = new Regex(@"^\s*(?:\d{1,2}\s*[-._)]\s*|\d{2}\s+)", RegexOptions.Compiled);

        internal static string CleanLocalFilename(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "";
            string value = AudioExtension.Replace(text.Trim(), "");
            value = LeadingTrackNumber.Replace(value, "");
            // Only convert underscores when the filename has few or no spaces
            if (value.IndexOf('_') >= 0 && value.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Length <= 2)
                value = value.Replace('_', ' ');
            return Regex.Replace(value, @"\s+", " ").Trim();
        }

        private static string CleanTitle(string title)
        {
            if (string.IsNullOrWhiteSpace(title)) return "";
            string text = System.Net.WebUtility.HtmlDecode(title);
            text = StripUploadPrefix(text);
            text = CleanLocalFilename(text);
            text = Regex.Replace(text, @"(?i)\s*[-|\u2013\u2014]\s*(?:youtube(?: music)?|spotify|soundcloud|vlc media player|windows media player|foobar2000|musicbee|aimp|potplayer|winamp|mpv|mpc-hc|mpc-be)\s*$", "");
            text = Regex.Replace(text, @"\s*[\u2013\u2014]\s*", " - ");
            text = text.Replace('\u2013', '-').Replace('\u2014', '-').Replace('\u2212', '-').Replace('\uFF0D', '-')
                .Replace('\uFF5C', '|').Replace('\uFF08', '(').Replace('\uFF09', ')')
                .Replace('\u3010', '[').Replace('\u3011', ']')
                .Replace('\u200B', ' ').Replace('\u200C', ' ').Replace('\u200D', ' ').Replace('\uFEFF', ' ');
            text = Regex.Replace(text, @"\s*(?:Provided to YouTube by|Auto-generated by YouTube|Released on)[^.]*\.?", " ", RegexOptions.IgnoreCase);
            text = Regex.Replace(text, @"\s+", " ").Trim();
            text = BracketGroup.Replace(text, new MatchEvaluator(RemoveNoiseGroup));
            string previous;
            do
            {
                previous = text;
                text = TrailingNoise.Replace(text, "").Trim();
                text = Regex.Replace(text, @"[\s\-\u2013\u2014|:,\.]+$", "").Trim();
            }
            while (text.Length > 0 && text != previous);
            text = Regex.Replace(text, @"\s+", " ").Trim();
            text = StripCreditSegments(text);
            return text.Trim('"', '\'', ' ', '-', '|', ':', ',', '.');
        }

        /// <summary>
        /// Drops the trailing metadata blocks YouTube appends to upload titles
        /// ("Song | Prod. by X | NO FORMULA") while keeping the song itself intact.
        /// </summary>
        private static string StripCreditSegments(string text)
        {
            if (text.IndexOf('|') < 0) return text;
            string[] parts = text.Split('|');
            int end = parts.Length;
            while (end > 1)
            {
                if (!IsCreditSegment(parts[end - 1])) break;
                end--;
            }
            if (end == parts.Length) return text;
            var kept = new List<string>();
            for (int i = 0; i < end; i++)
            {
                string segment = parts[i].Trim();
                if (segment.Length > 0) kept.Add(segment);
            }
            return kept.Count == 0 ? text : string.Join(" | ", kept.ToArray());
        }

        private static bool IsCreditSegment(string segment)
        {
            string text = (segment ?? "").Trim();
            if (text.Length == 0) return true;
            if (CreditSegment.IsMatch(text)) return true;
            // Tag lines such as "NO FORMULA" or "4K" carry no lower case letters.
            if (text.Length <= 40 && text.IndexOfAny(LowerCaseLetters) < 0 && Regex.IsMatch(text, @"[A-Za-z]"))
                return true;
            return false;
        }

        private static readonly char[] LowerCaseLetters = "abcdefghijklmnopqrstuvwxyz".ToCharArray();

        private static string RemoveNoiseGroup(Match match)
        {
            string inner = match.Groups[1].Value.Trim();
            if (inner.Length == 0) return " ";
            if (StrongNoise.IsMatch(inner) || NoisePrefix.IsMatch(inner) || AllNoise(inner)) return " ";
            return match.Value;
        }

        private static bool AllNoise(string text)
        {
            string[] parts = Regex.Split(text.ToLowerInvariant(), @"[\s,.;:/\\&+\-]+");
            bool any = false;
            foreach (string part in parts)
            {
                if (part.Length == 0) continue;
                any = true;
                if (Regex.IsMatch(part, @"^\d{1,4}(?:p|fps|k)?$", RegexOptions.IgnoreCase)) continue;
                if (!NoiseToken.IsMatch(part)) return false;
            }
            return any;
        }

        /// <summary>
        /// Splits "Artist - Song" (or "Song | Artist") into its two halves.
        /// </summary>
        private static bool SplitTitle(string text, out string left, out string right)
        {
            left = right = "";
            if (string.IsNullOrEmpty(text)) return false;
            int index = text.IndexOf(" - ", StringComparison.Ordinal);
            int length = 3;
            if (index < 0) { index = text.IndexOf(" | ", StringComparison.Ordinal); length = 3; }
            if (index < 0) { index = text.IndexOf('|'); length = 1; }
            if (index <= 0) return false;
            left = text.Substring(0, index).Trim();
            right = text.Substring(index + length).Trim();
            return left.Length > 0 && right.Length > 0;
        }

        private static bool Similar(string left, string right)
        {
            string a = MatchKey(left), b = MatchKey(right);
            return a.Length > 0 && b.Length > 0 && (a == b || a.Contains(b) || b.Contains(a));
        }

        private static bool IsGenericArtist(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return true;
            string key = MatchKey(value);
            if (key.Length == 0) return true;
            return Regex.IsMatch(key, @"^(?:youtube|youtubemusic|vevo|topic|variousartists|unknownartist|unknown|music|auto|provided|soundtrack|ost|nowplaying|applemusic|spotify|tidal|deezer)$")
                || key.EndsWith("topic", StringComparison.Ordinal)
                || key.EndsWith("vevo", StringComparison.Ordinal);
        }

        private static string LeadArtist(PlayingMedia song)
        {
            string[] credits = Credits(song.Artist);
            string lead = credits.Length > 0 ? credits[0].Trim() : "";
            string left, right;
            if (SplitTitle(CleanTitle(song.Title), out left, out right) && !Same(right, lead)
                && !IsGenericArtist(left) && (song.IsBrowser || IsGenericArtist(lead) || Same(left, lead) ||
                    Regex.IsMatch(song.Title, @"(?i)\b(?:official|video|lyrics?|audio|visuali[sz]er|youtube)\b")))
            {
                lead = Credits(left).FirstOrDefault() ?? left;
            }
            if (IsGenericArtist(lead)) return "";
            return lead;
        }

        /// <summary>
        /// Every artist spelling worth trying: the session artist, each collaborator
        /// in a "A x B" credit, and the artists named in the upload title.
        /// </summary>
        private static string[] ArtistCandidates(PlayingMedia song, string lead)
        {
            var list = new List<string>();
            AddArtist(list, lead);
            foreach (string credit in Credits(song.Artist)) AddArtist(list, credit);
            string left, right;
            if (SplitTitle(CleanTitle(song.Title), out left, out right))
            {
                AddArtist(list, left);
                foreach (string credit in Credits(left)) AddArtist(list, credit);
            }
            return list.ToArray();
        }

        private static void AddArtist(List<string> list, string value)
        {
            string artist = (value ?? "").Trim();
            if (artist.Length == 0 || IsGenericArtist(artist)) return;
            string key = MatchKey(artist);
            if (key.Length == 0) return;
            foreach (string existing in list)
                if (MatchKey(existing) == key) return;
            list.Add(artist);
        }

        /// <summary>
        /// The song title on its own, with the artist part removed when the title
        /// carries one ("Raga x Seedhe Maut - Kuch Mat Kar" -> "Kuch Mat Kar").
        /// </summary>
        private static string PrimaryTitle(PlayingMedia song, string lead)
        {
            string clean = CleanTitle(song.Title);
            string left, right;
            if (SplitTitle(clean, out left, out right))
            {
                if (right.Length > 0 && !Same(right, lead) && !IsGenericArtist(right)) return right;
                if (left.Length > 0 && !Same(left, lead) && !IsGenericArtist(left)) return left;
                if (right.Length > 0) return right;
            }
            return clean;
        }

        private static string[] TitleCandidates(PlayingMedia song, string lead)
        {
            var list = new List<string>();
            string clean = CleanTitle(song.Title);
            string left, right;
            bool split = SplitTitle(clean, out left, out right);
            if (split && right.Length > 0 && !Same(right, lead) && !IsGenericArtist(right)) AddCandidate(list, right);
            AddCandidate(list, clean);
            if (split)
            {
                if (right.Length > 0) AddCandidate(list, right);
                if (left.Length > 0) AddCandidate(list, left);
            }
            Match by = Regex.Match(clean, @"^(?<song>.+?)\s+(?:by|from)\s+(?<artist>.+)$", RegexOptions.IgnoreCase);
            if (by.Success) AddCandidate(list, by.Groups["song"].Value);
            if (list.Count == 0) AddCandidate(list, song.Title);
            return list.ToArray();
        }

        private static void AddCandidate(List<string> list, string value)
        {
            string candidate = (value ?? "").Trim().Trim('"', '\'', ' ', '-', '|', ':', ',', '.');
            if (candidate.Length == 0) return;
            string key = MatchKey(candidate);
            if (key.Length == 0) return;
            foreach (string existing in list)
                if (MatchKey(existing) == key) return;
            list.Add(candidate);
        }

        private static string[] Credits(string credit)
        {
            string cleaned = Regex.Replace(credit ?? "", @"\s*[-\u2013\u2014|]\s*(?:topic|vevo|official)\s*$", "", RegexOptions.IgnoreCase);
            return Regex.Split(cleaned,
                @"\s*(?:,|;|/|&|\s+feat\.?\s+|\s+ft\.?\s+|\s+x\s+)\s*", RegexOptions.IgnoreCase)
                .Where(a => a.Length > 0).ToArray();
        }

        private static bool ArtistMatches(string credit, string full, string lead)
        {
            if (Same(credit, full) || Same(credit, lead)) return true;
            var wanted = Credits(full);
            return Credits(credit).Any(a => wanted.Any(b => Same(a, b)));
        }

        private static async Task<Lyrics> FindSaavnAsync(string title, string artist, string lead, CancellationToken token)
        {
            const string api = "https://www.jiosaavn.com/api.php?_format=json&_marker=0&cc=in&api_version=4&__call=";
            var result = await ReadAsync<SaavnSearch>(api + "search.getResults&n=12&q=" + Uri.EscapeDataString(title), token);
            if (result == null || result.results == null) return null;
            foreach (var song in result.results)
            {
                if (song == null || !Same(System.Net.WebUtility.HtmlDecode(song.title), title) || song.more_info == null ||
                    song.more_info.artistMap == null || song.more_info.artistMap.artists == null ||
                    !song.more_info.artistMap.artists.Any(a => a != null && ArtistMatches(a.name, artist, lead))) continue;
                var data = await ReadAsync<Record>(api + "lyrics.getLyrics&lyrics_id=" + Uri.EscapeDataString(song.id), token);
                if (data == null || string.IsNullOrWhiteSpace(data.lyrics)) continue;
                string words = Regex.Replace(data.lyrics, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase);
                return Lyrics.Parse("JioSaavn", null, System.Net.WebUtility.HtmlDecode(Regex.Replace(words, "<[^>]+>", "")));
            }
            return null;
        }

        private static readonly WeakReference<Composition[]> CompositionCache = new WeakReference<Composition[]>(null);
        private static async Task<Lyrics> FindCompositionAsync(string title, CancellationToken token)
        {
            Composition[] compositions;
            if (!CompositionCache.TryGetTarget(out compositions))
            {
                compositions = await ReadAsync<Composition[]>("https://raw.githubusercontent.com/masala-man/swati-tirunal-corpus/main/dataset/corpus.json", token);
                if (compositions == null) return null;
                CompositionCache.SetTarget(compositions);
            }
            string name = Romanized(title);
            var work = compositions.FirstOrDefault(c => c.meta != null && Romanized(c.meta.name) == name);
            if (work == null || work.sahityam == null) return null;
            var verses = new List<string>();
            foreach (string section in new[] { "pallavi", "anupallavi", "charanam" })
            {
                string[][] groups;
                if (work.sahityam.TryGetValue(section, out groups) && groups != null)
                    foreach (var group in groups) if (group != null) verses.AddRange(group);
            }
            return Lyrics.Parse("Swati Tirunal Corpus", null, string.Join("\n", verses));
        }

        private static string Romanized(string value)
        {
            return Regex.Replace((value ?? "").Normalize(System.Text.NormalizationForm.FormD).ToLowerInvariant(), @"[\p{Mn}\s-]", "");
        }

        [DataContract]
        private sealed class Composition { [DataMember] public Artist meta { get; set; } [DataMember] public Dictionary<string,string[][]> sahityam { get; set; } }
        [DataContract]
        private sealed class SaavnSearch { [DataMember] public SaavnSong[] results { get; set; } }
        [DataContract]
        private sealed class SaavnSong { [DataMember] public string id { get; set; } [DataMember] public string title { get; set; } [DataMember] public SaavnInfo more_info { get; set; } }
        [DataContract]
        private sealed class SaavnInfo { [DataMember] public SaavnArtists artistMap { get; set; } }
        [DataContract]
        private sealed class SaavnArtists { [DataMember] public Artist[] artists { get; set; } }

        private static bool Same(string left, string right)
        {
            if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right)) return false;
            string a = MatchKey(left), b = MatchKey(right);
            return a.Length > 0 && a == b;
        }

        private static string MatchKey(string text)
        {
            return Regex.Replace(text.Normalize(NormalizationForm.FormD).ToLowerInvariant(), @"[\p{Mn}\p{P}\p{Z}\s]", "");
        }

        private static async Task<T> ReadAsync<T>(string url, CancellationToken token, Dictionary<string, string> fields = null) where T : class
        {
            token.ThrowIfCancellationRequested();
            try
            {
                using (var request = new HttpRequestMessage(fields == null ? HttpMethod.Get : HttpMethod.Post, url))
                {
                    if (fields != null) request.Content = new FormUrlEncodedContent(fields);
                    if (request.RequestUri.Host == "music.163.com") request.Headers.Referrer = new Uri("https://music.163.com/");
                    using (var response = await Client.SendAsync(request, token).ConfigureAwait(false))
                    {
                        if (!response.IsSuccessStatusCode) return null;
                        using (var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                            return (T)new DataContractJsonSerializer(typeof(T), new DataContractJsonSerializerSettings {
                                UseSimpleDictionaryFormat = true }).ReadObject(stream);
                    }
                }
            }
            catch (OperationCanceledException) { token.ThrowIfCancellationRequested(); }
            catch (SerializationException) { }
            catch (XmlException) { }
            catch (HttpRequestException) { }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            return null;
        }

        [DataContract]
        private sealed class Record
        {
            [DataMember] public long id { get; set; }
            [DataMember] public bool hasPlainLyrics { get; set; }
            [DataMember] public bool hasSyncedLyrics { get; set; }
            [DataMember] public string trackName { get; set; }
            [DataMember] public string artistName { get; set; }
            [DataMember] public string albumName { get; set; }
            [DataMember] public double duration { get; set; }
            [DataMember] public string syncedLyrics { get; set; }
            [DataMember] public string plainLyrics { get; set; }
            [DataMember] public string lyrics { get; set; }
        }
        [DataContract]
        private sealed class Search { [DataMember] public Results result { get; set; } }
        [DataContract]
        private sealed class Results { [DataMember] public Song[] songs { get; set; } }
        [DataContract]
        private sealed class Song
        {
            [DataMember] public long id { get; set; }
            [DataMember] public string name { get; set; }
            [DataMember] public double duration { get; set; }
            [DataMember] public Artist[] artists { get; set; }
        }
        [DataContract]
        private sealed class Artist { [DataMember] public string name { get; set; } }
        [DataContract]
        private sealed class NetLyrics { [DataMember] public Lrc lrc { get; set; } [DataMember] public Lrc tlyric { get; set; } }
        [DataContract]
        private sealed class Lrc { [DataMember] public string lyric { get; set; } }
    }
}
