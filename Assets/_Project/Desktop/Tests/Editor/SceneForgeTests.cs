#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using WorkplaceStudio.Core;
using WorkplaceStudio.Desktop;
using Pose = WorkplaceStudio.Core.Pose;

namespace WorkplaceStudio.Tests
{
    // Watch build (the seven-layer forge) in a scene shaped like the Atelier's runway cockpit: a small cabin under a
    // high wing, standing on a 2.4 × 3 km airfield, with the overview inside the cabin looking at the panel.
    public sealed class SceneForgeTests
    {
        // Far from the other tests' objects; every position below is relative to it.
        static readonly Vector3 Origin = new Vector3(-7000, 0, 7000);
        const int SceneLayers = ~((1 << 30) | (1 << 31));
        static readonly string[] CabinParts = { "Cabin", "Panel", "Seat_Left", "Seat_Right", "Throttle", "Yoke_Left", "Yoke_Right", "Airspeed" };
        GameObject scene, rig;
        DesktopNavigation navigation;

        [UnityTearDown] public IEnumerator TearDown()
        {
            if (scene != null) Object.Destroy(scene);
            if (rig != null) Object.Destroy(rig);
            if (Application.isPlaying) yield return new ExitPlayMode();
        }

        [UnityTest] public IEnumerator BuildCameraLooksAtTheCabinNotTheAirfieldAroundIt()
        {
            yield return new EnterPlayMode();
            yield return PlayForge();
            for (int frame = 0; frame < 20; frame++)
            {
                var view = navigation.View.transform;
                Assert.That(Physics.Raycast(view.position, view.forward, out var hit, 30, SceneLayers, QueryTriggerInteraction.Ignore), Is.True,
                    $"The build camera at {view.position - Origin} looks at nothing within 30 m of it.");
                Assert.That(CabinParts, Does.Contain(Unit(hit.transform).name), $"The build camera at {view.position - Origin} looks at the {Unit(hit.transform).name}.");
                yield return null;
            }
        }

        [UnityTest] public IEnumerator BuildCameraStaysInsideTheCabin()
        {
            yield return new EnterPlayMode();
            yield return PlayForge();
            for (float until = Time.realtimeSinceStartup + 1.5f; Time.realtimeSinceStartup < until;)
            {
                var eye = navigation.View.transform.position - Origin;
                Assert.That(eye.y, Is.LessThan(1.445f), $"The build camera at {eye} is above the cabin roof.");
                Assert.That(Mathf.Abs(eye.x), Is.LessThan(.6f), $"The build camera at {eye} is outside the cabin's side walls.");
                Assert.That(eye.z, Is.InRange(-.955f, 1.335f), $"The build camera at {eye} is outside the cabin's front or rear wall.");
                yield return null;
            }
        }

        [UnityTest] public IEnumerator BuildShowsTheCabinFromTheFirstLayer()
        {
            yield return new EnterPlayMode();
            yield return PlayForge();
            foreach (var part in scene.transform.Find("Cabin").GetComponentsInChildren<Renderer>())
                Assert.That(part.sharedMaterial.GetFloat("_Appear"), Is.EqualTo(1), $"The cabin's {part.name} only appears with the details (layer V).");
        }

        [UnityTest] public IEnumerator WatchBuildStaysInsideTheNursingRoomAndElectronicsLab()
        {
            yield return new EnterPlayMode();
            yield return CheckInteriors();
        }

        IEnumerator CheckInteriors()
        {
            var catalogue = TrainingJson.Read<Catalogue>(Resources.Load<TextAsset>("DesktopCatalogue").text);
            var ward = TrainingJson.Clone(catalogue.environments.Single(e => e.environmentId == "nursing-skills-room"));
            TrainingMigration.Upgrade(ward);
            var labRoot = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "scenes", "elektronik-laboratuvari");
            var lab = ProjectStore.Open(labRoot);
            rig = new GameObject("Interior navigation");
            navigation = rig.AddComponent<DesktopNavigation>(); navigation.Initialize();
            var light = new GameObject("Room lighting");
            light.transform.SetParent(rig.transform);
            light.transform.localRotation = Quaternion.Euler(53, -20, 0);
            light.AddComponent<Light>().type = LightType.Directional;
            yield return CheckRoom(ward, LocalPaths.Resolve(Application.streamingAssetsPath, "WorkplaceStudio/" + ward.modelFile), "NR_Bed");
            yield return null;
            yield return CheckRoom(lab, LocalPaths.Resolve(labRoot, lab.modelFile), "Masa_C1");
        }

        IEnumerator CheckRoom(TrainingProject room, string file, string furniture)
        {
            var loading = LocalSceneLoader.Load(file, room, CancellationToken.None);
            while (!loading.IsCompleted) yield return null;
            using var loaded = loading.GetAwaiter().GetResult();
            navigation.Spectator = room.navigationMode != "walking";
            navigation.Apply(room.overview);
            var origin = navigation.View.transform.position;
            var forward = navigation.View.transform.forward;
            var forge = SceneForge.Play(loaded.Root, navigation, room.overview, null, null);
            var anchor = loaded.Root.GetComponentsInChildren<Transform>().First(t => t.name == furniture);
            var renderer = anchor.GetComponentInChildren<MeshRenderer>();
            Assert.That(renderer.sharedMaterial.GetFloat("_Appear"), Is.EqualTo(1), furniture + " is hidden until the detail stage.");
            int seen = 0;
            float deadline = Time.realtimeSinceStartup + 70f;
            while (forge != null && Time.realtimeSinceStartup < deadline)
            {
                var view = navigation.View.transform;
                float advance = Vector3.Dot(view.position - origin, forward);
                Assert.That(advance, Is.GreaterThan(-.01f), room.title);
                if (forge.Stage < 6)
                {
                    Assert.That(advance, Is.GreaterThan(.4f), room.title);
                    Assert.That(Vector3.Dot(view.forward, forward), Is.GreaterThan(.9f), room.title);
                }
                if ((seen & (1 << forge.Stage)) == 0)
                {
                    seen |= 1 << forge.Stage;
                    CaptureRoom(room.id, forge.Stage);
                }
                yield return new WaitForSecondsRealtime(.12f);
            }
            Assert.That(seen, Is.EqualTo(127));
            Assert.That(navigation.Ready, Is.True);
            Assert.That(Vector3.Distance(navigation.View.transform.position, origin), Is.LessThan(.05f));
        }

        void CaptureRoom(string id, int stage)
        {
            var folder = System.Environment.GetEnvironmentVariable("DRYRUN_FORGE_SHOTS");
            if (string.IsNullOrEmpty(folder) || stage > 6) return;
            Directory.CreateDirectory(folder);
            var view = navigation.View;
            var target = RenderTexture.GetTemporary(960, 540, 24);
            var previous = RenderTexture.active;
            var image = new Texture2D(960, 540, TextureFormat.RGB24, false);
            try
            {
                view.targetTexture = target;
                view.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, 960, 540), 0, 0);
                image.Apply();
                File.WriteAllBytes(Path.Combine(folder, id + "-" + stage + ".png"), image.EncodeToPNG());
            }
            finally
            {
                view.targetTexture = null;
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(image);
            }
        }

        IEnumerator PlayForge()
        {
            scene = new GameObject("Forge test scene");
            Part(scene.transform, "Airfield", new Vector3(0, -1.3f, -900), new Vector3(2400, 1, 3000));
            var airframe = Group("Airframe");
            Part(airframe, "Wing", new Vector3(0, 1.62f, .2f), new Vector3(11, .08f, 1.6f));
            Part(airframe, "Tail", new Vector3(0, .9f, 4.6f), new Vector3(.2f, 1.6f, 1.6f));
            var cabin = Group("Cabin");
            Part(cabin, "Floor", new Vector3(0, -.025f, .19f), new Vector3(1.2f, .05f, 2.3f));
            Part(cabin, "Roof", new Vector3(0, 1.47f, .19f), new Vector3(1.2f, .05f, 2.3f));
            Part(cabin, "Wall_Left", new Vector3(-.625f, .72f, .19f), new Vector3(.05f, 1.45f, 2.3f));
            Part(cabin, "Wall_Right", new Vector3(.625f, .72f, .19f), new Vector3(.05f, 1.45f, 2.3f));
            Part(cabin, "Firewall", new Vector3(0, .72f, -.98f), new Vector3(1.2f, 1.45f, .05f));
            Part(cabin, "Rear_Wall", new Vector3(0, .72f, 1.36f), new Vector3(1.2f, 1.45f, .05f));
            Part(scene.transform, "Panel", new Vector3(0, .8f, -.71f), new Vector3(1.1f, .46f, .46f));
            Part(scene.transform, "Seat_Left", new Vector3(-.27f, .49f, .34f), new Vector3(.52f, .97f, .83f));
            Part(scene.transform, "Seat_Right", new Vector3(.27f, .49f, .34f), new Vector3(.52f, .97f, .83f));
            Part(scene.transform, "Throttle", new Vector3(0, .67f, -.47f), new Vector3(.03f, .03f, .08f));
            Part(scene.transform, "Yoke_Left", new Vector3(-.24f, .77f, -.45f), new Vector3(.3f, .16f, .21f));
            Part(scene.transform, "Yoke_Right", new Vector3(.26f, .77f, -.45f), new Vector3(.3f, .16f, .21f));
            Part(scene.transform, "Airspeed", new Vector3(-.31f, .92f, -.47f), new Vector3(.08f, .08f, .01f));
            Physics.SyncTransforms();

            rig = new GameObject("Forge test navigation");
            navigation = rig.AddComponent<DesktopNavigation>(); navigation.Initialize();
            var overview = new Pose { position = Source(new Vector3(0, 1.3f, 1.1f)), target = Source(new Vector3(0, .8f, -.6f)), fovDegrees = 70 };
            var forge = SceneForge.Play(scene, navigation, overview, null, null);
            Assert.That(forge != null && forge.Stage == 0, Is.True, "The forge did not start (is the ForgeReveal shader available?).");
            // Let the orbit take over the camera before it is checked.
            for (int frame = 0; frame < 3; frame++) yield return null;
        }

        Transform Group(string name)
        {
            var group = new GameObject(name).transform;
            group.SetParent(scene.transform, false); group.position = Origin;
            return group;
        }

        static void Part(Transform parent, string name, Vector3 centre, Vector3 size)
        {
            var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name = name; part.transform.SetParent(parent, false);
            part.transform.position = Origin + centre; part.transform.localScale = size;
        }

        static float[] Source(Vector3 local) => Coordinates.ToSource(Origin + local);

        // The scene's top-level part a hit belongs to.
        Transform Unit(Transform hit)
        {
            while (hit.parent != null && hit.parent != scene.transform) hit = hit.parent;
            return hit;
        }
    }
}
#endif
