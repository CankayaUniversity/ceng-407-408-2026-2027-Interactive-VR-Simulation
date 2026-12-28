using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using WorkplaceStudio.Core;
using Object = UnityEngine.Object;
using Pose = WorkplaceStudio.Core.Pose;

namespace WorkplaceStudio.Desktop
{
    // What LibraryPlacer asks of the studio shell without taking DesktopBootstrap itself.
    internal interface ILibraryHost
    {
        bool CanPlace { get; }
        void BeginPlacing();
        Ray? PointerRay();
        void Message(string text);
        void Confirm(string title, string text, Action accepted);
        void Changed();
        void SelectDevice(string id);
        string ActiveArea { get; set; }
        void BindEquipmentUI();
        void ReopenSession();
        PikoLanguage Language { get; }
    }

    // Places library devices on the floor or a wall with a live ghost preview, and moves, turns or removes them.
    public sealed class LibraryPlacer : ISceneComponent
    {
        internal const float TurnStep = 15f;

        sealed class Placing
        {
            public LibraryDevice Item;
            // A device already in the room that is being moved, or null for a new one.
            public EquipmentDefinition Moving;
            // Name: what the hints call it. Mounts: where this one may go. Source: the library entry of a new model.
            public string Title, Sha256, Name;
            public DeviceMount Mounts;
            public LibraryItem Source;
            public Transform Ghost;
            public LibraryDeviceMarker Marker;
            public readonly Dictionary<Renderer, (Material[] Materials, ShadowCastingMode Shadows)> Looks =
                new Dictionary<Renderer, (Material[], ShadowCastingMode)>();
            public Material Allowed, Blocked;
            public bool ShowsAllowed = true;
            // The turn chosen for a floor device; a wall device faces out of its wall.
            public float Yaw;
            public Vector3 Point;
            public float PlacedYaw;
            public string Mount, Problem, ShownHint;
            public bool Ready;
            public readonly CancellationTokenSource Cancel = new CancellationTokenSource();
        }

        readonly ILibraryHost host;
        SceneContext context;
        Placing placing;

        internal LibraryPlacer(ILibraryHost host) => this.host = host ?? throw new ArgumentNullException(nameof(host));

        public bool Active => placing != null;
        internal bool Ready => placing?.Ready == true;
        internal bool GhostVisible => placing?.Ghost != null && placing.Ghost.gameObject.activeSelf;
        internal string Mount => placing?.Mount;
        internal string Problem => placing?.Problem;
        internal string HintText => placing?.ShownHint;

        public void Attach(SceneContext context) => this.context = context;

        public void Detach()
        {
            Cancel(null);
            context = null;
        }

        internal string LimitProblem(bool ownArea = true)
        {
            var project = context?.Project;
            if (project == null) return null;
            return project.equipment.Count >= 64 ? "A project can hold up to 64 devices." :
                project.editor.hotspots.Count >= 100 ? "A project can hold up to 100 information points. Remove one to add a device." :
                ownArea && project.editor.zones.Count >= 32 ? "A project can hold up to 32 areas. Remove one to add a device." : null;
        }

        public void Start(LibraryItem item)
        {
            if (item == null) return;
            var device = DeviceLibrary.Find(item.equipmentKind);
            if (device == null) { host.Message("The device library has no \"" + item.equipmentKind + "\"."); return; }
            Start(device, null, item.title?.In(host.Language), item.sha256, item);
        }

        public void Start(EquipmentDefinition moving)
        {
            if (moving == null) return;
            var item = DeviceLibrary.Find(moving.library);
            if (item == null) return;
            Start(item, moving, moving.title, moving.librarySha256);
        }

        internal void Start(LibraryDevice item)
        {
            if (item == null) return;
            Start(item, null, null, null);
        }

        async void Start(LibraryDevice item, EquipmentDefinition moving, string title, string sha256, LibraryItem source = null) =>
            await Begin(item, moving, title, sha256, source);

        // Puts a library model in the room without a ghost: a model made while the user went on working goes where they
        // were looking. The ray is in the room's own space. Null: it could not be placed now.
        public async Task<EquipmentDefinition> PlaceAt(LibraryItem item, Ray roomRay)
        {
            var device = DeviceLibrary.Find(item?.equipmentKind);
            if (device == null || Active || !host.CanPlace || context?.Scene?.Root == null) return null;
            if (!(Spot(roomRay, item.mount) is (Vector3 point, float yaw, string mount))) return null;
            await Begin(device, null, item.title?.In(host.Language), item.sha256, item);
            var p = placing;
            if (p == null || !p.Ready || p.Source != item) return null;
            p.Point = point; p.PlacedYaw = yaw; p.Mount = mount;
            var equipment = context.Project.equipment; int before = equipment.Count;
            Commit();
            return equipment.Count > before ? equipment[equipment.Count - 1] : null;
        }

        // Where a thing goes when somebody looks along a ray: on the wall or the table they look at, else on the floor in front of it.
        internal (Vector3 Point, float Yaw, string Mount)? Spot(Ray roomRay, DeviceMount mount)
        {
            var room = context?.Scene?.Root?.transform;
            if (room == null) return null;
            const int mask = ~((1 << 30) | (1 << 31));
            var origin = room.TransformPoint(roomRay.origin); var direction = room.TransformDirection(roomRay.direction).normalized;
            bool found = Physics.Raycast(origin, direction, out var hit, 12f, mask, QueryTriggerInteraction.Ignore);
            var normal = found ? room.InverseTransformDirection(hit.normal).normalized : Vector3.zero;
            float back = Mathf.Round(Mathf.Atan2(-roomRay.direction.x, -roomRay.direction.z) * Mathf.Rad2Deg / 90f) * 90f;
            if (found && mount != DeviceMount.Floor && Mathf.Abs(normal.y) < .35f)
                return (room.InverseTransformPoint(hit.point) + normal * .004f, Mathf.Atan2(normal.x, normal.z) * Mathf.Rad2Deg, DevicePlacement.Wall);
            if (mount == DeviceMount.Wall) return null;
            if (found && normal.y > .7f && hit.transform.GetComponentInParent<EquipmentTarget>() == null) return (room.InverseTransformPoint(hit.point), back, DevicePlacement.Floor);
            // Another placed thing is no table: this one goes on the floor on the viewer's side of it.
            if (found && hit.transform.GetComponentInParent<EquipmentTarget>() != null)
                hit.point -= Vector3.ProjectOnPlane(direction, Vector3.up).normalized * .6f;
            var above = found ? hit.point + hit.normal * .5f + Vector3.up * .1f : origin + direction * 2f;
            return Physics.Raycast(above, Vector3.down, out var floor, 12f, mask, QueryTriggerInteraction.Ignore)
                ? (room.InverseTransformPoint(floor.point), back, DevicePlacement.Floor) : ((Vector3, float, string)?)null;
        }

        bool Plain(string equipmentId) => context?.Project?.equipment.Any(e => e.id == equipmentId && e.kind == DeviceLibrary.ModelKind) == true;

        async Task Begin(LibraryDevice item, EquipmentDefinition moving, string title, string sha256, LibraryItem source)
        {
            bool plain = item.Kind == DeviceLibrary.ModelKind;
            Cancel(null);
            var current = context;
            var environment = current?.Scene;
            var project = current?.Project;
            var navigation = current?.Navigation;
            if (current == null || !host.CanPlace || environment == null || project == null) return;
            if (moving == null && LimitProblem(!plain) is string limit) { host.Message(limit); return; }
            if (moving == null && item.Kind == CockpitChecklist.Kind &&
                (environment.Cockpit != null || project.equipment.Any(d => d.kind == CockpitChecklist.Kind || d.id == CockpitChecklist.EquipmentId)))
            { host.Message("A scene can hold one cockpit."); return; }
            host.BeginPlacing();
            var p = new Placing
            {
                Item = item, Moving = moving, Title = title, Sha256 = sha256, Source = source, Name = plain && !string.IsNullOrWhiteSpace(title) ? title : item.Title,
                Mounts = !plain ? item.Mount : source?.mount ?? (moving?.placement?.mount == DevicePlacement.Wall ? DeviceMount.Wall : DeviceMount.Floor),
            };
            placing = p;
            var room = environment.Root.transform;
            var template = DetailMaterials.FindTemplate(room);
            var shownTitle = !string.IsNullOrWhiteSpace(title) ? title : item.Title;
            Hint(p, "Loading the " + shownTitle.ToLowerInvariant() + "…");
            Transform ghost;
            try { ghost = await LibraryDevices.Build(item.Kind, room, template, false, p.Cancel.Token, sha256, environment.ModelFile); }
            catch (OperationCanceledException) { return; }
            catch (Exception error)
            {
                if (placing == p) Cancel("Could not load the device: " + error.Message);
                return;
            }
            if (placing != p || context != current || environment.Root == null || ghost == null || ghost.parent != room)
            {
                if (ghost != null) Discard(ghost.gameObject);
                return;
            }
            ghost.name = "Device preview";
            ghost.gameObject.SetActive(false);
            p.Ghost = ghost;
            p.Marker = ghost.GetComponent<LibraryDeviceMarker>();
            p.Allowed = DetailMaterials.Clear(template, new Color(.36f, .62f, 1f, .42f), .4f, null, "Device preview");
            p.Blocked = DetailMaterials.Clear(template, new Color(1f, .36f, .36f, .42f), .4f, null, "Device preview (not here)");
            foreach (var renderer in ghost.GetComponentsInChildren<Renderer>(true))
            {
                p.Looks[renderer] = (renderer.sharedMaterials, renderer.shadowCastingMode);
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
            ShowGhost(p, true, force: true);
            if (moving != null)
            {
                p.Yaw = LibraryDevices.UnityYaw(moving.placement.yawDegrees);
                if (environment.Nodes.TryGetValue(moving.nodeName, out var currentNode)) currentNode.gameObject.SetActive(false);
            }
            else if (navigation != null)
            {
                // A floor device starts facing the instructor, square to the room.
                var toViewer = -room.InverseTransformDirection(navigation.View.transform.forward);
                p.Yaw = Mathf.Round(Mathf.Atan2(toViewer.x, toViewer.z) * Mathf.Rad2Deg / 90f) * 90f;
            }
            p.Ready = true;
            Hint(p, "Move over the " + (p.Mounts == DeviceMount.Wall ? "wall" : p.Mounts == DeviceMount.Floor ? "floor" : "floor, a table or a wall") +
                " and click to place · Q/E or mouse wheel: turn · Esc: cancel");
        }

        void ShowGhost(Placing p, bool allowed, bool force = false)
        {
            if (!force && p.ShowsAllowed == allowed) return;
            p.ShowsAllowed = allowed;
            var material = allowed ? p.Allowed : p.Blocked;
            foreach (var renderer in p.Looks.Keys)
                if (renderer != null) renderer.sharedMaterials = Enumerable.Repeat(material, renderer.sharedMaterials.Length).ToArray();
        }

        public void Turn(float degrees)
        {
            var p = placing;
            if (p == null || !p.Ready) return;
            if (p.Mount == DevicePlacement.Wall) { host.Message("A wall device faces out from its wall."); return; }
            p.Yaw = Mathf.Repeat(p.Yaw + degrees, 360f);
        }

        public void Turn(EquipmentDefinition device, float degrees)
        {
            var current = context;
            var environment = current?.Scene;
            if (device == null || current == null || environment == null || !environment.Nodes.TryGetValue(device.nodeName, out var node)) return;
            device.placement.yawDegrees = LibraryDevices.StoredYaw(LibraryDevices.UnityYaw(device.placement.yawDegrees) + degrees);
            node.GetComponent<LibraryDeviceMarker>().Place(device.placement);
            FollowDevice(current, device, node, reframe: false);
            host.Changed();
        }

        // Called every frame: the preview follows the mouse (or the crosshair while walking).
        public void Update()
        {
            var p = placing;
            if (p == null) return;
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame) { Cancel("Device placement cancelled."); return; }
            if (!p.Ready || p.Ghost == null) return;
            var ray = host.PointerRay();
            if (ray == null) { p.Ghost.gameObject.SetActive(false); p.Mount = null; return; }
            if (keyboard != null)
            {
                if (keyboard.qKey.wasPressedThisFrame) Turn(-TurnStep);
                if (keyboard.eKey.wasPressedThisFrame) Turn(TurnStep);
            }
            Aim(p, ray.Value);
            if (context?.Navigation?.Captured == true && Mouse.current?.leftButton.wasPressedThisFrame == true) Commit();
        }

        void Aim(Placing p, Ray ray)
        {
            var environment = context?.Scene;
            if (environment == null) return;
            var room = environment.Root.transform;
            p.Mount = null;
            if (!Physics.Raycast(ray, out var hit, 60f, ~((1 << 30) | (1 << 31)), QueryTriggerInteraction.Ignore) || !hit.transform.IsChildOf(room))
            {
                p.Ghost.gameObject.SetActive(false);
                Hint(p, "Point at the floor or a wall of the room.");
                return;
            }
            var normal = room.InverseTransformDirection(hit.normal).normalized;
            string mount = normal.y > .7f ? DevicePlacement.Floor : Mathf.Abs(normal.y) < .35f ? DevicePlacement.Wall : null;
            var point = room.InverseTransformPoint(hit.point);
            float yaw = p.Yaw;
            if (mount == DevicePlacement.Wall)
            {
                yaw = Mathf.Atan2(normal.x, normal.z) * Mathf.Rad2Deg;
                point += normal * .004f;
            }
            string problem = null;
            var other = hit.transform.GetComponentInParent<EquipmentTarget>();
            if (other != null && !Plain(other.EquipmentId) && (p.Moving == null || other.EquipmentId != p.Moving.id)) problem = "That is another device. Choose a free spot.";
            else if (mount == null) problem = "This surface is sloped. Choose the floor, a table or a wall.";
            else if (p.Mounts != DeviceMount.FloorOrWall && (p.Mounts == DeviceMount.Wall) != (mount == DevicePlacement.Wall))
                problem = "The " + p.Name.ToLowerInvariant() + (p.Mounts == DeviceMount.Wall ? " mounts on a wall." : " stands on the floor.");
            p.Marker.Place(point, yaw, mount ?? DevicePlacement.Floor);
            p.Ghost.gameObject.SetActive(true);
            p.Point = point; p.PlacedYaw = yaw; p.Mount = problem == null ? mount : null; p.Problem = problem;
            ShowGhost(p, problem == null);
            Hint(p, problem ?? "Click to place the " + p.Name.ToLowerInvariant() +
                (mount == DevicePlacement.Floor ? " · Q/E or mouse wheel: turn" : "") + " · Esc: cancel");
        }

        void Hint(Placing p, string text)
        {
            if (p.ShownHint == text) return;
            p.ShownHint = text;
            host.Message(text);
        }

        public void Commit()
        {
            var p = placing;
            var current = context;
            var environment = current?.Scene;
            var project = current?.Project;
            if (p == null || !p.Ready || p.Ghost == null || environment == null || project == null) return;
            if (p.Mount == null) { host.Message(p.Problem ?? "Point at the floor or a wall of the room."); return; }
            var placement = new DevicePlacement { position = Coordinates.ToSource(p.Point), yawDegrees = LibraryDevices.StoredYaw(p.PlacedYaw), mount = p.Mount };
            if (p.Moving != null)
            {
                var moved = p.Moving;
                Cancel(null); // shows the device again
                if (!environment.Nodes.TryGetValue(moved.nodeName, out var node)) return;
                moved.placement = placement;
                node.GetComponent<LibraryDeviceMarker>().Place(placement);
                FollowDevice(current, moved, node, reframe: true);
                host.SelectDevice(moved.id);
                host.Changed();
                host.Message(moved.title + " moved. Use Save to keep the change.");
                return;
            }
            bool plain = p.Item.Kind == DeviceLibrary.ModelKind;
            if (LimitProblem(!plain) is string limit) { Cancel(limit); return; }

            // The preview becomes the device: its own materials back, colliders, and its equipment.
            var device = p.Ghost; p.Ghost = null;
            foreach (var pair in p.Looks)
                if (pair.Key != null) { pair.Key.sharedMaterials = pair.Value.Materials; pair.Key.shadowCastingMode = pair.Value.Shadows; }
            Cancel(null);
            var definition = DeviceLibrary.Create(p.Item, project.equipment, placement, p.Title, p.Sha256);
            device.name = definition.nodeName;
            var marker = device.GetComponent<LibraryDeviceMarker>();
            marker.EquipmentId = definition.id;
            marker.Place(placement);
            device.gameObject.SetActive(true);
            foreach (var filter in device.GetComponentsInChildren<MeshFilter>(true))
                if (filter.sharedMesh != null && filter.sharedMesh.isReadable) filter.gameObject.AddComponent<MeshCollider>().sharedMesh = filter.sharedMesh;
            project.equipment.Add(definition);
            environment.AddNode(device);
            try
            {
                if (environment.Equipment == null)
                {
                    environment.Equipment = EquipmentRig.Create(environment.Root, project.equipment, environment.Nodes);
                    host.BindEquipmentUI();
                }
                else environment.Equipment.Add(definition, device);
            }
            catch (Exception error)
            {
                project.equipment.Remove(definition);
                environment.RemoveNode(definition.nodeName);
                Discard(device.gameObject);
                host.Message("Could not add the device: " + error.Message);
                return;
            }
            // Reopening the session detaches this component; keep using `current` for the device's new view and hotspot.
            if (definition.kind == CockpitChecklist.Kind) host.ReopenSession();

            // Its own saved view and hotspot, so the device opens its training room from the room.
            // A plain model has no training room, so its point explains it and stays in the area the user is in.
            Area area = null;
            if (!plain)
            {
                area = new Area { id = Guid.NewGuid().ToString("N"), title = definition.title, environmentId = project.environmentId, camera = DeviceView(current, device) };
                project.editor.zones.Add(area);
            }
            var about = p.Source?.description;
            var spot = new Hotspot
            {
                id = Guid.NewGuid().ToString("N"), title = definition.title, zoneId = area?.id ?? host.ActiveArea, targetNode = definition.nodeName,
                description = plain ? about?.en ?? about?.tr ?? "" : p.Item.Description, descriptionTr = plain && about?.en != null ? about.tr : null,
            };
            project.editor.hotspots.Add(spot);
            FollowDevice(current, definition, device, reframe: false);
            if (area != null) host.ActiveArea = area.id;
            host.SelectDevice(definition.id);
            host.Changed();
            host.Message(definition.title + (plain ? " added with an information point. Use Save to keep it." : " added with its own area and information point. Use Save to keep it."));
        }

        // A view from the instructor's current eye to the middle of the device.
        static Pose DeviceView(SceneContext current, Transform device)
        {
            var bounds = LibraryDevices.MeshBounds(device, device) ?? new Bounds();
            var view = current.Navigation?.View;
            var eye = view != null ? view.transform.position : device.position + device.forward * 1.5f;
            var middle = device.TransformPoint(bounds.center);
            if ((middle - eye).sqrMagnitude < .04f) eye = middle + device.forward * 1.5f;
            return new Pose { position = Coordinates.ToSource(eye), target = Coordinates.ToSource(middle), fovDegrees = Mathf.Clamp(view != null ? view.fieldOfView : 60f, 30, 80) };
        }

        // Keeps the device's hotspots on top of it, and (after a move) its own saved view on it.
        static void FollowDevice(SceneContext current, EquipmentDefinition definition, Transform device, bool reframe)
        {
            var bounds = LibraryDevices.MeshBounds(device, device) ?? new Bounds();
            var top = new Vector3(bounds.center.x, bounds.max.y + .03f, bounds.center.z);
            var room = current.Scene.Root.transform;
            var spots = current.Project.editor.hotspots.Where(s => s.targetNode == definition.nodeName).ToList();
            foreach (var spot in spots)
            {
                if (spot.targetPosition == null || !reframe) spot.targetPosition = Coordinates.ToSource(top);
                spot.position = Coordinates.ToSource(room.InverseTransformPoint(device.TransformPoint(Coordinates.ToUnity(spot.targetPosition))));
            }
            if (!reframe) return;
            foreach (var area in DeviceAreas(current, definition, spots)) area.camera = DeviceView(current, device);
        }

        // Saved views that only show this device's hotspots.
        static List<Area> DeviceAreas(SceneContext current, EquipmentDefinition definition, List<Hotspot> spots) => current.Project.editor.zones
            .Where(a => spots.Any(s => s.zoneId == a.id) &&
                current.Project.editor.hotspots.Where(s => s.zoneId == a.id).All(s => s.targetNode == definition.nodeName) &&
                !current.Project.editor.zones.Any(child => child.parentZoneId == a.id))
            .ToList();

        public void Cancel(string message)
        {
            var p = placing;
            if (p == null) return;
            placing = null;
            p.Cancel.Cancel();
            var environment = context?.Scene;
            if (p.Moving != null && environment != null && environment.Nodes.TryGetValue(p.Moving.nodeName, out var node) && node != null)
                node.gameObject.SetActive(true);
            if (p.Ghost != null) Discard(p.Ghost.gameObject);
            if (p.Allowed != null) Discard(p.Allowed);
            if (p.Blocked != null) Discard(p.Blocked);
            if (message != null) host.Message(message);
        }

        public void Remove(EquipmentDefinition d)
        {
            var current = context;
            var environment = current?.Scene;
            var project = current?.Project;
            if (d == null || current == null || environment == null || project == null) return;
            var spots = project.editor.hotspots.Where(s => s.targetNode == d.nodeName).ToList();
            var areas = DeviceAreas(current, d, spots);
            // The trainings with steps on the device or on its hotspots lose those steps (a training left empty goes).
            var targets = spots.Select(s => s.id).Append(d.id).ToList();
            var trainings = targets.SelectMany(id => TrainingTargets.Using(project, id)).Distinct()
                .Select(t => t.title?.In(host.Language)).ToList();
            string text = d.title + " is taken out of the room with its " + (spots.Count == 1 ? "information point" : spots.Count + " information points") +
                (areas.Count > 0 ? " and area" : "") +
                (trainings.Count > 0 ? ". Their steps are removed from " + (trainings.Count == 1 ? "the training " : "these trainings: ") + string.Join(", ", trainings.Select(t => "\u201c" + t + "\u201d")) : "") +
                ". Its edited practice task goes with it. Nothing is written to disk until you save.";
            host.Confirm("Remove " + d.title + "?", text, () =>
            {
                if (context != current) return;
                Cancel(null);
                foreach (var spot in spots) project.editor.hotspots.Remove(spot);
                foreach (var area in areas) { AreaHierarchy.Remove(project.editor, area.id); if (host.ActiveArea == area.id) host.ActiveArea = area.parentZoneId; }
                foreach (var id in targets) TrainingTargets.Remove(project, id);
                // Legacy lessons still held in memory from a formatVersion 1 file must not point at the removed bed.
                project.bedTrainings.RemoveAll(l => l.equipmentId == d.id);
                project.bedExams.RemoveAll(l => l.equipmentId == d.id);
                project.equipment.Remove(d);
                environment.Equipment?.Remove(d.id);
                if (environment.Nodes.TryGetValue(d.nodeName, out var node))
                {
                    environment.RemoveNode(d.nodeName);
                    node.gameObject.SetActive(false);
                    node.SetParent(null);
                    Discard(node.gameObject);
                }
                if (d.kind == CockpitChecklist.Kind)
                {
                    environment.Cockpit = null;
                    host.ReopenSession();
                }
                host.SelectDevice(null);
                host.Changed();
                host.Message(d.title + " removed. Use Save to keep the change.");
            });
        }

        static void Discard(Object thing)
        {
            if (thing == null) return;
            if (Application.isPlaying) Object.Destroy(thing); else Object.DestroyImmediate(thing);
        }
    }
}
