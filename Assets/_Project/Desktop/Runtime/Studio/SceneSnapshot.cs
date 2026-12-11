using System;
using System.Collections;
using System.Diagnostics;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace WorkplaceStudio.Desktop
{
    // The frosted glass behind a point card (spec "Teknik notlar"): the screen at the end of the frame, shrunk by half
    // four times (1/2, 1/4, 1/8, 1/16) so the last copy, stretched back over the window, is a soft blur. Taking and
    // shrinking it is timed: past 1 ms it is switched off for the rest of the session and cards keep a plain fill.
    // The caller owns the picture (Release and Destroy). Batch runs have no screen to take: they get none.
    public static class SceneSnapshot
    {
        const double BudgetMilliseconds = 1;
        public static bool Off { get; private set; }

        public static void CaptureBlurred(MonoBehaviour runner, Action<RenderTexture> done)
        {
            if (Off || Application.isBatchMode || runner == null || !runner.isActiveAndEnabled) { done?.Invoke(null); return; }
            runner.StartCoroutine(Capture(done));
        }

        public static void Release(Texture picture)
        {
            if (picture is RenderTexture texture) { texture.Release(); UnityEngine.Object.Destroy(texture); }
        }

        static IEnumerator Capture(Action<RenderTexture> done)
        {
            yield return new WaitForEndOfFrame();
            RenderTexture result = null, screen = null;
            // Blit makes its target the active one: the screen's own target comes back at the end, so nothing drawn or
            // read later this frame (a screenshot, say) lands in the small copy.
            var active = RenderTexture.active;
            var watch = Stopwatch.StartNew();
            try
            {
                int width = Mathf.Max(16, Screen.width), height = Mathf.Max(16, Screen.height);
                screen = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32);
                ScreenCapture.CaptureScreenshotIntoRenderTexture(screen);
                RenderTexture from = screen;
                for (int step = 0; step < 4; step++)
                {
                    width = Mathf.Max(1, width / 2); height = Mathf.Max(1, height / 2);
                    var next = step == 3 ? new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32) { name = "Point card frost" } : RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32);
                    next.filterMode = FilterMode.Bilinear; next.wrapMode = TextureWrapMode.Clamp;
                    // The screenshot comes upside down where textures start at the top (Direct3D): the first copy turns it.
                    if (step == 0 && SystemInfo.graphicsUVStartsAtTop) Graphics.Blit(from, next, new Vector2(1, -1), new Vector2(0, 1));
                    else Graphics.Blit(from, next);
                    if (from != screen) RenderTexture.ReleaseTemporary(from);
                    from = next;
                }
                result = from;
            }
            catch (Exception error) { Debug.LogWarning("Could not take the scene for the point card: " + error.Message); }
            finally
            {
                RenderTexture.active = active;
                if (screen != null) RenderTexture.ReleaseTemporary(screen);
            }
            watch.Stop();
            if (watch.Elapsed.TotalMilliseconds > BudgetMilliseconds)
            {
                Off = true;
                Debug.Log("Point card blur off: taking the scene took " + watch.Elapsed.TotalMilliseconds.ToString("0.00") + " ms");
            }
            done?.Invoke(result);
        }
    }
}
