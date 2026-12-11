using System;
using System.IO;
using System.Text;

namespace WorkplaceStudio.Core
{
    // Writes a whole file so a reader never sees half of it: a temporary file in the same folder,
    // flushed to disk, then swapped in. UTF-8 without a byte order mark.
    public static class AtomicFile
    {
        public static void WriteAllText(string path, string text)
        {
            var full = Path.GetFullPath(path);
            var folder = Path.GetDirectoryName(full);
            Directory.CreateDirectory(folder);
            var temporary = Path.Combine(folder, "." + Path.GetFileName(full) + "." + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    var bytes = new UTF8Encoding(false).GetBytes(text ?? "");
                    stream.Write(bytes, 0, bytes.Length); stream.Flush(true);
                }
                if (File.Exists(full)) File.Replace(temporary, full, null);
                else File.Move(temporary, full);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
    }
}
