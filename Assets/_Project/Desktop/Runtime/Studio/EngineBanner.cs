using System;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // Shared inline banner shown when the scene engine or video tools are missing on this computer.
    public static class EngineBanner
    {
        const string MissingEngine = "The scene engine was not found.";
        const string MissingVideoTools = "The video tools were not found.";

        public static VisualElement Build(IStudioHost host, Action openSettings = null)
        {
            var banner = new VisualElement(); banner.AddToClassList("engine-banner");
            var main = new VisualElement(); main.AddToClassList("engine-banner-main"); banner.Add(main);
            var icon = new StudioIcon(StudioIconKind.Alert, 18); icon.AddToClassList("engine-banner-icon"); main.Add(icon);
            var text = new Label(MissingEngine) { pickingMode = PickingMode.Ignore };
            text.AddToClassList("engine-banner-text"); main.Add(text);
            var actions = new VisualElement(); actions.AddToClassList("engine-banner-actions"); banner.Add(actions);
            actions.Add(StudioButtons.Make("How to install", "tertiary", () => EngineInstallGuide.Show(host)));
            if (openSettings != null) actions.Add(StudioButtons.Make("Open Settings", "tertiary", openSettings));
            return banner;
        }

        public static void Show(VisualElement banner, EngineState state, bool videoMode = false, bool requireAtelier = false)
        {
            if (banner == null) return;
            bool missingEngine = state?.Found != true;
            bool missingVideoTools = !missingEngine && videoMode && state.Checked && !state.VideoTools;
            bool missingAtelier = !missingEngine && requireAtelier && state.Checked && !state.AtelierReady;
            banner.style.display = missingEngine || missingVideoTools || missingAtelier ? DisplayStyle.Flex : DisplayStyle.None;
            var label = banner.Q<Label>(className: "engine-banner-text");
            if (label != null)
                label.text = missingVideoTools ? MissingVideoTools
                    : missingAtelier ? (state.ClaudeReady ? "Blender 5.2 was not found." : "Claude Code is not signed in (run claude, then /login).")
                    : MissingEngine;
        }
    }
}
