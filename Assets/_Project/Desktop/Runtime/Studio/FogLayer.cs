using System;
using UnityEngine;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // The opening fog (spec "Açılış"): two layers of Perlin clouds that sway slowly in opposite directions while the
    // scene behind the home screen loads, then part upwards in 2.6 s. With reduce motion the fog only fades (0.4 s).
    public sealed class FogLayer : VisualElement
    {
        const int Size = 256;
        const float Drift = 4f;   // percent of a layer's size
        static Texture2D backTexture, frontTexture;
        static bool textureDark;
        readonly Image back, front;
        readonly IVisualElementScheduledItem tick;
        readonly float shownAt;
        float partAt = -1;
        bool quiet;

        public event Action Gone;
        public bool Parting => partAt >= 0;
        public float Age => Time.unscaledTime - shownAt;

        public FogLayer()
        {
            AddToClassList("home-fog");
            pickingMode = PickingMode.Ignore;
            back = Layer(BackTexture()); front = Layer(FrontTexture());
            shownAt = Time.unscaledTime;
            RegisterCallback<AttachToPanelEvent>(_ => { StudioTheme.Changed += OnThemeChanged; if (textureDark != StudioTheme.Dark) OnThemeChanged(); });
            RegisterCallback<DetachFromPanelEvent>(_ => StudioTheme.Changed -= OnThemeChanged);
            Animate();
            tick = schedule.Execute(Animate).Every(16);
        }

        void OnThemeChanged()
        {
            Release();
            if (back != null) back.image = BackTexture();
            if (front != null) front.image = FrontTexture();
        }

        // Starts parting the fog; quietly is the short fade used with reduce motion.
        public void Part(bool quietly)
        {
            if (Parting) return;
            quiet = quietly; partAt = Time.unscaledTime;
        }

        Image Layer(Texture2D texture)
        {
            var layer = new Image { image = texture, scaleMode = ScaleMode.StretchToFill, pickingMode = PickingMode.Ignore };
            layer.AddToClassList("home-fog-layer");
            Add(layer); return layer;
        }

        void Animate()
        {
            float now = Time.unscaledTime;
            float t = now - shownAt;
            // A sway rather than a steady slide, so the layers' edges (20% outside the window) never show.
            float x = Drift * Mathf.Sin(t * .16f), y = Drift * .4f * Mathf.Sin(t * .11f + 1f);
            if (!Parting) { Place(back, x, y, 1, 1); Place(front, -x, -y, 1, 1); return; }
            float since = now - partAt;
            if (quiet)
            {
                style.opacity = 1 - Mathf.Clamp01(since / .4f);
                if (since >= .4f) Finish();
                return;
            }
            // The fog rises on the camera curve and fades on the arrival curve; the front layer starts 0.25 s later
            // and travels further.
            float seconds = StudioTheme.FogSeconds;
            float a = Mathf.Clamp01(since / seconds), b = Mathf.Clamp01((since - .25f) / seconds);
            float fadeA = Mathf.Clamp01(since / (seconds - .4f)), fadeB = Mathf.Clamp01((since - .25f) / (seconds - .4f));
            Place(back, x, y - 70 * Easing.Camera(a), 1 + .4f * Easing.Camera(a), 1 - Easing.Arrive(fadeA));
            Place(front, -x, -y - 110 * Easing.Camera(b), 1 + .6f * Easing.Camera(b), 1 - Easing.Arrive(fadeB));
            if (b >= 1) Finish();
        }

        static void Place(VisualElement layer, float x, float y, float scale, float opacity)
        {
            layer.style.translate = new Translate(Length.Percent(x), Length.Percent(y));
            layer.style.scale = new Scale(new Vector2(scale, scale));
            layer.style.opacity = opacity;
        }

        void Finish()
        {
            tick.Pause();
            RemoveFromHierarchy();
            Gone?.Invoke();
        }

        // Frees the shared cloud textures when the app closes (the Editor keeps native objects across play sessions).
        public static void Release()
        {
            if (backTexture != null) UnityEngine.Object.Destroy(backTexture);
            if (frontTexture != null) UnityEngine.Object.Destroy(frontTexture);
            backTexture = frontTexture = null;
        }

        // Back layer: the opaque body of the fog from Page and Text3; front layer: thin mist clouds.
        static Texture2D BackTexture()
        {
            if (backTexture != null && textureDark != StudioTheme.Dark) Release();
            if (backTexture != null) return backTexture;
            textureDark = StudioTheme.Dark;
            var ground = Color.Lerp(StudioTheme.Page, StudioTheme.Text3, .22f);
            var cloud = StudioTheme.Dark ? Color.Lerp(StudioTheme.Page, StudioTheme.Text3, .55f) : StudioTheme.Page;
            return backTexture = Clouds(3.1f, ground, cloud, 1.7f, -.38f, opaque: true);
        }
        static Texture2D FrontTexture()
        {
            if (frontTexture != null && textureDark != StudioTheme.Dark) Release();
            if (frontTexture != null) return frontTexture;
            textureDark = StudioTheme.Dark;
            var cloud = StudioTheme.Dark ? Color.Lerp(StudioTheme.Page, StudioTheme.Text3, .75f) : Color.Lerp(StudioTheme.Page, StudioTheme.Text3, .08f);
            return frontTexture = Clouds(11.7f, cloud, cloud, 1.9f, -.62f, opaque: false);
        }

        static Texture2D Clouds(float seed, Color ground, Color cloud, float gain, float offset, bool opaque)
        {
            var pixels = new Color32[Size * Size];
            for (int row = 0; row < Size; row++)
                for (int column = 0; column < Size; column++)
                {
                    float alpha = Mathf.Clamp01(gain * Noise(column / (float)Size, row / (float)Size, seed) + offset);
                    var colour = opaque ? Color.Lerp(ground, cloud, alpha) : new Color(cloud.r, cloud.g, cloud.b, alpha);
                    if (opaque) colour.a = 1;
                    pixels[row * Size + column] = colour;
                }
            var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false)
            { name = "Studio fog", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        // Four octaves of Perlin noise, about 0..1.
        static float Noise(float x, float y, float seed)
        {
            float sum = 0, amplitude = .5f, frequency = 3f, total = 0;
            for (int octave = 0; octave < 4; octave++)
            {
                sum += amplitude * Mathf.PerlinNoise(x * frequency + seed * 7.3f, y * frequency + seed * 3.1f);
                total += amplitude; amplitude *= .5f; frequency *= 2f;
            }
            return sum / total;
        }
    }
}
