using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;
using Object = UnityEngine.Object;

namespace WorkplaceStudio.Desktop
{
    // The home screen (spec "Ana sayfa"): the live scene behind the curtain, the headline block on the left and the
    // scene strip at the bottom; the fog covers the scene while it loads. The scene itself is the host's: the home
    // screen only asks it to enter one.
    public sealed class HomeScreen
    {
        public const int StripLength = 8;
        const float ItemGap = 18;
        // Space kept between the headline block and the strip, and the smallest headline in a very small window.
        const float HeroGap = 32, MinHeadline = 40;
        // The texture width kept for a thumbnail and for the small source photo circle (twice its size); the strip's
        // build layers keep at most 512 px on their long side.
        const int ThumbnailWidth = ThumbnailCapture.Width, PhotoWidth = 96, LayerSide = 512;
        static readonly string[] Roman = { "I", "II", "III", "IV", "V", "VI", "VII" };

        readonly IStudioHost host;
        readonly VisualElement screen, hero, secondMask, strip, row;
        readonly Label[] lines;
        readonly Button newScene, continueButton;
        readonly Image continueThumb;
        readonly Label continueScene;
        readonly List<FilmstripItem> items = new List<FilmstripItem>();
        readonly Dictionary<string, (DateTime Stamp, Texture2D Texture)> textures = new Dictionary<string, (DateTime, Texture2D)>();
        readonly IVisualElementScheduledItem jobTick;
        FogLayer fog;
        // The last picture of the scene behind the home screen, held while another scene loads in its place.
        Texture2D still;
        Image stillImage;
        SceneEntry continueEntry;
        float headlineSize;
        bool opened;

        public bool Visible { get; private set; }
        public bool FogGone => fog == null;

        public HomeScreen(IStudioHost host)
        {
            this.host = host ?? throw new ArgumentNullException(nameof(host));
            screen = Box("home-screen");
            screen.style.display = DisplayStyle.None;
            screen.Add(new Curtain());

            // The headline block: two lines that rise from under their masks, the motto and the two actions.
            hero = Box("home-hero"); screen.Add(hero);
            var firstMask = Box("headline-mask"); hero.Add(firstMask);
            secondMask = Box("headline-mask"); secondMask.AddToClassList("headline-mask--second"); hero.Add(secondMask);
            lines = new[] { Headline("Out of the frame,", firstMask), Headline("into the scene.", secondMask) };
            hero.Add(Text("Photograph any workplace. Walk into it. Train in it.", "home-motto"));
            var actions = Box("home-actions"); hero.Add(actions);
            newScene = new Button(() => { if (Visible) host.ShowJobScreen(); }) { name = "home-new", text = "New scene from photo" };
            newScene.AddToClassList("home-new"); actions.Add(newScene);
            continueButton = new Button(Continue) { name = "home-continue" };
            continueButton.AddToClassList("home-continue"); actions.Add(continueButton);
            continueThumb = new Image { scaleMode = ScaleMode.ScaleAndCrop, pickingMode = PickingMode.Ignore };
            continueThumb.AddToClassList("home-continue-thumb"); continueButton.Add(continueThumb);
            var continueText = Box("home-continue-text"); continueButton.Add(continueText);
            var continueLine = Box("home-continue-line"); continueText.Add(continueLine);
            continueLine.Add(Text("Continue", "home-continue-label"));
            continueLine.Add(Text("→", "home-continue-arrow"));
            continueScene = Text("", "home-continue-scene"); continueText.Add(continueScene);

            // The strip: the last eight scenes, ending at Piko's column.
            strip = Box("home-strip"); screen.Add(strip);
            var head = Box("home-strip-head"); strip.Add(head);
            var title = Text("Scenes", "home-strip-title"); StudioTheme.ApplyDisplay(title); head.Add(title);
            head.Add(Text("hover to see the photo it came from", "home-strip-hint"));
            // The full library comes with the Scenes window; until then the link stays hidden.
            var all = new Button(() => { if (Visible) host.GoHome(true); }) { name = "strip-all", text = "All scenes ↑" };
            all.AddToClassList("strip-all"); all.style.display = DisplayStyle.None; head.Add(all);
            row = Box("home-strip-row"); strip.Add(row);

            screen.RegisterCallback<GeometryChangedEvent>(_ => Layout());
            lines[0].RegisterCallback<GeometryChangedEvent>(_ => Layout());
            hero.RegisterCallback<GeometryChangedEvent>(_ => Layout());
            strip.RegisterCallback<GeometryChangedEvent>(_ => Layout());
            row.RegisterCallback<GeometryChangedEvent>(_ => FitStrip());
            host.Shell.Home.Add(screen);
            jobTick = screen.schedule.Execute(UpdateJob).Every(500);
            jobTick.Pause();
        }

        public void Show(bool openLibrary)
        {
            RemoveStill();
            host.Root.AddToClassList("studio--home");
            screen.RemoveFromClassList("home-screen--leaving");
            screen.style.display = DisplayStyle.Flex;
            Visible = true;
            // Reduce motion: the headline and the strip appear without moving.
            screen.EnableInClassList("home-screen--still", host.Settings?.reduceMotion == true);
            Refresh();
            jobTick.Resume();
            if (opened) { Rise(); return; }
            // The opening: the top bar, the headline block and the strip appear over the fog after about a second.
            opened = true;
            host.Shell.TopBar.AddToClassList("studio-topbar--waiting");
            screen.schedule.Execute(() =>
            {
                host.Shell.TopBar.RemoveFromClassList("studio-topbar--waiting");
                if (Visible) Rise();
            }).ExecuteLater(1000);
        }

        // Leaving: a short fade (0.4 s), or at once when another screen replaces the home screen.
        public void Hide(bool immediately)
        {
            if (!Visible && !immediately) return;
            Visible = false;
            host.Root.RemoveFromClassList("studio--home");
            host.Shell.TopBar.RemoveFromClassList("studio-topbar--waiting");
            jobTick.Pause();
            if (immediately) { screen.style.display = DisplayStyle.None; RemoveStill(); return; }
            screen.AddToClassList("home-screen--leaving");
            screen.schedule.Execute(() =>
            {
                if (Visible) return;
                screen.style.display = DisplayStyle.None; RemoveStill();
            }).ExecuteLater(420);
        }

        // Rebuilds the strip and the Continue line from the host's scenes.
        public void Refresh()
        {
            var scenes = host.Scenes ?? new SceneEntry[0];
            var used = new HashSet<string>();
            var current = host.Backdrop?.Key;
            row.Clear(); items.Clear();
            foreach (var entry in scenes.Take(StripLength))
            {
                var item = new FilmstripItem(entry, Thumbnail(entry, used), Photo(entry, used), current != null && SceneKeys.Same(entry.Key, current), Open, LayerImage);
                row.Add(item); items.Add(item);
            }
            continueEntry = scenes.Where(s => s.LastOpenedUtc != null && s.Problem == null).OrderByDescending(s => s.LastOpenedUtc).FirstOrDefault();
            continueButton.style.display = continueEntry != null ? DisplayStyle.Flex : DisplayStyle.None;
            if (continueEntry != null)
            {
                continueScene.text = continueEntry.Title + " · " + continueEntry.Areas + (continueEntry.Areas == 1 ? " area" : " areas");
                continueThumb.image = Thumbnail(continueEntry, used);
                continueThumb.style.display = continueThumb.image != null ? DisplayStyle.Flex : DisplayStyle.None;
            }
            foreach (var key in textures.Keys.Where(k => !used.Contains(k)).ToList())
            {
                if (textures[key].Texture != null) Object.Destroy(textures[key].Texture);
                textures.Remove(key);
            }
            FitStrip();
            UpdateJob();
        }

        // The fog covers the scene while it loads.
        public void ShowFog()
        {
            if (fog != null && !fog.Parting) return;
            fog?.RemoveFromHierarchy();
            var shown = new FogLayer();
            shown.Gone += () => { if (fog == shown) fog = null; };
            fog = shown; screen.Insert(stillImage != null ? 1 : 0, shown);
        }

        // Another scene loads where the home screen's scene was: the screen keeps its last picture until it goes.
        public void ShowStill(Texture2D picture)
        {
            RemoveStill();
            if (picture == null) return;
            still = picture;
            stillImage = new Image { image = picture, scaleMode = ScaleMode.StretchToFill, pickingMode = PickingMode.Ignore };
            stillImage.AddToClassList("home-still");
            screen.Insert(0, stillImage);
        }

        // The picture the pin into a scene shows: its thumbnail, else the photo it was made from.
        public Texture Picture(SceneEntry entry)
        {
            if (entry == null) return null;
            var used = new HashSet<string>();
            return Thumbnail(entry, used) ?? (entry.SourcePhoto != null ? Cached(entry.SourcePhoto, ThumbnailWidth, used) : null);
        }

        // The scene is ready, or none could be opened: the fog parts once it has been up for 1.2 s.
        public void ClearFog()
        {
            var current = fog;
            if (current == null || current.Parting) return;
            float wait = Mathf.Max(0, StudioTheme.FogDelaySeconds - current.Age);
            screen.schedule.Execute(() => { if (fog == current) current.Part(host.Settings?.reduceMotion == true); }).ExecuteLater((long)(wait * 1000));
        }

        // Back to a scene that is already loaded: no fog.
        public void RemoveFog()
        {
            fog?.RemoveFromHierarchy();
            fog = null;
        }

        public void Dispose()
        {
            jobTick.Pause();
            RemoveStill();
            foreach (var cached in textures.Values) if (cached.Texture != null) Object.Destroy(cached.Texture);
            textures.Clear();
        }

        // "Building · III Material" while an Atelier job runs, "Building · 40%" for a Fast job.
        public static string NewSceneText(SceneJob job)
        {
            if (job == null || job.Finished) return "New scene from photo";
            if (job.Mode == "fast") return "Building · " + Mathf.RoundToInt((float)job.Progress * 100) + "%";
            int stage = job.LatestStage;
            return stage >= 1 && stage <= Roman.Length ? "Building · " + Roman[stage - 1] + " " + SceneEngine.StageNames[stage - 1] : "Building · reading the photo";
        }

        // The pin rises from the item's picture, or from the Continue thumbnail.
        void Open(FilmstripItem item)
        {
            if (Visible) Forget(host.EnterScene(item.Entry, EnterMode.Open, item.Frame));
        }

        void Continue()
        {
            if (!Visible || continueEntry == null) return;
            var from = continueThumb.resolvedStyle.display != DisplayStyle.None ? continueThumb : (VisualElement)continueButton;
            Forget(host.EnterScene(continueEntry, EnterMode.Open, from));
        }

        void RemoveStill()
        {
            stillImage?.RemoveFromHierarchy(); stillImage = null;
            if (still == null) return;
            Object.Destroy(still); still = null;
        }

        // Runs a task nobody waits for; a mistake in it still shows in the log.
        static async void Forget(System.Threading.Tasks.Task task)
        {
            try { await task; }
            catch (Exception error) { Debug.LogException(error); }
        }

        void UpdateJob()
        {
            var text = NewSceneText(host.JobRunning ? host.Job : null);
            if (newScene.text != text) newScene.text = text;
        }

        // The headline lines rise again each time the home screen is shown.
        void Rise()
        {
            hero.AddToClassList("home-hero--shown"); strip.AddToClassList("home-strip--shown");
            hero.AddToClassList("home-hero--reset"); hero.RemoveFromClassList("home-hero--in");
            hero.schedule.Execute(() =>
            {
                hero.RemoveFromClassList("home-hero--reset");
                if (Visible) hero.AddToClassList("home-hero--in");
            }).ExecuteLater(30);
        }

        // The headline is 7.4% of the window width (56-118 px) with a line height of 0.92: the second line's mask moves
        // up by however much the font's own line is taller than that. The block stands at 22% of the window height, or
        // higher when the strip would cover it; in a very small window the headline shrinks as well.
        void Layout()
        {
            float width = screen.layout.width, height = screen.layout.height;
            if (!Measured(width) || !Measured(height)) return;
            float previous = headlineSize;
            float size = Mathf.Round(StudioTheme.HeadlineSize(width)), top = Mathf.Round(height * .22f);
            float line = lines[0].layout.height, block = secondMask.layout.yMax, heroHeight = hero.layout.height, stripTop = strip.layout.y;
            if (previous > 0 && Measured(line) && Measured(block) && Measured(heroHeight) && Measured(stripTop))
            {
                float perPixel = line / previous + .92f;    // height of the two headline lines per pixel of font size
                float rest = heroHeight - block;            // the motto and the actions below them
                float bottom = stripTop - HeroGap, highest = StudioTheme.TopBarHeight + 24;
                if (top + rest + perPixel * size > bottom)
                {
                    top = Mathf.Max(highest, Mathf.Round(bottom - rest - perPixel * size));
                    if (top + rest + perPixel * size > bottom) size = Mathf.Max(MinHeadline, Mathf.Floor((bottom - top - rest) / perPixel));
                }
            }
            if (size != headlineSize) { headlineSize = size; foreach (var label in lines) label.style.fontSize = size; }
            if (hero.resolvedStyle.top != top) hero.style.top = top;
            if (previous <= 0 || !Measured(line)) return;
            float margin = Mathf.Round(size * .92f - line / previous * size);
            if (secondMask.resolvedStyle.marginTop != margin) secondMask.style.marginTop = margin;
        }

        static bool Measured(float value) => !float.IsNaN(value) && value > 0;

        // Only whole items: as many of the eight as fit before Piko's column.
        void FitStrip()
        {
            float width = row.layout.width;
            int fit = float.IsNaN(width) || width <= 0 ? StripLength
                : Mathf.Clamp(Mathf.FloorToInt((width + ItemGap) / (FilmstripItem.ItemWidth + ItemGap)), 1, StripLength);
            for (int i = 0; i < items.Count; i++)
            {
                var display = i < fit ? DisplayStyle.Flex : DisplayStyle.None;
                if (items[i].style.display != display) items[i].style.display = display;
            }
        }

        Texture Thumbnail(SceneEntry entry, HashSet<string> used)
        {
            var captured = entry.Thumbnail != null ? Cached(entry.Thumbnail, ThumbnailWidth, used) : null;
            if (captured != null) return captured;
            // A team scene that has not been opened on this computer yet shows the picture that ships with the app.
            return !entry.IsUserScene && entry.EnvironmentId != null ? Resources.Load<Texture2D>("StudioThumbnails/" + entry.EnvironmentId) : null;
        }

        Texture Photo(SceneEntry entry, HashSet<string> used) => entry.SourcePhoto != null ? Cached(entry.SourcePhoto, PhotoWidth, used) : null;

        // A build layer or the photo under them, read on the first hover; kept until the strip is rebuilt.
        Texture LayerImage(string path) => Cached(path, LayerSide, new HashSet<string>(), LayerSide);

        Texture2D Cached(string path, int maxWidth, HashSet<string> used, int maxHeight = int.MaxValue)
        {
            var key = maxWidth + "|" + maxHeight + "|" + path;
            DateTime stamp;
            try { stamp = File.GetLastWriteTimeUtc(path); }
            catch (Exception) { return null; }
            if (textures.TryGetValue(key, out var cached))
            {
                if (cached.Stamp == stamp && cached.Texture != null) { used.Add(key); return cached.Texture; }
                if (cached.Texture != null) Object.Destroy(cached.Texture);
                textures.Remove(key);
            }
            var loaded = ThumbnailCapture.Load(path, maxWidth, maxHeight);
            if (loaded == null) return null;
            textures[key] = (stamp, loaded); used.Add(key);
            return loaded;
        }

        static VisualElement Box(string className)
        {
            var box = new VisualElement { pickingMode = PickingMode.Ignore };
            box.AddToClassList(className); return box;
        }

        static Label Text(string text, string className)
        {
            var label = new Label(text) { pickingMode = PickingMode.Ignore };
            label.AddToClassList(className); return label;
        }

        static Label Headline(string text, VisualElement mask)
        {
            var line = Text(text, "headline-line");
            StudioTheme.ApplyDisplay(line);
            mask.Add(line); return line;
        }
    }
}
