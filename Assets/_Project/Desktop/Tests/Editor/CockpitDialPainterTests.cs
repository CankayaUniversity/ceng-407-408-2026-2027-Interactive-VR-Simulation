#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using WorkplaceStudio.Desktop;

namespace WorkplaceStudio.Tests
{
    // The painter's choice of face and its failure handling, on meshes built here (the pilot's eye at +z, up +y).
    public sealed class CockpitDialPainterTests
    {
        readonly List<GameObject> made = new List<GameObject>();
        static readonly Vector3 Eye = new Vector3(0, 0, 1), Up = Vector3.up;

        [TearDown] public void TearDown()
        {
            foreach (var thing in made) if (thing != null) UnityEngine.Object.DestroyImmediate(thing);
            made.Clear();
        }

        // Triangles are counter-clockwise seen from +z, so their normal looks at the pilot.
        sealed class Builder
        {
            public readonly List<Vector3> Vertices = new List<Vector3>();
            public readonly List<int> Triangles = new List<int>();
            public int Add(Vector3 v) { Vertices.Add(v); return Vertices.Count - 1; }
            public void Plate(Vector2 centre, float half, float z)
            {
                int a = Add(new Vector3(centre.x - half, centre.y - half, z)), b = Add(new Vector3(centre.x + half, centre.y - half, z));
                int c = Add(new Vector3(centre.x + half, centre.y + half, z)), d = Add(new Vector3(centre.x - half, centre.y + half, z));
                Triangles.AddRange(new[] { a, b, c, a, c, d });
            }
            // A fan from `from` to `to` degrees (counter-clockwise), with its own vertices.
            public void Fan(float radius, float z, float from, float to, int segments)
            {
                int middle = Add(new Vector3(0, 0, z));
                var rim = new List<int>();
                for (int i = 0; i <= segments; i++)
                {
                    float angle = Mathf.Deg2Rad * Mathf.Lerp(from, to, i / (float)segments);
                    rim.Add(Add(new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, z)));
                }
                for (int i = 0; i < segments; i++) Triangles.AddRange(new[] { middle, rim[i], rim[i + 1] });
            }
        }

        Transform Gauge(string name, Builder builder)
        {
            var go = new GameObject(name);
            made.Add(go);
            if (builder != null)
            {
                var mesh = new Mesh { vertices = builder.Vertices.ToArray(), triangles = builder.Triangles.ToArray() };
                mesh.RecalculateNormals();
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Model " + name };
            }
            return go.transform;
        }

        static (Vector3 centre, float radius) DiscOf(Transform gauge)
        {
            var disc = gauge.Find("Dial face (" + gauge.name + ")");
            Assert.That(disc, Is.Not.Null, "No disc on " + gauge.name + ".");
            var mesh = disc.GetComponent<MeshFilter>().sharedMesh;
            float radius = mesh.vertices.Skip(1).Max(v => v.magnitude);
            return (disc.position, radius);
        }

        [Test] public void ARoundFaceBeatsABiggerSquarePlate()
        {
            var b = new Builder();
            b.Plate(new Vector2(.06f, 0), .045f, .012f);
            b.Fan(.036f, .0035f, 0, 360, 48);
            var gauge = Gauge("Airspeed", b);
            var painter = new CockpitDialPainter(new Dictionary<string, Transform> { ["Airspeed"] = gauge }, Eye, Up);
            try
            {
                var (centre, radius) = DiscOf(gauge);
                Assert.That(Vector2.Distance(centre, Vector2.zero), Is.LessThan(.001f), "The disc is not on the round face.");
                Assert.That(radius, Is.EqualTo(.036f).Within(.001f));
                Assert.That(centre.z, Is.EqualTo(.0035f + .0006f).Within(.0003f), "The disc is not at the face's depth.");
            }
            finally { painter.Release(); }
        }

        [Test] public void AFaceSplitByASeamIsStillOneFace()
        {
            var b = new Builder();
            b.Fan(.036f, .0035f, -90, 90, 24);
            b.Fan(.036f, .0035f, 90, 270, 24);
            var gauge = Gauge("Airspeed", b);
            var painter = new CockpitDialPainter(new Dictionary<string, Transform> { ["Airspeed"] = gauge }, Eye, Up);
            try
            {
                var (centre, radius) = DiscOf(gauge);
                Assert.That(Vector2.Distance(centre, Vector2.zero), Is.LessThan(.001f), "Only half of the face was taken.");
                Assert.That(radius, Is.EqualTo(.036f).Within(.001f));
            }
            finally { painter.Release(); }
        }

        [Test] public void EveryRecognizedGaugeIsDrawnOrNamed()
        {
            var b = new Builder();
            b.Fan(.036f, .0035f, 0, 360, 48);
            var drawn = Gauge("Airspeed", b);
            var bare = Gauge("Altimeter", null);
            LogAssert.Expect(LogType.Warning, new Regex("no face found for Altimeter"));
            var painter = new CockpitDialPainter(new Dictionary<string, Transform> { ["Airspeed"] = drawn, ["Altimeter"] = bare }, Eye, Up);
            try
            {
                Assert.That(painter.Drawn, Is.EqualTo(1));
                Assert.That(painter.Total, Is.EqualTo(2));
                Assert.That(painter.FaceOf("Altimeter"), Is.Null);
            }
            finally { painter.Release(); }
        }

        [Test] public void AFailureUndoesEverythingAndLeavesTheModelsFaces()
        {
            var b = new Builder();
            b.Fan(.036f, .0035f, 0, 360, 48);
            var gauge = Gauge("Airspeed", b);
            var before = gauge.GetComponent<Renderer>().sharedMaterial;
            int textures = Resources.FindObjectsOfTypeAll<Texture2D>().Count(t => t.name == "Cockpit dial face");
            LogAssert.Expect(LogType.Error, new Regex("Cockpit dial faces failed"));
            var painter = new CockpitDialPainter(new Dictionary<string, Transform> { ["Airspeed"] = gauge }, Eye, Up,
                () => throw new InvalidOperationException("test failure"));
            Assert.That(painter.Failed, Is.True);
            Assert.That(painter.FaceOf("Airspeed"), Is.Null);
            Assert.That(gauge.Find("Dial face (Airspeed)"), Is.Null, "A disc was left behind.");
            Assert.That(gauge.GetComponent<Renderer>().sharedMaterial, Is.SameAs(before));
            Assert.That(Resources.FindObjectsOfTypeAll<Texture2D>().Count(t => t.name == "Cockpit dial face"), Is.EqualTo(textures), "A texture was left behind.");
        }
    }
}
#endif
