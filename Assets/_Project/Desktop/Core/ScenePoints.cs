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

    public enum PointMoveKind { AreaView, Stay, CloseUp }

    public static class PointMove
    {
        // How the camera reaches a point chosen with previous/next or from the list:
        // 1. another area whose saved view frames the point → glide to that view;
        // 2. the point already on screen → stay, only the card moves;
        // 3. otherwise → glide to a close-up of the point (the caller builds it).
        public static PointMoveKind Choose(float[] point, Area area, string activeArea, Pose current, float aspect)
        {
            if (area?.camera != null && area.id != activeArea && CloseUpPose.InFrame(area.camera, point, aspect, .05f))
                return PointMoveKind.AreaView;
            if (current != null && CloseUpPose.InFrame(current, point, aspect)) return PointMoveKind.Stay;
            return PointMoveKind.CloseUp;
        }
    }

    public static class ClusterApproach
    {
        public const float MinDistance = .35f;
        const int Steps = 24;

        // Where clicking a cluster takes the camera: along the line from the cluster's centre to the eye,
        // the farthest of 25 geometric steps (from the current distance down to minDistance) at which every
        // member is in frame and each pair sits at least radius × 1.3 pixels apart. The camera turns to the
        // centre and keeps its field of view. Separated is false when even minDistance does not part them;
        // an eye already nearer than minDistance stays where it is and only turns.
        public static (Pose Pose, bool Separated) For(Pose current, IReadOnlyList<float[]> members, ScreenSize screen,
            float radius = PointClusters.Radius, float minDistance = MinDistance)
        {
            if (current?.position == null || members == null || members.Count == 0) return (current, true);
            var center = new float[3];
            foreach (var m in members) for (int i = 0; i < 3; i++) center[i] += m[i] / members.Count;
            float aspect = screen.Height > 0 ? screen.Width / screen.Height : 1;

            var toEye = new double[3];
            for (int i = 0; i < 3; i++) toEye[i] = current.position[i] - center[i];
            double d0 = Length(toEye);
            if (d0 < 1e-6)
            {
                // The eye sits on the centre: step back along the way the camera faces.
                for (int i = 0; i < 3; i++) toEye[i] = current.position[i] - (current.target?[i] ?? current.position[i]);
                if (Length(toEye) < 1e-6) toEye = new double[] { 0, 0, 1 };
            }
            double length = Length(toEye);
            for (int i = 0; i < 3; i++) toEye[i] /= length;

            Pose At(double distance) => new Pose
            {
                position = new[] { (float)(center[0] + toEye[0] * distance), (float)(center[1] + toEye[1] * distance), (float)(center[2] + toEye[2] * distance) },
                target = (float[])center.Clone(),
                fovDegrees = current.fovDegrees
            };
            bool Parted(Pose pose)
            {
                var spots = new (float x, float y)[members.Count];
                for (int i = 0; i < members.Count; i++)
                {
                    if (!CloseUpPose.InFrame(pose, members[i], aspect)) return false;
                    spots[i] = CloseUpPose.Project(pose, members[i], aspect);
                }
                double apart = radius * 1.3;
                for (int i = 0; i < spots.Length; i++)
                    for (int j = i + 1; j < spots.Length; j++)
                    {
                        double dx = (spots[i].x - spots[j].x) * screen.Width, dy = (spots[i].y - spots[j].y) * screen.Height;
                        if (dx * dx + dy * dy < apart * apart) return false;
                    }
                return true;
            }

            if (d0 <= minDistance)
            {
                var turned = new Pose { position = (float[])current.position.Clone(), target = (float[])center.Clone(), fovDegrees = current.fovDegrees };
                return (turned, Parted(turned));
            }
            for (int k = 0; k <= Steps; k++)
            {
                var pose = At(d0 * Math.Pow(minDistance / d0, k / (double)Steps));
                if (Parted(pose)) return (pose, true);
            }
            return (At(minDistance), false);
        }

        static double Length(double[] v) => Math.Sqrt(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]);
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
