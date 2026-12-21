using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GLTFast;
using UnityEngine;
using UnityEngine.Rendering;
using WorkplaceStudio.Core;
using Object = UnityEngine.Object;

namespace WorkplaceStudio.Desktop
{
    public sealed class EquipmentPracticeScene : IDisposable
    {
        public GameObject Root { get; }
        public EquipmentRig Rig { get; }
        public Bounds Bounds { get; private set; }
        public InfusionSet InfusionSet { get; private set; }
        // Room-sized equipment (the bed) can be walked around like the main room.
        public bool Walkable => Rig.Definitions[0].kind == "bed";
        readonly Transform device;
        readonly List<Object> roomAssets = new List<Object>();

        public HandRubStand HandRubStand { get; private set; }
        public WasteTray WasteTray { get; private set; }
        internal Transform PikoAnchor { get; private set; }

        internal IEnumerable<Transform> HintTargets(PracticeHint hint)
        {
            IEnumerable<Transform> One(Transform target) => target != null ? new[] { target } : Array.Empty<Transform>();

            if (hint.Subject == PracticeHintSubject.Display)
                return One(Root.GetComponentInChildren<EquipmentDisplay>()?.transform);
            if (!(hint.Control is EquipmentAction action))
                return hint.Subject == PracticeHintSubject.WasteItem ? One(WasteTray?.Holder) : Array.Empty<Transform>();

            var definition = Rig.Definitions[0];
            Transform Part(string name) => Root.GetComponentsInChildren<Transform>().FirstOrDefault(part => part.name == name);

            switch (action)
            {
                case EquipmentAction.DispenseHandRub when HandRubStand != null:
                    return One(HandRubStand.transform.Find("Stand dispenser"));
                case EquipmentAction.SilenceAlarm: return One(device.GetComponentInChildren<EquipmentDisplay>()?.transform ??
                    Root.GetComponentInChildren<EquipmentDisplay>()?.transform);
                case EquipmentAction.ToggleDoor: return One(Part(definition.motionNode));
                case EquipmentAction.ToggleSet: return One(InfusionSet?.transform);
                case EquipmentAction.Call: return One(Part(definition.auxiliaryNode));
                case EquipmentAction.Acknowledge: return One(device);
                case EquipmentAction.ToggleRail: return One(Part(definition.auxiliaryNode));
                case EquipmentAction.RaiseBackrest:
                case EquipmentAction.LowerBackrest:
                    return device.GetComponentsInChildren<BedHandsetKey>().Where(key => key.Action == action).Select(key => key.transform);
                case EquipmentAction.IncreaseFlow: return One(Part("Flow up key"));
                case EquipmentAction.DecreaseFlow: return One(Part("Flow down key"));
                case EquipmentAction.ToggleCuff:
                    return One(Part(Rig.Session.Read(definition.id).CuffApplied ? "BP cuff on arm" : "BP cuff stored"));
            }

            if (Kind == "pump")
            {
                var role = action switch
                {
                    EquipmentAction.TogglePower => PumpKeyRole.Power,
                    EquipmentAction.ToggleRun => Rig.Session.Read(definition.id).Running ? PumpKeyRole.Pause : PumpKeyRole.Start,
                    EquipmentAction.IncreaseRate => PumpKeyRole.IncreaseRate,
                    EquipmentAction.DecreaseRate => PumpKeyRole.DecreaseRate,
                    _ => (PumpKeyRole?)null
                };
                return device.GetComponentsInChildren<PumpKey>().Where(key => key.Role == role).Select(key => key.transform);
            }
            if (Kind == "bed")
                return device.GetComponentsInChildren<BedControl>().Where(control => control.Action == action).Select(control => control.transform);
            return device.GetComponentsInChildren<DeviceControl>().Where(control => control.Action == action).Select(control => control.transform);
        }
        // Height of a wall-mounted device's lowest part above the room floor, and the wall behind it.
        readonly float mountHeight, deviceBack;
        bool propsAdded;

        EquipmentPracticeScene(GameObject root, EquipmentRig rig, Bounds bounds, Transform device, float mountHeight)
        {
            Root = root;
            Rig = rig;
            Bounds = bounds;
            this.device = device;
            this.mountHeight = mountHeight;
            deviceBack = bounds.min.z;
        }

        string Kind => Rig.Definitions[0].kind;
        bool WallMounted => ProceduralEquipment.WallMounted(Kind);
        // The floor of the training room: at the device's base, under the trolley table, or a
        // wall-mounted device's height below it.
        public float FloorY => OnTable ? -TableHeight : WallMounted ? -mountHeight : 0;
        // Tasks that start or end with hand hygiene get a hand-rub stand beside the device.
        bool NeedsHandRub => EquipmentPracticeGuide.For(Rig.Definitions[0])?.UsesHandRub == true;

        // Hands-on props placed relative to the viewer: the pump gets an infusion set on a tray to
        // its right, the waste containers a trolley with the item to sort, the blood pressure unit a
        // training arm, and hand-hygiene tasks a hand-rub stand on the left. Call before framing the
        // camera, as the props widen the bounds.
        internal void AddProps(Vector3 towardViewer)
        {
            if (propsAdded) return;
            propsAdded = true;
            var definition = Rig.Definitions[0];
            var template = DetailMaterials.FindTemplate(Root.transform);
            var bounds = Bounds;
            if (definition.kind == "pump")
            {
                InfusionSet = InfusionSet.Create(Root.transform, Rig, definition, device, Bounds, towardViewer, out var area);
                bounds.Encapsulate(area);
            }
            if (definition.kind == "waste" && device.GetComponent<WasteVisual>() is WasteVisual bins)
            {
                WasteTray = WasteTray.Create(Root.transform, Rig, definition, bins, template, out var area);
                bounds.Encapsulate(area);
            }
            if (definition.kind == "bp" && device.GetComponent<BloodPressureVisual>() is BloodPressureVisual unit)
                bounds.Encapsulate(TrainingArm.Create(Root.transform, template, roomAssets, unit, FloorY));
            standToViewer = towardViewer;
            standBounds = Bounds;
            Working = bounds;
            standTemplate = template;
            if (NeedsHandRub) bounds.Encapsulate(PlaceHandRubStand());
            Bounds = bounds;
        }

        Vector3 standToViewer;
        Bounds standBounds;
        // The device and the props used on it, without the hand-rub stand: what a close view must show large.
        internal Bounds Working { get; private set; }
        Material standTemplate;

        Bounds PlaceHandRubStand()
        {
            var toViewer = Vector3.ProjectOnPlane(standToViewer, Vector3.up);
            if (toViewer.sqrMagnitude < 1e-6f) toViewer = Vector3.back;
            toViewer.Normalize();
            var left = Vector3.Cross(Vector3.up, toViewer);
            float reach = Mathf.Abs(standBounds.extents.x * left.x) + Mathf.Abs(standBounds.extents.z * left.z);
            var point = new Vector3(standBounds.center.x, FloorY, standBounds.center.z) + left * (reach + (standBounds.size.magnitude < .9f ? .12f : .32f)) + toViewer * .12f;
            HandRubStand = HandRubStand.Create(Root.transform, standTemplate, point, toViewer, out var head);
            return head;
        }

        // An instructor added a hand-hygiene step to a task that had none: put the stand in the room now.
        internal void EnsureHandRubStand()
        {
            if (HandRubStand == null && propsAdded) PlaceHandRubStand();
        }

        internal static async Task<EquipmentPracticeScene> Create(Transform source, GltfImport importer,
            EquipmentDefinition definition, CancellationToken cancellation, string sceneModel = null)
        {
            var staging = new GameObject("Practice import");
            staging.SetActive(false);
            staging.transform.SetPositionAndRotation(source.position, source.rotation);
            staging.transform.localScale = source.lossyScale;
            var room = new GameObject("Equipment practice: " + definition.title);
            room.SetActive(false);
            try
            {
                if (definition.library != null)
                {
                    // A library device is built on its own, at its place in the room.
                    await LibraryDevices.Create(definition, staging.transform, DetailMaterials.FindTemplate(source), practice: true, cancellation, sceneModel);
                }
                else
                {
                    var instantiator = new GameObjectInstantiator(importer, staging.transform,
                        settings: new InstantiationSettings { Mask = ComponentType.Mesh });
                    if (!await importer.InstantiateMainSceneAsync(instantiator, cancellation))
                        throw new InvalidDataException("The practice equipment could not be loaded.");
                    cancellation.ThrowIfCancellationRequested();
                    ProceduralEquipment.Ensure(staging.transform, new[] { definition }, practice: true);
                }

                var nodes = staging.GetComponentsInChildren<Transform>(true).ToLookup(node => node.name, StringComparer.Ordinal);
                var parts = new Dictionary<string, Transform>(StringComparer.Ordinal);
                foreach (var name in new[] { definition.nodeName, definition.screenNode, definition.motionNode, definition.auxiliaryNode })
                {
                    if (string.IsNullOrEmpty(name) || parts.ContainsKey(name)) continue;
                    var matches = nodes[name].Take(2).ToArray();
                    if (matches.Length != 1) throw new InvalidDataException("Missing or ambiguous practice equipment part: " + name);
                    parts.Add(name, matches[0]);
                }
                var looseParts = parts.Values.Where(part => !parts.Values.Any(other => other != part && part.IsChildOf(other))).ToList();
                foreach (var part in looseParts) part.SetParent(room.transform, true);

                if (room.GetComponentsInChildren<MeshRenderer>(true).Length == 0) throw new InvalidDataException("The practice equipment has no visible model.");
                // Mesh bounds of the parts that are shown: renderer bounds are not reliable while the room is
                // inactive, and hidden parts (a disconnected cannula, a falling drop) must not widen the frame.
                Bounds? shown = null;
                foreach (var filter in room.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (filter.sharedMesh == null || filter.GetComponent<MeshRenderer>() == null) continue;
                    bool visible = true;
                    for (var t = filter.transform; t != null && t != room.transform; t = t.parent) visible &= t.gameObject.activeSelf;
                    if (!visible) continue;
                    var local = filter.sharedMesh.bounds;
                    for (int i = 0; i < 8; i++)
                    {
                        var corner = filter.transform.TransformPoint(local.center + Vector3.Scale(local.extents,
                            new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                        if (shown is Bounds b) { b.Encapsulate(corner); shown = b; } else shown = new Bounds(corner, Vector3.zero);
                    }
                }
                if (shown == null) throw new InvalidDataException("The practice equipment has no visible model.");
                var bounds = shown.Value;
                float mountHeight = Mathf.Max(0, bounds.min.y - source.position.y);
                room.transform.position = -new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
                bounds.center += room.transform.position;
                foreach (var mesh in room.GetComponentsInChildren<MeshFilter>(true))
                    if (mesh.sharedMesh != null) mesh.gameObject.AddComponent<MeshCollider>().sharedMesh = mesh.sharedMesh;

                var rig = EquipmentRig.Create(room, new List<EquipmentDefinition> { definition }, parts, practice: true);
                return new EquipmentPracticeScene(room, rig, bounds, parts[definition.nodeName], mountHeight);
            }
            catch
            {
                Object.Destroy(room);
                throw;
            }
            finally { Object.Destroy(staging); }
        }

        // Bench devices (pump, monitor) stand on a trolley table; the floor is lowered beneath it.
        bool OnTable => !Walkable && (Rig.Definitions[0].kind == "pump" || Rig.Definitions[0].kind == "monitor");
        const float TableHeight = .76f, TileSize = .6f;

        // The walls, floor and ceiling of the training room in world space, set by BuildRoom: Piko flies inside them.
        internal Bounds RoomBounds { get; private set; }

        internal void BuildRoom(Vector3 eye)
        {
            // Lit copies of the model's own material, so the room is shaded and receives shadows.
            var template = DetailMaterials.FindTemplate(Root.transform);
            Material SurfaceMaterial(string name, Color color, float roughness)
            {
                var material = DetailMaterials.Lit(template, color, roughness, null, name);
                roomAssets.Add(material);
                return material;
            }
            var shell = new GameObject("Training room shell").transform;
            shell.SetParent(Root.transform, false);
            shell.position = Vector3.zero;
            var floor = SurfaceMaterial("Training room floor", new Color(.66f, .7f, .71f), .5f);
            if (floor.HasProperty("baseColorFactor") && floor.HasProperty("baseColorTexture"))
            {
                var tiles = FloorTiles();
                roomAssets.Add(tiles);
                floor.SetTexture("baseColorTexture", tiles);
            }
            var walls = SurfaceMaterial("Training room walls", new Color(.86f, .88f, .87f), .9f);
            var endWall = SurfaceMaterial("Training room end walls", new Color(.74f, .8f, .82f), .9f);
            var ceiling = SurfaceMaterial("Training room ceiling", new Color(.93f, .94f, .94f), .95f);

            // Keep the framing camera inside the room even for a wide device or a narrow viewport.
            const float thickness = .08f;
            // A walkable room leaves space to walk around the device on every side.
            float minimum = Walkable ? 3.2f : 2.2f, clearance = Walkable ? 1.6f : .9f;
            float x = Mathf.Max(minimum, Bounds.extents.x + clearance, Mathf.Abs(eye.x) + .7f);
            float z = Mathf.Max(minimum, Bounds.extents.z + clearance, Mathf.Abs(eye.z) + .7f);
            float bottom = FloorY;
            float top = Mathf.Max(bottom + 2.7f, Bounds.max.y + .9f, eye.y + .7f);
            float height = top - bottom, middle = (top + bottom) * .5f;
            RoomBounds = new Bounds(new Vector3(0, middle, 0), new Vector3(2 * x, height, 2 * z));
            Transform Surface(string name, Vector3 position, Vector3 size, Material material)
            {
                var surface = GameObject.CreatePrimitive(PrimitiveType.Cube);
                surface.name = name;
                surface.transform.SetParent(shell, false);
                surface.transform.localPosition = position;
                surface.transform.localScale = size;
                // The walking body stands on the floor and is stopped by the walls.
                surface.GetComponent<Collider>().enabled = Walkable && name != "Ceiling";
                var renderer = surface.GetComponent<Renderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                return surface.transform;
            }
            var floorSurface = Surface("Floor", new Vector3(0, bottom - .5f * thickness, 0), new Vector3(2 * x, thickness, 2 * z), floor);
            // Repeat the tile texture every TileSize metres across the floor.
            var floorFilter = floorSurface.GetComponent<MeshFilter>();
            var floorMesh = Object.Instantiate(floorFilter.sharedMesh);
            var uv = floorMesh.uv;
            for (int i = 0; i < uv.Length; i++) uv[i] = Vector2.Scale(uv[i], new Vector2(2 * x / TileSize, 2 * z / TileSize));
            floorMesh.uv = uv;
            floorFilter.sharedMesh = floorMesh;
            roomAssets.Add(floorMesh);
            Surface("Ceiling", new Vector3(0, top, 0), new Vector3(2 * x, thickness, 2 * z), ceiling);
            Surface("Left wall", new Vector3(-x, middle, 0), new Vector3(thickness, height, 2 * z), walls);
            Surface("Right wall", new Vector3(x, middle, 0), new Vector3(thickness, height, 2 * z), walls);
            Surface("Front wall", new Vector3(0, middle, z), new Vector3(2 * x, height, thickness), endWall);
            Surface("Back wall", new Vector3(0, middle, -z), new Vector3(2 * x, height, thickness), endWall);
            if (Walkable)
            {
                var facing = Vector3.ProjectOnPlane(eye - standBounds.center, Vector3.up).normalized;
                var right = Vector3.Cross(facing, Vector3.up);
                // Place Piko just beyond the bed's side from the entry view, across from the hand-rub stand.
                float bedEdge = Vector3.Dot(new Vector3(Mathf.Abs(right.x), 0, Mathf.Abs(right.z)), standBounds.extents);
                var position = standBounds.center + right * (bedEdge + .6f) - facing * .6f;
                position.y = bottom + 1.05f;
                PikoAnchor = new GameObject("Piko training spot").transform;
                PikoAnchor.SetParent(Root.transform, false);
                PikoAnchor.SetPositionAndRotation(position, Quaternion.LookRotation(facing));
            }
            if (OnTable) BuildTable(template);
            if (WallMounted)
            {
                // The wall the device is mounted on: the teal headwall for bedhead devices, tiles at the wash station.
                var panel = new GameObject("Training room mounting wall").transform;
                panel.SetParent(Root.transform, false);
                panel.position = Vector3.zero; // room bounds are in world space, like the shell
                var colour = Kind == "hygiene" ? new Color(.84f, .88f, .88f) : new Color(.38f, .64f, .66f);
                var material = DetailMaterials.Lit(template, colour, .85f, roomAssets, "Mounting wall");
                var part = DetailMaterials.Part("Mounting wall", panel, ProceduralMesh.RoundedBox(new Vector3(2 * x - .02f, height, .04f), .005f), material, roomAssets, false);
                part.localPosition = new Vector3(0, middle, deviceBack - .02f);
            }
        }

        // A clinical trolley: laminate top, slim legs, a lower shelf and castors.
        void BuildTable(Material template)
        {
            var furniture = new GameObject("Training room furniture").transform;
            furniture.SetParent(Root.transform, false);
            var laminate = DetailMaterials.Lit(template, new Color(.9f, .91f, .9f), .45f, null, "Trolley top");
            var frame = DetailMaterials.Lit(template, new Color(.66f, .69f, .72f), .3f, null, "Trolley frame");
            var rubber = DetailMaterials.Lit(template, new Color(.12f, .13f, .14f), .8f, null, "Trolley castors");
            roomAssets.AddRange(new Object[] { laminate, frame, rubber });
            void Add(string name, Mesh mesh, Material material, Vector3 position, Quaternion? rotation = null)
            {
                var part = DetailMaterials.Part(name, furniture, mesh, material, roomAssets);
                part.position = position;
                part.rotation = rotation ?? Quaternion.identity;
            }
            const float topThickness = .028f, inset = .045f, castor = .035f;
            var size = new Vector3(Mathf.Max(.62f, Bounds.size.x + .22f), topThickness, Mathf.Max(.46f, Bounds.size.z + .22f));
            var centre = new Vector3(Bounds.center.x, -topThickness * .5f, Bounds.center.z);
            Add("Trolley top", ProceduralMesh.RoundedBox(size, .008f), laminate, centre);
            Add("Trolley shelf", ProceduralMesh.RoundedBox(new Vector3(size.x - .05f, .018f, size.z - .05f), .006f), laminate,
                new Vector3(centre.x, -TableHeight + .2f, centre.z));
            float legBottom = -TableHeight + castor * 2, legTop = -topThickness;
            foreach (float sx in new[] { -1f, 1f })
                foreach (float sz in new[] { -1f, 1f })
                {
                    var foot = new Vector3(centre.x + sx * (size.x * .5f - inset), 0, centre.z + sz * (size.z * .5f - inset));
                    Add("Trolley leg", ProceduralMesh.Lathe(new[] { new Vector2(0, legBottom), new Vector2(.016f, legBottom), new Vector2(.016f, legBottom),
                        new Vector2(.016f, legTop), new Vector2(.016f, legTop), new Vector2(0, legTop) }, 20), frame, foot);
                    Add("Trolley castor", ProceduralMesh.Lathe(new[] { new Vector2(0, -.011f), new Vector2(castor - .004f, -.011f),
                        new Vector2(castor, -.006f), new Vector2(castor, .006f), new Vector2(castor - .004f, .011f), new Vector2(0, .011f) }, 24),
                        rubber, foot + Vector3.up * (-TableHeight + castor), Quaternion.Euler(0, 0, 90));
                }
        }

        // A light vinyl floor tile with a darker joint, slightly mottled, repeated across the floor.
        static Texture2D FloorTiles()
        {
            const int size = 256, joint = 2;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "Training room floor tiles", wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear, anisoLevel = 8 };
            var random = new System.Random(7);
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    bool edge = x < joint || y < joint;
                    float shade = edge ? .8f : .97f + (float)(random.NextDouble() * .05 - .025);
                    if (!edge && random.NextDouble() < .015) shade -= .06f; // small fleck
                    byte value = (byte)Mathf.Clamp(Mathf.RoundToInt(shade * 255), 0, 255);
                    pixels[y * size + x] = new Color32(value, value, value, 255);
                }
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }

        public void Dispose()
        {
            // When the application closes, the room may already be gone.
            if (Root != null) { Root.SetActive(false); Object.Destroy(Root); }
            foreach (var asset in roomAssets) if (asset != null) Object.Destroy(asset);
        }
    }
}
