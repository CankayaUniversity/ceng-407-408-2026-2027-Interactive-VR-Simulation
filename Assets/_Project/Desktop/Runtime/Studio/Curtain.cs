using UnityEngine;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // The curtain between the live scene and the home text (spec: legibility rule A): ground colour that darkens
    // the left, the bottom and the top of the window. USS has no gradients, so it is a small texture stretched
    // over the window with bilinear filtering.
    public sealed class Curtain : Image
    {
        const int Width = 320, Height = 180;
        static Texture2D shade;

        public Curtain()
        {
            AddToClassList("home-curtain");
            pickingMode = PickingMode.Ignore;
            scaleMode = ScaleMode.StretchToFill;
            image = Shade();
        }

        // Frees the shared texture when the app closes (the Editor keeps native objects across play sessions).
        public static void Release()
        {
            if (shade != null) Object.Destroy(shade);
            shade = null;
        }

        static Texture2D Shade()
        {
            if (shade != null) return shade;
            var ground = (Color32)StudioTheme.Ground;
            bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
            var pixels = new Color32[Width * Height];
            for (int row = 0; row < Height; row++)
            {
                // Texture rows start at the bottom; CurtainShade measures y from the top.
                float y = 1f - (row + .5f) / Height;
                for (int column = 0; column < Width; column++)
                {
                    float alpha = CurtainShade.Alpha((column + .5f) / Width, y);
                    // In linear colour space blending happens in linear light; this keeps the darkness of the spec's
                    // values, which describe blending in sRGB like the prototype.
                    if (linear) alpha = 1f - Mathf.Pow(1f - alpha, 2.2f);
                    pixels[row * Width + column] = new Color32(ground.r, ground.g, ground.b, (byte)Mathf.RoundToInt(Mathf.Clamp01(alpha) * 255));
                }
            }
            shade = new Texture2D(Width, Height, TextureFormat.RGBA32, false) { name = "Studio curtain", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
            shade.SetPixels32(pixels);
            shade.Apply(false, true);
            return shade;
        }
    }
}
