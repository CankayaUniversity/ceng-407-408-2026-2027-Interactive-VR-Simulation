using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;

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
        // A dot's click area in pixels (spec "Noktalar"; the dot itself is about 10 px).
        const float DotSpan = 28;

        VisualElement toolbar, statusbar, pikoChat, explorerContent;
        SceneHap hap;
        SceneDrawer drawer;
        SceneDots dots;
        Button listButton;
        readonly List<(string Id, string Title, Vector2 Screen)> dotPoints = new List<(string Id, string Title, Vector2 Screen)>();
        FadingLabel sceneTitle, sceneHelp;
        bool forgeWasRunning;
        // The window's size before full screen; the first value is for an app that starts in full screen.
        Vector2Int windowedSize = new Vector2Int(1440, 900);

        bool PreviewLayout => project != null && !editing && equipmentPractice == null;
        // Preview's dots: not while Watch build plays or an exam runs, nor with Points off.
        bool DotsShown => PreviewLayout && forge == null && activeExam == null && settings.showPoints;

        // Over the stage, above the marker layer and below what scenes add later (Piko, training cards, the build).
        void BuildScenePreview()
        {
            // The points sit lowest, right over the marker layer: the list, the labels and the bar cover them.
            dots = new SceneDots(stage);
            dots.PointClicked += id => ActivateHotspot(id, moveToArea: false);
            dots.ClusterClicked += GlideToCluster;
            sceneTitle = new FadingLabel(stage, "scene-title");
            StudioTheme.ApplyDisplay(sceneTitle.Element);
            var helpRow = Box("scene-help-row"); helpRow.pickingMode = PickingMode.Ignore; stage.Add(helpRow);
            sceneHelp = new FadingLabel(helpRow, "scene-help");
            drawer = new SceneDrawer(stage);
            hap = new SceneHap(stage);
            hap.AddButton("hap-points", "Points", TogglePoints, "Show or hide points (H)");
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
            if (!preview) { CloseDrawer(); CloseClusterList(); }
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
            if (!visible) { CloseDrawer(); CloseClusterList(); }
            if (!DotsShown) dots.Clear();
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

        // Preview's dots (spec "Noktalar"), every frame: the points in range (the active area's, or nearer than 2 m),
        // in front of the camera and on the scene, except the selected point and the selected device's.
        void UpdateDots()
        {
            dotPoints.Clear();
            var size = stage.contentRect.size;
            var eye = navigation.View.transform.position;
            foreach (var spot in project.editor.hotspots)
            {
                if (spot.id == selectedHotspot) continue;
                var world = HotspotWorldPosition(spot);
                if (spot.zoneId != activeArea && (world - eye).sqrMagnitude > PreviewHotspotDistance * PreviewHotspotDistance) continue;
                if (selectedEquipment != null && EquipmentForHotspot(spot) == selectedEquipment) continue;
                var viewport = navigation.View.WorldToViewportPoint(world);
                if (viewport.z <= navigation.View.nearClipPlane || viewport.x < 0 || viewport.x > 1 || viewport.y < 0 || viewport.y > 1) continue;
                var rect = new Rect(viewport.x * size.x - DotSpan / 2, (1 - viewport.y) * size.y - DotSpan / 2, DotSpan, DotSpan);
                if (spot.targetNode == "NR_Bed_Controls" && !PlaceHandsetMarker(ref rect, size)) continue;
                dotPoints.Add((spot.id, spot.title, rect.center));
            }
            dots.Render(dotPoints);
        }

        // Points on the control bar and H (Preview only): the dots come and go. The choice is kept in Studio's settings
        // for the next scenes and the next start; host.SaveSettings is not used, as it also reloads Piko's settings.
        void TogglePoints()
        {
            settings.showPoints = !settings.showPoints;
            hap.SetOn("hap-points", settings.showPoints);
            if (!settings.showPoints) { dots.Clear(); CloseClusterList(); }
            try { settings.Save(StudioPaths.SettingsFile); }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) { Message("Could not save the settings: " + error.Message); }
        }

        // A cluster's click: the camera glides toward the cluster's centre until its points part on the screen, and no
        // nearer than 0.35 m (ClusterApproach). If they still do not part there, a small list of them opens beside it.
        void GlideToCluster(IReadOnlyList<string> ids)
        {
            if (project == null || busy || navigation?.View == null || activeExam != null || equipmentPractice != null) return;
            var spots = new List<Hotspot>();
            var members = new List<float[]>();
            foreach (var id in ids)
            {
                var spot = project.editor.hotspots.Find(s => s.id == id);
                if (spot == null) continue;
                spots.Add(spot);
                members.Add(Coordinates.ToSource(HotspotWorldPosition(spot)));
            }
            if (spots.Count == 0) return;
            CloseClusterList();
            navigation.ReleasePointer();
            var size = stage.contentRect.size;
            var (pose, separated) = ClusterApproach.For(navigation.Capture(), members, new ScreenSize(size.x, size.y));
            int request = ++navigationRevision;
            var origin = navigation.Capture();
            navigation.MoveTo(pose, result =>
            {
                if (!FinishPreviewMove(request, result) || result != DesktopMoveResult.Completed) return;
                previousViews.Add(origin); if (previousViews.Count > 16) previousViews.RemoveAt(0);
                if (!separated) ShowClusterList(spots);
            }, ignoreObstacles: true);
        }

        // The list of a cluster that does not part, at the cluster's centre on the screen. Esc closes it.
        void ShowClusterList(List<Hotspot> spots)
        {
            var size = stage.contentRect.size;
            var centre = Vector2.zero;
            foreach (var spot in spots)
            {
                var viewport = navigation.View.WorldToViewportPoint(HotspotWorldPosition(spot));
                centre += new Vector2(viewport.x * size.x, (1 - viewport.y) * size.y);
            }
            dots.ShowList(spots.Select(s => (Id: s.id, Title: s.title)).ToList(), centre / spots.Count);
            shell?.PushEscape(CloseClusterList);
        }

        bool CloseClusterList()
        {
            if (dots == null || !dots.ListOpen) return false;
            dots.HideList();
            shell?.PopEscape(CloseClusterList);
            return true;
        }

        // A press outside the cluster's list closes it; one on the scene itself ends there, as with List.
        bool CloseClusterListFromPress(PointerDownEvent evt)
        {
            if (dots == null || !dots.ListOpen || dots.ListBounds.Contains(evt.position)) return false;
            CloseClusterList();
            if (evt.target != stage) return false;
            evt.StopPropagation();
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
