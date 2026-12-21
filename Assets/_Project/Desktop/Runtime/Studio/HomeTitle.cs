using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;
using Pose = WorkplaceStudio.Core.Pose;

namespace WorkplaceStudio.Desktop
{
    // The home screen's title: solid letters that stand in the scene itself, so the camera glides past them and what is
    // in front hides them. At every stop of the tour a title already waits where, seen from that stop, it is right
    // above the buttons; the one at the last stop goes when the camera arrives.
    public sealed class HomeTitle : IDisposable
    {
        // Built-in layer "TransparentFX": the cameras that take thumbnails leave it out.
        public const int Layer = 1;
        // A line's height per font size, the depth of the letters, and how far the title turns toward the right side,
        // where the subject stands.
        public const float LineHeight = 1.02f;
        const float Depth = .075f, Spacing = -.012f, LeanDegrees = -9f, Farthest = 1.1f, Nearest = .05f;
        const int Slices = 10, FontSize = 160;
        static readonly Color Front = Color.white, Side = new Color(.10f, .15f, .16f), Shadow = new Color(.03f, .05f, .07f, .028f);

        readonly Font font;
        readonly Material material;
        GameObject standing, leaving;
        // Every title still standing, so Clear takes them all away: one left behind stood in the room as stray letters.
        static readonly List<GameObject> built = new List<GameObject>();
        static readonly int DepthTest = Shader.PropertyToID("_ZTest");
        Pose at; Rect area;
        Camera view;
        float nearer = 1;
        string text;
        bool visible = true;

        public string Text { get => text; set { if (text == value) return; text = value; Refresh(); } }
        // Where the title stands; null without one.
        public Vector3? Centre => standing != null ? standing.transform.position : (Vector3?)null;
        public bool Standing => standing != null && standing.activeSelf;

        public HomeTitle(string text)
        {
            this.text = text;
            RemoveStrays();
            font = Resources.Load<Font>("Fonts/Inter-SemiBold");
            var shader = Resources.Load<Shader>("SceneText");
            if (font == null || shader == null) return;
            material = new Material(shader) { name = "Home title", hideFlags = HideFlags.HideAndDontSave };
            Font.textureRebuilt += FontRebuilt;
        }

        // Titles are kept out of the saved scene, so in the editor one left by an earlier run (a script reload while
        // playing) outlives it and stood in the next room as stray letters: none may be there before this one.
        static void RemoveStrays()
        {
            foreach (var stray in Resources.FindObjectsOfTypeAll<MeshRenderer>())
                if (stray != null && stray.name == "Home title" && stray.gameObject.layer == Layer && stray.transform.parent == null)
                    Object.Destroy(stray.gameObject);
        }

        public void Show(bool show)
        {
            visible = show;
            if (standing != null) standing.SetActive(show);
            if (leaving != null) leaving.SetActive(show);
        }

        // Stands the title in the scene for a camera at `pose`, filling `area` of its view (viewport units, y from the
        // bottom; the height is that of all lines). The earlier title stays until Arrived.
        public void StandAt(Pose pose, Rect area, float aspect, Camera like, Color32[] without)
        {
            if (material == null || pose == null || area.height <= 0) return;
            Arrived(); leaving = standing; standing = null;
            at = pose; this.area = area; nearer = 1; view = like;
            standing = Build(pose, area, aspect);
            // Parts of a scene that nothing can walk into (a cockpit's frame) have no collider, so the title may have been
            // put behind one. The small pictures tell: compared with one that ignores depth, hardly any of it may be missing.
            material.SetFloat(DepthTest, (float)UnityEngine.Rendering.CompareFunction.Always);
            int whole = HomeFraming.TitlePixels(pose, like, aspect, without);
            material.SetFloat(DepthTest, (float)UnityEngine.Rendering.CompareFunction.LessEqual);
            for (int tries = 0; tries < 6; tries++)
            {
                if (HomeFraming.TitlePixels(pose, like, aspect, without) >= whole * .96f) break;
                nearer *= .6f;
                Object.DestroyImmediate(standing); standing = Build(pose, area, aspect);
            }
            standing.GetComponent<Fade>().Live = true;
        }

        public void Arrived() { if (leaving != null) Object.Destroy(leaving); leaving = null; }

        // The window changed size, or the text did.
        public void Resize(Rect area, float aspect)
        {
            if (standing == null || at == null) return;
            Object.Destroy(standing); this.area = area;
            standing = Build(at, area, aspect);
            standing.GetComponent<Fade>().Live = true;
        }

        public void Clear()
        {
            Arrived();
            if (standing != null) Object.Destroy(standing);
            standing = null; at = null;
            foreach (var stray in built) if (stray != null) Object.Destroy(stray);
            built.Clear();
            RemoveStrays();
        }

        public void Dispose()
        {
            Clear(); Font.textureRebuilt -= FontRebuilt;
            if (material != null) Object.Destroy(material);
        }

        void Refresh() { if (standing != null) { var filter = standing.GetComponentInChildren<MeshFilter>(); Fill(filter.mesh); } }
        void FontRebuilt(Font rebuilt) { if (rebuilt == font) Refresh(); }

        GameObject Build(Pose pose, Rect area, float aspect)
        {
            var eye = Coordinates.ToUnity(pose.position); var target = Coordinates.ToUnity(pose.target);
            var rotation = Quaternion.LookRotation(target - eye, Vector3.up);
            float tanV = Mathf.Tan(pose.fovDegrees * Mathf.Deg2Rad / 2), tanH = tanV * aspect;
            Vector3 Ray(float x, float y) => rotation * new Vector3((2 * x - 1) * tanH, (2 * y - 1) * tanV, 1);   // 1 m ahead
            // In front of everything behind the title, but no farther than a little past the subject.
            float distance = Vector3.Distance(eye, target) * Farthest;
            for (int column = 0; column <= 6; column++)
                for (int row = 0; row <= 3; row++)
                {
                    var ray = Ray(area.x + area.width * column / 6f, area.y + area.height * row / 3f);
                    if (Physics.Raycast(eye, ray.normalized, out var hit, distance * ray.magnitude * 1.2f)) distance = Mathf.Min(distance, hit.distance / ray.magnitude * .86f);
                }
            distance = Mathf.Max(distance * nearer, Nearest);
            var holder = new GameObject("Home title") { hideFlags = HideFlags.DontSave, layer = Layer };
            holder.transform.SetPositionAndRotation(eye + Ray(area.x, area.yMax) * distance, rotation * Quaternion.Euler(0, LeanDegrees, 0));
            int lines = text.Split('\n').Length;
            holder.transform.localScale = Vector3.one * (area.height * 2 * tanV * distance / (lines * LineHeight));
            var mesh = new Mesh { name = "Home title", hideFlags = HideFlags.DontSave };
            Fill(mesh);
            holder.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = holder.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material; renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; renderer.receiveShadows = false;
            holder.AddComponent<MeshOwner>().Owned = mesh;
            var fade = holder.AddComponent<Fade>(); fade.View = view; fade.Anchor = new Vector2(area.x, area.yMax); fade.Body = renderer;
            holder.SetActive(visible);
            built.RemoveAll(b => b == null);
            built.Add(holder);
            return holder;
        }

        // The letters in units of the font size, from the top left corner: a soft shadow, the sides from back to front,
        // then the front.
        void Fill(Mesh mesh)
        {
            font.RequestCharactersInTexture(text.Replace("\n", ""), FontSize);
            material.mainTexture = font.material.mainTexture;
            var vertices = new List<Vector3>(); var uvs = new List<Vector2>(); var colors = new List<Color>(); var triangles = new List<int>();
            for (int i = 0; i < 20; i++)
            {
                float angle = i * 2.4f, radius = .004f * i;
                Letters(new Vector3(.05f + Mathf.Cos(angle) * radius, -.05f + Mathf.Sin(angle) * radius, Depth * 1.5f), Shadow);
            }
            for (int slice = Slices; slice > 0; slice--) Letters(new Vector3(0, 0, Depth * slice / Slices), Color.Lerp(Side, Side * 1.35f, 1 - slice / (float)Slices));
            Letters(Vector3.zero, Front);
            mesh.Clear();
            mesh.SetVertices(vertices); mesh.SetUVs(0, uvs); mesh.SetColors(colors); mesh.SetTriangles(triangles, 0); mesh.RecalculateBounds();

            void Letters(Vector3 offset, Color color)
            {
                var shade = QualitySettings.activeColorSpace == ColorSpace.Linear ? color.linear : color;
                float top = 0;
                foreach (var line in text.Split('\n'))
                {
                    float x = 0, baseline = top - .86f;
                    foreach (char letter in line)
                    {
                        if (!font.GetCharacterInfo(letter, out var glyph, FontSize)) continue;
                        const float unit = 1f / FontSize;
                        int first = vertices.Count;
                        vertices.Add(offset + new Vector3(x + glyph.minX * unit, baseline + glyph.minY * unit, 0)); uvs.Add(glyph.uvBottomLeft);
                        vertices.Add(offset + new Vector3(x + glyph.minX * unit, baseline + glyph.maxY * unit, 0)); uvs.Add(glyph.uvTopLeft);
                        vertices.Add(offset + new Vector3(x + glyph.maxX * unit, baseline + glyph.maxY * unit, 0)); uvs.Add(glyph.uvTopRight);
                        vertices.Add(offset + new Vector3(x + glyph.maxX * unit, baseline + glyph.minY * unit, 0)); uvs.Add(glyph.uvBottomRight);
                        for (int i = 0; i < 4; i++) colors.Add(shade);
                        triangles.AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
                        x += glyph.advance * unit + Spacing;
                    }
                    top -= LineHeight;
                }
            }
        }

        // The title's width over its font size.
        public float WidthPerSize()
        {
            if (font == null) return 0;
            font.RequestCharactersInTexture(text.Replace("\n", ""), FontSize);
            float widest = 0;
            foreach (var line in text.Split('\n'))
            {
                float x = 0;
                foreach (char letter in line) if (font.GetCharacterInfo(letter, out var glyph, FontSize)) x += glyph.advance + FontSize * Spacing;
                widest = Mathf.Max(widest, x / FontSize);
            }
            return widest;
        }

        // A title is right only where the camera stands that it was made for. While the camera glides to another stop, the
        // old title would slide out of the view (its first letter cut) and the next one would wait as a second copy, so
        // each fades with how far its corner is from its place on the screen. Live: not before StandAt has measured it.
        sealed class Fade : MonoBehaviour
        {
            const float Whole = .03f, Gone = .12f;   // in screen heights
            static readonly int Amount = Shader.PropertyToID("_Fade");
            public Camera View; public Vector2 Anchor; public Renderer Body; public bool Live;
            MaterialPropertyBlock block;
            void LateUpdate()
            {
                if (!Live || View == null) return;
                var now = View.WorldToViewportPoint(transform.position);
                var wide = new Vector2(View.aspect, 1);
                float off = now.z <= 0 ? Gone : Vector2.Distance(new Vector2(now.x, now.y) * wide, Anchor * wide);
                block = block ?? new MaterialPropertyBlock();
                block.SetFloat(Amount, 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(Whole, Gone, off)));
                Body.SetPropertyBlock(block);
            }
        }

        // Frees the mesh with its object.
        sealed class MeshOwner : MonoBehaviour
        {
            public Mesh Owned;
            void OnDestroy() { if (Owned != null) Destroy(Owned); }
        }
    }
}
