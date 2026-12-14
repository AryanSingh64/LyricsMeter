using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace LyricsMeter
{
    [DataContract]
    internal sealed class ProfileCacheEntry
    {
        [DataMember] public string Key;
        [DataMember] public string Source;
        [DataMember] public string Lrc;
        [DataMember] public string Plain;
        [DataMember] public long Stamp;
    }

    [DataContract]
    internal sealed class ProfileData
    {
        [DataMember] public Dictionary<string, string> LearnedSources = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        [DataMember] public List<ProfileCacheEntry> Cache = new List<ProfileCacheEntry>();
        [DataMember] public Dictionary<string, int> Plays = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        [DataMember] public List<string> Recent = new List<string>();
        [DataMember] public int CardX = -1;
        [DataMember] public int CardY = -1;
        [DataMember] public bool SmartSource = true;
    }

    /// <summary>
    /// Per-user state that follows the person using the app, not the build:
    /// which source worked for which artist, lyrics already fetched, where the
    /// player card was parked and what was played recently.
    /// </summary>
    internal static class UserProfile
    {
        private static readonly object Gate = new object();
        private static ProfileData _data;
        private static bool _dirty;
        private static string _path;

        internal static int MaxCacheEntries = 120;

        internal static string FilePath
        {
            get
            {
                if (_path == null)
                {
                    string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                    if (string.IsNullOrEmpty(root)) root = Path.GetTempPath();
                    _path = Path.Combine(Path.Combine(root, "LyricsMeter"), "profile.json");
                }
                return _path;
            }
        }

        internal static ProfileData Data
        {
            get
            {
                lock (Gate)
                {
                    if (_data == null) _data = Load();
                    return _data;
                }
            }
        }

        private static ProfileData Load()
        {
            var data = new ProfileData();
            try
            {
                if (File.Exists(FilePath))
                {
                    using (var stream = File.OpenRead(FilePath))
                    {
                        var serializer = new DataContractJsonSerializer(typeof(ProfileData));
                        var loaded = serializer.ReadObject(stream) as ProfileData;
                        if (loaded != null)
                        {
                            if (loaded.LearnedSources == null) loaded.LearnedSources = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                            if (loaded.Plays == null) loaded.Plays = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                            if (loaded.Cache == null) loaded.Cache = new List<ProfileCacheEntry>();
                            if (loaded.Recent == null) loaded.Recent = new List<string>();
                            data = loaded;
                        }
                    }
                }
            }
            catch (Exception) { }
            return data;
        }

        internal static void Save()
        {
            lock (Gate)
            {
                _dirty = true;
                SaveNow();
            }
        }

        internal static void SaveNow()
        {
            ProfileData data;
            lock (Gate)
            {
                if (_data == null || !_dirty) return;
                data = _data;
                _dirty = false;
            }
            try
            {
                string folder = Path.GetDirectoryName(FilePath);
                if (!string.IsNullOrEmpty(folder) && !Directory.Exists(folder)) Directory.CreateDirectory(folder);
                string temp = FilePath + ".tmp";
                var serializer = new DataContractJsonSerializer(typeof(ProfileData));
                using (var stream = File.Create(temp))
                    serializer.WriteObject(stream, data);
                if (File.Exists(FilePath)) File.Delete(FilePath);
                File.Move(temp, FilePath);
            }
            catch (Exception)
            {
                lock (Gate) { _dirty = true; }
            }
        }

        internal static string ArtistKey(string artist)
        {
            if (string.IsNullOrWhiteSpace(artist)) return "";
            var builder = new StringBuilder(artist.Length);
            foreach (char c in artist.ToLowerInvariant())
                if (char.IsLetterOrDigit(c)) builder.Append(c);
            string key = builder.ToString();
            return key.Length > 80 ? key.Substring(0, 80) : key;
        }

        /// <summary>
        /// The source that worked last time for this artist, so the next lookup
        /// starts in the right place instead of walking the whole provider list.
        /// </summary>
        internal static string LearnedSource(string artist)
        {
            string key = ArtistKey(artist);
            if (key.Length == 0) return "";
            lock (Gate)
            {
                string source;
                return Data.LearnedSources.TryGetValue(key, out source) ? source ?? "" : "";
            }
        }

        internal static void RememberSource(string artist, string source)
        {
            string key = ArtistKey(artist);
            if (key.Length == 0 || string.IsNullOrEmpty(source)) return;
            lock (Gate)
            {
                var data = Data;
                if (data.LearnedSources.ContainsKey(key) && data.LearnedSources[key] == source) return;
                data.LearnedSources[key] = source;
                if (data.LearnedSources.Count > 400) data.LearnedSources.Remove(data.LearnedSources.Keys.First());
                _dirty = true;
            }
            Save();
        }

        internal static void NotePlay(string artist)
        {
            string key = ArtistKey(artist);
            if (key.Length == 0) return;
            lock (Gate)
            {
                var data = Data;
                int count;
                data.Plays.TryGetValue(key, out count);
                data.Plays[key] = count + 1;
                data.Recent.Remove(key);
                data.Recent.Insert(0, key);
                if (data.Recent.Count > 12) data.Recent.RemoveRange(12, data.Recent.Count - 12);
                if (data.Plays.Count > 400) data.Plays.Remove(data.Plays.Keys.First());
                _dirty = true;
            }
            Save();
        }

        internal static Lyrics CachedLyrics(string songKey, string requiredSource)
        {
            if (string.IsNullOrEmpty(songKey)) return null;
            lock (Gate)
            {
                var data = Data;
                for (int i = 0; i < data.Cache.Count; i++)
                {
                    var entry = data.Cache[i];
                    if (entry == null || !string.Equals(entry.Key, songKey, StringComparison.OrdinalIgnoreCase)) continue;
                    if (!string.IsNullOrEmpty(requiredSource) &&
                        !string.Equals(entry.Source, requiredSource, StringComparison.OrdinalIgnoreCase)) return null;
                    if (DateTime.UtcNow.Ticks - entry.Stamp > TimeSpan.FromDays(45).Ticks) return null;
                    return Lyrics.Parse(entry.Source, entry.Lrc, entry.Plain);
                }
            }
            return null;
        }

        internal static void StoreLyrics(string songKey, Lyrics lyrics)
        {
            if (string.IsNullOrEmpty(songKey) || lyrics == null) return;
            lock (Gate)
            {
                var data = Data;
                data.Cache.RemoveAll(entry => entry != null &&
                    string.Equals(entry.Key, songKey, StringComparison.OrdinalIgnoreCase));
                data.Cache.Add(new ProfileCacheEntry
                {
                    Key = songKey,
                    Source = lyrics.Source ?? "LyricsMeter",
                    Lrc = lyrics.Lines.Count > 0 ? lyrics.ToLrc() : null,
                    Plain = lyrics.Lines.Count > 0 ? null : lyrics.Text,
                    Stamp = DateTime.UtcNow.Ticks
                });
                if (data.Cache.Count > MaxCacheEntries)
                    data.Cache.RemoveRange(0, data.Cache.Count - MaxCacheEntries);
                _dirty = true;
            }
            Save();
        }

        internal static void ForgetLyrics(string songKey)
        {
            if (string.IsNullOrEmpty(songKey)) return;
            lock (Gate)
            {
                var data = Data;
                int removed = data.Cache.RemoveAll(entry => entry != null &&
                    string.Equals(entry.Key, songKey, StringComparison.OrdinalIgnoreCase));
                if (removed > 0) _dirty = true;
            }
            Save();
        }

        internal static Point CardPosition
        {
            get
            {
                lock (Gate)
                {
                    var data = Data;
                    return new Point(data.CardX, data.CardY);
                }
            }
            set
            {
                lock (Gate)
                {
                    var data = Data;
                    if (data.CardX == value.X && data.CardY == value.Y) return;
                    data.CardX = value.X;
                    data.CardY = value.Y;
                    _dirty = true;
                }
                Save();
            }
        }
    }
}
