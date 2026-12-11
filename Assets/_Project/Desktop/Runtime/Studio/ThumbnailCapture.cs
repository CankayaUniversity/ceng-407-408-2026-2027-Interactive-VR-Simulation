using System;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using WorkplaceStudio.Core;
using Object = UnityEngine.Object;
using Pose = WorkplaceStudio.Core.Pose;

namespace WorkplaceStudio.Desktop
{
    // Scene thumbnails: a 640x400 JPEG taken from the scene's overview pose by a temporary camera, so the camera the
    // user looks through never moves. Also loads thumbnails and photos back, scaled down for the interface.
    public static class ThumbnailCapture
    {
        public const int Width = 640, Height = 400;

        public static bool Capture(Camera like, Pose overview, string jpgPath)
        {
            if (like == null || overview?.position == null || overview.target == null || string.IsNullOrEmpty(jpgPath)) return false;
            var holder = new GameObject("Thumbnail camera") { hideFlags = HideFlags.HideAndDontSave };
            var active = RenderTexture.active;
            RenderTexture target = null; Texture2D pixels = null;
            try
            {
                var camera = holder.AddComponent<Camera>();
                camera.CopyFrom(like);
                camera.enabled = false; camera.rect = new Rect(0, 0, 1, 1);
                // The same placement as DesktopNavigation.Apply: eye at the pose, pitch kept within 85 degrees.
                var eye = Coordinates.ToUnity(overview.position);
                var direction = Coordinates.ToUnity(overview.target) - eye;
                var look = direction.sqrMagnitude > 1e-8f ? Quaternion.LookRotation(direction.normalized, Vector3.up).eulerAngles : like.transform.eulerAngles;
                holder.transform.SetPositionAndRotation(eye, Quaternion.Euler(Mathf.Clamp(Mathf.DeltaAngle(0, look.x), -85, 85), look.y, 0));
                camera.fieldOfView = overview.fovDegrees > 0 ? overview.fovDegrees : like.fieldOfView;
                camera.aspect = Width / (float)Height;
                target = RenderTexture.GetTemporary(Width, Height, 24, RenderTextureFormat.ARGB32);
                camera.targetTexture = target;
                var request = new RenderPipeline.StandardRequest { destination = target };
                if (RenderPipeline.SupportsRenderRequest(camera, request)) RenderPipeline.SubmitRenderRequest(camera, request);
                else camera.Render();
                RenderTexture.active = target;
                pixels = new Texture2D(Width, Height, TextureFormat.RGB24, false);
                pixels.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                pixels.Apply(false);
                WriteBytes(jpgPath, pixels.EncodeToJPG(85));
                return true;
            }
            catch (Exception error)
            {
                Debug.LogWarning("Could not save the scene thumbnail: " + error.Message);
                return false;
            }
            finally
            {
                RenderTexture.active = active;
                if (target != null) RenderTexture.ReleaseTemporary(target);
                if (pixels != null) Object.Destroy(pixels);
                Object.Destroy(holder);
            }
        }

        // An image file as a texture at most maxWidth pixels wide (halved step by step so photos stay smooth); null
        // when the file cannot be read. The caller destroys the texture.
        public static Texture2D Load(string path, int maxWidth)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            Texture2D source = null;
            try
            {
                source = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = Path.GetFileName(path) };
                if (!source.LoadImage(File.ReadAllBytes(path), true)) { Object.Destroy(source); return null; }
                source.wrapMode = TextureWrapMode.Clamp; source.filterMode = FilterMode.Bilinear;
                if (source.width <= maxWidth) { var kept = source; source = null; return kept; }
                return Shrink(source, maxWidth);
            }
            catch (Exception) { return null; }
            finally { if (source != null) Object.Destroy(source); }
        }

        static Texture2D Shrink(Texture source, int maxWidth)
        {
            var active = RenderTexture.active;
            RenderTexture current = null;
            try
            {
                int width = source.width, height = source.height;
                Texture from = source;
                while (width > maxWidth)
                {
                    int nextWidth = Math.Max(maxWidth, width / 2);
                    int nextHeight = Math.Max(1, Mathf.RoundToInt(height * (nextWidth / (float)width)));
                    var next = RenderTexture.GetTemporary(nextWidth, nextHeight, 0, RenderTextureFormat.ARGB32);
                    next.filterMode = FilterMode.Bilinear;
                    Graphics.Blit(from, next);
                    if (current != null) RenderTexture.ReleaseTemporary(current);
                    current = next; from = next; width = nextWidth; height = nextHeight;
                }
                RenderTexture.active = current;
                var small = new Texture2D(width, height, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = source.name };
                small.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                small.Apply(false, true);
                return small;
            }
            finally
            {
                RenderTexture.active = active;
                if (current != null) RenderTexture.ReleaseTemporary(current);
            }
        }

        // A temporary file in the same folder, then swapped in, so a reader never sees half an image.
        static void WriteBytes(string path, byte[] bytes)
        {
            var full = Path.GetFullPath(path);
            var folder = Path.GetDirectoryName(full);
            Directory.CreateDirectory(folder);
            var temporary = Path.Combine(folder, "." + Path.GetFileName(full) + "." + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.WriteAllBytes(temporary, bytes);
                if (File.Exists(full)) File.Replace(temporary, full, null);
                else File.Move(temporary, full);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
    }
}
