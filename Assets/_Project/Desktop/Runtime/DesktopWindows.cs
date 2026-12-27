using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace WorkplaceStudio.Desktop
{
    // The windows over a scene (the lists, the cards of a training, a practice and an exam): each can be dragged, stays
    // where it was put although its card is built again for every step, and never grows past the screen.
    public sealed partial class DesktopBootstrap
    {
        sealed class SceneWindow
        {
            public VisualElement Element;
            public string Key;
            public bool Stretched;
            public float Limit = -1;
            public Vector2? Applied;
        }

        readonly List<SceneWindow> sceneWindows = new List<SceneWindow>();
        readonly Dictionary<string, Rect> windowPlaces = new Dictionary<string, Rect>();

        // `stretched`: a list that fills the height of the scene; it keeps its height when it is moved.
        void Movable(VisualElement element, string key, bool stretched = false)
        {
            var window = new SceneWindow { Element = element, Key = key, Stretched = stretched };
            WindowDrag.Attach(element, at =>
            {
                float height = windowPlaces.TryGetValue(key, out var before) ? before.height : element.layout.height;
                windowPlaces[key] = new Rect(at, new Vector2(element.layout.width, height));
                PlaceWindow(window);
            }, () =>
            {
                if (windowPlaces.Remove(key)) PlaceWindow(window);
            });
            sceneWindows.Add(window);
            element.RegisterCallback<GeometryChangedEvent>(_ => PlaceWindow(window));
            PlaceWindow(window);
        }

        void UpdateSceneWindows()
        {
            for (int i = sceneWindows.Count - 1; i >= 0; i--)
                if (sceneWindows[i].Element.panel == null) sceneWindows.RemoveAt(i);
                else PlaceWindow(sceneWindows[i]);
        }

        void PlaceWindow(SceneWindow window)
        {
            if (stage == null) return;
            var area = stage.contentRect.size;
            if (!(area.x > 0) || !(area.y > 0)) return;
            var element = window.Element; var style = element.style;
            if (windowPlaces.TryGetValue(window.Key, out var place))
            {
                float tallest = Mathf.Max(80, area.y - 16);
                if (window.Limit != tallest) { window.Limit = tallest; style.maxHeight = tallest; }
                float height = window.Stretched ? Mathf.Min(place.height, tallest) : element.layout.height;
                var size = new Vector2(element.layout.width, height);
                if (float.IsNaN(size.x) || size.x <= 0) size = place.size;
                if (float.IsNaN(size.y)) size.y = 0;
                var at = WindowDrag.Inside(place.position, size, area);
                if (window.Applied == at) return;
                window.Applied = at;
                style.left = at.x; style.top = at.y; style.right = StyleKeyword.Auto; style.bottom = StyleKeyword.Auto;
                if (window.Stretched) style.height = height;
                else style.translate = new Translate(0, 0);
                return;
            }
            if (window.Applied != null)
            {
                // Its remembered place is gone (a double click, another scene): back to where the style sheet puts it.
                window.Applied = null; window.Limit = -1;
                style.left = style.top = style.right = style.bottom = StyleKeyword.Null;
                style.height = style.maxHeight = StyleKeyword.Null;
                style.translate = StyleKeyword.Null;
                return;
            }
            if (window.Stretched) return;
            // Where it opens by itself: down to the edge of the scene, or to Piko's window when that is under it.
            float top = element.ClassListContains("cockpit-result") || element.ClassListContains("practice-done") || element.ClassListContains("practice-question")
                ? 16 : element.layout.y;
            if (float.IsNaN(top)) return;
            float limit = area.y - top - 16;
            if (pikoWindow == null || pikoWindow.panel == null) pikoWindow = stage.Q("piko-scene-window");
            if (pikoWindow != null && pikoWindow.resolvedStyle.display != DisplayStyle.None && top > 0
                && (element.ClassListContains("cockpit-card") && !element.ClassListContains("cockpit-result") || element.ClassListContains("practice-tasks")))
            {
                var piko = pikoWindow.layout;
                if (piko.height > 0 && piko.xMin < element.layout.xMax && piko.xMax > element.layout.xMin && piko.yMin > top + 220)
                    limit = Mathf.Min(limit, piko.yMin - 10 - top);
            }
            limit = Mathf.Round(Mathf.Max(120, limit));
            if (window.Limit == limit) return;
            window.Limit = limit; style.maxHeight = limit;
        }
    }
}
