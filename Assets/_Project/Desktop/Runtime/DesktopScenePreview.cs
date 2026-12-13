using UnityEngine;
using UnityEngine.UIElements;

namespace WorkplaceStudio.Desktop
{
    // The scene screen in Preview (spec docs/superpowers/specs/2026-12-13-scene-screen-design.md): the scene fills
    // the window and only a small control bar (the hap), the scene's name, a controls hint and Piko sit over it.
    // The Editor and the device practice room keep their panels.
    public sealed partial class DesktopBootstrap
    {
        const string WalkHint = "Right-click: capture mouse · WASD: move · Shift: faster · Esc: release cursor";
        const string WalkCapturedHint = "Mouse captured · WASD: move · Shift: faster · Esc: release cursor";
        const string FlyHint = "Right-click: capture mouse · WASD: move · Shift: up · Ctrl: down · Esc: release cursor";
        const string FlyCapturedHint = "Mouse captured · WASD: move · Shift: up · Ctrl: down · Esc: release cursor";
        const string EquipmentHint = " · Left-click or E to inspect equipment";

        VisualElement toolbar, statusbar, pikoChat, explorerContent;
        SceneHap hap;
        SceneDrawer drawer;
        Button listButton;
        FadingLabel sceneTitle, sceneHelp;
        bool forgeWasRunning;
        // The window's size before full screen; the first value is for an app that starts in full screen.
        Vector2Int windowedSize = new Vector2Int(1440, 900);

        bool PreviewLayout => project != null && !editing && equipmentPractice == null;

        // Over the stage, above the marker layer and below what scenes add later (Piko, training cards, the build).
        void BuildScenePreview()
        {
            sceneTitle = new FadingLabel(stage, "scene-title");
            StudioTheme.ApplyDisplay(sceneTitle.Element);
            var helpRow = Box("scene-help-row"); helpRow.pickingMode = PickingMode.Ignore; stage.Add(helpRow);
            sceneHelp = new FadingLabel(helpRow, "scene-help");
            drawer = new SceneDrawer(stage);
            hap = new SceneHap(stage);
            listButton = hap.AddButton("hap-list", "List", ToggleDrawer, "Areas and points");
            hap.AddButton("hap-overview", "Overview", ReturnToOverview);
            Button training = null, more = null;
            training = hap.AddButton("hap-training", "Training", () => ShowPreviewLessonMenu(training));
            hap.AddButton("hap-editor", "Editor", () => SetMode(true));
            more = hap.AddButton("hap-more", "⋯", () => ShowMoreMenu(more));
            hap.AddButton("hap-home", "Home", () => GoHome(false));
        }

        // Called when the panels change (UpdatePanels): Preview hides the Studio bars and the old stage labels.
        void UpdatePreviewLayout()
        {
            if (root == null || toolbar == null || drawer == null) return;
            bool preview = PreviewLayout;
            root.EnableInClassList("scene--immersive", preview);
            Conceal(toolbar, preview);
            Conceal(statusbar, preview);
            Conceal(movementHelp, preview);
            Conceal(equipmentBadge, preview);
            // Scene Explorer's search and tree live in the list in Preview and go back to the sidebar in the Editor.
            if (preview) sidebar.style.display = DisplayStyle.None;
            var explorerHome = preview ? drawer.Content : sidebar;
            if (explorerContent.parent != explorerHome) explorerHome.Add(explorerContent);
            Conceal(drawer.Element, !preview);
            if (!preview) CloseDrawer();
            UpdateScenePreview();
        }

        // Hidden in Preview. Elsewhere the inline display is cleared, so the USS rules (exam, practice room) decide.
        static void Conceal(VisualElement element, bool hidden)
        {
            if (element == null) return;
            var wanted = hidden ? new StyleEnum<DisplayStyle>(DisplayStyle.None) : new StyleEnum<DisplayStyle>(StyleKeyword.Null);
            if (element.style.display != wanted) element.style.display = wanted;
        }

        // Every frame, and at once when the layout changes. While Watch build plays, a training or an exam runs,
        // the bar and the labels stay away; the scene's name and the controls come back when the build ends.
        void UpdateScenePreview()
        {
            if (hap == null) return;
            bool preview = PreviewLayout, building = forge != null;
            if (!preview || building) { sceneTitle.Hide(); sceneHelp.Hide(); }
            else if (forgeWasRunning) { sceneTitle.Show(project.title); ShowControls(); }
            forgeWasRunning = building;
            bool visible = preview && !building && activeExam == null && trainingCard == null;
            if (!visible) CloseDrawer();
            hap.Update(visible, navigation != null && navigation.Captured, visible ? PikoChatBounds() : Rect.zero);
            if (preview && navigation != null) sceneHelp.SetText(ControlsHint());
        }

        // Piko's open chat, which the bar slides away from; Rect.zero while it is closed.
        Rect PikoChatBounds()
        {
            if (pikoChat == null || pikoChat.panel == null) pikoChat = stage.Q(className: "piko-chat-panel");
            if (pikoChat == null || pikoChat.resolvedStyle.display == DisplayStyle.None ||
                pikoChat.parent == null || pikoChat.parent.resolvedStyle.display == DisplayStyle.None) return Rect.zero;
            var bounds = pikoChat.worldBound;
            return float.IsNaN(bounds.width) ? Rect.zero : bounds;
        }

        // List on the control bar: the areas and points over the left of the scene. A choice, Esc or a click on the
        // scene closes it.
        void ToggleDrawer()
        {
            if (drawer == null || !PreviewLayout || CloseDrawer()) return;
            drawer.Open();
            hap.SetOn("hap-list", true);
            shell?.PushEscape(CloseDrawer);
        }

        bool CloseDrawer()
        {
            if (drawer == null || !drawer.IsOpen) return false;
            drawer.Close();
            hap.SetOn("hap-list", false);
            shell?.PopEscape(CloseDrawer);
            return true;
        }

        // A press outside the open list closes it. A press on the scene itself ends there; one on another control
        // (Piko, the bar) goes on to it. List itself toggles the list on its click.
        bool CloseDrawerFromPress(PointerDownEvent evt)
        {
            if (drawer == null || !drawer.IsOpen || !(evt.target is VisualElement pressed)) return false;
            for (var element = pressed; element != null; element = element.parent)
                if (element == drawer.Element || element == listButton) return false;
            CloseDrawer();
            if (pressed != stage) return false;
            evt.StopPropagation();
            return true;
        }

        string MovementHint() => navigation.Spectator
            ? (navigation.Captured ? FlyCapturedHint : FlyHint)
            : (navigation.Captured ? WalkCapturedHint : WalkHint);

        // The movement hint; a room with equipment adds how to inspect it (the old bottom-left badge).
        string ControlsHint()
        {
            bool device = boundEquipment != null, captured = navigation.Captured;
            if (navigation.Spectator) return captured ? (device ? FlyCapturedHint + EquipmentHint : FlyCapturedHint) : (device ? FlyHint + EquipmentHint : FlyHint);
            return captured ? (device ? WalkCapturedHint + EquipmentHint : WalkCapturedHint) : (device ? WalkHint + EquipmentHint : WalkHint);
        }

        // The controls hint shows for four seconds: on entering, after Spectator and from ⋯ → Controls.
        void ShowControls()
        {
            if (sceneHelp == null || !PreviewLayout || forge != null || navigation == null) return;
            sceneHelp.Show(ControlsHint());
        }

        void ShowMoreMenu(VisualElement anchor)
        {
            if (project == null || navigation == null) return;
            var menu = new GenericDropdownMenu();
            if (previousViews.Count > 0) menu.AddItem("Previous view", false, GoToPreviousView);
            else menu.AddDisabledItem("Previous view", false);
            menu.AddItem("Spectator", navigation.Spectator, ToggleSpectator);
            menu.AddItem("Full screen (F11)", Screen.fullScreenMode != FullScreenMode.Windowed, ToggleFullScreen);
            menu.AddItem("Controls", false, ShowControls);
            menu.DropDown(anchor.worldBound, anchor, DropdownMenuSizeMode.Content);
        }

        void GoToPreviousView()
        {
            if (previousViews.Count == 0) return;
            var pose = previousViews[previousViews.Count - 1];
            previousViews.RemoveAt(previousViews.Count - 1);
            GoTo(pose, null);
        }

        void ToggleSpectator()
        {
            navigation.ReleasePointer();
            navigation.Spectator = !navigation.Spectator;
            UpdateContext();
            ShowControls();
        }

        // F11 and ⋯ → Full screen: the whole display, and back to the window's last size. Not remembered.
        void ToggleFullScreen()
        {
            if (Screen.fullScreenMode == FullScreenMode.Windowed)
            {
                windowedSize = new Vector2Int(Screen.width, Screen.height);
                Screen.SetResolution(Display.main.systemWidth, Display.main.systemHeight, FullScreenMode.FullScreenWindow);
            }
            else Screen.SetResolution(windowedSize.x, windowedSize.y, FullScreenMode.Windowed);
        }
    }
}
