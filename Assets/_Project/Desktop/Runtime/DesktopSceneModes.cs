using System;
using UnityEngine;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    public sealed partial class DesktopBootstrap
    {
        void OpenSceneModes()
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
            modeWindow.Show();
        }

        // The question on entering a scene from the home screen; inside, the tabs at the top change the mode.
        sealed class SceneModeWindow : IrisWindow
        {
            readonly DesktopBootstrap owner;
            VisualElement choices;
            Image preview;
            Texture2D still;
            bool returnHome;

            public SceneModeWindow(DesktopBootstrap owner) : base(owner, "scene-modes", "") { this.owner = owner; }

            protected override void Build(VisualElement content)
            {
                preview = new Image { scaleMode = ScaleMode.ScaleAndCrop, pickingMode = PickingMode.Ignore };
                preview.AddToClassList("scene-mode-preview");
                Scroll.parent.Insert(0, preview);
                var scrim = Box("scene-mode-scrim");
                scrim.pickingMode = PickingMode.Ignore;
                Scroll.parent.Insert(1, scrim);
                choices = Box("scene-mode-choices");
                content.Add(choices);
            }

            public void Show()
            {
                returnHome = true;
                AddToClassList("scene-modes--entry");
                Open(owner.root.worldBound.center, covered: true);
            }

            protected override void OnOpened()
            {
                preview.image = owner.home.Picture(owner.backdrop);
                if (preview.image == null && !Application.isBatchMode)
                    preview.image = still = ThumbnailCapture.Still(owner.navigation.View);
                SetTitle(owner.project.title);
                choices.Clear();
                choices.Add(Choice("editor", "Editor", "Edit the scene, points and training.", StudioIconKind.Layers,
                    () => Enter(() => owner.SetMode(true))));
                choices.Add(Choice("explore", "Exploration", "Move freely and inspect the points.", StudioIconKind.Search,
                    () => Enter(() => owner.SetMode(false))));
                var trainingChoice = Choice("training", "Training & Practice", "Choose a device or a lesson.", StudioIconKind.Play,
                    () => Enter(() => { owner.SetMode(false); owner.OpenTrainingPanel(); }));
                trainingChoice.SetEnabled(owner.HasActivities);
                choices.Add(trainingChoice);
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
                Scroll.scrollOffset = Vector2.zero;
                choices.Q<Button>("scene-mode-explore").Focus();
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
                if (still != null) UnityEngine.Object.Destroy(still);
                still = null;
                if (returnHome) owner.GoHome(false);
            }
        }
    }
}
