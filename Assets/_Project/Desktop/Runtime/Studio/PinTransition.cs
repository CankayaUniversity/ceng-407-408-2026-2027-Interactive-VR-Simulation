using System;
using UnityEngine;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // The way into a scene (spec "Pin geçişi"). A pin-shaped window rises from the picture that was clicked, moves to
    // the middle of the window (70 to 220 px) and then grows until it covers everything: 1.9 s in all. The picture
    // inside stays put on the screen, so the pin is a window onto the scene's overview. Once it is full and the scene
    // is ready, `done` swaps the screens behind it and the cover fades (0.5 s) onto the live scene. A slow load keeps
    // the pin full with the scene's name in the middle. With reduce motion the cover only cross-fades (0.5 s each way).
    public sealed class PinTransition
    {
        public const float Seconds = 1.9f, FadeSeconds = .5f, FromSize = 70, MiddleSize = 220;
        // The part of the 1.9 s spent rising to the middle; the rest is spent growing.
        const float Turn = .45f;
        // A renderer that clips rotated elements badly would show the picture's corners outside the pin: the pin
        // then becomes a circle, which needs no rotation.
        public static bool Circle;

        readonly VisualElement overlay, layer, window, picture;
        readonly Label title;
        readonly Rect from;
        readonly Func<bool> sceneReady;
        readonly Action done;
        readonly bool crossFade;
        readonly IVisualElementScheduledItem tick;
        readonly float startedAt;
        float fullAt = -1, fadeAt = -1;

        public bool Running => layer.parent != null;

        public static PinTransition Play(VisualElement overlay, Rect from, Texture thumbnail, string title, Func<bool> sceneReady, Action done, bool crossFade = false)
            => new PinTransition(overlay, from, thumbnail, title, sceneReady, done, crossFade);

        PinTransition(VisualElement overlay, Rect from, Texture thumbnail, string title, Func<bool> sceneReady, Action done, bool crossFade)
        {
            this.overlay = overlay ?? throw new ArgumentNullException(nameof(overlay));
            this.from = from; this.sceneReady = sceneReady; this.done = done; this.crossFade = crossFade;
            // The layer covers the window and takes the clicks until the scene shows.
            layer = new VisualElement { name = "pin-layer", pickingMode = PickingMode.Position };
            layer.AddToClassList("pin-layer");
            window = Box("pin-window"); layer.Add(window);
            picture = Box("pin-picture"); window.Add(picture);
            picture.style.transformOrigin = new TransformOrigin(new Length(0), new Length(0), 0);
            if (thumbnail != null)
            {
                var image = new Image { image = thumbnail, scaleMode = ScaleMode.ScaleAndCrop, pickingMode = PickingMode.Ignore };
                image.AddToClassList("pin-image"); picture.Add(image);
            }
            this.title = new Label(title ?? "") { pickingMode = PickingMode.Ignore };
            this.title.AddToClassList("pin-title");
            StudioTheme.ApplyDisplay(this.title);
            picture.Add(this.title);
            if (crossFade) layer.style.opacity = 0;
            overlay.Add(layer);
            startedAt = Time.unscaledTime;
            Animate();
            tick = layer.schedule.Execute(Animate).Every(0);
        }

        // Takes the cover away at once, without calling done.
        public void Stop()
        {
            tick?.Pause();
            layer.RemoveFromHierarchy();
        }

        void Animate()
        {
            if (layer.parent == null) { tick?.Pause(); return; }
            float width = overlay.layout.width, height = overlay.layout.height;
            if (!(width > 0) || !(height > 0)) return;
            float now = Time.unscaledTime;
            float t = (now - startedAt) / (crossFade ? FadeSeconds : Seconds);
            picture.style.width = width; picture.style.height = height;
            title.style.width = width; title.style.top = Mathf.Round(height / 2 - 24);
            if (crossFade) Cover(width, height, t);
            else Grow(width, height, t);
            if (t < 1) return;
            if (fadeAt < 0)
            {
                if (fullAt < 0) fullAt = now;
                // Still loading: the name stays in the middle.
                if (!Ready()) { title.style.opacity = Mathf.Clamp01((now - fullAt) / .3f); return; }
                fadeAt = now;
                layer.pickingMode = PickingMode.Ignore;
                try { done?.Invoke(); }
                catch (Exception error) { Debug.LogException(error); }
            }
            float f = Mathf.Clamp01((now - fadeAt) / FadeSeconds);
            layer.style.opacity = 1 - Easing.Arrive(f);
            if (f >= 1) Stop();
        }

        // Rises to the middle on the camera curve, then grows on t³ until its round head covers the window's corners.
        void Grow(float width, float height, float t)
        {
            var middle = new Vector2(width / 2, height / 2);
            var start = Start(width, height);
            float size; Vector2 at;
            if (t < Turn)
            {
                float k = Easing.Camera(t / Turn);
                size = Mathf.Lerp(FromSize, MiddleSize, k); at = Vector2.Lerp(start, middle, k);
            }
            else
            {
                float k = Mathf.Clamp01((t - Turn) / (1 - Turn));
                size = Mathf.Lerp(MiddleSize, Mathf.Sqrt(width * width + height * height) * 1.04f, k * k * k); at = middle;
            }
            Place(at, size);
            if (fadeAt < 0 && fullAt < 0) title.style.opacity = Mathf.Min(Mathf.Clamp01((t - .3f) / .1f), Mathf.Clamp01(1 - (t - .75f) * 6));
        }

        void Cover(float width, float height, float t)
        {
            window.style.left = 0; window.style.top = 0; window.style.width = width; window.style.height = height;
            window.style.rotate = new Rotate(0); picture.style.rotate = new Rotate(0);
            picture.style.left = 0; picture.style.top = 0;
            if (fadeAt < 0) layer.style.opacity = Mathf.Clamp01(t);
        }

        // A square of the given size centred on `at`, three corners round and the bottom right one sharp, turned 45°
        // so the sharp corner points down. The picture is turned and moved back by the same amount, so it stays where
        // it is on the screen and only the window over it moves.
        void Place(Vector2 at, float size)
        {
            float half = size / 2, angle = Circle ? 0 : 45;
            window.style.left = at.x - half; window.style.top = at.y - half;
            window.style.width = size; window.style.height = size;
            window.style.borderTopLeftRadius = half; window.style.borderTopRightRadius = half; window.style.borderBottomLeftRadius = half;
            window.style.borderBottomRightRadius = Circle ? half : 0;
            window.style.rotate = new Rotate(angle);
            var back = Quaternion.AngleAxis(-angle, Vector3.forward) * new Vector3(at.x, at.y, 0);
            picture.style.left = half - back.x; picture.style.top = half - back.y;
            picture.style.rotate = new Rotate(-angle);
        }

        // The middle of the picture that was clicked, in the overlay's coordinates; the window's middle without one.
        Vector2 Start(float width, float height)
        {
            if (from.width > 0 && from.height > 0 && !float.IsNaN(from.x) && !float.IsNaN(from.y))
            {
                var local = overlay.WorldToLocal(from.center);
                if (!float.IsNaN(local.x) && !float.IsNaN(local.y)) return local;
            }
            return new Vector2(width / 2, height / 2);
        }

        bool Ready()
        {
            try { return sceneReady == null || sceneReady(); }
            catch (Exception error) { Debug.LogException(error); return true; }
        }

        static VisualElement Box(string className)
        {
            var box = new VisualElement { pickingMode = PickingMode.Ignore };
            box.AddToClassList(className); return box;
        }
    }
}
