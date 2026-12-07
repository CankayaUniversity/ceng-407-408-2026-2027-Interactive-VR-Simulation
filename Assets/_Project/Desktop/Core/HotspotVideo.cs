using System;
using System.IO;
using System.Linq;

namespace WorkplaceStudio.Core
{
    [Serializable]
    public sealed class HotspotVideo
    {
        static readonly string[] Extensions = { ".mp4", ".mov", ".m4v", ".webm", ".wmv" };
        public const string FileFilter = "*.mp4;*.mov;*.m4v;*.webm;*.wmv";
        public string name, extension, sha256, youtubeId;

        [Newtonsoft.Json.JsonIgnore]
        public string LocalFile => sha256 == null ? null : "assets/video-" + sha256.ToLowerInvariant() + extension;

        public void Validate()
        {
            if (youtubeId != null)
            {
                if (!IsYoutubeId(youtubeId) || name != null || extension != null || sha256 != null)
                    throw new InvalidDataException("The YouTube video reference is invalid.");
                return;
            }
            TrainingValidation.Text(name, 260, "Video file name");
            if (!Extensions.Contains(extension) || sha256 == null || sha256.Length != 64 || !sha256.All(Uri.IsHexDigit))
                throw new InvalidDataException("The local video reference is invalid.");
        }

        public static HotspotVideo FromYoutube(string link)
        {
            if (link == null || link.Length > 2048 || !Uri.TryCreate(link.Trim(), UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp) || uri.UserInfo.Length != 0 || !uri.IsDefaultPort)
                throw new InvalidDataException("Enter a YouTube video link.");
            var path = uri.AbsolutePath.Trim('/').Split('/');
            string id = null;
            switch (uri.Host)
            {
                case "youtu.be":
                    if (path.Length == 1) id = path[0];
                    break;
                case "youtube.com":
                case "www.youtube.com":
                case "m.youtube.com":
                    if (path.Length == 1 && path[0] == "watch")
                        id = uri.Query.TrimStart('?').Split('&').FirstOrDefault(part => part.StartsWith("v=", StringComparison.Ordinal))?.Substring(2);
                    if (path.Length == 2 && (path[0] == "embed" || path[0] == "shorts" || path[0] == "live")) id = path[1];
                    break;
                case "www.youtube-nocookie.com":
                    if (path.Length == 2 && path[0] == "embed") id = path[1];
                    break;
            }
            if (!IsYoutubeId(id)) throw new InvalidDataException("Enter a YouTube video link.");
            return new HotspotVideo { youtubeId = id };
        }

        static bool IsYoutubeId(string id) => id != null && id.Length == 11 && id.All(c =>
            (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-' || c == '_');

        public static HotspotVideo StageLocal(string path, string stagingDirectory)
        {
            var extension = Path.GetExtension(path).ToLowerInvariant();
            if (!Extensions.Contains(extension)) throw new InvalidDataException("Choose an MP4, MOV, M4V, WebM or WMV video.");
            var video = new HotspotVideo { name = Path.GetFileName(path), extension = extension, sha256 = GlbFiles.Sha256(path) };
            video.Validate();
            video.CopyToProject(path, LocalPaths.Resolve(stagingDirectory, video.LocalFile));
            return video;
        }

        internal void VerifyFile(string path)
        {
            if (!File.Exists(path) || new FileInfo(path).Length == 0 || !string.Equals(GlbFiles.Sha256(path), sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("A hotspot video is empty, missing or has changed.");
        }

        internal void CopyToProject(string source, string target)
        {
            if (File.Exists(target)) { VerifyFile(target); return; }
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            var temporary = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.Copy(source, temporary);
                VerifyFile(temporary);
                try { File.Move(temporary, target); }
                catch (IOException) when (File.Exists(target)) { VerifyFile(target); }
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
    }
}
