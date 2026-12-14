using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using UnityEngine;
using WorkplaceStudio.Core;
using Debug = UnityEngine.Debug;

namespace WorkplaceStudio.Desktop
{
    // Draws the dial faces of a recognized cockpit, sharp and numbered (spec 2026-12-14-cockpit-dials-design.md). The marks
    // come from CockpitDialFaces, whose angles are the needle formulas, and are painted on the CPU in one go: a face is a
    // square of Size pixels, y up, an angle is degrees clockwise from 12 o'clock and radius 1 is half the width.
    // Where the model has a node "<Gauge>_face" its picture is replaced (the face's own UVs are taken to match). A baked
    // model has none: its gauge is one mesh with the face an island of a shared atlas, and its cards have UVs of their
    // own, so there the picture goes on a disc laid a hair in front of the face (a "decal"), made in the pilot's own
    // frame: the top of the texture is up for the pilot and its right is the pilot's right, whatever the UVs. A gauge
    // Studio does not know keeps the model's own picture. Every renderer gets its own copy of its material; the
    // textures, the discs and the copies go with Release.
    internal sealed class CockpitDialPainter
    {
        const int Size = 1024;
        const string FontPath = "Fonts/BarlowSemiCondensed-Bold";
        // Glyphs are rasterized this big and shrunk to the dial, so even the small labels keep their shape.
        const int GlyphPoints = 96;
        static readonly string[] TextureProperties = { "baseColorTexture", "_BaseMap", "_MainTex" };

        // The kind named by a baked material "Dial_<tag>"; the tags that stand for more than one gauge are left out.
        static readonly Dictionary<string, DialKind> MaterialKinds = new Dictionary<string, DialKind>
        {
            ["asi"] = DialKind.Airspeed, ["alt"] = DialKind.Altimeter, ["vsi"] = DialKind.VerticalSpeed, ["att"] = DialKind.Attitude,
            ["tc"] = DialKind.TurnCoordinator, ["hdg"] = DialKind.Heading, ["vor"] = DialKind.Vor, ["adf"] = DialKind.Adf,
            ["tach"] = DialKind.Tachometer, ["clock"] = DialKind.Clock,
        };

        // A glyph of the font at GlyphPoints: its box around the pen position (y up from the baseline), its advance, and
        // the corners of its picture in the font's atlas (the picture may be turned, so all four are kept).
        struct GlyphInfo
        {
            public float MinX, MaxX, MinY, MaxY, Advance;
            public Vector2 BottomLeft, BottomRight, TopLeft, TopRight;
            // The atlas texels that belong to this glyph; the ones around it are another glyph's or empty.
            public int FirstX, LastX, FirstY, LastY;
        }

        // Where a picture goes: onto `Renderer`'s material slot, or (Renderer null) onto a disc in front of the face found
        // in `Mesh`, parented to `Parent`.
        sealed class Face
        {
            public string Gauge; public DialKind Kind; public Renderer Renderer; public int Slot;
            public Transform Parent; public MeshFilter Mesh;
            // The model's own turning card, hidden once the disc stands in for it.
            public Renderer Hidden;
        }

        // A disc that turns about its middle, the way the card it stands in for does: about the line toward the pilot.
        sealed class Turner { public Transform Disc; public DialKind Kind; public Vector3 Axis; }

        // A disc stands this far in front of the face it covers (metres).
        const float DecalLift = .0006f;
        const int DecalSegments = 48;

        readonly Dictionary<DialKind, Texture2D> textures = new Dictionary<DialKind, Texture2D>();
        readonly Dictionary<string, Texture2D> byGauge = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
        readonly List<Material> materials = new List<Material>();
        readonly List<UnityEngine.Object> made = new List<UnityEngine.Object>();
        readonly List<Renderer> hidden = new List<Renderer>();
        readonly List<Turner> turners = new List<Turner>();
        readonly Vector3 eye, up;
        // Glyphs of the font: where each lives in `atlas` and how it is set.
        readonly Dictionary<char, GlyphInfo> glyphs = new Dictionary<char, GlyphInfo>();
        byte[] atlas;
        int atlasWidth, atlasHeight;

        // The model's own materials of the renderers whose picture was replaced, put back by Release.
        readonly List<KeyValuePair<Renderer, Material[]>> originals = new List<KeyValuePair<Renderer, Material[]>>();

        // How long the drawing took.
        internal double Milliseconds { get; private set; }
        // Recognized gauges that got a picture, and recognized gauges in all.
        internal int Drawn => byGauge.Count;
        internal int Total { get; private set; }
        // The drawing failed and was undone: every gauge keeps the model's own picture.
        internal bool Failed { get; private set; }

        // `eye` and `up` are the pilot's: the discs of a baked model are laid out in his view. `fault` is a test hook,
        // called once a first picture is on. Whatever goes wrong, the cockpit is left with the model's own faces and
        // nothing of ours.
        internal CockpitDialPainter(IReadOnlyDictionary<string, Transform> nodes, Vector3 eye, Vector3 up, Action fault = null)
        {
            this.eye = eye; this.up = up;
            var watch = Stopwatch.StartNew();
            try
            {
                var faces = FindFaces(nodes);
                foreach (var name in nodes.Keys) if (CockpitDialFaces.TryKind(name, out _)) Total++;
                if (faces.Count > 0)
                {
                    var needed = new HashSet<DialKind>();
                    foreach (var face in faces) needed.Add(face.Kind);
                    var recipes = new Dictionary<DialKind, DialFace>();
                    foreach (var kind in needed) recipes[kind] = CockpitDialFaces.Describe(kind);
                    LoadGlyphs(recipes.Values);
                    // The pixels of every kind are drawn side by side; only the textures are made on this thread.
                    var kinds = new List<DialKind>(needed);
                    var drawn = new byte[kinds.Count][];
                    System.Threading.Tasks.Parallel.For(0, kinds.Count, i => drawn[i] = Draw(recipes[kinds[i]]));
                    for (int i = 0; i < kinds.Count; i++) textures[kinds[i]] = Upload(drawn[i]);
                    bool first = true;
                    foreach (var face in faces)
                    {
                        Put(face);
                        if (first) { first = false; fault?.Invoke(); }
                    }
                }
                // Every recognized gauge is accounted for: drawn, or named here.
                foreach (var name in nodes.Keys)
                    if (CockpitDialFaces.TryKind(name, out _) && !byGauge.ContainsKey(name))
                        Debug.LogWarning("Cockpit dial faces: no face found for " + name + "; it keeps the model's own picture.");
                Debug.Log("Cockpit dial faces: " + Drawn + " of " + Total + " gauges drawn.");
            }
            catch (Exception problem)
            {
                Debug.LogError("Cockpit dial faces failed, the model's own faces stay: " + problem);
                Failed = true;
                Release();
            }
            watch.Stop();
            Milliseconds = watch.Elapsed.TotalMilliseconds;
        }

        // Destroy in play mode, at once in the editor's edit mode (where Destroy is refused).
        static void Discard(UnityEngine.Object thing)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(thing); else UnityEngine.Object.DestroyImmediate(thing);
        }

        // The turning cards' discs follow the readings.
        internal void Show(CockpitReadings readings)
        {
            foreach (var turner in turners)
            {
                if (turner.Disc == null) continue;
                double turn = turner.Kind == DialKind.Heading ? CockpitDials.HeadingCard(readings.HeadingDegrees) : CockpitDials.AttitudeCard(readings.BankDegrees);
                turner.Disc.localRotation = Quaternion.AngleAxis((float)turn, turner.Axis);
            }
        }

        // The texture Studio put on the gauge's face; null when it drew none.
        internal Texture2D FaceOf(string gauge) => byGauge.TryGetValue(gauge, out var texture) ? texture : null;

        internal void Release()
        {
            foreach (var renderer in hidden) if (renderer != null) renderer.enabled = true;
            foreach (var pair in originals) if (pair.Key != null) pair.Key.sharedMaterials = pair.Value;
            foreach (var thing in made) if (thing != null) Discard(thing);
            foreach (var material in materials) if (material != null) Discard(material);
            foreach (var texture in textures.Values) if (texture != null) Discard(texture);
            originals.Clear(); made.Clear(); materials.Clear(); textures.Clear(); byGauge.Clear(); hidden.Clear(); turners.Clear();
        }

        // ---- which renderers

        static List<Face> FindFaces(IReadOnlyDictionary<string, Transform> nodes)
        {
            var found = new List<Face>();
            var taken = new HashSet<Renderer>();
            var covered = new HashSet<string>(StringComparer.Ordinal);
            // By node name: "<Gauge>_face" has its picture replaced; "<Gauge>_card" (the turning card of the heading and
            // the horizon) gets a disc, because a baked card's UVs have a turn of their own.
            foreach (var pair in nodes)
            {
                var gauge = CockpitDialFaces.GaugeOfNode(pair.Key, out var card);
                if (gauge == null || !CockpitDialFaces.TryKind(gauge, out var kind)) continue;
                var renderer = pair.Value.GetComponent<Renderer>() ?? pair.Value.GetComponentInChildren<Renderer>(true);
                if (renderer == null || renderer.sharedMaterial == null || !taken.Add(renderer)) continue;
                if (card)
                {
                    // The card turns about the line to the pilot's eye, which is not the face's own axis, and its UVs have a
                    // turn of their own: the disc takes the card's shape but stands on the gauge, which does not move, and
                    // turns there about the face's own axis; the card itself is hidden.
                    var mesh = renderer.GetComponent<MeshFilter>();
                    if (mesh == null) continue;
                    var stand = nodes.TryGetValue(gauge, out var gaugeNode) ? gaugeNode : mesh.transform;
                    found.Add(new Face { Gauge = gauge, Kind = kind, Parent = stand, Mesh = mesh, Hidden = renderer });
                }
                else found.Add(new Face { Gauge = gauge, Kind = kind, Renderer = renderer, Slot = 0 });
                covered.Add(gauge);
            }
            // By material name "Dial_<tag>" on a renderer the names did not give.
            foreach (var node in nodes.Values)
                foreach (var renderer in node.GetComponents<Renderer>())
                {
                    if (taken.Contains(renderer)) continue;
                    var shared = renderer.sharedMaterials;
                    for (int slot = 0; slot < shared.Length; slot++)
                    {
                        if (shared[slot] == null || !shared[slot].name.StartsWith("Dial_", StringComparison.Ordinal)) continue;
                        var tag = shared[slot].name.Substring(5);
                        int end = 0;
                        while (end < tag.Length && char.IsLetter(tag[end])) end++;
                        if (!MaterialKinds.TryGetValue(tag.Substring(0, end), out var kind)) continue;
                        var gauge = CockpitDialFaces.GaugeOfNode(node.name, out _) ?? node.name;
                        if (covered.Contains(gauge)) continue;
                        found.Add(new Face { Gauge = gauge, Kind = kind, Renderer = renderer, Slot = slot });
                        taken.Add(renderer);
                        covered.Add(gauge);
                        break;
                    }
                }
            // A gauge with no face of its own (a baked model): a disc over the face inside the gauge's mesh.
            foreach (var pair in nodes)
            {
                if (!CockpitDialFaces.TryKind(pair.Key, out var kind) || covered.Contains(pair.Key)) continue;
                var mesh = pair.Value.GetComponent<MeshFilter>();
                if (mesh == null || mesh.sharedMesh == null) continue;
                found.Add(new Face { Gauge = pair.Key, Kind = kind, Parent = pair.Value, Mesh = mesh });
            }
            return found;
        }

        void Put(Face face)
        {
            var texture = textures[face.Kind];
            if (face.Renderer != null) PutOnRenderer(face, texture);
            else if (!PutOnDisc(face, texture)) return;
            if (!byGauge.ContainsKey(face.Gauge)) byGauge[face.Gauge] = texture;
        }

        void PutOnRenderer(Face face, Texture2D texture)
        {
            var shared = face.Renderer.sharedMaterials;
            originals.Add(new KeyValuePair<Renderer, Material[]>(face.Renderer, (Material[])shared.Clone()));
            var copy = Copy(shared[face.Slot], texture);
            shared[face.Slot] = copy;
            face.Renderer.sharedMaterials = shared;
        }

        // A copy of the model's material that shows `texture` and nothing of the model's own picture.
        Material Copy(Material source, Texture2D texture)
        {
            var copy = new Material(source);
            foreach (var property in TextureProperties)
                if (copy.HasProperty(property)) copy.SetTexture(property, texture);
            // The model's own normal map belongs to its own UVs.
            foreach (var property in new[] { "normalTexture", "_BumpMap" })
                if (copy.HasProperty(property)) copy.SetTexture(property, null);
            copy.DisableKeyword("_NORMALMAP");
            foreach (var property in new[] { "baseColorFactor", "_BaseColor" })
                if (copy.HasProperty(property)) copy.SetColor(property, Color.white);
            materials.Add(copy);
            return copy;
        }

        // The face of the mesh: among the big flat islands of triangles that look at the pilot, the roundest. A square
        // plate or a hollow bezel ring may be as big, but only the face is a full disc. Triangles join into an island
        // across an edge they share by position (a seam in the vertices does not split a face) when they lie in one plane.
        // Its middle and radius come from the pilot's view of it.
        bool FindFace(MeshFilter filter, out Vector3 centre, out float radius, out Vector3 normal)
        {
            centre = Vector3.zero; radius = 0; normal = Vector3.zero;
            var mesh = filter.sharedMesh;
            if (mesh == null || !mesh.isReadable) return false;
            var local = mesh.vertices;
            var world = new Vector3[local.Length];
            var welded = new int[local.Length];
            var ids = new Dictionary<Vector3Int, int>();
            for (int i = 0; i < local.Length; i++)
            {
                var p = filter.transform.TransformPoint(local[i]);
                world[i] = p;
                // Positions within a hundredth of a millimetre are one point.
                var key = new Vector3Int(Mathf.RoundToInt(p.x * 1e5f), Mathf.RoundToInt(p.y * 1e5f), Mathf.RoundToInt(p.z * 1e5f));
                if (!ids.TryGetValue(key, out var id)) { id = ids.Count; ids[key] = id; }
                welded[i] = id;
            }
            var triangles = mesh.triangles;
            var facing = new List<int>();
            var normals = new Dictionary<int, Vector3>();
            for (int t = 0; t + 2 < triangles.Length; t += 3)
            {
                Vector3 a = world[triangles[t]], b = world[triangles[t + 1]], c = world[triangles[t + 2]];
                var cross = Vector3.Cross(b - a, c - a);
                if (cross.sqrMagnitude < 1e-14f) continue;
                var toEye = (eye - (a + b + c) / 3).normalized;
                if (Vector3.Dot(cross.normalized, toEye) < .3f) continue;
                facing.Add(t);
                normals[t] = cross.normalized;
            }
            var group = new Dictionary<int, int>();
            foreach (var t in facing) group[t] = t;
            int Root(int t) { while (group[t] != t) { group[t] = group[group[t]]; t = group[t]; } return t; }
            var edges = new Dictionary<long, List<int>>();
            long Edge(int u, int v) => u < v ? ((long)u << 32) | (uint)v : ((long)v << 32) | (uint)u;
            foreach (var t in facing)
                for (int k = 0; k < 3; k++)
                {
                    int u = welded[triangles[t + k]], v = welded[triangles[t + (k + 1) % 3]];
                    if (u == v) continue;
                    if (!edges.TryGetValue(Edge(u, v), out var sharing)) edges[Edge(u, v)] = sharing = new List<int>();
                    sharing.Add(t);
                }
            foreach (var sharing in edges.Values)
                for (int i = 1; i < sharing.Count; i++)
                    if (Vector3.Dot(normals[sharing[0]], normals[sharing[i]]) > .98f) group[Root(sharing[i])] = Root(sharing[0]);
            var area = new Dictionary<int, float>();
            var sum = new Dictionary<int, Vector3>();
            var perimeter = new Dictionary<int, float>();
            foreach (var t in facing)
            {
                Vector3 a = world[triangles[t]], b = world[triangles[t + 1]], c = world[triangles[t + 2]];
                var cross = Vector3.Cross(b - a, c - a);
                int key = Root(t);
                area[key] = (area.TryGetValue(key, out var m) ? m : 0f) + cross.magnitude / 2;
                sum[key] = (sum.TryGetValue(key, out var n) ? n : Vector3.zero) + cross;
            }
            // An edge with no neighbour in its own island is on the island's outline.
            foreach (var pair in edges)
            {
                var counts = new Dictionary<int, int>();
                foreach (var t in pair.Value) { int key = Root(t); counts[key] = counts.TryGetValue(key, out var n) ? n + 1 : 1; }
                foreach (var count in counts)
                {
                    if (count.Value != 1) continue;
                    int u = (int)(pair.Key >> 32), v = (int)(pair.Key & 0xffffffff);
                    // Any vertex of the island at those welded ids gives the edge's length.
                    int t = pair.Value.First(x => Root(x) == count.Key);
                    Vector3? pu = null, pv = null;
                    for (int k = 0; k < 3; k++)
                    {
                        if (welded[triangles[t + k]] == u) pu = world[triangles[t + k]];
                        if (welded[triangles[t + k]] == v) pv = world[triangles[t + k]];
                    }
                    if (pu.HasValue && pv.HasValue) perimeter[count.Key] = (perimeter.TryGetValue(count.Key, out var l) ? l : 0f) + Vector3.Distance(pu.Value, pv.Value);
                }
            }
            if (area.Count == 0) return false;
            float biggest = area.Values.Max();
            int best = -1;
            float bestRound = -1;
            foreach (var pair in area)
            {
                if (pair.Value < .3f * biggest || !perimeter.TryGetValue(pair.Key, out var outline) || outline <= 0) continue;
                // 1 for a circle, 0.785 for a square, less for a ring.
                float round = 4 * Mathf.PI * pair.Value / (outline * outline);
                if (round > bestRound) { bestRound = round; best = pair.Key; }
            }
            if (best < 0) return false;
            normal = sum[best].normalized;
            // Seen from the pilot: x to his right, y up.
            var right = Vector3.Cross(up, -normal);
            if (right.sqrMagnitude < 1e-8f) return false;
            right.Normalize();
            var top = Vector3.Cross(-normal, right);
            float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue, depth = 0;
            int count2 = 0;
            foreach (var t in facing)
            {
                if (Root(t) != best) continue;
                for (int k = 0; k < 3; k++)
                {
                    var p = world[triangles[t + k]];
                    float x = Vector3.Dot(p, right), y = Vector3.Dot(p, top);
                    minX = Mathf.Min(minX, x); maxX = Mathf.Max(maxX, x); minY = Mathf.Min(minY, y); maxY = Mathf.Max(maxY, y);
                    depth += Vector3.Dot(p, normal); count2++;
                }
            }
            radius = Mathf.Max(maxX - minX, maxY - minY) / 2;
            centre = right * ((minX + maxX) / 2) + top * ((minY + maxY) / 2) + normal * (depth / count2);
            return radius > .002f && radius < .5f;
        }

        // A disc of `DecalSegments` triangles over the face, in the pilot's frame: the texture's right is his right and its
        // top his up.
        bool PutOnDisc(Face face, Texture2D texture)
        {
            var model = face.Mesh.GetComponent<Renderer>();
            if (model == null || model.sharedMaterial == null || !FindFace(face.Mesh, out var centre, out var radius, out var normal)) return false;
            var right = Vector3.Cross(up, -normal).normalized;
            var top = Vector3.Cross(-normal, right);
            var parent = face.Parent;
            var origin = centre + normal * DecalLift;
            var positions = new Vector3[DecalSegments + 1];
            var normals = new Vector3[DecalSegments + 1];
            var uvs = new Vector2[DecalSegments + 1];
            var localNormal = parent.InverseTransformDirection(normal).normalized;
            // The disc's own origin is its middle, so that it can turn about it.
            var middle = parent.InverseTransformPoint(origin);
            positions[0] = Vector3.zero; normals[0] = localNormal; uvs[0] = new Vector2(.5f, .5f);
            for (int i = 0; i < DecalSegments; i++)
            {
                // Clockwise as the pilot sees it, from 12 o'clock.
                float angle = i * 2 * Mathf.PI / DecalSegments;
                float sin = Mathf.Sin(angle), cos = Mathf.Cos(angle);
                positions[i + 1] = parent.InverseTransformPoint(origin + (right * sin + top * cos) * radius) - middle;
                normals[i + 1] = localNormal;
                uvs[i + 1] = new Vector2(.5f + .5f * sin, .5f + .5f * cos);
            }
            var triangles = new int[DecalSegments * 3];
            for (int i = 0; i < DecalSegments; i++)
            {
                triangles[i * 3] = 0; triangles[i * 3 + 1] = i + 1; triangles[i * 3 + 2] = (i + 1) % DecalSegments + 1;
            }
            var mesh = new Mesh { name = "Dial face " + face.Gauge, vertices = positions, normals = normals, uv = uvs, triangles = triangles };
            mesh.RecalculateBounds();
            made.Add(mesh);
            var disc = new GameObject("Dial face (" + face.Gauge + ")");
            disc.transform.SetParent(parent, false);
            disc.transform.localPosition = middle;
            disc.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = disc.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = Copy(model.sharedMaterial, texture);
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            made.Add(disc);
            if (face.Hidden != null) { face.Hidden.enabled = false; hidden.Add(face.Hidden); }
            if (face.Kind == DialKind.Heading || face.Kind == DialKind.Attitude)
                turners.Add(new Turner { Disc = disc.transform, Kind = face.Kind, Axis = localNormal });
            return true;
        }

        // ---- the font

        // The font's own dynamic atlas holds the glyphs; its coverage (the alpha channel) is copied to the CPU through a
        // render texture, because the atlas itself cannot be read.
        void LoadGlyphs(IEnumerable<DialFace> recipes)
        {
            var characters = new SortedSet<char>();
            foreach (var recipe in recipes)
                foreach (var text in recipe.Texts) foreach (var ch in text.Text) if (ch != ' ') characters.Add(ch);
            characters.Add('H');
            var font = Resources.Load<Font>(FontPath);
            if (font == null) { Debug.LogWarning("Cockpit dial faces: the font " + FontPath + " is missing; the faces have no text."); return; }
            var request = new string(new List<char>(characters).ToArray());
            font.RequestCharactersInTexture(request, GlyphPoints, FontStyle.Normal);
            var source = font.material != null ? font.material.mainTexture : null;
            if (source == null) return;
            foreach (var ch in characters)
            {
                if (!font.GetCharacterInfo(ch, out var info, GlyphPoints, FontStyle.Normal)) continue;
                var glyph = new GlyphInfo
                {
                    MinX = info.minX, MaxX = info.maxX, MinY = info.minY, MaxY = info.maxY, Advance = info.advance,
                    BottomLeft = info.uvBottomLeft, BottomRight = info.uvBottomRight, TopLeft = info.uvTopLeft, TopRight = info.uvTopRight,
                };
                float u0 = Mathf.Min(Mathf.Min(glyph.BottomLeft.x, glyph.BottomRight.x), Mathf.Min(glyph.TopLeft.x, glyph.TopRight.x));
                float u1 = Mathf.Max(Mathf.Max(glyph.BottomLeft.x, glyph.BottomRight.x), Mathf.Max(glyph.TopLeft.x, glyph.TopRight.x));
                float v0 = Mathf.Min(Mathf.Min(glyph.BottomLeft.y, glyph.BottomRight.y), Mathf.Min(glyph.TopLeft.y, glyph.TopRight.y));
                float v1 = Mathf.Max(Mathf.Max(glyph.BottomLeft.y, glyph.BottomRight.y), Mathf.Max(glyph.TopLeft.y, glyph.TopRight.y));
                // Texels whose centres lie inside the glyph's rectangle of the atlas.
                glyph.FirstX = Mathf.CeilToInt(u0 * source.width - .51f); glyph.LastX = Mathf.FloorToInt(u1 * source.width - .49f);
                glyph.FirstY = Mathf.CeilToInt(v0 * source.height - .51f); glyph.LastY = Mathf.FloorToInt(v1 * source.height - .49f);
                glyphs[ch] = glyph;
            }
            if (glyphs.Count == 0) return;
            var target = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            var previous = RenderTexture.active;
            var copy = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false, true);
            try
            {
                Graphics.Blit(source, target);
                RenderTexture.active = target;
                copy.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0, false);
                var raw = copy.GetRawTextureData<byte>();
                atlasWidth = source.width; atlasHeight = source.height;
                atlas = new byte[atlasWidth * atlasHeight];
                for (int i = 0; i < atlas.Length; i++) atlas[i] = raw[i * 4 + 3];
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Discard(copy);
            }
        }

        // ---- the drawing

        byte[] Draw(DialFace recipe)
        {
            var pixels = new byte[Size * Size * 4];
            for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
            foreach (var fill in recipe.Fills) if (!fill.OnTop) DrawFill(pixels, fill);
            foreach (var arc in recipe.Arcs) DrawArc(pixels, arc);
            foreach (var tick in recipe.Ticks) DrawTick(pixels, tick);
            foreach (var fill in recipe.Fills) if (fill.OnTop) DrawFill(pixels, fill);
            foreach (var text in recipe.Texts) DrawText(pixels, text);
            return pixels;
        }

        static Texture2D Upload(byte[] pixels)
        {
            var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, true, false)
            {
                name = "Cockpit dial face", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 8,
            };
            texture.SetPixelData(pixels, 0);
            texture.Apply(true, false);
            return texture;
        }

        const float Half = Size / 2f;

        static float Clamp01(float value) => value < 0 ? 0 : value > 1 ? 1 : value;

        // The share of a pixel of colour `c` laid over what is there.
        static void Blend(byte[] pixels, int x, int y, DialColor c, float cover)
        {
            if (cover <= 0f || x < 0 || y < 0 || x >= Size || y >= Size) return;
            int at = (y * Size + x) * 4;
            if (cover >= 1f)
            {
                pixels[at] = To8(c.R); pixels[at + 1] = To8(c.G); pixels[at + 2] = To8(c.B);
                return;
            }
            pixels[at] = (byte)(pixels[at] + (To8(c.R) - pixels[at]) * cover + .5f);
            pixels[at + 1] = (byte)(pixels[at + 1] + (To8(c.G) - pixels[at + 1]) * cover + .5f);
            pixels[at + 2] = (byte)(pixels[at + 2] + (To8(c.B) - pixels[at + 2]) * cover + .5f);
        }

        static byte To8(double value) => (byte)(Math.Max(0, Math.Min(1, value)) * 255 + .5);

        // Pixel columns and rows of a face coordinate range, with a margin.
        static void Span(double from, double to, out int lo, out int hi)
        {
            lo = Math.Max(0, (int)Math.Floor(Math.Min(from, to) * Half + Half) - 2);
            hi = Math.Min(Size - 1, (int)Math.Ceiling(Math.Max(from, to) * Half + Half) + 2);
        }

        static void DrawFill(byte[] pixels, DialFill fill)
        {
            if (fill.Shape == DialFillShape.Box)
            {
                Span(fill.X - fill.A, fill.X + fill.A, out var x0, out var x1);
                Span(fill.Y - fill.B, fill.Y + fill.B, out var y0, out var y1);
                float a = (float)(fill.A * Half), b = (float)(fill.B * Half);
                float cx = (float)(fill.X * Half), cy = (float)(fill.Y * Half);
                for (int y = y0; y <= y1; y++)
                {
                    float coverY = Clamp01(.5f + b - Math.Abs(y + .5f - Half - cy));
                    if (coverY <= 0) continue;
                    for (int x = x0; x <= x1; x++)
                        Blend(pixels, x, y, fill.Color, Clamp01(.5f + a - Math.Abs(x + .5f - Half - cx)) * coverY);
                }
                return;
            }
            float radius = (float)(fill.A * Half), centreX = (float)(fill.X * Half), centreY = (float)(fill.Y * Half);
            Span(fill.Y - fill.A, fill.Y + fill.A, out var rowFrom, out var rowTo);
            for (int y = rowFrom; y <= rowTo; y++)
            {
                float dy = y + .5f - Half - centreY;
                if (Math.Abs(dy) > radius + 1f) continue;
                // The line y = Y cuts the disc into its halves.
                float side = 1f;
                float line = (y + .5f - Half) - (float)(fill.Y * Half);
                if (fill.Shape == DialFillShape.DiscAbove) side = Clamp01(.5f + line);
                else if (fill.Shape == DialFillShape.DiscBelow) side = Clamp01(.5f - line);
                if (side <= 0f) continue;
                float chord = (float)Math.Sqrt(Math.Max(0, radius * radius - dy * dy));
                int xa = Math.Max(0, (int)Math.Floor(Half + centreX - chord) - 2), xb = Math.Min(Size - 1, (int)Math.Ceiling(Half + centreX + chord) + 2);
                // Well inside the chord the cover is the side alone, with no distance to take.
                int inner0 = (int)Math.Ceiling(Half + centreX - chord + 2f), inner1 = (int)Math.Floor(Half + centreX + chord - 2f);
                for (int x = xa; x <= xb; x++)
                {
                    if (x >= inner0 && x <= inner1) { Blend(pixels, x, y, fill.Color, side); continue; }
                    float dx = x + .5f - Half - centreX;
                    float cover = Clamp01(.5f - (float)(Math.Sqrt(dx * dx + dy * dy) - radius)) * side;
                    Blend(pixels, x, y, fill.Color, cover);
                }
            }
        }

        static void DrawArc(byte[] pixels, DialArc arc)
        {
            double span = arc.To - arc.From;
            span = ((span % 360) + 360) % 360;
            bool full = arc.To - arc.From >= 359.999;
            if (full) span = 360;
            // The box of the sector: points along both edges of the band.
            double minX = 1, maxX = -1, minY = 1, maxY = -1;
            for (double step = 0; step <= span + 1e-9; step += Math.Min(2.0, Math.Max(.01, span)))
            {
                var angle = (arc.From + Math.Min(step, span)) * Math.PI / 180;
                foreach (var radius in new[] { arc.Inner, arc.Outer })
                {
                    double x = radius * Math.Sin(angle), y = radius * Math.Cos(angle);
                    minX = Math.Min(minX, x); maxX = Math.Max(maxX, x); minY = Math.Min(minY, y); maxY = Math.Max(maxY, y);
                }
                if (span <= 0) break;
            }
            Span(minX, maxX, out var x0, out var x1);
            Span(minY, maxY, out var y0, out var y1);
            float inner = (float)(arc.Inner * Half), outer = (float)(arc.Outer * Half), mid = (inner + outer) / 2, halfWidth = (outer - inner) / 2;
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float dx = x + .5f - Half, dy = y + .5f - Half;
                    float r = (float)Math.Sqrt(dx * dx + dy * dy);
                    float radial = Clamp01(.5f + halfWidth - Math.Abs(r - mid));
                    if (radial <= 0f) continue;
                    float angular = 1f;
                    if (!full)
                    {
                        double t = Math.Atan2(dx, dy) * 180 / Math.PI - arc.From;
                        t = ((t % 360) + 360) % 360;
                        // Pixels from the nearer straight edge, positive inside.
                        double depth = t <= span ? Math.Min(t, span - t) : -Math.Min(t - span, 360 - t);
                        angular = Clamp01(.5f + (float)(depth * Math.PI / 180) * r);
                    }
                    Blend(pixels, x, y, arc.Color, radial * angular);
                }
        }

        static void DrawTick(byte[] pixels, DialTick tick)
        {
            double angle = tick.Angle * Math.PI / 180, sin = Math.Sin(angle), cos = Math.Cos(angle);
            double halfWidth = tick.Width / 2;
            double minX = 2, maxX = -2, minY = 2, maxY = -2;
            foreach (var radius in new[] { tick.Inner, tick.Outer })
                foreach (var side in new[] { -halfWidth, halfWidth })
                {
                    double x = radius * sin + side * cos, y = radius * cos - side * sin;
                    minX = Math.Min(minX, x); maxX = Math.Max(maxX, x); minY = Math.Min(minY, y); maxY = Math.Max(maxY, y);
                }
            Span(minX, maxX, out var x0, out var x1);
            Span(minY, maxY, out var y0, out var y1);
            float mid = (float)((tick.Inner + tick.Outer) / 2 * Half), halfLength = (float)((tick.Outer - tick.Inner) / 2 * Half), halfThick = (float)(halfWidth * Half);
            float s = (float)sin, c = (float)cos;
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float dx = x + .5f - Half, dy = y + .5f - Half;
                    float along = dx * s + dy * c, across = dx * c - dy * s;
                    float cover = Clamp01(.5f + halfLength - Math.Abs(along - mid)) * Clamp01(.5f + halfThick - Math.Abs(across));
                    Blend(pixels, x, y, tick.Color, cover);
                }
        }

        void DrawText(byte[] pixels, DialText text)
        {
            if (atlas == null || !glyphs.TryGetValue('H', out var capital)) return;
            float cap = (float)(text.Size * Half);
            float scale = cap / (capital.MaxY - capital.MinY);
            // The string, set on one line and centred on the origin.
            float total = 0;
            foreach (var ch in text.Text) total += ch == ' ' ? capital.Advance * scale * .5f : glyphs.TryGetValue(ch, out var g) ? g.Advance * scale : 0;
            double angle = text.Turned ? text.Angle * Math.PI / 180 : 0;
            float sin = (float)Math.Sin(angle), cos = (float)Math.Cos(angle);
            // The right and the up direction of the text, in face pixels (y up).
            float rightX = cos, rightY = -sin, upX = sin, upY = cos;
            double place = text.Angle * Math.PI / 180;
            float originX = (float)(text.Radius * Math.Sin(place) * Half), originY = (float)(text.Radius * Math.Cos(place) * Half);
            float pen = -total / 2;
            // Capitals stand on a baseline half a cap height below the centre.
            float baseline = -cap / 2;
            foreach (var ch in text.Text)
            {
                if (ch == ' ') { pen += capital.Advance * scale * .5f; continue; }
                if (!glyphs.TryGetValue(ch, out var glyph)) continue;
                float left = pen + glyph.MinX * scale, right = pen + glyph.MaxX * scale;
                float bottom = baseline + glyph.MinY * scale, top = baseline + glyph.MaxY * scale;
                // The glyph's box in face pixels.
                float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
                foreach (var lx in new[] { left, right })
                    foreach (var ly in new[] { bottom, top })
                    {
                        float fx = originX + lx * rightX + ly * upX, fy = originY + lx * rightY + ly * upY;
                        minX = Math.Min(minX, fx); maxX = Math.Max(maxX, fx); minY = Math.Min(minY, fy); maxY = Math.Max(maxY, fy);
                    }
                int x0 = Math.Max(0, (int)Math.Floor(minX + Half) - 2), x1 = Math.Min(Size - 1, (int)Math.Ceiling(maxX + Half) + 2);
                int y0 = Math.Max(0, (int)Math.Floor(minY + Half) - 2), y1 = Math.Min(Size - 1, (int)Math.Ceiling(maxY + Half) + 2);
                bool shrink = scale < .7f;
                float width = right - left, height = top - bottom;
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float sum = 0;
                        int count = shrink ? 4 : 1;
                        for (int k = 0; k < count; k++)
                        {
                            float ox = shrink ? (k % 2 - .5f) * .5f : 0, oy = shrink ? (k / 2 - .5f) * .5f : 0;
                            float dx = x + .5f + ox - Half - originX, dy = y + .5f + oy - Half - originY;
                            float lx = dx * rightX + dy * rightY, ly = dx * upX + dy * upY;
                            sum += Sample(glyph, (lx - left) / width, (ly - bottom) / height);
                        }
                        Blend(pixels, x, y, text.Color, sum / count);
                    }
                pen += glyph.Advance * scale;
            }
        }

        // The coverage of the glyph at (s, t) across its box, from the lower left; bilinear in the atlas, zero outside.
        float Sample(GlyphInfo glyph, float s, float t)
        {
            if (s < 0f || t < 0f || s > 1f || t > 1f) return 0f;
            var bottom = Vector2.LerpUnclamped(glyph.BottomLeft, glyph.BottomRight, s);
            var top = Vector2.LerpUnclamped(glyph.TopLeft, glyph.TopRight, s);
            var uv = Vector2.LerpUnclamped(bottom, top, t);
            float fx = uv.x * atlasWidth - .5f, fy = uv.y * atlasHeight - .5f;
            int ix = (int)Math.Floor(fx), iy = (int)Math.Floor(fy);
            float tx = fx - ix, ty = fy - iy;
            float a = Texel(glyph, ix, iy), b = Texel(glyph, ix + 1, iy), c = Texel(glyph, ix, iy + 1), d = Texel(glyph, ix + 1, iy + 1);
            return (a * (1 - tx) + b * tx) * (1 - ty) + (c * (1 - tx) + d * tx) * ty;
        }

        float Texel(GlyphInfo glyph, int x, int y) =>
            x < glyph.FirstX || x > glyph.LastX || y < glyph.FirstY || y > glyph.LastY || x < 0 || y < 0 || x >= atlasWidth || y >= atlasHeight
                ? 0f : atlas[y * atlasWidth + x] / 255f;
    }
}
