using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using WorkplaceStudio.Core;
using WorkplaceStudio.Desktop;

namespace WorkplaceStudio.Tests
{
    public sealed class ScenePartTests
    {
        GameObject room;

        [SetUp] public void Room()
        {
            room = new GameObject("Room");
            ScenePartMarker.Create(room.transform, new List<ScenePart>
            {
                new ScenePart { id = "desk", title = new LocalText { en = "Desk" }, center = new[] { 0f, .4f, 2f }, size = new[] { 1.4f, .8f, .6f } },
                new ScenePart { id = "lamp", title = new LocalText { en = "Lamp" }, center = new[] { 0f, 1f, 3f }, size = new[] { .2f, .4f, .2f } },
                new ScenePart { id = "bed", title = new LocalText { en = "Bed" }, center = new[] { 3f, .3f, 0f }, size = new[] { 2f, .6f, .2f }, yawDegrees = 90 },
            });
        }

        [TearDown] public void Clean() => Object.DestroyImmediate(room);

        string Under(Vector3 from, Vector3 along, float reach = 8) => ScenePartMarker.Under(room.transform, new Ray(from, along.normalized), reach)?.Part.id;

        [Test] public void TheNearestThingOnTheRayIsMeant()
        {
            Assert.That(Under(new Vector3(0, .5f, 0), Vector3.forward), Is.EqualTo("desk"));
            Assert.That(Under(new Vector3(0, 1.1f, 0), Vector3.forward), Is.EqualTo("lamp"), "above the desk");
            Assert.That(Under(new Vector3(0, .5f, 0), Vector3.forward, 1.5f), Is.Null, "a wall stands in front");
            Assert.That(Under(new Vector3(0, .5f, 0), Vector3.back), Is.Null);
            Assert.That(Under(new Vector3(0, .4f, 2f), Vector3.forward), Is.Null, "the viewer stands in the desk");
        }

        [Test] public void TheSmallestBoxAroundTheSurfaceWins()
        {
            var bin = new ScenePart { id = "bin", title = new LocalText { en = "Bin" }, center = new[] { 0f, .2f, 2f }, size = new[] { .3f, .4f, .3f } };
            ScenePartMarker.Create(room.transform, new List<ScenePart> { bin });
            string At(Vector3 surface) => ScenePartMarker.Under(room.transform, new Ray(new Vector3(0, .2f, 0), Vector3.forward), 8, surface)?.Part.id;
            Assert.That(At(new Vector3(0, .2f, 1.86f)), Is.EqualTo("bin"), "the bin under the desk");
            Assert.That(At(new Vector3(0, .2f, 1.7f)), Is.EqualTo("desk"), "the front of the desk");
        }

        [Test] public void ABoxTurnsWithItsThing()
        {
            // The project's x axis is mirrored in Unity: the bed stands at x = -3 and, turned a quarter, runs along z.
            Assert.That(Under(new Vector3(0, .3f, .8f), Vector3.left), Is.EqualTo("bed"));
            Assert.That(Under(new Vector3(0, .3f, 1.2f), Vector3.left), Is.Null);
            var end = room.transform.Find(ScenePart.NodePrefix + "bed").GetComponent<ScenePartMarker>().ToBox.MultiplyPoint3x4(new Vector3(-3, .3f, 1f));
            Assert.That(Mathf.Abs(end.x), Is.EqualTo(.5f).Within(.001f));
        }
    }
}
