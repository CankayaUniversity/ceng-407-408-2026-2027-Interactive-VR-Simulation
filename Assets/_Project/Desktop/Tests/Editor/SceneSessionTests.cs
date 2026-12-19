#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using WorkplaceStudio.Core;
using WorkplaceStudio.Desktop;
using Object = UnityEngine.Object;
using Pose = WorkplaceStudio.Core.Pose;

namespace WorkplaceStudio.Tests
{
    public sealed class SceneSessionTests
    {
        sealed class LibraryHostStub : ILibraryHost
        {
            public Func<Ray?> Ray;
            public readonly List<string> Messages = new List<string>();
            public int Begun, ChangedCount, BoundUI;
            public string SelectedDevice;
            public bool CanPlace => true;
            public void BeginPlacing() => Begun++;
            public Ray? PointerRay() => Ray();
            public void Message(string text) => Messages.Add(text);
            public void Confirm(string title, string text, Action accepted) => accepted();
            public void Changed() => ChangedCount++;
            public void SelectDevice(string id) => SelectedDevice = id;
            public string ActiveArea { get; set; }
            public void BindEquipmentUI() => BoundUI++;
            public void ReopenSession() { }
            public PikoLanguage Language => PikoLanguage.English;
        }

        sealed class Stub : ISceneComponent
        {
            public int Attached, Detached;
            public void Attach(SceneContext context) => Attached++;
            public void Detach() => Detached++;
        }

        readonly List<GameObject> made = new List<GameObject>();
        [TearDown] public void TearDown() { foreach (var item in made) if (item != null) Object.DestroyImmediate(item); made.Clear(); }

        // A scene without a glTF importer: enough for the packs, which only read its nodes.
        LoadedScene SceneWith(params string[] nodeNames)
        {
            var root = new GameObject("Session test root"); made.Add(root);
            foreach (var name in nodeNames) new GameObject(name).transform.SetParent(root.transform);
            return new LoadedScene(root, new Bounds());
        }

        [Test] public void NursingPackAppliesByNodes()
        {
            var pack = ContentPacks.All.Single(p => p.Id == "nursing");
            Assert.That(pack.AppliesTo(SceneWith("NR_Bed", "Other")), Is.True);
            Assert.That(pack.AppliesTo(SceneWith("Other")), Is.False);
        }

        [UnityTest] public IEnumerator CockpitPackAppliesByRecognition()
        {
            yield return new EnterPlayMode();
            var temp = Path.Combine(Path.GetTempPath(), "session-" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            LoadedScene scene = null;
            try
            {
                var folder = Path.Combine(temp, TestCockpitModel.WriteProject(temp, TestCockpitBake.New));
                var project = ProjectStore.Open(folder);
                using (var cancellation = new CancellationTokenSource(60000))
                {
                    var loading = LocalSceneLoader.Load(LocalPaths.Resolve(folder, project.modelFile), project, cancellation.Token);
                    while (!loading.IsCompleted) yield return null;
                    scene = loading.GetAwaiter().GetResult();
                }
                Assert.That(ContentPacks.All.Single(p => p.Id == "cockpit").AppliesTo(scene), Is.True);
                Assert.That(ContentPacks.All.Single(p => p.Id == "nursing").AppliesTo(scene), Is.False);
            }
            finally { scene?.Dispose(); Directory.Delete(temp, true); }
        }

        [Test] public void CatalogueHasAllPacksEverywhere()
        {
            var context = new SceneContext { Scene = SceneWith("NR_Bed") };
            using (SceneSession.Open(context, null))
            {
                Assert.That(context.ActivePacks.Select(p => p.Id), Is.EqualTo(new[] { "nursing" }));
                Assert.That(context.Catalogue.For("cockpit"), Is.Not.Empty);
                Assert.That(context.Catalogue.For("bed"), Is.Not.Empty);
            }
        }

        [Test] public void SessionCatalogueAndRulesAreFreshPerSession()
        {
            var context = new SceneContext { Scene = SceneWith("Other") };
            using (SceneSession.Open(context, new ISceneComponent[0]))
            {
                Assert.That(context.Catalogue.For("cockpit"), Is.Not.Empty);
                Assert.That(context.ActivePacks, Is.Empty);
                Assert.That(context.Rules, Is.Not.Null);
            }
            var second = new SceneContext { Scene = context.Scene };
            using (SceneSession.Open(second, null)) Assert.That(second.Rules, Is.Not.SameAs(context.Rules));
        }

        [Test] public void SessionDetachesAll()
        {
            var one = new Stub(); var two = new Stub();
            var session = SceneSession.Open(new SceneContext { Scene = SceneWith("Other") }, new ISceneComponent[] { one, two });
            Assert.That(new[] { one.Attached, two.Attached }, Is.EqualTo(new[] { 1, 1 }));
            session.Dispose(); session.Dispose();
            Assert.That(new[] { one.Detached, two.Detached }, Is.EqualTo(new[] { 1, 1 }));
        }

        [UnityTest] public IEnumerator LibraryPlacerPlacesTurnsAndDetachesCleanly()
        {
            yield return new EnterPlayMode();
            yield return LibraryPlacerPlacesTurnsAndDetachesCleanlyInPlayMode();
        }

        IEnumerator LibraryPlacerPlacesTurnsAndDetachesCleanlyInPlayMode()
        {
            var origin = new Vector3(-5000f, 0f, 5000f);
            var root = new GameObject("Placer test root"); made.Add(root);
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.SetParent(root.transform);
            floor.transform.position = origin + new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(10f, 1f, 10f);
            var navGo = new GameObject("Placer test nav"); made.Add(navGo);
            var nav = navGo.AddComponent<DesktopNavigation>(); nav.Initialize();
            nav.Apply(new Pose { position = Coordinates.ToSource(origin + new Vector3(0f, 2f, 2f)), target = Coordinates.ToSource(origin) });
            Physics.SyncTransforms();

            var project = new TrainingProject { environmentId = "test-room" };
            var scene = new LoadedScene(root, new Bounds(origin, new Vector3(10f, 1f, 10f)));
            var host = new LibraryHostStub { Ray = () => nav.View.ViewportPointToRay(new Vector3(.5f, .5f)) };
            var placer = new LibraryPlacer(host);
            var session = SceneSession.Open(new SceneContext { Scene = scene, Project = project, Navigation = nav }, new ISceneComponent[] { placer });
            try
            {
                placer.Start(new LibraryItem { equipmentKind = "waste" });
                Assert.That(placer.Active, Is.True);
                for (float until = Time.realtimeSinceStartup + 5f; !placer.Ready && Time.realtimeSinceStartup < until;) yield return null;
                Assert.That(placer.Ready, Is.True);
                placer.Update();
                Assert.That(placer.GhostVisible, Is.True);
                Assert.That(placer.Mount, Is.EqualTo(DevicePlacement.Floor));
                placer.Turn(LibraryPlacer.TurnStep);
                placer.Commit();

                Assert.That(placer.Active, Is.False);
                Assert.That(project.equipment.Select(e => e.id), Is.EqualTo(new[] { "waste-01" }));
                Assert.That(project.editor.zones.Count, Is.EqualTo(1));
                Assert.That(project.editor.hotspots.Count, Is.EqualTo(1));
                Assert.That(host.BoundUI, Is.EqualTo(1));
                Assert.That(host.ChangedCount, Is.EqualTo(1));
                Assert.That(host.SelectedDevice, Is.EqualTo("waste-01"));
                Assert.That(host.ActiveArea, Is.EqualTo(project.editor.zones[0].id));

                float yawBefore = project.equipment[0].placement.yawDegrees;
                placer.Turn(project.equipment[0], LibraryPlacer.TurnStep);
                Assert.That(project.equipment[0].placement.yawDegrees, Is.Not.EqualTo(yawBefore));
                Assert.That(host.ChangedCount, Is.EqualTo(2));

                placer.Start(new LibraryItem { equipmentKind = "oxygen" });
                for (float until = Time.realtimeSinceStartup + 5f; !placer.Ready && Time.realtimeSinceStartup < until;) yield return null;
                Assert.That(placer.Active, Is.True);
                host.Messages.Clear();
                session.Dispose();
                Assert.That(placer.Active, Is.False);
                Assert.That(host.Messages, Is.Empty);
            }
            finally { session.Dispose(); scene.Dispose(); }
        }

        [Test] public void NoEnvironmentIdCompares()
        {
            var literal = "\"nursing-skills-room\"";
            var root = Path.Combine(Application.dataPath, "_Project", "Desktop");
            var hits = new[] { "Runtime", "Core" }
                .SelectMany(folder => Directory.GetFiles(Path.Combine(root, folder), "*.cs", SearchOption.AllDirectories))
                .Where(file => !file.Replace('\\', '/').Contains("/Packs/") && Path.GetFileName(file) != "DesktopHudTour.cs")
                .Where(file => File.ReadAllText(file).Contains(literal)).ToList();
            Assert.That(hits, Is.Empty, string.Join(", ", hits));
        }
    }
}
#endif
