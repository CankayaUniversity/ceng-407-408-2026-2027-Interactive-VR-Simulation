using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace WorkplaceStudio.Desktop
{
    // Lets a window be moved by dragging it: a small grip shows at its top, and any part of it that is not a control
    // takes the drag. A double click on that part puts the window back where it opens by itself.
    public static class WindowDrag
    {
        const float Threshold = 4;

        // `moveTo` gets the window's wanted top left corner in its parent's coordinates.
        public static void Attach(VisualElement window, Action<Vector2> moveTo, Action reset)
        {
            var grip = new VisualElement { name = "window-grip", pickingMode = PickingMode.Ignore };
            grip.AddToClassList("window-grip");
            window.Add(grip);
            int pointer = -1; bool dragging = false;
            Vector2 pressed = default, offset = default;
            window.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.button != 0 || window.parent == null || IsControl(evt.target as VisualElement, window)) return;
                if (evt.clickCount == 2) { reset?.Invoke(); return; }
                pressed = window.parent.WorldToLocal(evt.position);
                offset = window.parent.WorldToLocal(window.worldBound.position) - pressed;
                pointer = evt.pointerId; dragging = false;
                window.CapturePointer(pointer);
            });
            window.RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (evt.pointerId != pointer || window.parent == null) return;
                var at = window.parent.WorldToLocal(evt.position);
                if (!dragging && (at - pressed).magnitude < Threshold) return;
                dragging = true;
                moveTo(at + offset);
                evt.StopPropagation();
            });
            window.RegisterCallback<PointerUpEvent>(evt =>
            {
                if (evt.pointerId != pointer) return;
                pointer = -1;
                if (window.HasPointerCapture(evt.pointerId)) window.ReleasePointer(evt.pointerId);
            });
            window.RegisterCallback<PointerCaptureOutEvent>(_ => pointer = -1);
        }

        // The top left corner nearest to `wanted` that keeps a window of this size in its parent.
        public static Vector2 Inside(Vector2 wanted, Vector2 size, Vector2 area) => new Vector2(
            Mathf.Round(Mathf.Clamp(wanted.x, 8, Mathf.Max(8, area.x - size.x - 8))),
            Mathf.Round(Mathf.Clamp(wanted.y, 8, Mathf.Max(8, area.y - size.y - 8))));

        static bool IsControl(VisualElement target, VisualElement window)
        {
            for (var e = target; e != null && e != window; e = e.parent)
                if (e is Button || e is Scroller || e is TextField || e is Slider || e is Toggle || e.focusable && !(e is ScrollView)) return true;
            return false;
        }
    }

    // Keeps a window's content whole: what is between its heading and its buttons scrolls once the window is as tall
    // as the screen allows.
    public static class WindowBody
    {
        public static ScrollView Wrap(VisualElement window, int heading, int buttons)
        {
            var body = new ScrollView(ScrollViewMode.Vertical) { name = "window-body", horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            body.AddToClassList("window-body");
            int count = window.childCount - heading - buttons;
            for (int i = 0; i < count; i++) body.Add(window.ElementAt(heading));
            window.Insert(heading, body);
            return body;
        }
    }
}
