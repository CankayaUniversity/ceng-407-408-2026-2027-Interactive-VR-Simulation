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
    }
}
