using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // Connects the LibraryPlacer component to DesktopBootstrap and hosts its editor UI: stage pointer/wheel input,
    // the "Add a device" modal and the inspector buttons for library devices.
    public sealed partial class DesktopBootstrap : ILibraryHost
    {
        LibraryPlacer libraryPlacer;
        Vector2? stagePointer;

        internal LibraryPlacer Placer => libraryPlacer;

        bool ILibraryHost.CanPlace => editing && !busy && environment != null && equipmentPractice == null;
        void ILibraryHost.BeginPlacing() { navigationRevision++; navigation.CancelMove(); placing = false; }
        Ray? ILibraryHost.PointerRay() => modal != null ? (Ray?)null
            : navigation.Captured ? navigation.View.ViewportPointToRay(new Vector3(.5f, .5f))
            : stagePointer is Vector2 at ? StageRay(at) : (Ray?)null;
        void ILibraryHost.Message(string text) => Message(text);
        void ILibraryHost.Confirm(string title, string text, Action accepted) => Confirm(title, text, accepted);
        void ILibraryHost.Changed() => Changed();
        void ILibraryHost.SelectDevice(string id) { selectedEquipment = id; if (id != null) selectedHotspot = selectedArea = null; }
        string ILibraryHost.ActiveArea { get => activeArea; set => activeArea = value; }
        void ILibraryHost.BindEquipmentUI() => BindEquipmentUI();
        void ILibraryHost.ReopenSession() => OpenSession(project);
        PikoLanguage ILibraryHost.Language => TrainingLanguage;

        void RegisterDeviceLibraryInput()
        {
            stage.RegisterCallback<PointerMoveEvent>(evt => stagePointer = evt.position, TrickleDown.TrickleDown);
            stage.RegisterCallback<PointerLeaveEvent>(_ => stagePointer = null);
            stage.RegisterCallback<WheelEvent>(evt =>
            {
                if (libraryPlacer == null || !libraryPlacer.Active || Mathf.Approximately(evt.delta.y, 0)) return;
                libraryPlacer.Turn(Mathf.Sign(evt.delta.y) * LibraryPlacer.TurnStep);
                evt.StopPropagation();
            });
        }

        void ShowDeviceLibrary()
        {
            if (libraryPlacer == null || !((ILibraryHost)this).CanPlace) return;
            libraryPlacer.Cancel(null);
            placing = false; selectedEquipment = null;
            navigation.ReleasePointer();
            if (modal != null) root.Remove(modal);
            modal = Box("modal-overlay");
            var card = Box("modal-card"); card.AddToClassList("library-card");
            card.Add(Label("DEVICE LIBRARY", "eyebrow"));
            card.Add(Label("Add a device", "panel-title"));
            card.Add(Label("Choose a device, then click the floor or a wall to place it. Each device brings its training room, task editor and controls.", "description"));
            string limit = libraryPlacer.LimitProblem();
            if (limit != null) card.Add(Label(limit, "hotspot-form-error"));
            var grid = Box("library-grid"); card.Add(grid);
            foreach (var item in DeviceLibrary.All)
            {
                var tile = new Button(() => { root.Remove(modal); modal = null; libraryPlacer.Start(item); });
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
            inspector.Add(Button("Move…", () => libraryPlacer?.Start(d), "primary"));
            if (d.placement.mount == DevicePlacement.Floor)
            {
                var row = Box("library-turn");
                row.Add(Button("Turn left 15°", () => libraryPlacer?.Turn(d, -LibraryPlacer.TurnStep)));
                row.Add(Button("Turn right 15°", () => libraryPlacer?.Turn(d, LibraryPlacer.TurnStep)));
                inspector.Add(row);
            }
            inspector.Add(Button("Remove device…", () => libraryPlacer?.Remove(d), "danger"));
        }
    }
}
