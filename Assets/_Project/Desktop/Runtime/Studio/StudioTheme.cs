using System;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // Dryrun's look in one place: light and dark theme colours, the timings every screen shares and the fonts.
    // Body and display text use Inter (SIL Open Font License, Resources/Fonts/OFL.txt): Regular 400 for running text,
    // Medium 500 wherever USS says bold, SemiBold 600 for the wordmark only. Windows' Segoe UI and Segoe UI Symbol
    // are the fallbacks; labels use Consolas.
    public static class StudioTheme
    {
        static readonly Color DarkDeepest = Rgb(0x07, 0x08, 0x0d), LightDeepest = Rgb(0xec, 0xef, 0xf4);
        static readonly Color DarkPage = Rgb(0x0b, 0x0d, 0x14), LightPage = Rgb(0xf5, 0xf7, 0xfa);
        static readonly Color DarkCard = Rgb(0x11, 0x14, 0x1c), LightCard = Rgb(0xff, 0xff, 0xff);
        static readonly Color DarkRaised = Rgb(0x1a, 0x1e, 0x28), LightRaised = Rgb(0xec, 0xef, 0xf4);
        static readonly Color DarkText = Rgb(0xee, 0xf0, 0xf5), LightText = Rgb(0x11, 0x18, 0x27);
        static readonly Color DarkText2 = Rgb(0xa3, 0xa9, 0xb8), LightText2 = Rgb(0x4b, 0x55, 0x65);
        static readonly Color DarkText3 = Rgb(0x7a, 0x82, 0x96), LightText3 = Rgb(0x63, 0x6c, 0x80);
        static readonly Color DarkAccent = Rgb(0x2f, 0xb5, 0xa3), LightAccent = Rgb(0x0f, 0x76, 0x6e);
        static readonly Color DarkOnAccent = Rgb(0x0f, 0x0f, 0x10), LightOnAccent = Rgb(0xff, 0xff, 0xff);

        public static Color Deepest => Dark ? DarkDeepest : LightDeepest;
        public static Color Page => Dark ? DarkPage : LightPage;
        public static Color Card => Dark ? DarkCard : LightCard;
        public static Color Raised => Dark ? DarkRaised : LightRaised;
        public static Color Text => Dark ? DarkText : LightText;
        public static Color Text2 => Dark ? DarkText2 : LightText2;
        public static Color Text3 => Dark ? DarkText3 : LightText3;
        public static Color Accent => Dark ? DarkAccent : LightAccent;
        public static Color OnAccent => Dark ? DarkOnAccent : LightOnAccent;
        // White-ish text over the 3D scene; a scrim exception that stays the same in both themes.
        public static readonly Color OnScene = new Color(238 / 255f, 240 / 255f, 245 / 255f, .88f);
        public static readonly Color OnScene2 = new Color(238 / 255f, 240 / 255f, 245 / 255f, .72f);

        public static bool Dark { get; private set; } = true;
        public static event Action Changed;
        static VisualElement themedRoot;
        static bool applied;

        public static void Apply(VisualElement root, bool dark)
        {
            if (root != null)
            {
                themedRoot = root;
                root.EnableInClassList("theme-dark", dark);
                root.EnableInClassList("theme-light", !dark);
            }
            bool changed = !applied || Dark != dark;
            Dark = dark;
            applied = true;
            if (changed) Changed?.Invoke();
        }

        public static void Toggle() => Apply(themedRoot, !Dark);

        public static bool StartupDark(StudioSettings settings)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++)
            {
                if (args[i] != "--theme") continue;
                if (string.Equals(args[i + 1], "light", StringComparison.OrdinalIgnoreCase)) return false;
                if (string.Equals(args[i + 1], "dark", StringComparison.OrdinalIgnoreCase)) return true;
            }
            return (settings ?? new StudioSettings()).IsDark(WindowsUsesLightTheme());
        }

        public static bool WindowsUsesLightTheme()
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            try
            {
                uint size = sizeof(uint);
                int status = RegGetValue(new IntPtr(unchecked((int)0x80000001)),
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme",
                    0x00000010u, out _, out uint value, ref size);
                return status == 0 && value == 1;
            }
            catch (Exception) { return false; }
#else
            return false;
#endif
        }

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, EntryPoint = "RegGetValueW", ExactSpelling = true)]
        static extern int RegGetValue(IntPtr key, string subKey, string value, uint flags, out uint type, out uint data, ref uint size);
#endif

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

        // Fixed 56 px display size for the home headline.
        public static float HeadlineSize(float windowWidth) => 56f;

        const string BodyFont = "Fonts/Inter";
        // A font asset is used only when it can draw these glyphs.
        const string Probe = "Dryrun";

        static FontAsset displayAsset, bodyAsset, monoAsset, wordmarkAsset;
        static bool fontsLoaded, displaySyntheticBold;
        static string[] osFonts;

        // Which fonts were found; written to the player log so a screenshot can be checked against it.
        public static string FontReport { get; private set; } = "theme default";

        public static void LoadFonts()
        {
            if (fontsLoaded && displayAsset != null && bodyAsset != null) return;
            fontsLoaded = true;
            try { osFonts = Font.GetOSInstalledFontNames() ?? new string[0]; } catch (Exception) { osFonts = new string[0]; }

            var symbols = Keep(Verified(FromOs("Segoe UI Symbol"), "\u25B2\u25BE\u2713"));
            var segoe = Keep(Verified(FromOs("Segoe UI"), Probe));
            monoAsset = Keep(Verified(FromOs("Consolas"), Probe));

            var inter = Keep(Verified(Bundled(BodyFont), Probe));
            var medium = Keep(Verified(Bundled(BodyFont + "-Medium"), Probe));
            wordmarkAsset = Keep(Verified(Bundled(BodyFont + "-SemiBold"), Probe));
            string display, body;
            displaySyntheticBold = false;
            if (inter != null)
            {
                bodyAsset = displayAsset = inter;
                // The Medium face is what bold text uses; it must not fall back to Regular (a circular reference).
                body = "Inter" + (UseForBold(inter, medium) ? " + Medium" : "") + (wordmarkAsset != null ? " + SemiBold" : "");
                display = "Inter";
                AddFallback(inter, segoe); AddFallback(inter, symbols);
                AddFallback(medium, segoe); AddFallback(medium, symbols);
                AddFallback(wordmarkAsset, segoe); AddFallback(wordmarkAsset, symbols);
            }
            else
            {
                string folder = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
                var bold = SystemFace(string.IsNullOrEmpty(folder) ? "segoeuib.ttf" : Path.Combine(folder, "segoeuib.ttf"), "Bold");
                bodyAsset = segoe;
                bool bodyBold = UseForBold(bodyAsset, bold);
                body = bodyAsset != null ? "Segoe UI" + (bodyBold ? " + Bold" : "") : "theme default";
                // A bold face must not fall back to the font it is the bold of: Unity drops it as a circular reference
                // and bold text turns regular.
                AddFallback(bodyAsset, symbols); AddFallback(bold, symbols);
                if ((displayAsset = bold) != null) display = "Segoe UI Bold";
                else if ((displayAsset = segoe) != null) { display = "Segoe UI (drawn bold)"; displaySyntheticBold = true; }
                else { display = "theme default (bold)"; displaySyntheticBold = true; }
                if (displayAsset != bold) AddFallback(displayAsset, bodyAsset);
                AddFallback(displayAsset, symbols);
            }
            AddFallback(monoAsset, bodyAsset); AddFallback(monoAsset, symbols);

            FontReport = "display " + display + " · body " + body +
                " · mono " + (monoAsset != null ? "Consolas" : "theme default") + " · symbols " + (symbols != null ? "Segoe UI Symbol" : "none");
            Debug.Log("Studio fonts: " + FontReport);
        }

        // The "Dryrun" wordmark: Inter SemiBold (the one 600 in the design), else the display face.
        public static void ApplyWordmark(VisualElement element)
        {
            if (element == null) return;
            if (wordmarkAsset == null) { ApplyDisplay(element); return; }
            element.style.unityFontDefinition = FontDefinition.FromSDFFont(wordmarkAsset);
            element.style.unityFontStyleAndWeight = FontStyle.Normal;
        }

        // Display titles: Inter (bold text draws Medium), or Segoe UI Bold when Inter is missing.
        public static void ApplyDisplay(VisualElement element)
        {
            if (element == null) return;
            if (displayAsset != null) element.style.unityFontDefinition = FontDefinition.FromSDFFont(displayAsset);
            if (displaySyntheticBold) element.style.unityFontStyleAndWeight = FontStyle.Bold;
            else if (displayAsset != bodyAsset) element.style.unityFontStyleAndWeight = FontStyle.Normal;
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
