using System;
using System.Collections.Generic;

namespace WorkplaceStudio.Core
{
    // Points that sit closer than PointClusters.Radius pixels on screen draw as one marker with a count.
    public sealed class MarkerCluster
    {
        // Indexes into the points given to PointClusters.Group, ascending.
        public IReadOnlyList<int> Members { get; }
        public ScreenPoint Center { get; }

        public MarkerCluster(IReadOnlyList<int> members, ScreenPoint center)
        {
            Members = members;
            Center = center;
        }
    }

    public static class PointClusters
    {
        public const float Radius = 28;

        // Any two points nearer than the radius share a cluster, so a chain of near points is one cluster.
        // Clusters come ordered by their smallest member and list their members ascending: the same
        // input always gives the same clusters, frame after frame.
        public static IReadOnlyList<MarkerCluster> Group(IReadOnlyList<ScreenPoint> points, float radius = Radius)
        {
            int count = points?.Count ?? 0;
            var parent = new int[count];
            for (int i = 0; i < count; i++) parent[i] = i;
            int Root(int i)
            {
                while (parent[i] != i) i = parent[i] = parent[parent[i]];
                return i;
            }
            float limit = radius * radius;
            for (int i = 0; i < count; i++)
                for (int j = i + 1; j < count; j++)
                {
                    float dx = points[i].X - points[j].X, dy = points[i].Y - points[j].Y;
                    if (dx * dx + dy * dy >= limit) continue;
                    int a = Root(i), b = Root(j);
                    // The smaller index stays the root, so a cluster's root is its smallest member.
                    if (a != b) parent[Math.Max(a, b)] = Math.Min(a, b);
                }

            var members = new SortedDictionary<int, List<int>>();
            for (int i = 0; i < count; i++)
            {
                int root = Root(i);
                if (!members.TryGetValue(root, out var list)) members[root] = list = new List<int>();
                list.Add(i);
            }
            var clusters = new List<MarkerCluster>(members.Count);
            foreach (var list in members.Values)
            {
                float x = 0, y = 0;
                foreach (int i in list) { x += points[i].X; y += points[i].Y; }
                clusters.Add(new MarkerCluster(list, new ScreenPoint(x / list.Count, y / list.Count)));
            }
            return clusters;
        }
    }

    public static class PointOrder
    {
        // The scene list's order: areas in tree order, each area's points in file order before its nested
        // areas, then every point the tree does not show (no area, or an area that does not exist) in file
        // order. Every point appears exactly once, so "POINT n OF m" and previous/next cover them all.
        public static IReadOnlyList<Hotspot> For(EditorDocument document)
        {
            var order = new List<Hotspot>();
            if (document?.hotspots == null) return order;
            var listed = new HashSet<Hotspot>();
            var seenAreas = new HashSet<string>();
            void Walk(string parent)
            {
                foreach (var area in AreaHierarchy.Children(document, parent))
                {
                    if (area?.id == null || !seenAreas.Add(area.id)) continue;
                    foreach (var spot in document.hotspots)
                        if (spot != null && spot.zoneId == area.id && listed.Add(spot)) order.Add(spot);
                    Walk(area.id);
                }
            }
            if (document.zones != null) Walk(null);
            foreach (var spot in document.hotspots)
                if (spot != null && listed.Add(spot)) order.Add(spot);
            return order;
        }
    }
}
