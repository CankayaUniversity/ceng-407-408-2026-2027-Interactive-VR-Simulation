using System;
using System.IO;
using System.Linq;
using WorkplaceStudio.Core;

static partial class Program
{
    static void LibraryIndexTests()
    {
        string NewFolder(string name)
        {
            var folder = Path.Combine(temporary, "library-" + name + "-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            return folder;
        }

        Test("IndexRoundTrip", () =>
        {
            Check(StudioPaths.Library == Path.Combine(StudioPaths.DataRoot, "Library"));
            var folder = NewFolder("roundtrip");
            Check(LibraryIndex.Load(folder).Count == 0);
            var glb = Path.Combine(temporary, "library-part.glb");
            WriteGlb(glb, "{\"asset\":{\"version\":\"2.0\"},\"buffers\":[{\"byteLength\":4}]}");
            var sha = GlbFiles.Sha256(glb);
            var added = LibraryIndex.Add(folder, glb, new LibraryItem
            {
                equipmentKind = "cockpit",
                sourceScene = "Pist 27",
                title = new LocalText { en = "Cockpit", tr = "Kokpit" },
                mount = DeviceMount.Floor,
            });
            Check(added.id.Length == 32 && added.kind == "scene" && added.equipmentKind == "cockpit");
            Check(added.sha256 == sha && added.file == sha + ".glb" && added.sourceScene == "Pist 27");
            Check(added.title.en == "Cockpit" && added.title.tr == "Kokpit" && added.mount == DeviceMount.Floor);
            var file = LibraryIndex.FileOf(folder, sha);
            var png = Path.ChangeExtension(file, ".png");
            File.WriteAllBytes(png, new byte[] { 137, 80, 78, 71 });
            Check(File.Exists(file) && GlbFiles.Sha256(file) == sha && File.Exists(png));

            var loaded = LibraryIndex.Load(folder);
            Check(loaded.Count == 1 && loaded[0].id == added.id && loaded[0].sha256 == sha && loaded[0].file == added.file);
            Check(loaded[0].equipmentKind == "cockpit" && loaded[0].sourceScene == "Pist 27" && loaded[0].mount == DeviceMount.Floor);
            Check(loaded[0].title.en == "Cockpit" && loaded[0].title.tr == "Kokpit");

            var duplicate = LibraryIndex.Add(folder, glb, new LibraryItem
            {
                equipmentKind = "cockpit",
                title = new LocalText { en = "Other" },
                mount = DeviceMount.Wall,
            });
            Check(duplicate.id == added.id && LibraryIndex.Load(folder).Count == 1);

            LibraryIndex.Remove(folder, "unknown-id");
            Check(LibraryIndex.Load(folder).Count == 1 && File.Exists(file) && File.Exists(png));
            LibraryIndex.Remove(folder, added.id);
            Check(LibraryIndex.Load(folder).Count == 0 && !File.Exists(file) && !File.Exists(png));
        });

        Test("IndexRejectsOversizedJson", () =>
        {
            var folder = NewFolder("invalid");
            var index = Path.Combine(folder, "library.json");
            File.WriteAllText(index, new string(' ', (int)LibraryIndex.MaximumIndexBytes + 1));
            Reject(() => LibraryIndex.Load(folder));

            File.WriteAllText(index, "{\"formatVersion\":2,\"items\":[]}");
            Reject(() => LibraryIndex.Load(folder));

            var sha = new string('a', 64);
            File.WriteAllText(index, "{\"formatVersion\":1,\"items\":[{\"id\":\"1\",\"kind\":\"scene\",\"equipmentKind\":\"bed\",\"file\":\"..\\\\x.glb\",\"sha256\":\"" + sha + "\",\"title\":{\"en\":\"Bed\"},\"mount\":0}]}");
            Reject(() => LibraryIndex.Load(folder));

            Reject(() => LibraryIndex.FileOf(folder, "short"));
            Reject(() => LibraryIndex.FileOf(folder, new string('z', 64)));
        });

        Test("IndexNeverOverwritesGlb", () =>
        {
            var folder = NewFolder("no-overwrite");
            var glb = Path.Combine(temporary, "library-overwrite.glb");
            WriteGlb(glb, "{\"asset\":{\"version\":\"2.0\"},\"buffers\":[{\"byteLength\":4}]}");
            var sha = GlbFiles.Sha256(glb);
            var target = LibraryIndex.FileOf(folder, sha);
            var other = new byte[] { 1, 2, 3, 4, 5 };
            File.WriteAllBytes(target, other);

            Reject(() => LibraryIndex.Add(folder, glb, new LibraryItem
            {
                equipmentKind = "bed",
                title = new LocalText { en = "Bed" },
                mount = DeviceMount.Floor,
            }));
            Check(File.ReadAllBytes(target).SequenceEqual(other));
            Check(!File.Exists(Path.Combine(folder, "library.json")));
        });
    }
}
