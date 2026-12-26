using System;
using System.Collections.Generic;
using System.IO;
using WorkplaceStudio.Core;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace WorkplaceStudio.Desktop
{
    // Off-screen 480x360 three-quarter picture of a device framed on its mesh bounds, under soft neutral light, on a transparent background.
    public static class DeviceThumbnail
    {
        public const int Width = 480, Height = 360;
        // Library thumbnails belong to the calling panel. Resources are shared by Unity.
        public static Texture2D Load(EquipmentDefinition device, string folder, List<Texture2D> owned)
        {
            if (!string.IsNullOrEmpty(device.librarySha256))
            {
                var png = Path.ChangeExtension(LibraryIndex.FileOf(folder, device.librarySha256), ".png");
                var picture = ThumbnailCapture.Load(png, Width, Height);
                if (picture != null)
                {
                    owned.Add(picture);
                    return picture;
                }
            }
            return Resources.Load<Texture2D>("DeviceThumbnails/" + device.kind);
        }

        const int ThumbnailLayer = 28;
        const float FovDegrees = 36f;
        static readonly Vector3 ViewDirection = new Vector3(0.55f, 0.36f, 0.75f).normalized;
        // Grey with no alpha: antialiased edges blend toward neutral grey, so no dark fringe shows on a light theme.
        static readonly Color Background = new Color(0.5f, 0.5f, 0.5f, 0f);
        static readonly Color NeutralAmbient = new Color(0.34f, 0.35f, 0.38f, 1f);

        public static Task<Texture2D> Render(Transform device, CancellationToken cancellation = default)
        {
            if (device == null) return Task.FromResult<Texture2D>(null);
            cancellation.ThrowIfCancellationRequested();

            // Render on an isolated layer far from the room so scene walls and lighting never intrude.
            var holder = new GameObject("Device thumbnail stage") { hideFlags = HideFlags.HideAndDontSave };
            holder.transform.position = new Vector3(-9000f, 0f, -9000f);
            var activeRt = RenderTexture.active;
            var previousAmbientMode = RenderSettings.ambientMode;
            var previousAmbientLight = RenderSettings.ambientLight;
            var disabledLights = new List<Light>();
            RenderTexture target = null;
            Texture2D pixels = null;
            try
            {
                var clone = Object.Instantiate(device.gameObject, holder.transform, false);
                clone.transform.localPosition = Vector3.zero;
                clone.SetActive(true);
                foreach (var child in clone.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = ThumbnailLayer;

                var localBounds = LibraryDevices.MeshBounds(clone.transform, holder.transform);
                if (!localBounds.HasValue || localBounds.Value.extents.sqrMagnitude < 1e-8f) return Task.FromResult<Texture2D>(null);
                var bounds = localBounds.Value;

                foreach (var existing in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                {
                    if (!existing.enabled) continue;
                    existing.enabled = false;
                    disabledLights.Add(existing);
                }
                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientLight = NeutralAmbient;

                AddLight(holder.transform, "Thumbnail key light", 0.9f, Quaternion.Euler(38f, -145f, 0f));
                AddLight(holder.transform, "Thumbnail fill light", 0.3f, Quaternion.Euler(15f, 35f, 0f));

                var cameraGo = new GameObject("Thumbnail camera") { hideFlags = HideFlags.HideAndDontSave };
                cameraGo.transform.SetParent(holder.transform, false);
                var camera = cameraGo.AddComponent<Camera>();
                camera.enabled = false;
                camera.cullingMask = 1 << ThumbnailLayer;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Background;
                camera.fieldOfView = FovDegrees;
                camera.aspect = Width / (float)Height;

                var center = holder.transform.TransformPoint(bounds.center);
                var rotation = Quaternion.LookRotation(-ViewDirection, Vector3.up);
                var toView = Quaternion.Inverse(rotation);
                float vertical = Mathf.Tan(FovDegrees * 0.5f * Mathf.Deg2Rad) * 0.82f;
                float horizontal = vertical * camera.aspect;
                float distance = 0.25f;
                for (int i = 0; i < 8; i++)
                {
                    var corner = toView * Vector3.Scale(bounds.extents,
                        new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    distance = Mathf.Max(distance, Mathf.Max(Mathf.Abs(corner.x) / horizontal, Mathf.Abs(corner.y) / vertical) - corner.z);
                }
                cameraGo.transform.SetPositionAndRotation(center + ViewDirection * distance, rotation);
                camera.nearClipPlane = Mathf.Max(0.01f, distance * 0.05f);
                camera.farClipPlane = distance + bounds.extents.magnitude * 3f + 10f;

                target = RenderTexture.GetTemporary(Width, Height, 24, RenderTextureFormat.ARGB32);
                camera.targetTexture = target;
                var request = new RenderPipeline.StandardRequest { destination = target };
                if (RenderPipeline.SupportsRenderRequest(camera, request)) RenderPipeline.SubmitRenderRequest(camera, request);
                else camera.Render();

                RenderTexture.active = target;
                pixels = new Texture2D(Width, Height, TextureFormat.RGBA32, false) { name = "Device thumbnail", wrapMode = TextureWrapMode.Clamp };
                pixels.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                pixels.Apply(false);
                var result = pixels;
                pixels = null;
                return Task.FromResult(result);
            }
            catch (Exception error)
            {
                if (pixels != null) Discard(pixels);
                throw new InvalidOperationException("Could not render device thumbnail: " + error.Message, error);
            }
            finally
            {
                RenderTexture.active = activeRt;
                RenderSettings.ambientMode = previousAmbientMode;
                RenderSettings.ambientLight = previousAmbientLight;
                foreach (var light in disabledLights) if (light != null) light.enabled = true;
                if (target != null) RenderTexture.ReleaseTemporary(target);
                Discard(holder);
            }
        }

        static void AddLight(Transform parent, string name, float intensity, Quaternion rotation)
        {
            var go = new GameObject(name) { hideFlags = HideFlags.HideAndDontSave };
            go.transform.SetParent(parent, false);
            go.transform.rotation = rotation;
            var light = go.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = Color.white;
            light.intensity = intensity;
            light.shadows = LightShadows.None;
            light.cullingMask = 1 << ThumbnailLayer;
        }

        static void Discard(Object thing)
        {
            if (thing == null) return;
            if (Application.isPlaying) Object.Destroy(thing); else Object.DestroyImmediate(thing);
        }
    }
}
