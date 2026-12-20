using System;
using System.IO;
using System.Text;

namespace WorkplaceStudio.Core
{
    // Writes a whole file so a reader never sees half of it: a temporary file in the same folder,
    // flushed to disk, then swapped in. UTF-8 without a byte order mark.
    public static class AtomicFile
    {
        public static void WriteAllText(string path, string text) =>
            WriteAllBytes(path, new UTF8Encoding(false).GetBytes(text ?? ""));

        public static void WriteAllBytes(string path, byte[] bytes)
        {
            bytes = bytes ?? Array.Empty<byte>();
            var full = Path.GetFullPath(path);
            var folder = Path.GetDirectoryName(full);
            Directory.CreateDirectory(folder);
            var temporary = Path.Combine(folder, "." + Path.GetFileName(full) + "." + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(bytes, 0, bytes.Length); stream.Flush(true);
                }
                if (File.Exists(full)) Replace(temporary, full);
                else File.Move(temporary, full);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }

        // A virus scanner or the search indexer may hold the old file for a moment right after it was written; Windows then
        // refuses the swap ("unable to remove the file to be replaced"). Try again briefly before giving up.
        static void Replace(string temporary, string full)
        {
            for (int attempt = 1; ; attempt++)
            {
                try { File.Replace(temporary, full, null); return; }
                catch (IOException) when (attempt < 20 && File.Exists(temporary)) { System.Threading.Thread.Sleep(100); }
            }
        }
    }
}
