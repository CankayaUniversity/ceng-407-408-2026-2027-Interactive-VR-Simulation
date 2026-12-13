using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using WorkplaceStudio.Core;

// Scene screen rules (points setting, clusters, point order) that run without Unity.
static partial class Program
{
    static void SceneScreenCoreTests()
    {
        Test("points setting starts on, saves, reads back and ignores a wrong type", () =>
        {
            var file = Path.Combine(temporary, "points-settings.json");
            Check(StudioSettings.Load(file).showPoints);
            new StudioSettings { showPoints = false }.Save(file);
            Check(!StudioSettings.Load(file).showPoints);
            File.WriteAllText(file, "{\"showPoints\":\"no\"}");
            Check(StudioSettings.Load(file).showPoints);
        });
        Test("clusters join points closer than the radius and keep a stable order", () =>
        {
            ScreenPoint P(float x, float y) => new ScreenPoint(x, y);
            string Shape(IReadOnlyList<MarkerCluster> c) => string.Join(" | ", c.Select(k => string.Join(",", k.Members)));
            Check(PointClusters.Group(new ScreenPoint[0]).Count == 0);
            Check(Shape(PointClusters.Group(new[] { P(0, 0), P(100, 0) })) == "0 | 1");
            var near = PointClusters.Group(new[] { P(0, 0), P(20, 0) });
            Check(Shape(near) == "0,1" && near[0].Center.X == 10 && near[0].Center.Y == 0);
            Check(Shape(PointClusters.Group(new[] { P(0, 0), P(28, 0) })) == "0 | 1");          // exactly the radius: apart
            Check(Shape(PointClusters.Group(new[] { P(0, 0), P(27.99f, 0) })) == "0,1");
            Check(Shape(PointClusters.Group(new[] { P(0, 0), P(20, 0), P(40, 0) })) == "0,1,2"); // a chain is one cluster
            var points = new[] { P(500, 0), P(0, 0), P(10, 0), P(505, 3) };
            Check(Shape(PointClusters.Group(points)) == "0,3 | 1,2");
            Check(Shape(PointClusters.Group(points)) == Shape(PointClusters.Group(points)));
        });
        Test("point order follows the area tree, then points without an area", () =>
        {
            var doc = new EditorDocument();
            doc.zones.Add(new Area { id = "b", title = "B", order = 1 });
            doc.zones.Add(new Area { id = "a1", title = "A1", parentZoneId = "a" });
            doc.zones.Add(new Area { id = "a", title = "A", order = 0 });
            foreach (var (id, zone) in new[] { ("p1", "b"), ("p2", "a1"), ("p3", "a"), ("p4", (string)null), ("p5", "missing"), ("p6", "a") })
                doc.hotspots.Add(new Hotspot { id = id, title = id, zoneId = zone });
            Check(string.Join(",", PointOrder.For(doc).Select(s => s.id)) == "p3,p6,p2,p1,p4,p5");
            Check(PointOrder.For(new EditorDocument()).Count == 0);
        });
        Test("a point is in frame only in front of the camera and inside the margin", () =>
        {
            var pose = new Pose { position = new[] { 0f, 1.6f, 0f }, target = new[] { 0f, 1.6f, 5f }, fovDegrees = 60 };
            float aspect = 16f / 9;
            Check(CloseUpPose.InFrame(pose, new[] { 0f, 1.6f, 3f }, aspect));
            Check(!CloseUpPose.InFrame(pose, new[] { 0f, 1.6f, -3f }, aspect));   // behind: Project alone puts it mid-screen
            Check(!CloseUpPose.InFrame(pose, new[] { 0f, 1.6f, 0f }, aspect));    // at the eye
            var nearTop = new[] { 0f, 1.6f + 1.732f * .97f, 3f };                 // 1.5 % of the height below the top edge
            Check(CloseUpPose.InFrame(pose, nearTop, aspect) && !CloseUpPose.InFrame(pose, nearTop, aspect, .05f));
        });
        Test("the next point moves the camera only when it must", () =>
        {
            float aspect = 16f / 9;
            var here = new Pose { position = new[] { 0f, 1.6f, 0f }, target = new[] { 0f, 1.6f, 5f }, fovDegrees = 60 };
            var ward = new Area { id = "ward", camera = new Pose { position = new[] { 10f, 1.6f, 0f }, target = new[] { 10f, 1.6f, 5f }, fovDegrees = 60 } };
            var onScreen = new[] { .5f, 1.5f, 3f };
            Check(PointMove.Choose(new[] { 10f, 1.4f, 3f }, ward, "desk", here, aspect) == PointMoveKind.AreaView);
            Check(PointMove.Choose(onScreen, null, "desk", here, aspect) == PointMoveKind.Stay);
            Check(PointMove.Choose(onScreen, ward, "ward", here, aspect) == PointMoveKind.Stay);                 // its own area: no view change
            Check(PointMove.Choose(new[] { 0f, 1.6f, -3f }, ward, "ward", here, aspect) == PointMoveKind.CloseUp);
            Check(PointMove.Choose(new[] { 10f, 1.6f, -4f }, ward, "desk", here, aspect) == PointMoveKind.CloseUp); // the ward view does not frame it
            Check(PointMove.Choose(new[] { 0f, 1.6f, -3f }, null, null, here, aspect) == PointMoveKind.CloseUp);
        });
        Test("the cluster approach stops where the points part, and never nearer than 0.35 m", () =>
        {
            var screen = new ScreenSize(1440, 900);
            var far = new Pose { position = new[] { 0f, 1.6f, 0f }, target = new[] { 0f, 1.6f, 5f }, fovDegrees = 60 };
            var center = new[] { 0f, 1.6f, 5f };
            var pair = new[] { new[] { -.05f, 1.6f, 5f }, new[] { .05f, 1.6f, 5f } };
            var (pose, separated) = ClusterApproach.For(far, pair, screen);
            Check(separated && Distance(pose.target, center) < 1e-4 && pose.fovDegrees == 60);
            Check(Distance(pose.position, center) < 5 && Distance(pose.position, center) >= .35 - 1e-4);
            var a = CloseUpPose.Project(pose, pair[0], 1.6f); var b = CloseUpPose.Project(pose, pair[1], 1.6f);
            Check(Math.Abs(a.x - b.x) * 1440 >= 28 * 1.3 - .5);
            var (tight, apart) = ClusterApproach.For(far, new[] { new[] { 0f, 1.6f, 5f }, new[] { .0005f, 1.6f, 5f } }, screen);
            Check(!apart && Math.Abs(Distance(tight.position, new[] { .00025f, 1.6f, 5f }) - .35) < 1e-3);
            var close = new Pose { position = new[] { 0f, 1.6f, 4.8f }, target = center, fovDegrees = 60 };
            Check(Distance(ClusterApproach.For(close, pair, screen).Pose.position, close.position) < 1e-4); // already nearer: no step back
        });
        Test("a docked card sits top right and ends above what it must not cover", () =>
        {
            var screen = new ScreenRect(0, 0, 1440, 900);
            var free = CardPlacement.Dock(new ScreenSize(340, 200), screen, null);
            Check(free.X == 1076 && free.Y == 24 && free.Width == 340 && free.Height == 200);
            var clipped = CardPlacement.Dock(new ScreenSize(340, 600), screen, new[] { new ScreenRect(1000, 500, 440, 400) });
            Check(clipped.X == 1076 && clipped.Y == 24 && clipped.Height == 452);
            Check(CardPlacement.Dock(new ScreenSize(340, 200), new ScreenRect(0, 0, 300, 400), null).X == 0);
        });
    }

    static double Distance(float[] a, float[] b) => Math.Sqrt(Enumerable.Range(0, 3).Sum(i => (a[i] - b[i]) * (double)(a[i] - b[i])));
}
