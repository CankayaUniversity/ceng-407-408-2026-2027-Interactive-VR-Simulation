#if UNITY_EDITOR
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

namespace WorkplaceStudio.Tests
{
    public sealed class SceneSessionTests
    {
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
