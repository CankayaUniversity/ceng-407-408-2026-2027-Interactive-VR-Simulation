using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WorkplaceStudio.Core;
using Object = UnityEngine.Object;
using Pose = WorkplaceStudio.Core.Pose;

namespace WorkplaceStudio.Desktop
{
    // Where the home screen looks at a scene from: what the overview looks at stands on the right, and the side behind
    // the title is as plain as the scene allows. The eye circles the subject at the overview's height; each place that
    // sees the subject is drawn very small, and the one with the calmest left side wins, near the overview on a tie.
    public static class HomeFraming
    {
        public const float SubjectX = .74f, SubjectY = .5f;
        // The part of the view the title and the buttons cover (viewport, y from the bottom).
        static readonly Rect TitleArea = new Rect(.02f, .34f, .38f, .52f);
        static readonly Rect SubjectArea = new Rect(.48f, .2f, .5f, .6f);
        // A view counts only when its subject side shows at least this share of what the overview's own shows: the
        // calmest picture of all is an empty one.
        const float SubjectShare = .6f;
        static readonly float[] Degrees = { 0, 20, -20, 40, -40, 60, -60, 85, -85, 110, -110, 140, -140, 180 };
        static readonly float[] Distances = { 1f, .75f };
        const int Width = 96, Height = 54;
        const float WallGap = .35f, MinDistance = .8f, TurnCost = .0002f;
        // Nearer than this the overview sits inside what it shows (a cockpit seat, the middle of a 360 photo): the eye stays.
        const float SeatDistance = 2.05f;

        public static Pose For(TrainingProject project, Camera like)
        {
            var overview = project?.overview;
            if (overview?.position == null || overview.target == null || like == null) return overview;
            float aspect = like.aspect > 0 ? like.aspect : 16f / 9;
            var subject = Coordinates.ToUnity(overview.target); var offset = Coordinates.ToUnity(overview.position) - subject;
            var candidates = new List<(Pose pose, float cost)>();
            foreach (float scale in Distances)
                foreach (float degrees in Degrees)
                {
                    var away = Quaternion.AngleAxis(degrees, Vector3.up) * offset * scale;
                    float distance = away.magnitude;
                    if (Physics.Raycast(subject, away / distance, out var wall, distance + WallGap)) distance = wall.distance - WallGap;
                    bool first = degrees == 0 && scale == 1f;
                    if (!first && offset.magnitude <= SeatDistance) continue;
                    if (!first && distance < Mathf.Max(MinDistance, away.magnitude * .6f)) continue;
                    var eye = first ? subject + offset : subject + away.normalized * distance;
                    var pose = CloseUpPose.Framed(new Pose { position = Coordinates.ToSource(eye), target = overview.target.ToArray(), fovDegrees = overview.fovDegrees },
                        SubjectX, SubjectY, aspect);
                    candidates.Add((pose, Mathf.Abs(degrees) * TurnCost));
                }
            if (candidates.Count == 1) return candidates[0].pose;
            var best = candidates[0].pose; float lowest = float.MaxValue, subjectDetail = 0;
            Draw(candidates.Select(c => c.pose), like, aspect, (pixels, i) =>
            {
                float detail = Busyness(pixels, SubjectArea);
                if (i == 0) subjectDetail = detail;
                else if (detail < SubjectShare * subjectDetail) return;
                float busy = Busyness(pixels, TitleArea) + candidates[i].cost;
                if (busy < lowest) { lowest = busy; best = candidates[i].pose; }
            });
            return best;
        }

        // Whether small text on this part of a Picture (viewport, y from the bottom) reads better in ink than in white.
        public static bool Bright(Color32[] pixels, Rect part)
        {
            float sum = 0; int count = 0;
            for (int y = Mathf.Max(0, Mathf.FloorToInt(part.yMin * Height)); y <= Mathf.Min(Height - 1, Mathf.FloorToInt(part.yMax * Height)); y++)
                for (int x = Mathf.Max(0, Mathf.FloorToInt(part.xMin * Width)); x <= Mathf.Min(Width - 1, Mathf.FloorToInt(part.xMax * Width)); x++, count++)
                    sum += ((Color)pixels[y * Width + x]).linear.grayscale;
            return count == 0 || sum / count > .18f;   // where black and white text have the same contrast
        }

        // How many of the small picture's pixels the title changes, seen from `pose`.
        public static int TitlePixels(Pose pose, Camera like, float aspect, Color32[] without)
        {
            int changed = 0;
            Draw(new[] { pose }, like, aspect, (pixels, _) =>
            {
                for (int i = 0; i < pixels.Length; i++) if (Step(pixels[i], without[i]) > .02f) changed++;
            }, true);
            return changed;
        }

        public static Color32[] Picture(Pose pose, Camera like, float aspect)
        {
            Color32[] picture = null;
            Draw(new[] { pose }, like, aspect, (pixels, _) => picture = pixels);
            return picture;
        }

        static void Draw(IEnumerable<Pose> poses, Camera like, float aspect, System.Action<Color32[], int> drawn, bool withTitle = false)
        {
            var holder = new GameObject("Home framing camera") { hideFlags = HideFlags.HideAndDontSave };
            var active = RenderTexture.active;
            var target = RenderTexture.GetTemporary(Width, Height, 24, RenderTextureFormat.ARGB32);
            var pixels = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            try
            {
                var camera = holder.AddComponent<Camera>();
                camera.CopyFrom(like);
                camera.enabled = false; camera.rect = new Rect(0, 0, 1, 1); camera.aspect = aspect;
                if (!withTitle) camera.cullingMask &= ~(1 << HomeTitle.Layer);
                int index = 0;
                foreach (var pose in poses)
                {
                    var eye = Coordinates.ToUnity(pose.position);
                    holder.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(Coordinates.ToUnity(pose.target) - eye, Vector3.up));
                    camera.fieldOfView = pose.fovDegrees;
                    ThumbnailCapture.Render(camera, target);
                    RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                    drawn(pixels.GetPixels32(), index++);
                }
            }
            finally
            {
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(pixels); Object.Destroy(holder);
            }
        }

        // The mean step between neighbouring pixels in a part of the view, 0 (one flat colour) to 1.
        static float Busyness(Color32[] pixels, Rect part)
        {
            int left = Mathf.RoundToInt(part.xMin * Width), right = Mathf.RoundToInt(part.xMax * Width);
            int bottom = Mathf.RoundToInt(part.yMin * Height), top = Mathf.RoundToInt(part.yMax * Height);
            float sum = 0; int count = 0;
            for (int y = bottom; y < top; y++)
                for (int x = left; x < right; x++, count++)
                    sum += Step(pixels[y * Width + x], pixels[y * Width + x + 1]) + Step(pixels[y * Width + x], pixels[(y + 1) * Width + x]);
            return sum / count;
        }

        static float Step(Color32 a, Color32 b) => (Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b)) / 765f;
    }
}
