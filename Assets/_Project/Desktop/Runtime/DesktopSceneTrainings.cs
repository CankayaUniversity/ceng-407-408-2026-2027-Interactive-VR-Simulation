using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;
using Pose = WorkplaceStudio.Core.Pose;

namespace WorkplaceStudio.Desktop
{
    // The Training tab of the scene screen: a list on the left with every device practice and every lesson of the scene,
    // each with Practice and Exam. The room and Piko stay in view; the points, their card and their bar go meanwhile.
    public sealed partial class DesktopBootstrap
    {
        VisualElement trainingPanel, trainingRows;
        readonly List<Texture2D> trainingPictures = new List<Texture2D>();
        int trainingPanelRevision;

        bool TrainingPanelOpen => trainingPanel != null && trainingPanel.style.display.value == DisplayStyle.Flex;
        bool HasActivities => HasTrainings || HasDevicePractices;

        void BuildTrainingPanel()
        {
            trainingPanel = Box("scene-trainings"); trainingPanel.name = "scene-trainings";
            trainingPanel.RegisterCallback<PointerDownEvent>(evt => evt.StopPropagation());
            trainingPanel.Add(Label("Choose a device or a lesson.", "scene-trainings-title"));
            var scroll = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            scroll.AddToClassList("scene-trainings-list");
            trainingRows = scroll; trainingPanel.Add(scroll);
            trainingPanel.style.display = DisplayStyle.None;
            stage.Add(trainingPanel);
        }

        void OpenTrainingPanel()
        {
            if (project == null || busy || Running || equipmentPractice != null || trainingPanel == null || !HasActivities) return;
            if (editing) SetMode(false);
            if (TrainingPanelOpen) return;
            CloseDrawer(); CloseClusterList(); CloseCard();
            navigation.ReleasePointer();
            FillTrainingPanel();
            trainingPanel.style.display = DisplayStyle.Flex; trainingPanel.BringToFront();
            shell?.PushEscape(CloseTrainingPanel);
            ShowSceneTab();
        }

        bool CloseTrainingPanel()
        {
            if (!TrainingPanelOpen) return false;
            trainingPanelRevision++;
            trainingPanel.style.display = DisplayStyle.None;
            trainingRows.Clear();
            foreach (var picture in trainingPictures) Destroy(picture);
            trainingPictures.Clear();
            shell?.PopEscape(CloseTrainingPanel);
            ShowSceneTab();
            return true;
        }

        void ShowSceneTab()
        {
            hap?.SetOn("hap-training", TrainingPanelOpen);
            hap?.SetOn("hap-explore", !TrainingPanelOpen);
        }

        void FillTrainingPanel()
        {
            trainingRows.Clear();
            var devices = environment?.Equipment?.Definitions;
            if (devices != null)
                foreach (var device in devices.Where(d => PracticeTasks.For(d.kind) != null))
                {
                    var spot = HotspotForEquipment(device.id, null);
                    AddActivity("device-" + device.id, spot?.title ?? device.title, device, null, true,
                        exam => _ = OpenEquipmentPractice(spot, device, exam));
                }
            foreach (var training in trainingRunner.Trainings.Where(CanRun))
            {
                var id = training.id;
                var step = training.steps.FirstOrDefault(s => s?.kind == StepKinds.Device);
                AddActivity("training-" + id, training.title?.In(TrainingLanguage), devices?.FirstOrDefault(d => d.id == step?.target), FirstPoint(training),
                    TrainingRun.HasExamSteps(training), exam => BeginTraining(id, exam ? TrainingMode.Exam : TrainingMode.Training));
            }
        }

        Hotspot FirstPoint(Training training)
        {
            var visit = training.steps.FirstOrDefault(s => s?.kind == StepKinds.Visit);
            return visit == null ? null : project.editor.hotspots.Find(h => h.id == visit.target);
        }

        void AddActivity(string id, string title, EquipmentDefinition device, Hotspot spot, bool hasExam, Action<bool> start)
        {
            var row = Box("scene-activity"); row.name = "scene-activity-" + id;
            var image = new Image { scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
            image.AddToClassList("scene-activity-image");
            row.Add(image);
            ShowActivityPicture(image, device, spot);
            var text = Box("scene-activity-text");
            text.Add(Label(string.IsNullOrWhiteSpace(title) ? id : title, "scene-activity-title"));
            var actions = Box("scene-activity-actions");
            Button Start(string label, string name, bool exam)
            {
                var button = Button(label, () => { CloseTrainingPanel(); start(exam); }, "scene-activity-button");
                button.name = row.name + name; actions.Add(button); return button;
            }
            Start("Practice", "-practice", false).AddToClassList("scene-activity-button--practice");
            if (hasExam) Start("Exam", "-exam", true);
            text.Add(actions); row.Add(text); trainingRows.Add(row);
        }

        // The device's own picture; without one, a picture of the device or of the lesson's first point taken in the room.
        void ShowActivityPicture(Image image, EquipmentDefinition device, Hotspot spot)
        {
            image.image = device == null ? null : DeviceThumbnail.Load(device, StudioPaths.Library, trainingPictures);
            if (image.image != null) return;
            Pose view = device != null ? EquipmentView(device.id) : null;
            if (view == null && spot != null) view = PointView(spot);
            int revision = trainingPanelRevision;
            // One picture a frame at most, so the list opens at once.
            image.schedule.Execute(() =>
            {
                if (destroyed || revision != trainingPanelRevision || navigation?.View == null) return;
                var picture = ThumbnailCapture.Picture(navigation.View, view ?? project.overview, 192, 144);
                if (picture == null) return;
                trainingPictures.Add(picture); image.image = picture; image.scaleMode = ScaleMode.ScaleAndCrop;
            }).ExecuteLater(30 + 40 * trainingRows.childCount);
        }

        // Close to a point, from the side its area is looked at.
        Pose PointView(Hotspot spot)
        {
            var at = HotspotWorldPosition(spot);
            var area = project.editor.zones.Find(a => a.id == spot.zoneId);
            var from = Coordinates.ToUnity((area?.camera ?? project.overview).position) - at;
            if (from.sqrMagnitude < .01f) from = new Vector3(0, .5f, 1);
            return new Pose { position = Coordinates.ToSource(at + from.normalized * Mathf.Min(from.magnitude, 1.1f)), target = Coordinates.ToSource(at), fovDegrees = 45 };
        }

        // The lesson that belongs to a point: one that starts in the point's area, else one that comes to the point.
        Training TrainingForPoint(Hotspot spot)
        {
            if (spot == null || trainingRunner == null) return null;
            var usable = trainingRunner.Trainings.Where(CanRun).ToList();
            return usable.FirstOrDefault(t => FirstPoint(t) is Hotspot first && (first.id == spot.id || first.zoneId != null && first.zoneId == spot.zoneId))
                ?? usable.FirstOrDefault(t => t.steps.Any(s => s?.kind == StepKinds.Visit && s.target == spot.id));
        }

        // Practice on the bar: the chosen point's device or lesson; without one, the list.
        void PracticeChosenPoint()
        {
            if (project == null || Running || busy) return;
            var spot = project.editor.hotspots.Find(s => s.id == selectedHotspot);
            var id = spot == null ? selectedEquipment : EquipmentForHotspot(spot);
            var device = id == null ? null : environment?.Equipment?.Definitions.FirstOrDefault(d => d.id == id);
            if (device != null && PracticeTasks.For(device.kind) != null) { _ = OpenEquipmentPractice(spot, device, false); return; }
            var training = TrainingForPoint(spot);
            if (training != null) BeginTraining(training.id, TrainingMode.Training); else OpenTrainingPanel();
        }

        // The bar's title, its place in the list's order and the buttons that depend on them; written when they change.
        (TrainingProject, int, string, string, bool) barKey;
        void UpdatePointBar()
        {
            if (hap == null || project == null) return;
            hap.SetEnabled("hap-back", previousViews.Count > 0);
            var key = (project, project.editor.hotspots.Count, selectedHotspot, selectedEquipment, HasActivities);
            if (key.Equals(barKey)) return;
            barKey = key;
            var order = PointOrder.For(project.editor);
            int index = -1;
            for (int i = 0; i < order.Count; i++) if (order[i].id == selectedHotspot) { index = i; break; }
            string title = index >= 0 ? order[index].title
                : environment?.Equipment?.Definitions.FirstOrDefault(d => d.id == selectedEquipment)?.title ?? (order.Count > 0 ? "Choose a point" : "No points yet");
            hap.SetPoint(title, order.Count == 0 ? "" : index >= 0 ? (index + 1) + " of " + order.Count : order.Count + (order.Count == 1 ? " point" : " points"), index, order.Count);
            hap.SetEnabled("hap-prev", order.Count > 0 && index != 0);
            hap.SetEnabled("hap-next", order.Count > 0 && index != order.Count - 1);
            hap.SetShown("hap-practice", HasActivities);
        }
    }
}
