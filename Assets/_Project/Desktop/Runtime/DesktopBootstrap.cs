using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;
using Pose = WorkplaceStudio.Core.Pose;

namespace WorkplaceStudio.Desktop
{
    public sealed partial class DesktopBootstrap : MonoBehaviour, ITrainingActions
    {
        const float PreviewHotspotDistance = 6f;
        const float HotspotPinDiameter = 44f;

        VisualElement root, stage, tree, markerLayer, modal, workspace, workspaceBody, dashboard, sidebar;
        ScrollView inspector;
        Label status, contextLabel, titleLabel, modeLabel, movementHelp;
        Button spectatorToggle, trainingTab, libraryButton;
        Button previewButton, editorButton, explorerToggle, inspectorToggle, focusToggle;
        UIDocument document;
        PanelSettings panel;
        Catalogue catalogue;
        TrainingProject project;
        LoadedScene environment;
        DesktopNavigation navigation;
        DesktopInputGate inputGate;
        CancellationTokenSource loading;
        readonly Dictionary<Hotspot, Button> pins = new Dictionary<Hotspot, Button>();
        readonly List<Pose> previousViews = new List<Pose>();
        (Pose CloseUp, Pose RoomView, string RoomArea, int Revision, bool PointZoom)? previewFocus;
        string sourceModel, projectDirectory, activeArea, selectedArea, selectedHotspot;
        bool editing, dirty, placing, destroyed, allowQuit, busy;
        bool explorerOpen = true, inspectorOpen, focusView, explorerBeforeFocus, inspectorBeforeFocus;
        int navigationRevision, statusRevision;
        IVisualElementScheduledItem statusReset;
        PikoPortrait piko;
        StudioShell shell;
        Light environmentLight;
        RenderPipelineAsset previousPipeline, previousQualityPipeline;
        AmbientMode previousAmbientMode;
        Color previousAmbientLight;
        // WORKPLACE_STUDIO_PROJECTS (or WORKPLACE_STUDIO_DATA) points saving elsewhere, for example to a temporary folder in tests.
        string ProjectsDirectory => StudioPaths.Projects;

        void Awake()
        {
            StudioPaths.Configure(Directory.GetParent(Application.dataPath)?.FullName);
            Debug.Log(StudioPaths.Describe());
            PikoAiConfig.Secrets = new DpapiSecretStore(Environment.GetEnvironmentVariable("WORKPLACE_SECRETS_DIR")); // unset: the real folder; tests set a temporary one
            previousPipeline = GraphicsSettings.defaultRenderPipeline; previousQualityPipeline = QualitySettings.renderPipeline;
            var desktopPipeline = Resources.Load<RenderPipelineAsset>("DesktopPipeline");
            if (desktopPipeline != null) { GraphicsSettings.defaultRenderPipeline = desktopPipeline; QualitySettings.renderPipeline = desktopPipeline; }
            Application.targetFrameRate = 60;
            fpsLog = Environment.GetCommandLineArgs().Contains("--fps-log");
            var rig = new GameObject("Desktop input adapter"); rig.transform.SetParent(transform);
            navigation = rig.AddComponent<DesktopNavigation>(); navigation.Initialize();
            // Equipment sounds are heard from the learner's camera.
            if (FindAnyObjectByType<AudioListener>() == null) navigation.View.gameObject.AddComponent<AudioListener>();
            previousAmbientMode = RenderSettings.ambientMode; previousAmbientLight = RenderSettings.ambientLight;
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(.5f, .53f, .6f);
            var lightRoot = new GameObject("Environment key light"); lightRoot.transform.SetParent(transform);
            environmentLight = lightRoot.AddComponent<Light>(); environmentLight.type = LightType.Directional; environmentLight.intensity = 1.6f;
            environmentLight.cullingMask = ~(1 << 30); lightRoot.transform.rotation = Quaternion.Euler(45, -35, 0);
            document = gameObject.AddComponent<UIDocument>();
            panel = ScriptableObject.CreateInstance<PanelSettings>();
            panel.scaleMode = PanelScaleMode.ConstantPixelSize; panel.scale = 1;
            panel.themeStyleSheet = Resources.Load<ThemeStyleSheet>("DesktopRuntimeTheme"); document.panelSettings = panel;
            root = document.rootVisualElement; root.name = "studio";
            StudioTheme.Apply(root, true);
            var style = Resources.Load<StyleSheet>("DesktopControls"); if (style != null) root.styleSheets.Add(style);
            var studioStyle = Resources.Load<StyleSheet>("Studio"); if (studioStyle != null) root.styleSheets.Add(studioStyle);
            StudioTheme.LoadFonts(); StudioTheme.ApplyBody(root);
            try
            {
                var content = Resources.Load<TextAsset>("DesktopCatalogue");
                if (content == null) throw new InvalidDataException("Desktop content catalogue was not found.");
                catalogue = TrainingJson.Read<Catalogue>(content.text);
                if (catalogue.formatVersion != 1) throw new InvalidDataException("Unsupported content catalogue version.");
                // The shipped rooms are formatVersion 1: their bed lessons become trainings here, as an opened project's do.
                foreach (var item in catalogue.environments) { TrainingMigration.Upgrade(item); TrainingValidation.Project(item); }
                NursingPack.ConfigureLibrary(catalogue, Application.streamingAssetsPath);
                settings = StudioSettings.Load(StudioPaths.SettingsFile);
                StudioTheme.Apply(root, StudioTheme.StartupDark(settings));
                root.EnableInClassList("reduce-motion", settings.reduceMotion);
                recent = RecentScenes.Load(StudioPaths.RecentFile);
                // Scenes deleted more than 30 days ago leave the trash, off the main thread.
                var projects = ProjectsDirectory;
                Forget(System.Threading.Tasks.Task.Run(() => SceneTrash.Purge(projects, DateTime.UtcNow, TimeSpan.FromDays(30))));
                BuildShell(); RefreshScenes();
                home = new HomeScreen(this);
                ShowHome();
                piko = gameObject.AddComponent<PikoPortrait>();
                piko.Initialize(root, Message, () => navigation?.ReleasePointer(), FocusHotspot);
                piko.SetLanguage(PikoText.Parse(settings.pikoLanguage));
                piko.DescribeScreen = DescribeScreen;
                if (project == null) piko.Attach(shell.Home);
                WindowsFileDrop.Dropped += FilesDropped;
                WindowsFileDrop.Enable();
                // The engine's status is checked once at the start, so Create and the library know whether Atelier is ready.
                CheckEngine();
            }
            catch (Exception error) { root.Add(new Label("Could not start the application: " + error.Message)); }
            Application.wantsToQuit += WantsToQuit;
            StartHudTourIfRequested();
        }

        static VisualElement Box(string className)
        {
            var element = new VisualElement(); element.AddToClassList(className); return element;
        }
        static Label Label(string text, string className = null)
        {
            var label = new Label(text); if (className != null) label.AddToClassList(className); return label;
        }
        static Button Button(string text, Action action, string className = null)
        {
            var button = new Button(action) { text = text }; if (className != null) button.AddToClassList(className); return button;
        }
        void BuildShell()
        {
            // The top bar and the screen layers; the window's own close button replaces Exit (WantsToQuit guards unsaved work).
            shell = new StudioShell(root);
            // Piko's free voice tools are fetched at the first start (a card in the corner shows the progress).
            PikoVoiceSetup.Begin(shell.Overlay);
            shell.SetLinks(ScenesLink, () => ShowCreate(shell.TopBar.Q("topbar-create")), () => ShowSettings(shell.TopBar.Q("topbar-settings")));
            // The dashboard element now carries only the photo screen; the home screen lives in the shell's Home layer.
            dashboard = Box("dashboard"); dashboard.AddToClassList("studio-below-bar"); root.Insert(0, dashboard);
            workspace = Box("workspace"); workspace.AddToClassList("studio-below-bar"); root.Insert(1, workspace);
            // One toolbar: the project and its mode on the left, view tools in the middle,
            // lessons and saving on the right.
            toolbar = Box("toolbar"); titleLabel = Label("", "workspace-title"); toolbar.Add(titleLabel);
            VisualElement Group(string className = "toolbar-group") { var group = Box(className); toolbar.Add(group); return group; }
            var modes = Group("segmented");
            previewButton = Button("Exploration", () => SetMode(false), "selectable"); editorButton = Button("Editor", () => SetMode(true), "selectable"); modes.Add(previewButton);
            trainingTab = Button("Training", OpenTrainingPanel, "selectable"); modes.Add(trainingTab); modes.Add(editorButton);
            toolbar.Add(Box("toolbar-separator"));
            var views = Group();
            views.Add(Button("Overview", ReturnToOverview));
            views.Add(Button("Previous view", GoToPreviousView));
            spectatorToggle = Button("Spectator", ToggleSpectator); spectatorToggle.tooltip = "Fly through the scene"; views.Add(spectatorToggle);
            toolbar.Add(Box("toolbar-separator"));
            var panels = Group();
            explorerToggle = Button("Explorer", () => { explorerOpen = !explorerOpen; focusView = false; UpdatePanels(); }, "selectable");
            explorerToggle.tooltip = "Show or hide Scene Explorer"; panels.Add(explorerToggle);
            inspectorToggle = Button("Inspector", () => { inspectorOpen = !inspectorOpen; focusView = false; UpdatePanels(); }, "selectable");
            inspectorToggle.tooltip = "Show or hide Inspector"; panels.Add(inspectorToggle);
            focusToggle = Button("Focus view", ToggleFocusView, "selectable"); focusToggle.tooltip = "Use the full workspace for the 3D environment"; panels.Add(focusToggle);
            toolbar.Add(Box("toolbar-spacer"));
            var lessons = Group("toolbar-actions");
            libraryButton = Button("Library", ToggleLibrary, "lesson-button"); libraryButton.AddToClassList("selectable"); lessons.Add(libraryButton);
            trainingButton = Button("Edit training", () => { if (editing) ToggleTrainingEditor(); else OpenTrainingPanel(); }, "lesson-button"); trainingButton.AddToClassList("selectable"); lessons.Add(trainingButton);
            lessons.Add(Button("Save", SaveProject, "primary"));
            workspace.Add(toolbar);
            var body = workspaceBody = Box("workspace-body"); workspace.Add(body);
            sidebar = Box("sidebar"); sidebar.Add(Label("Scene Explorer", "panel-title"));
            // The search and the tree; in Preview they move to the list over the scene (DesktopScenePreview).
            explorerContent = Box("explorer-content"); sidebar.Add(explorerContent);
            var search = new TextField { label = "Find an area or point" }; search.AddToClassList("explorer-search"); search.RegisterValueChangedCallback(_ => RenderTree(search.value)); explorerContent.Add(search);
            tree = new ScrollView(); tree.AddToClassList("tree"); explorerContent.Add(tree); body.Add(sidebar);
            stage = Box("stage"); stage.focusable = true; body.Add(stage);
            // A narrow stage (Now | Draft at 900 px) has no room for the equipment badge beside Piko's strip.
            stage.RegisterCallback<GeometryChangedEvent>(e => stage.EnableInClassList("stage--narrow", e.newRect.width < 420f));
            stage.RegisterCallback<GeometryChangedEvent>(_ => UpdateViewport());
            stage.RegisterCallback<PointerDownEvent>(OnStagePointer);
            stage.RegisterCallback<PointerMoveEvent>(OnStagePointerMove);
            stage.RegisterCallback<PointerUpEvent>(OnStagePointerUp);
            stage.RegisterCallback<PointerCaptureOutEvent>(OnStagePointerCaptureOut);
            RegisterDeviceLibraryInput();
            markerLayer = Box("marker-layer"); markerLayer.pickingMode = PickingMode.Ignore; stage.Add(markerLayer);
            movementHelp = Label("Right-click: capture mouse · WASD: move · Shift: faster · Right-click or Esc: free the mouse", "stage-help"); movementHelp.pickingMode = PickingMode.Ignore; stage.Add(movementHelp);
            inspector = new ScrollView(); inspector.AddToClassList("inspector"); body.Add(inspector);
            statusbar = Box("statusbar"); status = Label("", "status"); contextLabel = Label("", "context"); modeLabel = Label("", "mode-note");
            statusbar.Add(status); statusbar.Add(contextLabel); statusbar.Add(modeLabel); workspace.Add(statusbar);
            root.RegisterCallback<GeometryChangedEvent>(_ => UpdateViewport());
            inputGate = new DesktopInputGate(root, () => navigation.Captured, stage);
            root.RegisterCallback<KeyDownEvent>(OnRootKeyDown, TrickleDown.TrickleDown);
            BuildScenePreview();
            UpdatePanels();
        }
        void UpdatePanels()
        {
            sidebar.style.display = explorerOpen && !RunningExam && equipmentPractice == null ? DisplayStyle.Flex : DisplayStyle.None;
            inspector.style.display = inspectorOpen && equipmentPractice == null ? DisplayStyle.Flex : DisplayStyle.None;
            explorerToggle.EnableInClassList("selected", explorerOpen);
            inspectorToggle.EnableInClassList("selected", inspectorOpen);
            focusToggle.EnableInClassList("selected", focusView);
            focusToggle.text = focusView ? "Exit focus" : "Focus view";
            UpdatePreviewLayout();
        }
        void ToggleFocusView()
        {
            if (!focusView)
            { explorerBeforeFocus = explorerOpen; inspectorBeforeFocus = inspectorOpen; explorerOpen = inspectorOpen = false; focusView = true; }
            else
            { explorerOpen = explorerBeforeFocus; inspectorOpen = inspectorBeforeFocus; focusView = false; }
            UpdatePanels();
        }
        void RevealInspector() { inspectorOpen = true; focusView = false; UpdatePanels(); }
        // Opens a project that is not in the strip (a generated scene, a saved folder or a model from disk).
        async Task Open(TrainingProject next, string model, string directory, bool fit = false)
        {
            loading?.Cancel(); loading?.Dispose(); loading = new CancellationTokenSource(); var token = loading.Token;
            int revision = ++enterRevision; backdropRevision++;
            loadForBackdrop = false; loadKey = directory != null ? SceneKeys.Folder(directory) : null; lastLoadError = null;
            ShowLoading(next.title);
            var load = loadTask = LoadEnvironment(next, model, directory, fit, token);
            bool ready = await load;
            if (destroyed || revision != enterRevision || token.IsCancellationRequested) return;
            if (ready) EnterWorkspace(); else OpenFailed(lastLoadError);
        }
        // Loads a scene without entering it: checks the project, loads the model, sets the light and puts the camera at
        // the overview. The previous scene is hidden meanwhile; it is disposed on success and shown again on failure.
        async Task<bool> LoadEnvironment(TrainingProject next, string model, string directory, bool fit, CancellationToken token)
        {
            // The run ends before the old scene goes: the cockpit's cabin lives under the aircraft node, outside the scene root.
            StopTraining();
            navigationRevision++; navigation.CancelMove(); navigation.ReleasePointer(); navigation.Ready = false; busy = true;
            StopForge(); ResetHotspotVideo();
            if (environment != null) environment.Root.SetActive(false);
            LoadedScene loaded = null;
            try
            {
                TrainingValidation.Project(next);
                NursingProjectFixes.RefreshDescriptions(next, catalogue);
                await Task.Yield(); loaded = await LocalSceneLoader.Load(model, next, token);
                token.ThrowIfCancellationRequested(); if (destroyed) throw new OperationCanceledException();
                CloseSession();
                environment?.Dispose(); environment = loaded; loaded = null;
                ClearPendingVideos();
                loadedProject = next; sourceModel = model; projectDirectory = directory;
                loadedKey = KeyFor(next, directory, fit);
                ConfigureEnvironmentLighting();
                OpenSession(next);
                activeArea = selectedArea = selectedHotspot = null; previousViews.Clear(); editing = false; dirty = fit;
                previewFocus = null;
                if (fit)
                {
                    var bounds = environment.Bounds; var eye = bounds.center + new Vector3(0, bounds.extents.y * .2f, Mathf.Max(2, bounds.extents.magnitude * 1.8f));
                    next.overview = new Pose { position = Coordinates.ToSource(eye), target = Coordinates.ToSource(bounds.center), fovDegrees = 60 };
                }
                navigation.View.enabled = true; navigation.Spectator = next.navigationMode != "walking";
                navigation.ConfigureForEnvironment(next.environmentId, ContentPacks.WalkSpeed(environment));
                navigation.Apply(next.overview); busy = false;
                CaptureThumbnailSoon();
                return true;
            }
            catch (OperationCanceledException) { loaded?.Dispose(); return false; }
            catch (Exception error)
            {
                loaded?.Dispose(); if (destroyed || token.IsCancellationRequested) return false;
                busy = false; lastLoadError = error.Message;
                if (environment != null) environment.Root.SetActive(true);
                return false;
            }
        }
        void SetMode(bool edit)
        {
            if (project == null || busy || equipmentPractice != null) return;
            CloseDrawer();
            CloseClusterList();
            itemPicker?.Close();
            StopTraining();
            libraryPlacer?.Cancel(null);
            if (!edit) trainingEditor?.Close();
            navigationRevision++; navigation.CancelMove(); navigation.ReleasePointer(); editing = edit; placing = false;
            if (edit) previewFocus = null;
            selectedArea = selectedHotspot = null; previewButton.EnableInClassList("selected", !edit); editorButton.EnableInClassList("selected", edit);
            selectedEquipment = null;
            inspectorOpen = edit; focusView = false; UpdatePanels();
            RenderTree(); RenderInspector(); RenderMarkers(); UpdateContext();
        }
        void RenderTree(string query = "")
        {
            tree.Clear(); listPictureQueue.Clear(); if (project == null || Running) return;
            AddEquipmentTree();
            if (editing)
            {
                tree.Add(Button("Save an area", () => AreaForm(null, null), "tree-action"));
                tree.Add(Button("Add information point", StartPlacing, "tree-action"));
                tree.Add(Button("Library", () => ShowLibrary(), "tree-action"));
            }
            tree.Add(Button("Environment overview", ReturnToOverview, "tree-item"));
            var visible = new HashSet<string>(); string term = query.Trim();
            if (term.Length > 0)
            {
                foreach (var area in project.editor.zones.Where(a => a.title.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0))
                    foreach (var ancestor in AreaHierarchy.Path(project.editor, area.id)) visible.Add(ancestor.id);
                foreach (var spot in project.editor.hotspots.Where(s => s.title.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0))
                    foreach (var ancestor in AreaHierarchy.Path(project.editor, spot.zoneId)) visible.Add(ancestor.id);
            }
            Action<VisualElement, string> add = null;
            add = (parent, parentId) =>
            {
                foreach (var area in AreaHierarchy.Children(project.editor, parentId))
                {
                    if (term.Length > 0 && !visible.Contains(area.id)) continue;
                    var childrenAreas = AreaHierarchy.Children(project.editor, area.id);
                    var spots = project.editor.hotspots.Where(s => s.zoneId == area.id).ToList();
                    bool collapseSinglePoint = !editing && childrenAreas.Count == 0 && spots.Count == 1 &&
                        string.Equals(area.title?.Trim(), spots[0].title?.Trim(), StringComparison.OrdinalIgnoreCase);
                    // An area heading with its points indented beneath it; nested areas indent further.
                    // In the scene list, an area with a single same-named point collapses to one row.
                    var branch = Box("area-branch");
                    if (collapseSinglePoint)
                    {
                        var single = spots[0];
                        branch.Add(WithPicture(Button(area.title, () => ChoosePoint(single.id), "tree-item"), "point-" + single.id, null, () => CloseView(single, false, false)));
                    }
                    else
                    {
                        branch.Add(Button(area.title, () => { if (editing) FrameArea(area); else OpenArea(area.id); }, "tree-item"));
                        foreach (var spot in spots)
                            if (term.Length == 0 || spot.title.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0 || area.title.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0)
                                branch.Add(WithPicture(Button("• " + spot.title, () => ChoosePoint(spot.id), "point-item"), "point-" + spot.id, null, () => CloseView(spot, false, false)));
                    }
                    var children = Box("area-children"); branch.Add(children);
                    add(children, area.id); parent.Add(branch);
                }
            };
            add(tree, null);
            var unassigned = project.editor.hotspots.Where(s => s.zoneId == null || !project.editor.zones.Any(a => a.id == s.zoneId)).ToList();
            if (unassigned.Count > 0) tree.Add(Label("Unassigned points", "section-title"));
            foreach (var spot in unassigned) if (term.Length == 0 || spot.title.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0)
                tree.Add(WithPicture(Button("• " + spot.title, () => ChoosePoint(spot.id), "point-item"), "point-" + spot.id, null, () => CloseView(spot, false, false)));
            if (project.attribution != null)
                tree.Add(Label("Source: " + project.attribution.author + " · " + project.attribution.license + "\n" + project.attribution.sourceUrl, "attribution"));
        }
        public void ReturnToOverview()
        {
            CloseDrawer();
            if (project == null || busy) return;
            GoTo(project.overview, null);
        }
        public void OpenArea(string id)
        {
            CloseDrawer();
            if (project == null || busy) return;
            var area = project.editor.zones.Find(a => a.id == id); if (area != null) GoTo(area.camera, id);
        }
        // With keepSelection the point chosen for the glide stays selected when the camera arrives (GoToPoint).
        void GoTo(Pose pose, string area, Action after = null, bool keepSelection = false)
        {
            CloseClusterList();
            // During a run only the glide to the current visit step's point goes (GoToPoint lets only that one through).
            if ((Running && trainingRunner.CurrentVisit == null) || equipmentPractice != null) return;
            var (roomView, roomArea) = CaptureTrainingReturn();
            int request = ++navigationRevision; var origin = navigation.Capture();
            navigation.MoveTo(pose, result =>
            {
                if (!FinishPreviewMove(request, result)) return;
                if (result == DesktopMoveResult.Completed)
                {
                    previewFocus = area != null && !editing ? (navigation.Capture(), roomView, roomArea, request, keepSelection) : null;
                    previousViews.Add(origin); if (previousViews.Count > 16) previousViews.RemoveAt(0);
                    activeArea = area; selectedArea = null;
                    // The point Piko is reading keeps its card.
                    if (!keepSelection && pikoScene?.ReadingPoint != true) selectedHotspot = selectedEquipment = null;
                    piko?.SetActiveArea(activeArea);
                    RenderInspector(); RenderMarkers(); UpdateContext();
                    Status("Saved view opened.");
                }
                else Message("Equipment blocks the camera path. Information can be shown in the current view.");
                after?.Invoke();
            });
            if (navigation.Moving && area != null && !editing)
                previewFocus = (pose, roomView, roomArea, request, keepSelection);
        }

        (Pose View, string Area) CaptureTrainingReturn()
        {
            var view = navigation.CaptureBeforeMove();
            if (previewFocus is { } focus)
            {
                // During a transition the camera may still be between the room and the
                // hotspot. After arrival, use the room view only while still at that zoom.
                bool focusing = navigation.Moving && focus.Revision == navigationRevision;
                bool atCloseUp = Mathf.Abs(view.fovDegrees - focus.CloseUp.fovDegrees) < .1f &&
                    (Coordinates.ToUnity(view.position) - Coordinates.ToUnity(focus.CloseUp.position)).sqrMagnitude < .01f;
                if (focusing || atCloseUp) return (focus.RoomView, focus.RoomArea);
            }
            return (view, activeArea);
        }

        bool FinishPreviewMove(int request, DesktopMoveResult result)
        {
            if (destroyed || request != navigationRevision) return false;
            if (result != DesktopMoveResult.Cancelled) return true;
            if (previewFocus is { } focus && focus.Revision == request)
                previewFocus = (navigation.Capture(), focus.RoomView, focus.RoomArea, focus.Revision, focus.PointZoom);
            return false;
        }

        // Leave a point's temporary zoom without moving the learner or changing their aim.
        void LeavePointZoom()
        {
            if (previewFocus is not { PointZoom: true } focus) return;
            if (navigation.Moving && focus.Revision == navigationRevision) StopPreviewMove();
            navigation.View.fieldOfView = focus.RoomView.fovDegrees;
            previewFocus = null;
        }

        void StopPreviewMove()
        {
            // Cancel while the request is current so its callback can keep the room pose.
            navigation.CancelMove();
            navigationRevision++;
        }
        public void ActivateHotspot(string id)
        {
            CloseDrawer();
            ActivateHotspot(id, moveToArea: true);
        }

        void ActivateHotspot(string id, bool moveToArea)
        {
            CloseClusterList();
            if (project == null || busy || !PointOpen(id) || equipmentPractice != null) return;
            var spot = project.editor.hotspots.Find(s => s.id == id); if (spot == null) return;
            navigation.ReleasePointer();
            Action show = () =>
            {
                selectedHotspot = id;
                selectedArea = selectedEquipment = null;
                piko?.NotifyHotspotVisited(id);
                pikoScene?.StopPoint(id);
                ReachedPoint(id);
                RenderInspector();
            };
            var area = !editing && moveToArea ? project.editor.zones.Find(a => a.id == spot.zoneId) : null;
            if (area != null && activeArea != area.id) GoTo(area.camera, area.id, show);
            else { StopPreviewMove(); show(); }
        }
        void FocusHotspot(string id)
        {
            if (project == null || busy || !PointOpen(id) || equipmentPractice != null) return;
            var spot = project.editor.hotspots.Find(s => s.id == id); if (spot == null) return;
            navigation.ReleasePointer();
            piko?.NotifyHotspotVisited(id);
            pikoScene?.StopPoint(id);

            var area = project.editor.zones.Find(a => a.id == spot.zoneId);
            Vector3 spotUnity = environment != null
                ? HotspotWorldPosition(spot)
                : Coordinates.ToUnity(spot.position);
            Vector3 eyeUnity = area?.camera != null
                ? Coordinates.ToUnity(area.camera.position)
                : (navigation.View != null ? navigation.View.transform.position : spotUnity + new Vector3(0, 0.5f, 2f));
            if ((spotUnity - eyeUnity).sqrMagnitude < 0.04f)
            {
                spotUnity = area?.camera != null
                    ? Coordinates.ToUnity(area.camera.target)
                    : eyeUnity + Vector3.forward;
            }
            var focusPose = new Pose
            {
                position = Coordinates.ToSource(eyeUnity),
                target = Coordinates.ToSource(spotUnity),
                fovDegrees = area?.camera != null ? area.camera.fovDegrees : 45f
            };

            var (roomView, roomArea) = CaptureTrainingReturn();
            activeArea = area?.id; selectedArea = selectedEquipment = null; selectedHotspot = id;
            piko?.SetActiveArea(activeArea);
            RenderInspector(); RenderMarkers(); UpdateContext();

            int request = ++navigationRevision; var origin = navigation.Capture();
            navigation.MoveTo(focusPose, result =>
            {
                if (!FinishPreviewMove(request, result)) return;
                if (result != DesktopMoveResult.Completed) navigation.Apply(focusPose);
                previewFocus = (navigation.Capture(), roomView, roomArea, request, true);
                previousViews.Add(origin); if (previousViews.Count > 16) previousViews.RemoveAt(0);
                // A card closed during the glide (×, Esc) stays closed.
                bool closed = selectedHotspot != id;
                activeArea = area?.id; selectedArea = selectedEquipment = null; if (!closed) selectedHotspot = id;
                piko?.SetActiveArea(activeArea);
                ReachedPoint(id);
                RenderInspector(); RenderMarkers(); UpdateContext();
                Status("Focused information point: " + spot.title);
            }, ignoreObstacles: true);
            if (navigation.Moving) previewFocus = (focusPose, roomView, roomArea, request, true);
        }
        void UpdateContext()
        {
            if (project == null) return;
            libraryButton.style.display = editing ? DisplayStyle.Flex : DisplayStyle.None;
            UpdateLibraryButtonState();
            trainingButton.style.display = editing || HasTrainings ? DisplayStyle.Flex : DisplayStyle.None;
            UpdateTrainingButtonState();
            trainingTab.style.display = HasActivities ? DisplayStyle.Flex : DisplayStyle.None;
            hap?.SetShown("hap-training", HasActivities);
            barKey = default;
            hap?.SetOn("hap-points", settings.showPoints);
            ShowSpectatorState();
            titleLabel.text = project.title + (dirty ? "  •" : "");
            contextLabel.text = string.Join(" / ", AreaHierarchy.Path(project.editor, activeArea).Select(a => a.title));
            modeLabel.text = RunningExam ? "Exam" : (editing ? "Editor" : "Preview") + " · " + (navigation.Spectator ? "Spectator · WASD · Shift/Ctrl: up/down" : "Walking · WASD") + " · " + project.editor.zones.Count + " areas / " + project.editor.hotspots.Count + " points";
        }
        void RenderInspector()
        {
            if (equipmentPractice != null) { RenderEquipmentPractice(); return; }
            if (editing || selectedHotspot != videoHotspot?.id || Running) ResetHotspotVideo();
            inspector.Clear(); if (project == null) { HideSceneCard(); return; }
            if (PreviewLayout) { RenderSceneCard(); return; }
            HideSceneCard();
            if (RenderSelectedEquipment()) return;
            var spot = project.editor.hotspots.Find(s => s.id == selectedHotspot);
            var area = project.editor.zones.Find(a => a.id == selectedArea);
            if (editing || spot != null) RevealInspector();
            else { inspectorOpen = false; UpdatePanels(); }
            if (spot != null)
            {
                inspector.Add(Label(editing ? "Edit information point" : "Training information", "eyebrow"));
                if (editing) { HotspotForm(spot, false); return; }
                inspector.Add(Label(spot.title, "panel-title")); inspector.Add(Label(spot.DescriptionIn(TrainingLanguage), "description"));
                if (!Running) AddEquipmentPracticeButton(spot);
                AddHotspotVideoPreview(spot);
                AddHotspotEquipment(spot);
                inspector.Add(Button("Close", () => { selectedHotspot = null; RenderInspector(); }));
            }
            else if (area != null && editing)
            {
                inspector.Add(Label(area.title, "panel-title"));
                inspector.Add(Button("Open area", () => OpenArea(area.id)));
                inspector.Add(Button("Edit area", () => AreaForm(area, area.parentZoneId)));
                inspector.Add(Button("Add sub-area", () => AreaForm(null, area.id)));
                inspector.Add(Button("Add information point to this area", () => { activeArea = area.id; StartPlacing(); }));
                inspector.Add(Button("Update area view", () => { area.camera = navigation.Capture(); Changed(); }));
                inspector.Add(Button("Move earlier", () => { AreaHierarchy.Reorder(project.editor, area.id, -1); Changed(); }));
                inspector.Add(Button("Move later", () => { AreaHierarchy.Reorder(project.editor, area.id, 1); Changed(); }));
                inspector.Add(Button("Remove area…", () => Confirm("Remove area?", "Direct sub-areas and information points move to the parent. All deeper content is kept. Only this area is removed.", () => { AreaHierarchy.Remove(project.editor, area.id); if (activeArea == area.id) activeArea = area.parentZoneId; selectedArea = null; Changed(); }), "danger"));
            }
            else
            {
                inspector.Add(Label(editing ? "Create training content" : "Explore the training", "panel-title"));
                inspector.Add(Label(editing ? "Frame the equipment, save an area, then add an information point to its surface." : "Choose an area or information point in Scene Explorer.", "description"));
                if (editing) { inspector.Add(Button("Save an area", () => AreaForm(null, activeArea))); inspector.Add(Button("Add information point", StartPlacing)); inspector.Add(Button("Library", () => ShowLibrary())); }
                var siblings = AreaHierarchy.Children(project.editor, project.editor.zones.Find(a => a.id == activeArea)?.parentZoneId);
                int index = siblings.FindIndex(a => a.id == activeArea);
                if (!editing && activeArea != null)
                {
                    var current = project.editor.zones.Find(a => a.id == activeArea);
                    inspector.Add(Button("Back to parent", () => { if (current?.parentZoneId == null) ReturnToOverview(); else OpenArea(current.parentZoneId); }));
                    if (index > 0) inspector.Add(Button("Previous area", () => OpenArea(siblings[index - 1].id)));
                    if (index >= 0 && index < siblings.Count - 1) inspector.Add(Button("Next area", () => OpenArea(siblings[index + 1].id)));
                    foreach (var child in AreaHierarchy.Children(project.editor, activeArea)) inspector.Add(Button(child.title, () => OpenArea(child.id)));
                    foreach (var point in project.editor.hotspots.Where(s => s.zoneId == activeArea)) inspector.Add(Button(point.title, () => ActivateHotspot(point.id)));
                }
            }
        }
        DropdownField AreaPicker(string label, string initial, string exclude = null)
        {
            var candidates = project.editor.zones.Where(a => exclude == null || !AreaHierarchy.Path(project.editor, a.id).Any(p => p.id == exclude)).ToList();
            var ids = new List<string> { null }; ids.AddRange(candidates.Select(a => a.id));
            var labels = new List<string> { "Environment / unassigned" }; labels.AddRange(candidates.Select(a => string.Join(" / ", AreaHierarchy.Path(project.editor, a.id).Select(p => p.title))));
            var picker = new DropdownField(label, labels, Math.Max(0, ids.IndexOf(initial))); picker.userData = ids; return picker;
        }
        static string PickedArea(DropdownField picker) => ((List<string>)picker.userData)[picker.index];
        void AreaForm(Area existing, string parent)
        {
            selectedEquipment = null;
            if (!editing || busy) return; navigation.ReleasePointer();
            RevealInspector();
            inspector.Clear(); inspector.Add(Label(existing == null ? "Save an area" : "Edit area", "panel-title"));
            var name = new TextField("Area name") { value = existing?.title ?? "", maxLength = 100 }; inspector.Add(name);
            var picker = AreaPicker("Parent area", parent, existing?.id); inspector.Add(picker);
            inspector.Add(Label(existing == null ? "Save captures your current camera angle." : "Saving area details keeps the existing camera view.", "muted"));
            inspector.Add(Button("Save area details", () =>
            {
                if (string.IsNullOrWhiteSpace(name.value)) { Message("Enter an area name."); return; }
                if (existing == null)
                {
                    if (project.editor.zones.Count >= 32) { Message("You can save up to 32 areas."); return; }
                    var item = new Area { id = Guid.NewGuid().ToString("N"), title = name.value.Trim(), environmentId = project.environmentId, camera = navigation.Capture() };
                    project.editor.zones.Add(item); AreaHierarchy.Move(project.editor, item.id, PickedArea(picker)); selectedArea = item.id;
                }
                else { AreaHierarchy.Move(project.editor, existing.id, PickedArea(picker)); existing.title = name.value.Trim(); }
                Changed();
            }, "primary"));
            inspector.Add(Button("Cancel", RenderInspector));
        }
        void StartPlacing()
        {
            selectedEquipment = null;
            if (!editing || busy || project.editor.hotspots.Count >= 100) return;
            itemPicker?.Close();
            libraryPlacer?.Cancel(null);
            navigationRevision++; navigation.CancelMove(); navigation.ReleasePointer(); placing = true;
            Message("Click a model surface to place an information point. Press Esc to cancel.");
        }
        void OnStagePointer(PointerDownEvent evt)
        {
            bool closedList = CloseClusterListFromPress(evt);
            if (CloseDrawerFromPress(evt) || closedList) return;
            if (evt.target != stage || !navigation.Ready || busy) return;
            if (cockpitLesson != null) { OnCockpitPointer(evt); return; }
            if (evt.button == 1 && (equipmentPractice == null || equipmentPractice.Walkable))
            {
                if (equipmentPractice == null && previewFocus is { PointZoom: true })
                {
                    LeavePointZoom();
                    // What Piko is reading stays on the screen, and he goes on reading.
                    if (pikoScene?.ReadingPoint != true) CloseCard();
                }
                placing = false;
                stage.Focus();
                navigation.CapturePointer();
                inputGate.SyncCapture();
                evt.StopPropagation();
                return;
            }
            if (evt.button != 0 || environment == null) return;
            var bounds = stage.contentRect;
            if (bounds.width <= 0 || bounds.height <= 0) return;
            var point = stage.WorldToLocal(evt.position) - bounds.min;
            var ray = navigation.View.ViewportPointToRay(new Vector3(point.x / bounds.width, 1 - point.y / bounds.height));
            if (equipmentPractice != null) { UsePracticeSurface(ray, evt.pointerId); return; }
            if (libraryPlacer != null && libraryPlacer.Active) { stagePointer = evt.position; libraryPlacer.Update(); libraryPlacer.Commit(); evt.StopPropagation(); return; }
            if (!placing) { if (!editing) UseSceneAt(ray, clicked: true); else SelectAt(ray); return; }
            if (!Physics.Raycast(ray, out var hit, 200, ~((1 << 30) | (1 << 31)), QueryTriggerInteraction.Ignore)) { Message("No model surface was selected."); return; }
            placing = false; inspector.Clear();
            HotspotForm(new Hotspot { id = Guid.NewGuid().ToString("N"), title = "", zoneId = selectedArea ?? activeArea, targetNode = hit.collider.name,
                targetPosition = Coordinates.ToSource(hit.collider.transform.InverseTransformPoint(hit.point)),
                position = Coordinates.ToSource(environment.Root.transform.InverseTransformPoint(hit.point)) }, true);
        }
        void HotspotForm(Hotspot spot, bool fresh)
        {
            ResetHotspotVideo();
            RevealInspector();
            var title = new TextField("Information point title") { value = spot.title, maxLength = 100 }; inspector.Add(title);
            var description = new TextField("Training information") { value = spot.description, multiline = true, maxLength = 2000 }; description.AddToClassList("description-input"); inspector.Add(description);
            var picker = AreaPicker("Move to area", spot.zoneId); inspector.Add(picker);
            var formError = Label("", "hotspot-form-error");
            formError.style.display = DisplayStyle.None;
            void ShowFormError(string error)
            {
                formError.text = error ?? "";
                formError.style.display = error == null ? DisplayStyle.None : DisplayStyle.Flex;
            }
            var readVideo = AddHotspotVideoFields(spot.video, ShowFormError);
            inspector.Add(formError);
            inspector.Add(Button("Save information point", () =>
            {
                if (string.IsNullOrWhiteSpace(title.value))
                {
                    ShowFormError("Enter an information point title.");
                    title.Focus();
                    return;
                }
                try { spot.video = readVideo(); }
                catch (InvalidDataException error) { ShowFormError(error.Message); return; }
                if (spot.description != description.value.Trim()) spot.descriptionTr = null;
                spot.title = title.value.Trim(); spot.description = description.value.Trim(); spot.zoneId = PickedArea(picker);
                if (fresh) project.editor.hotspots.Add(spot);
                selectedHotspot = null; Changed();
            }, "primary"));
            inspector.Add(Button("Cancel", RenderInspector));
            if (!fresh)
            {
                if (libraryExport != null && libraryExport.CanAdd(spot, out _))
                {
                    inspector.Add(Label("Keeps the whole device (bed, pump, cockpit…) in your library, for every scene.", "muted"));
                    Button addToLibrary = null;
                    addToLibrary = Button("Add to library", () => AddHotspotToLibrary(spot, addToLibrary));
                    inspector.Add(addToLibrary);
                }
                inspector.Add(Button("Delete information point", () => Confirm("Delete this information point?", spot.title + StepsDropped(spot.id), () => { project.editor.hotspots.Remove(spot); TrainingTargets.Remove(project, spot.id); selectedHotspot = null; Changed(); }), "danger"));
            }
        }
        async void AddHotspotToLibrary(Hotspot spot, Button button)
        {
            if (libraryExport == null) return;
            button.SetEnabled(false);
            Message("Adding to the library…");
            try
            {
                var item = await libraryExport.Add(spot);
                if (destroyed) return;
                var title = item.title?.In(TrainingLanguage);
                if (string.IsNullOrEmpty(title)) title = item.equipmentKind;
                Message(title + " is in your library.");
            }
            catch (Exception error)
            {
                if (!destroyed) Message(error.Message);
            }
            finally
            {
                if (!destroyed && button.panel != null) button.SetEnabled(true);
            }
        }
        void Changed()
        {
            try { TrainingValidation.Project(project); dirty = true; InvalidateSceneModels(); session?.Context.RaiseChanged(); RenderTree(); RenderInspector(); RenderMarkers(); UpdateContext(); Message("Changes are ready. Use Save to write the project to disk."); }
            catch (Exception error) { Message(error.Message); }
        }
        void RenderMarkers()
        {
            markerLayer.Clear(); pins.Clear(); if (project == null || Running) return;
            for (int i = 0; i < project.editor.hotspots.Count; i++)
            {
                var spot = project.editor.hotspots[i];
                var pin = Button((i + 1).ToString(), () => ActivateHotspot(spot.id, moveToArea: false), "pin");
                pin.style.display = DisplayStyle.None;
                pin.tooltip = spot.title; pin.focusable = true; pin.pickingMode = PickingMode.Position; markerLayer.Add(pin); pins.Add(spot, pin);
            }
        }
        // In front Studio runs at the display's pace (vSync) or 60 fps; behind other windows at 20, so the live home
        // scene does not spend the GPU for nothing. targetFrameRate counts only with vSync off, so vSync is turned off
        // while unfocused and put back after. The editor keeps its own pace.
        int focusedVSync = -1;

        void OnApplicationFocus(bool focused)
        {
            if (Application.isEditor) return;
            if (focusedVSync < 0) focusedVSync = QualitySettings.vSyncCount;
            QualitySettings.vSyncCount = focused ? focusedVSync : 0;
            Application.targetFrameRate = focused ? 60 : 20;
        }

        // "--fps-log": every 5 s the average and the worst frame time go to Player.log.
        bool fpsLog;
        float fpsSince, fpsWorst;
        int fpsFrames;

        void LogFrameTimes()
        {
            float frame = Time.unscaledDeltaTime;
            fpsFrames++; fpsWorst = Mathf.Max(fpsWorst, frame);
            float span = Time.unscaledTime - fpsSince;
            if (span < 5f) return;
            Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Frame time: average {0:0.0} ms, worst {1:0.0} ms, {2} frames in {3:0.0} s", span / fpsFrames * 1000f, fpsWorst * 1000f, fpsFrames, span));
            fpsSince = Time.unscaledTime; fpsFrames = 0; fpsWorst = 0;
        }

        void OnRootKeyDown(KeyDownEvent evt)
        {
            if ((evt.ctrlKey || evt.commandKey) && evt.keyCode == KeyCode.N && TryOpenCreateShortcut())
                evt.StopPropagation();
        }

        bool TryOpenCreateShortcut()
        {
            if (shell == null || shell.WindowOpen || modal != null) return false;
            if (!ShortcutGuard.Allows(root?.focusController?.focusedElement)) return false;
            ShowCreate(shell.TopBar.Q("topbar-create"));
            return create != null && create.IsOpen;
        }

        void LateUpdate()
        {
            UpdateModels();
            // F11 works on every screen, so it comes before any early return.
            if (Keyboard.current != null && Keyboard.current.f11Key.wasPressedThisFrame && ShortcutGuard.Allows(root?.focusController?.focusedElement))
                ToggleFullScreen();
            // Ctrl+N opens Create from anywhere in Studio when no iris window is open and no text field has the keyboard.
            if (Keyboard.current != null && Keyboard.current.nKey.wasPressedThisFrame &&
                (Keyboard.current.leftCtrlKey.isPressed || Keyboard.current.rightCtrlKey.isPressed))
                TryOpenCreateShortcut();
            // H does what Points on the control bar does, in Preview only; not while a text field has the keyboard.
            if (PreviewLayout && Keyboard.current != null && Keyboard.current.hKey.wasPressedThisFrame && ShortcutGuard.Allows(root?.focusController?.focusedElement))
                TogglePoints();
            if (fpsLog) LogFrameTimes();
            inputGate?.SyncCapture();
            WindowsFileDrop.Poll();
            while (mainThread.TryDequeue(out var work)) work();
            // Esc closes the most recent Studio window; while the mouse is captured, Esc only releases it.
            // The navigation lets go of the mouse before this runs: the press that ended a capture closes nothing.
            bool wasCaptured = capturedLastFrame;
            // A right click takes the mouse for looking around; the next one, like Esc, gives it back for the windows.
            if (wasCaptured && navigation != null && navigation.Captured && !navigation.HoldingToLook && Mouse.current?.rightButton.wasPressedThisFrame == true)
            {
                navigation.ReleasePointer(); inputGate?.SyncCapture();
            }
            capturedLastFrame = navigation != null && navigation.Captured;
            if (shell != null && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame && !wasCaptured && !navigation.Captured && !placing && (libraryPlacer?.Active != true || itemPicker?.IsOpen == true))
                shell.HandleEscape();
            UpdateScenePreview();
            UpdateTrainingCards();
            UpdateTrainingView();
            UpdateSceneWindows();
            UpdateListPictures();
            if (equipmentPractice != null) { UpdateEquipmentPractice(); return; }
            if (project == null || environment == null || navigation.View == null) return;
            libraryPlacer?.Update();
            UpdatePlacerHint();
            UpdateParts();
            string hint = MovementHint();
            if (movementHelp.text != hint) movementHelp.text = hint;
            UpdateEquipmentInput();
            UpdateHotspotVideo();
            foreach (var pair in pins)
            {
                // The Editor's numbered pins; Preview draws small dots instead (UpdateDots).
                // While Watch build plays the scene is still being made: no marker on top of it.
                var viewport = navigation.View.WorldToViewportPoint(HotspotWorldPosition(pair.Key));
                bool visible = forge == null && editing &&
                    viewport.z > navigation.View.nearClipPlane && viewport.x >= 0 && viewport.x <= 1 && viewport.y >= 0 && viewport.y <= 1;
                if (visible)
                {
                    var size = stage.contentRect.size;
                    const float diameter = HotspotPinDiameter;
                    var rect = new Rect(viewport.x * size.x - diameter / 2, (1 - viewport.y) * size.y - diameter / 2, diameter, diameter);
                    if (pair.Key.targetNode == "NR_Bed_Controls") visible = PlaceHandsetMarker(ref rect, size);
                    pair.Value.style.left = rect.x; pair.Value.style.top = rect.y;
                }
                pair.Value.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            }
            if (DotsShown) UpdateDots();
            UpdateSceneCard();
            if (placing && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) { placing = false; Message("Information point placement cancelled."); }
        }
        void UpdateViewport()
        {
            // Outside a scene (the home screen and its backdrop) the camera fills the window.
            if (navigation?.View != null && project == null) { navigation.View.rect = new Rect(0, 0, 1, 1); return; }
            if (stage == null || navigation?.View == null || root.resolvedStyle.width <= 0 || stage.resolvedStyle.width <= 0) return;
            var bounds = stage.worldBound;
            navigation.View.rect = new Rect(bounds.x / root.resolvedStyle.width, 1 - bounds.yMax / root.resolvedStyle.height,
                bounds.width / root.resolvedStyle.width, bounds.height / root.resolvedStyle.height);
        }
        void SaveProject()
        {
            if (project == null || busy) return; navigation.ReleasePointer();
            try
            {
                var directory = projectDirectory ?? Path.Combine(ProjectsDirectory, Guid.NewGuid().ToString("N"));
                ProjectStore.Save(directory, project, sourceModel, pendingVideos); projectDirectory = directory;
                project.modelFile = "assets/" + project.modelSha256.ToLowerInvariant() + ".glb";
                sourceModel = LocalPaths.Resolve(directory, project.modelFile); dirty = false; UpdateContext();
                Message("Saved: " + directory);
                // The saved scene is in the library now: it opens from the strip with a current picture.
                loadedKey = SceneKeys.Folder(directory);
                recent.Touch(loadedKey, DateTime.UtcNow); SaveRecent();
                RefreshScenes();
                CaptureThumbnailSoon();
            }
            catch (Exception error) { Message("Could not save: " + error.Message); }
        }
        void OpenSaved(string directory)
        {
            try { var saved = ProjectStore.Open(directory); _ = Open(saved, LocalPaths.Resolve(directory, saved.modelFile), directory); }
            catch (Exception error) { ShowNotice("Could not open saved project", error.Message + "\nThe original files are preserved."); }
        }
        // The file pickers return false when nothing was opened.
        bool OpenProject()
        {
            navigation.ReleasePointer();
            try { var file = WindowsFileDialog.Open(true); if (file == null) return false; OpenSaved(Path.GetDirectoryName(file)); return true; }
            catch (Exception error) { ShowNotice("Could not open project", error.Message); return false; }
        }
        bool ImportModel()
        {
            navigation.ReleasePointer();
            try
            {
                var file = WindowsFileDialog.Open(); if (file == null) return false; GlbFiles.Validate(file);
                string id = Guid.NewGuid().ToString("N");
                var imported = new TrainingProject { id = id, title = Path.GetFileNameWithoutExtension(file), environmentId = id,
                    modelFile = "environment.glb", modelSha256 = GlbFiles.Sha256(file), navigationMode = "spectator",
                    editor = new EditorDocument { environmentId = id, modelUrl = "environment.glb" } };
                _ = Open(imported, file, null, true);
                return true;
            }
            catch (Exception error) { ShowNotice("Could not open model", error.Message); return false; }
        }
        void GuardChanges(Action action)
        {
            if (dirty) Confirm("Unsaved changes", "Continuing discards unsaved changes in this session.", action);
            else action();
        }
        void Confirm(string title, string text, Action accepted) => ShowModal(title, text, "Continue", accepted, true);
        void ShowNotice(string title, string text, Action closed = null) => ShowModal(title, text, "OK", closed, false);
        void ShowModal(string title, string text, string accept, Action accepted, bool cancel)
        {
            navigation.ReleasePointer(); if (modal != null) root.Remove(modal);
            modal = Box("modal-overlay"); var card = Box("modal-card"); card.Add(Label(title, "panel-title")); card.Add(Label(text, "description"));
            Action ok = () => { CloseModal(); accepted?.Invoke(); };
            var first = Button(accept, ok, "primary"); card.Add(first);
            if (cancel) card.Add(Button("Cancel", CloseModal)); modal.Add(card); root.Add(modal); first.Focus();
            // Esc is the dialog's Cancel, or its only button (a notice's OK); never the card or the list behind it.
            modalEscape = cancel ? (Action)CloseModal : ok;
            shell?.PushEscape(EscapeModal);
        }

        Action modalEscape;
        void CloseModal() { if (modal != null) root.Remove(modal); modal = null; shell?.PopEscape(EscapeModal); }
        bool EscapeModal() { if (modal == null) return false; modalEscape?.Invoke(); return true; }
        // A result or an error: in Preview, where the status bar is hidden, it also shows for 3 s at the top of the
        // scene (spec "Bildirimler"). An empty message only clears the status bar.
        void Message(string message)
        {
            Status(message);
            if (PreviewLayout && !string.IsNullOrEmpty(message)) shell?.ShowToast(message, null, null, 3f, top: true);
        }

        string RestingStatus()
        {
            if (environment == null || project == null) return "Loading environment…";
            if (forge != null) return "Building the scene layer by layer…";
            if (equipmentPractice != null) return "Equipment training";
            return dirty ? "Environment loaded · Unsaved changes" : "Environment loaded · Original model materials";
        }

        void SetRestingStatus(string message)
        {
            statusRevision++;
            statusReset?.Pause();
            statusReset = null;
            if (status != null) status.text = message;
        }

        // Routine news (a view opened, the scene loaded): the status bar only.
        void Status(string message)
        {
            if (status == null) return;
            status.text = message;
            int revision = ++statusRevision;
            statusReset?.Pause();
            statusReset = string.IsNullOrEmpty(message) ? null : status.schedule.Execute(() =>
            {
                if (!destroyed && statusRevision == revision && status != null) status.text = RestingStatus();
            }).StartingIn(5000);
        }
        bool WantsToQuit()
        {
            bool making = modelJobs?.Busy == true;
            if (allowQuit || (!dirty && !making)) return true;
            Confirm("Exit Dryrun?", (dirty ? "You have unsaved changes. Choose Cancel to return and save them. " : "") + (making ? "Claude is still making a model; it stops when you exit." : ""), () => { allowQuit = true; Application.Quit(); }); return false;
        }
        void OnDestroy()
        {
            WindowsFileDrop.Dropped -= FilesDropped;
            WindowsFileDrop.Disable();
            ClosePhotoScene();
            home?.Dispose(); FogLayer.Release(); IrisWindow.Release();
            ClearEquipmentPractice();
            ResetHotspotVideo(); ClearPendingVideos();
            destroyed = true; navigationRevision++; loading?.Cancel(); loading?.Dispose();
            inputGate?.Dispose();
            ClearEquipmentUI();
            Application.wantsToQuit -= WantsToQuit; modelJobs?.Dispose(); CloseSession(); environment?.Dispose(); LibraryDevices.Release();
            GraphicsSettings.defaultRenderPipeline = previousPipeline; QualitySettings.renderPipeline = previousQualityPipeline;
            RenderSettings.ambientMode = previousAmbientMode; RenderSettings.ambientLight = previousAmbientLight;
            if (panel != null) Destroy(panel);
        }
    }
}
