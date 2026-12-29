using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;
using WorkplaceStudio.Core;
using Pose = WorkplaceStudio.Core.Pose;

namespace WorkplaceStudio.Desktop
{
    // Builds a freshly generated scene in front of the viewer in seven layers (form, colour, material, light,
    // detail, atmosphere, camera), the layers the Atelier works in. Ported from the web studio's three.js "forge":
    // every effect is the ForgeReveal shader on copies of the scene's own materials, so it works for any GLB.
    // When it ends (or is skipped) the original materials come back and the camera rests on the overview.
    public sealed class SceneForge : MonoBehaviour
    {
        public static readonly (string Number, string Name, float Seconds)[] Stages =
        {
            ("I", "BİÇİM", 4.2f), ("II", "RENK", 3.2f), ("III", "MALZEME", 3.6f), ("IV", "IŞIK", 3.6f),
            ("V", "AYRINTI", 3.8f), ("VI", "ATMOSFER", 3.6f), ("VII", "KAMERA", 4.2f),
        };
        static readonly Regex StructureName = new Regex("room|floor|wall|ceil|zemin|duvar|tavan|baseboard|skirting|plinth|ground|terrain", RegexOptions.IgnoreCase);
        // A part larger than this many times the overview's own distance is backdrop (the airfield around a cockpit,
        // a sky dome), not the place being built: it is left out of what the build is framed and measured on.
        const float BackdropReach = 40;
        // How far the orbit keeps from a roof or wall that stops it pulling back.
        const float Clearance = .2f;
        static readonly string[] TextureNames = { "baseColorTexture", "_BaseMap", "_MainTex" };
        static readonly string[] ColorNames = { "baseColorFactor", "_BaseColor", "_Color" };
        static readonly string[] EmissionNames = { "emissiveFactor", "_EmissionColor" };

        sealed class Unit { public readonly List<Material> Materials = new List<Material>(); public Bounds Box; public float Size, Delay; public bool Structure, Detail; }

        readonly Dictionary<Renderer, Material[]> originals = new Dictionary<Renderer, Material[]>();
        readonly List<Material> created = new List<Material>();
        static readonly Dictionary<Texture, Color> averages = new Dictionary<Texture, Color>();
        List<Unit> units = new List<Unit>();
        DesktopNavigation navigation;
        Pose overview;
        Vector3 overviewEye, orbitStart, orbitTarget;
        bool interior;
        float floorY, topY, stageTime, orbitTime, orbitFov;
        int stage = -1;
        bool finished, flying;
        Action<int> stageStarted;
        Action done;

        public int Stage => stage;

        public static SceneForge Play(GameObject root, DesktopNavigation navigation, Pose overview, Action<int> stageStarted, Action done)
        {
            var forge = root.AddComponent<SceneForge>();
            forge.navigation = navigation; forge.overview = overview; forge.stageStarted = stageStarted; forge.done = done;
            forge.Prepare(root);
            return forge;
        }

        void Prepare(GameObject root)
        {
            var shader = Resources.Load<Shader>("ForgeReveal");
            if (shader == null || !shader.isSupported) { Debug.LogWarning("ForgeReveal shader missing: the reveal is skipped."); finished = true; done?.Invoke(); Destroy(this); return; }
            var renderers = root.GetComponentsInChildren<Renderer>(true).Where(r => r is MeshRenderer || r is SkinnedMeshRenderer).ToArray();
            var sceneBox = renderers[0].bounds; foreach (var r in renderers) sceneBox.Encapsulate(r.bounds);
            floorY = sceneBox.min.y; topY = sceneBox.max.y;

            // Units: the top-level parts of the model (glTF nodes), like the web forge.
            var unitRoot = root.transform;
            while (unitRoot.childCount == 1 && unitRoot.GetComponent<Renderer>() == null) unitRoot = unitRoot.GetChild(0);
            var found = new List<(Transform Node, Renderer[] Parts, Unit Unit)>();
            foreach (Transform node in unitRoot)
            {
                var parts = node.GetComponentsInChildren<Renderer>(true).Where(renderers.Contains).ToArray();
                if (parts.Length == 0) continue;
                var unit = new Unit { Box = parts[0].bounds };
                foreach (var part in parts) unit.Box.Encapsulate(part.bounds);
                unit.Size = unit.Box.size.magnitude;
                found.Add((node, parts, unit));
            }

            // Framed and measured on the place being built: every unit but the backdrop (all of them when only
            // backdrop is left). Ordinary rooms have no backdrop, so for them this is the whole scene.
            var eye = Coordinates.ToUnity(overview.position); var target = Coordinates.ToUnity(overview.target);
            float reach = BackdropReach * Mathf.Max(1, Vector3.Distance(eye, target));
            var focus = sceneBox; bool focused = false;
            foreach (var (_, _, unit) in found.Where(f => f.Unit.Size <= reach))
            {
                if (focused) focus.Encapsulate(unit.Box); else { focus = unit.Box; focused = true; }
            }
            float diagonal = focus.size.magnitude;
            foreach (var (node, parts, unit) in found)
            {
                unit.Structure = StructureName.IsMatch(node.name) || unit.Size > 0.62f * diagonal;
                foreach (var part in parts) Swap(part, shader, unit);
                units.Add(unit);
            }
            var sight = target - eye;
            interior = !navigation.Spectator && sight.magnitude > 3f;
            var movable = units.Where(u => !u.Structure).OrderBy(u => u.Size).ToList();
            // In a large walkable room even full-size lab benches can fall below 13% of
            // the diagonal. Keep the furniture visible while the smaller tools appear later.
            for (int i = 0; i < movable.Count; i++)
                movable[i].Detail = (!interior || movable[i].Size < 1.5f) &&
                    (movable[i].Size < 0.13f * diagonal || (movable.Count >= 6 && i < movable.Count / 4));
            if (movable.Count > 0 && movable.All(u => u.Detail)) movable[movable.Count - 1].Detail = false;
            var details = units.Where(u => u.Detail).OrderBy(u => u.Box.min.y).ThenByDescending(u => u.Size).ToList();
            for (int i = 0; i < details.Count; i++) details[i].Delay = details.Count > 1 ? (float)i / (details.Count - 1) : 0;
            var random = new System.Random(7);
            foreach (var unit in units.Where(u => !u.Detail)) unit.Delay = (float)random.NextDouble();
            foreach (var unit in units) foreach (var m in unit.Materials) { m.SetFloat("_Appear", unit.Detail ? 0 : 1); m.SetFloat("_Clay", 1); m.SetFloat("_Mat", 0); }

            Shader.SetGlobalColor("_ForgeEdge", new Color(1f, .48f, .18f).linear * 1.2f);
            Shader.SetGlobalColor("_ForgeClay", new Color(.79f, .75f, .68f).linear);
            Shader.SetGlobalFloat("_ForgeCut", floorY - .3f);
            Shader.SetGlobalFloat("_ForgeLight", 0);
            Shader.SetGlobalFloat("_ForgeEmit", 0);

            // Walkable rooms often start right against the entrance wall. Move into the room
            // along the authored sight line and aim at the work area, not the model's bounds.
            Physics.SyncTransforms();
            overviewEye = eye;
            if (interior)
            {
                orbitTarget = eye + Vector3.ClampMagnitude(sight, 6f);
                orbitStart = eye + Vector3.ProjectOnPlane(orbitTarget - eye, Vector3.up) * .22f + Vector3.up * .24f;
                orbitFov = Mathf.Clamp(overview.fovDegrees, 50, 66);
            }
            else
            {
                orbitTarget = Vector3.Lerp(target, focus.center, .25f);
                orbitStart = Clear(eye, eye + (eye - target) * .15f + Vector3.up * focus.size.y * .18f);
                orbitFov = Mathf.Min(80, overview.fovDegrees + 10);
            }
            navigation.Ready = false; navigation.CancelMove();
            if (interior) ApplyOrbit();
            Next();
        }

        // The point on the way from the eye to `wanted` that stays Clearance short of the first surface in between.
        static Vector3 Clear(Vector3 eye, Vector3 wanted)
        {
            var move = wanted - eye; float length = move.magnitude;
            if (length < 1e-4f) return wanted;
            var direction = move / length;
            // A model's single-sided walls may face away from the eye; they still stop the camera.
            bool backfaces = Physics.queriesHitBackfaces;
            Physics.queriesHitBackfaces = true;
            try
            {
                if (Physics.Raycast(eye, direction, out var hit, length + Clearance, ~((1 << 30) | (1 << 31)), QueryTriggerInteraction.Ignore))
                    return eye + direction * Mathf.Clamp(hit.distance - Clearance, 0, length);
            }
            finally { Physics.queriesHitBackfaces = backfaces; }
            return wanted;
        }

        void Swap(Renderer renderer, Shader shader, Unit unit)
        {
            var source = renderer.sharedMaterials;
            originals[renderer] = source;
            var replaced = new Material[source.Length];
            for (int i = 0; i < source.Length; i++)
            {
                var original = source[i];
                var m = new Material(shader) { name = (original != null ? original.name : "material") + " (forge)" };
                if (original != null)
                {
                    var textureName = TextureNames.FirstOrDefault(n => original.HasProperty(n) && original.GetTexture(n) != null);
                    var colorName = ColorNames.FirstOrDefault(original.HasProperty);
                    var emissionName = EmissionNames.FirstOrDefault(original.HasProperty);
                    var tint = colorName != null ? original.GetColor(colorName) : Color.white;
                    Texture texture = textureName != null ? original.GetTexture(textureName) : null;
                    if (texture != null)
                    {
                        m.SetTexture("_BaseMap", texture);
                        try { m.SetTextureScale("_BaseMap", original.GetTextureScale(textureName)); m.SetTextureOffset("_BaseMap", original.GetTextureOffset(textureName)); } catch (Exception) { }
                    }
                    m.SetColor("_BaseColor", tint);
                    m.SetColor("_FlatColor", texture != null ? Average(texture) * tint : tint);
                    if (emissionName != null) m.SetColor("_EmissionColor", original.GetColor(emissionName));
                }
                created.Add(m); unit.Materials.Add(m); replaced[i] = m;
            }
            renderer.sharedMaterials = replaced;
        }

        // The average colour of a texture, read back through a tiny render target (glTF textures are not CPU-readable).
        internal static Color Average(Texture texture)
        {
            if (averages.TryGetValue(texture, out var known)) return known;
            var target = RenderTexture.GetTemporary(16, 16, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var previous = RenderTexture.active;
            var pixels = new Texture2D(16, 16, TextureFormat.RGBA32, false);
            try
            {
                Graphics.Blit(texture, target);
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 16, 16), 0, 0); pixels.Apply(false);
                var all = pixels.GetPixels(); var sum = Color.clear;
                foreach (var c in all) sum += c;
                known = sum / all.Length; known.a = 1;
            }
            catch (Exception) { known = new Color(.7f, .7f, .7f, 1); }
            finally { RenderTexture.active = previous; RenderTexture.ReleaseTemporary(target); Destroy(pixels); }
            averages[texture] = known;
            return known;
        }

        public void Skip()
        {
            if (finished) return;
            for (int i = Math.Max(0, stage); i < Stages.Length; i++) Apply(i, 1);
            Finish();
        }

        void Next()
        {
            if (stage >= 0) Apply(stage, 1);
            stage++; stageTime = 0;
            if (stage >= Stages.Length) { Finish(); return; }
            stageStarted?.Invoke(stage);
            if (stage == Stages.Length - 1)
            {
                // VII · Camera: fly to the overview the trainer will start from.
                flying = true;
                navigation.MoveTo(overview, _ => flying = false, ignoreObstacles: true, seconds: interior ? 3.2f : .8f);
            }
        }

        void Update()
        {
            if (finished || stage < 0 || stage >= Stages.Length) return;
            float dt = Mathf.Min(.05f, Time.unscaledDeltaTime);
            stageTime += dt / Stages[stage].Seconds;
            Apply(stage, Mathf.Min(1, stageTime));
            if (stage < Stages.Length - 1)
            {
                orbitTime += dt;
                ApplyOrbit();
            }
            if (stageTime >= 1 && !(stage == Stages.Length - 1 && flying)) Next();
        }

        void ApplyOrbit()
        {
            var offset = Quaternion.AngleAxis(Mathf.Sin(orbitTime * .16f) * 12.6f, Vector3.up) * (orbitStart - orbitTarget);
            var eye = orbitTarget + offset * (1 - .04f * Mathf.Sin(orbitTime * .3f));
            // Check the whole arc from the known indoor viewpoint. The same clear segment
            // is used in reverse when the last stage returns to the overview.
            if (interior) eye = Clear(overviewEye, eye);
            navigation.Apply(new Pose { position = Coordinates.ToSource(eye), target = Coordinates.ToSource(orbitTarget), fovDegrees = orbitFov });
        }

        static float Ease(float t) { t = Mathf.Clamp01(t); return t < .5f ? 4 * t * t * t : 1 - Mathf.Pow(-2 * t + 2, 3) / 2; }

        void Apply(int index, float t)
        {
            float e = Ease(t);
            switch (index)
            {
                case 0: Shader.SetGlobalFloat("_ForgeCut", Mathf.Lerp(floorY - .3f, topY + .4f, e)); break;
                case 1: foreach (var u in units) Each(u, "_Clay", 1 - Ease(t * 1.6f - u.Delay * .6f)); break;
                case 2: foreach (var u in units) Each(u, "_Mat", Ease(t * 1.5f - u.Delay * .5f)); break;
                case 3: Shader.SetGlobalFloat("_ForgeLight", e); break;
                case 4: foreach (var u in units.Where(u => u.Detail)) Each(u, "_Appear", Mathf.Clamp01(t * 1.35f - u.Delay * .35f)); break;
                case 5: Shader.SetGlobalFloat("_ForgeEmit", e); break;
            }
        }

        static void Each(Unit unit, string property, float value) { foreach (var m in unit.Materials) m.SetFloat(property, value); }

        void Finish()
        {
            if (finished) return;
            finished = true;
            Restore();
            navigation.CancelMove(); navigation.Apply(overview); navigation.Ready = true;
            done?.Invoke();
            Destroy(this);
        }

        void Restore()
        {
            foreach (var pair in originals) if (pair.Key != null) pair.Key.sharedMaterials = pair.Value;
            originals.Clear();
            foreach (var m in created) if (m != null) Destroy(m);
            created.Clear(); units.Clear();
            Shader.SetGlobalFloat("_ForgeCut", 1e6f);
        }

        void OnDestroy() { if (!finished) { finished = true; Restore(); } }
    }
}
