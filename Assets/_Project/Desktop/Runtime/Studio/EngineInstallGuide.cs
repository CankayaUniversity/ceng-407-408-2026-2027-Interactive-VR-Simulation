using System;
using UnityEngine.UIElements;

namespace WorkplaceStudio.Desktop
{
    // Modal dialog in Shell.Overlay showing the installation steps for the ai-scene-generator engine.
    public static class EngineInstallGuide
    {
        public static readonly string[] Commands =
        {
            "py -3.12 -m venv .venv",
            @".venv\Scripts\pip install torch torchvision --index-url https://download.pytorch.org/whl/cu124",
            @".venv\Scripts\pip install -r requirements.txt"
        };

        static VisualElement current;

        public static VisualElement Show(IStudioHost host)
        {
            var overlayParent = host?.Shell?.Overlay;
            if (overlayParent == null) return null;
            if (current != null && current.parent == overlayParent) return current;

            var shell = host.Shell;
            var opener = host.Root?.panel?.focusController?.focusedElement ?? overlayParent.panel?.focusController?.focusedElement;

            var overlay = new VisualElement { pickingMode = PickingMode.Position };
            overlay.AddToClassList("install-overlay");

            var card = new VisualElement();
            card.AddToClassList("install-card");
            card.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());
            overlay.Add(card);

            var scroll = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            scroll.AddToClassList("install-scroll");
            card.Add(scroll);

            var title = new Label("Install the scene engine") { pickingMode = PickingMode.Ignore };
            title.AddToClassList("install-title");
            StudioTheme.ApplyDisplay(title);
            scroll.Add(title);

            var intro = new Label("The scene engine is the ai-scene-generator folder of the Dryrun project. It needs Windows, Python 3.12 and an NVIDIA GPU, and about 18 GB of disk.")
            {
                pickingMode = PickingMode.Ignore
            };
            intro.AddToClassList("install-text");
            scroll.Add(intro);

            scroll.Add(Step("1.", "Open a terminal in the ai-scene-generator folder and run:"));
            foreach (var command in Commands)
            {
                var field = new TextField { value = command, isReadOnly = true, multiline = true };
                field.AddToClassList("install-command");
                StudioTheme.ApplyMono(field);
                var input = field.Q(className: TextField.inputUssClassName);
                if (input != null) StudioTheme.ApplyMono(input);
                scroll.Add(field);
            }
            scroll.Add(Step("2.", "Quick mode: install Ollama into the ollama folder there and pull the model qwen2.5vl:3b (steps in README_TR.md)."));
            scroll.Add(Step("3.", "Detailed mode: sign in to Claude Code (run claude, then /login) and install Blender 5.2."));
            scroll.Add(Step("4.", @"In Settings, under Default mode for new scenes, press Engine folder: Change… and choose web\engine.py."));
            scroll.Add(Step("5.", @"Rooms from a video: run desktop-tools\Get-VideoTools.ps1 once. It downloads COLMAP and Brush into the tools folder."));

            Func<bool> escapeHandler = null;
            void Close()
            {
                if (overlay.parent == null) return;
                if (current == overlay) current = null;
                shell.PopEscape(escapeHandler);
                var panel = overlay.panel ?? host.Root?.panel;
                if (opener is VisualElement element && element.panel != null && element.resolvedStyle.display != DisplayStyle.None && element.enabledInHierarchy)
                    element.Focus();
                else if (panel?.focusController?.focusedElement is VisualElement focused && focused.FindCommonAncestor(overlay) == overlay)
                    focused.Blur();
                overlay.RemoveFromHierarchy();
            }

            escapeHandler = () =>
            {
                if (overlay.parent == null) return false;
                Close();
                return true;
            };

            overlay.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.target == overlay) Close();
                e.StopPropagation();
            });

            var actions = new VisualElement();
            actions.AddToClassList("install-actions");
            var ok = StudioButtons.Make("OK", "primary", Close);
            actions.Add(ok);
            card.Add(actions);

            current = overlay;
            overlayParent.Add(overlay);
            shell.PushEscape(escapeHandler);
            ok.Focus();
            return overlay;
        }

        static VisualElement Step(string number, string text)
        {
            var row = new VisualElement();
            row.AddToClassList("install-step");
            var numLabel = new Label(number) { pickingMode = PickingMode.Ignore };
            numLabel.AddToClassList("install-step-num");
            var textLabel = new Label(text) { pickingMode = PickingMode.Ignore };
            textLabel.AddToClassList("install-step-text");
            row.Add(numLabel);
            row.Add(textLabel);
            return row;
        }
    }
}
