using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // A clickable part of a runtime-built device: the flowmeter and its knob, the hand-rub lever,
    // a waste container or the blood pressure cuff. Only training rooms add these, so the devices
    // in the main room stay display-only.
    public sealed class DeviceControl : MonoBehaviour
    {
        const float PressTime = .12f;
        public EquipmentAction Action { get; internal set; }
        Vector3 rest, inward;
        bool pressable;
        float pressedAt = -10;

        public static DeviceControl Find(Transform hit) => hit != null ? hit.GetComponentInParent<DeviceControl>() : null;

        internal void MakePressable(Vector3 inwardLocal) { rest = transform.localPosition; inward = inwardLocal; pressable = true; }
        public void Press() => pressedAt = Time.unscaledTime;

        void Update()
        {
            if (pressable) transform.localPosition = Time.unscaledTime - pressedAt < PressTime ? rest + inward : rest;
        }
    }

    // Small helpers for building device parts from rounded boxes, turned parts and printed labels.
    // Every mesh, material and texture goes into the owner's list, which destroys them.
    internal sealed class PartKit
    {
        public static readonly Quaternion AlongZ = Quaternion.Euler(90, 0, 0), AlongX = Quaternion.Euler(0, 0, 90);
        readonly Material template;
        readonly List<Object> owned;

        public PartKit(Material template, List<Object> owned) { this.template = template; this.owned = owned; }

        public Material Lit(Color colour, float roughness, string name) => DetailMaterials.Lit(template, colour, roughness, owned, name);
        public Material Clear(Color colour, float roughness, string name) => DetailMaterials.Clear(template, colour, roughness, owned, name);

        public Material Textured(Texture2D texture, string name)
        {
            owned.Add(texture);
            var material = DetailMaterials.Lit(template, Color.white, .6f, owned, name);
            if (material.HasProperty("baseColorTexture")) material.SetTexture("baseColorTexture", texture);
            else material.SetTexture("_BaseMap", texture);
            return material;
        }

        public Transform Group(string name, Transform parent, Vector3 position, Quaternion? rotation = null)
        {
            var group = new GameObject(name).transform;
            group.SetParent(parent, false);
            group.localPosition = position;
            group.localRotation = rotation ?? Quaternion.identity;
            return group;
        }

        public Transform Part(string name, Transform parent, Mesh mesh, Material material, Vector3 position, Quaternion? rotation = null, bool shadows = true)
        {
            var part = DetailMaterials.Part(name, parent, mesh, material, owned, shadows);
            part.localPosition = position;
            part.localRotation = rotation ?? Quaternion.identity;
            return part;
        }

        public Transform Box(string name, Transform parent, Vector3 size, float radius, Material material, Vector3 position, Quaternion? rotation = null) =>
            Part(name, parent, ProceduralMesh.RoundedBox(size, radius), material, position, rotation);

        // A cylinder along the part's local Y axis, centred on its position.
        public Transform Cylinder(string name, Transform parent, float radius, float length, Material material, Vector3 position, Quaternion? rotation = null, int sides = 24)
        {
            float h = length * .5f;
            return Part(name, parent, ProceduralMesh.Lathe(new[] { new Vector2(0, -h), new Vector2(radius, -h), new Vector2(radius, -h),
                new Vector2(radius, h), new Vector2(radius, h), new Vector2(0, h) }, sides), material, position, rotation);
        }

        public Transform Sphere(string name, Transform parent, float radius, Material material, Vector3 position)
        {
            var profile = new List<Vector2>();
            for (int i = 0; i <= 10; i++) { float a = Mathf.PI * i / 10; profile.Add(new Vector2(Mathf.Sin(a) * radius, -Mathf.Cos(a) * radius)); }
            return Part(name, parent, ProceduralMesh.Lathe(profile, 16), material, position);
        }

        // A printed label on a flat quad facing local +Z, readable from the front.
        public Transform Text(string name, Transform parent, string text, float height, Color32 background, Color32 ink, Vector3 position, int scale = 4)
        {
            var texture = EquipmentDisplay.Label(text, background, ink, scale);
            float width = height * texture.width / texture.height;
            return Part(name, parent, Quad(width, height), Textured(texture, name), position, null, false);
        }

        // A quad facing local +Z. Texture u runs toward the viewer's right (local −X) and v upward.
        public static Mesh Quad(float width, float height)
        {
            float w = width * .5f, h = height * .5f;
            var mesh = new Mesh { name = "Label quad" };
            mesh.SetVertices(new List<Vector3> { new Vector3(w, -h, 0), new Vector3(-w, -h, 0), new Vector3(-w, h, 0), new Vector3(w, h, 0) });
            mesh.SetNormals(new List<Vector3> { Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward });
            mesh.SetUVs(0, new List<Vector2> { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) });
            mesh.SetTriangles(new[] { 0, 3, 2, 0, 2, 1 }, 0);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            return mesh;
        }

        public static Mesh Tube(IList<Vector3> points, float radius, int sides = 10) => ProceduralMesh.Tube(ProceduralMesh.Curve(points, 8), radius, sides);

        // A generous, invisible collider along a thin tube, so cables are easy to click.
        public void TubeCollider(Transform part, IList<Vector3> points, float radius)
        {
            var mesh = ProceduralMesh.Tube(ProceduralMesh.Curve(points, 4), radius, 8);
            owned.Add(mesh);
            part.gameObject.AddComponent<MeshCollider>().sharedMesh = mesh;
        }
    }

    // A device built at runtime. The rig calls Step every frame to move it toward the session state.
    public abstract class EquipmentVisual : MonoBehaviour
    {
        protected readonly List<Object> owned = new List<Object>();
        protected bool Practice { get; private set; }
        protected bool Initialized { get; private set; }

        internal void Build(Material template, bool practice)
        {
            Practice = practice;
            Build(new PartKit(template, owned));
        }

        public void Step(EquipmentState state, float dt)
        {
            if (state == null) return;
            Animate(state, Mathf.Max(0, dt));
            Initialized = true;
        }

        internal abstract void Build(PartKit kit);
        protected abstract void Animate(EquipmentState state, float dt);

        protected DeviceControl Control(Transform part, EquipmentAction action)
        {
            if (!Practice) return null;
            var control = part.gameObject.AddComponent<DeviceControl>();
            control.Action = action;
            return control;
        }

        protected static float Smooth(float dt, float rate) => 1 - Mathf.Exp(-rate * dt);

        protected virtual void OnDestroy()
        {
            foreach (var item in owned.Distinct()) if (item != null) Destroy(item);
            owned.Clear();
        }
    }

    // A wall-mounted hand-rub dispenser, shared by the room dispensers and the training stand.
    // Origin on the wall, front toward local +Z.
    internal sealed class Dispenser
    {
        public Transform Root, Lever, Body;
        Transform drop;
        Vector3 leverRest, dropStart;
        float pumpedAt = -10;

        public static Dispenser Build(PartKit kit, Transform parent, string name, string leverName, Vector3 position, Quaternion rotation)
        {
            var d = new Dispenser { Root = kit.Group(name, parent, position, rotation) };
            var white = kit.Lit(new Color(.93f, .94f, .93f), .4f, "Dispenser housing");
            var grey = kit.Lit(new Color(.58f, .63f, .67f), .45f, "Dispenser lever");
            var dark = kit.Lit(new Color(.16f, .17f, .18f), .5f, "Dispenser nozzle");
            kit.Box("Dispenser back plate", d.Root, new Vector3(.115f, .36f, .01f), .004f, white, new Vector3(0, -.045f, .005f));
            d.Body = kit.Box("Dispenser body", d.Root, new Vector3(.105f, .21f, .07f), .014f, white, new Vector3(0, .02f, .045f));
            kit.Box("Dispenser gel window", d.Root, new Vector3(.05f, .07f, .004f), .008f, kit.Lit(new Color(.55f, .78f, .9f), .15f, "Dispenser window"), new Vector3(0, .075f, .081f));
            kit.Text("Dispenser label", d.Root, "HAND RUB", .011f, new Color32(238, 241, 240, 255), new Color32(18, 112, 122, 255), new Vector3(0, .022f, .0805f));
            d.Lever = kit.Box(leverName, d.Root, new Vector3(.085f, .045f, .02f), .008f, grey, new Vector3(0, -.055f, .088f));
            d.leverRest = d.Lever.localPosition;
            kit.Part("Dispenser nozzle", d.Root, ProceduralMesh.Lathe(new[] { new Vector2(0, -.012f), new Vector2(.004f, -.012f), new Vector2(.007f, 0), new Vector2(0, 0) }, 16),
                dark, new Vector3(0, -.085f, .05f));
            kit.Box("Dispenser drip tray", d.Root, new Vector3(.09f, .012f, .06f), .004f, grey, new Vector3(0, -.19f, .04f));
            d.dropStart = new Vector3(0, -.1f, .05f);
            d.drop = kit.Sphere("Hand rub drop", d.Root, .0045f, kit.Lit(new Color(.82f, .93f, .97f), .1f, "Hand rub gel"), d.dropStart);
            d.drop.gameObject.SetActive(false);
            return d;
        }

        public void Pump() => pumpedAt = Time.unscaledTime;

        public void Tick()
        {
            float t = Time.unscaledTime - pumpedAt;
            Lever.localPosition = t < .25f ? leverRest + Vector3.back * .01f : leverRest;
            bool falling = t >= .12f && t < .45f;
            if (drop.gameObject.activeSelf != falling) drop.gameObject.SetActive(falling);
            if (falling) { float f = t - .12f; drop.localPosition = dropStart + Vector3.down * Mathf.Min(.075f, 4.9f * f * f); }
        }
    }

    // Wall oxygen outlet with a ball-type flowmeter, a holder below it and a nasal cannula.
    public sealed class OxygenVisual : EquipmentVisual
    {
        const float BallBottom = .045f, BallTop = .165f, ScaleCentre = .105f, ScaleHeight = .14f;
        static readonly Vector3 Parked = new Vector3(0, -.32f, -.1f);
        Transform flowmeter, ball, knob;
        GameObject coil, line;
        float flow = -1;

        internal override void Build(PartKit kit)
        {
            var node = transform;
            var white = kit.Lit(new Color(.93f, .94f, .93f), .45f, "Outlet housing");
            var chrome = kit.Lit(new Color(.8f, .82f, .84f), .18f, "Flowmeter chrome");
            var green = kit.Lit(new Color(.08f, .55f, .3f), .4f, "Oxygen green");
            var dark = kit.Lit(new Color(.18f, .19f, .2f), .5f, "Flowmeter dark");
            var cannula = kit.Lit(new Color(.74f, .9f, .82f), .3f, "Nasal cannula");

            // The outlet: the room's own socket is hidden and rebuilt here with an oxygen marking.
            if (Practice) kit.Box("Bedhead services section", node, new Vector3(.36f, .24f, .115f), .01f, white, new Vector3(0, 0, -.0965f));
            kit.Box("Oxygen outlet socket", node, new Vector3(.13f, .13f, .025f), .01f, white, new Vector3(0, 0, -.022f));
            kit.Cylinder("Oxygen outlet ring", node, .03f, .004f, green, new Vector3(0, 0, -.008f), PartKit.AlongZ);
            kit.Cylinder("Oxygen outlet port", node, .022f, .012f, dark, new Vector3(0, 0, -.003f), PartKit.AlongZ);
            kit.Text("Oxygen outlet label", node, "O2", .018f, new Color32(20, 140, 76, 255), new Color32(255, 255, 255, 255), new Vector3(.042f, -.045f, -.0088f));

            // Holder on the wall below the outlet, used while the flowmeter is not plugged in.
            kit.Box("Flowmeter holder plate", node, new Vector3(.07f, .07f, .01f), .004f, chrome, new Vector3(0, -.34f, -.149f));
            kit.Box("Flowmeter holder arm", node, new Vector3(.014f, .01f, .11f), .003f, chrome, new Vector3(0, -.353f, -.092f));
            kit.Box("Flowmeter holder cradle", node, new Vector3(.075f, .008f, .05f), .003f, chrome, new Vector3(0, -.353f, -.04f));

            flowmeter = kit.Group("NR_Oxygen_Flowmeter", node, Vector3.zero);
            Control(flowmeter, EquipmentAction.ToggleFlowmeter);
            kit.Cylinder("Flowmeter probe", flowmeter, .009f, .026f, chrome, new Vector3(0, 0, .017f), PartKit.AlongZ);
            kit.Cylinder("Flowmeter nut", flowmeter, .015f, .012f, chrome, new Vector3(0, 0, .032f), PartKit.AlongZ, 6);
            kit.Box("Flowmeter body", flowmeter, new Vector3(.07f, .05f, .045f), .01f, chrome, new Vector3(0, 0, .06f));
            kit.Cylinder("Flowmeter collar", flowmeter, .021f, .012f, chrome, new Vector3(0, .03f, .06f));
            kit.Cylinder("Flowmeter cap", flowmeter, .021f, .014f, chrome, new Vector3(0, .178f, .06f));
            kit.Part("Flowmeter scale", flowmeter, PartKit.Quad(.024f, ScaleHeight), kit.Textured(Scale(), "Flowmeter scale"), new Vector3(0, ScaleCentre, .047f), null, false);
            ball = kit.Sphere("Flowmeter ball", flowmeter, .0062f, kit.Lit(new Color(.95f, .95f, .93f), .25f, "Flowmeter ball"), new Vector3(0, BallBottom, .061f));
            var tube = kit.Cylinder("NR_Oxygen_Tube", flowmeter, .018f, .15f, kit.Clear(new Color(.86f, .95f, 1f, .28f), .05f, "Flowmeter tube"), new Vector3(0, .1f, .06f));
            Control(tube, EquipmentAction.CheckFlow);
            kit.Part("Flowmeter nipple", flowmeter, ProceduralMesh.Lathe(new[] { new Vector2(0, -.028f), new Vector2(.0028f, -.028f), new Vector2(.0048f, -.021f),
                new Vector2(.003f, -.019f), new Vector2(.0048f, -.012f), new Vector2(.0034f, -.01f), new Vector2(.006f, 0), new Vector2(0, 0) }, 16),
                chrome, new Vector3(0, -.025f, .06f));

            // Knob on the front with − and + keys beside it: + opens the flow, − closes it.
            knob = kit.Group("NR_Oxygen_Knob", flowmeter, new Vector3(0, 0, .0825f));
            kit.Cylinder("Flow knob", knob, .015f, .014f, green, new Vector3(0, 0, .007f), PartKit.AlongZ, 20);
            kit.Box("Flow knob pointer", knob, new Vector3(.0035f, .011f, .002f), .001f, white, new Vector3(0, .008f, .0145f));
            Control(knob, EquipmentAction.IncreaseFlow);
            foreach (var (label, x, action) in new[] { ("+", -.027f, EquipmentAction.IncreaseFlow), ("-", .027f, EquipmentAction.DecreaseFlow) })
            {
                var key = kit.Box(label == "+" ? "Flow up key" : "Flow down key", flowmeter, new Vector3(.015f, .015f, .006f), .003f, dark, new Vector3(x, 0, .0855f));
                kit.Text("Key symbol", key, label, .0095f, new Color32(46, 48, 50, 255), new Color32(245, 247, 247, 255), new Vector3(0, 0, .0031f), 3);
                Control(key, action)?.MakePressable(Vector3.back * .002f);
            }

            // The nasal cannula: coiled on a hook beside the outlet, or connected to the nipple.
            kit.Box("Cannula hook", node, new Vector3(.012f, .012f, .03f), .003f, chrome, new Vector3(.19f, .075f, -.024f));
            var coilGroup = kit.Group("Cannula coil", node, new Vector3(.19f, .0f, -.022f));
            var path = new List<Vector3>();
            for (int i = 0; i <= 72; i++)
            {
                float a = Mathf.PI * .5f + i / 24f * Mathf.PI * 2, r = .062f - .004f * i / 24f;
                path.Add(new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, .0025f * i / 24f));
            }
            path.Add(path[path.Count - 1] + new Vector3(.01f, -.06f, .004f));
            path.Add(path[path.Count - 1] + new Vector3(.006f, -.05f, .002f));
            kit.Part("Cannula tubing", coilGroup, ProceduralMesh.Tube(path, .0028f, 8), cannula, Vector3.zero);
            kit.Box("Cannula prongs", coilGroup, new Vector3(.03f, .012f, .01f), .004f, cannula, path[path.Count - 1] + Vector3.down * .006f);
            coil = coilGroup.gameObject;
            if (Practice) { coil.AddComponent<BoxCollider>().size = new Vector3(.16f, .2f, .04f); Control(coilGroup, EquipmentAction.ToggleCannula); }

            var drape = new List<Vector3> { new Vector3(0, -.053f, .06f), new Vector3(0, -.1f, .066f), new Vector3(.012f, -.21f, .09f),
                new Vector3(.045f, -.36f, .15f), new Vector3(.1f, -.46f, .22f), new Vector3(.16f, -.49f, .27f), new Vector3(.2f, -.47f, .3f) };
            var lineGroup = kit.Group("Cannula connected", node, Vector3.zero);
            var tubing = kit.Part("Cannula line", lineGroup, PartKit.Tube(drape, .0028f), cannula, Vector3.zero);
            kit.Box("Cannula prongs", lineGroup, new Vector3(.03f, .012f, .01f), .004f, cannula, drape[drape.Count - 1] + new Vector3(.012f, 0, .004f));
            line = lineGroup.gameObject;
            if (Practice) { kit.TubeCollider(tubing, drape, .014f); Control(lineGroup, EquipmentAction.ToggleCannula); }
            line.SetActive(false);
        }

        // Printed flow scale behind the ball: a tick for every litre, numbered.
        static Texture2D Scale()
        {
            const int w = 96, h = 560;
            var data = new Color32[w * h];
            for (int i = 0; i < data.Length; i++) data[i] = new Color32(236, 240, 240, 255);
            var ink = new Color32(28, 40, 46, 255);
            for (int f = 0; f <= EquipmentSession.MaximumFlow; f++)
            {
                float y = BallY(f);
                int row = Mathf.RoundToInt((ScaleCentre + ScaleHeight * .5f - y) / ScaleHeight * h);
                int length = f % 5 == 0 ? 34 : 22;
                for (int r = row - 1; r <= row + 1; r++) for (int x = 4; x < 4 + length; x++) if (r >= 0 && r < h) data[(h - 1 - r) * w + x] = ink;
                EquipmentDisplay.DrawText(data, w, h, f.ToString(), 42, row - 10, 3, ink);
            }
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = "Flowmeter scale", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            texture.SetPixels32(data);
            texture.Apply(true, true);
            return texture;
        }

        static float BallY(float litres) => BallBottom + (BallTop - BallBottom) * litres / EquipmentSession.MaximumFlow;

        protected override void Animate(EquipmentState s, float dt)
        {
            var target = s.FlowmeterConnected ? Vector3.zero : Parked;
            flowmeter.localPosition = Initialized ? Vector3.Lerp(flowmeter.localPosition, target, Smooth(dt, 9)) : target;
            if (line.activeSelf != s.CannulaConnected) line.SetActive(s.CannulaConnected);
            if (coil.activeSelf == s.CannulaConnected) coil.SetActive(!s.CannulaConnected);
            flow = Initialized ? Mathf.MoveTowards(flow, s.FlowLitresPerMinute, dt * 8) : s.FlowLitresPerMinute;
            // The ball floats at the set flow, bobbing slightly while gas flows.
            float bob = s.FlowmeterConnected && s.FlowLitresPerMinute > 0 ? Mathf.Sin(Time.unscaledTime * 9) * .0012f : 0;
            ball.localPosition = new Vector3(0, BallY(s.FlowmeterConnected ? flow : 0) + bob, .061f);
            knob.localRotation = Quaternion.Euler(0, 0, -flow / EquipmentSession.MaximumFlow * 300);
        }
    }

    // The hand-rub dispenser at the hand hygiene station: the lever moves and a drop falls per dose.
    public sealed class HandRubVisual : EquipmentVisual
    {
        Dispenser dispenser;
        int doses = -1;

        internal override void Build(PartKit kit)
        {
            dispenser = Dispenser.Build(kit, transform, "Hand-rub dispenser", "NR_HandRub_Lever", Vector3.zero, Quaternion.identity);
            Control(dispenser.Lever, EquipmentAction.DispenseHandRub);
            Control(dispenser.Body, EquipmentAction.DispenseHandRub);
        }

        protected override void Animate(EquipmentState s, float dt)
        {
            if (Initialized && s.HandRubDoses > doses) dispenser.Pump();
            doses = s.HandRubDoses;
            dispenser.Tick();
        }
    }

    // A decorative second dispenser at the bedside. It belongs to no equipment and has no controls.
    public sealed class DecorativeDispenser : MonoBehaviour
    {
        readonly List<Object> owned = new List<Object>();
        internal static void Create(Transform parent, Material template, Vector3 position)
        {
            var holder = new GameObject("Bedside hand rub").AddComponent<DecorativeDispenser>();
            holder.transform.SetParent(parent, false);
            Dispenser.Build(new PartKit(template, holder.owned), holder.transform, "Bedside hand-rub dispenser", "Bedside hand-rub lever", position, Quaternion.identity);
        }
        void OnDestroy() { foreach (var item in owned.Distinct()) if (item != null) Destroy(item); }
    }

    // Three containers side by side: general waste (black), medical waste (red) and a sharps
    // container (yellow) on a stand. A lid opens briefly whenever an item goes into its container.
    public sealed class WasteVisual : EquipmentVisual
    {
        public const float Spacing = .42f;
        sealed class Bin
        {
            public WasteBin Kind;
            public Transform Root, Lid;
            public Quaternion Closed, Open;
            public float OpenedAt = -10;
            public float Mouth;
        }
        readonly List<Bin> bins = new List<Bin>();
        int sorted = -1, round = -1;

        public Transform BinRoot(WasteBin kind) => bins.FirstOrDefault(b => b.Kind == kind)?.Root;
        // The opening of a container, where a dropped item goes in.
        public Vector3 Mouth(WasteBin kind) { var b = bins.First(x => x.Kind == kind); return b.Root.TransformPoint(new Vector3(0, b.Mouth, 0)); }
        public void Open(WasteBin kind) { var b = bins.FirstOrDefault(x => x.Kind == kind); if (b != null) b.OpenedAt = Time.unscaledTime; }

        internal override void Build(PartKit kit)
        {
            PedalBin(kit, WasteBin.General, "NR_Waste_General", Spacing, new Color(.14f, .14f, .15f), "GENERAL", new Color32(40, 40, 42, 255), new Color32(240, 240, 240, 255));
            PedalBin(kit, WasteBin.Medical, "NR_Waste_Medical", 0, new Color(.72f, .1f, .1f), "MEDICAL", new Color32(178, 26, 26, 255), new Color32(255, 255, 255, 255));
            Sharps(kit, -Spacing);
        }

        void PedalBin(PartKit kit, WasteBin kind, string name, float x, Color colour, string text, Color32 labelBack, Color32 labelInk)
        {
            var root = kit.Group(name, transform, new Vector3(x, 0, 0));
            var body = kit.Lit(colour, .5f, name + " body");
            var dark = kit.Lit(new Color(.1f, .1f, .11f), .6f, "Bin pedal");
            kit.Box("Bin body", root, new Vector3(.32f, .47f, .3f), .03f, body, new Vector3(0, .255f, 0));
            kit.Box("Bin base", root, new Vector3(.33f, .03f, .31f), .01f, dark, new Vector3(0, .015f, 0));
            kit.Box("Bin pedal", root, new Vector3(.12f, .018f, .06f), .006f, dark, new Vector3(0, .03f, .17f));
            var lid = kit.Group("Bin lid hinge", root, new Vector3(0, .49f, -.15f));
            kit.Box("Bin lid", lid, new Vector3(.33f, .026f, .31f), .012f, body, new Vector3(0, .013f, .153f));
            kit.Text("Bin label", root, text, .03f, labelBack, labelInk, new Vector3(0, .36f, .1505f));
            Control(root, WasteItems.ActionFor(kind));
            bins.Add(new Bin { Kind = kind, Root = root, Lid = lid, Closed = Quaternion.identity, Open = Quaternion.Euler(-68, 0, 0), Mouth = .52f });
        }

        void Sharps(PartKit kit, float x)
        {
            var root = kit.Group("NR_Waste_Sharps", transform, new Vector3(x, 0, 0));
            var metal = kit.Lit(new Color(.72f, .74f, .76f), .3f, "Sharps stand");
            var yellow = kit.Lit(new Color(.96f, .78f, .1f), .45f, "Sharps container");
            var lidColour = kit.Lit(new Color(.85f, .3f, .08f), .45f, "Sharps lid");
            kit.Cylinder("Sharps stand base", root, .15f, .025f, metal, new Vector3(0, .0125f, 0), null, 28);
            kit.Cylinder("Sharps stand pole", root, .016f, .52f, metal, new Vector3(0, .285f, 0));
            kit.Box("Sharps bracket", root, new Vector3(.24f, .012f, .18f), .004f, metal, new Vector3(0, .55f, 0));
            kit.Box("Sharps container", root, new Vector3(.24f, .26f, .18f), .02f, yellow, new Vector3(0, .686f, 0));
            kit.Box("Sharps top", root, new Vector3(.25f, .03f, .19f), .01f, lidColour, new Vector3(0, .83f, 0));
            var flap = kit.Group("Sharps flap hinge", root, new Vector3(0, .846f, -.03f));
            kit.Box("Sharps flap", flap, new Vector3(.13f, .008f, .07f), .003f, lidColour, new Vector3(0, .004f, .035f));
            kit.Box("Sharps fill line", root, new Vector3(.2f, .006f, .002f), .001f, kit.Lit(new Color(.12f, .12f, .12f), .5f, "Sharps fill line"), new Vector3(0, .77f, .0905f));
            kit.Text("Sharps label", root, "SHARPS", .028f, new Color32(246, 200, 26, 255), new Color32(20, 20, 20, 255), new Vector3(0, .69f, .0905f));
            Control(root, EquipmentAction.DisposeSharps);
            bins.Add(new Bin { Kind = WasteBin.Sharps, Root = root, Lid = flap, Closed = Quaternion.identity, Open = Quaternion.Euler(-75, 0, 0), Mouth = .86f });
        }

        protected override void Animate(EquipmentState s, float dt)
        {
            // An item went in: open the container it went into (the item that was on the tray).
            if (Initialized && s.WasteRound == round)
                for (int i = sorted; i < s.WasteSorted; i++)
                    if (WasteItems.At(s, i) is WasteItem item) Open(item.Bin);
            sorted = s.WasteSorted; round = s.WasteRound;
            foreach (var b in bins)
            {
                var goal = Time.unscaledTime - b.OpenedAt < .9f ? b.Open : b.Closed;
                b.Lid.localRotation = Initialized ? Quaternion.RotateTowards(b.Lid.localRotation, goal, 320 * dt) : goal;
            }
        }
    }

    // A wall blood pressure unit with a screen, a start key, a hose and a cuff in a basket. In the
    // training room the cuff can be wrapped around the training arm.
    public sealed class BloodPressureVisual : EquipmentVisual
    {
        static readonly Vector3 HoseStart = new Vector3(.05f, -.05f, .045f);
        PartKit kit;
        Material cuffMaterial, hoseMaterial;
        GameObject storedCuff, storedHose, wrapped, wrappedHose;
        Transform cuffBand;
        int measurements = -1;
        float measuredAt = -100;

        internal override void Build(PartKit parts)
        {
            kit = parts;
            var node = transform;
            var housing = kit.Lit(new Color(.92f, .93f, .93f), .42f, "BP housing");
            var plate = kit.Lit(new Color(.78f, .81f, .83f), .45f, "BP wall plate");
            var dark = kit.Lit(new Color(.1f, .12f, .13f), .4f, "BP bezel");
            var chrome = kit.Lit(new Color(.76f, .78f, .8f), .25f, "BP basket");
            cuffMaterial = kit.Lit(new Color(.13f, .22f, .42f), .8f, "BP cuff");
            hoseMaterial = kit.Lit(new Color(.2f, .21f, .22f), .55f, "BP hose");

            kit.Box("BP wall plate", node, new Vector3(.26f, .2f, .012f), .006f, plate, new Vector3(0, .03f, .006f));
            kit.Box("BP body", node, new Vector3(.22f, .16f, .075f), .014f, housing, new Vector3(0, .03f, .0495f));
            kit.Box("BP screen bezel", node, new Vector3(.18f, .105f, .004f), .006f, dark, new Vector3(0, .052f, .087f));
            kit.Part("NR_BloodPressure_Display", node, PartKit.Quad(.164f, .1025f), dark, new Vector3(0, .052f, .0895f), null, false);
            var start = kit.Cylinder("BP start key", node, .013f, .008f, kit.Lit(new Color(.12f, .62f, .32f), .4f, "BP start key"), new Vector3(-.065f, -.022f, .088f), PartKit.AlongZ, 20);
            Control(start, EquipmentAction.StartMeasurement)?.MakePressable(Vector3.back * .003f);
            kit.Text("BP start label", node, "START", .009f, new Color32(234, 236, 236, 255), new Color32(30, 40, 44, 255), new Vector3(-.03f, -.022f, .0872f));
            kit.Text("BP brand label", node, "AUTO BP", .009f, new Color32(234, 236, 236, 255), new Color32(18, 112, 122, 255), new Vector3(.055f, -.022f, .0872f));

            // Wire basket on the wall with the cuff stored in it.
            var basket = kit.Group("BP cuff basket", node, new Vector3(.19f, -.19f, 0));
            kit.Box("Basket back", basket, new Vector3(.13f, .09f, .006f), .002f, chrome, new Vector3(0, .045f, .006f));
            kit.Box("Basket bottom", basket, new Vector3(.13f, .006f, .08f), .002f, chrome, new Vector3(0, 0, .045f));
            kit.Box("Basket front", basket, new Vector3(.13f, .032f, .006f), .002f, chrome, new Vector3(0, .016f, .085f));
            foreach (float side in new[] { -1f, 1f })
                kit.Box("Basket side", basket, new Vector3(.006f, .032f, .08f), .002f, chrome, new Vector3(side * .065f, .016f, .045f));
            // Clicking the basket takes the cuff out, or puts it back.
            Control(basket, EquipmentAction.ToggleCuff);
            var stored = kit.Group("BP cuff stored", node, new Vector3(.19f, -.127f, .045f));
            kit.Box("Rolled cuff", stored, new Vector3(.11f, .055f, .06f), .024f, cuffMaterial, Vector3.zero);
            storedCuff = stored.gameObject;
            Control(stored, EquipmentAction.ToggleCuff);
            storedHose = kit.Part("BP hose stored", node, PartKit.Tube(new[] { HoseStart, new Vector3(.07f, -.09f, .07f), new Vector3(.12f, -.12f, .08f),
                new Vector3(.16f, -.11f, .07f), new Vector3(.19f, -.1f, .05f) }, .0035f), hoseMaterial, Vector3.zero).gameObject;
        }

        // The training room places a cuff band around the arm and routes the hose to it.
        internal void PlaceArm(Vector3 worldCentre, Vector3 worldAxis, float armRadius)
        {
            if (wrapped != null) return;
            var centre = transform.InverseTransformPoint(worldCentre);
            var axis = transform.InverseTransformDirection(worldAxis).normalized;
            var group = kit.Group("BP cuff on arm", transform, centre, Quaternion.FromToRotation(Vector3.up, axis));
            float r = armRadius + .012f, h = .065f;
            cuffBand = kit.Part("Cuff band", group, ProceduralMesh.Lathe(new[] { new Vector2(armRadius, -h), new Vector2(r, -h), new Vector2(r + .004f, -h + .01f),
                new Vector2(r + .004f, h - .01f), new Vector2(r, h), new Vector2(armRadius, h) }, 28), cuffMaterial, Vector3.zero);
            var top = centre + Vector3.up * (r + .004f);
            wrappedHose = kit.Part("BP hose on arm", transform, PartKit.Tube(new[] { HoseStart, new Vector3(.04f, -.15f, .07f),
                Vector3.Lerp(HoseStart, top, .6f) + new Vector3(0, -.05f, .08f), top + Vector3.up * .04f, top }, .0035f), hoseMaterial, Vector3.zero).gameObject;
            wrapped = group.gameObject;
            if (Practice)
            {
                group.gameObject.AddComponent<MeshCollider>().sharedMesh = cuffBand.GetComponent<MeshFilter>().sharedMesh;
                Control(group, EquipmentAction.ToggleCuff);
            }
            wrapped.SetActive(false);
            wrappedHose.SetActive(false);
        }

        protected override void Animate(EquipmentState s, float dt)
        {
            bool onArm = s.CuffApplied && wrapped != null;
            if (storedCuff.activeSelf == onArm) storedCuff.SetActive(!onArm);
            if (storedHose.activeSelf == onArm) storedHose.SetActive(!onArm);
            if (wrapped != null && wrapped.activeSelf != onArm) { wrapped.SetActive(onArm); wrappedHose.SetActive(onArm); }
            if (Initialized && s.Measurements != measurements) measuredAt = Time.unscaledTime;
            measurements = s.Measurements;
            if (cuffBand != null)
            {
                // The cuff inflates, then slowly deflates while the unit measures.
                float t = (Time.unscaledTime - measuredAt) / EquipmentDisplay.MeasureSeconds;
                float swell = t < 0 || t > 1 ? 0 : t < .35f ? t / .35f : 1 - (t - .35f) / .65f;
                cuffBand.localScale = new Vector3(1 + .12f * swell, 1, 1 + .12f * swell);
            }
        }
    }

    // Builds the runtime devices that the room model does not contain. Positions are those of the
    // nursing skills room (Unity model space); the plain placeholder boxes they replace are hidden.
    public static class ProceduralEquipment
    {
        public static readonly string[] Kinds = { "oxygen", "hygiene", "waste", "bp" };
        public static bool WallMounted(string kind) => kind == "oxygen" || kind == "hygiene" || kind == "bp";

        public static void Ensure(Transform modelRoot, IEnumerable<EquipmentDefinition> definitions, bool practice)
        {
            var names = modelRoot.GetComponentsInChildren<Transform>(true).ToLookup(t => t.name, System.StringComparer.Ordinal);
            Transform Single(string name) { var found = names[name].Take(2).ToArray(); return found.Length == 1 ? found[0] : null; }
            Vector3 At(string anchor, Vector3 fallback) { var t = Single(anchor); return t != null ? modelRoot.InverseTransformPoint(t.position) : fallback; }
            void Hide(string name) { var t = Single(name); if (t != null) t.gameObject.SetActive(false); }
            var template = DetailMaterials.FindTemplate(modelRoot);
            bool handRub = false;
            foreach (var d in definitions)
            {
                // Library devices are built by LibraryDevices at their own placement.
                if (d == null || d.library != null || !Kinds.Contains(d.kind) || string.IsNullOrEmpty(d.nodeName) || names[d.nodeName].Any()) continue;
                Vector3 position; Quaternion rotation = Quaternion.identity;
                switch (d.kind)
                {
                    case "oxygen":
                        position = At("Service port.001", new Vector3(.65f, 1.42f, -3.496f));
                        Hide("Service port.001"); Hide("Service socket.001");
                        break;
                    case "hygiene":
                        position = At("Sanitizer dispenser", new Vector3(-2.48f, 1.32f, 1.45f)) + Vector3.back * .06f;
                        Hide("Sanitizer dispenser");
                        handRub = true;
                        break;
                    case "waste":
                        position = new Vector3(-3.05f, 0, 2.75f);
                        rotation = Quaternion.LookRotation(Vector3.right, Vector3.up);
                        Hide("Waste bin"); Hide("Waste bin lid");
                        break;
                    default:
                        position = new Vector3(1.45f, 1.85f, -3.65f);
                        break;
                }
                var node = new GameObject(d.nodeName).transform;
                node.SetParent(modelRoot, false);
                node.localPosition = position;
                node.localRotation = rotation;
                Build(d.kind, node, template, practice);
            }
            // Hand rub at the point of care too: a second dispenser on the wall beside the bed head.
            if (handRub && !practice) DecorativeDispenser.Create(modelRoot, template, new Vector3(-2.15f, 1.32f, -3.71f));
        }

        // Builds a runtime device on an empty node: its origin is on the wall (or the floor for the
        // waste containers) and its front faces local +Z.
        internal static EquipmentVisual Build(string kind, Transform node, Material template, bool practice)
        {
            EquipmentVisual visual = kind == "oxygen" ? node.gameObject.AddComponent<OxygenVisual>()
                : kind == "hygiene" ? node.gameObject.AddComponent<HandRubVisual>()
                : kind == "waste" ? (EquipmentVisual)node.gameObject.AddComponent<WasteVisual>()
                : node.gameObject.AddComponent<BloodPressureVisual>();
            visual.Build(template, practice);
            return visual;
        }
    }
}
