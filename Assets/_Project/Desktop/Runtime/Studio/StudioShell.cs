using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace WorkplaceStudio.Desktop
{
    // The frame every screen shares: the top bar, the layers the screens draw into (Home, then the top bar, then
    // Windows and Overlay: an iris window covers the bar too), the Esc order of open windows and the toast.
    public sealed class StudioShell
    {
        readonly List<Func<bool>> escapes = new List<Func<bool>>();
        readonly HashSet<object> openWindows = new HashSet<object>();
        readonly Button settingsButton;
        Action scenes, create, settings;
        VisualElement toast;

        public VisualElement Home { get; }
        public VisualElement Windows { get; }
        public VisualElement Overlay { get; }
        public VisualElement TopBar { get; }
        // An iris window is open (or still closing): the top bar under it takes no clicks and the home tour waits.
        public bool WindowOpen => openWindows.Count > 0;
        public event Action<bool> WindowToggled;

        public StudioShell(VisualElement root)
        {
            if (root == null) throw new ArgumentNullException(nameof(root));
            Home = Layer(root, "studio-home-layer");

            TopBar = new VisualElement(); TopBar.AddToClassList("studio-topbar");
            var brand = new VisualElement(); brand.AddToClassList("topbar-brand"); brand.pickingMode = PickingMode.Ignore;
            brand.Add(new ThresholdMark(22));
            var name = new Label("Dryrun"); name.AddToClassList("topbar-name"); StudioTheme.ApplyWordmark(name); brand.Add(name);
            TopBar.Add(brand);
            var spacer = new VisualElement(); spacer.AddToClassList("topbar-spacer"); spacer.pickingMode = PickingMode.Ignore; TopBar.Add(spacer);
            TopBar.Add(Link("Scenes", "topbar-scenes", () => { if (!WindowOpen) scenes?.Invoke(); }));
            TopBar.Add(Link("Create", "topbar-create", () => { if (!WindowOpen) create?.Invoke(); }));
            settingsButton = new Button(() => { if (!WindowOpen) settings?.Invoke(); }) { name = "topbar-settings", tooltip = "Settings" };
            settingsButton.AddToClassList("topbar-settings");
            var gear = new StudioIcon(StudioIconKind.Settings, 20); gear.AddToClassList("gear-icon");
            settingsButton.Add(gear);
            settingsButton.style.display = DisplayStyle.None;
            TopBar.Add(settingsButton);
            root.Add(TopBar);
            Windows = Layer(root, "studio-windows-layer");
            Overlay = Layer(root, "studio-overlay-layer");
        }

        // What the top bar opens. Without a settings action the gear stays hidden.
        public void SetLinks(Action scenes, Action create, Action settings)
        {
            this.scenes = scenes; this.create = create; this.settings = settings;
            settingsButton.style.display = settings != null ? DisplayStyle.Flex : DisplayStyle.None;
        }

        // Open windows close with Esc, the most recent first. A handler returns true when it closed something.
        public void PushEscape(Func<bool> close)
        {
            if (close == null) return;
            escapes.Remove(close); escapes.Add(close);
        }

        public void PopEscape(Func<bool> close) => escapes.Remove(close);

        // An iris window says when it opens and when it has finished closing.
        public void SetWindowOpen(object window, bool open)
        {
            bool was = WindowOpen;
            if (open) openWindows.Add(window); else openWindows.Remove(window);
            if (WindowOpen != was) WindowToggled?.Invoke(WindowOpen);
        }

        public bool HandleEscape()
        {
            var open = escapes.ToArray();
            for (int i = open.Length - 1; i >= 0; i--)
                if (open[i]()) { escapes.Remove(open[i]); return true; }
            return false;
        }

        // One toast at a time, bottom centre; an action such as "Undo" closes it.
        // With `top` it shows at the top centre instead (the scene's short results, spec "Bildirimler").
        public void ShowToast(string text, string actionLabel, Action action, float seconds, bool top = false)
        {
            HideToast(toast, immediately: true);
            var row = new VisualElement(); row.AddToClassList("studio-toast-row"); row.pickingMode = PickingMode.Ignore;
            row.EnableInClassList("studio-toast-row--top", top);
            var card = new VisualElement(); card.AddToClassList("studio-toast"); row.Add(card);
            var label = new Label(text); label.AddToClassList("studio-toast-text"); card.Add(label);
            if (!string.IsNullOrEmpty(actionLabel) && action != null)
            {
                var button = new Button(() => { HideToast(row, immediately: false); action(); }) { text = actionLabel };
                button.AddToClassList("studio-toast-action"); card.Add(button);
            }
            Overlay.Add(row); toast = row;
            // The class is added after the first style pass so the fade-in transition runs.
            row.schedule.Execute(() => row.AddToClassList("studio-toast-row--shown")).ExecuteLater(20);
            row.schedule.Execute(() => HideToast(row, immediately: false)).ExecuteLater((long)(Math.Max(1f, seconds) * 1000));
        }

        void HideToast(VisualElement row, bool immediately)
        {
            if (row == null || row.parent == null) return;
            if (toast == row) toast = null;
            if (immediately) { row.RemoveFromHierarchy(); return; }
            row.RemoveFromClassList("studio-toast-row--shown");
            row.schedule.Execute(() => row.RemoveFromHierarchy()).ExecuteLater(260);
        }

        static VisualElement Layer(VisualElement root, string className)
        {
            var layer = new VisualElement(); layer.AddToClassList("studio-layer"); layer.AddToClassList(className);
            layer.pickingMode = PickingMode.Ignore; root.Add(layer); return layer;
        }

        // The text is a child label: a Button that has children is sized by them, not by its own text.
        static Button Link(string text, string name, Action click)
        {
            var link = new Button(click) { name = name }; link.AddToClassList("topbar-link");
            var label = new Label(text); label.AddToClassList("topbar-link-text"); label.pickingMode = PickingMode.Ignore; link.Add(label);
            var underline = new VisualElement(); underline.AddToClassList("topbar-underline"); underline.pickingMode = PickingMode.Ignore;
            link.Add(underline); return link;
        }
    }
}
