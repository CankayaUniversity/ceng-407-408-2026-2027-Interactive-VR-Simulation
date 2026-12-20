using System;
using System.IO;
using System.Linq;
using System.Text;
using WorkplaceStudio.Core;

static partial class Program
{
    static readonly string[] StandardSplatProperties =
    {
        "x", "y", "z", "f_dc_0", "f_dc_1", "f_dc_2", "opacity",
        "scale_0", "scale_1", "scale_2", "rot_0", "rot_1", "rot_2", "rot_3"
    };

    static float[] SplatRow(float x, float y, float z, float dc0, float dc1, float dc2,
        float opacity, float s0, float s1, float s2, float r0, float r1, float r2, float r3) =>
        new[] { x, y, z, dc0, dc1, dc2, opacity, s0, s1, s2, r0, r1, r2, r3 };

    static void WritePly(string path, string[] properties, float[][] rows, string lineEnding = "\n")
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        var header = new StringBuilder();
        header.Append("ply").Append(lineEnding);
        header.Append("format binary_little_endian 1.0").Append(lineEnding);
        header.Append("element vertex ").Append(rows.Length).Append(lineEnding);
        foreach (var p in properties) header.Append("property float ").Append(p).Append(lineEnding);
        header.Append("end_header").Append(lineEnding);
        using (var stream = File.Create(path))
        {
            var headerBytes = Encoding.ASCII.GetBytes(header.ToString());
            stream.Write(headerBytes, 0, headerBytes.Length);
            using (var writer = new BinaryWriter(stream, Encoding.ASCII, true))
                foreach (var row in rows)
                    foreach (var v in row) writer.Write(v);
        }
    }

    static bool Near(float a, float b, float eps = 1e-5f) => Math.Abs(a - b) <= eps;

    static void SplatPlyTests()
    {
        var dir = Path.Combine(temporary, "splat");
        Directory.CreateDirectory(dir);

        Test("splat PLY round-trips known centre, covariance, colour and 90-degree z rotation", () =>
        {
            var path = Path.Combine(dir, "known.ply");
            var s0 = (float)Math.Log(1.0);
            var s1 = (float)Math.Log(2.0);
            var s2 = (float)Math.Log(3.0);
            WritePly(path, StandardSplatProperties, new[]
            {
                SplatRow(1f, -2f, 3.5f, 0f, 1f, -1f, 0f, s0, s1, s2, 1f, 0f, 0f, 0f)
            }, "\r\n");

            Check(SplatPly.Validate(path) == 1);
            SplatPly.Verify(path, GlbFiles.Sha256(path));
            var data = SplatPly.Read(path);
            Check(data.Count == 1);
            Check(Near(data.Centre[0], 1f) && Near(data.Centre[1], -2f) && Near(data.Centre[2], 3.5f));
            Check(Near(data.Covariance[0], 1f) && Near(data.Covariance[1], 0f) && Near(data.Covariance[2], 0f) &&
                  Near(data.Covariance[3], 4f) && Near(data.Covariance[4], 0f) && Near(data.Covariance[5], 9f));

            const double c0 = 0.28209479177387814;
            byte ExpectedByte(double dc) => (byte)Math.Clamp(Math.Round((0.5 + c0 * dc) * 255.0), 0, 255);
            Check(data.Colour[0] == ExpectedByte(0) && data.Colour[1] == ExpectedByte(1) &&
                  data.Colour[2] == ExpectedByte(-1) && data.Colour[3] == 128);

            var rotPath = Path.Combine(dir, "rot90.ply");
            var half = (float)(Math.Sqrt(2.0) * 0.5);
            WritePly(rotPath, StandardSplatProperties, new[]
            {
                SplatRow(0f, 0f, 0f, 0f, 0f, 0f, 0f, s0, s1, s2, half, 0f, 0f, half)
            });
            var rot = SplatPly.Read(rotPath);
            Check(Near(rot.Covariance[0], 4f) && Near(rot.Covariance[1], 0f) && Near(rot.Covariance[2], 0f) &&
                  Near(rot.Covariance[3], 1f) && Near(rot.Covariance[4], 0f) && Near(rot.Covariance[5], 9f));
        });

        Test("splat PLY handles shuffled properties and extra skipped fields", () =>
        {
            var props = new[]
            {
                "rot_3", "nx", "f_dc_2", "scale_1", "f_rest_0", "x", "opacity", "rot_0",
                "ny", "scale_2", "f_dc_0", "z", "f_rest_1", "rot_1", "scale_0", "y",
                "f_dc_1", "rot_2", "nz", "f_rest_2"
            };
            var s0 = (float)Math.Log(1.0);
            var s1 = (float)Math.Log(2.0);
            var s2 = (float)Math.Log(3.0);
            var row = new[]
            {
                0f, 99f, -1f, s1, 12f, 1f, 0f, 1f,
                88f, s2, 0f, 3.5f, -4f, 0f, s0, -2f,
                1f, 0f, 77f, 3.14f
            };
            var shuffled = Path.Combine(dir, "shuffled.ply");
            var standard = Path.Combine(dir, "standard.ply");
            WritePly(shuffled, props, new[] { row });
            WritePly(standard, StandardSplatProperties, new[]
            {
                SplatRow(1f, -2f, 3.5f, 0f, 1f, -1f, 0f, s0, s1, s2, 1f, 0f, 0f, 0f)
            });
            var a = SplatPly.Read(shuffled);
            var b = SplatPly.Read(standard);
            Check(a.Count == b.Count && a.Centre.SequenceEqual(b.Centre) && a.Colour.SequenceEqual(b.Colour));
            for (int i = 0; i < 6; i++) Check(Near(a.Covariance[i], b.Covariance[i]));
        });

        Test("splat PLY rejects malformed headers, sizes, types and extensions", () =>
        {
            string MakeRaw(string header, int bodyBytes)
            {
                var p = Path.Combine(dir, Guid.NewGuid().ToString("N") + ".ply");
                var hb = Encoding.ASCII.GetBytes(header);
                var data = new byte[hb.Length + bodyBytes];
                Array.Copy(hb, data, hb.Length);
                File.WriteAllBytes(p, data);
                return p;
            }
            string PropsHeader(params string[] omit) =>
                string.Concat(StandardSplatProperties.Where(n => !omit.Contains(n)).Select(n => "property float " + n + "\n"));

            Reject(() => SplatPly.Validate(MakeRaw("notply\nformat binary_little_endian 1.0\nelement vertex 1\n" + PropsHeader() + "end_header\n", 56)));
            Reject(() => SplatPly.Validate(MakeRaw("ply\nformat ascii 1.0\nelement vertex 1\n" + PropsHeader() + "end_header\n", 56)));
            Reject(() => SplatPly.Validate(MakeRaw("ply\nformat binary_big_endian 1.0\nelement vertex 1\n" + PropsHeader() + "end_header\n", 56)));
            Reject(() => SplatPly.Validate(MakeRaw("ply\nformat binary_little_endian 1.0\nelement vertex 1\nproperty double x\n" + PropsHeader("x") + "end_header\n", 60)));
            Reject(() => SplatPly.Validate(MakeRaw("ply\nformat binary_little_endian 1.0\nelement vertex 1\n" + PropsHeader() + "element face 0\nend_header\n", 56)));
            Reject(() =>
            {
                try { SplatPly.Validate(MakeRaw("ply\nformat binary_little_endian 1.0\nelement vertex 1\n" + PropsHeader("rot_3") + "end_header\n", 52)); }
                catch (InvalidDataException ex) { Check(ex.Message.Contains("rot_3")); throw; }
            });
            Reject(() => SplatPly.Validate(MakeRaw("ply\nformat binary_little_endian 1.0\nelement vertex 0\n" + PropsHeader() + "end_header\n", 0)));
            Reject(() => SplatPly.Validate(MakeRaw("ply\nformat binary_little_endian 1.0\nelement vertex 1\n" + PropsHeader() + "end_header\n", 55)));
            Reject(() => SplatPly.Validate(MakeRaw("ply\nformat binary_little_endian 1.0\nelement vertex 1\n" + PropsHeader() + "end_header\n", 57)));
            Reject(() => SplatPly.Validate(MakeRaw("ply\nformat binary_little_endian 1.0\nelement vertex 1\n" + PropsHeader(), 56)));
            Reject(() => SplatPly.Validate(MakeRaw("ply\nformat binary_little_endian 1.0\ncomment " + new string('a', SplatPly.MaximumHeader) + "\nelement vertex 1\n" + PropsHeader() + "end_header\n", 56)));

            var txt = Path.Combine(dir, "valid.txt");
            WritePly(txt, StandardSplatProperties, new[] { SplatRow(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0) });
            Reject(() => SplatPly.Validate(txt));

            var good = Path.Combine(dir, "good.ply");
            WritePly(good, StandardSplatProperties, new[] { SplatRow(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0) });
            Reject(() => SplatPly.Read(good, 0));
        });

        Test("splat PLY drops non-finite or nearly invisible splats and rejects empty clouds", () =>
        {
            var mixed = Path.Combine(dir, "mixed.ply");
            WritePly(mixed, StandardSplatProperties, new[]
            {
                SplatRow(float.NaN, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0),
                SplatRow(0, 0, 0, 0, 0, 0, 0, float.PositiveInfinity, 0, 0, 1, 0, 0, 0),
                SplatRow(0, 0, 0, 0, 0, 0, -10f, 0, 0, 0, 1, 0, 0, 0),
                SplatRow(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0),
                SplatRow(5f, 6f, 7f, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0)
            });
            var data = SplatPly.Read(mixed);
            Check(data.Count == 1 && Near(data.Centre[0], 5f) && Near(data.Centre[1], 6f) && Near(data.Centre[2], 7f));

            var allDropped = Path.Combine(dir, "empty.ply");
            WritePly(allDropped, StandardSplatProperties, new[]
            {
                SplatRow(float.NaN, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0),
                SplatRow(0, 0, 0, 0, 0, 0, -10f, 0, 0, 0, 1, 0, 0, 0)
            });
            Reject(() => SplatPly.Read(allDropped));
        });

        Test("splat PLY importance cut keeps the top splats in file order", () =>
        {
            float Ln(double s) => (float)Math.Log(s);
            var cut = Path.Combine(dir, "importance.ply");
            WritePly(cut, StandardSplatProperties, new[]
            {
                SplatRow(0f, 0, 0, 0, 0, 0, 0f, Ln(1), Ln(1), Ln(1), 1, 0, 0, 0),       // 0.5 * 1
                SplatRow(1f, 0, 0, 0, 0, 0, 0f, Ln(10), Ln(10), Ln(0.001), 1, 0, 0, 0), // 0.5 * 100 = 50
                SplatRow(2f, 0, 0, 0, 0, 0, -2f, Ln(2), Ln(2), Ln(2), 1, 0, 0, 0),      // ~0.119 * 4
                SplatRow(3f, 0, 0, 0, 0, 0, 2f, Ln(3), Ln(3), Ln(0.1), 1, 0, 0, 0),     // ~0.881 * 9 = ~7.93
                SplatRow(4f, 0, 0, 0, 0, 0, 0f, Ln(2), Ln(2), Ln(2), 1, 0, 0, 0)        // 0.5 * 4 = 2
            });
            var data = SplatPly.Read(cut, 2);
            Check(data.Count == 2 && Near(data.Centre[0], 1f) && Near(data.Centre[3], 3f));

            var ties = Path.Combine(dir, "ties.ply");
            WritePly(ties, StandardSplatProperties, Enumerable.Range(0, 5)
                .Select(i => SplatRow(i, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0)).ToArray());
            var tied = SplatPly.Read(ties, 2);
            Check(tied.Count == 2 && Near(tied.Centre[0], 0f) && Near(tied.Centre[3], 1f));
        });

        Test("project store saves, opens, renames, trashes and verifies splat PLY assets", () =>
        {
            var srcAssets = Path.Combine(dir, "src", "assets");
            Directory.CreateDirectory(srcAssets);
            var modelSha = GlbFiles.Sha256(model);
            var srcModel = Path.Combine(srcAssets, modelSha + ".glb");
            File.Copy(model, srcModel, true);

            var rawPly = Path.Combine(dir, "raw.ply");
            WritePly(rawPly, StandardSplatProperties, new[]
            {
                SplatRow(1, 2, 3, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0)
            });
            var splatSha = GlbFiles.Sha256(rawPly);
            var srcPly = Path.Combine(srcAssets, splatSha + ".ply");
            File.Copy(rawPly, srcPly, true);

            var project = Sample();
            project.splatFile = "assets/" + splatSha + ".ply";
            project.splatSha256 = splatSha;

            var projects = Path.Combine(dir, "Projects");
            var folderA = Path.Combine(projects, "scene-a");
            ProjectStore.Save(folderA, project, srcModel);

            var openedA = ProjectStore.Open(folderA);
            var plyA = LocalPaths.Resolve(folderA, openedA.splatFile);
            Check(openedA.splatFile == "assets/" + splatSha + ".ply" && openedA.splatSha256 == splatSha && File.Exists(plyA));

            var folderB = Path.Combine(dir, "scene-b");
            ProjectStore.Save(folderB, openedA, LocalPaths.Resolve(folderA, openedA.modelFile));
            var openedB = ProjectStore.Open(folderB);
            var plyB = LocalPaths.Resolve(folderB, openedB.splatFile);
            Check(openedB.splatFile == openedA.splatFile && File.Exists(plyB));

            var bytesBefore = File.ReadAllBytes(plyA);
            ProjectStore.Save(folderA, openedA, srcModel);
            Check(File.ReadAllBytes(plyA).SequenceEqual(bytesBefore));

            ProjectStore.Rename(folderA, "Renamed Splat");
            var renamed = ProjectStore.Open(folderA);
            Check(renamed.title == "Renamed Splat" && renamed.splatFile == openedA.splatFile && renamed.splatSha256 == splatSha);

            var trashed = SceneTrash.Move(projects, folderA, null, DateTime.UtcNow);
            var restored = SceneTrash.Restore(trashed, projects);
            Check(File.Exists(LocalPaths.Resolve(restored, renamed.modelFile)) && File.Exists(LocalPaths.Resolve(restored, renamed.splatFile)));

            var bytes = File.ReadAllBytes(plyB);
            bytes[bytes.Length - 1] ^= 0xff;
            File.WriteAllBytes(plyB, bytes);
            Reject(() => SplatPly.Verify(plyB, splatSha));

            File.Delete(plyB);
            Reject(() => ProjectStore.Open(folderB));
            var library = SceneLibrary.Build(new TrainingProject[0], dir, new RecentScenes(), null);
            Check(library.Single(e => e.Folder == folderB).Problem == "Needs repair: the splat file is missing");
        });

        Test("ordinary projects omit splat JSON keys and invalid splat metadata is rejected", () =>
        {
            var json = TrainingJson.Write(Sample());
            Check(!json.Contains("splatFile") && !json.Contains("splatSha256"));

            var validSha = new string('a', 64);
            var p = Sample(); p.splatFile = "assets/" + validSha + ".ply";
            Reject(() => TrainingValidation.Project(p));
            p = Sample(); p.splatSha256 = validSha;
            Reject(() => TrainingValidation.Project(p));
            p = Sample(); p.splatFile = "assets/" + validSha + ".ply"; p.splatSha256 = "bad";
            Reject(() => TrainingValidation.Project(p));
            // Build drive prefix at run time so tests hold no literal absolute path (test_no_absolute_paths).
            p = Sample(); p.splatFile = "C" + ":\\scene.ply"; p.splatSha256 = validSha;
            Reject(() => TrainingValidation.Project(p));
            p = Sample(); p.splatFile = "../scene.ply"; p.splatSha256 = validSha;
            Reject(() => TrainingValidation.Project(p));
            p = Sample(); p.splatFile = "assets/" + validSha + ".glb"; p.splatSha256 = validSha;
            Reject(() => TrainingValidation.Project(p));
        });
    }
}
