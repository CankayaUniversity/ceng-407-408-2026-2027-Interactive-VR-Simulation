using UnityEngine;
using UnityEngine.UIElements;

namespace WorkplaceStudio.Desktop
{
    // The scene's list in Preview: List on the control bar slides it in over the left of the scene. It holds the
    // Scene Explorer's search and tree, which DesktopBootstrap moves in for Preview and back for the Editor.
    public sealed class SceneDrawer
    {
        public SceneDrawer(VisualElement parent)
        {
            Element = new VisualElement { name = "scene-drawer" };
            Element.AddToClassList("scene-drawer");
            Content = new VisualElement { name = "scene-drawer-content" };
            Content.AddToClassList("scene-drawer-content");
            Element.Add(Content);
            parent.Add(Element);
        }

        public VisualElement Element { get; }
        public VisualElement Content { get; }
        public bool IsOpen { get; private set; }
        // Where the open list covers the scene, in world coordinates; empty while it is closed.
        public Rect Bounds => IsOpen ? Element.worldBound : Rect.zero;

        public void Open()
        {
            IsOpen = true;
            Element.AddToClassList("scene-drawer--open");
        }

        public void Close()
        {
            IsOpen = false;
            Element.RemoveFromClassList("scene-drawer--open");
            // The search lets go of the keyboard, so H and F11 work again.
            if (Element.focusController?.focusedElement is VisualElement focused && Element.Contains(focused)) focused.Blur();
        }
    }
}
