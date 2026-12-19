using System;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // Shared inline banner shown when the scene engine is missing on this computer.
    public static class EngineBanner
    {
        public static VisualElement Build(IStudioHost host, Action openSettings = null)
        {
            var banner = new VisualElement(); banner.AddToClassList("engine-banner");
            var main = new VisualElement(); main.AddToClassList("engine-banner-main"); banner.Add(main);
            var icon = new StudioIcon(StudioIconKind.Alert, 18); icon.AddToClassList("engine-banner-icon"); main.Add(icon);
            var text = new Label("The scene engine was not found.") { pickingMode = PickingMode.Ignore };
            text.AddToClassList("engine-banner-text"); main.Add(text);
            var actions = new VisualElement(); actions.AddToClassList("engine-banner-actions"); banner.Add(actions);
            actions.Add(StudioButtons.Make("How to install", "tertiary", () =>
                host?.Notice("Install the scene engine",
                    "Put the scene engine folder (ai3d) on this computer, then choose it in Settings under Engine folder: Change… . Detailed mode also needs Claude Code signed in and Blender installed.")));
            if (openSettings != null) actions.Add(StudioButtons.Make("Open Settings", "tertiary", openSettings));
            return banner;
        }

        public static void Show(VisualElement banner, EngineState state)
        {
            if (banner != null) banner.style.display = state?.Found == true ? DisplayStyle.None : DisplayStyle.Flex;
        }
    }
}
