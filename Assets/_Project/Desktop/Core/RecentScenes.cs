using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace WorkplaceStudio.Core
{
    // recent.json: the scenes opened last, newest first. Keys come from SceneKeys and compare without case.
    public sealed class RecentScenes
    {
        public const int Max = 50;

        [Serializable] public sealed class Entry
        {
            public string key;
            public DateTime openedUtc;
        }

        readonly List<Entry> entries = new List<Entry>();

        public IReadOnlyList<string> Keys => entries.Select(entry => entry.key).ToList();
        public string Last => entries.Count > 0 ? entries[0].key : null;
        public DateTime? Opened(string key) => Find(key)?.openedUtc;

        public void Touch(string key, DateTime utc)
        {
            if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("A scene key is required.", nameof(key));
            var entry = Find(key);
            if (entry == null) entry = new Entry { key = key };
            else entries.Remove(entry);
            entry.openedUtc = utc.Kind == DateTimeKind.Local ? utc.ToUniversalTime() : DateTime.SpecifyKind(utc, DateTimeKind.Utc);
            entries.Insert(0, entry);
            Order();
        }

        public void Forget(string key)
        {
            var entry = Find(key);
            if (entry != null) entries.Remove(entry);
        }

        public static RecentScenes Load(string file)
        {
            var recent = new RecentScenes();
            try
            {
                if (!File.Exists(file) || new FileInfo(file).Length > 256 * 1024) return recent;
                var saved = JsonConvert.DeserializeObject<List<Entry>>(File.ReadAllText(file));
                foreach (var entry in saved ?? new List<Entry>())
                {
                    if (entry == null || string.IsNullOrWhiteSpace(entry.key) || recent.Find(entry.key) != null) continue;
                    var opened = entry.openedUtc.Kind == DateTimeKind.Local ? entry.openedUtc.ToUniversalTime() : DateTime.SpecifyKind(entry.openedUtc, DateTimeKind.Utc);
                    recent.entries.Add(new Entry { key = entry.key, openedUtc = opened });
                }
                recent.Order();
                return recent;
            }
            catch (Exception error) when (error is IOException || error is JsonException || error is UnauthorizedAccessException) { return new RecentScenes(); }
        }

        public void Save(string file) => AtomicFile.WriteAllText(file, JsonConvert.SerializeObject(entries, Formatting.Indented));

        Entry Find(string key) => key == null ? null : entries.FirstOrDefault(entry => SceneKeys.Same(entry.key, key));

        void Order()
        {
            // Stable: equal times keep the most recent touch first.
            var ordered = entries.OrderByDescending(entry => entry.openedUtc).Take(Max).ToList();
            entries.Clear(); entries.AddRange(ordered);
        }
    }

    public static class SceneKeys
    {
        public static string Team(string environmentId) => "team:" + environmentId;
        public static string Folder(string path) => "folder:" + Path.GetFullPath(path).TrimEnd('\\', '/');
        public static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }
}
