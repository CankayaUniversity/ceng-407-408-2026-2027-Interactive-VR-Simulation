using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;
using Object = UnityEngine.Object;
using Pose = WorkplaceStudio.Core.Pose;

namespace WorkplaceStudio.Desktop
{
    // The home screen (spec "Ana sayfa"): the live scene behind the curtain, the headline block on the left and the
    // scene strip at the bottom; the fog covers the scene while it loads and the camera comes down onto the overview as
    // it parts. Then the tour shows the scene's points (HomeTour, PointCard). The scene itself is the host's: the home
    // screen only asks it to enter one.
    public sealed class HomeScreen
    {
        // Space kept between the headline block and the strip, and the smallest headline in a very small window.
        const float HeroGap = 32, MinHeadline = 40;
        // How far above the overview the camera starts when the fog parts.
        const float DescentMetres = 1.5f;
        static readonly string[] Roman = { "I", "II", "III", "IV", "V", "VI", "VII" };

        readonly IStudioHost host;
        readonly VisualElement screen, hero, secondMask, sceneHit;
        readonly List<VisualElement> unpicked = new List<VisualElement>();
        readonly Label[] lines;
        readonly Button newScene, continueButton;
        readonly Image continueThumb;
        readonly Label continueScene;
        readonly SceneImages images = new SceneImages();
        readonly ScenesLibrary library;
        readonly IVisualElementScheduledItem jobTick;
        readonly PointCard card;
        FogLayer fog;
        // The last picture of the scene behind the home screen, held while another scene loads in its place.
        Texture2D still;
        Image stillImage;
        SceneEntry continueEntry;
        // The headline's line height per pixel of font size, measured once (again only if the font changes): measured
        // anew at every size, its rounding made the size flip between two values and the layout never settle.
        float headlineSize, lineRatio;
        bool opened, refreshPending;

        public bool Visible { get; private set; }
        public bool FogGone => fog == null;
        public bool FogParting => fog != null && fog.Parting;
        public HomeTour Tour { get; }
        // The strip, which opens into the library of every scene.
        public ScenesLibrary Library => library;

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
            lines = new[] { Headline("Rehearse the shift", firstMask), Headline("before the shift", secondMask) };
            hero.Add(Text("Build a walkable training room from photos of the real one", "home-motto"));
            var actions = Box("home-actions"); hero.Add(actions);
            newScene = StudioButtons.Make("Create scene", "primary", () => { if (Visible) host.ShowCreate(newScene); }, StudioIconKind.Create, "home-new");
            newScene.tooltip = "Create scene (Ctrl+N)";
            newScene.AddToClassList("btn--home"); actions.Add(newScene);
            var openScene = StudioButtons.Make("Open scene", "tertiary", () => { if (Visible) host.GoHome(true); }, name: "home-open");
            openScene.AddToClassList("btn--home"); actions.Add(openScene);
            continueButton = new Button(Continue) { name = "home-continue" };
            continueButton.AddToClassList("home-continue"); actions.Add(continueButton);
            continueThumb = new Image { scaleMode = ScaleMode.ScaleAndCrop, pickingMode = PickingMode.Ignore };
            continueThumb.AddToClassList("home-continue-thumb"); continueButton.Add(continueThumb);
            var continueText = Box("home-continue-text"); continueButton.Add(continueText);
            var continueLine = Box("home-continue-line"); continueText.Add(continueLine);
            continueLine.Add(Text("Continue", "home-continue-label"));
            continueLine.Add(Text("→", "home-continue-arrow"));
            continueScene = Text("", "home-continue-scene"); continueText.Add(continueScene);

            // The strip: the last eight scenes, ending at Piko's column; it opens upward into the library.
            library = new ScenesLibrary(host, screen, images, () => Visible);
            library.Toggled += LibraryToggled;
            library.Deleted += SceneDeleted;
            library.BusyEnded += () => screen.schedule.Execute(() => { if (refreshPending && Visible && !library.Busy) Refresh(); });
            library.Resized += Layout;

            // The scene under the headline block and the strip: pointing at it pauses the tour. The block and the
            // strip take the pointer themselves, so they do not count as the scene.
            sceneHit = new VisualElement { name = "home-scene-hit" };
            sceneHit.AddToClassList("home-scene-hit");
            screen.Insert(screen.IndexOf(hero), sceneHit);
            hero.pickingMode = PickingMode.Position; library.Strip.pickingMode = PickingMode.Position;
            card = new PointCard(screen, KeepOut);
            // The tour waits while the library or an iris window (Create, Settings) covers the scene.
            Tour = new HomeTour(host, card, () => Visible && FogGone && !library.IsOpen && !host.Shell.WindowOpen);
            host.Shell.WindowToggled += WindowToggled;
            sceneHit.RegisterCallback<PointerEnterEvent>(_ => Tour.Pause(true));
            sceneHit.RegisterCallback<PointerLeaveEvent>(_ => Tour.Pause(false));

            screen.RegisterCallback<GeometryChangedEvent>(_ => Layout());
            lines[0].RegisterCallback<GeometryChangedEvent>(_ => Layout());
            hero.RegisterCallback<GeometryChangedEvent>(_ => Layout());
            library.Sheet.RegisterCallback<GeometryChangedEvent>(_ => Layout());
            host.Shell.Home.Add(screen);
            jobTick = screen.schedule.Execute(UpdateJob).Every(500);
            jobTick.Pause();
        }

        public void Show(bool openLibrary)
        {
            RemoveStill();
            host.Root.AddToClassList("studio--home");
            screen.RemoveFromClassList("home-screen--leaving");
            TakeClicks(true);
            screen.style.display = DisplayStyle.Flex;
            Visible = true;
            // Reduce motion: the headline and the strip appear without moving.
            screen.EnableInClassList("home-screen--still", host.Settings?.reduceMotion == true);
            Refresh();
            // The library opens at once over a screen that was not showing; the tour waits while it is open.
            if (openLibrary) library.Open(false); else library.Close(false);
            if (!openLibrary && !host.Shell.WindowOpen) host.Shell.SetCurrent(null);
            jobTick.Resume();
            if (!library.IsOpen) Tour.Start();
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

        // Reduce motion changed in Settings: the headline and the strip stop or start moving.
        public void ApplyMotion() => screen.EnableInClassList("home-screen--still", host.Settings?.reduceMotion == true);

        // Leaving: a short fade (0.4 s), or at once when another screen replaces the home screen.
        public void Hide(bool immediately)
        {
            if (!Visible && !immediately) return;
            Visible = false;
            TakeClicks(false);
            Tour.Stop();
            library.Leave();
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

        // While the screen fades out it takes no clicks: they belong to the scene coming in. Show gives them back.
        void TakeClicks(bool take)
        {
            if (take) { foreach (var element in unpicked) element.pickingMode = PickingMode.Position; unpicked.Clear(); return; }
            screen.Query<VisualElement>().ForEach(element =>
            {
                if (element.pickingMode != PickingMode.Position) return;
                element.pickingMode = PickingMode.Ignore; unpicked.Add(element);
            });
        }

        // Rebuilds the strip and the Continue line from the host's scenes. Not while a scene's menu or name field is open
        // in the library: then once it closes.
        public void Refresh()
        {
            if (library.Busy) { refreshPending = true; return; }
            refreshPending = false;
            var scenes = host.Scenes ?? new SceneEntry[0];
            images.Begin();
            library.Refresh(scenes, host.Backdrop?.Key);
            continueEntry = scenes.Where(s => s.LastOpenedUtc != null && s.Problem == null).OrderByDescending(s => s.LastOpenedUtc).FirstOrDefault();
            continueButton.style.display = continueEntry != null ? DisplayStyle.Flex : DisplayStyle.None;
            if (continueEntry != null)
            {
                continueScene.text = continueEntry.Title + " · " + continueEntry.Areas + (continueEntry.Areas == 1 ? " area" : " areas");
                continueThumb.image = images.Thumbnail(continueEntry);
                continueThumb.style.display = continueThumb.image != null ? DisplayStyle.Flex : DisplayStyle.None;
            }
            images.End();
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
        public Texture Picture(SceneEntry entry) => images.Picture(entry);

        // The scene is ready, or none could be opened: the fog parts once it has been up for 1.2 s, and the camera comes
        // down onto the overview from 1.5 m above it meanwhile (not with reduce motion).
        public void ClearFog()
        {
            var current = fog;
            if (current == null || current.Parting) return;
            float wait = Mathf.Max(0, StudioTheme.FogDelaySeconds - current.Age);
            screen.schedule.Execute(() =>
            {
                if (fog != current) return;
                bool still = host.Settings?.reduceMotion == true;
                current.Part(still);
                if (!still) Descend();
            }).ExecuteLater((long)(wait * 1000));
        }

        // Entering a scene stops the tour at once; the screen itself goes later.
        public void StopTour() => Tour.Stop();

        // Back to a scene that is already loaded: no fog.
        public void RemoveFog()
        {
            fog?.RemoveFromHierarchy();
            fog = null;
        }

        public void Dispose()
        {
            Tour.Stop();
            jobTick.Pause();
            RemoveStill();
            images.Dispose();
        }

        // "Building · III Material" while an Atelier job runs, "Building · 40%" for a Fast job.
        public static string NewSceneText(SceneJob job)
        {
            if (job == null || job.Finished) return "Create scene";
            if (job.Mode == "fast") return "Building · " + Mathf.RoundToInt((float)job.Progress * 100) + "%";
            int stage = job.LatestStage;
            return stage >= 1 && stage <= Roman.Length ? "Building · " + Roman[stage - 1] + " " + SceneEngine.StageNames[stage - 1] : "Building · reading the photo";
        }

        // The pin rises from the Continue thumbnail (from a scene's picture in the strip: ScenesLibrary).
        void Continue()
        {
            if (!Visible || continueEntry == null) return;
            var from = continueThumb.resolvedStyle.display != DisplayStyle.None ? continueThumb : (VisualElement)continueButton;
            Forget(host.EnterScene(continueEntry, EnterMode.Open, from));
        }

        void Descend()
        {
            var overview = host.BackdropProject?.overview;
            if (overview == null) return;
            host.Navigation.Apply(new Pose
            {
                position = new[] { overview.position[0], overview.position[1] + DescentMetres, overview.position[2] },
                target = new[] { overview.target[0], overview.target[1] + DescentMetres, overview.target[2] },
                fovDegrees = overview.fovDegrees
            });
            host.Glide(overview, StudioTheme.FogSeconds, null);
        }

        // Where a point card may not go: the top bar, the headline block, the strip and Piko.
        IEnumerable<Rect> KeepOut()
        {
            yield return host.Shell.TopBar.worldBound;
            yield return hero.worldBound;
            yield return library.Strip.worldBound;
            var piko = host.Root.Q(className: "piko");
            if (piko != null && piko.resolvedStyle.display != DisplayStyle.None) yield return piko.worldBound;
        }

        void RemoveStill()
        {
            stillImage?.RemoveFromHierarchy(); stillImage = null;
            if (still == null) return;
            Object.Destroy(still); still = null;
        }

        // Runs a task nobody waits for; a mistake in it still shows in the log.
        internal static async void Forget(System.Threading.Tasks.Task task)
        {
            try { await task; }
            catch (Exception error) { Debug.LogException(error); }
        }

        void WindowToggled(bool open)
        {
            if (open) Tour.Stop();
            else if (Visible)
            {
                if (library.IsOpen) host.Shell.SetCurrent("topbar-scenes");
                else Tour.Start();
            }
        }

        // Open, the library covers the headline block and the tour waits; closed, both come back.
        void LibraryToggled(bool open)
        {
            screen.EnableInClassList("home-screen--library", open);
            if (open) Tour.Stop();
            else if (Visible) Tour.Start();
        }

        // The scene behind the home screen went to the trash: the next one comes in its place.
        void SceneDeleted(SceneEntry entry)
        {
            if (host.Backdrop == null || !SceneKeys.Same(host.Backdrop.Key, entry.Key)) return;
            var next = HomeBackdrop.Choose(host.Recent, (host.Scenes ?? new SceneEntry[0]).Where(s => s.Problem == null).ToList());
            if (next != null) Forget(host.ShowBackdrop(next));
        }

        void UpdateJob()
        {
            var text = NewSceneText(host.JobRunning ? host.Job : null);
            if (newScene.text != text) newScene.text = text;
        }

        // The headline lines rise again each time the home screen is shown.
        void Rise()
        {
            hero.AddToClassList("home-hero--shown"); library.Sheet.AddToClassList("scenes-sheet--shown");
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
            float line = lines[0].layout.height, block = secondMask.layout.yMax, heroHeight = hero.layout.height, stripTop = library.Place(height);
            if (previous > 0 && Measured(line))
            {
                float ratio = line / previous;
                if (lineRatio <= 0 || Mathf.Abs(ratio - lineRatio) > .03f * lineRatio) lineRatio = ratio;
            }
            if (lineRatio > 0 && Measured(block) && Measured(heroHeight) && Measured(stripTop))
            {
                float perPixel = lineRatio + .92f;          // height of the two headline lines per pixel of font size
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
            if (lineRatio <= 0) return;
            float margin = Mathf.Round(size * .92f - lineRatio * size);
            if (secondMask.resolvedStyle.marginTop != margin) secondMask.style.marginTop = margin;
        }

        static bool Measured(float value) => !float.IsNaN(value) && value > 0;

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
