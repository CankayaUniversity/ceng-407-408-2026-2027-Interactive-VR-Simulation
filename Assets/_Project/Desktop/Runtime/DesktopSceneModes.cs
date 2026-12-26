using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    public sealed partial class DesktopBootstrap
    {
        void OpenSceneModes(bool fromHome, bool trainings = false)
        {
            if (project == null || busy || Running || equipmentPractice != null || shell.WindowOpen) return;
            if (modeWindow == null)
            {
                modeWindow = new SceneModeWindow(this);
                shell.Windows.Add(modeWindow);
            }
            navigation.ReleasePointer();
            CloseDrawer();
            CloseClusterList();
            CloseCard();
            modeWindow.Show(fromHome, trainings);
        }

        // Use the loaded scene's equipment and runner so custom rooms, library devices and pack defaults
        // offer exactly the same activities as the point cards and the training picker.
        sealed class SceneModeWindow : IrisWindow
        {
            readonly DesktopBootstrap owner;
            VisualElement choices, activities;
            bool returnHome;

            public SceneModeWindow(DesktopBootstrap owner) : base(owner, "scene-modes", "") { this.owner = owner; }

            protected override void Build(VisualElement content)
            {
                choices = Box("scene-mode-choices");
                activities = Box("scene-activities");
                content.Add(choices);
                content.Add(activities);
            }

            public void Show(bool fromHome, bool trainings)
            {
                returnHome = fromHome;
                Open(owner.root.worldBound.center);
                if (trainings) ShowActivities();
            }

            protected override void OnOpened()
            {
                SetTitle(owner.project.title);
                choices.Clear();
                activities.Clear();
                choices.Add(Choice("editor", "Editor", "Edit the scene, points and training.", StudioIconKind.Layers,
                    () => Enter(() => owner.SetMode(true))));
                choices.Add(Choice("explore", "Exploration", "Move freely and inspect the points.", StudioIconKind.Search,
                    () => Enter(() => owner.SetMode(false))));
                choices.Add(Choice("training", "Training & Practice", "Choose a device or a lesson.", StudioIconKind.Play, ShowActivities));
                ShowChoices();
            }

            Button Choice(string key, string title, string description, StudioIconKind icon, Action action)
            {
                var button = Plain("", "scene-mode-choice", action);
                button.name = "scene-mode-" + key;
                button.Add(new StudioIcon(icon, 42));
                var label = Text(title, "scene-mode-name");
                StudioTheme.ApplyDisplay(label);
                button.Add(label);
                button.Add(Text(description, "scene-mode-note"));
                return button;
            }

            void ShowChoices()
            {
                activities.style.display = DisplayStyle.None;
                choices.style.display = DisplayStyle.Flex;
                Scroll.scrollOffset = Vector2.zero;
                choices.Q<Button>("scene-mode-explore").Focus();
            }

            void ShowActivities()
            {
                choices.style.display = DisplayStyle.None;
                activities.style.display = DisplayStyle.Flex;
                activities.Clear();
                var back = Plain("‹ Back", "scene-activities-back", ShowChoices);
                back.name = "scene-activities-back";
                activities.Add(back);
                activities.Add(Kicker("Training & Practice"));
                var rows = Box("scene-activity-list");
                activities.Add(rows);
                var devices = owner.environment?.Equipment?.Definitions;
                if (devices != null)
                {
                    foreach (var device in devices.Where(d => PracticeTasks.For(d.kind) != null))
                    {
                        var spot = owner.HotspotForEquipment(device.id, null);
                        AddActivity(rows, "device-" + device.id, spot?.title ?? device.title, true,
                            exam => _ = owner.OpenEquipmentPractice(spot, device, exam));
                    }
                }
                foreach (var training in owner.trainingRunner.Trainings.Where(CanRun))
                {
                    AddActivity(rows, "training-" + training.id, training.title?.In(owner.TrainingLanguage),
                        TrainingRun.HasExamSteps(training),
                        exam => owner.BeginTraining(training.id, exam ? TrainingMode.Exam : TrainingMode.Training));
                }
                if (rows.childCount == 0)
                    rows.Add(Text("This scene has no training or practice yet.", "scene-mode-note"));
                Scroll.scrollOffset = Vector2.zero;
                (rows.Q<Button>() ?? back).Focus();
            }

            void AddActivity(VisualElement rows, string id, string title, bool hasExam, Action<bool> start)
            {
                var row = Box("scene-activity");
                row.name = "scene-activity-" + id;
                row.Add(Text(string.IsNullOrWhiteSpace(title) ? id : title, "scene-activity-title"));
                var actions = Box("scene-activity-actions");
                var practice = Plain("Practice", "btn", () => Enter(() => start(false)));
                practice.AddToClassList("btn--primary");
                practice.name = row.name + "-practice";
                actions.Add(practice);
                if (hasExam)
                {
                    var exam = Plain("Exam", "btn", () => Enter(() => start(true)));
                    exam.AddToClassList("btn--secondary");
                    exam.name = row.name + "-exam";
                    actions.Add(exam);
                }
                row.Add(actions);
                rows.Add(row);
            }

            void Enter(Action action)
            {
                if (!IsOpen) return;
                returnHome = false;
                Close(true);
                action();
            }

            protected override void OnClosed()
            {
                choices.Clear();
                activities.Clear();
                if (returnHome) owner.GoHome(false);
            }
        }
    }
}
