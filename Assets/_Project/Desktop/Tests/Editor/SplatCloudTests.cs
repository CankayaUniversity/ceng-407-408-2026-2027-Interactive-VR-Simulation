#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Threading;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using WorkplaceStudio.Core;
using WorkplaceStudio.Desktop;
using Object = UnityEngine.Object;

namespace WorkplaceStudio.Tests
{
    public sealed class SplatCloudTests
    {
        [UnityTearDown] public IEnumerator TearDown()
        {
            if (Application.isPlaying) yield return new ExitPlayMode();
        }

        // A captured room is thousands of faint splats on top of each other. In a 32-bit colour target every blend rounds,
        // blue most of all, and the errors add up to a dark, yellow room.
        [Test] public void AppBlendsInSixtyFourBitColour()
        {
            var pipeline = new UnityEditor.SerializedObject(Resources.Load<UnityEngine.Rendering.RenderPipelineAsset>("DesktopPipeline"));
            Assert.That(pipeline.FindProperty("m_SupportsHDR").boolValue, Is.True);
            Assert.That(pipeline.FindProperty("m_HDRColorBufferPrecision").intValue, Is.EqualTo(1)); // HDRColorBufferPrecision._64Bits
        }

        [UnityTest] public IEnumerator SplatInFrontHidesSplatBehind()
        {
            yield return new EnterPlayMode();
            yield return SplatInFrontHidesSplatBehindInPlayMode();
        }

        IEnumerator SplatInFrontHidesSplatBehindInPlayMode()
        {
            var data = new SplatCloudData
            {
                Count = 2,
                Centre = new[] { 0f, 0f, 0f, 0f, 0f, 2f },
                Covariance = new[]
                {
                    0.0225f, 0f, 0f, 0.0225f, 0f, 0.0225f,
                    0.0225f, 0f, 0f, 0.0225f, 0f, 0.0225f
                },
                Colour = new byte[] { 255, 0, 0, 255, 0, 255, 0, 255 }
            };
            GameObject parent = null, cameraGo = null;
            RenderTexture rt = null;
            Texture2D tex = null;
            var previousActive = RenderTexture.active;
            try
            {
                parent = new GameObject("Splat test parent");
                var cloud = SplatCloud.Create(parent.transform, data);
                cameraGo = new GameObject("Splat test camera");
                var camera = cameraGo.AddComponent<Camera>();
                camera.enabled = false;
                camera.transform.SetPositionAndRotation(new Vector3(0, 0, -3), Quaternion.identity);
                camera.fieldOfView = 40f;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.black;
                camera.allowMSAA = false;
                rt = new RenderTexture(64, 64, 24, RenderTextureFormat.ARGB32);
                rt.Create();
                camera.targetTexture = rt;
                tex = new Texture2D(64, 64, TextureFormat.RGBA32, false);

                Color32 ReadAt(int x, int y)
                {
                    RenderTexture.active = rt;
                    tex.ReadPixels(new Rect(0, 0, 64, 64), 0, 0);
                    tex.Apply(false);
                    return tex.GetPixels32()[y * 64 + x];
                }

                cloud.SortCamera = camera;
                camera.Render();
                var centre = ReadAt(32, 32);
                Assert.That(centre.r, Is.GreaterThan(150));
                Assert.That(centre.g, Is.LessThan(100));
                var corner = ReadAt(2, 2);
                Assert.That(corner.r, Is.LessThan(20));
                Assert.That(corner.g, Is.LessThan(20));
                Assert.That(corner.b, Is.LessThan(20));

                camera.transform.SetPositionAndRotation(new Vector3(0, 0, 5), Quaternion.Euler(0, 180, 0));
                cloud.SortNow(camera);
                camera.Render();
                centre = ReadAt(32, 32);
                Assert.That(centre.g, Is.GreaterThan(150));
                Assert.That(centre.r, Is.LessThan(100));
                corner = ReadAt(2, 2);
                Assert.That(corner.r, Is.LessThan(20));
                Assert.That(corner.g, Is.LessThan(20));
                Assert.That(corner.b, Is.LessThan(20));
            }
            finally
            {
                RenderTexture.active = previousActive;
                if (cameraGo != null)
                {
                    var camera = cameraGo.GetComponent<Camera>();
                    if (camera != null) camera.targetTexture = null;
                    Object.DestroyImmediate(cameraGo);
                }
                if (parent != null) Object.DestroyImmediate(parent);
                if (rt != null) { rt.Release(); Object.DestroyImmediate(rt); }
                if (tex != null) Object.DestroyImmediate(tex);
            }
            yield break;
        }

        [UnityTest] public IEnumerator SplatSceneLoadsWithCollidersAndNoModelLook()
        {
            yield return new EnterPlayMode();
            yield return SplatSceneLoadsWithCollidersAndNoModelLookInPlayMode();
        }

        IEnumerator SplatSceneLoadsWithCollidersAndNoModelLookInPlayMode()
        {
            Assert.That(SplatCloud.LiveBuffers, Is.EqualTo(0));
            var temp = Path.Combine(Path.GetTempPath(), "splat-scene-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            LoadedScene scene = null;
            try
            {
                var folder = SplatRoomFixture.WriteProject(temp);
                var project = ProjectStore.Open(folder);
                var task = LocalSceneLoader.Load(LocalPaths.Resolve(folder, project.modelFile), project, CancellationToken.None);
                while (!task.IsCompleted) yield return null;
                if (task.IsFaulted) Assert.Fail(task.Exception != null ? task.Exception.GetBaseException().Message : "Scene load failed.");
                scene = task.GetAwaiter().GetResult();

                Assert.That(scene.Splat != null, Is.True);
                Assert.That(scene.Splat.Count, Is.InRange(198000, 202000));
                foreach (var renderer in scene.Root.GetComponentsInChildren<Renderer>(true))
                    Assert.That(renderer.enabled, Is.False);
                var colliders = scene.Root.GetComponentsInChildren<MeshCollider>(true);
                Assert.That(colliders.Length, Is.GreaterThan(0));
                Physics.SyncTransforms();
                Assert.That(Physics.Raycast(new Vector3(0, 1, 0), Vector3.down, out var hit, 5f), Is.True);
                Assert.That(hit.point.y, Is.EqualTo(0f).Within(0.05f));
                Assert.That(scene.Splat.transform.parent == scene.Root.transform, Is.True);

                int live = SplatCloud.LiveBuffers;
                Assert.That(live, Is.GreaterThan(0));
                scene.Dispose();
                scene = null;
                yield return null;
                yield return null;
                Assert.That(SplatCloud.LiveBuffers, Is.EqualTo(0));
            }
            finally
            {
                if (scene != null)
                {
                    if (scene.Root != null) Object.DestroyImmediate(scene.Root);
                    scene.Dispose();
                }
                if (Directory.Exists(temp)) Directory.Delete(temp, true);
            }
        }

        [Test] public void PlyToUnityMirrorsCentreAndCovariance()
        {
            var data = new SplatCloudData
            {
                Count = 1,
                Centre = new[] { 1f, 2f, 3f },
                Covariance = new[] { 1f, 0.5f, 0.25f, 2f, 0.1f, 3f },
                Colour = new byte[] { 255, 255, 255, 255 }
            };
            SplatCloud.ToUnity(data);
            Assert.That(data.Centre, Is.EqualTo(new[] { -1f, 2f, 3f }));
            Assert.That(data.Covariance, Is.EqualTo(new[] { 1f, -0.5f, -0.25f, 2f, 0.1f, 3f }));
        }
    }

    public sealed class SplatRoomFixtureTests
    {
        [Test] public void WriteTourProject()
        {
            var outRoot = Environment.GetEnvironmentVariable("SPLAT_ROOM_OUT");
            bool keep = !string.IsNullOrWhiteSpace(outRoot);
            var folder = keep ? outRoot : Path.Combine(Path.GetTempPath(), "splat-tour-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                var projectFolder = SplatRoomFixture.WriteProject(folder);
                var opened = ProjectStore.Open(projectFolder);
                Assert.That(opened.splatFile, Does.StartWith("assets/"));
            }
            finally { if (!keep && Directory.Exists(folder)) Directory.Delete(folder, true); }
        }
    }
}
#endif
