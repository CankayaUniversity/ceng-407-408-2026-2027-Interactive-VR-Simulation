using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;

namespace WorkplaceStudio.Core
{
    // Content-addressed library of devices cut from user scenes: library.json + <sha256>.glb files.
    public static class LibraryIndex
    {
        // The kind of a model Claude made; every other one was cut from a scene.
        public const string Created = "created";
        public const int FormatVersion = 1, MaximumItems = 200, MaximumDescription = 500;
        public const long MaximumIndexBytes = 1024 * 1024;
        const string IndexFileName = "library.json";

        [Serializable] sealed class IndexDocument
        {
            public int formatVersion;
            public List<LibraryItem> items;
        }

        public static IReadOnlyList<LibraryItem> Load(string folder)
        {
            if (string.IsNullOrWhiteSpace(folder)) throw new InvalidDataException("Library folder is missing.");
            var path = Path.Combine(folder, IndexFileName);
            if (!File.Exists(path)) return Array.Empty<LibraryItem>();
            if (new FileInfo(path).Length > MaximumIndexBytes) throw new InvalidDataException("The library index is too large.");
            IndexDocument doc;
            try { doc = TrainingJson.Read<IndexDocument>(File.ReadAllText(path, Encoding.UTF8)); }
            catch (JsonException error) { throw new InvalidDataException("The library index is invalid: " + error.Message, error); }
            if (doc.formatVersion != FormatVersion) throw new InvalidDataException("Unsupported library index version.");
            if (doc.items == null) throw new InvalidDataException("The library index is missing its item list.");
            if (doc.items.Count > MaximumItems) throw new InvalidDataException("The library can hold at most " + MaximumItems + " items.");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in doc.items)
            {
                Validate(item);
                if (!ids.Add(item.id)) throw new InvalidDataException("Duplicate library item ID.");
            }
            return doc.items;
        }

        public static LibraryItem Add(string folder, string glbFile, LibraryItem item)
        {
            if (string.IsNullOrWhiteSpace(folder)) throw new InvalidDataException("Library folder is missing.");
            if (string.IsNullOrWhiteSpace(glbFile)) throw new InvalidDataException("Library model file is missing.");
            if (item == null) throw new InvalidDataException("Library item is missing.");
            GlbFiles.Validate(glbFile);
            var sha256 = GlbFiles.Sha256(glbFile);
            var entry = new LibraryItem
            {
                id = Guid.NewGuid().ToString("N"),
                kind = item.kind == Created ? Created : "scene",
                equipmentKind = item.equipmentKind,
                file = sha256 + ".glb",
                sha256 = sha256,
                sourceScene = item.sourceScene,
                title = item.title?.Copy(),
                description = item.description?.Copy(),
                sourceNode = item.sourceNode,
                mount = item.mount,
            };
            Validate(entry);
            var items = Load(folder).ToList();
            var destination = FileOf(folder, sha256);
            // Verify an existing GLB before returning a duplicate or skipping the copy: never overwrite a differing file.
            if (File.Exists(destination)) GlbFiles.Verify(destination, sha256);
            var existing = items.FirstOrDefault(x => string.Equals(x.sha256, sha256, StringComparison.OrdinalIgnoreCase));
            if (existing != null) return existing;
            if (items.Count >= MaximumItems) throw new InvalidDataException("The library can hold at most " + MaximumItems + " items.");
            Directory.CreateDirectory(folder);
            if (!File.Exists(destination))
            {
                var temp = destination + "." + Guid.NewGuid().ToString("N") + ".tmp.glb";
                try
                {
                    File.Copy(glbFile, temp);
                    GlbFiles.Verify(temp, sha256);
                    File.Move(temp, destination);
                }
                finally { if (File.Exists(temp)) File.Delete(temp); }
            }
            items.Add(entry);
            WriteIndex(folder, items);
            return entry;
        }

        public static void Remove(string folder, string id)
        {
            if (string.IsNullOrWhiteSpace(folder)) throw new InvalidDataException("Library folder is missing.");
            if (string.IsNullOrWhiteSpace(id)) return;
            var items = Load(folder).ToList();
            int index = items.FindIndex(x => string.Equals(x.id, id, StringComparison.Ordinal));
            if (index < 0) return;
            var sha256 = items[index].sha256;
            items.RemoveAt(index);
            WriteIndex(folder, items);
            if (!items.Any(x => string.Equals(x.sha256, sha256, StringComparison.OrdinalIgnoreCase)))
            {
                var file = FileOf(folder, sha256);
                if (File.Exists(file)) File.Delete(file);
                var png = Path.ChangeExtension(file, ".png");
                if (File.Exists(png)) File.Delete(png);
            }
        }

        public static string FileOf(string folder, string sha256)
        {
            if (string.IsNullOrWhiteSpace(folder)) throw new InvalidDataException("Library folder is missing.");
            if (!IsHex64(sha256)) throw new InvalidDataException("The library hash is invalid.");
            return LocalPaths.Resolve(folder, sha256.ToLowerInvariant() + ".glb");
        }

        static void Validate(LibraryItem item)
        {
            if (item == null) throw new InvalidDataException("Library item is missing.");
            TrainingValidation.Text(item.id, 100, "Library item ID");
            if (item.title == null || string.IsNullOrWhiteSpace((item.title.en ?? "") + (item.title.tr ?? "")))
                throw new InvalidDataException("Library item title is invalid.");
            TrainingValidation.Text(item.title.en, 100, "Library item title", false);
            TrainingValidation.Text(item.title.tr, 100, "Library item title", false);
            TrainingValidation.Text(item.description?.en, MaximumDescription, "Library item description", false);
            TrainingValidation.Text(item.description?.tr, MaximumDescription, "Library item description", false);
            TrainingValidation.Text(item.equipmentKind, 50, "Equipment kind");
            if (!IsHex64(item.sha256)) throw new InvalidDataException("Library item hash is invalid.");
            if (!string.Equals(item.file, item.sha256 + ".glb", StringComparison.Ordinal))
                throw new InvalidDataException("Library item file must match its hash.");
            TrainingValidation.Text(item.sourceScene, 100, "Source scene", false);
            TrainingValidation.Text(item.sourceNode, 200, "Source node", false);
            if (!Enum.IsDefined(typeof(DeviceMount), item.mount)) throw new InvalidDataException("Library item mount is invalid.");
        }

        static bool IsHex64(string value) => GlbFiles.IsSha256(value);

        static void WriteIndex(string folder, List<LibraryItem> items) =>
            AtomicFile.WriteAllText(Path.Combine(folder, IndexFileName), TrainingJson.Write(new IndexDocument { formatVersion = FormatVersion, items = items }));
    }
}
