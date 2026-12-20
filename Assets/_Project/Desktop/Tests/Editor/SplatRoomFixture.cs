#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Tests
{
    // Builds a synthetic room (a box-mesh collider GLB and a 3DGS PLY of flat splats) and saves it as a splat project.
    public static class SplatRoomFixture
    {
        const double ShC0 = 0.28209479177387814;

        public static string WriteProject(string projectsFolder, int splats = 200000)
        {
            if (splats < 1) throw new ArgumentOutOfRangeException(nameof(splats));
            var projectFolder = Path.Combine(projectsFolder, "test-splat-room");
            var temp = Path.Combine(Path.GetTempPath(), "splat-room-src-" + Guid.NewGuid().ToString("N"));
            var assets = Path.Combine(temp, "assets");
            Directory.CreateDirectory(assets);
            try
            {
                var rawGlb = Path.Combine(temp, "raw.glb");
                var rawPly = Path.Combine(temp, "raw.ply");
                File.WriteAllBytes(rawGlb, RoomGlb());
                WritePly(rawPly, splats);
                var modelSha = GlbFiles.Sha256(rawGlb);
                var splatSha = GlbFiles.Sha256(rawPly);
                var modelPath = Path.Combine(assets, modelSha + ".glb");
                var plyPath = Path.Combine(assets, splatSha + ".ply");
                File.Copy(rawGlb, modelPath);
                File.Copy(rawPly, plyPath);

                var pose = new Pose { position = new[] { 0f, 1.6f, 2.2f }, target = new[] { 0f, 1.2f, -2f }, fovDegrees = 60 };
                var project = new TrainingProject
                {
                    id = "Splat test room", title = "Splat test room", environmentId = "test-splat-room",
                    modelFile = "model.glb", modelSha256 = modelSha,
                    splatFile = "splat.ply", splatSha256 = splatSha,
                    navigationMode = "spectator", overview = pose,
                    editor = new EditorDocument
                    {
                        environmentId = "test-splat-room", modelUrl = "model.glb",
                        zones =
                        {
                            new Area
                            {
                                id = "room", title = "Room", environmentId = "test-splat-room",
                                order = 0, calibration = "reviewed",
                                camera = new Pose { position = new[] { 0f, 1.6f, 2.2f }, target = new[] { 0f, 1.2f, -2f }, fovDegrees = 60 }
                            }
                        },
                        hotspots =
                        {
                            new Hotspot { id = "cube", title = "Cube", zoneId = "room", position = new[] { 1.2f, 1f, -1f } }
                        }
                    }
                };
                ProjectStore.Save(projectFolder, project, modelPath);
            }
            finally { if (Directory.Exists(temp)) Directory.Delete(temp, true); }
            return projectFolder;
        }

        static byte[] RoomGlb()
        {
            // Floor slab (top at y=0) and four 0.2 m walls enclosing x -3..3, z -2.5..2.5, height 3.
            var boxes = new[]
            {
                (c: new[] { 0f, -0.1f, 0f }, s: new[] { 6.4f, 0.2f, 5.4f }),
                (c: new[] { -3.1f, 1.5f, 0f }, s: new[] { 0.2f, 3f, 5.4f }),
                (c: new[] { 3.1f, 1.5f, 0f }, s: new[] { 0.2f, 3f, 5.4f }),
                (c: new[] { 0f, 1.5f, -2.6f }, s: new[] { 6f, 3f, 0.2f }),
                (c: new[] { 0f, 1.5f, 2.6f }, s: new[] { 6f, 3f, 0.2f })
            };
            var faces = new[]
            {
                (n: new[] { 1f, 0, 0 }, u: new[] { 0f, 1, 0 }, v: new[] { 0f, 0, 1 }),
                (n: new[] { -1f, 0, 0 }, u: new[] { 0f, 0, 1 }, v: new[] { 0f, 1, 0 }),
                (n: new[] { 0f, 1, 0 }, u: new[] { 0f, 0, 1 }, v: new[] { 1f, 0, 0 }),
                (n: new[] { 0f, -1, 0 }, u: new[] { 1f, 0, 0 }, v: new[] { 0f, 0, 1 }),
                (n: new[] { 0f, 0, 1 }, u: new[] { 1f, 0, 0 }, v: new[] { 0f, 1, 0 }),
                (n: new[] { 0f, 0, -1 }, u: new[] { 0f, 1, 0 }, v: new[] { 1f, 0, 0 })
            };
            int vertexCount = boxes.Length * 24;
            int indexCount = boxes.Length * 36;
            var positions = new float[vertexCount * 3];
            var normals = new float[vertexCount * 3];
            var indices = new ushort[indexCount];
            var lo = new[] { float.MaxValue, float.MaxValue, float.MaxValue };
            var hi = new[] { float.MinValue, float.MinValue, float.MinValue };
            int vAt = 0, iAt = 0;
            foreach (var box in boxes)
            {
                int boxBase = vAt;
                for (int f = 0; f < 6; f++)
                {
                    var face = faces[f];
                    foreach (var (su, sv) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
                    {
                        for (int axis = 0; axis < 3; axis++)
                        {
                            float p = box.c[axis] + (face.n[axis] + su * face.u[axis] + sv * face.v[axis]) * box.s[axis] * 0.5f;
                            positions[vAt * 3 + axis] = p;
                            normals[vAt * 3 + axis] = face.n[axis];
                            if (p < lo[axis]) lo[axis] = p;
                            if (p > hi[axis]) hi[axis] = p;
                        }
                        vAt++;
                    }
                    int faceBase = boxBase + f * 4;
                    foreach (var corner in new[] { 0, 1, 2, 0, 2, 3 }) indices[iAt++] = (ushort)(faceBase + corner);
                }
            }

            var binary = new List<byte>();
            var views = new List<object>();
            void Pad() { while (binary.Count % 4 != 0) binary.Add(0); }
            int FloatView(float[] values)
            {
                Pad();
                views.Add(new Dictionary<string, object> { ["buffer"] = 0, ["byteOffset"] = binary.Count, ["byteLength"] = values.Length * 4, ["target"] = 34962 });
                foreach (var value in values) binary.AddRange(BitConverter.GetBytes(value));
                return views.Count - 1;
            }
            int posView = FloatView(positions), nrmView = FloatView(normals);
            Pad();
            views.Add(new Dictionary<string, object> { ["buffer"] = 0, ["byteOffset"] = binary.Count, ["byteLength"] = indices.Length * 2, ["target"] = 34963 });
            foreach (var value in indices) binary.AddRange(BitConverter.GetBytes(value));
            int idxView = views.Count - 1;
            Pad();

            var document = new Dictionary<string, object>
            {
                ["asset"] = new Dictionary<string, object> { ["version"] = "2.0", ["generator"] = "WorkplaceStudio test splat room" },
                ["scene"] = 0,
                ["scenes"] = new object[] { new Dictionary<string, object> { ["nodes"] = new[] { 0 } } },
                ["nodes"] = new object[] { new Dictionary<string, object> { ["name"] = "Room", ["mesh"] = 0 } },
                ["meshes"] = new object[]
                {
                    new Dictionary<string, object>
                    {
                        ["primitives"] = new object[]
                        {
                            new Dictionary<string, object>
                            {
                                ["attributes"] = new Dictionary<string, object> { ["POSITION"] = 0, ["NORMAL"] = 1 },
                                ["indices"] = 2, ["material"] = 0
                            }
                        }
                    }
                },
                ["accessors"] = new object[]
                {
                    new Dictionary<string, object> { ["bufferView"] = posView, ["componentType"] = 5126, ["count"] = vertexCount, ["type"] = "VEC3", ["min"] = lo, ["max"] = hi },
                    new Dictionary<string, object> { ["bufferView"] = nrmView, ["componentType"] = 5126, ["count"] = vertexCount, ["type"] = "VEC3" },
                    new Dictionary<string, object> { ["bufferView"] = idxView, ["componentType"] = 5123, ["count"] = indexCount, ["type"] = "SCALAR" }
                },
                ["bufferViews"] = views,
                ["buffers"] = new object[] { new Dictionary<string, object> { ["byteLength"] = binary.Count } },
                ["materials"] = new object[]
                {
                    new Dictionary<string, object> { ["name"] = "Grey", ["pbrMetallicRoughness"] = new Dictionary<string, object> { ["baseColorFactor"] = new[] { 0.5f, 0.5f, 0.5f, 1f } } }
                }
            };
            var json = new List<byte>(Encoding.UTF8.GetBytes(TrainingJson.Write(document)));
            while (json.Count % 4 != 0) json.Add((byte)' ');
            var file = new List<byte>(12 + 8 + json.Count + 8 + binary.Count);
            file.AddRange(BitConverter.GetBytes(0x46546C67u)); file.AddRange(BitConverter.GetBytes(2u));
            file.AddRange(BitConverter.GetBytes((uint)(12 + 8 + json.Count + 8 + binary.Count)));
            file.AddRange(BitConverter.GetBytes((uint)json.Count)); file.AddRange(BitConverter.GetBytes(0x4E4F534Au)); file.AddRange(json);
            file.AddRange(BitConverter.GetBytes((uint)binary.Count)); file.AddRange(BitConverter.GetBytes(0x004E4942u)); file.AddRange(binary);
            return file.ToArray();
        }

        static void WritePly(string path, int splats)
        {
            var header = string.Join("\n", new[]
            {
                "ply",
                "format binary_little_endian 1.0",
                "element vertex " + splats,
                "property float x", "property float y", "property float z",
                "property float nx", "property float ny", "property float nz",
                "property float f_dc_0", "property float f_dc_1", "property float f_dc_2",
                "property float opacity",
                "property float scale_0", "property float scale_1", "property float scale_2",
                "property float rot_0", "property float rot_1", "property float rot_2", "property float rot_3",
                "end_header\n"
            });
            float sFlat = (float)Math.Log(0.035), sThin = (float)Math.Log(0.002);
            var random = new Random(7);
            float Next(float min, float max) => min + (float)random.NextDouble() * (max - min);
            int floorCount = (int)(splats * 0.4);
            int wallCount = (int)(splats * 0.3);
            int cubeCount = splats - floorCount - wallCount;

            using (var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 65536))
            using (var writer = new BinaryWriter(stream, Encoding.ASCII))
            {
                writer.Write(Encoding.ASCII.GetBytes(header));

                void WriteSplat(float x, float y, float z, float nx, float ny, float nz, float r, float g, float b)
                {
                    NormalQuaternion(nx, ny, nz, out float qw, out float qx, out float qy, out float qz);
                    writer.Write(x); writer.Write(y); writer.Write(z);
                    writer.Write(nx); writer.Write(ny); writer.Write(nz);
                    writer.Write((float)((r - 0.5) / ShC0));
                    writer.Write((float)((g - 0.5) / ShC0));
                    writer.Write((float)((b - 0.5) / ShC0));
                    writer.Write(3f);
                    writer.Write(sFlat); writer.Write(sFlat); writer.Write(sThin);
                    writer.Write(qw); writer.Write(qx); writer.Write(qy); writer.Write(qz);
                }

                for (int i = 0; i < floorCount; i++)
                {
                    float x = Next(-3f, 3f), z = Next(-2.5f, 2.5f);
                    bool light = (((int)Math.Floor(x * 2f) + (int)Math.Floor(z * 2f)) & 1) == 0;
                    if (light) WriteSplat(x, 0f, z, 0f, 1f, 0f, 0.85f, 0.85f, 0.82f);
                    else WriteSplat(x, 0f, z, 0f, 1f, 0f, 0.25f, 0.27f, 0.30f);
                }

                for (int i = 0; i < wallCount; i++)
                {
                    switch (i % 4)
                    {
                        case 0: WriteSplat(-3f, Next(0f, 3f), Next(-2.5f, 2.5f), 1f, 0f, 0f, 0.78f, 0.35f, 0.30f); break;
                        case 1: WriteSplat(3f, Next(0f, 3f), Next(-2.5f, 2.5f), -1f, 0f, 0f, 0.32f, 0.68f, 0.42f); break;
                        case 2: WriteSplat(Next(-3f, 3f), Next(0f, 3f), -2.5f, 0f, 0f, 1f, 0.30f, 0.48f, 0.78f); break;
                        default: WriteSplat(Next(-3f, 3f), Next(0f, 3f), 2.5f, 0f, 0f, -1f, 0.82f, 0.68f, 0.28f); break;
                    }
                }

                for (int i = 0; i < cubeCount; i++)
                {
                    switch (i % 5)
                    {
                        case 0: WriteSplat(Next(0.7f, 1.7f), 1f, Next(-1.5f, -0.5f), 0f, 1f, 0f, 0.92f, 0.55f, 0.20f); break;
                        case 1: WriteSplat(1.7f, Next(0f, 1f), Next(-1.5f, -0.5f), 1f, 0f, 0f, 0.80f, 0.42f, 0.16f); break;
                        case 2: WriteSplat(0.7f, Next(0f, 1f), Next(-1.5f, -0.5f), -1f, 0f, 0f, 0.75f, 0.38f, 0.15f); break;
                        case 3: WriteSplat(Next(0.7f, 1.7f), Next(0f, 1f), -0.5f, 0f, 0f, 1f, 0.88f, 0.48f, 0.18f); break;
                        default: WriteSplat(Next(0.7f, 1.7f), Next(0f, 1f), -1.5f, 0f, 0f, -1f, 0.70f, 0.34f, 0.14f); break;
                    }
                }
            }
        }

        // Normalised quaternion (w,x,y,z) that rotates local +z onto an axis-aligned surface normal.
        static void NormalQuaternion(float nx, float ny, float nz, out float qw, out float qx, out float qy, out float qz)
        {
            float half = (float)(1.0 / Math.Sqrt(2.0));
            if (nz > 0.5f) { qw = 1f; qx = 0f; qy = 0f; qz = 0f; }
            else if (nz < -0.5f) { qw = 0f; qx = 1f; qy = 0f; qz = 0f; }
            else if (ny > 0.5f) { qw = half; qx = -half; qy = 0f; qz = 0f; }
            else if (ny < -0.5f) { qw = half; qx = half; qy = 0f; qz = 0f; }
            else if (nx > 0.5f) { qw = half; qx = 0f; qy = half; qz = 0f; }
            else { qw = half; qx = 0f; qy = -half; qz = 0f; }
        }
    }
}
#endif
