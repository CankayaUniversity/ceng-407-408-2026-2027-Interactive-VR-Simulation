using UnityEngine.UIElements;

namespace WorkplaceStudio.Desktop
{
    // Shared keyboard shortcut rows used by Settings (About) and the top-bar Help popover.
    public static class StudioShortcuts
    {
        public static readonly (string Key, string Text)[] All =
        {
            ("Ctrl+N", "Create a scene"),
            ("Esc", "Close a window or release the mouse"),
            ("F11", "Toggle full screen"),
            ("H", "Show or hide points in a scene"),
            ("Right-click", "Capture the mouse"),
            ("WASD", "Walk"),
            ("Shift", "Walk faster"),
            ("E", "Inspect equipment")
        };

        public static VisualElement Build()
        {
            var column = new VisualElement();
            column.AddToClassList("settings-shortcuts");
            foreach (var (key, text) in All)
                Shortcut(column, key, text);
            return column;
        }

        static void Shortcut(VisualElement parent, string keycap, string description)
        {
            var row = new VisualElement();
            row.AddToClassList("settings-shortcut-row");
            var cap = new Label(keycap) { pickingMode = PickingMode.Ignore };
            cap.AddToClassList("iris-keycap");
            cap.AddToClassList("settings-shortcut-key");
            row.Add(cap);
            var label = new Label(description) { pickingMode = PickingMode.Ignore };
            label.AddToClassList("settings-shortcut-text");
            row.Add(label);
            parent.Add(row);
        }
    }
}
