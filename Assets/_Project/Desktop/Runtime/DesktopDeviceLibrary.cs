using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;
using Pose = WorkplaceStudio.Core.Pose;

namespace WorkplaceStudio.Desktop
{
    // The device library in the editor. The instructor picks a device, a see-through copy follows the
    // mouse on the floor or a wall, and a click places it. The new device gets its own saved view and
    // hotspot, so it opens its training room like the room's own devices. Library devices can later
    // be moved, turned or removed.
    public sealed partial class DesktopBootstrap
    {
        const float DeviceTurnStep = 15f;

        sealed class DevicePlacing
        {
            public LibraryDevice Item;
            // A device already in the room that is being moved, or null for a new one.
            public EquipmentDefinition Moving;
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
        DevicePlacing devicePlacing;
        Vector2? stagePointer;

        void RegisterDeviceLibraryInput()
        {
            stage.RegisterCallback<PointerMoveEvent>(evt => stagePointer = evt.position, TrickleDown.TrickleDown);
            stage.RegisterCallback<PointerLeaveEvent>(_ => stagePointer = null);
            stage.RegisterCallback<WheelEvent>(evt =>
            {
                if (devicePlacing == null || Mathf.Approximately(evt.delta.y, 0)) return;
                TurnPlacedDevice(Mathf.Sign(evt.delta.y) * DeviceTurnStep);
                evt.StopPropagation();
            });
        }

        string DeviceLimitProblem() =>
            project.equipment.Count >= 64 ? "A project can hold up to 64 devices." :
            project.editor.hotspots.Count >= 100 ? "A project can hold up to 100 hotspots. Remove one to add a device." :
            project.editor.zones.Count >= 32 ? "A project can hold up to 32 saved views. Remove one to add a device." : null;

        void ShowDeviceLibrary()
        {
            if (!editing || busy || environment == null || equipmentPractice != null) return;
            CancelDevicePlacing(null);
            placing = false; selectedEquipment = null;
            navigation.ReleasePointer();
            if (modal != null) root.Remove(modal);
            modal = Box("modal-overlay");
            var card = Box("modal-card"); card.AddToClassList("library-card");
            card.Add(Label("DEVICE LIBRARY", "eyebrow"));
            card.Add(Label("Add a device", "panel-title"));
            card.Add(Label("Choose a device, then click the floor or a wall to place it. Each device brings its training room, task editor and controls.", "description"));
            string limit = DeviceLimitProblem();
            if (limit != null) card.Add(Label(limit, "hotspot-form-error"));
            var grid = Box("library-grid"); card.Add(grid);
            foreach (var item in DeviceLibrary.All)
            {
                var tile = new Button(() => { root.Remove(modal); modal = null; StartDevicePlacing(item, null); });
                tile.AddToClassList("library-item");
                tile.name = "library-" + item.Kind;
                tile.Add(Label(item.Badge, "library-badge"));
                tile.Add(Label(item.Title, "library-title"));
                tile.Add(Label(item.MountText, "library-mount"));
                tile.Add(Label(item.Description, "library-description"));
                int count = project.equipment.Count(d => d.kind == item.Kind);
                if (count > 0) tile.Add(Label(count == 1 ? "1 in this room" : count + " in this room", "library-count"));
                tile.SetEnabled(limit == null);
                grid.Add(tile);
            }
            card.Add(Button("Cancel", () => { root.Remove(modal); modal = null; }));
            modal.Add(card); root.Add(modal);
        }

        async void StartDevicePlacing(LibraryDevice item, EquipmentDefinition moving)
        {
            CancelDevicePlacing(null);
            if (!editing || busy || environment == null) return;
            if (moving == null && DeviceLimitProblem() is string limit) { Message(limit); return; }
            navigationRevision++; navigation.CancelMove(); placing = false;
            var p = new DevicePlacing { Item = item, Moving = moving };
            devicePlacing = p;
            var room = environment.Root.transform;
            var template = DetailMaterials.FindTemplate(room);
            Message("Loading the " + item.Title.ToLowerInvariant() + "…");
            Transform ghost;
            try { ghost = await LibraryDevices.Build(item.Kind, room, template, false, p.Cancel.Token); }
            catch (OperationCanceledException) { return; }
            catch (Exception error)
            {
                if (devicePlacing == p) CancelDevicePlacing("Could not load the device: " + error.Message);
                return;
            }
            if (devicePlacing != p || destroyed || environment == null || ghost == null || ghost.parent != room)
            {
                if (ghost != null) Destroy(ghost.gameObject);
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
                if (environment.Nodes.TryGetValue(moving.nodeName, out var current)) current.gameObject.SetActive(false);
            }
            else
            {
                // A floor device starts facing the instructor, square to the room.
                var toViewer = -room.InverseTransformDirection(navigation.View.transform.forward);
                p.Yaw = Mathf.Round(Mathf.Atan2(toViewer.x, toViewer.z) * Mathf.Rad2Deg / 90f) * 90f;
            }
            p.Ready = true;
            Message("Move over the " + (item.Mount == DeviceMount.Wall ? "wall" : item.Mount == DeviceMount.Floor ? "floor" : "floor, a table or a wall") +
                " and click to place · Q/E or mouse wheel: turn · Esc: cancel");
        }

        void ShowGhost(DevicePlacing p, bool allowed, bool force = false)
        {
            if (!force && p.ShowsAllowed == allowed) return;
            p.ShowsAllowed = allowed;
            var material = allowed ? p.Allowed : p.Blocked;
            foreach (var renderer in p.Looks.Keys)
                if (renderer != null) renderer.sharedMaterials = Enumerable.Repeat(material, renderer.sharedMaterials.Length).ToArray();
        }

        void TurnPlacedDevice(float degrees)
        {
            var p = devicePlacing;
            if (p == null || !p.Ready) return;
            if (p.Mount == DevicePlacement.Wall) { Message("A wall device faces out from its wall."); return; }
            p.Yaw = Mathf.Repeat(p.Yaw + degrees, 360f);
        }

        // Called every frame: the preview follows the mouse (or the crosshair while walking).
        void UpdateDevicePlacing()
        {
            var p = devicePlacing;
            if (p == null) return;
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame) { CancelDevicePlacing("Device placement cancelled."); return; }
            if (!p.Ready || p.Ghost == null || modal != null) return;
            if (keyboard != null)
            {
                if (keyboard.qKey.wasPressedThisFrame) TurnPlacedDevice(-DeviceTurnStep);
                if (keyboard.eKey.wasPressedThisFrame) TurnPlacedDevice(DeviceTurnStep);
            }
            Ray? ray = navigation.Captured ? navigation.View.ViewportPointToRay(new Vector3(.5f, .5f))
                : stagePointer is Vector2 at ? StageRay(at) : (Ray?)null;
            if (ray == null) { p.Ghost.gameObject.SetActive(false); p.Mount = null; return; }
            AimDevice(p, ray.Value);
            if (navigation.Captured && Mouse.current?.leftButton.wasPressedThisFrame == true) CommitDevicePlacing();
        }

        void AimDevice(DevicePlacing p, Ray ray)
        {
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
            if (other != null && (p.Moving == null || other.EquipmentId != p.Moving.id)) problem = "That is another device. Choose a free spot.";
            else if (mount == null) problem = "This surface is sloped. Choose the floor, a table or a wall.";
            else if (!p.Item.Allows(mount)) problem = "The " + p.Item.Title.ToLowerInvariant() + (p.Item.Mount == DeviceMount.Wall ? " mounts on a wall." : " stands on the floor.");
            p.Marker.Place(point, yaw, mount ?? DevicePlacement.Floor);
            p.Ghost.gameObject.SetActive(true);
            p.Point = point; p.PlacedYaw = yaw; p.Mount = problem == null ? mount : null; p.Problem = problem;
            ShowGhost(p, problem == null);
            Hint(p, problem ?? "Click to place the " + p.Item.Title.ToLowerInvariant() +
                (mount == DevicePlacement.Floor ? " · Q/E or mouse wheel: turn" : "") + " · Esc: cancel");
        }

        void Hint(DevicePlacing p, string text)
        {
            if (p.ShownHint == text) return;
            p.ShownHint = text;
            Message(text);
        }

        void CommitDevicePlacing()
        {
            var p = devicePlacing;
            if (p == null || !p.Ready || p.Ghost == null || environment == null) return;
            if (p.Mount == null) { Message(p.Problem ?? "Point at the floor or a wall of the room."); return; }
            var room = environment.Root.transform;
            var placement = new DevicePlacement { position = Coordinates.ToSource(p.Point), yawDegrees = LibraryDevices.StoredYaw(p.PlacedYaw), mount = p.Mount };
            if (p.Moving != null)
            {
                var moved = p.Moving;
                CancelDevicePlacing(null); // shows the device again
                if (!environment.Nodes.TryGetValue(moved.nodeName, out var node)) return;
                moved.placement = placement;
                node.GetComponent<LibraryDeviceMarker>().Place(placement);
                FollowDevice(moved, node, reframe: true);
                selectedEquipment = moved.id; selectedHotspot = selectedArea = null;
                Changed();
                Message(moved.title + " moved. Use Save to keep the change.");
                return;
            }
            if (DeviceLimitProblem() is string limit) { CancelDevicePlacing(limit); return; }

            // The preview becomes the device: its own materials back, colliders, and its equipment.
            var device = p.Ghost; p.Ghost = null;
            foreach (var pair in p.Looks)
                if (pair.Key != null) { pair.Key.sharedMaterials = pair.Value.Materials; pair.Key.shadowCastingMode = pair.Value.Shadows; }
            CancelDevicePlacing(null);
            var definition = DeviceLibrary.Create(p.Item, project.equipment, placement);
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
                    BindEquipmentUI();
                }
                else environment.Equipment.Add(definition, device);
            }
            catch (Exception error)
            {
                project.equipment.Remove(definition);
                environment.RemoveNode(definition.nodeName);
                Destroy(device.gameObject);
                Message("Could not add the device: " + error.Message);
                return;
            }

            // Its own saved view and hotspot, so the device opens its training room from the room.
            var area = new Area { id = Guid.NewGuid().ToString("N"), title = definition.title, environmentId = project.environmentId, camera = DeviceView(device) };
            project.editor.zones.Add(area);
            var spot = new Hotspot { id = Guid.NewGuid().ToString("N"), title = definition.title, description = p.Item.Description, zoneId = area.id, targetNode = definition.nodeName };
            project.editor.hotspots.Add(spot);
            FollowDevice(definition, device, reframe: false);
            activeArea = area.id;
            selectedEquipment = definition.id; selectedHotspot = selectedArea = null;
            Changed();
            Message(definition.title + " added with its own view and hotspot. Use Save to keep it.");
        }

        // A view from the instructor's current eye to the middle of the device.
        Pose DeviceView(Transform device)
        {
            var bounds = LibraryDevices.MeshBounds(device, device) ?? new Bounds();
            var eye = navigation.View.transform.position;
            var middle = device.TransformPoint(bounds.center);
            if ((middle - eye).sqrMagnitude < .04f) eye = middle + device.forward * 1.5f;
            return new Pose { position = Coordinates.ToSource(eye), target = Coordinates.ToSource(middle), fovDegrees = Mathf.Clamp(navigation.View.fieldOfView, 30, 80) };
        }

        // Keeps the device's hotspots on top of it, and (after a move) its own saved view on it.
        void FollowDevice(EquipmentDefinition definition, Transform device, bool reframe)
        {
            var bounds = LibraryDevices.MeshBounds(device, device) ?? new Bounds();
            var top = new Vector3(bounds.center.x, bounds.max.y + .03f, bounds.center.z);
            var room = environment.Root.transform;
            var spots = project.editor.hotspots.Where(s => s.targetNode == definition.nodeName).ToList();
            foreach (var spot in spots)
            {
                if (spot.targetPosition == null || !reframe) spot.targetPosition = Coordinates.ToSource(top);
                spot.position = Coordinates.ToSource(room.InverseTransformPoint(device.TransformPoint(Coordinates.ToUnity(spot.targetPosition))));
            }
            if (!reframe) return;
            foreach (var area in DeviceAreas(definition, spots)) area.camera = DeviceView(device);
        }

        // Saved views that only show this device's hotspots.
        List<Area> DeviceAreas(EquipmentDefinition definition, List<Hotspot> spots) => project.editor.zones
            .Where(a => spots.Any(s => s.zoneId == a.id) &&
                project.editor.hotspots.Where(s => s.zoneId == a.id).All(s => s.targetNode == definition.nodeName) &&
                !project.editor.zones.Any(child => child.parentZoneId == a.id))
            .ToList();

        void CancelDevicePlacing(string message)
        {
            var p = devicePlacing;
            if (p == null) return;
            devicePlacing = null;
            p.Cancel.Cancel();
            if (p.Moving != null && environment != null && environment.Nodes.TryGetValue(p.Moving.nodeName, out var node) && node != null)
                node.gameObject.SetActive(true);
            if (p.Ghost != null) Destroy(p.Ghost.gameObject);
            if (p.Allowed != null) Destroy(p.Allowed);
            if (p.Blocked != null) Destroy(p.Blocked);
            if (message != null) Message(message);
        }

        // In the editor a click on a device opens its panel (move, turn, remove).
        void SelectDeviceAt(Ray ray)
        {
            if (environment?.Equipment == null) return;
            if (!Physics.Raycast(ray, out var hit, 60f, ~((1 << 30) | (1 << 31)), QueryTriggerInteraction.Ignore)) return;
            var id = environment.Equipment.FindEquipment(hit.transform);
            if (id == null) return;
            selectedEquipment = id; selectedHotspot = selectedArea = null;
            RenderInspector();
        }

        void AddDeviceEditing(EquipmentDefinition d)
        {
            var item = DeviceLibrary.Find(d.library);
            if (item == null)
            {
                inspector.Add(Label("Part of the room model. Devices added with Add device can be moved, turned and removed here.", "muted"));
                return;
            }
            inspector.Add(Label("From the device library · " + (d.placement.mount == DevicePlacement.Wall ? "on a wall" : "on the floor or a table"), "muted"));
            inspector.Add(Button("Move…", () => StartDevicePlacing(item, d), "primary"));
            if (d.placement.mount == DevicePlacement.Floor)
            {
                var row = Box("library-turn");
                row.Add(Button("Turn left 15°", () => TurnDevice(d, -DeviceTurnStep)));
                row.Add(Button("Turn right 15°", () => TurnDevice(d, DeviceTurnStep)));
                inspector.Add(row);
            }
            inspector.Add(Button("Remove device…", () => RemoveLibraryDevice(d), "danger"));
        }

        void TurnDevice(EquipmentDefinition d, float degrees)
        {
            if (!environment.Nodes.TryGetValue(d.nodeName, out var node)) return;
            d.placement.yawDegrees = LibraryDevices.StoredYaw(LibraryDevices.UnityYaw(d.placement.yawDegrees) + degrees);
            node.GetComponent<LibraryDeviceMarker>().Place(d.placement);
            FollowDevice(d, node, reframe: false);
            Changed();
        }

        void RemoveLibraryDevice(EquipmentDefinition d)
        {
            var spots = project.editor.hotspots.Where(s => s.targetNode == d.nodeName).ToList();
            var areas = DeviceAreas(d, spots);
            // The trainings with steps on the device or on its hotspots lose those steps (a training left empty goes).
            var targets = spots.Select(s => s.id).Append(d.id).ToList();
            var trainings = targets.SelectMany(id => TrainingTargets.Using(project, id)).Distinct()
                .Select(t => t.title?.In(PikoText.Parse(settings.pikoLanguage))).ToList();
            string text = d.title + " is taken out of the room with its " + (spots.Count == 1 ? "hotspot" : spots.Count + " hotspots") +
                (areas.Count > 0 ? " and saved view" : "") +
                (trainings.Count > 0 ? ". Their steps are removed from " + (trainings.Count == 1 ? "the training " : "these trainings: ") + string.Join(", ", trainings.Select(t => "\u201c" + t + "\u201d")) : "") +
                ". Its edited practice task goes with it. Nothing is written to disk until you save.";
            Confirm("Remove " + d.title + "?", text, () =>
            {
                CancelDevicePlacing(null);
                foreach (var spot in spots) project.editor.hotspots.Remove(spot);
                foreach (var area in areas) { AreaHierarchy.Remove(project.editor, area.id); if (activeArea == area.id) activeArea = area.parentZoneId; }
                foreach (var id in targets) TrainingTargets.Remove(project, id);
                // Legacy lessons still held in memory from a formatVersion 1 file must not point at the removed bed.
                project.bedTrainings.RemoveAll(l => l.equipmentId == d.id);
                project.bedExams.RemoveAll(l => l.equipmentId == d.id);
                project.equipment.Remove(d);
                environment.Equipment?.Remove(d.id);
                if (environment.Nodes.TryGetValue(d.nodeName, out var node))
                {
                    environment.RemoveNode(d.nodeName);
                    Destroy(node.gameObject);
                }
                selectedEquipment = null;
                Changed();
                Message(d.title + " removed. Use Save to keep the change.");
            });
        }
    }
}
