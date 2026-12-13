using UnityEngine.UIElements;

namespace WorkplaceStudio.Desktop
{
    // Single-key shortcuts (H, F11) wait while the person is typing: focus is in a text field or inside one
    // (Piko's chat, a search box, a form field).
    public static class ShortcutGuard
    {
        public static bool Allows(Focusable focused)
        {
            for (var element = focused as VisualElement; element != null; element = element.parent)
                if (element is TextField || element.ClassListContains("unity-base-text-field")) return false;
            return true;
        }
    }
}
