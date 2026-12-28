using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;
using Object = UnityEngine.Object;

namespace WorkplaceStudio.Desktop
{
    public enum PickerSection { Devices, Models, Steps, Trainings, Scene, Create }

    public sealed class PickerChoice
    {
        public PickerSection Section;
        public LibraryItem Item;
        public SceneModel Model;
        public string StepKind, TargetId, TrainingId;
    }

    // The one right-hand side panel for the Library (in-scene models, saved library, built-in devices, Claude model
    // creation), training step kinds/targets, and trainings to start.
    public sealed class ItemPicker : ISceneComponent
    {
        readonly TrainingRunner runner;
        readonly Func<PikoLanguage> language;
        readonly Func<string> libraryFolder, deviceLimitProblem;
        readonly Action<string, string, Action> confirm;
        readonly Action<string> message;
        readonly Func<bool> canEscape, escape;
        readonly Func<IReadOnlyList<SceneModel>> sceneModels;
        readonly Func<SceneModel, Task<LibraryItem>> addToLibrary;
        readonly Func<ModelJobs> modelJobs;
        readonly Func<EngineState> engineState;
        readonly Func<string> pickPhoto;
        readonly Func<string, IReadOnlyList<string>, ModelJob> makeModel;
        readonly IStudioHost studioHost;

        readonly List<Texture2D> loadedTextures = new List<Texture2D>();
        readonly Dictionary<string, Texture2D> sceneModelThumbnails = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
        readonly HashSet<string> addingSceneKeys = new HashSet<string>(StringComparer.Ordinal);
        readonly Queue<(SceneModel Model, VisualElement ThumbWrap)> pendingSceneThumbs = new Queue<(SceneModel, VisualElement)>();
        readonly List<(string Key, VisualElement Target, VisualElement Mirror)> selectable = new List<(string, VisualElement, VisualElement)>();
        readonly ModelCreateView.Draft createDraft = new ModelCreateView.Draft();

        SceneContext context;
        LoadedScene cachedThumbnailsScene;
        VisualElement host, panel, keyTarget, searchBox, contentHost, deviceDrawer, visitDrawer;
        ScrollView bodyScroll;
        TextField searchField;
        Button sceneTab, modelsTab, devicesTab, createTab, deviceKindRow, visitKindRow, sayKindRow, questionKindRow;
        PickerSection[] currentSections;
        Action<PickerChoice> onChosen;
        PickerSection activeLibraryTab;
        PickerSection? lastLibraryTab;
        string searchQuery = "", openStepKind = StepKinds.Device, selectedKey;
        ModelCreateView createView;
        IVisualElementScheduledItem sceneThumbPump;
        CancellationTokenSource sceneThumbCancel;
        int sceneThumbRevision, lastThumbFrame = -1;
        bool renderingSceneThumb;

        public ItemPicker(TrainingRunner runner = null, Func<PikoLanguage> language = null, Func<string> libraryFolder = null,
            Func<string> deviceLimitProblem = null, Action<string, string, Action> confirm = null, Action<string> message = null,
            Func<bool> canEscape = null, Func<bool> escape = null, Func<IReadOnlyList<SceneModel>> sceneModels = null,
            Func<SceneModel, Task<LibraryItem>> addToLibrary = null, Func<ModelJobs> modelJobs = null,
            Func<EngineState> engineState = null, Func<string> pickPhoto = null,
            Func<string, IReadOnlyList<string>, ModelJob> makeModel = null, IStudioHost studioHost = null)
        {
            this.runner = runner;
            this.language = language ?? (() => PikoLanguage.English);
            this.libraryFolder = libraryFolder ?? (() => StudioPaths.Library);
            this.deviceLimitProblem = deviceLimitProblem;
            this.confirm = confirm;
            this.message = message;
            this.canEscape = canEscape;
            this.escape = escape;
            this.sceneModels = sceneModels;
            this.addToLibrary = addToLibrary;
            this.modelJobs = modelJobs;
            this.engineState = engineState;
            this.pickPhoto = pickPhoto;
            this.makeModel = makeModel;
            this.studioHost = studioHost;
        }

        public bool IsOpen => panel != null;
        public bool IsLibraryOpen => IsOpen && HasLibrarySections();
        public bool IsLibrarySceneOpen => IsLibraryOpen && activeLibraryTab == PickerSection.Scene;
        public bool IsCreateTab => IsLibraryOpen && activeLibraryTab == PickerSection.Create;
        public event Action Closed;

        public void Attach(SceneContext context)
        {
            this.context = context;
            cachedThumbnailsScene = context?.Scene;
            if (context != null) context.Changed += OnContextChanged;
        }

        public void Detach()
        {
            if (context != null) context.Changed -= OnContextChanged;
            context = null;
            lastLibraryTab = null;
            createDraft.Request = "";
            createDraft.Photos.Clear();
            addingSceneKeys.Clear();
            ClearSceneModelThumbnails();
            cachedThumbnailsScene = null;
            Close();
        }

        public void Open(VisualElement host, string title, PickerSection[] sections, Action<PickerChoice> chosen,
            Action back = null, PickerSection? initialTab = null, string selectedModelKey = null)
        {
            if (host == null) throw new ArgumentNullException(nameof(host));
            if (sections == null) throw new ArgumentNullException(nameof(sections));
            if (chosen == null) throw new ArgumentNullException(nameof(chosen));

            // Opening while open replaces the old content without firing Closed.
            TearDownPanel();
            this.host = host;
            currentSections = sections;
            onChosen = chosen;
            searchQuery = "";
            openStepKind = StepKinds.Device;

            var tabs = LibraryTabs(sections);
            if (initialTab is PickerSection requested && tabs.Contains(requested))
            {
                activeLibraryTab = requested;
                lastLibraryTab = requested;
            }
            else if (lastLibraryTab is PickerSection remembered && tabs.Contains(remembered))
            {
                activeLibraryTab = remembered;
            }
            else if (tabs.Contains(PickerSection.Scene))
            {
                activeLibraryTab = GetSceneModels().Count > 0 ? PickerSection.Scene : PickerSection.Models;
                lastLibraryTab = activeLibraryTab;
            }
            else if (tabs.Count > 0)
            {
                activeLibraryTab = tabs.Contains(PickerSection.Devices) ? PickerSection.Devices : tabs[0];
            }
            else
            {
                activeLibraryTab = PickerSection.Devices;
            }

            selectedKey = selectedModelKey != null && activeLibraryTab == PickerSection.Scene
                ? SceneCardKey(selectedModelKey) : null;

            panel = new VisualElement { name = "item-picker" };
            panel.AddToClassList("item-picker");
            panel.AddToClassList("side-panel");
            panel.RegisterCallback<AttachToPanelEvent>(_ => BindEscape());
            panel.RegisterCallback<DetachFromPanelEvent>(_ => UnbindEscape());

            var head = Box("picker-head");
            var left = Box("picker-head-left");
            if (back != null)
            {
                var backBtn = IconButton("picker-back", "Back", PickerIconKind.Back, back);
                left.Add(backBtn);
            }
            left.Add(Text(title ?? "", "picker-title"));
            head.Add(left);

            var actions = Box("picker-head-actions");
            actions.Add(Text("Esc", "picker-keycap"));
            actions.Add(IconButton("picker-close", "Close", PickerIconKind.Close, Close));
            head.Add(actions);
            panel.Add(head);

            bodyScroll = new ScrollView(ScrollViewMode.Vertical);
            bodyScroll.AddToClassList("picker-body");
            bodyScroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            bodyScroll.contentContainer.AddToClassList("picker-body-content");
            panel.Add(bodyScroll);

            BuildBody(bodyScroll.contentContainer);
            host.Add(panel);
            SyncSidePanel(host);
            if (panel.panel != null) BindEscape();
        }

        public void SwitchTab(PickerSection tab)
        {
            if (!IsOpen || !LibraryTabs(currentSections).Contains(tab)) return;
            SwitchLibraryTab(tab);
        }

        public void SelectSceneModel(string modelKey)
        {
            if (!IsLibraryOpen || string.IsNullOrEmpty(modelKey)) return;
            if (activeLibraryTab != PickerSection.Scene) SwitchLibraryTab(PickerSection.Scene);
            var key = SceneCardKey(modelKey);
            if (!string.IsNullOrEmpty(searchQuery) && !selectable.Any(s => s.Key == key) && searchField != null)
                searchField.value = "";
            selectedKey = key;
            UpdateSelection();
            var match = selectable.FirstOrDefault(s => s.Key == key);
            if (match.Target != null) ScrollToCard(match.Target);
        }

        public bool DropFiles(string[] files) => IsCreateTab && createView != null && createView.AddPhotos(files);

        // The stage ends where an open side panel begins: the host drops its own right column (the inspector) meanwhile.
        internal static void SyncSidePanel(VisualElement host) =>
            host?.EnableInClassList("has-side-panel", host.Children().Any(c => c.ClassListContains("side-panel") && c.style.display != DisplayStyle.None));

        public void Close()
        {
            if (panel == null) return;
            TearDownPanel();
            Closed?.Invoke();
        }

        void TearDownPanel()
        {
            UnbindEscape();
            StopSceneThumbnailPump();
            createView?.Dispose();
            createView = null;
            ReleaseTextures();
            selectable.Clear();
            panel?.RemoveFromHierarchy();
            SyncSidePanel(host);
            panel = null;
            host = null;
            bodyScroll = null;
            searchBox = null;
            contentHost = null;
            searchField = null;
            sceneTab = modelsTab = devicesTab = createTab = null;
            deviceKindRow = visitKindRow = sayKindRow = questionKindRow = null;
            deviceDrawer = visitDrawer = null;
            currentSections = null;
            onChosen = null;
        }

        void OnContextChanged()
        {
            if (context?.Scene != cachedThumbnailsScene)
            {
                ClearSceneModelThumbnails();
                cachedThumbnailsScene = context?.Scene;
            }
            if (!IsOpen) return;
            if (HasLibrarySections())
            {
                if (activeLibraryTab == PickerSection.Create) createView?.Refresh();
                else RebuildLibraryGrid();
            }
            else if (currentSections.Contains(PickerSection.Steps)) RebuildSteps();
            else if (currentSections.Contains(PickerSection.Trainings)) RebuildTrainings();
        }

        bool HasLibrarySections() => currentSections != null &&
            (currentSections.Contains(PickerSection.Scene) || currentSections.Contains(PickerSection.Models) ||
             currentSections.Contains(PickerSection.Devices) || currentSections.Contains(PickerSection.Create));

        static List<PickerSection> LibraryTabs(PickerSection[] sections)
        {
            var result = new List<PickerSection>(4);
            if (sections == null) return result;
            foreach (var tab in new[] { PickerSection.Scene, PickerSection.Models, PickerSection.Devices, PickerSection.Create })
                if (sections.Contains(tab)) result.Add(tab);
            return result;
        }

        IReadOnlyList<SceneModel> GetSceneModels() =>
            sceneModels?.Invoke() ?? SceneModels.List(context?.Scene, context?.Project);

        void BuildBody(VisualElement container)
        {
            if (HasLibrarySections())
            {
                var tabs = LibraryTabs(currentSections);
                if (tabs.Count > 1)
                {
                    var seg = Box("picker-seg");
                    if (tabs.Count > 2) seg.AddToClassList("picker-seg--grid");
                    foreach (var tab in tabs)
                    {
                        Button btn;
                        switch (tab)
                        {
                            case PickerSection.Scene:
                                btn = sceneTab = TabButton("picker-tab-scene", "In this scene", () => SwitchLibraryTab(PickerSection.Scene));
                                break;
                            case PickerSection.Models:
                                btn = modelsTab = TabButton("picker-tab-models", "My library", () => SwitchLibraryTab(PickerSection.Models));
                                break;
                            case PickerSection.Devices:
                                btn = devicesTab = TabButton("picker-tab-devices", "Devices", () => SwitchLibraryTab(PickerSection.Devices));
                                break;
                            default:
                                btn = createTab = TabButton("picker-tab-create", "Create", () => SwitchLibraryTab(PickerSection.Create));
                                break;
                        }
                        seg.Add(btn);
                    }
                    container.Add(seg);
                    UpdateLibraryTabs();
                }

                searchBox = Box("picker-search-box");
                searchBox.Add(new PickerIcon(PickerIconKind.Search, 18));
                searchField = new TextField { name = "picker-search" };
                searchField.AddToClassList("picker-search");
                searchField.textEdition.placeholder = "Search models and devices";
                searchField.RegisterValueChangedCallback(evt => { searchQuery = evt.newValue ?? ""; RebuildLibraryGrid(); });
                searchBox.Add(searchField);
                container.Add(searchBox);

                contentHost = Box("picker-content-host");
                container.Add(contentHost);
                RebuildLibraryGrid();
                return;
            }

            contentHost = Box("picker-content-host");
            container.Add(contentHost);
            if (currentSections.Contains(PickerSection.Steps)) RebuildSteps();
            else if (currentSections.Contains(PickerSection.Trainings)) RebuildTrainings();
        }

        void SwitchLibraryTab(PickerSection tab)
        {
            if (activeLibraryTab == tab) return;
            activeLibraryTab = tab;
            lastLibraryTab = tab;
            UpdateLibraryTabs();
            RebuildLibraryGrid();
        }

        void UpdateLibraryTabs()
        {
            sceneTab?.EnableInClassList("is-selected", activeLibraryTab == PickerSection.Scene);
            modelsTab?.EnableInClassList("is-selected", activeLibraryTab == PickerSection.Models);
            devicesTab?.EnableInClassList("is-selected", activeLibraryTab == PickerSection.Devices);
            createTab?.EnableInClassList("is-selected", activeLibraryTab == PickerSection.Create);
            if (searchBox != null)
                searchBox.style.display = activeLibraryTab == PickerSection.Create ? DisplayStyle.None : DisplayStyle.Flex;
        }

        void RebuildLibraryGrid()
        {
            if (contentHost == null) return;
            StopSceneThumbnailPump();
            createView?.Dispose();
            createView = null;
            ReleaseTextures();
            selectable.Clear();
            contentHost.Clear();
            UpdateLibraryTabs();

            if (activeLibraryTab == PickerSection.Create)
            {
                createView = new ModelCreateView(createDraft, modelJobs, engineState, pickPhoto, makeModel,
                    () => context, language, libraryFolder, studioHost, message);
                contentHost.Add(createView.Build());
                return;
            }

            if (activeLibraryTab == PickerSection.Scene)
            {
                RebuildSceneModels();
                return;
            }

            var limit = LimitProblem();
            if (limit != null) contentHost.Add(Text(limit, "picker-limit"));

            var lang = language();
            var query = (searchQuery ?? "").Trim();
            if (activeLibraryTab == PickerSection.Devices)
            {
                var items = ContentPacks.All.SelectMany(p => p.Items ?? Enumerable.Empty<LibraryItem>()).Where(i => i != null).ToList();
                var filtered = FilterItems(items, query, lang);
                if (filtered.Count == 0) { contentHost.Add(Text("No matching devices.", "picker-empty")); return; }
                var grid = Box("picker-grid");
                foreach (var item in filtered)
                {
                    var tex = Resources.Load<Texture2D>("DeviceThumbnails/" + item.equipmentKind);
                    int count = CountInRoom(item.equipmentKind, null);
                    var card = BuildPictureCard("library-" + item.equipmentKind, TitleOf(item, lang), MountTextOf(item),
                        tex, BadgeOf(item.equipmentKind), count, limit == null, () => PickDeviceOrModel(PickerSection.Devices, item),
                        count == 1 ? "1 in this room" : count + " in this room");
                    grid.Add(WrapSlot(card));
                }
                contentHost.Add(grid);
                UpdateSelection();
                return;
            }

            IReadOnlyList<LibraryItem> models;
            try { models = LibraryIndex.Load(libraryFolder()); }
            catch (Exception error) { contentHost.Add(Text(error.Message, "picker-error")); return; }

            if (models.Count == 0)
            {
                contentHost.Add(Text("Nothing here yet. Add models from In this scene, or make one in Create.", "picker-empty"));
                return;
            }
            var filteredModels = FilterItems(models, query, lang);
            if (filteredModels.Count == 0) { contentHost.Add(Text("No matching models.", "picker-empty")); return; }

            var modelGrid = Box("picker-grid");
            var folder = libraryFolder();
            foreach (var item in filteredModels)
            {
                Texture2D tex = null;
                if (!string.IsNullOrEmpty(item.sha256))
                {
                    var png = Path.ChangeExtension(LibraryIndex.FileOf(folder, item.sha256), ".png");
                    tex = ThumbnailCapture.Load(png, DeviceThumbnail.Width, DeviceThumbnail.Height);
                    if (tex != null) loadedTextures.Add(tex);
                }
                int count = CountInRoom(item.equipmentKind, item.sha256);
                var where = item.kind == LibraryIndex.Created ? "Made by Claude"
                    : !string.IsNullOrWhiteSpace(item.sourceScene) ? "From " + item.sourceScene
                    : MountTextOf(item);
                var card = BuildPictureCard("library-item-" + item.id, TitleOf(item, lang), where,
                    tex, BadgeOf(item.equipmentKind), count, limit == null, () => PickDeviceOrModel(PickerSection.Models, item),
                    count == 1 ? "1 in this room" : count + " in this room");
                var slot = WrapSlot(card);
                var remove = IconButton("remove-library-item-" + item.id, "Remove from library", PickerIconKind.Close, () => RemoveModel(item));
                remove.AddToClassList("picker-card-remove");
                slot.Add(remove);
                modelGrid.Add(slot);
            }
            contentHost.Add(modelGrid);
            UpdateSelection();
        }

        void RebuildSceneModels()
        {
            var models = GetSceneModels();
            if (models.Count == 0)
            {
                contentHost.Add(Text("This scene is one piece, so there is nothing to take from it. Use your library or make something new.", "picker-empty"));
                var openLibrary = StudioButtons.Make("Open my library", "secondary", () => SwitchLibraryTab(PickerSection.Models), null, "picker-open-my-library");
                openLibrary.AddToClassList("picker-empty-action");
                contentHost.Add(openLibrary);
                return;
            }

            var query = (searchQuery ?? "").Trim();
            var filtered = query.Length == 0
                ? models.ToList()
                : models.Where(m => (m.Title ?? "").IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            if (filtered.Count == 0)
            {
                contentHost.Add(Text("No matching models in this scene.", "picker-empty"));
                return;
            }

            IReadOnlyList<LibraryItem> libItems;
            try { libItems = LibraryIndex.Load(libraryFolder()); }
            catch (Exception) { libItems = Array.Empty<LibraryItem>(); }

            var grid = Box("picker-grid");
            VisualElement scrollTarget = null;
            foreach (var model in filtered)
            {
                var cardKey = SceneCardKey(model.Key);
                var card = Box("picker-card");
                card.AddToClassList("picker-scene-card");

                var hit = new Button(() => PickSceneModel(model)) { name = cardKey };
                hit.AddToClassList("picker-card-hit");

                var thumbWrap = Box("picker-thumb-wrap");
                thumbWrap.pickingMode = PickingMode.Ignore;
                thumbWrap.RegisterCallback<GeometryChangedEvent>(evt =>
                {
                    float w = evt.newRect.width;
                    if (!float.IsNaN(w) && w > 0) thumbWrap.style.height = w * 0.75f;
                });
                if (sceneModelThumbnails.TryGetValue(model.Key, out var cached) && cached != null)
                {
                    thumbWrap.Add(ThumbImage(cached));
                }
                else
                {
                    var missing = Box("picker-thumb-missing");
                    missing.pickingMode = PickingMode.Ignore;
                    missing.Add(Text(BadgeOf(model.Kind), "picker-badge"));
                    thumbWrap.Add(missing);
                    pendingSceneThumbs.Enqueue((model, thumbWrap));
                }
                if (model.Count > 1) thumbWrap.Add(Text(model.Count + " in this scene", "picker-count-chip"));
                hit.Add(thumbWrap);

                var body = Box("picker-card-body");
                body.pickingMode = PickingMode.Ignore;
                var titleRow = Box("picker-card-title-row");
                titleRow.pickingMode = PickingMode.Ignore;
                titleRow.Add(Dot());
                titleRow.Add(Text(model.Title ?? "", "picker-card-title"));
                body.Add(titleRow);
                hit.Add(body);
                card.Add(hit);

                var footer = Box("picker-card-footer");
                bool inLib = SceneModels.InLibrary(model, context?.Project, libItems) != null;
                bool adding = addingSceneKeys.Contains(model.Key);
                var addBtn = CreateAddButton(model, adding, inLib);
                footer.Add(addBtn);
                card.Add(footer);

                selectable.Add((cardKey, card, hit));
                if (selectedKey == cardKey) scrollTarget = card;
                grid.Add(WrapSlot(card));
            }
            contentHost.Add(grid);
            UpdateSelection();
            if (scrollTarget != null) ScrollToCard(scrollTarget);
            StartSceneThumbnailPump();
        }

        Button CreateAddButton(SceneModel model, bool adding, bool inLib)
        {
            Button button = null;
            button = new Button(() => AddSceneModelToLibrary(model, button)) { name = "add-scene-model-" + model.Key };
            button.AddToClassList("picker-add-btn");
            ApplyAddButtonState(button, adding, inLib);
            return button;
        }

        void ApplyAddButtonState(Button button, bool adding, bool inLib)
        {
            if (button == null) return;
            button.Clear();
            button.EnableInClassList("picker-add-btn--added", inLib);
            button.EnableInClassList("picker-add-btn--adding", adding);
            if (adding)
            {
                button.text = "Adding…";
                button.SetEnabled(false);
            }
            else if (inLib)
            {
                button.text = "";
                var check = new PickerIcon(PickerIconKind.Check, 14);
                check.AddToClassList("picker-add-check");
                button.Add(check);
                button.Add(Text("In your library", "picker-add-label"));
                button.SetEnabled(false);
            }
            else
            {
                button.text = "Add to library";
                button.SetEnabled(addToLibrary != null);
            }
        }

        async void AddSceneModelToLibrary(SceneModel model, Button button)
        {
            if (addToLibrary == null || model == null || addingSceneKeys.Contains(model.Key)) return;
            addingSceneKeys.Add(model.Key);
            ApplyAddButtonState(button, adding: true, inLib: false);
            try
            {
                await addToLibrary(model);
            }
            catch (Exception error)
            {
                message?.Invoke(error.Message);
            }
            finally
            {
                addingSceneKeys.Remove(model.Key);
                if (IsOpen && activeLibraryTab == PickerSection.Scene) RebuildLibraryGrid();
            }
        }

        void PickSceneModel(SceneModel model)
        {
            if (model == null) return;
            selectedKey = SceneCardKey(model.Key);
            UpdateSelection();
            onChosen?.Invoke(new PickerChoice { Section = PickerSection.Scene, Model = model });
        }

        void StartSceneThumbnailPump()
        {
            if (pendingSceneThumbs.Count == 0 || panel == null) return;
            sceneThumbCancel = new CancellationTokenSource();
            sceneThumbPump = panel.schedule.Execute(PumpSceneThumbnail).Every(1);
        }

        void StopSceneThumbnailPump()
        {
            sceneThumbRevision++;
            sceneThumbPump?.Pause();
            sceneThumbPump = null;
            sceneThumbCancel?.Cancel();
            sceneThumbCancel?.Dispose();
            sceneThumbCancel = null;
            pendingSceneThumbs.Clear();
            renderingSceneThumb = false;
        }

        void PumpSceneThumbnail()
        {
            if (!IsOpen || activeLibraryTab != PickerSection.Scene || pendingSceneThumbs.Count == 0)
            {
                if (!renderingSceneThumb) StopSceneThumbnailPump();
                return;
            }
            if (renderingSceneThumb || Time.frameCount == lastThumbFrame) return;

            while (pendingSceneThumbs.Count > 0)
            {
                var (model, thumbWrap) = pendingSceneThumbs.Dequeue();
                if (thumbWrap == null || thumbWrap.panel == null) continue;
                lastThumbFrame = Time.frameCount;
                if (sceneModelThumbnails.TryGetValue(model.Key, out var cached))
                {
                    if (cached != null) ApplyThumbTexture(thumbWrap, cached);
                    return;
                }
                RenderSceneModelThumbnail(model, thumbWrap, sceneThumbRevision, sceneThumbCancel.Token);
                return;
            }
            StopSceneThumbnailPump();
        }

        async void RenderSceneModelThumbnail(SceneModel model, VisualElement thumbWrap, int revision, CancellationToken token)
        {
            renderingSceneThumb = true;
            try
            {
                var tex = await LoadOrRenderSceneModelThumbnail(model, token);
                if (token.IsCancellationRequested || revision != sceneThumbRevision || context?.Scene != cachedThumbnailsScene)
                {
                    if (tex != null) DestroyTexture(tex);
                    return;
                }
                sceneModelThumbnails[model.Key] = tex;
                if (tex != null && thumbWrap.panel != null) ApplyThumbTexture(thumbWrap, tex);
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                Debug.LogWarning("Could not render scene model thumbnail: " + error.Message);
            }
            finally
            {
                renderingSceneThumb = false;
            }
        }

        async Task<Texture2D> LoadOrRenderSceneModelThumbnail(SceneModel model, CancellationToken token)
        {
            if (model == null) return null;
            if (!string.IsNullOrEmpty(model.Sha256))
            {
                var libPng = Path.ChangeExtension(LibraryIndex.FileOf(libraryFolder(), model.Sha256), ".png");
                if (File.Exists(libPng))
                    return ThumbnailCapture.Load(libPng, DeviceThumbnail.Width, DeviceThumbnail.Height);

                var sceneModel = context?.Scene?.ModelFile;
                if (!string.IsNullOrEmpty(sceneModel))
                {
                    var besidePng = Path.Combine(Path.GetDirectoryName(sceneModel), model.Sha256.ToLowerInvariant() + ".png");
                    if (File.Exists(besidePng))
                        return ThumbnailCapture.Load(besidePng, DeviceThumbnail.Width, DeviceThumbnail.Height);
                }

                // Build offscreen and inactive as LibraryExport.SavePicture does so nothing shows in the room.
                var stage = new GameObject("Scene model thumbnail") { hideFlags = HideFlags.HideAndDontSave };
                stage.SetActive(false);
                try
                {
                    var built = await LibraryDevices.Build(model.Kind, stage.transform, null, false, token, model.Sha256, sceneModel);
                    return await DeviceThumbnail.Render(built, token);
                }
                finally { DestroyTextureOrObject(stage); }
            }

            var parts = model.Parts?.Where(p => p != null).ToArray();
            if (parts == null || parts.Length == 0) return null;
            if (parts.Length == 1) return await DeviceThumbnail.Render(parts[0], token);

            var subject = new GameObject("Scene model thumbnail subject") { hideFlags = HideFlags.HideAndDontSave };
            subject.SetActive(false);
            try
            {
                foreach (var part in parts)
                {
                    var clone = Object.Instantiate(part.gameObject, subject.transform, true);
                    clone.name = part.name;
                }
                return await DeviceThumbnail.Render(subject.transform, token);
            }
            finally { DestroyTextureOrObject(subject); }
        }

        static void ApplyThumbTexture(VisualElement thumbWrap, Texture2D tex)
        {
            var missing = thumbWrap.Q(className: "picker-thumb-missing");
            missing?.RemoveFromHierarchy();
            if (thumbWrap.Q(className: "picker-thumb") == null) thumbWrap.Insert(0, ThumbImage(tex));
        }

        static Image ThumbImage(Texture2D texture)
        {
            var img = new Image { image = texture, scaleMode = ScaleMode.ScaleAndCrop, pickingMode = PickingMode.Ignore };
            img.AddToClassList("picker-thumb");
            return img;
        }

        void ClearSceneModelThumbnails()
        {
            StopSceneThumbnailPump();
            foreach (var tex in sceneModelThumbnails.Values) DestroyTexture(tex);
            sceneModelThumbnails.Clear();
        }

        void ScrollToCard(VisualElement card)
        {
            if (card == null || bodyScroll == null) return;
            void ScrollNow()
            {
                if (bodyScroll != null && card.panel != null) bodyScroll.ScrollTo(card);
            }
            if (!float.IsNaN(card.layout.height) && card.layout.height > 0)
            {
                ScrollNow();
                return;
            }
            EventCallback<GeometryChangedEvent> once = null;
            once = _ =>
            {
                card.UnregisterCallback(once);
                ScrollNow();
            };
            card.RegisterCallback(once);
        }

        void PickDeviceOrModel(PickerSection section, LibraryItem item)
        {
            selectedKey = CardKey(section, item);
            UpdateSelection();
            onChosen?.Invoke(new PickerChoice { Section = section, Item = item });
        }

        void RemoveModel(LibraryItem item)
        {
            void DoRemove()
            {
                try
                {
                    LibraryIndex.Remove(libraryFolder(), item.id);
                    if (selectedKey == CardKey(PickerSection.Models, item)) selectedKey = null;
                    RebuildLibraryGrid();
                }
                catch (Exception error) { message?.Invoke(error.Message); }
            }

            if (confirm != null) confirm("Remove from the library?", "Scenes that already use it keep their own copy.", DoRemove);
            else DoRemove();
        }

        void RebuildSteps()
        {
            if (contentHost == null) return;
            StopSceneThumbnailPump();
            createView?.Dispose();
            createView = null;
            ReleaseTextures();
            selectable.Clear();
            contentHost.Clear();

            var list = Box("picker-kind-list");
            deviceKindRow = StepKindRow("picker-step-device", PickerIconKind.Device, "Use a device",
                "Done when the device is set the way you ask.", () => ToggleStepDrawer(StepKinds.Device));
            list.Add(deviceKindRow);
            deviceDrawer = Box("picker-kind-drawer");
            BuildStepDevices(deviceDrawer);
            list.Add(deviceDrawer);

            visitKindRow = StepKindRow("picker-step-visit", PickerIconKind.Pin, "Visit a point",
                "Done when the trainee reaches it.", () => ToggleStepDrawer(StepKinds.Visit));
            list.Add(visitKindRow);
            visitDrawer = Box("picker-kind-drawer");
            BuildStepPoints(visitDrawer);
            list.Add(visitDrawer);

            sayKindRow = StepKindRow("picker-step-say", PickerIconKind.Piko, "Piko says",
                "Piko reads your text, then the trainee continues.", () => ChooseSimpleStep(StepKinds.Say));
            list.Add(sayKindRow);

            questionKindRow = StepKindRow("picker-step-question", PickerIconKind.Question, "Ask a question",
                "Asked in the exam. Practice explains the answer.", () => ChooseSimpleStep(StepKinds.Question));
            list.Add(questionKindRow);

            contentHost.Add(list);
            UpdateStepKindState();
            UpdateSelection();
        }

        void ToggleStepDrawer(string kind)
        {
            openStepKind = kind;
            UpdateStepKindState();
        }

        void ChooseSimpleStep(string kind)
        {
            openStepKind = kind;
            selectedKey = "step:" + kind;
            UpdateStepKindState();
            UpdateSelection();
            onChosen?.Invoke(new PickerChoice { Section = PickerSection.Steps, StepKind = kind });
        }

        void UpdateStepKindState()
        {
            bool deviceOpen = openStepKind == StepKinds.Device;
            bool visitOpen = openStepKind == StepKinds.Visit;
            deviceKindRow?.EnableInClassList("is-selected", deviceOpen);
            visitKindRow?.EnableInClassList("is-selected", visitOpen);
            sayKindRow?.EnableInClassList("is-selected", openStepKind == StepKinds.Say);
            questionKindRow?.EnableInClassList("is-selected", openStepKind == StepKinds.Question);
            if (deviceDrawer != null) deviceDrawer.style.display = deviceOpen ? DisplayStyle.Flex : DisplayStyle.None;
            if (visitDrawer != null) visitDrawer.style.display = visitOpen ? DisplayStyle.Flex : DisplayStyle.None;
        }

        void BuildStepDevices(VisualElement drawer)
        {
            var devices = ControllableDevices();
            if (devices.Count == 0) { drawer.Add(Text("No controllable devices in this scene.", "picker-empty")); return; }
            var grid = Box("picker-grid");
            var folder = libraryFolder();
            foreach (var d in devices)
            {
                var tex = DeviceThumbnail.Load(d, folder, loadedTextures);
                var deviceId = d.id;
                var card = BuildPictureCard("picker-device-" + deviceId, d.title, null, tex, BadgeOf(d.kind), 0, true, () =>
                {
                    selectedKey = "picker-device-" + deviceId;
                    UpdateSelection();
                    onChosen?.Invoke(new PickerChoice { Section = PickerSection.Steps, StepKind = StepKinds.Device, TargetId = deviceId });
                }, null);
                grid.Add(WrapSlot(card));
            }
            drawer.Add(grid);
        }

        void BuildStepPoints(VisualElement drawer)
        {
            var points = PointOrder.For(context?.Project?.editor);
            if (points.Count == 0) { drawer.Add(Text("No points in this scene.", "picker-empty")); return; }
            foreach (var spot in points)
            {
                var spotId = spot.id;
                var key = "step-visit:" + spotId;
                var row = new Button(() =>
                {
                    selectedKey = key;
                    UpdateSelection();
                    onChosen?.Invoke(new PickerChoice { Section = PickerSection.Steps, StepKind = StepKinds.Visit, TargetId = spotId });
                })
                { name = "picker-point-" + spotId };
                row.AddToClassList("picker-point-row");
                row.Add(new PickerIcon(PickerIconKind.Pin, 18));
                var dot = Dot();
                row.Add(dot);
                row.Add(Text(spot.title ?? "", "picker-row-title"));
                selectable.Add((key, row, null));
                drawer.Add(row);
            }
        }

        List<EquipmentDefinition> ControllableDevices()
        {
            var result = new List<EquipmentDefinition>();
            var catalogue = context?.Catalogue;
            if (catalogue == null) return result;
            var equipment = context.Project?.equipment;
            if (equipment != null)
            {
                foreach (var d in equipment)
                    if (d != null && d.kind != DeviceLibrary.ModelKind && catalogue.For(d.kind).Count > 0) result.Add(d);
            }
            if (context.Scene?.Cockpit != null &&
                (equipment == null || !equipment.Any(d => d != null && (d.kind == CockpitChecklist.Kind || d.id == CockpitChecklist.EquipmentId))) &&
                catalogue.For(CockpitChecklist.Kind).Count > 0)
            {
                result.Add(CockpitChecklist.Definition());
            }
            return result;
        }

        void RebuildTrainings()
        {
            if (contentHost == null) return;
            StopSceneThumbnailPump();
            createView?.Dispose();
            createView = null;
            ReleaseTextures();
            selectable.Clear();
            contentHost.Clear();

            var list = Box("picker-training-list");
            var trainings = (runner?.Trainings ?? Array.Empty<Training>()).Where(t => t?.steps?.Count > 0).ToList();
            if (trainings.Count == 0) { contentHost.Add(Text("No trainings in this scene.", "picker-empty")); return; }

            var lang = language();
            var defaultId = runner?.Default?.id;
            foreach (var training in trainings)
            {
                var id = training.id;
                var title = training.title?.In(lang);
                if (string.IsNullOrEmpty(title)) title = "Untitled";
                var key = "training:" + id;
                // Put the title directly in Button.text so UI helpers can locate and press rows by title.
                var row = new Button(() =>
                {
                    selectedKey = key;
                    UpdateSelection();
                    onChosen?.Invoke(new PickerChoice { Section = PickerSection.Trainings, TrainingId = id });
                })
                { name = "picker-training-" + id, text = title };
                row.AddToClassList("picker-training-row");
                row.Add(Dot());

                var meta = Box("picker-training-meta-row");
                meta.pickingMode = PickingMode.Ignore;
                if (id == defaultId) meta.Add(Text("Default", "picker-default-chip"));
                int count = training.steps.Count;
                meta.Add(Text(count == 1 ? "1 step" : count + " steps", "picker-training-meta"));
                row.Add(meta);
                selectable.Add((key, row, null));
                list.Add(row);
            }
            contentHost.Add(list);
            UpdateSelection();
        }

        Button BuildPictureCard(string name, string title, string subtitle, Texture2D texture, string badge, int countInRoom, bool enabled, Action click, string countLabel)
        {
            var card = new Button(click) { name = name };
            card.AddToClassList("picker-card");
            card.SetEnabled(enabled);

            var thumbWrap = Box("picker-thumb-wrap");
            thumbWrap.pickingMode = PickingMode.Ignore;
            thumbWrap.RegisterCallback<GeometryChangedEvent>(evt =>
            {
                float w = evt.newRect.width;
                if (!float.IsNaN(w) && w > 0) thumbWrap.style.height = w * 0.75f;
            });
            if (texture != null)
            {
                thumbWrap.Add(ThumbImage(texture));
            }
            else
            {
                var missing = Box("picker-thumb-missing");
                missing.pickingMode = PickingMode.Ignore;
                missing.Add(Text(badge ?? "", "picker-badge"));
                thumbWrap.Add(missing);
            }
            if (countInRoom > 0 && !string.IsNullOrEmpty(countLabel)) thumbWrap.Add(Text(countLabel, "picker-count-chip"));
            card.Add(thumbWrap);

            var body = Box("picker-card-body");
            body.pickingMode = PickingMode.Ignore;
            var titleRow = Box("picker-card-title-row");
            titleRow.pickingMode = PickingMode.Ignore;
            titleRow.Add(Dot());
            titleRow.Add(Text(title ?? "", "picker-card-title"));
            body.Add(titleRow);
            if (!string.IsNullOrEmpty(subtitle)) body.Add(Text(subtitle, "picker-card-sub"));
            card.Add(body);

            selectable.Add((name, card, null));
            return card;
        }

        Button StepKindRow(string name, PickerIconKind icon, string title, string subtitle, Action click)
        {
            var row = new Button(click) { name = name };
            row.AddToClassList("picker-kind-row");
            row.Add(new PickerIcon(icon, 18));
            var copy = Box("picker-kind-copy");
            copy.pickingMode = PickingMode.Ignore;
            var titleRow = Box("picker-kind-title-row");
            titleRow.pickingMode = PickingMode.Ignore;
            titleRow.Add(Dot());
            titleRow.Add(Text(title, "picker-kind-title"));
            copy.Add(titleRow);
            copy.Add(Text(subtitle, "picker-kind-sub"));
            row.Add(copy);
            return row;
        }

        Button TabButton(string name, string text, Action click)
        {
            var button = new Button(click) { name = name };
            button.AddToClassList("picker-seg-btn");
            button.Add(Dot());
            button.Add(Text(text, "picker-seg-label"));
            return button;
        }

        void UpdateSelection()
        {
            foreach (var (key, target, mirror) in selectable)
            {
                bool on = selectedKey != null && key == selectedKey;
                target.EnableInClassList("is-selected", on);
                mirror?.EnableInClassList("is-selected", on);
            }
        }

        int CountInRoom(string equipmentKind, string sha256)
        {
            var equipment = context?.Project?.equipment;
            if (equipment == null) return 0;
            if (sha256 != null)
                return equipment.Count(d => d != null && string.Equals(d.librarySha256, sha256, StringComparison.OrdinalIgnoreCase));
            return equipment.Count(d => d != null && d.kind == equipmentKind);
        }

        string LimitProblem()
        {
            if (deviceLimitProblem != null) return deviceLimitProblem();
            var project = context?.Project;
            if (project == null) return null;
            return project.equipment.Count >= 64 ? "A project can hold up to 64 devices." :
                project.editor.hotspots.Count >= 100 ? "A project can hold up to 100 information points. Remove one to add a device." :
                project.editor.zones.Count >= 32 ? "A project can hold up to 32 areas. Remove one to add a device." : null;
        }

        static List<LibraryItem> FilterItems(IReadOnlyList<LibraryItem> items, string query, PikoLanguage lang) =>
            query.Length == 0 ? items.ToList() : items.Where(i => TitleOf(i, lang).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0).ToList();

        static string CardKey(PickerSection section, LibraryItem item) =>
            section == PickerSection.Devices ? "library-" + item.equipmentKind : "library-item-" + item.id;

        static string SceneCardKey(string modelKey) => "scene-model-" + modelKey;

        static string TitleOf(LibraryItem item, PikoLanguage lang)
        {
            var text = item.title?.In(lang);
            if (!string.IsNullOrWhiteSpace(text)) return text;
            return DeviceLibrary.Find(item.equipmentKind)?.Title ?? item.equipmentKind ?? "";
        }

        static string MountTextOf(LibraryItem item) =>
            DeviceLibrary.Find(item.equipmentKind)?.MountText ??
            (item.mount == DeviceMount.Floor ? "Stands on the floor" : item.mount == DeviceMount.Wall ? "Mounts on a wall" : "On a table, trolley or wall");

        static string BadgeOf(string kind) => DeviceLibrary.Find(kind)?.Badge ?? kind?.ToUpperInvariant() ?? "";

        void BindEscape()
        {
            var target = panel?.panel?.visualTree ?? host;
            if (target == null || target == keyTarget) return;
            UnbindEscape();
            keyTarget = target;
            keyTarget.RegisterCallback<KeyDownEvent>(OnEscapeKey, TrickleDown.TrickleDown);
            keyTarget.RegisterCallback<NavigationCancelEvent>(OnEscapeCancel, TrickleDown.TrickleDown);
        }

        void UnbindEscape()
        {
            if (keyTarget == null) return;
            keyTarget.UnregisterCallback<KeyDownEvent>(OnEscapeKey, TrickleDown.TrickleDown);
            keyTarget.UnregisterCallback<NavigationCancelEvent>(OnEscapeCancel, TrickleDown.TrickleDown);
            keyTarget = null;
        }

        void OnEscapeKey(KeyDownEvent evt)
        {
            if (evt.keyCode == KeyCode.Escape) HandleEscapeEvent(evt);
        }

        void OnEscapeCancel(NavigationCancelEvent evt) => HandleEscapeEvent(evt);

        void HandleEscapeEvent(EventBase evt)
        {
            if (!IsOpen || (canEscape != null && !canEscape())) return;
            evt.StopImmediatePropagation();
            // The host decides (it may cancel a placement first); without one the picker just closes.
            if (escape != null) escape(); else Close();
        }

        void ReleaseTextures()
        {
            foreach (var tex in loadedTextures) DestroyTexture(tex);
            loadedTextures.Clear();
        }

        static void DestroyTexture(Texture2D tex) => DestroyTextureOrObject(tex);

        static void DestroyTextureOrObject(Object thing)
        {
            if (thing == null) return;
            if (Application.isPlaying) Object.Destroy(thing); else Object.DestroyImmediate(thing);
        }

        static VisualElement Box(string className) { var box = new VisualElement(); box.AddToClassList(className); return box; }
        static VisualElement WrapSlot(VisualElement card) { var slot = Box("picker-card-slot"); slot.Add(card); return slot; }

        static Label Text(string text, string className)
        {
            var label = new Label(text ?? "") { pickingMode = PickingMode.Ignore };
            label.AddToClassList(className);
            return label;
        }

        static VisualElement Dot()
        {
            var dot = new VisualElement { pickingMode = PickingMode.Ignore };
            dot.AddToClassList("picker-dot");
            return dot;
        }

        static Button IconButton(string name, string tooltip, PickerIconKind icon, Action click)
        {
            var button = new Button(click) { name = name, tooltip = tooltip };
            button.AddToClassList("picker-icon-btn");
            button.Add(new PickerIcon(icon, 18));
            return button;
        }

        enum PickerIconKind { Back, Close, Search, Device, Pin, Piko, Question, Check }

        sealed class PickerIcon : VisualElement
        {
            readonly PickerIconKind kind;

            public PickerIcon(PickerIconKind kind, float size)
            {
                this.kind = kind;
                AddToClassList("picker-ico");
                style.width = size; style.height = size; style.flexShrink = 0;
                pickingMode = PickingMode.Ignore;
                generateVisualContent += Draw;
            }

            void Draw(MeshGenerationContext context)
            {
                float w = contentRect.width, h = contentRect.height;
                if (w <= 0 || h <= 0) return;
                float s = Mathf.Min(w, h) / 24f;
                var painter = context.painter2D;
                var color = resolvedStyle.color;
                painter.strokeColor = color;
                painter.fillColor = color;
                painter.lineWidth = 1.75f * s;
                painter.lineCap = LineCap.Round;
                painter.lineJoin = LineJoin.Round;

                Vector2 P(float x, float y) => new Vector2(x * s, y * s);
                void Line(float x1, float y1, float x2, float y2) { painter.BeginPath(); painter.MoveTo(P(x1, y1)); painter.LineTo(P(x2, y2)); painter.Stroke(); }
                void Circle(float cx, float cy, float r, bool fill = false)
                {
                    painter.BeginPath();
                    painter.Arc(P(cx, cy), r * s, Angle.Degrees(0), Angle.Degrees(360), ArcDirection.Clockwise);
                    if (fill) painter.Fill(FillRule.NonZero); else painter.Stroke();
                }

                switch (kind)
                {
                    case PickerIconKind.Back:
                        Line(19, 12, 5, 12);
                        painter.BeginPath(); painter.MoveTo(P(11, 6)); painter.LineTo(P(5, 12)); painter.LineTo(P(11, 18)); painter.Stroke();
                        break;
                    case PickerIconKind.Close:
                        Line(18, 6, 6, 18); Line(6, 6, 18, 18);
                        break;
                    case PickerIconKind.Search:
                        Circle(10.5f, 10.5f, 6.5f); Line(15.5f, 15.5f, 20.5f, 20.5f); Circle(10.5f, 10.5f, 1.5f, true);
                        break;
                    case PickerIconKind.Device:
                        painter.BeginPath();
                        painter.MoveTo(P(12, 3.5f)); painter.LineTo(P(19.5f, 7.75f)); painter.LineTo(P(19.5f, 16.25f));
                        painter.LineTo(P(12, 20.5f)); painter.LineTo(P(4.5f, 16.25f)); painter.LineTo(P(4.5f, 7.75f));
                        painter.ClosePath(); painter.Stroke();
                        Line(4.5f, 7.75f, 8.5f, 10); Line(19.5f, 7.75f, 15.5f, 10); Line(12, 16, 12, 20.5f);
                        Circle(12, 12, 1.75f, true);
                        break;
                    case PickerIconKind.Pin:
                        Circle(12, 10, 5.5f); Line(12, 15.5f, 12, 21); Circle(12, 10, 1.75f, true);
                        break;
                    case PickerIconKind.Piko:
                        painter.BeginPath();
                        painter.MoveTo(P(6, 6)); painter.LineTo(P(18, 6)); painter.LineTo(P(20, 8)); painter.LineTo(P(20, 16));
                        painter.LineTo(P(18, 18)); painter.LineTo(P(6, 18)); painter.LineTo(P(4, 16)); painter.LineTo(P(4, 8));
                        painter.ClosePath(); painter.Stroke();
                        Circle(9.5f, 12, 1.25f, true); Circle(14.5f, 12, 1.25f, true);
                        Line(12, 6, 12, 3); Line(9, 21, 15, 21);
                        break;
                    case PickerIconKind.Question:
                        Circle(12, 12, 9);
                        painter.BeginPath(); painter.MoveTo(P(9.5f, 9.25f)); painter.LineTo(P(11.5f, 7.75f)); painter.LineTo(P(14, 8.5f));
                        painter.LineTo(P(14.5f, 10.5f)); painter.LineTo(P(12, 12.25f)); painter.LineTo(P(12, 13.75f)); painter.Stroke();
                        Circle(12, 16.75f, 1.25f, true);
                        break;
                    case PickerIconKind.Check:
                        painter.BeginPath(); painter.MoveTo(P(20, 6)); painter.LineTo(P(9, 17)); painter.LineTo(P(4, 12)); painter.Stroke();
                        break;
                }
            }
        }
    }
}
