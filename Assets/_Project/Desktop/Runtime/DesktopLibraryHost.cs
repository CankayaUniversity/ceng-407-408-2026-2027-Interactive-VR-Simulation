using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;
using Pose = WorkplaceStudio.Core.Pose;

namespace WorkplaceStudio.Desktop
{
    // Connects the LibraryPlacer and ItemPicker components to DesktopBootstrap: stage pointer/wheel input,
    // the Library picker, the stage hint pill and the inspector buttons for library devices.
    public sealed partial class DesktopBootstrap : ILibraryHost
    {
        LibraryPlacer libraryPlacer;
        ItemPicker itemPicker;
        IReadOnlyList<SceneModel> cachedSceneModels;
        VisualElement placerHintRow;
        Label placerHintLabel;
        Vector2? stagePointer;

        internal LibraryPlacer Placer => libraryPlacer;
        internal ItemPicker Picker => itemPicker;

        internal IReadOnlyList<SceneModel> SceneModelsList() => cachedSceneModels ??= SceneModels.List(environment, project);
        void InvalidateSceneModels() => cachedSceneModels = null;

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

        void ToggleLibrary()
        {
            if (itemPicker != null && itemPicker.IsLibraryOpen) itemPicker.Close();
            else ShowLibrary();
        }

        internal void ShowLibrary(PickerSection? tab = null, string modelKey = null)
        {
            if (libraryPlacer == null || itemPicker == null || !((ILibraryHost)this).CanPlace) return;
            libraryPlacer.Cancel(null);
            trainingEditor?.Close();
            placing = false; selectedEquipment = null;
            navigation.ReleasePointer();
            if (itemPicker.IsLibraryOpen)
            {
                if (tab is PickerSection targetTab) itemPicker.SwitchTab(targetTab);
                if (modelKey != null) itemPicker.SelectSceneModel(modelKey);
                UpdateLibraryButtonState();
                return;
            }
            itemPicker.Open(workspaceBody, "Library",
                new[] { PickerSection.Scene, PickerSection.Models, PickerSection.Devices, PickerSection.Create },
                OnLibraryChoice, initialTab: tab, selectedModelKey: modelKey);
            UpdateLibraryButtonState();
            shell?.PushEscape(EscapePicker);
        }

        void OnLibraryChoice(PickerChoice choice)
        {
            if (choice == null) return;
            if (choice.Section == PickerSection.Scene) FrameSceneModel(choice.Model);
            else libraryPlacer?.Start(choice.Item);
        }

        void OnPickerClosed()
        {
            shell?.PopEscape(EscapePicker);
            UpdateLibraryButtonState();
        }

        void UpdateLibraryButtonState() => libraryButton?.EnableInClassList("selected", itemPicker?.IsLibraryOpen == true);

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

        void FrameSceneModel(SceneModel model)
        {
            if (model == null || environment?.Root == null) return;
            Bounds? shape = null;
            Transform first = null;
            foreach (var part in model.Parts)
            {
                if (part == null) continue;
                if (first == null) first = part;
                if (ShapeOf(part) is Bounds b)
                {
                    if (shape is Bounds s) { s.Encapsulate(b); shape = s; } else shape = b;
                }
            }
            if (shape == null && model.Marked?.center != null && model.Marked?.size != null)
            {
                var center = environment.Root.transform.TransformPoint(Coordinates.ToUnity(model.Marked.center));
                var yaw = Quaternion.Euler(0, LibraryDevices.UnityYaw(model.Marked.yawDegrees), 0);
                var ext = new Vector3(model.Marked.size[0], model.Marked.size[1], model.Marked.size[2]) * 0.5f;
                var box = new Bounds(center, Vector3.zero);
                for (int i = 0; i < 8; i++)
                    box.Encapsulate(center + yaw * Vector3.Scale(ext, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                shape = box;
            }
            if (shape is not Bounds target) return;
            var front = first != null ? Vector3.ProjectOnPlane(first.forward, Vector3.up)
                : model.Marked != null ? Quaternion.Euler(0, LibraryDevices.UnityYaw(model.Marked.yawDegrees), 0) * Vector3.forward
                : Vector3.forward;
            front = front.sqrMagnitude < .01f ? Vector3.forward : front.normalized;
            var view = FrameSubject(target, first, (front + Vector3.up * .35f).normalized, target.center, besideCard: false);
            GlideTo(view, null);
        }

        // In the editor a click on a device opens its panel (or selects its card when Library is on In this scene);
        // any other scene model opens the Library on In this scene with its card selected.
        void SelectAt(Ray ray)
        {
            if (environment == null) return;
            if (!Physics.Raycast(ray, out var hit, 60f, ~((1 << 30) | (1 << 31)), QueryTriggerInteraction.Ignore)) return;
            var id = environment.Equipment?.FindEquipment(hit.transform);
            if (id == null && PartUnder(ray) is ScenePartMarker thing)
            {
                navigation.ReleasePointer();
                ShowLibrary(PickerSection.Scene, thing.name);
                return;
            }
            var spot = id == null ? PointAtSurface(hit) : null;
            if (id != null || spot != null)
            {
                navigation.ReleasePointer();
                if (id != null && itemPicker != null && itemPicker.IsLibrarySceneOpen)
                {
                    var device = environment.Equipment.Definitions.FirstOrDefault(d => d.id == id);
                    var key = device?.librarySha256 != null ? device.nodeName : SceneModels.At(SceneModelsList(), hit.transform)?.Key;
                    if (key != null && SceneModelsList().Any(m => m.Key == key))
                    {
                        itemPicker.SelectSceneModel(key);
                        return;
                    }
                }
                if (itemPicker != null && itemPicker.IsOpen) itemPicker.Close();
                selectedEquipment = id; selectedHotspot = spot?.id; selectedArea = null;
                RenderInspector();
                return;
            }
            var model = SceneModels.At(SceneModelsList(), hit.transform);
            if (model == null) return;
            navigation.ReleasePointer();
            ShowLibrary(PickerSection.Scene, model.Key);
        }

        static bool IsShaInLibrary(string sha256)
        {
            if (string.IsNullOrEmpty(sha256)) return false;
            try { return LibraryIndex.Load(StudioPaths.Library).Any(i => string.Equals(i.sha256, sha256, StringComparison.OrdinalIgnoreCase)); }
            catch (Exception) { return false; }
        }

        void AddDeviceEditing(EquipmentDefinition d)
        {
            var item = DeviceLibrary.Find(d.library);
            if (item == null)
            {
                inspector.Add(Label("Part of the room model. Devices added from the Library can be moved, turned and removed here.", "muted"));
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
            if (libraryExport != null && d.kind == DeviceLibrary.ModelKind && !string.IsNullOrEmpty(d.librarySha256) && !IsShaInLibrary(d.librarySha256))
            {
                Button addButton = null;
                addButton = Button("Add to library", () => AddPlainModelToLibrary(d, addButton));
                inspector.Add(addButton);
            }
            inspector.Add(Button("Remove device…", () => libraryPlacer?.Remove(d), "danger"));
        }

        async void AddPlainModelToLibrary(EquipmentDefinition d, Button button)
        {
            if (libraryExport == null || d == null) return;
            var model = SceneModelsList().FirstOrDefault(m => m.Key == d.nodeName);
            if (model == null)
            {
                var spot = project?.editor?.hotspots?.FirstOrDefault(s => s.targetNode == d.nodeName);
                model = new SceneModel
                {
                    Key = d.nodeName, Title = d.title, Kind = d.kind, Sha256 = d.librarySha256,
                    Mount = d.placement?.mount == DevicePlacement.Wall ? DeviceMount.Wall : DeviceMount.Floor,
                    Description = string.IsNullOrWhiteSpace(spot?.description) ? null : new LocalText { en = spot.description, tr = spot.descriptionTr },
                };
            }
            button.text = "Adding…";
            button.SetEnabled(false);
            try
            {
                await libraryExport.Add(model);
                if (destroyed) return;
                Message(d.title + " is in your library.");
                RenderInspector();
            }
            catch (Exception error)
            {
                if (destroyed) return;
                Message(error.Message);
                if (button.panel != null) { button.text = "Add to library"; button.SetEnabled(true); }
            }
        }
    }
}
