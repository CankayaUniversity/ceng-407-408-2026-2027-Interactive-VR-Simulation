using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // Every scene in one place (spec "Scenes kütüphanesi"). The strip at the bottom of the home screen is the closed
    // sheet: Scenes in the top bar or "All scenes ↑" opens it upward into the library below the top bar (0.6 s) while
    // the shade darkens the scene; Scenes, Esc or ↓ close it again. The sheet keeps the library's size at all times and
    // the strip inside it is moved down (a translate, which changes no layout) until only its head and first row show:
    // sizing the sheet from its own content made the layout feed back on itself and never settle. The library has a search by name, Watch build on a
    // scene's picture and the rest in its ⋯ menu (Edit points, Rename, Delete); which actions show, and why one is off,
    // come from SceneActions. A deleted scene goes to the trash with an Undo toast.
    public sealed class ScenesLibrary
    {
        public const int StripLength = 8;
        public const float MoveSeconds = .6f, UndoSeconds = 8f;
        const float ItemGap = 18, MenuWidth = 210, MenuGap = 6, StartHeight = 215, PikoReserve = 190;
        // The actions this build has a place for (all of SceneAction).
        static readonly HashSet<SceneAction> Wired = new HashSet<SceneAction>
            { SceneAction.Open, SceneAction.WatchBuild, SceneAction.Revise, SceneAction.EditPoints, SceneAction.Rebuild, SceneAction.Rename, SceneAction.Delete };
        static readonly SceneAction[] OnPicture = { SceneAction.WatchBuild, SceneAction.Revise };
        static readonly SceneAction[] InMenu = { SceneAction.WatchBuild, SceneAction.Revise, SceneAction.EditPoints, SceneAction.Rebuild, SceneAction.Rename, SceneAction.Delete };

        readonly IStudioHost host;
        readonly VisualElement screen, head, row;
        readonly Label title, hint;
        readonly SceneImages images;
        readonly Func<bool> active, closeLibrary, closeMenu, cancelRename;
        readonly ScrollView scroll;
        readonly TextField search;
        readonly Button allTile;
        readonly Label empty, allCount;
        readonly List<FilmstripItem> items = new List<FilmstripItem>();
        VisualElement menu, menuCatcher;
        FilmstripItem menuItem, renaming;
        Button menuButton;
        IVisualElementScheduledItem settle;
        // The strip's height: its head and one row of scenes down to the line under their names; measured while closed.
        // `shift` is how far the strip is moved down inside the sheet.
        float closedHeight = StartHeight, shift = float.NaN;
        bool open;

        // The sheet (the library's frame, which takes no pointer), the strip in it (the library while open) and the
        // shade under them.
        public VisualElement Sheet { get; }
        // The "All scenes" tile at the end of the strip; HomeScreen sets its ink from the picture behind it.
        public VisualElement AllTile => allTile;
        public VisualElement Strip { get; }
        public VisualElement Shade { get; }
        public bool IsOpen => open;
        public IReadOnlyList<FilmstripItem> Items => items;
        // A scene's menu or name field is open: rebuilding the scenes now would take it away.
        public bool Busy => menu != null || renaming != null;
        public event Action<bool> Toggled;
        public event Action<SceneEntry> Deleted;
        public event Action BusyEnded;
        // The strip's measured height changed: the headline block may have to move.
        public event Action Resized;

        // `screen` is the home screen the sheet and the shade go into, `images` its pictures and `active` whether it is
        // showing (the scenes only act then).
        public ScenesLibrary(IStudioHost host, VisualElement screen, SceneImages images, Func<bool> active)
        {
            this.host = host ?? throw new ArgumentNullException(nameof(host));
            this.screen = screen ?? throw new ArgumentNullException(nameof(screen));
            this.images = images ?? throw new ArgumentNullException(nameof(images));
            this.active = active ?? (() => true);
            closeLibrary = () => { if (!open) return false; Close(); return true; };
            closeMenu = () =>
            {
                if (menu == null) return false;
                var button = menuButton;
                CloseMenu();
                if (button?.panel != null) button.Focus();
                return true;
            };
            cancelRename = () =>
            {
                if (renaming == null) return false;
                var item = renaming; renaming = null;
                item.EndEditTitle();
                if (item.panel != null) item.Focus();
                AfterBusy();
                return true;
            };

            Shade = new VisualElement { name = "scenes-shade", pickingMode = PickingMode.Ignore };
            Shade.AddToClassList("scenes-shade");
            screen.Add(Shade);

            Sheet = new VisualElement { name = "scenes-sheet", pickingMode = PickingMode.Ignore };
            Sheet.AddToClassList("scenes-sheet");
            screen.Add(Sheet);
            Strip = new VisualElement { name = "home-strip" };
            Strip.AddToClassList("home-strip");
            Sheet.Add(Strip);
            head = Box("home-strip-head"); Strip.Add(head);
            title = Text("Recent scenes", "home-strip-title"); StudioTheme.ApplyDisplay(title); head.Add(title);
            hint = Text("hover to see the photo it came from", "home-strip-hint"); head.Add(hint);
            search = new TextField { name = "library-search", tooltip = "Search scenes (Ctrl+F)" };
            search.AddToClassList("library-search");
            search.textEdition.placeholder = "Search by name";
            search.RegisterValueChangedCallback(_ => UpdateShown());
            head.Add(search);
            var openFolder = StudioButtons.Make("Open a project folder", "secondary", () => host.OpenProjectFolder(), StudioIconKind.Folder, "library-open-folder");
            openFolder.AddToClassList("library-open-folder"); head.Add(openFolder);
            // Esc and Scenes close the library from the keyboard, so the close button stays out of the Tab order (search, then scenes).
            var close = StudioButtons.Icon(StudioIconKind.Close, "Close", () => Close(), "library-close");
            close.tabIndex = -1; close.AddToClassList("library-close");
            head.Add(close);

            scroll = new ScrollView(ScrollViewMode.Vertical)
            {
                verticalScrollerVisibility = ScrollerVisibility.Hidden, horizontalScrollerVisibility = ScrollerVisibility.Hidden
            };
            scroll.AddToClassList("library-scroll"); Strip.Add(scroll);
            scroll.verticalScroller.valueChanged += _ => CloseMenu();
            row = Box("home-strip-row"); scroll.Add(row);
            allTile = new Button(() => { if (this.active()) Open(); }) { name = "scenes-all-tile" };
            allTile.AddToClassList("scenes-all-tile");
            var allIcon = new StudioIcon(StudioIconKind.Scenes, 24) { pickingMode = PickingMode.Ignore };
            allIcon.AddToClassList("scenes-all-icon"); allTile.Add(allIcon);
            allTile.Add(Text("All scenes →", "scenes-all-title"));
            allCount = Text("0 scenes", "scenes-all-count"); allTile.Add(allCount);
            row.Add(allTile);
            empty = Text("", "library-empty"); empty.style.display = DisplayStyle.None; scroll.Add(empty);
            row.RegisterCallback<GeometryChangedEvent>(_ => { UpdateShown(); Remeasure(); });
            head.RegisterCallback<GeometryChangedEvent>(_ => Remeasure());
            Sheet.RegisterCallback<GeometryChangedEvent>(_ => Shift());
            Sheet.RegisterCallback<KeyDownEvent>(OnSheetKeyDown, TrickleDown.TrickleDown);
        }

        // Rebuilds the scenes, most recent first; `current` is the key of the scene behind the home screen. Run inside
        // the home screen's SceneImages Begin/End, which keeps the pictures asked for here.
        public void Refresh(IReadOnlyList<SceneEntry> scenes, string current)
        {
            CancelRename(); CloseMenu();
            row.Clear(); items.Clear();
            var engine = host.Engine;
            foreach (var entry in scenes ?? new SceneEntry[0])
            {
                FilmstripItem item = null;
                item = new FilmstripItem(entry, images.Thumbnail(entry), images.Photo(entry), current != null && SceneKeys.Same(entry.Key, current),
                    _ => Run(item, SceneAction.Open), images.Layer);
                SetActions(item, engine);
                row.Add(item); items.Add(item);
            }
            row.Add(allTile);
            allCount.text = items.Count == 1 ? "1 scene" : items.Count + " scenes";
            UpdateShown();
        }

        // The engine's state changed (its status check finished): each scene's buttons again, without rebuilding the
        // row. Left alone while a menu or a rename is open.
        public void UpdateActions()
        {
            if (menu != null || renaming != null) return;
            var engine = host.Engine;
            foreach (var item in items) SetActions(item, engine);
        }

        void SetActions(FilmstripItem item, EngineState engine)
        {
            var states = SceneActions.For(item.Entry, engine).Where(s => s.Visible && Wired.Contains(s.Action)).ToList();
            var menuStates = states.Where(s => InMenu.Contains(s.Action)).ToList();
            item.SetActions(states.Where(s => OnPicture.Contains(s.Action)), action => Run(item, action),
                menuStates.Count > 0 ? button => ShowMenu(item, menuStates, button) : (Action<Button>)null);
        }

        public void Toggle()
        {
            if (open) Close(); else Open();
        }

        // Up into the library: the scenes wrap into a grid, the search takes the keyboard and Esc closes it again.
        public void Open(bool animate = true)
        {
            host.Shell.PushEscape(closeLibrary);
            host.Shell.SetCurrent("topbar-scenes");
            host.Root?.AddToClassList("studio--library");
            title.text = "All scenes";
            if (open) return;
            open = true;
            CloseMenu();
            Sheet.AddToClassList("scenes-sheet--open");
            row.AddToClassList("scenes-grid");
            scroll.verticalScrollerVisibility = ScrollerVisibility.Auto;
            Shade.AddToClassList("scenes-shade--shown"); Shade.pickingMode = PickingMode.Position;
            Move(animate);
            UpdateShown();
            Toggled?.Invoke(true);
            search.schedule.Execute(() => { if (open && search.panel != null) search.Focus(); });
        }

        // Back down into the strip; the search is cleared and the grid scrolls back to its first row.
        public void Close(bool animate = true)
        {
            CancelRename(); CloseMenu();
            host.Shell.PopEscape(closeLibrary);
            host.Shell.SetCurrent(null);
            host.Root?.RemoveFromClassList("studio--library");
            title.text = "Recent scenes";
            if (!open) return;
            open = false;
            Sheet.RemoveFromClassList("scenes-sheet--open");
            row.RemoveFromClassList("scenes-grid");
            scroll.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            scroll.scrollOffset = Vector2.zero;
            Shade.RemoveFromClassList("scenes-shade--shown"); Shade.pickingMode = PickingMode.Ignore;
            if (!string.IsNullOrEmpty(search.value)) search.SetValueWithoutNotify("");
            Move(animate);
            UpdateShown();
            Toggled?.Invoke(false);
        }

        // The home screen is going: a menu or a rename ends there, and Esc stops closing the library. The sheet stays
        // as it is until the home screen shows again and says whether it is open.
        public void Leave()
        {
            CancelRename(); CloseMenu();
            host.Shell.PopEscape(closeLibrary);
            host.Root?.RemoveFromClassList("studio--library");
            if (!host.Shell.WindowOpen) host.Shell.SetCurrent(null);
        }

        // Where the strip's top stands in a home screen `height` pixels tall (the headline block stays above it): the
        // strip stands on the sheet's bottom margin.
        public float Place(float height)
        {
            if (!open) Measure();
            Shift();
            float bottom = Sheet.resolvedStyle.bottom;
            if (float.IsNaN(bottom)) bottom = 30;
            return Mathf.Round(height - bottom - closedHeight);
        }

        void Measure()
        {
            var first = items.FirstOrDefault(i => i.style.display != DisplayStyle.None);
            float headHeight = head.layout.height + head.resolvedStyle.marginBottom;
            float itemHeight = first != null ? first.StripHeight : allTile.layout.height;
            if (float.IsNaN(headHeight) || headHeight <= 0 || float.IsNaN(itemHeight)) return;
            float measured = Mathf.Ceil(headHeight + row.resolvedStyle.paddingTop + itemHeight);
            if (measured > 0) closedHeight = measured;
        }

        // The head or the first row changed size while closed: the strip moves to its new height.
        void Remeasure()
        {
            if (open) return;
            float before = closedHeight;
            Measure();
            if (closedHeight == before) return;
            Shift();
            Resized?.Invoke();
        }

        // Closed, the strip is moved down inside the sheet until only its head and first row show; open, it fills it.
        void Shift()
        {
            UpdateRowMargin();
            float room = Sheet.layout.height;
            if (float.IsNaN(room) || room <= 0) return;
            float offset = open ? 0 : Mathf.Max(0, Mathf.Round(room - closedHeight));
            if (offset == shift) return;
            shift = offset;
            Strip.style.translate = new Translate(0, offset);
        }

        // Keep Piko's bottom-right column free on the closed strip while Piko is visible.
        void UpdateRowMargin()
        {
            var piko = host.Root?.Q(className: "piko");
            bool pikoShown = piko != null && piko.resolvedStyle.display != DisplayStyle.None;
            var wanted = !open && pikoShown ? new StyleLength(PikoReserve) : new StyleLength(StyleKeyword.Null);
            if (row.style.marginRight != wanted) row.style.marginRight = wanted;
        }

        void OnSheetKeyDown(KeyDownEvent evt)
        {
            if (!open) return;
            bool ctrlF = (evt.ctrlKey || evt.commandKey) && evt.keyCode == KeyCode.F;
            bool slash = evt.character == '/' || evt.keyCode == KeyCode.Slash;
            if (!ctrlF && !slash) return;
            if (slash && !ShortcutGuard.Allows(Sheet.panel?.focusController?.focusedElement)) return;
            if (search.panel == null) return;
            search.Focus();
            evt.StopPropagation();
        }

        // The strip moves over 0.6 s (ease-in-out-cubic, from the style sheet); with reduce motion, or when the home
        // screen is not showing, it is placed at once.
        void Move(bool animate)
        {
            settle?.Pause();
            bool moving = animate && host.Settings?.reduceMotion != true;
            Sheet.EnableInClassList("scenes-sheet--moving", moving);
            Shade.EnableInClassList("scenes-shade--still", !moving);
            Shift();
            if (moving) settle = Sheet.schedule.Execute(() => Sheet.RemoveFromClassList("scenes-sheet--moving")).StartingIn((long)(MoveSeconds * 1000) + 50);
        }

        // The strip shows only whole scenes before the All scenes tile (as many as fit before Piko's column); the
        // library shows every scene whose name holds the search text.
        void UpdateShown()
        {
            UpdateRowMargin();
            if (open)
            {
                Display(allTile, false);
                var text = (search.value ?? "").Trim();
                int shown = 0;
                foreach (var item in items)
                {
                    bool match = text.Length == 0 || (item.Entry.Title ?? "").IndexOf(text, StringComparison.CurrentCultureIgnoreCase) >= 0;
                    Display(item, match);
                    if (match) shown++;
                }
                empty.text = items.Count == 0 ? "No scenes yet." : "No scene is called “" + text + "”.";
                Display(empty, shown == 0);
                return;
            }
            Display(empty, false);
            Display(allTile, true);
            float width = row.layout.width;
            int slots = float.IsNaN(width) || width <= 0 ? StripLength + 1
                : Mathf.Max(1, Mathf.FloorToInt((width + ItemGap) / (FilmstripItem.ItemWidth + ItemGap)));
            int fit = Mathf.Clamp(slots - 1, 1, StripLength);
            // The hint to hover for the source photo, only while a scene on the strip has one.
            bool photo = false;
            for (int i = 0; i < items.Count; i++)
            {
                Display(items[i], i < fit);
                if (i < fit && items[i].HasLayers) photo = true;
            }
            hint.EnableInClassList("home-strip-hint--none", !photo);
        }

        void Run(FilmstripItem item, SceneAction action)
        {
            if (item == null || !active()) return;
            CloseMenu();
            switch (action)
            {
                case SceneAction.Open: Enter(item, EnterMode.Choose); break;
                case SceneAction.WatchBuild: Enter(item, EnterMode.WatchBuild); break;
                case SceneAction.EditPoints: Enter(item, EnterMode.EditPoints); break;
                case SceneAction.Rebuild: host.StartRebuild(item.Entry); break;
                case SceneAction.Revise: host.ShowRevise(item.Entry, item.Q(className: "item-actions") ?? item.Frame); break;
                case SceneAction.Rename: Rename(item); break;
                case SceneAction.Delete: Delete(item); break;
            }
        }

        // The pin rises from the scene's picture.
        void Enter(FilmstripItem item, EnterMode mode) => HomeScreen.Forget(host.EnterScene(item.Entry, mode, item.Frame));

        // The ⋯ menu under its button (above it near the bottom of the window). An action that is off says why, as
        // its tooltip and in a small line under it. A second ⋯ on the same scene closes it.
        void ShowMenu(FilmstripItem item, IReadOnlyList<ActionState> states, Button from)
        {
            if (!active() || !open) return;
            bool again = menuItem == item;
            CloseMenu();
            if (again) return;
            var overlay = host.Shell.Overlay;
            menuCatcher = new VisualElement { name = "item-menu-catcher" };
            menuCatcher.AddToClassList("item-menu-catcher");
            menuCatcher.RegisterCallback<PointerDownEvent>(e => { CloseMenu(); e.StopPropagation(); });
            overlay.Add(menuCatcher);
            menu = new VisualElement { name = "item-menu" };
            menu.AddToClassList("item-menu");
            Button first = null;
            foreach (var state in states)
            {
                var action = state.Action;
                var entry = new Button(() => Run(item, action)) { text = MenuText(action) };
                entry.AddToClassList("item-menu-entry");
                menu.Add(entry);
                if (state.Enabled) { first = first ?? entry; continue; }
                entry.SetEnabled(false);
                entry.tooltip = state.Reason;
                if (!string.IsNullOrEmpty(state.Reason)) menu.Add(Text(state.Reason, "item-menu-reason"));
            }
            overlay.Add(menu);
            menuItem = item; menuButton = from;
            item.AddToClassList("scene-item--menu");
            PlaceMenu();
            menu.RegisterCallback<GeometryChangedEvent>(_ => PlaceMenu());
            host.Shell.PushEscape(closeMenu);
            if (first != null) first.schedule.Execute(() => { if (first.panel != null) first.Focus(); });
        }

        void PlaceMenu()
        {
            if (menu == null || menuButton?.panel == null) return;
            var overlay = host.Shell.Overlay;
            var below = overlay.WorldToLocal(new Vector2(menuButton.worldBound.xMax, menuButton.worldBound.yMax));
            float width = menu.layout.width, height = menu.layout.height, room = overlay.layout.height;
            if (float.IsNaN(width) || width <= 0) width = MenuWidth;
            float left = Mathf.Max(8, Mathf.Round(below.x - width)), top = Mathf.Round(below.y + MenuGap);
            if (!float.IsNaN(height) && height > 0 && !float.IsNaN(room) && top + height > room - 8)
                top = Mathf.Max(8, Mathf.Round(overlay.WorldToLocal(new Vector2(0, menuButton.worldBound.yMin)).y - MenuGap - height));
            if (menu.resolvedStyle.left != left) menu.style.left = left;
            if (menu.resolvedStyle.top != top) menu.style.top = top;
        }

        void CloseMenu()
        {
            if (menu == null) return;
            menu.RemoveFromHierarchy(); menuCatcher?.RemoveFromHierarchy();
            menu = menuCatcher = null;
            menuItem?.RemoveFromClassList("scene-item--menu");
            menuItem = null; menuButton = null;
            host.Shell.PopEscape(closeMenu);
            AfterBusy();
        }

        static string MenuText(SceneAction action)
        {
            switch (action)
            {
                case SceneAction.EditPoints: return "Edit points";
                case SceneAction.WatchBuild: return "Watch build";
                default: return action.ToString();
            }
        }

        // Rename in place: Enter (or leaving the field) saves the name into project.json; Esc puts the old one back.
        void Rename(FilmstripItem item)
        {
            CancelRename();
            renaming = item;
            host.Shell.PushEscape(cancelRename);
            item.EditTitle(text => FinishRename(item, text));
        }

        void FinishRename(FilmstripItem item, string text)
        {
            if (renaming != item) return;
            renaming = null;
            host.Shell.PopEscape(cancelRename);
            var title = (text ?? "").Trim();
            if (title.Length == 0 || title == item.Entry.Title) { item.EndEditTitle(); AfterBusy(); return; }
            try { ProjectStore.Rename(item.Entry.Folder, title); }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is InvalidDataException
                || error is ArgumentException || error is InvalidOperationException)
            {
                item.EndEditTitle(); AfterBusy();
                host.Notice("Could not rename the scene", error.Message);
                return;
            }
            item.EndEditTitle();
            host.RefreshScenes();
        }

        void CancelRename()
        {
            if (renaming == null) return;
            host.Shell.PopEscape(cancelRename);
            cancelRename();
        }

        // Only the user's scenes, and never the open one (the home screen has none open): the folder moves to
        // Projects\.trash and the toast's Undo brings it back, opened when it was. When it was the scene behind the home
        // screen, the home screen takes the next one (Deleted).
        void Delete(FilmstripItem item)
        {
            var entry = item.Entry;
            if (!entry.IsUserScene) return;
            var projects = StudioPaths.Projects;
            var opened = host.Recent.Opened(entry.Key);
            string trashed;
            try { trashed = SceneTrash.Move(projects, entry.Folder, null, DateTime.UtcNow); }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is InvalidOperationException
                || error is ArgumentException)
            {
                host.Notice("Could not delete the scene", error.Message);
                return;
            }
            host.Recent.Forget(entry.Key); SaveRecent();
            host.RefreshScenes();
            Deleted?.Invoke(entry);
            host.Shell.ShowToast("Deleted " + entry.Title + ". It stays in the trash for 30 days.", "Undo", () => Restore(trashed, projects, opened), UndoSeconds);
        }

        void Restore(string trashed, string projects, DateTime? opened)
        {
            try
            {
                var folder = SceneTrash.Restore(trashed, projects);
                if (opened != null) { host.Recent.Touch(SceneKeys.Folder(folder), opened.Value); SaveRecent(); }
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is InvalidOperationException
                || error is ArgumentException)
            {
                host.Notice("Could not bring the scene back", error.Message);
            }
            host.RefreshScenes();
        }

        void SaveRecent()
        {
            try { host.Recent.Save(StudioPaths.RecentFile); }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            { Debug.LogWarning("Could not save the recent scenes: " + error.Message); }
        }

        void AfterBusy()
        {
            if (!Busy) BusyEnded?.Invoke();
        }

        static void Display(VisualElement element, bool shown)
        {
            var display = shown ? DisplayStyle.Flex : DisplayStyle.None;
            if (element.style.display != display) element.style.display = display;
        }

        static VisualElement Box(string className)
        {
            var box = new VisualElement { pickingMode = PickingMode.Ignore };
            box.AddToClassList(className); return box;
        }

        static Label Text(string text, string className)
        {
            var label = new Label(text) { pickingMode = PickingMode.Ignore };
            label.AddToClassList(className); return label;
        }
    }
}
