#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Tests
{
    // New: the bake that leaves needles and fixed parts apart. NoNeedles: fixed parts only. Old: neither (Pist 27 v1).
    public enum TestCockpitBake { New, NoNeedles, Old }

    // A cockpit built from primitives, written as a GLB and saved as a project: the same node names and rough layout as
    // the real model (glTF coordinates: y up, -z forward, the pilot behind the panel at +z).
    public static class TestCockpitModel
    {
        sealed class Piece
        {
            public string Name, Parent;
            public float[] At, Size, Offset;
            // Degrees clockwise as the pilot sees them (a needle's first angle).
            public float Roll;
            public int Material;
            public readonly List<Piece> Children = new List<Piece>();
        }

        // Writes the project into `projectsFolder` and returns its folder name ("test-cockpit-new", ...).
        public static string WriteProject(string projectsFolder, TestCockpitBake bake)
        {
            var folder = "test-cockpit-" + bake.ToString().ToLowerInvariant();
            var model = Path.Combine(Path.GetTempPath(), folder + "-" + Guid.NewGuid().ToString("N") + ".glb");
            try
            {
                File.WriteAllBytes(model, Glb(Pieces(bake)));
                var project = new TrainingProject
                {
                    id = folder, title = "Test cockpit (" + bake + ")", environmentId = folder,
                    modelFile = "model.glb", modelSha256 = GlbFiles.Sha256(model), navigationMode = "walking",
                    overview = new Pose { position = new[] { 0f, 1.3f, 1.1f }, target = new[] { 0f, 0.8f, -0.6f }, fovDegrees = 70 },
                };
                project.editor = new EditorDocument
                {
                    environmentId = folder, modelUrl = "model.glb",
                    zones =
                    {
                        new Area { id = "cockpit-panel", title = "Panel", environmentId = folder, order = 0,
                            camera = new Pose { position = new[] { 0f, 1.2f, 0.3f }, target = new[] { 0f, 0.75f, -0.56f }, fovDegrees = 60 } },
                        new Area { id = "cockpit-pedestal", title = "Pedestal", environmentId = folder, order = 1,
                            camera = new Pose { position = new[] { 0f, 1.0f, 0.5f }, target = new[] { 0f, 0.1f, -0.03f }, fovDegrees = 60 } },
                    },
                    hotspots =
                    {
                        new Hotspot { id = "cockpit-panel-point", title = "Panel", zoneId = "cockpit-panel", position = new[] { 0f, 0.75f, -0.56f } },
                        new Hotspot { id = "cockpit-pedestal-point", title = "Pedestal", zoneId = "cockpit-pedestal", position = new[] { 0f, 0.1f, -0.03f } },
                    },
                };
                ProjectStore.Save(Path.Combine(projectsFolder, folder), project, model);
            }
            finally { if (File.Exists(model)) File.Delete(model); }
            return folder;
        }

        static Piece P(string name, float x, float y, float z, float w, float h, float d, string parent = null, float[] offset = null, int material = 0) =>
            new Piece { Name = name, At = new[] { x, y, z }, Size = new[] { w, h, d }, Parent = parent, Offset = offset ?? new float[3], Material = material };

        static List<Piece> Pieces(TestCockpitBake bake)
        {
            var all = new List<Piece>
            {
                P("Airframe", 0, 0.35f, -0.6f, 1.3f, 2.3f, 4.2f),
                P("Airfield", 0, -0.85f, -897, 2400, 0.1f, 3000),
                P("HorizonHaze_far.001", 0, 0.2f, -2390, 4000, 200, 1),
                P("Hangar", 40, 4, -60, 20, 8, 20),
                P("RunwayMark", 0, -0.79f, -0.6f, 18, 0.01f, 2),
                P("Panel", 0, 0.75f, -0.58f, 1.1f, 0.35f, 0.04f),
                P("Seat_Left", -0.27f, 0.3f, 0.05f, 0.5f, 0.12f, 0.5f),
            };
            var gauges = new[] { "Airspeed", "Altimeter", "VerticalSpeed", "Tachometer", "Heading", "Attitude", "TurnCoordinator" };
            var gaugeX = new[] { -0.31f, -0.13f, 0.05f, 0.23f, -0.31f, -0.13f, 0.05f };
            for (int i = 0; i < gauges.Length; i++)
                all.Add(P(gauges[i], gaugeX[i], gauges[i] == "Tachometer" ? 0.80f : 0.92f, -0.552f, 0.08f, 0.08f, 0.01f));
            // The brake, the throttle quadrant and the yokes stand off the panel: their boxes sit +z of their origin.
            all.Add(P("ParkingBrake", -0.255f, 0.574f, -0.556f, 0.06f, 0.02f, 0.06f, offset: new[] { 0, 0, 0.03f }));
            all.Add(P("MasterSwitch", -0.40f, 0.70f, -0.552f, 0.03f, 0.03f, 0.015f));
            // The lever pivots at its end (+z of the origin), so its tip is one end and not a tie between two.
            all.Add(P("FuelSelector", 0, 0.087f, -0.03f, 0.03f, 0.02f, 0.10f, offset: new[] { 0, 0, 0.03f }));
            foreach (var (name, x) in new[] { ("CarbHeat", -0.07f), ("Throttle", -0.01f), ("Mixture", 0.05f) })
                all.Add(P(name, x, 0.62f, -0.552f, 0.03f, 0.03f, 0.06f, offset: new[] { 0, 0, 0.03f }));
            all.Add(P("IgnitionKey", -0.45f, 0.62f, -0.552f, 0.02f, 0.03f, 0.03f));
            all.Add(P("FlapSwitch", 0.25f, 0.50f, -0.552f, 0.01f, 0.01f, 0.03f));
            all.Add(P("TrimWheel", -0.035f, 0.30f, -0.305f, 0.016f, 0.14f, 0.14f));
            all.Add(P("Yoke_Left", -0.238f, 0.774f, -0.552f, 0.28f, 0.1f, 0.2f, offset: new[] { 0, 0, 0.1f }));
            all.Add(P("Yoke_Right", 0.238f, 0.774f, -0.552f, 0.28f, 0.1f, 0.2f, offset: new[] { 0, 0, 0.1f }));
            all.Add(P("Avionics_COM1_face.001", 0.12f, 0.70f, -0.555f, 0.15f, 0.04f, 0.005f, material: 1));
            // Dial faces with the model's own 256 x 256 picture: Studio replaces the speed face (a Blender suffix on its
            // name included) and leaves the face of a gauge it does not draw alone.
            all.Add(P("Airspeed_face.001", -0.40f, 0.88f, -0.5465f, 0.07f, 0.07f, 0.002f, material: 2));
            all.Add(P("Hobbs_face", 0.40f, 0.88f, -0.5465f, 0.07f, 0.07f, 0.002f, material: 3));
            if (bake == TestCockpitBake.Old) return all;

            // Fixed parts: roots of their own, never part of the control that moves.
            all.Add(P("MasterSwitch_plate", -0.40f, 0.70f, -0.5605f, 0.05f, 0.05f, 0.004f));
            all.Add(P("FuelSelector_plate", 0, 0.075f, -0.03f, 0.11f, 0.004f, 0.11f));
            foreach (var (name, x) in new[] { ("CarbHeat", -0.07f), ("Throttle", -0.01f), ("Mixture", 0.05f) })
                all.Add(P(name + "_bushing", x, 0.62f, -0.5545f, 0.04f, 0.04f, 0.008f));
            all.Add(P("FlapSwitch_slot", 0.25f, 0.50f, -0.552f, 0.016f, 0.056f, 0.004f));
            all.Add(P("FlapSwitch_scale", 0.275f, 0.50f, -0.5555f, 0.02f, 0.056f, 0.002f));
            all.Add(P("Yoke_Left_boot", -0.238f, 0.774f, -0.5565f, 0.12f, 0.12f, 0.01f));
            all.Add(P("Yoke_Right_boot", 0.238f, 0.774f, -0.5565f, 0.12f, 0.12f, 0.01f));
            if (bake == TestCockpitBake.NoNeedles) return all;

            // Needles stand on their gauge and point to +y of their origin; cards and the symbol turn about theirs.
            foreach (var (needle, gauge) in new[]
                { ("Airspeed_needle0", "Airspeed"), ("Altimeter_needle0", "Altimeter"), ("Altimeter_needle1", "Altimeter"),
                  ("VerticalSpeed_needle0", "VerticalSpeed"), ("Tachometer_needle0", "Tachometer") })
            {
                var piece = P(needle, 0, 0, 0.008f, 0.002f, 0.07f, 0.002f, gauge, new[] { 0, 0.035f, 0 });
                piece.Roll = 50;
                all.Add(piece);
            }
            foreach (var (card, gauge) in new[] { ("Heading_card", "Heading"), ("Attitude_card", "Attitude"), ("TurnCoordinator_symbol", "TurnCoordinator") })
                all.Add(P(card, 0, 0, 0.007f, 0.05f, 0.05f, 0.001f, gauge));
            return all;
        }

        // The six faces of a box (24 vertices) around `offset`; every face counter-clockwise seen from outside.
        static void Box(float[] size, float[] offset, out float[] positions, out float[] normals)
        {
            var faces = new[]
            {
                (n: new[] { 1f, 0, 0 }, u: new[] { 0f, 1, 0 }, v: new[] { 0f, 0, 1 }),
                (n: new[] { -1f, 0, 0 }, u: new[] { 0f, 0, 1 }, v: new[] { 0f, 1, 0 }),
                (n: new[] { 0f, 1, 0 }, u: new[] { 0f, 0, 1 }, v: new[] { 1f, 0, 0 }),
                (n: new[] { 0f, -1, 0 }, u: new[] { 1f, 0, 0 }, v: new[] { 0f, 0, 1 }),
                (n: new[] { 0f, 0, 1 }, u: new[] { 1f, 0, 0 }, v: new[] { 0f, 1, 0 }),
                (n: new[] { 0f, 0, -1 }, u: new[] { 0f, 1, 0 }, v: new[] { 1f, 0, 0 }),
            };
            positions = new float[72]; normals = new float[72];
            int at = 0;
            foreach (var face in faces)
                foreach (var (su, sv) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
                {
                    for (int axis = 0; axis < 3; axis++)
                    {
                        // The centre of the face plus the corner's share of both edge directions.
                        positions[at * 3 + axis] = offset[axis] + (face.n[axis] + su * face.u[axis] + sv * face.v[axis]) * size[axis] / 2;
                        normals[at * 3 + axis] = face.n[axis];
                    }
                    at++;
                }
        }

        static byte[] Glb(List<Piece> pieces)
        {
            var index = new Dictionary<string, int>();
            for (int i = 0; i < pieces.Count; i++) index[pieces[i].Name] = i;
            foreach (var piece in pieces.Where(p => p.Parent != null)) pieces[index[piece.Parent]].Children.Add(piece);

            var binary = new List<byte>();
            var views = new List<object>(); var accessors = new List<object>(); var meshes = new List<object>(); var nodes = new List<object>();
            void Pad() { while (binary.Count % 4 != 0) binary.Add(0); }
            int View(float[] values, int target)
            {
                Pad();
                views.Add(new Dictionary<string, object> { ["buffer"] = 0, ["byteOffset"] = binary.Count, ["byteLength"] = values.Length * 4, ["target"] = target });
                foreach (var value in values) binary.AddRange(BitConverter.GetBytes(value));
                return views.Count - 1;
            }
            foreach (var piece in pieces)
            {
                Box(piece.Size, piece.Offset, out var positions, out var normals);
                var indices = new ushort[36];
                for (int face = 0; face < 6; face++)
                    foreach (var (k, corner) in new[] { 0, 1, 2, 0, 2, 3 }.Select((c, k) => (k, c))) indices[face * 6 + k] = (ushort)(face * 4 + corner);
                int position = View(positions, 34962), normal = View(normals, 34962);
                Pad();
                views.Add(new Dictionary<string, object> { ["buffer"] = 0, ["byteOffset"] = binary.Count, ["byteLength"] = indices.Length * 2, ["target"] = 34963 });
                foreach (var value in indices) binary.AddRange(BitConverter.GetBytes(value));
                int element = views.Count - 1;
                var lo = new float[3]; var hi = new float[3];
                for (int axis = 0; axis < 3; axis++)
                {
                    lo[axis] = float.MaxValue; hi[axis] = float.MinValue;
                    for (int v = 0; v < 24; v++) { lo[axis] = Math.Min(lo[axis], positions[v * 3 + axis]); hi[axis] = Math.Max(hi[axis], positions[v * 3 + axis]); }
                }
                accessors.Add(new Dictionary<string, object> { ["bufferView"] = position, ["componentType"] = 5126, ["count"] = 24, ["type"] = "VEC3", ["min"] = lo, ["max"] = hi });
                accessors.Add(new Dictionary<string, object> { ["bufferView"] = normal, ["componentType"] = 5126, ["count"] = 24, ["type"] = "VEC3" });
                accessors.Add(new Dictionary<string, object> { ["bufferView"] = element, ["componentType"] = 5123, ["count"] = 36, ["type"] = "SCALAR" });
                int first = accessors.Count - 3;
                meshes.Add(new Dictionary<string, object>
                {
                    ["primitives"] = new object[]
                    {
                        new Dictionary<string, object>
                        {
                            ["attributes"] = new Dictionary<string, object> { ["POSITION"] = first, ["NORMAL"] = first + 1 },
                            ["indices"] = first + 2, ["material"] = piece.Material,
                        },
                    },
                });
                var node = new Dictionary<string, object> { ["name"] = piece.Name, ["mesh"] = meshes.Count - 1, ["translation"] = piece.At };
                if (piece.Roll != 0)
                {
                    // Clockwise as seen from +z is a negative turn about +z in glTF's right-handed space.
                    double half = -piece.Roll * Math.PI / 360;
                    node["rotation"] = new[] { 0f, 0f, (float)Math.Sin(half), (float)Math.Cos(half) };
                }
                if (piece.Children.Count > 0) node["children"] = piece.Children.Select(c => index[c.Name]).ToArray();
                nodes.Add(node);
            }
            Pad();
            var images = new List<object>();
            foreach (var colour in new[] { UnityEngine.Color.red, UnityEngine.Color.blue })
            {
                var picture = new UnityEngine.Texture2D(256, 256, UnityEngine.TextureFormat.RGBA32, false);
                picture.SetPixels32(Enumerable.Repeat((UnityEngine.Color32)colour, 256 * 256).ToArray());
                var png = UnityEngine.ImageConversion.EncodeToPNG(picture);
                UnityEngine.Object.DestroyImmediate(picture);
                Pad();
                views.Add(new Dictionary<string, object> { ["buffer"] = 0, ["byteOffset"] = binary.Count, ["byteLength"] = png.Length });
                binary.AddRange(png);
                images.Add(new Dictionary<string, object> { ["bufferView"] = views.Count - 1, ["mimeType"] = "image/png" });
            }
            Pad();

            var document = new Dictionary<string, object>
            {
                ["asset"] = new Dictionary<string, object> { ["version"] = "2.0", ["generator"] = "WorkplaceStudio test cockpit" },
                ["scene"] = 0,
                ["scenes"] = new object[] { new Dictionary<string, object> { ["nodes"] = pieces.Where(p => p.Parent == null).Select(p => index[p.Name]).ToArray() } },
                ["nodes"] = nodes, ["meshes"] = meshes, ["accessors"] = accessors, ["bufferViews"] = views,
                ["buffers"] = new object[] { new Dictionary<string, object> { ["byteLength"] = binary.Count } },
                ["images"] = images,
                ["textures"] = new object[] { new Dictionary<string, object> { ["source"] = 0 }, new Dictionary<string, object> { ["source"] = 1 } },
                ["materials"] = new object[]
                {
                    new Dictionary<string, object> { ["name"] = "Grey", ["pbrMetallicRoughness"] = new Dictionary<string, object> { ["baseColorFactor"] = new[] { 0.5f, 0.5f, 0.5f, 1f } } },
                    new Dictionary<string, object> { ["name"] = "EmitRadioCOM1", ["emissiveFactor"] = new[] { 0.2f, 0.9f, 0.6f },
                        ["pbrMetallicRoughness"] = new Dictionary<string, object> { ["baseColorFactor"] = new[] { 0.1f, 0.1f, 0.1f, 1f } } },
                    new Dictionary<string, object> { ["name"] = "OldSpeedFace",
                        ["pbrMetallicRoughness"] = new Dictionary<string, object> { ["baseColorTexture"] = new Dictionary<string, object> { ["index"] = 0 } } },
                    new Dictionary<string, object> { ["name"] = "HobbsFace",
                        ["pbrMetallicRoughness"] = new Dictionary<string, object> { ["baseColorTexture"] = new Dictionary<string, object> { ["index"] = 1 } } },
                },
            };
            var json = new List<byte>(System.Text.Encoding.UTF8.GetBytes(TrainingJson.Write(document)));
            while (json.Count % 4 != 0) json.Add((byte)' ');
            var file = new List<byte>();
            file.AddRange(BitConverter.GetBytes(0x46546C67u)); file.AddRange(BitConverter.GetBytes(2u));
            file.AddRange(BitConverter.GetBytes((uint)(12 + 8 + json.Count + 8 + binary.Count)));
            file.AddRange(BitConverter.GetBytes((uint)json.Count)); file.AddRange(BitConverter.GetBytes(0x4E4F534Au)); file.AddRange(json);
            file.AddRange(BitConverter.GetBytes((uint)binary.Count)); file.AddRange(BitConverter.GetBytes(0x004E4942u)); file.AddRange(binary);
            return file.ToArray();
        }
    }
}
#endif
