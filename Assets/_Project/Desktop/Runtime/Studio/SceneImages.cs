using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using WorkplaceStudio.Core;
using Object = UnityEngine.Object;

namespace WorkplaceStudio.Desktop
{
    // The pictures of the home screen and the library, read from disk once and kept while they show: a scene's
    // thumbnail (or the picture a team scene ships with), the small circle of the photo it was made from and its build
    // layers. A rebuild runs Begin, asks for the pictures it shows and runs End, which frees the rest; build layers and
    // the pin's picture are kept until the next rebuild.
    public sealed class SceneImages
    {
        // The strip keeps 640 px thumbnails for card memory; full-panel previews (Settings, Pin) load up to 1600 px.
        // The build layers keep at most 512 px on their long side.
        const int StripThumbnailWidth = 640, FullThumbnailWidth = ThumbnailCapture.Width, PhotoWidth = 96, LayerSide = 512;

        readonly Dictionary<string, (DateTime Stamp, Texture2D Texture)> textures = new Dictionary<string, (DateTime, Texture2D)>();
        HashSet<string> used = new HashSet<string>();

        public void Begin() => used = new HashSet<string>();

        public void End()
        {
            foreach (var key in textures.Keys.Where(k => !used.Contains(k)).ToList())
            {
                if (textures[key].Texture != null) Object.Destroy(textures[key].Texture);
                textures.Remove(key);
            }
        }

        public Texture Thumbnail(SceneEntry entry) => Thumbnail(entry, StripThumbnailWidth, used);

        public Texture Photo(SceneEntry entry) => entry?.SourcePhoto != null ? Cached(entry.SourcePhoto, PhotoWidth, used) : null;

        // A build layer or the photo under them, read on the first hover.
        public Texture Layer(string path) => Cached(path, LayerSide, null, LayerSide);

        // The picture the pin into a scene or Settings shows: its thumbnail, else the photo it was made from.
        public Texture Picture(SceneEntry entry)
        {
            if (entry == null) return null;
            return Thumbnail(entry, FullThumbnailWidth, null) ?? (entry.SourcePhoto != null ? Cached(entry.SourcePhoto, FullThumbnailWidth, null) : null);
        }

        public void Dispose()
        {
            foreach (var cached in textures.Values) if (cached.Texture != null) Object.Destroy(cached.Texture);
            textures.Clear();
        }

        Texture Thumbnail(SceneEntry entry, int maxWidth, HashSet<string> keep)
        {
            if (entry == null) return null;
            var captured = entry.Thumbnail != null ? Cached(entry.Thumbnail, maxWidth, keep) : null;
            if (captured != null) return captured;
            // A team scene that has not been opened on this computer yet shows the picture that ships with the app.
            return !entry.IsUserScene && entry.EnvironmentId != null ? Resources.Load<Texture2D>("StudioThumbnails/" + entry.EnvironmentId) : null;
        }

        // `keep` is the set of pictures the current rebuild shows; null for one that only lasts until the next rebuild.
        Texture2D Cached(string path, int maxWidth, HashSet<string> keep, int maxHeight = int.MaxValue)
        {
            var key = maxWidth + "|" + maxHeight + "|" + path;
            DateTime stamp;
            try { stamp = File.GetLastWriteTimeUtc(path); }
            catch (Exception) { return null; }
            if (textures.TryGetValue(key, out var cached))
            {
                if (cached.Stamp == stamp && cached.Texture != null) { keep?.Add(key); return cached.Texture; }
                if (cached.Texture != null) Object.Destroy(cached.Texture);
                textures.Remove(key);
            }
            var loaded = ThumbnailCapture.Load(path, maxWidth, maxHeight);
            if (loaded == null) return null;
            textures[key] = (stamp, loaded); keep?.Add(key);
            return loaded;
        }
    }
}
