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
        const string WalkHint = "Right-click: look around · WASD: move · Shift: faster · Right-click again or Esc: free the mouse";
        const string WalkCapturedHint = "WASD: move · Shift: faster · Right-click or Esc: free the mouse";
        const string FlyHint = "Right-click: look around · WASD: move · Shift: up · Ctrl: down · Right-click again or Esc: free the mouse";
        const string FlyCapturedHint = "WASD: move · Shift: up · Ctrl: down · Right-click or Esc: free the mouse";
        const string EquipmentHint = " · Left-click or E: use what the centre dot is on";
        // A dot's click area in pixels (spec "Noktalar"; the dot itself is about 10 px).
        const float DotSpan = 28;

        VisualElement toolbar, statusbar, pikoWindow, explorerContent;
        SceneHap hap;
        SceneDrawer drawer;
        SceneDots dots;
        ScenePointCard sceneCard;
        // What the card points at, in the world; null while it is closed.
        Vector3? cardAnchor;
        bool cardAnchorWasOnScreen, cardAvoidsHandset, capturedLastFrame;
        Vector3 cardEye;
        Quaternion cardTurn;
        float cardStageHeight;
        static readonly string[] PikoParts = { "piko-capsule", "piko-avatar", "piko-chat-panel", "piko-practice-help", "piko-scene-chat", "piko-scene-ask" };
        Button listButton;
        readonly List<(string Id, string Title, Vector2 Screen)> dotPoints = new List<(string Id, string Title, Vector2 Screen)>();
        FadingLabel sceneHelp;
        bool forgeWasRunning;
        // The window before full screen, its size and whether it was maximized; the first values are for an app that
        // starts in full screen.
        Vector2Int windowedSize = new Vector2Int(1440, 900);
        FullScreenMode windowedMode = FullScreenMode.Windowed;

        bool PreviewLayout => project != null && !editing && equipmentPractice == null;
        // Where a point's content goes: the card in Preview, the Inspector in the Editor and the practice room.
        VisualElement details => PreviewLayout && sceneCard != null ? sceneCard.Details : inspector;
        bool DetailsOpen => PreviewLayout ? sceneCard != null && sceneCard.Shown && !sceneCard.AsLabel : inspectorOpen;
        // Preview's dots: not while Watch build plays or an exam runs, nor with Points off.
        bool DotsShown => PreviewLayout && forge == null && (!Running || trainingRunner.CurrentVisit != null) && settings.showPoints && !TrainingPanelOpen;

        // Over the stage, above the marker layer and below what scenes add later (Piko, training cards, the build).
        void BuildScenePreview()
        {
            // The points sit lowest, right over the marker layer: the list, the labels and the bar cover them.
            dots = new SceneDots(stage);
            dots.PointClicked += id => ActivateHotspot(id, moveToArea: false);
            dots.ClusterClicked += GlideToCluster;
            // The selected point's card, above the points and below the list, the labels and the bar.
            sceneCard = new ScenePointCard(stage, SceneKeepOut);
            sceneCard.Closed += () => CloseCard();
            sceneCard.Previous += () => StepPoint(-1);
            sceneCard.Next += () => StepPoint(1);
            sceneCard.Listen += () =>
            {
                if (project == null || !sceneCard.Shown || Running || selectedHotspot == null) return;
                pikoScene?.TogglePoint(project.editor.hotspots.Find(s => s.id == selectedHotspot));
            };
            var helpRow = Box("scene-help-row"); helpRow.pickingMode = PickingMode.Ignore; stage.Add(helpRow);
            sceneHelp = new FadingLabel(helpRow, "scene-help");
            drawer = new SceneDrawer(stage);
            Movable(drawer.Element, "scene-drawer", stretched: true);
            BuildTrainingPanel();
            hap = new SceneHap(stage);
            hap.AddButton(SceneHap.Place.Home, "hap-home", "Home", () => GoHome(false));
            hap.AddSceneName();
            hap.AddButton(SceneHap.Place.Modes, "hap-explore", "Exploration", () => CloseTrainingPanel(), "Move freely and inspect the points");
            hap.AddButton(SceneHap.Place.Modes, "hap-training", "Training", OpenTrainingPanel, "Practice and exams for this scene");
            hap.AddButton(SceneHap.Place.Modes, "hap-editor", "Editor", () => SetMode(true), "Edit the scene, points and training");
            hap.AddButton(SceneHap.Place.Modes, "hap-library", "Library", () => { SetMode(true); ShowLibrary(); }, "Add models to this scene");
            hap.AddButton(SceneHap.Place.View, "hap-help", "?", ShowControls, "Show the controls");
            hap.AddButton(SceneHap.Place.View, "hap-full", null, ToggleFullScreen, "Full screen (F11)", StudioIconKind.FullScreen);
            listButton = hap.AddButton(SceneHap.Place.Around, "hap-list", "List", ToggleDrawer, "Areas and points");
            hap.AddButton(SceneHap.Place.Around, "hap-overview", "Overview", ReturnToOverview, "See the whole scene");
            hap.AddButton(SceneHap.Place.Around, "hap-back", null, GoToPreviousView, "Previous view", StudioIconKind.Back);
            hap.AddButton(SceneHap.Place.Around, "hap-spectator", "Spectator", ToggleSpectator, "Fly through the scene; lit while it is on", StudioIconKind.Move).AddToClassList("hap-spectator");
            hap.AddButton(SceneHap.Place.Around, "hap-stand", "Stand up", StandUp, "You are sitting; W, A, S or D stands up too").AddToClassList("hap-button--on");
            hap.AddButton(SceneHap.Place.Points, "hap-points", null, TogglePoints, "Show or hide points (H)", StudioIconKind.Points);
            hap.AddButton(SceneHap.Place.Points, "hap-prev", "‹", () => StepPoint(-1), "Previous point").AddToClassList("hap-step");
            hap.AddPointTitle();
            hap.AddButton(SceneHap.Place.Points, "hap-next", "›", () => StepPoint(1), "Next point").AddToClassList("hap-step");
            hap.AddButton(SceneHap.Place.Points, "hap-practice", "Practice", PracticeChosenPoint, "Practise the chosen device or lesson").AddToClassList("hap-practice");
            ShowSceneTab();
            // A narrow window puts the bottom left controls above the points.
            stage.RegisterCallback<GeometryChangedEvent>(e => stage.EnableInClassList("stage--compact", e.newRect.width < 1340f));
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
            // The Inspector does not open in Preview: the selected point's card takes its place.
            if (preview) { sidebar.style.display = DisplayStyle.None; inspector.style.display = DisplayStyle.None; }
            else HideSceneCard();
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
            if (!preview || building) sceneHelp.Hide();
            else if (forgeWasRunning) ShowControls();
            forgeWasRunning = building;
            bool visible = preview && !building && !Running;
            if (!visible) { CloseDrawer(); CloseClusterList(); CloseTrainingPanel(); }
            if (!DotsShown) dots.Clear();
            // The card grows as far as the scene allows; past that its text scrolls.
            float stageHeight = stage.contentRect.height;
            if (stageHeight > 0 && Mathf.Abs(stageHeight - cardStageHeight) > .5f) { cardStageHeight = stageHeight; sceneCard.SetMaxHeight(stageHeight - 32); }
            hap.Update(visible, navigation != null && navigation.Captured, !TrainingPanelOpen);
            if (visible)
            {
                hap.SetSceneName(project.title); UpdatePointBar();
                if (pikoWindow == null || pikoWindow.panel == null) pikoWindow = stage.Q("piko-scene-window");
                hap.KeepAbove(pikoWindow);
            }
            if (preview && navigation != null) sceneHelp.SetText(ControlsHint());
        }

        // List on the control bar: the areas and points over the left of the scene. A choice, Esc or a click on the
        // scene closes it.
        void ToggleDrawer()
        {
            if (drawer == null || !PreviewLayout || CloseDrawer()) return;
            CloseTrainingPanel();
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
                if (spot.id == selectedHotspot || !PointOpen(spot.id)) continue;
                var world = HotspotWorldPosition(spot);
                if (spot.zoneId != activeArea && (world - eye).sqrMagnitude > PreviewHotspotDistance * PreviewHotspotDistance) continue;
                if (spot.zoneId != activeArea && Hidden(eye, world)) continue;
                if (selectedEquipment != null && EquipmentForHotspot(spot) == selectedEquipment) continue;
                var viewport = navigation.View.WorldToViewportPoint(world);
                if (viewport.z <= navigation.View.nearClipPlane || viewport.x < 0 || viewport.x > 1 || viewport.y < 0 || viewport.y > 1) continue;
                var rect = new Rect(viewport.x * size.x - DotSpan / 2, (1 - viewport.y) * size.y - DotSpan / 2, DotSpan, DotSpan);
                if (spot.targetNode == "NR_Bed_Controls" && !PlaceHandsetMarker(ref rect, size)) continue;
                dotPoints.Add((spot.id, spot.title, rect.center));
            }
            dots.Render(dotPoints);
            dots.Aim(navigation.Captured && !ResultCardShown ? size / 2 : (Vector2?)null);
        }

        // Something stands between the eye and the point; what the point sits on does not count.
        static bool Hidden(Vector3 eye, Vector3 point)
        {
            var toward = point - eye; float distance = toward.magnitude;
            return distance > .5f && Physics.Raycast(eye, toward / distance, distance - .35f, ~((1 << 30) | (1 << 31)), QueryTriggerInteraction.Ignore);
        }

        // Points on the control bar and H (Preview only): the dots come and go. The choice is kept in Studio's settings
        // for the next scenes and the next start; host.SaveSettings is not used, as it also reloads Piko's settings.
        // An open menu takes the Esc that closes it (UI Toolkit closes the menu itself, sometimes earlier in the same
        // frame): the card or the list behind it stays.
        const string MenuClass = "unity-base-dropdown";
        int menuClosedFrame = -1;

        void DropDown(GenericDropdownMenu menu, VisualElement anchor)
        {
            menu.DropDown(anchor.worldBound, anchor, DropdownMenuSizeMode.Content);
            var open = root?.panel?.visualTree.Q(className: MenuClass);
            if (open == null) return;
            open.RegisterCallback<DetachFromPanelEvent>(_ => menuClosedFrame = Time.frameCount);
            shell?.PushEscape(EscapeMenu);
        }

        bool EscapeMenu() => Time.frameCount == menuClosedFrame || root?.panel?.visualTree.Q(className: MenuClass) != null;

        void TogglePoints()
        {
            // Not while an exam or Watch build hides the points: the change would only show later.
            if (forge != null || Running) return;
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
            if (project == null || busy || navigation?.View == null || Running || equipmentPractice != null) return;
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

        // Preview shows the selection in the card beside it instead of the Inspector (spec "Nokta kartı"): a point
        // with its place in the list's order, or a device with no point of its own. Nothing selected: no card.
        void RenderSceneCard()
        {
            if (RenderSelectedEquipment()) return;
            var spot = project.editor.hotspots.Find(s => s.id == selectedHotspot);
            // During a training its own card explains the point; a second card would lie over it.
            if (spot == null || environment == null || Running) { HideSceneCard(); return; }
            var order = PointOrder.For(project.editor);
            int index = 0;
            for (int i = 0; i < order.Count; i++) if (order[i].id == spot.id) { index = i; break; }
            OpenSceneCard(index, order.Count, spot.title, spot.DescriptionIn(TrainingLanguage), HotspotWorldPosition(spot), spot.targetNode == "NR_Bed_Controls");
            if (!Running && !AddEquipmentPracticeButton(spot)) AddLessonButtons(spot);
            AddHotspotVideoPreview(spot);
            AddHotspotEquipment(spot);
        }

        // Shows (or refreshes) the card for what sits at `anchor`; Esc closes it.
        void OpenSceneCard(int index, int count, string heading, string text, Vector3 anchor, bool handset = false)
        {
            bool wasShown = sceneCard.Shown;
            cardAnchor = anchor; cardAvoidsHandset = handset;
            var view = navigation.View.transform;
            cardEye = view.position; cardTurn = view.rotation;
            var screen = AnchorOnScreen(anchor);
            cardAnchorWasOnScreen = screen != null;
            sceneCard.Show(index, count, heading, text, screen);
            // Opened during a glide with its point off the scene: the card waits, faded, until the point comes in.
            if (screen == null && navigation.Moving) sceneCard.Follow(null, true);
            if (!wasShown) shell?.PushEscape(CloseCard);
        }

        void HideSceneCard()
        {
            cardAnchor = null;
            if (sceneCard == null || !sceneCard.Shown) return;
            pikoScene?.StopPoint();
            sceneCard.Hide();
            shell?.PopEscape(CloseCard);
        }

        // ‹ and › on the card: the previous or next point in the list's order (PointOrder, worked out again each time,
        // as the Editor can change it), never past either end.
        void StepPoint(int delta)
        {
            if (project == null) return;
            var order = PointOrder.For(project.editor);
            int index = -1;
            for (int i = 0; i < order.Count; i++) if (order[i].id == selectedHotspot) { index = i; break; }
            int next = index + delta;
            if (index < 0 && order.Count > 0) { GoToPoint(delta > 0 ? order[0] : order[order.Count - 1]); return; }
            if (index < 0 || next < 0 || next >= order.Count) return;
            GoToPoint(order[next]);
        }

        // A point chosen in the list: in Preview the list closes and the camera moves only when it must (GoToPoint);
        // the Editor still opens the point at its area.
        void ChoosePoint(string id)
        {
            if (!PreviewLayout) { if (Running) ActivateHotspot(id); else FocusHotspot(id); return; }
            CloseDrawer();
            GoToPoint(project.editor.hotspots.Find(s => s.id == id));
        }

        // Previous, next and the list's points (spec "Nokta kartı"): the card takes the new point at once, and the camera
        // glides to the point's area view when that view frames it and the area is not the active one, stays when the
        // point is on the scene, and otherwise turns to the point (PointMove). Each request replaces the one before
        // it (navigationRevision), so quick presses end on the last point.
        void GoToPoint(Hotspot spot)
        {
            if (spot == null || project == null || busy || !PointOpen(spot.id) || equipmentPractice != null || navigation?.View == null) return;
            CloseClusterList();
            var area = project.editor.zones.Find(a => a.id == spot.zoneId);
            var size = stage.contentRect.size;
            float aspect = size.x > 0 && size.y > 0 ? size.x / size.y : navigation.View.aspect;
            switch (PointMove.Choose(Coordinates.ToSource(HotspotWorldPosition(spot)), area, activeArea, navigation.Capture(), aspect))
            {
                case PointMoveKind.AreaView:
                    navigation.ReleasePointer();
                    // The glide starts first, so a card whose point is off the scene waits for it. The selection stays
                    // when the camera arrives, so a card closed on the way stays closed.
                    GoTo(area.camera, area.id, null, keepSelection: true);
                    SelectPoint(spot.id);
                    break;
                case PointMoveKind.Stay:
                    navigation.ReleasePointer();
                    StopPreviewMove();
                    LeavePointZoom();
                    SelectPoint(spot.id);
                    break;
                default:
                    FocusHotspot(spot.id);
                    break;
            }
        }

        void SelectPoint(string id)
        {
            selectedHotspot = id; selectedArea = selectedEquipment = null;
            piko?.NotifyHotspotVisited(id);
            pikoScene?.StopPoint(id);
            ReachedPoint(id);
            RenderInspector();
        }

        // × and Esc: the selection goes, and with it the card.
        bool CloseCard()
        {
            if (sceneCard == null || !sceneCard.Shown) return false;
            LeavePointZoom();
            selectedHotspot = selectedEquipment = null;
            HideSceneCard();
            RenderInspector();
            return true;
        }

        // Every frame: the card follows its point. When the user moves the camera and the point leaves the screen the
        // card closes; during the camera's own glide it only fades until the point is back.
        void UpdateSceneCard()
        {
            if (sceneCard == null || !sceneCard.Shown || !cardAnchor.HasValue) return;
            sceneCard.SetListenLabel(Running || !string.IsNullOrEmpty(selectedEquipment) || pikoScene?.Present != true
                ? null : PikoText.Get(TrainingLanguage, pikoScene.Speaking ? "stop" : "listenPoint"));
            var view = navigation.View.transform;
            bool moved = view.position != cardEye || view.rotation != cardTurn;
            cardEye = view.position; cardTurn = view.rotation;
            var screen = AnchorOnScreen(cardAnchor.Value);
            // The card Piko is reading, and one the user has put somewhere, stay: only × or Esc closes them.
            if (cardAnchorWasOnScreen && screen == null && moved && !navigation.Moving && pikoScene?.ReadingPoint != true && !sceneCard.Moved) { CloseCard(); return; }
            cardAnchorWasOnScreen = screen != null;
            sceneCard.Follow(screen, navigation.Moving);
        }

        // In the scene's pixels from its top left, or null behind the camera or off the scene. The bed's handset point
        // keeps its pin clear of the handset's keys, as the dot does.
        Vector2? AnchorOnScreen(Vector3 world)
        {
            var size = stage.contentRect.size;
            if (navigation?.View == null || size.x <= 0 || size.y <= 0) return null;
            var viewport = navigation.View.WorldToViewportPoint(world);
            if (viewport.z <= navigation.View.nearClipPlane || viewport.x < 0 || viewport.x > 1 || viewport.y < 0 || viewport.y > 1) return null;
            var at = new Vector2(viewport.x * size.x, (1 - viewport.y) * size.y);
            if (!cardAvoidsHandset) return at;
            var pin = new Rect(at.x - PointCardFrame.MarkerSize / 2, at.y - PointCardFrame.MarkerSize / 2, PointCardFrame.MarkerSize, PointCardFrame.MarkerSize);
            return PlaceHandsetMarker(ref pin, size) ? pin.center : at;
        }

        // Where the card may not go: the bar (or the cursor label), Piko, the open lists and a training's card.
        IEnumerable<Rect> SceneKeepOut()
        {
            if (hap != null) foreach (var pill in hap.Covered) yield return pill;
            foreach (var part in PikoParts)
                foreach (var element in root.Query(className: part).ToList()) yield return ShownBounds(element);
            if (drawer != null) yield return drawer.Bounds;
            if (dots != null) yield return dots.ListBounds;
            yield return ShownBounds(trainingStartCard);
            yield return ShownBounds(trainingStepCard);
            yield return ShownBounds(cockpitFlightCard);
        }

        static Rect ShownBounds(VisualElement element)
        {
            if (element == null || element.panel == null || element.resolvedStyle.visibility == Visibility.Hidden) return Rect.zero;
            for (var e = element; e != null; e = e.parent) if (e.resolvedStyle.display == DisplayStyle.None) return Rect.zero;
            var bounds = element.worldBound;
            return float.IsNaN(bounds.width) ? Rect.zero : bounds;
        }

        // The middle of a device's shapes; for a bed with a handset, the handset.
        Vector3 EquipmentAnchor(EquipmentDefinition device)
        {
            if (device.kind == "bed" && handsetBounds.HasValue) return handsetBounds.Value.center;
            if (device.nodeName == null || !environment.Nodes.TryGetValue(device.nodeName, out var node)) return environment.Root.transform.position;
            Bounds? bounds = null;
            foreach (var part in node.GetComponentsInChildren<Renderer>())
            {
                var next = bounds ?? part.bounds;
                next.Encapsulate(part.bounds);
                bounds = next;
            }
            return bounds?.center ?? node.position;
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
            if (Sitting) return navigation.Captured ? "Sitting · WASD: stand up · Right-click or Esc: free the mouse" : "Sitting · Right-click: look around · WASD or Stand up: get up";
            bool device = boundEquipment != null || project?.editor?.hotspots?.Count > 0, captured = navigation.Captured;
            if (navigation.Spectator) return captured ? (device ? FlyCapturedHint + EquipmentHint : FlyCapturedHint) : (device ? FlyHint + EquipmentHint : FlyHint);
            return captured ? (device ? WalkCapturedHint + EquipmentHint : WalkCapturedHint) : (device ? WalkHint + EquipmentHint : WalkHint);
        }

        // The controls hint shows for four seconds: on entering, after Spectator and from ⋯ → Controls.
        void ShowControls()
        {
            if (sceneHelp == null || !PreviewLayout || forge != null || navigation == null) return;
            sceneHelp.Show(ControlsHint());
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

        // Lit while on: the bar's and the toolbar's buttons, and the label that stands in the bar's place while flying.
        void ShowSpectatorState()
        {
            if (navigation == null) return;
            hap?.SetOn("hap-spectator", navigation.Spectator);
            hap?.SetChip(navigation.Spectator ? "Spectator on · Right-click or Esc: free the mouse" : "Right-click or Esc: free the mouse to use the windows", navigation.Spectator);
            spectatorToggle?.EnableInClassList("spectator-on", navigation.Spectator);
        }

        // F11 and ⋯ → Full screen: the whole display, and back to the window as it was, its size or maximized. Not
        // remembered.
        void ToggleFullScreen()
        {
            var next = FullScreenToggle.Next(Screen.fullScreenMode, windowedMode);
            if (next == FullScreenMode.FullScreenWindow)
            {
                windowedMode = Screen.fullScreenMode;
                windowedSize = new Vector2Int(Screen.width, Screen.height);
                Screen.SetResolution(Display.main.systemWidth, Display.main.systemHeight, next);
            }
            else Screen.SetResolution(windowedSize.x, windowedSize.y, next);
        }
    }
}
