using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // The aircraft and the world of a cockpit lesson: the cabin's roots ride a node that follows TakeoffRoute, over a
    // wide flat ground with fog. Begin sets it all up, End puts everything back.
    public sealed class CockpitFlight
    {
        const float GroundSize = 40000f, GroundDrop = .03f, FogStart = 1500f, FogEnd = 12000f, FarClip = 15000f;
        static readonly string[] ColourProperties = { "baseColorFactor", "_BaseColor", "_Color" };
        static readonly string[] TextureProperties = { "baseColorTexture", "_BaseMap", "_MainTex" };

        readonly CockpitRig rig;
        readonly Camera view;
        readonly List<(Transform Node, Transform Parent, Vector3 Position, Quaternion Rotation)> roots = new List<(Transform, Transform, Vector3, Quaternion)>();
        readonly List<(GameObject Node, bool Active)> hidden = new List<(GameObject, bool)>();
        Transform aircraft;
        GameObject ground;
        Material groundMaterial;
        Vector3 startPosition;
        Quaternion startRotation;
        double time;
        double? pullAt;
        bool started;
        bool fogOn;
        FogMode fogMode;
        float fogStart, fogEnd, far;
        Color fogColour, background;
        CameraClearFlags clearFlags;

        public CockpitFlight(CockpitRig rig, Camera view)
        {
            this.rig = rig;
            this.view = view;
        }

        public Transform Aircraft => aircraft;
        public TakeoffSample Sample => TakeoffRoute.At(time, pullAt);
        public bool Finished => TakeoffRoute.Finished(time, pullAt);
        public bool Rolling => started && !Finished;
        // Metres of random tremble on the aircraft per frame (0 = none).
        public float Shake { get; set; }

        public void Begin(bool hideOthers = false)
        {
            if (aircraft != null) return;
            var hull = BoundsOf(rig.Airframe);
            startPosition = new Vector3(hull.center.x, hull.min.y, hull.center.z);
            startRotation = Quaternion.LookRotation(rig.Forward, rig.Up);
            aircraft = new GameObject("Aircraft (lesson)").transform;
            aircraft.SetPositionAndRotation(startPosition, startRotation);
            foreach (var root in rig.AircraftRoots)
            {
                roots.Add((root, root.parent, root.position, root.rotation));
                root.SetParent(aircraft, true);
            }
            BuildWorld(hull, hideOthers);
            time = 0; pullAt = null; started = false;
        }

        public void Release() { time = 0; pullAt = null; started = true; Place(); }

        public void Pull() { if (started && !pullAt.HasValue) pullAt = time; }

        public void Advance(float deltaTime)
        {
            if (aircraft == null) return;
            // Before the brake comes off the aircraft stands, and only trembles.
            if (!Rolling && Shake <= 0) return;
            if (Rolling) time += deltaTime;
            Place();
        }

        public void ResetToStart()
        {
            time = 0; pullAt = null; started = false;
            if (aircraft != null) Place();
        }

        public void End()
        {
            // The world settings come back first: whatever happened to the nodes, the camera must not keep the flight's sky.
            // Never begun, or already ended (End clears the reference; a destroyed node is only Unity's fake null).
            if (object.ReferenceEquals(aircraft, null)) return;
            RenderSettings.fog = fogOn; RenderSettings.fogMode = fogMode;
            RenderSettings.fogStartDistance = fogStart; RenderSettings.fogEndDistance = fogEnd; RenderSettings.fogColor = fogColour;
            if (view != null) { view.farClipPlane = far; view.clearFlags = clearFlags; view.backgroundColor = background; }
            foreach (var (node, parent, position, rotation) in roots)
            {
                if (node == null) continue;
                node.SetParent(parent, true);
                node.SetPositionAndRotation(position, rotation);
            }
            roots.Clear();
            foreach (var (node, active) in hidden) if (node != null) node.SetActive(active);
            hidden.Clear();
            // Inactive first: Destroy waits for the end of the frame, a search must not find the node meanwhile.
            if (ground != null) { ground.SetActive(false); Object.Destroy(ground); }
            if (aircraft != null) { aircraft.gameObject.SetActive(false); Object.Destroy(aircraft.gameObject); }
            if (groundMaterial != null) Object.Destroy(groundMaterial);
            ground = null; aircraft = null; groundMaterial = null;
            started = false; time = 0; pullAt = null;
        }

        void Place()
        {
            var s = Sample;
            aircraft.position = startPosition + rig.Forward * (float)s.AlongMetres + rig.Right * (float)s.RightMetres + rig.Up * (float)s.HeightMetres;
            aircraft.rotation = startRotation * Quaternion.AngleAxis((float)(s.HeadingDegrees - TakeoffRoute.RunwayHeading), Vector3.up)
                * Quaternion.AngleAxis(-(float)s.PitchDegrees, Vector3.right) * Quaternion.AngleAxis(-(float)s.BankDegrees, Vector3.forward);
            if (Shake > 0) aircraft.position += Random.insideUnitSphere * Shake;
        }

        void BuildWorld(Bounds hull, bool hideOthers)
        {
            fogOn = RenderSettings.fog; fogMode = RenderSettings.fogMode; fogStart = RenderSettings.fogStartDistance;
            fogEnd = RenderSettings.fogEndDistance; fogColour = RenderSettings.fogColor;
            if (view != null) { far = view.farClipPlane; clearFlags = view.clearFlags; background = view.backgroundColor; }

            var environment = rig.transform;
            var airfield = environment.Cast<Transform>().FirstOrDefault(t => t.name == "Airfield");
            var haze = environment.Cast<Transform>().Where(t => t.name.StartsWith("HorizonHaze", System.StringComparison.Ordinal)).ToList();
            var template = DetailMaterials.FindTemplate(rig) ?? DetailMaterials.FindTemplate(aircraft);
            var source = airfield != null ? FirstMaterial(airfield) : null;
            groundMaterial = source != null ? new Material(source) { name = "Cockpit ground" } : DetailMaterials.Lit(template, new Color(.35f, .42f, .27f), 1f, null, "Cockpit ground");
            if (source != null) Flatten(groundMaterial, source);

            ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Cockpit ground";
            Object.Destroy(ground.GetComponent<Collider>());
            ground.transform.position = new Vector3(hull.center.x, hull.min.y - GroundDrop, hull.center.z);
            ground.transform.localScale = new Vector3(GroundSize / 10f, 1, GroundSize / 10f);
            var renderer = ground.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = groundMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var hazeMaterial = haze.Select(FirstMaterial).FirstOrDefault(m => m != null);
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = FogStart; RenderSettings.fogEndDistance = FogEnd;
            RenderSettings.fogColor = hazeMaterial != null ? ColourOf(hazeMaterial) : new Color(.72f, .78f, .85f);
            if (view != null)
            {
                view.farClipPlane = FarClip;
                // The sky is the horizon's fog colour, not black: the ground's far edge melts into it.
                view.clearFlags = CameraClearFlags.SolidColor; view.backgroundColor = RenderSettings.fogColor;
            }
            foreach (var node in haze) { hidden.Add((node.gameObject, node.gameObject.activeSelf)); node.gameObject.SetActive(false); }
            // The room around a cockpit that stands in it as a library device; the rig may sit deeper inside the device.
            var device = hideOthers ? rig.GetComponentInParent<LibraryDeviceMarker>(true) : null;
            if (device != null && device.transform.parent != null)
                foreach (Transform child in device.transform.parent)
                {
                    if (child == device.transform) continue;
                    hidden.Add((child.gameObject, child.gameObject.activeSelf));
                    child.gameObject.SetActive(false);
                }
        }

        // The ground wears the airfield's average colour and no picture.
        static void Flatten(Material material, Material source)
        {
            var colour = ColourOf(source);
            foreach (var name in TextureProperties) if (material.HasProperty(name)) material.SetTexture(name, null);
            foreach (var name in ColourProperties) if (material.HasProperty(name)) material.SetColor(name, colour);
            if (material.HasProperty("_FlatColor")) material.SetColor("_FlatColor", colour);
        }

        // The texture's average, else the material's own colour.
        static Color ColourOf(Material material)
        {
            foreach (var name in TextureProperties)
                if (material.HasProperty(name) && material.GetTexture(name) is Texture texture) { var c = SceneForge.Average(texture); c.a = 1; return c; }
            foreach (var name in ColourProperties)
                if (material.HasProperty(name)) { var c = material.GetColor(name); c.a = 1; return c; }
            return new Color(.5f, .5f, .5f, 1);
        }

        static Material FirstMaterial(Transform node)
        {
            foreach (var renderer in node.GetComponentsInChildren<Renderer>(true))
                foreach (var material in renderer.sharedMaterials)
                    if (material != null) return material;
            return null;
        }

        static Bounds BoundsOf(Transform node)
        {
            var renderers = node.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return new Bounds(node.position, Vector3.zero);
            var bounds = renderers[0].bounds;
            foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
            return bounds;
        }
    }
}
