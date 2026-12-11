using System;
using System.IO;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace WorkplaceStudio.Desktop
{
    // Workplace Studio's look in one place: the colours of the spec, the timings every screen shares and the fonts.
    // Titles use Barlow Semi Condensed Bold, which ships with the app under the SIL Open Font License
    // (Resources/Fonts/OFL.txt). Running text and labels use Windows' Segoe UI and Consolas, loaded at run time.
    public static class StudioTheme
    {
        // Ground, the windows and the curtain.
        public static readonly Color Ground = Rgb(0x0d, 0x0c, 0x0a);
        // Text on plain ground.
        public static readonly Color Ink = Rgb(0xec, 0xe7, 0xdc);
        public static readonly Color Headline = Rgb(0xf6, 0xf1, 0xe8);
        // Secondary and tertiary text over the 3D scene (never grey there).
        public static readonly Color OnScene = new Color(246 / 255f, 241 / 255f, 232 / 255f, .88f);
        public static readonly Color OnScene2 = new Color(246 / 255f, 241 / 255f, 232 / 255f, .72f);
        // Only on plain ground.
        public static readonly Color Muted = Rgb(0x9b, 0x95, 0x8a);
        public static readonly Color Dim = Rgb(0x85, 0x80, 0x75);
        // The one accent: main button, selection, lines, the logo.
        public static readonly Color Amber = Rgb(0xf2, 0xa9, 0x3b);
        public static readonly Color OnAmber = Rgb(0x17, 0x13, 0x0c);

        // Seconds. Nothing in the interface changes instantly; other transitions take 0.2-0.8 s.
        public const float CameraSeconds = 2.6f;
        public const float PointHoldSeconds = 5.2f;
        public const float IrisSeconds = .7f;
        public const float PinSeconds = 1.9f;
        public const float LibrarySeconds = .6f;
        public const float FogDelaySeconds = 1.2f;
        public const float FogSeconds = 2.6f;
        public const float LayerStepSeconds = .42f;
        public const float UndoSeconds = 8f;

        public const float TopBarHeight = 56f;

        // The home headline: 7.4% of the window width, 56-118 px.
        public static float HeadlineSize(float windowWidth) => Mathf.Clamp(windowWidth * .074f, 56f, 118f);

        // Unity's text system cannot draw a named instance of a variable font (Bahnschrift Bold SemiCondensed stays
        // invisible), so the narrow bold title face ships with the app.
        const string DisplayFont = "Fonts/BarlowSemiCondensed-Bold";
        // A font asset is used only when it can draw these glyphs.
        const string Probe = "Workplace Studio";

        static FontAsset displayAsset, bodyAsset, monoAsset;
        static bool fontsLoaded, displaySyntheticBold;
        static string[] osFonts;

        // Which fonts were found; written to the player log so a screenshot can be checked against it.
        public static string FontReport { get; private set; } = "theme default";

        public static void LoadFonts()
        {
            if (fontsLoaded && displayAsset != null && bodyAsset != null) return;
            fontsLoaded = true;
            try { osFonts = Font.GetOSInstalledFontNames() ?? new string[0]; } catch (Exception) { osFonts = new string[0]; }
            string folder = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);

            var symbols = Keep(Verified(FromOs("Segoe UI Symbol"), "\u25B2\u25BE\u2713"));
            bodyAsset = Keep(Verified(FromOs("Segoe UI"), Probe));
            monoAsset = Keep(Verified(FromOs("Consolas"), Probe));
            var bold = SystemFace(string.IsNullOrEmpty(folder) ? "segoeuib.ttf" : Path.Combine(folder, "segoeuib.ttf"), "Bold");
            bool bodyBold = UseForBold(bodyAsset, bold);
            // A bold face must not fall back to the font it is the bold of: Unity drops it as a circular reference
            // and bold text turns regular.
            AddFallback(bodyAsset, symbols); AddFallback(bold, symbols);
            AddFallback(monoAsset, bodyAsset); AddFallback(monoAsset, symbols);

            // Titles: Barlow Semi Condensed Bold, else Bahnschrift with a drawn bold, else Segoe UI Bold.
            string display;
            displaySyntheticBold = false;
            if ((displayAsset = Keep(Verified(Bundled(DisplayFont), Probe))) != null) display = "Barlow Semi Condensed Bold";
            else if ((displayAsset = Keep(Verified(FromOs("Bahnschrift"), Probe))) != null) { display = "Bahnschrift (drawn bold)"; displaySyntheticBold = true; }
            else if ((displayAsset = bold) != null) display = "Segoe UI Bold";
            else { display = "theme default (bold)"; displaySyntheticBold = true; }
            if (displayAsset != bold) AddFallback(displayAsset, bodyAsset);
            AddFallback(displayAsset, symbols);

            FontReport = "display " + display + " · body " + (bodyAsset != null ? "Segoe UI" + (bodyBold ? " + Bold" : "") : "theme default") +
                " · mono " + (monoAsset != null ? "Consolas" : "theme default") + " · symbols " + (symbols != null ? "Segoe UI Symbol" : "none");
            Debug.Log("Studio fonts: " + FontReport);
        }

        // Big titles: bold and narrow.
        public static void ApplyDisplay(VisualElement element)
        {
            if (element == null) return;
            if (displayAsset != null) element.style.unityFontDefinition = FontDefinition.FromSDFFont(displayAsset);
            element.style.unityFontStyleAndWeight = displaySyntheticBold ? FontStyle.Bold : FontStyle.Normal;
        }

        // Running text. Set once on the root; every element inherits it.
        public static void ApplyBody(VisualElement element)
        {
            if (element != null && bodyAsset != null) element.style.unityFontDefinition = FontDefinition.FromSDFFont(bodyAsset);
        }

        // Labels such as "POINT 1 OF 6" and "I · FORM".
        public static void ApplyMono(VisualElement element)
        {
            if (element != null && monoAsset != null) element.style.unityFontDefinition = FontDefinition.FromSDFFont(monoAsset);
        }

        // A font file inside the app's Resources folder.
        static FontAsset Bundled(string resource)
        {
            try
            {
                var font = Resources.Load<Font>(resource);
                return font == null ? null : FontAsset.CreateFontAsset(font);
            }
            catch (Exception) { return null; }
        }

        // An installed face that Windows lists only under its family (Segoe UI Bold), read from its file and drawn
        // through the installed-font table. Unity logs "Unable to load font face for [] font asset." once while it
        // creates an asset from a file; the face loads once the file is attached.
        static FontAsset SystemFace(string file, string style)
        {
            if (!File.Exists(file)) return null;
            try
            {
                var asset = FontAsset.CreateFontAsset(file, 0, 90, 9, GlyphRenderMode.SDFAA, 1024, 1024);
                if (asset == null || asset.faceInfo.styleName != style) return null;
                asset.atlasPopulationMode = AtlasPopulationMode.DynamicOS;
                return Keep(Verified(asset, Probe));
            }
            catch (Exception) { return null; }
        }

        // An installed font by its Windows name ("Segoe UI", "Segoe UI Bold"); null when it is not installed,
        // because Unity would quietly substitute another font.
        static FontAsset FromOs(string name)
        {
            if (Array.IndexOf(osFonts, name) < 0) return null;
            try
            {
                var font = Font.CreateDynamicFontFromOSFont(name, 90);
                if (font == null) return null;
                font.hideFlags = HideFlags.DontUnloadUnusedAsset;
                return FontAsset.CreateFontAsset(font);
            }
            catch (Exception) { return null; }
        }

        static FontAsset Verified(FontAsset asset, string characters)
        {
            if (asset == null) return null;
            try { return asset.TryAddCharacters(characters) ? asset : null; }
            catch (Exception) { return null; }
        }

        // Fonts in use stay loaded for the whole session.
        static FontAsset Keep(FontAsset asset)
        {
            if (asset != null) asset.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return asset;
        }

        // Bold text uses the real bold face instead of a thickened regular one.
        static bool UseForBold(FontAsset regular, FontAsset bold)
        {
            var table = regular?.fontWeightTable;
            if (bold == null || table == null || table.Length <= 7) return false;
            table[7].regularTypeface = bold;
            return true;
        }

        // Characters a font lacks come from the next one: Segoe UI, then Segoe UI Symbol for arrows and check marks.
        static void AddFallback(FontAsset asset, FontAsset fallback)
        {
            if (asset == null || fallback == null || asset == fallback) return;
            if (asset.fallbackFontAssetTable == null) asset.fallbackFontAssetTable = new System.Collections.Generic.List<FontAsset>();
            if (!asset.fallbackFontAssetTable.Contains(fallback)) asset.fallbackFontAssetTable.Add(fallback);
        }

        static Color Rgb(int r, int g, int b) => new Color(r / 255f, g / 255f, b / 255f);
    }
}
