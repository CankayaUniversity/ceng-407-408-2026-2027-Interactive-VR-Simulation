using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;
using Object = UnityEngine.Object;

namespace WorkplaceStudio.Desktop
{
    public enum PickerSection { Devices, Models, Steps, Trainings }

    public sealed class PickerChoice
    {
        public PickerSection Section;
        public LibraryItem Item;
        public string StepKind, TargetId, TrainingId;
    }

    // The one right-hand side panel for "what to add": devices and models to place, training step kinds/targets,
    // and trainings to start.
    public sealed class ItemPicker : ISceneComponent
    {
        readonly TrainingRunner runner;
        readonly Func<PikoLanguage> language;
        readonly Func<string> libraryFolder, deviceLimitProblem;
        readonly Action<string, string, Action> confirm;
        readonly Action<string> message;
        readonly Func<bool> canEscape, escape;
        readonly List<Texture2D> loadedTextures = new List<Texture2D>();
        readonly List<(string Key, VisualElement Target)> selectable = new List<(string, VisualElement)>();

        SceneContext context;
        VisualElement host, panel, keyTarget, contentHost, deviceDrawer, visitDrawer;
        TextField searchField;
        Button devicesTab, modelsTab, deviceKindRow, visitKindRow, sayKindRow, questionKindRow;
        PickerSection[] currentSections;
        Action<PickerChoice> onChosen;
        PickerSection activeLibraryTab;
        string searchQuery = "", openStepKind = StepKinds.Device, selectedKey;

        public ItemPicker(TrainingRunner runner = null, Func<PikoLanguage> language = null, Func<string> libraryFolder = null,
            Func<string> deviceLimitProblem = null, Action<string, string, Action> confirm = null, Action<string> message = null,
            Func<bool> canEscape = null, Func<bool> escape = null)
        {
            this.runner = runner;
            this.language = language ?? (() => PikoLanguage.English);
            this.libraryFolder = libraryFolder ?? (() => StudioPaths.Library);
            this.deviceLimitProblem = deviceLimitProblem;
            this.confirm = confirm;
            this.message = message;
            this.canEscape = canEscape;
            this.escape = escape;
        }

        public bool IsOpen => panel != null;
        public event Action Closed;

        public void Attach(SceneContext context)
        {
            this.context = context;
            if (context != null) context.Changed += OnContextChanged;
        }

        public void Detach()
        {
            if (context != null) context.Changed -= OnContextChanged;
            context = null;
            Close();
        }

        public void Open(VisualElement host, string title, PickerSection[] sections, Action<PickerChoice> chosen, Action back = null)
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
            selectedKey = null;
            openStepKind = StepKinds.Device;
            activeLibraryTab = sections.Contains(PickerSection.Devices) ? PickerSection.Devices : PickerSection.Models;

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

            var body = new ScrollView(ScrollViewMode.Vertical);
            body.AddToClassList("picker-body");
            body.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            body.contentContainer.AddToClassList("picker-body-content");
            panel.Add(body);

            BuildBody(body.contentContainer);
            host.Add(panel);
            SyncSidePanel(host);
            if (panel.panel != null) BindEscape();
        }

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
            ReleaseTextures();
            selectable.Clear();
            panel?.RemoveFromHierarchy();
            SyncSidePanel(host);
            panel = null;
            host = null;
            contentHost = null;
            searchField = null;
            devicesTab = modelsTab = null;
            deviceKindRow = visitKindRow = sayKindRow = questionKindRow = null;
            deviceDrawer = visitDrawer = null;
            currentSections = null;
            onChosen = null;
        }

        void OnContextChanged()
        {
            if (!IsOpen) return;
            if (HasDevicesOrModels()) RebuildLibraryGrid();
            else if (currentSections.Contains(PickerSection.Steps)) RebuildSteps();
            else if (currentSections.Contains(PickerSection.Trainings)) RebuildTrainings();
        }

        bool HasDevicesOrModels() => currentSections != null &&
            (currentSections.Contains(PickerSection.Devices) || currentSections.Contains(PickerSection.Models));

        void BuildBody(VisualElement container)
        {
            if (HasDevicesOrModels())
            {
                var searchBox = Box("picker-search-box");
                searchBox.Add(new PickerIcon(PickerIconKind.Search, 18));
                searchField = new TextField { name = "picker-search" };
                searchField.AddToClassList("picker-search");
                searchField.textEdition.placeholder = "Search devices and models";
                searchField.RegisterValueChangedCallback(evt => { searchQuery = evt.newValue ?? ""; RebuildLibraryGrid(); });
                searchBox.Add(searchField);
                container.Add(searchBox);

                if (currentSections.Contains(PickerSection.Devices) && currentSections.Contains(PickerSection.Models))
                {
                    var seg = Box("picker-seg");
                    devicesTab = TabButton("picker-tab-devices", "Devices", () => SwitchLibraryTab(PickerSection.Devices));
                    modelsTab = TabButton("picker-tab-models", "Models", () => SwitchLibraryTab(PickerSection.Models));
                    seg.Add(devicesTab);
                    seg.Add(modelsTab);
                    container.Add(seg);
                    UpdateLibraryTabs();
                }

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
            UpdateLibraryTabs();
            RebuildLibraryGrid();
        }

        void UpdateLibraryTabs()
        {
            devicesTab?.EnableInClassList("is-selected", activeLibraryTab == PickerSection.Devices);
            modelsTab?.EnableInClassList("is-selected", activeLibraryTab == PickerSection.Models);
        }

        void RebuildLibraryGrid()
        {
            if (contentHost == null) return;
            ReleaseTextures();
            selectable.Clear();
            contentHost.Clear();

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
                        tex, BadgeOf(item.equipmentKind), count, limit == null, () => PickDeviceOrModel(PickerSection.Devices, item));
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
                contentHost.Add(Text("Devices you add from your scenes appear here. Open a point on a device in the Editor and choose Add to library.", "picker-empty"));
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
                var where = !string.IsNullOrWhiteSpace(item.sourceScene) ? "From " + item.sourceScene : MountTextOf(item);
                var card = BuildPictureCard("library-item-" + item.id, TitleOf(item, lang), where,
                    tex, BadgeOf(item.equipmentKind), count, limit == null, () => PickDeviceOrModel(PickerSection.Models, item));
                var slot = WrapSlot(card);
                var remove = IconButton("remove-library-item-" + item.id, "Remove from library", PickerIconKind.Close, () => RemoveModel(item));
                remove.AddToClassList("picker-card-remove");
                slot.Add(remove);
                modelGrid.Add(slot);
            }
            contentHost.Add(modelGrid);
            UpdateSelection();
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
                "Two to four choices, one right answer.", () => ChooseSimpleStep(StepKinds.Question));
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
                Texture2D tex = null;
                if (!string.IsNullOrEmpty(d.librarySha256))
                {
                    var png = Path.ChangeExtension(LibraryIndex.FileOf(folder, d.librarySha256), ".png");
                    tex = ThumbnailCapture.Load(png, DeviceThumbnail.Width, DeviceThumbnail.Height);
                    if (tex != null) loadedTextures.Add(tex);
                }
                if (tex == null) tex = Resources.Load<Texture2D>("DeviceThumbnails/" + d.kind);
                var deviceId = d.id;
                var card = BuildPictureCard("picker-device-" + deviceId, d.title, null, tex, BadgeOf(d.kind), 0, true, () =>
                {
                    selectedKey = "picker-device-" + deviceId;
                    UpdateSelection();
                    onChosen?.Invoke(new PickerChoice { Section = PickerSection.Steps, StepKind = StepKinds.Device, TargetId = deviceId });
                });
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
                selectable.Add((key, row));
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
                    if (d != null && catalogue.For(d.kind).Count > 0) result.Add(d);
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
                selectable.Add((key, row));
                list.Add(row);
            }
            contentHost.Add(list);
            UpdateSelection();
        }

        Button BuildPictureCard(string name, string title, string subtitle, Texture2D texture, string badge, int countInRoom, bool enabled, Action click)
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
                var img = new Image { image = texture, scaleMode = ScaleMode.ScaleAndCrop, pickingMode = PickingMode.Ignore };
                img.AddToClassList("picker-thumb");
                thumbWrap.Add(img);
            }
            else
            {
                var missing = Box("picker-thumb-missing");
                missing.pickingMode = PickingMode.Ignore;
                missing.Add(Text(badge ?? "", "picker-badge"));
                thumbWrap.Add(missing);
            }
            if (countInRoom > 0) thumbWrap.Add(Text(countInRoom == 1 ? "1 in this room" : countInRoom + " in this room", "picker-count-chip"));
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

            selectable.Add((name, card));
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
            foreach (var (key, target) in selectable)
                target.EnableInClassList("is-selected", selectedKey != null && key == selectedKey);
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
            foreach (var tex in loadedTextures)
                if (tex != null) { if (Application.isPlaying) Object.Destroy(tex); else Object.DestroyImmediate(tex); }
            loadedTextures.Clear();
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

        enum PickerIconKind { Back, Close, Search, Device, Pin, Piko, Question }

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
                }
            }
        }
    }
}
