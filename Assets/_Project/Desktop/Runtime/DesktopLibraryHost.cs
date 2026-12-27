using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // Connects the LibraryPlacer and ItemPicker components to DesktopBootstrap: stage pointer/wheel input,
    // the "Add to scene" picker, the stage hint pill and the inspector buttons for library devices.
    public sealed partial class DesktopBootstrap : ILibraryHost
    {
        LibraryPlacer libraryPlacer;
        ItemPicker itemPicker;
        VisualElement placerHintRow;
        Label placerHintLabel;
        Vector2? stagePointer;

        internal LibraryPlacer Placer => libraryPlacer;
        internal ItemPicker Picker => itemPicker;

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

        internal void ShowAddToScenePicker()
        {
            if (libraryPlacer == null || itemPicker == null || !((ILibraryHost)this).CanPlace) return;
            libraryPlacer.Cancel(null);
            trainingEditor?.Close();
            placing = false; selectedEquipment = null;
            navigation.ReleasePointer();
            itemPicker.Open(workspaceBody, "Add to scene", new[] { PickerSection.Devices, PickerSection.Models },
                choice => libraryPlacer?.Start(choice.Item));
            shell?.PushEscape(EscapePicker);
        }

        void OnPickerClosed() => shell?.PopEscape(EscapePicker);

        // The one owner of Escape for the picker and a placement: the key event and the per-frame check both come here,
        // and the frame stamp lets only the first act, so the order of the two does not matter.
        int escapeFrame = -1;
        bool EscapePicker()
        {
            if (itemPicker == null || !itemPicker.IsOpen) return false;
            if (escapeFrame != Time.frameCount)
            {
                escapeFrame = Time.frameCount;
                if (libraryPlacer?.Active != true) { itemPicker.Close(); return true; }
                libraryPlacer.Cancel("Device placement cancelled."); UpdatePlacerHint();
            }
            // The shell drops an entry that answered true, right after this returns; the picker is still open, so it goes back on.
            root.schedule.Execute(() => { if (itemPicker != null && itemPicker.IsOpen) shell?.PushEscape(EscapePicker); });
            return true;
        }

        void UpdatePlacerHint()
        {
            if (stage == null) return;
            string hint = libraryPlacer != null && libraryPlacer.Active ? libraryPlacer.HintText : null;
            bool show = !string.IsNullOrEmpty(hint);
            if (show && placerHintRow == null)
            {
                placerHintRow = Box("placer-hint-row"); placerHintRow.pickingMode = PickingMode.Ignore;
                placerHintLabel = Label("", "placer-hint"); placerHintLabel.pickingMode = PickingMode.Ignore;
                placerHintRow.Add(placerHintLabel);
                stage.Add(placerHintRow);
            }
            if (placerHintRow == null) return;
            var wanted = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (placerHintRow.style.display.keyword != StyleKeyword.Undefined || placerHintRow.style.display.value != wanted)
                placerHintRow.style.display = wanted;
            if (show && placerHintLabel.text != hint) placerHintLabel.text = hint;
        }

        // In the editor a click on a device opens its panel (move, turn, remove).
        void SelectAt(Ray ray)
        {
            if (environment == null) return;
            if (!Physics.Raycast(ray, out var hit, 60f, ~((1 << 30) | (1 << 31)), QueryTriggerInteraction.Ignore)) return;
            var id = environment.Equipment?.FindEquipment(hit.transform);
            var spot = id == null ? PointAtSurface(hit) : null;
            if (id == null && spot == null) return;
            navigation.ReleasePointer();
            selectedEquipment = id; selectedHotspot = spot?.id; selectedArea = null;
            RenderInspector();
        }

        void AddDeviceEditing(EquipmentDefinition d)
        {
            var item = DeviceLibrary.Find(d.library);
            if (item == null)
            {
                inspector.Add(Label("Part of the room model. Devices added with Add to scene can be moved, turned and removed here.", "muted"));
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
