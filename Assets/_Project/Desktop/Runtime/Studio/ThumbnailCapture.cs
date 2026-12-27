using System;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using WorkplaceStudio.Core;
using Object = UnityEngine.Object;
using Pose = WorkplaceStudio.Core.Pose;

namespace WorkplaceStudio.Desktop
{
    // Scene thumbnails: a 1600x1000 JPEG taken from the scene's overview pose by a temporary camera, so the camera the
    // user looks through never moves. Also loads thumbnails and photos back, scaled down for the interface.
    public static class ThumbnailCapture
    {
        public const int Width = 1600, Height = 1000;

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
                camera.cullingMask &= ~(1 << HomeTitle.Layer);
                // The same placement as DesktopNavigation.Apply: eye at the pose, pitch kept within 85 degrees.
                var eye = Coordinates.ToUnity(overview.position);
                var direction = Coordinates.ToUnity(overview.target) - eye;
                var look = direction.sqrMagnitude > 1e-8f ? Quaternion.LookRotation(direction.normalized, Vector3.up).eulerAngles : like.transform.eulerAngles;
                holder.transform.SetPositionAndRotation(eye, Quaternion.Euler(Mathf.Clamp(Mathf.DeltaAngle(0, look.x), -85, 85), look.y, 0));
                camera.fieldOfView = overview.fovDegrees > 0 ? overview.fovDegrees : like.fieldOfView;
                camera.aspect = Width / (float)Height;
                target = RenderTexture.GetTemporary(Width, Height, 24, RenderTextureFormat.ARGB32);
                Render(camera, target);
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

        // A small picture of the room from a pose, for a list; the caller destroys it.
        public static Texture2D Picture(Camera like, Pose pose, int width, int height)
        {
            if (like == null || pose?.position == null || pose.target == null) return null;
            var holder = new GameObject("Picture camera") { hideFlags = HideFlags.HideAndDontSave };
            var active = RenderTexture.active;
            RenderTexture target = null;
            try
            {
                var camera = holder.AddComponent<Camera>();
                camera.CopyFrom(like);
                camera.enabled = false; camera.rect = new Rect(0, 0, 1, 1);
                var eye = Coordinates.ToUnity(pose.position);
                holder.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(Coordinates.ToUnity(pose.target) - eye, Vector3.up));
                camera.fieldOfView = pose.fovDegrees > 0 ? pose.fovDegrees : like.fieldOfView;
                camera.aspect = width / (float)height;
                target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
                Render(camera, target);
                RenderTexture.active = target;
                var picture = new Texture2D(width, height, TextureFormat.RGB24, false) { name = "Room picture", wrapMode = TextureWrapMode.Clamp };
                picture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                picture.Apply(false, true);
                return picture;
            }
            finally
            {
                RenderTexture.active = active;
                if (target != null) RenderTexture.ReleaseTemporary(target);
                Object.Destroy(holder);
            }
        }

        // What the camera shows right now, as a picture the size of the window, taken by a temporary camera in the
        // same place. The home screen holds it while the scene behind it is swapped. It is read back without alpha:
        // the render leaves alpha at 0 in places, and the interface would show the live camera through it.
        // The caller destroys it.
        public static Texture2D Still(Camera like)
        {
            if (like == null) return null;
            int width = Mathf.Max(1, Screen.width), height = Mathf.Max(1, Screen.height);
            var holder = new GameObject("Still camera") { hideFlags = HideFlags.HideAndDontSave };
            var active = RenderTexture.active;
            RenderTexture target = null;
            try
            {
                var camera = holder.AddComponent<Camera>();
                camera.CopyFrom(like);
                camera.enabled = false; camera.rect = new Rect(0, 0, 1, 1);
                holder.transform.SetPositionAndRotation(like.transform.position, like.transform.rotation);
                camera.aspect = width / (float)height;
                target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
                Render(camera, target);
                RenderTexture.active = target;
                var picture = new Texture2D(width, height, TextureFormat.RGB24, false) { name = "Home still", wrapMode = TextureWrapMode.Clamp };
                picture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                picture.Apply(false, true);
                return picture;
            }
            catch (Exception error)
            {
                Debug.LogWarning("Could not hold the scene's picture: " + error.Message);
                return null;
            }
            finally
            {
                RenderTexture.active = active;
                if (target != null) RenderTexture.ReleaseTemporary(target);
                Object.Destroy(holder);
            }
        }

        internal static void Render(Camera camera, RenderTexture target)
        {
            camera.targetTexture = target;
            var request = new RenderPipeline.StandardRequest { destination = target };
            if (RenderPipeline.SupportsRenderRequest(camera, request)) RenderPipeline.SubmitRenderRequest(camera, request);
            else camera.Render();
        }

        // An image file as a texture at most maxWidth pixels wide and maxHeight high (halved step by step so photos
        // stay smooth); null when the file cannot be read. The caller destroys the texture.
        public static Texture2D Load(string path, int maxWidth, int maxHeight = int.MaxValue)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            Texture2D source = null;
            try
            {
                source = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = Path.GetFileName(path) };
                if (!source.LoadImage(File.ReadAllBytes(path), true)) { Object.Destroy(source); return null; }
                source.wrapMode = TextureWrapMode.Clamp; source.filterMode = FilterMode.Bilinear;
                float scale = Mathf.Min(1f, maxWidth / (float)source.width, maxHeight / (float)source.height);
                if (scale >= 1) { var kept = source; source = null; return kept; }
                return Shrink(source, Mathf.Max(1, Mathf.RoundToInt(source.width * scale)));
            }
            catch (Exception) { return null; }
            finally { if (source != null) Object.Destroy(source); }
        }

        // True when the picture on disk is narrower than a fresh thumbnail (or unreadable).
        public static bool IsSmall(string path)
        {
            var probe = new Texture2D(2, 2);
            try { return !probe.LoadImage(File.ReadAllBytes(path), true) || probe.width < Width; }
            catch (Exception) { return false; }
            finally { Object.Destroy(probe); }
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
