using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // Preview's points (spec "Noktalar"): a small amber dot for each point in view. Dots nearer than
    // PointClusters.Radius on the screen join into a cluster that shows how many it holds; a dot shows its title
    // while the pointer is over it. A cluster that cannot be parted by coming closer lists its points (ShowList).
    // The dots and clusters are kept by name and reused, so a frame makes no new elements and the hover stays.
    public sealed class SceneDots
    {
        const float DotSize = 28, ClusterSize = 26, LabelGap = 8, ListGap = 16, AimSlack = 8;
        readonly VisualElement layer, list;
        readonly Label label;
        readonly Dictionary<string, Button> dots = new Dictionary<string, Button>();
        readonly Dictionary<string, Button> clusters = new Dictionary<string, Button>();
        readonly Dictionary<Button, string[]> members = new Dictionary<Button, string[]>();
        readonly HashSet<Button> used = new HashSet<Button>();
        readonly List<ScreenPoint> screen = new List<ScreenPoint>();
        Button hovered, aimed;
        bool any;

        public SceneDots(VisualElement parent)
        {
            layer = new VisualElement { name = "scene-dots", pickingMode = PickingMode.Ignore };
            layer.AddToClassList("scene-dots");
            parent.Add(layer);
            label = new Label { pickingMode = PickingMode.Ignore };
            label.AddToClassList("scene-dot-label");
            label.style.display = DisplayStyle.None;
            layer.Add(label);
            list = new VisualElement { name = "scene-cluster-list" };
            list.AddToClassList("scene-cluster-list");
            list.style.display = DisplayStyle.None;
            parent.Add(list);
        }

        public event Action<string> PointClicked;
        public event Action<IReadOnlyList<string>> ClusterClicked;
        public bool ListOpen { get; private set; }
        public Rect ListBounds => ListOpen ? list.worldBound : Rect.zero;

        // The points to show this frame, in pixels of the parent (the stage) from its top left.
        public void Render(IReadOnlyList<(string Id, string Title, Vector2 Screen)> points)
        {
            screen.Clear();
            for (int i = 0; i < points.Count; i++) screen.Add(new ScreenPoint(points[i].Screen.x, points[i].Screen.y));
            used.Clear();
            foreach (var group in PointClusters.Group(screen))
            {
                if (group.Members.Count == 1)
                {
                    var point = points[group.Members[0]];
                    var dot = Dot(point.Id);
                    dot.userData = point.Title;
                    Place(dot, point.Screen, DotSize);
                }
                else
                {
                    var cluster = Cluster(points[group.Members[0]].Id);
                    var ids = members.TryGetValue(cluster, out var known) && Same(known, group.Members, points) ? known : null;
                    if (ids == null)
                    {
                        ids = new string[group.Members.Count];
                        for (int i = 0; i < ids.Length; i++) ids[i] = points[group.Members[i]].Id;
                        members[cluster] = ids;
                        cluster.Q<Label>(className: "scene-cluster-count").text = ids.Length.ToString();
                    }
                    Place(cluster, new Vector2(group.Center.X, group.Center.Y), ClusterSize);
                }
            }
            foreach (var dot in dots.Values) if (!used.Contains(dot)) Hide(dot);
            foreach (var cluster in clusters.Values) if (!used.Contains(cluster)) Hide(cluster);
            any = used.Count > 0;
            UpdateLabel();
        }

        // Hides every dot, cluster and the title; the cluster list stays as it is.
        public void Clear()
        {
            if (!any && hovered == null) return;
            foreach (var dot in dots.Values) Hide(dot);
            foreach (var cluster in clusters.Values) Hide(cluster);
            hovered = null;
            any = false;
            used.Clear();
            UpdateLabel();
        }

        // While the learner walks there is no pointer: the dot or cluster at the centre of the view is the hovered one.
        // Null when the mouse is free again.
        public void Aim(Vector2? at)
        {
            Button found = null;
            if (at.HasValue)
            {
                float best = float.MaxValue;
                foreach (var element in used)
                {
                    float size = members.ContainsKey(element) ? ClusterSize : DotSize;
                    float distance = (new Vector2(element.style.left.value.value + size / 2, element.style.top.value.value + size / 2) - at.Value).magnitude;
                    if (distance <= size / 2 + AimSlack && distance < best) { best = distance; found = element; }
                }
            }
            if (found == aimed && (found == null || hovered == found)) return;
            aimed?.RemoveFromClassList("crosshair-target");
            if (hovered == aimed) hovered = null;
            aimed = found;
            if (aimed != null) { aimed.AddToClassList("crosshair-target"); hovered = aimed; }
            UpdateLabel();
        }

        // Presses the dot or cluster Aim found; false when there is none.
        public bool PressAimed()
        {
            if (aimed == null || !used.Contains(aimed)) return false;
            if (members.TryGetValue(aimed, out var ids)) ClusterClicked?.Invoke(ids);
            else PointClicked?.Invoke(aimed.name.Substring("dot-".Length));
            return true;
        }

        // A small list beside a cluster whose points do not part; `at` in the parent's pixels.
        public void ShowList(IReadOnlyList<(string Id, string Title)> points, Vector2 at)
        {
            list.Clear();
            foreach (var point in points)
            {
                var id = point.Id;
                var row = new Button(() => PointClicked?.Invoke(id)) { text = point.Title };
                row.AddToClassList("scene-cluster-row");
                list.Add(row);
            }
            var area = list.parent?.contentRect ?? Rect.zero;
            list.style.left = Mathf.Max(8, Mathf.Min(at.x + ListGap, area.width - 220));
            list.style.top = Mathf.Max(8, Mathf.Min(at.y - 12, area.height - 40 * points.Count - 24));
            list.style.display = DisplayStyle.Flex;
            ListOpen = true;
        }

        public void HideList()
        {
            if (!ListOpen) return;
            list.style.display = DisplayStyle.None;
            list.Clear();
            ListOpen = false;
        }

        Button Dot(string id)
        {
            if (dots.TryGetValue(id, out var dot)) return dot;
            dot = new Button(() => PointClicked?.Invoke(id)) { name = "dot-" + id };
            dot.AddToClassList("scene-dot");
            var core = new VisualElement { pickingMode = PickingMode.Ignore };
            core.AddToClassList("scene-dot-core");
            dot.Add(core);
            dot.RegisterCallback<PointerEnterEvent>(_ => { hovered = dot; UpdateLabel(); });
            dot.RegisterCallback<PointerLeaveEvent>(_ => { if (hovered == dot) { hovered = null; UpdateLabel(); } });
            dot.style.display = DisplayStyle.None;
            layer.Insert(layer.IndexOf(label), dot);
            dots.Add(id, dot);
            return dot;
        }

        Button Cluster(string firstId)
        {
            if (clusters.TryGetValue(firstId, out var cluster)) return cluster;
            cluster = new Button { name = "cluster-" + firstId };
            cluster.clicked += () => { if (members.TryGetValue(cluster, out var ids)) ClusterClicked?.Invoke(ids); };
            cluster.AddToClassList("scene-cluster");
            var count = new Label { pickingMode = PickingMode.Ignore };
            count.AddToClassList("scene-cluster-count");
            cluster.Add(count);
            cluster.style.display = DisplayStyle.None;
            layer.Insert(layer.IndexOf(label), cluster);
            clusters.Add(firstId, cluster);
            return cluster;
        }

        void Place(Button element, Vector2 centre, float size)
        {
            used.Add(element);
            element.style.left = centre.x - size / 2;
            element.style.top = centre.y - size / 2;
            if (element.style.display != DisplayStyle.Flex) element.style.display = DisplayStyle.Flex;
        }

        void Hide(Button element)
        {
            if (element.style.display != DisplayStyle.None) element.style.display = DisplayStyle.None;
            if (hovered == element) hovered = null;
        }

        // The hovered dot's title, centred a few pixels above the dot.
        void UpdateLabel()
        {
            bool show = hovered != null && hovered.style.display == DisplayStyle.Flex && hovered.userData is string;
            if (show)
            {
                var title = (string)hovered.userData;
                if (label.text != title) label.text = title;
                label.style.left = hovered.style.left.value.value + DotSize / 2;
                label.style.top = hovered.style.top.value.value - LabelGap;
            }
            var wanted = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (label.style.display != wanted) label.style.display = wanted;
        }

        static bool Same(string[] known, IReadOnlyList<int> indexes, IReadOnlyList<(string Id, string Title, Vector2 Screen)> points)
        {
            if (known.Length != indexes.Count) return false;
            for (int i = 0; i < known.Length; i++) if (known[i] != points[indexes[i]].Id) return false;
            return true;
        }
    }
}
