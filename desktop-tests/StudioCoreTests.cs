using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using WorkplaceStudio.Core;

// Studio shell rules (home, scene library, settings) that run without Unity.
static partial class Program
{
    static void StudioCoreTests()
    {
        Test("studio settings fall back to defaults when missing, corrupt or unknown", () =>
        {
            var file = Path.Combine(temporary, "settings.json");
            var s = StudioSettings.Load(file);
            Check(s.defaultMode == "atelier" && s.playBuild && s.tourHome && !s.reduceMotion && s.pikoLanguage == "en");
            File.WriteAllText(file, "{not json"); Check(StudioSettings.Load(file).pikoLanguage == "en");
            File.WriteAllText(file, "{\"defaultMode\":\"cloud\",\"pikoLanguage\":\"de\",\"reduceMotion\":true,\"playBuild\":\"yes\"}");
            s = StudioSettings.Load(file); Check(s.defaultMode == "atelier" && s.pikoLanguage == "en" && s.reduceMotion && s.playBuild);
            new StudioSettings { defaultMode = "fast", pikoLanguage = "tr", tourHome = false }.Save(file);
            s = StudioSettings.Load(file); Check(s.defaultMode == "fast" && s.pikoLanguage == "tr" && !s.tourHome && s.playBuild);
        });
        Test("studio settings keep the theme only when it is light or dark", () =>
        {
            var file = Path.Combine(temporary, "theme.json");
            Check(StudioSettings.Load(file).theme == "");
            new StudioSettings { theme = "light" }.Save(file); Check(StudioSettings.Load(file).theme == "light");
            File.WriteAllText(file, "{\"theme\":\"dark\"}"); Check(StudioSettings.Load(file).theme == "dark");
            File.WriteAllText(file, "{\"theme\":\"sepia\"}"); Check(StudioSettings.Load(file).theme == "");
            File.WriteAllText(file, "{\"theme\":3}"); Check(StudioSettings.Load(file).theme == "");
            Check(new StudioSettings().IsDark(false) && !new StudioSettings().IsDark(true));
            Check(!new StudioSettings { theme = "light" }.IsDark(false) && new StudioSettings { theme = "dark" }.IsDark(true));
        });
        Test("home lines advance across all six lines and persist in studio settings", () =>
        {
            Check(HomeLines.All.Length == 6 && HomeLines.All[0] == "Glide into\nyour craft.");
            Check(HomeLines.Next(-1) == 0 && HomeLines.Next(0) == 1 && HomeLines.Next(5) == 0 && HomeLines.Next(99) == 0);
            for (int i = 0; i < HomeLines.All.Length; i++) Check(HomeLines.All[i] != HomeLines.All[HomeLines.Next(i)]);
            var file = Path.Combine(temporary, "home-line.json");
            Check(StudioSettings.Load(file).homeLine == -1);
            new StudioSettings { homeLine = 3 }.Save(file);
            Check(StudioSettings.Load(file).homeLine == 3);
            File.WriteAllText(file, "{\"homeLine\":9}"); Check(StudioSettings.Load(file).homeLine == -1);
            File.WriteAllText(file, "{\"homeLine\":\"x\"}"); Check(StudioSettings.Load(file).homeLine == -1);
        });
        Test("light glass panels keep 4.5:1 over a black and a white scene; the dark panel values stay as they were", () =>
        {
            var uss = File.ReadAllText(Path.Combine(root, "Assets", "_Project", "Desktop", "Resources", "Studio.uss"));
            string Block(string head) { int at = uss.IndexOf("\n" + head, StringComparison.Ordinal); Check(at >= 0, head); int open = uss.IndexOf('{', at); return uss.Substring(open, uss.IndexOf('}', open) - open); }
            string dark = Block("#studio, #studio.theme-dark {"), light = Block("#studio.theme-light {"), scoped = Block("#studio.theme-light .scene-drawer");
            string Token(string block, string name) { var m = Regex.Match(block, "--" + name + @":\s*([^;]+);"); Check(m.Success, name); return m.Groups[1].Value.Trim(); }
            double[] Rgba(string css)
            {
                if (css.StartsWith("#")) return new[] { Convert.ToInt32(css.Substring(1, 2), 16) / 255.0, Convert.ToInt32(css.Substring(3, 2), 16) / 255.0, Convert.ToInt32(css.Substring(5, 2), 16) / 255.0, 1 };
                var n = Regex.Matches(css, @"[\d.]+").Cast<Match>().Select(x => double.Parse(x.Value, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                return new[] { n[0] / 255, n[1] / 255, n[2] / 255, n.Length > 3 ? n[3] : 1 };
            }
            double[] Over(double[] top, double[] under) => new[] { top[0] * top[3] + under[0] * (1 - top[3]), top[1] * top[3] + under[1] * (1 - top[3]), top[2] * top[3] + under[2] * (1 - top[3]), 1 };
            double Lum(double[] c) { double L(double v) => v <= .03928 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4); return .2126 * L(c[0]) + .7152 * L(c[1]) + .0722 * L(c[2]); }
            double Ratio(double[] a, double[] b) { double x = Lum(a), y = Lum(b); return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05); }
            foreach (var scene in new[] { new double[] { 0, 0, 0, 1 }, new double[] { 1, 1, 1, 1 } })
                foreach (var fill in new[] { "panel", "panel-pin", "panel-card", "panel-list", "panel-soft", "panel-shade" })
                {
                    var glass = Over(Rgba(Token(light, fill)), scene);
                    foreach (var (block, ink) in new[] { (light, "on-panel"), (light, "on-panel-2"), (scoped, "text-3"), (scoped, "positive"), (scoped, "negative") })
                        Check(Ratio(Rgba(Token(block, ink)), glass) >= 4.5, ink + " on " + fill);
                    var hovered = Over(Rgba(Token(light, "panel-hover")), glass);
                    Check(Ratio(Rgba(Token(light, "on-panel")), hovered) >= 4.5 && Ratio(Rgba(Token(light, "on-panel-2")), hovered) >= 4.5, "hover on " + fill);
                    Check(Ratio(Rgba(Token(light, "on-panel")), Rgba(Token(light, "panel-selected"))) >= 4.5, "selected");
                }
            Check(Token(light, "panel") == "rgba(245, 247, 250, 0.9)" && Token(light, "on-panel") == "#111827" && Token(light, "on-panel-2") == "#4b5565");
            Check(Token(dark, "panel") == "rgba(7, 8, 13, 0.84)" && Token(dark, "panel-pin") == "rgba(7, 8, 13, 0.86)" && Token(dark, "panel-card") == "rgba(7, 8, 13, 0.88)"
                && Token(dark, "panel-list") == "rgba(7, 8, 13, 0.9)" && Token(dark, "panel-up") == "rgba(7, 8, 13, 0.96)" && Token(dark, "panel-press") == "rgba(7, 8, 13, 0.92)");
            var shade = Rgba(Regex.Match(uss, @"#studio\.theme-light \.scenes-shade \{ background-color: ([^;]+);").Groups[1].Value);
            foreach (var scene in new[] { new double[] { 0, 0, 0, 1 }, new double[] { 1, 1, 1, 1 } })
                foreach (var ink in new[] { "on-panel", "on-panel-2" })
                    Check(Ratio(Rgba(Token(light, ink)), Over(shade, scene)) >= 4.5, ink + " on the library shade");
            Check(Block("#studio.theme-dark.studio--library .studio-topbar").Contains("--page: #0b0d14;"), "the dark library top bar keeps its values");
            foreach (var head in new[] { ".scene-drawer {", ".scene-hap {", ".scene-help {", ".scene-cursor-chip {", ".scene-screen-title {", ".scene-cluster {", ".scene-cluster-list {", ".scene-dot-label {", ".point-label {", ".point-card--scene {", ".point-card-shade {" })
            {
                var line = uss.Split('\n').First(l => l.StartsWith(head));
                Check(!line.Contains("rgba(7, 8, 13") && !line.Contains("scrim"), "a fixed dark fill is left on " + head);
            }
        });
        Test("the All scenes tile takes its ink from the picture behind it, not from the strip heading", () =>
        {
            var uss = File.ReadAllText(Path.Combine(root, "Assets", "_Project", "Desktop", "Resources", "Studio.uss"));
            Check(uss.Contains(".scenes-all-tile--on-dark .scenes-all-title") && !uss.Contains(".scenes-sheet--on-dark .scenes-all"));
        });
        Test("recent scenes keep the newest first without duplicates, capped at 50", () =>
        {
            var t = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc); var recent = new RecentScenes();
            recent.Touch("team:a", t); recent.Touch("folder:\\P\\x", t.AddMinutes(1)); recent.Touch("TEAM:A", t.AddMinutes(2));
            Check(recent.Last == "team:a" && recent.Keys.Count == 2 && recent.Opened("folder:\\P\\x") == t.AddMinutes(1));
            Check(recent.Opened("team:missing") == null);
            for (int i = 0; i < 60; i++) recent.Touch("team:" + i, t.AddHours(i));
            Check(recent.Keys.Count == RecentScenes.Max && recent.Last == "team:59");
            recent.Forget("TEAM:59"); Check(recent.Last == "team:58" && recent.Keys.Count == RecentScenes.Max - 1);
            var file = Path.Combine(temporary, "recent", "recent.json"); recent.Save(file);
            var loaded = RecentScenes.Load(file);
            Check(loaded.Keys.SequenceEqual(recent.Keys) && loaded.Opened("team:30") == t.AddHours(30));
            File.WriteAllText(file, "[]garbage"); Check(RecentScenes.Load(file).Keys.Count == 0);
            Check(RecentScenes.Load(Path.Combine(temporary, "no-such-recent.json")).Last == null);
            Check(SceneKeys.Folder(temporary + "\\") == SceneKeys.Folder(temporary) && SceneKeys.Team("nursing-skills-room") == "team:nursing-skills-room");
        });
        Test("atomic writes replace the file and leave nothing behind", () =>
        {
            var folder = Path.Combine(temporary, "atomic"); Directory.CreateDirectory(folder); var file = Path.Combine(folder, "a.json");
            AtomicFile.WriteAllText(file, "one"); AtomicFile.WriteAllText(file, "two");
            Check(File.ReadAllText(file) == "two" && Directory.GetFiles(folder).Length == 1);
            Check(File.ReadAllBytes(file).Length == 3); // UTF-8 without a byte order mark
            AtomicFile.WriteAllBytes(file, new byte[] { 1, 2, 3, 4 });
            Check(File.ReadAllBytes(file).SequenceEqual(new byte[] { 1, 2, 3, 4 }) && Directory.GetFiles(folder).Length == 1);
        });
        Test("studio paths follow the data and projects variables", () =>
        {
            var data = Path.Combine(temporary, "studio-data"); var projects = Path.Combine(temporary, "studio-projects");
            var oldData = Environment.GetEnvironmentVariable(StudioPaths.DataVariable);
            var oldProjects = Environment.GetEnvironmentVariable(StudioPaths.ProjectsVariable);
            try
            {
                Environment.SetEnvironmentVariable(StudioPaths.DataVariable, data);
                Environment.SetEnvironmentVariable(StudioPaths.ProjectsVariable, null);
                Check(StudioPaths.DataRoot == data && StudioPaths.Projects == Path.Combine(data, "Projects"));
                Check(StudioPaths.SettingsFile == Path.Combine(data, "studio-settings.json") && StudioPaths.RecentFile == Path.Combine(data, "recent.json"));
                Check(StudioPaths.TeamThumbnail("nursing-skills-room") == Path.Combine(data, "Thumbnails", "nursing-skills-room.jpg"));
                Reject(() => StudioPaths.TeamThumbnail("..\\evil"));
                Environment.SetEnvironmentVariable(StudioPaths.ProjectsVariable, projects);
                Check(StudioPaths.Projects == projects);
                Environment.SetEnvironmentVariable(StudioPaths.DataVariable, null);
                Check(StudioPaths.DataRoot.EndsWith(Path.Combine("Cengaverler", "WorkplaceStudio")));
            }
            finally
            {
                Environment.SetEnvironmentVariable(StudioPaths.DataVariable, oldData);
                Environment.SetEnvironmentVariable(StudioPaths.ProjectsVariable, oldProjects);
            }
        });
        SceneSourceTests();
        SceneLibraryTests();
        VersionAndActionTests();
        TrashAndRenameTests();
        CameraAndLayoutTests();
        ReviseCommandTests();
        PikoLanguageTests();
    }

    // A saved user project in projects/name, built from Sample() and edited first.
    static string UserProject(string projects, string name, Action<TrainingProject> edit = null)
    {
        var project = Sample(); edit?.Invoke(project);
        var folder = Path.Combine(projects, name); ProjectStore.Save(folder, project, model);
        return folder;
    }
    static TrainingProject ProjectWith(string environmentId, string sha = null)
    {
        var project = Sample(); Retarget(project, environmentId);
        if (sha != null) project.modelSha256 = sha;
        return project;
    }
    static void Retarget(TrainingProject project, string environmentId)
    {
        project.environmentId = environmentId; project.editor.environmentId = environmentId;
        foreach (var zone in project.editor.zones) zone.environmentId = environmentId;
    }
    static TrainingProject TeamProject(string environmentId, string title)
    {
        var project = ProjectWith(environmentId); project.id = environmentId; project.title = title;
        return project;
    }
    static string Bytes(string file, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)); File.WriteAllText(file, text);
        return file;
    }
    // An engine folder with one finished Atelier job per id; the job whose GLB is `glb` matches the project.
    static string AtelierJob(string engine, string id, string glb, string request)
    {
        var job = Path.Combine(engine, "output", "_atelier", id);
        Directory.CreateDirectory(Path.Combine(job, "out")); File.Copy(glb, Path.Combine(job, "out", "scene.glb"));
        Bytes(Path.Combine(job, "photo.jpg"), "photo " + id); Bytes(Path.Combine(job, "scene.py"), "# scene " + id);
        Bytes(Path.Combine(job, "request.txt"), request);
        var names = new[] { "form", "colour", "material", "light", "detail", "atmosphere", "camera" };
        var events = new List<string>();
        for (int n = 1; n <= 7; n++)
        {
            Bytes(Path.Combine(job, "stages", n + ".jpg"), "stage " + n);
            events.Add("{\"type\":\"stage\",\"stage\":" + n + ",\"name\":\"" + names[n - 1] + "\",\"image\":\"stages/" + n + ".jpg\",\"voice\":\"first " + n + "\"}");
        }
        events.Add("{\"type\":\"stage\",\"stage\":3,\"name\":\"material\",\"image\":\"stages/3.jpg\",\"voice\":\"redone 3\"}");
        events.Add("not json");
        File.WriteAllLines(Path.Combine(job, "events.jsonl"), events);
        return job;
    }

    static void SceneSourceTests()
    {
        var sources = Path.Combine(temporary, "sources"); Directory.CreateDirectory(sources);
        Test("job sources are copied into source/ with a build record", () =>
        {
            var dir = UserProject(Path.Combine(sources, "Projects"), "from-job");
            var job = Path.Combine(sources, "job"); Bytes(Path.Combine(job, "scene.py"), "# scene");
            var first = Bytes(Path.Combine(sources, "in", "photo.jpeg"), "first"); var extra = Bytes(Path.Combine(sources, "in", "extra.png"), "extra");
            var stages = Enumerable.Range(1, 7).Select(n => new SceneStage { Number = n, Name = "stage" + n, Voice = "voice " + n, ImagePath = Bytes(Path.Combine(sources, "in", "s" + n + ".jpg"), "s" + n) }).ToList();
            SceneSource.SaveFromJob(dir, new SceneJobSources { Mode = "atelier", Request = "Add a lamp", JobId = "abc", JobFolder = job, Photos = new[] { first, extra }, Stages = stages });
            Check(File.Exists(Path.Combine(dir, "source", "photo.jpeg")) && File.Exists(Path.Combine(dir, "source", "photo-2.png")));
            Check(SceneSource.Photo(dir) == Path.Combine(dir, "source", "photo.jpeg") && SceneSource.Photos(dir).Count == 2);
            Check(SceneSource.Stages(dir).Count == 7 && SceneSource.ScenePy(dir) != null);
            var r = SceneSource.Read(dir);
            Check(r.mode == "atelier" && r.request == "Add a lamp" && r.atelierJob == "abc" && r.version == 1 && r.derivedFrom == null);
            Check(r.photos.SequenceEqual(new[] { "source/photo.jpeg", "source/photo-2.png" }) && r.stages.Count == 7 && r.stages[2].voice == "voice 3" && r.stages[2].number == 3);
            SceneSource.SaveFromJob(dir, new SceneJobSources { Mode = "fast", Request = "other", Photos = new[] { extra } });
            Check(File.ReadAllText(Path.Combine(dir, "source", "photo.jpeg")) == "first" && SceneSource.Read(dir).mode == "atelier");
        });
        Test("a missing or corrupt build record reads as null and the project still opens", () =>
        {
            var dir = UserProject(Path.Combine(sources, "Projects"), "corrupt");
            Check(SceneSource.Read(dir) == null && SceneSource.Photo(dir) == null && SceneSource.Stages(dir).Count == 0 && SceneSource.ScenePy(dir) == null);
            Bytes(Path.Combine(dir, "source", "build.json"), "{ garbage"); Check(SceneSource.Read(dir) == null);
            ProjectStore.Open(dir);
        });
        Test("old atelier projects find their job folder by id suffix and model digest", () =>
        {
            var engine = Path.Combine(sources, "engine-a"); var other = Bytes(Path.Combine(sources, "other.glb"), "not the model");
            AtelierJob(engine, "40d1ab000001", other, "(boş)"); AtelierJob(engine, "40d1ab000002", model, "Make it warmer\n");
            AtelierJob(engine, "99aa00000001", model, "unrelated");
            var found = SourceLocator.Find(engine, ProjectWith("ai-oda-atolye-40d1ab", GlbFiles.Sha256(model)));
            Check(found.JobId == "40d1ab000002" && found.Mode == "atelier" && found.Request == "Make it warmer");
            Check(found.JobFolder == Path.Combine(engine, "output", "_atelier", "40d1ab000002") && found.Photos.Single().EndsWith("photo.jpg"));
            Check(found.Stages.Count == 7 && found.Stages[2].Voice == "redone 3" && found.Stages[0].Name == "form" && found.Stages[6].ImagePath.EndsWith("7.jpg"));
            Check(SourceLocator.Find(engine, ProjectWith("ai-oda-atolye-40d1ab", new string('0', 64))) == null); // two candidates, no digest match
            Check(SourceLocator.Find(engine, ProjectWith("ai-oda-atolye-99aa00", new string('0', 64))).JobId == "99aa00000001"); // the only candidate
            Check(SourceLocator.Find(engine, ProjectWith("ai-oda-atolye-123456")) == null && SourceLocator.Find(null, ProjectWith("ai-oda-atolye-40d1ab")) == null);
        });
        Test("old fast projects find their photo through ai_report.json and reject paths", () =>
        {
            var engine = Path.Combine(sources, "engine-f");
            Bytes(Path.Combine(engine, "output", "_uploads", "1796748343_40721119.jpeg"), "upload");
            Bytes(Path.Combine(engine, "output", "ai-arena-ee3fe7", "ai_report.json"), "{\"photo\":\"1796748343_40721119.jpeg\",\"title\":\"Arena\"}");
            var found = SourceLocator.Find(engine, ProjectWith("ai-arena-ee3fe7"));
            Check(found.Mode == "fast" && found.Photos.Single().EndsWith("1796748343_40721119.jpeg") && found.Stages.Count == 0);
            Bytes(Path.Combine(engine, "samples", "oda.png"), "sample");
            Bytes(Path.Combine(engine, "output", "ai-oda-123abc", "ai_report.json"), "{\"photo\":\"oda.png\"}");
            Check(SourceLocator.Find(engine, ProjectWith("ai-oda-123abc")).Photos.Single().EndsWith(Path.Combine("samples", "oda.png")));
            // Build drive prefix at run time so tests hold no literal absolute path (test_no_absolute_paths).
            foreach (var bad in new[] { "..\\evil.jpg", "../evil.jpg", "C" + ":\\evil.jpg", "sub/evil.jpg" })
            {
                Bytes(Path.Combine(engine, "output", "ai-bad-000000", "ai_report.json"), "{\"photo\":" + Newtonsoft.Json.JsonConvert.SerializeObject(bad) + "}");
                Check(SourceLocator.Find(engine, ProjectWith("ai-bad-000000")) == null, bad);
            }
            Bytes(Path.Combine(engine, "output", "ai-text-000000", "ai_report.json"), "{\"text\":\"a room\"}");
            Check(SourceLocator.Find(engine, ProjectWith("ai-text-000000")) == null);
        });
        Test("backfill fills an empty source folder and never overwrites", () =>
        {
            var engine = Path.Combine(sources, "engine-b"); AtelierJob(engine, "abcdef000001", model, "Make it warmer");
            var project = ProjectWith("ai-oda-atolye-abcdef", GlbFiles.Sha256(model));
            var dir = UserProject(Path.Combine(sources, "Projects"), "backfill", p => Retarget(p, project.environmentId));
            Check(SourceLocator.Backfill(dir, project, engine) && SceneSource.Photo(dir) != null && SceneSource.ScenePy(dir) != null && SceneSource.Stages(dir).Count == 7);
            Check(SceneSource.Read(dir).request == "Make it warmer" && SceneSource.Read(dir).atelierJob == "abcdef000001");
            File.WriteAllText(SceneSource.Photo(dir), "kept"); Check(SourceLocator.Backfill(dir, project, engine));
            Check(File.ReadAllText(SceneSource.Photo(dir)) == "kept");
            var none = UserProject(Path.Combine(sources, "Projects"), "no-source"); Check(!SourceLocator.Backfill(none, ProjectWith("imported-scene"), engine));
        });
    }

    static void SceneLibraryTests()
    {
        var team = new List<TrainingProject> { TeamProject("nursing-skills-room", "Nursing Skills Room"), TeamProject("office-room", "Office") };
        Test("scene library lists team and user scenes with kinds, counts and newest first", () =>
        {
            var projects = Path.Combine(temporary, "library", "Projects"); var thumbs = Path.Combine(temporary, "library", "Thumbnails");
            var atelier = UserProject(projects, "atelier", p => { p.title = "Atelier scene"; p.attribution = new Attribution { author = "Claude + Blender 5.2 (prosedürel, medium-poly)" }; });
            var fast = UserProject(projects, "fast", p => { p.title = "Fast scene"; p.attribution = new Attribution { author = "Yerel AI (Depth Anything V2 + Qwen2.5-VL)" }; });
            UserProject(projects, "imported", p => p.title = "Imported scene");
            UserProject(projects, "copy", p => { p.title = "Copy"; Retarget(p, "office-room"); });
            var recorded = UserProject(projects, "recorded", p => { p.title = "Recorded"; p.attribution = new Attribution { author = "Claude + Blender" }; });
            SceneSource.Write(recorded, new SceneBuildRecord { mode = "fast", createdUtc = DateTime.UtcNow });
            UserProject(Path.Combine(projects, ".trash"), "old@20261201T000000Z");
            Directory.CreateDirectory(Path.Combine(projects, "empty"));
            Bytes(Path.Combine(atelier, "thumbnail.jpg"), "thumb"); Bytes(Path.Combine(thumbs, "nursing-skills-room.jpg"), "team thumb");
            Bytes(Path.Combine(atelier, "source", "photo.jpg"), "photo");
            var recent = new RecentScenes(); recent.Touch(SceneKeys.Folder(fast), DateTime.UtcNow.AddMinutes(5));
            var list = SceneLibrary.Build(team, projects, recent, thumbs);
            Check(list[0].Kind == SceneKind.Fast && list[0].Title == "Fast scene" && list[0].LastOpenedUtc != null);
            Check(list.Count(e => e.IsUserScene) == 5 && !list.Any(e => e.Folder != null && e.Folder.Contains(".trash")) && !list.Any(e => e.Title == "empty"));
            Check(list.Single(e => e.Title == "Copy").Kind == SceneKind.Team && list.Single(e => e.Title == "Copy").IsUserScene);
            Check(list.Single(e => e.Title == "Imported scene").Kind == SceneKind.Imported && list.Single(e => e.Title == "Recorded").Kind == SceneKind.Fast);
            var a = list.Single(e => e.Kind == SceneKind.Atelier);
            Check(a.Points == Sample().editor.hotspots.Count && a.Areas == Sample().editor.zones.Count && a.Key == SceneKeys.Folder(atelier) && a.ProjectId == "test");
            Check(a.Thumbnail == Path.Combine(atelier, "thumbnail.jpg") && a.SourcePhoto == Path.Combine(atelier, "source", "photo.jpg") && a.Version == 1 && a.Problem == null);
            Check(list.Last().Kind == SceneKind.Team && list.Last().Folder == null && list.Last().LastOpenedUtc == null && list.Last().Title == "Office");
            var nursing = list.Single(e => e.Key == HomeBackdrop.NursingKey);
            Check(nursing.Thumbnail == Path.Combine(thumbs, "nursing-skills-room.jpg") && nursing.EnvironmentId == "nursing-skills-room" && !nursing.IsUserScene);
            Check(list.IndexOf(nursing) == list.Count - 2); // never opened team scenes keep catalogue order at the end
        });
        Test("a broken project is listed as needing repair and the others still load", () =>
        {
            var projects = Path.Combine(temporary, "broken", "Projects");
            Bytes(Path.Combine(projects, "invalid", "project.json"), "{ not json");
            Bytes(Path.Combine(projects, "huge", "project.json"), new string(' ', 3 * 1024 * 1024));
            var missing = UserProject(projects, "missing"); Directory.Delete(Path.Combine(missing, "assets"), true);
            var valid = UserProject(projects, "valid");
            var list = SceneLibrary.Build(team, projects, new RecentScenes(), Path.Combine(temporary, "broken", "Thumbnails"));
            Check(list.Count(e => e.Problem != null && e.Problem.StartsWith("Needs repair")) == 3 && list.Any(e => e.Problem == null && e.IsUserScene));
            Check(list.Single(e => e.Folder == missing).Problem == "Needs repair: the model file is missing");
            Check(list.Single(e => e.Folder == Path.Combine(projects, "invalid")).Title == "invalid");
            Check(SceneLibrary.Build(team, Path.Combine(temporary, "no-such-projects"), new RecentScenes(), null).Count == 2);
        });
        Test("home backdrop skips missing and broken recent scenes, then falls back to the nursing room", () =>
        {
            var projects = Path.Combine(temporary, "backdrop", "Projects");
            var broken = Path.Combine(projects, "broken"); Bytes(Path.Combine(broken, "project.json"), "{ not json");
            var valid = UserProject(projects, "valid");
            var t = DateTime.UtcNow; var recent = new RecentScenes();
            recent.Touch("folder:\\gone", t); recent.Touch(SceneKeys.Folder(broken), t.AddSeconds(1));
            var list = SceneLibrary.Build(team, projects, recent, null);
            Check(HomeBackdrop.Choose(recent, list).Key == HomeBackdrop.NursingKey);
            recent.Touch(SceneKeys.Folder(valid), t.AddSeconds(2)); Check(HomeBackdrop.Choose(recent, list).Folder == valid);
            var noNursing = list.Where(e => e.Key != HomeBackdrop.NursingKey && e.Problem == null && e.IsUserScene == false).ToList();
            Check(HomeBackdrop.Choose(new RecentScenes(), noNursing).EnvironmentId == "office-room");
        });
        Test("relative times read naturally", () =>
        {
            var now = new DateTime(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);
            Check(SceneLibrary.Ago(now.AddSeconds(-20), now) == "just now" && SceneLibrary.Ago(now.AddMinutes(-5), now) == "5 min ago");
            Check(SceneLibrary.Ago(now.AddHours(-2), now) == "2 h ago" && SceneLibrary.Ago(now.AddDays(-1), now) == "yesterday");
            Check(SceneLibrary.Ago(now.AddDays(-3), now) == "3 days ago" && SceneLibrary.Ago(now.AddDays(-30), now) == "11 Nov");
            Check(SceneLibrary.Ago(now.AddMinutes(3), now) == "just now");
        });
        Test("library lines show the kind, version, counts and when the scene was opened", () =>
        {
            var now = new DateTime(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);
            var atelier = new SceneEntry { Kind = SceneKind.Atelier, Folder = @"\p\a", Version = 2, Points = 12, Areas = 1, LastOpenedUtc = now.AddHours(-2) };
            Check(SceneLibrary.Details(atelier) == "Detailed · v2 · 12 points · 1 area" && SceneLibrary.Opened(atelier, now) == "opened 2 h ago");
            Check(SceneLibrary.KindText(new SceneEntry { Kind = SceneKind.Fast, Folder = @"\p\b" }) == "Quick");
            var team = new SceneEntry { Kind = SceneKind.Team, Points = 1, Areas = 7 };
            Check(SceneLibrary.Details(team) == "Team · 1 point · 7 areas" && SceneLibrary.Opened(team, now) == "never opened");
            Check(SceneLibrary.Details(new SceneEntry { Kind = SceneKind.Team, Folder = @"\p\copy", Points = 7, Areas = 7 }) == "Team · copy · 7 points · 7 areas");
            Check(SceneLibrary.Details(new SceneEntry { Kind = SceneKind.Fast, Folder = @"\p\b", Problem = "Needs repair: the model file is missing" }) == "Needs repair");
            Check(SceneLibrary.KindText(new SceneEntry { Kind = SceneKind.Imported, Folder = @"\p\c" }) == "Imported");
            Check(SceneLibrary.KindOf(new TrainingProject { splatFile = "assets/a.ply" }, null, null) == SceneKind.Captured);
            Check(SceneLibrary.Details(new SceneEntry { Kind = SceneKind.Captured, Folder = @"\p\d" }) == "Captured room");
            Check(SceneLibrary.Details(new SceneEntry { Kind = SceneKind.Captured, Folder = @"\p\d", Points = 2, Areas = 1 }) == "Captured room · 2 points · 1 area");
        });
    }

    static void VersionAndActionTests()
    {
        Test("version titles count up from the highest existing version", () =>
        {
            Check(SceneVersions.Next("Öğrenci Odası", new string[0]) == "Öğrenci Odası · v2");
            Check(SceneVersions.Next("Öğrenci Odası · v2", new[] { "Öğrenci Odası", "Öğrenci Odası · v2", "Öğrenci Odası · v3" }) == "Öğrenci Odası · v4");
            Check(SceneVersions.Next("Arena", new[] { "arena · V2", "Arena · rebuilt" }) == "Arena · v3");
            Check(SceneVersions.VersionOf("Arena · v12") == 12 && SceneVersions.BaseOf("Arena · v12") == "Arena" && SceneVersions.VersionOf("Arena") == 1);
            Check(SceneVersions.BaseOf("Arena · rebuilt 3") == "Arena" && SceneVersions.VersionOf("Arena · version 2") == 1);
            Check(SceneVersions.Rebuilt("Arena", new[] { "Arena · rebuilt" }) == "Arena · rebuilt 2");
            Check(SceneVersions.Rebuilt("Arena · v2", new[] { "Arena · rebuilt", "Arena · rebuilt 2" }) == "Arena · rebuilt 3");
        });
        Test("version titles stay within 100 characters and keep their suffix", () =>
        {
            var title = new string('ş', 100);
            var next = SceneVersions.Next(title, new string[0]); var rebuilt = SceneVersions.Rebuilt(title, new string[0]);
            Check(next.Length <= 100 && next.EndsWith("… · v2") && rebuilt.Length <= 100 && rebuilt.EndsWith("… · rebuilt"));
            var third = SceneVersions.Next(title, new[] { next }); Check(third.Length <= 100 && third.EndsWith("… · v3"));
            Check(SceneVersions.Next(next, new[] { next }).EndsWith("… · v3"));
        });
        Test("the engine status line says what is missing", () =>
        {
            Check(new EngineState().Describe() == "Engine not found");
            Check(new EngineState { Found = true }.Describe() == "Engine found · checking…");
            Check(new EngineState { Found = true, Checked = true }.Describe() == "Engine found · Atelier off: run claude, then /login");
            Check(new EngineState { Found = true, Checked = true, AtelierReady = true, AiDirector = "gemini-3.5-flash" }.Describe() == "Engine found · Atelier ready · AI director gemini-3.5-flash");
            Check(new EngineState { Found = true, Checked = true, AtelierReady = true }.Describe().EndsWith("AI director off"));
        });
        Test("scene actions follow the kind, the sources and the engine", () =>
        {
            ActionState A(SceneEntry e, EngineState s, SceneAction a) => SceneActions.For(e, s).Single(x => x.Action == a);
            var ready = new EngineState { Found = true, Checked = true, AtelierReady = true };
            var atelier = new SceneEntry { Kind = SceneKind.Atelier, Folder = "\\P\\a", SourcePhoto = "\\P\\a\\source\\photo.jpg" };
            var team = new SceneEntry { Kind = SceneKind.Team };
            Check(SceneActions.For(atelier, ready).Select(x => x.Action).SequenceEqual((SceneAction[])Enum.GetValues(typeof(SceneAction))));
            Check(A(atelier, ready, SceneAction.Revise).Enabled && A(atelier, ready, SceneAction.Rebuild).Enabled && A(atelier, ready, SceneAction.Delete).Enabled);
            Check(!A(team, ready, SceneAction.Revise).Visible && !A(team, ready, SceneAction.Delete).Visible && !A(team, ready, SceneAction.Rename).Visible);
            Check(A(team, ready, SceneAction.WatchBuild).Enabled && A(team, ready, SceneAction.EditPoints).Enabled && A(team, ready, SceneAction.Open).Enabled);
            var off = new EngineState { Found = true, Checked = true, AtelierReady = false };
            Check(A(atelier, off, SceneAction.Revise) is var r && r.Visible && !r.Enabled && r.Reason == "Needs the scene engine on this computer");
            Check(A(atelier, off, SceneAction.Rebuild) is var rb && rb.Visible && !rb.Enabled && rb.Reason == "Needs the scene engine on this computer");
            var fast = new SceneEntry { Kind = SceneKind.Fast, Folder = "\\P\\f", SourcePhoto = "\\P\\f\\source\\photo.png" };
            Check(A(fast, off, SceneAction.Rebuild).Enabled && !A(fast, off, SceneAction.Revise).Enabled);
            Check(!A(atelier, new EngineState(), SceneAction.Rebuild).Visible && A(atelier, new EngineState(), SceneAction.Revise).Reason == "Needs the scene engine on this computer");
            Check(A(atelier, new EngineState { Found = true }, SceneAction.Revise).Reason == "Checking the scene engine…");
            Check(A(fast, new EngineState { Found = true }, SceneAction.Rebuild).Reason == "Checking the scene engine…");
            var busy = new EngineState { Found = true, Checked = true, AtelierReady = true, JobRunning = true };
            Check(A(atelier, busy, SceneAction.Revise).Reason == "Another scene is being built." && A(fast, busy, SceneAction.Rebuild).Reason == "Another scene is being built.");
            Check(A(atelier, ready, SceneAction.Revise).Reason == null);
            Check(!A(new SceneEntry { Kind = SceneKind.Imported, Folder = "\\P\\i" }, ready, SceneAction.Revise).Visible);
            Check(!A(new SceneEntry { Kind = SceneKind.Atelier, Folder = "\\P\\n" }, ready, SceneAction.Revise).Visible);
            var broken = new SceneEntry { Kind = SceneKind.Fast, Folder = "\\P\\b", Problem = "Needs repair: x", SourcePhoto = "\\P\\b\\source\\photo.jpg" };
            Check(SceneActions.For(broken, ready).Where(x => x.Visible).Select(x => x.Action).SequenceEqual(new[] { SceneAction.Open, SceneAction.Delete }));
            Check(SceneActions.For(new SceneEntry { Kind = SceneKind.Team, Problem = "Needs repair: x" }, ready).Where(x => x.Visible).Select(x => x.Action).SequenceEqual(new[] { SceneAction.Open }));
            var captured = new SceneEntry { Kind = SceneKind.Captured, Folder = "\\P\\c", SourcePhoto = "\\P\\c\\source\\photo.jpg" };
            Check(SceneActions.For(captured, ready).Where(x => x.Visible).Select(x => x.Action)
                .SequenceEqual(new[] { SceneAction.Open, SceneAction.EditPoints, SceneAction.Rename, SceneAction.Delete }));
        });
        Test("library versions come from build.json, then from the title", () =>
        {
            var projects = Path.Combine(temporary, "versions", "Projects");
            UserProject(projects, "titled", p => p.title = "Oda · v3");
            var recorded = UserProject(projects, "recorded", p => p.title = "Oda · v5");
            SceneSource.Write(recorded, new SceneBuildRecord { mode = "atelier", version = 4 });
            var list = SceneLibrary.Build(new TrainingProject[0], projects, null, null);
            Check(list.Single(e => e.Folder.EndsWith("titled")).Version == 3 && list.Single(e => e.Folder.EndsWith("recorded")).Version == 4);
        });
    }

    static void TrashAndRenameTests()
    {
        var t = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        Test("delete moves a scene to the trash and undo brings it back", () =>
        {
            var projects = Path.Combine(temporary, "trash-move", "Projects"); var folder = UserProject(projects, "scene");
            var trashed = SceneTrash.Move(projects, folder, null, t);
            Check(!Directory.Exists(folder) && Path.GetDirectoryName(trashed) == Path.Combine(projects, ".trash") && trashed.EndsWith("scene@20261201T000000Z"));
            Check(SceneTrash.Restore(trashed, projects) == folder && File.Exists(Path.Combine(folder, "project.json")) && !Directory.Exists(trashed));
        });
        Test("the open scene and folders outside Projects cannot be deleted", () =>
        {
            var projects = Path.Combine(temporary, "trash-guard", "Projects"); var folder = UserProject(projects, "scene");
            Reject(() => SceneTrash.Move(projects, folder, folder, t));
            Reject(() => SceneTrash.Move(projects, folder, folder.ToUpperInvariant() + "\\", t));
            Reject(() => SceneTrash.Move(projects, temporary, null, t));
            Reject(() => SceneTrash.Move(projects, Path.Combine(folder, "assets"), null, t));
            Reject(() => SceneTrash.Move(projects, Path.Combine(projects, ".trash"), null, t));
            Reject(() => SceneTrash.Move(projects, Path.Combine(projects, "missing"), null, t));
            Check(Directory.Exists(folder));
        });
        Test("restoring next to a new folder with the same name keeps both", () =>
        {
            var projects = Path.Combine(temporary, "trash-restore", "Projects"); var folder = UserProject(projects, "scene");
            var trashed = SceneTrash.Move(projects, folder, null, t); Directory.CreateDirectory(folder);
            Check(SceneTrash.Restore(trashed, projects) == folder + "-restored" && Directory.Exists(folder));
            Reject(() => SceneTrash.Restore(folder, projects));
        });
        Test("deleting two scenes with the same name in the same second keeps both", () =>
        {
            var projects = Path.Combine(temporary, "trash-twice", "Projects");
            var first = SceneTrash.Move(projects, UserProject(projects, "scene"), null, t);
            var second = SceneTrash.Move(projects, UserProject(projects, "scene"), null, t);
            Check(first != second && Directory.Exists(first) && Directory.Exists(second));
            Check(SceneTrash.Restore(second, projects) == Path.Combine(projects, "scene"));
        });
        Test("purge removes only trash older than 30 days", () =>
        {
            var projects = Path.Combine(temporary, "trash-purge", "Projects");
            SceneTrash.Move(projects, UserProject(projects, "old"), null, t.AddDays(-31));
            SceneTrash.Move(projects, UserProject(projects, "new"), null, t.AddDays(-2));
            Directory.CreateDirectory(Path.Combine(projects, ".trash", "no-stamp"));
            Check(SceneTrash.Purge(projects, t, TimeSpan.FromDays(30)) == 1 && Directory.GetDirectories(Path.Combine(projects, ".trash")).Length == 2);
            Check(SceneTrash.Purge(Path.Combine(temporary, "trash-none"), t, TimeSpan.FromDays(30)) == 0);
        });
        Test("rename writes only the title, atomically, and validates it", () =>
        {
            var dir = UserProject(Path.Combine(temporary, "rename", "Projects"), "scene");
            var before = TrainingJson.Read<TrainingProject>(File.ReadAllText(Path.Combine(dir, "project.json")));
            ProjectStore.Rename(dir, "  Yeni ad · v2 "); var after = ProjectStore.Open(dir);
            Check(after.title == "Yeni ad · v2"); before.title = after.title; Check(TrainingJson.Write(before) == TrainingJson.Write(after));
            Check(File.Exists(Path.Combine(dir, "project.previous.json")));
            Reject(() => ProjectStore.Rename(dir, "  ")); Reject(() => ProjectStore.Rename(dir, new string('x', 101)));
            Check(ProjectStore.Open(dir).title == "Yeni ad · v2" && !Directory.GetFiles(dir).Any(f => f.EndsWith(".tmp")));
        });
    }

    static void CameraAndLayoutTests()
    {
        Test("easing curves match the spec", () =>
        {
            Check(Math.Abs(Easing.Camera(.5f) - .5f) < 1e-3f && Easing.Camera(0) == 0 && Easing.Camera(1) == 1 && Easing.Camera(.25f) < .1f);
            Check(Easing.Arrive(.5f) > .9f && Easing.Arrive(0) == 0 && Easing.Arrive(1) == 1 && Easing.Camera(-1) == 0 && Easing.Camera(2) == 1);
            float last = 0; for (int i = 1; i <= 100; i++) { var v = Easing.Camera(i / 100f); Check(v >= last); last = v; }
            Check(Math.Abs(Easing.CubicBezier(0, 0, 1, 1, .3f) - .3f) < 1e-3f); // linear control points give a straight line
        });
        Test("close-up pose looks at the point from its area camera", () =>
        {
            var area = new Pose { position = new[] { 0f, 1.6f, 4f }, target = new[] { 0f, 1f, 0f }, fovDegrees = 55 };
            var pose = CloseUpPose.For(new[] { 1f, 1f, 0f }, area, new Pose());
            Check(pose.position.SequenceEqual(area.position) && pose.target.SequenceEqual(new[] { 1f, 1f, 0f }) && pose.fovDegrees == 55);
            Check(CloseUpPose.For(new[] { 0f, 1.6f, 4.1f }, area, new Pose()).target.SequenceEqual(area.target));
            var fallback = CloseUpPose.For(new[] { 1f, 1f, 0f }, null, new Pose());
            Check(fallback.fovDegrees == 45 && fallback.position.SequenceEqual(new Pose().position));
            Check(CloseUpPose.For(new[] { 0f, 1.65f, 4.55f }, null, new Pose()).target.SequenceEqual(new[] { 0f, 1.65f, 5.5f }));
        });
        Test("framing puts the point at 58% across and 46% down", () =>
        {
            var pose = new Pose { position = new[] { 0f, 1.6f, 4f }, target = new[] { 1f, 1f, 0f }, fovDegrees = 55 };
            var framed = CloseUpPose.Framed(pose, .58f, .46f, 16f / 9f);
            var (x, y) = CloseUpPose.Project(framed, pose.target, 16f / 9f);
            Check(Math.Abs(x - .58f) < .005f && Math.Abs(y - .46f) < .005f, x + "," + y);
            Check(framed.position.SequenceEqual(pose.position) && framed.fovDegrees == 55);
            var front = new Pose { position = new[] { 0f, 0f, 5f }, target = new[] { 0f, 0f, 0f }, fovDegrees = 60 };
            Check(CloseUpPose.Project(front, new[] { 1f, 0f, 0f }, 1).x > .5f && CloseUpPose.Project(front, new[] { 0f, 1f, 0f }, 1).y < .5f);
            var (cx, cy) = CloseUpPose.Project(front, new[] { 0f, 0f, 0f }, 1); Check(Math.Abs(cx - .5f) < 1e-4f && Math.Abs(cy - .5f) < 1e-4f);
        });
        Test("cards sit beside the point and never enter the keep-out zones", () =>
        {
            var screen = new ScreenRect(0, 0, 1440, 900); var card = new ScreenSize(340, 220);
            var keepOut = new[] { new ScreenRect(0, 0, 1440, 64), new ScreenRect(0, 64, 640, 560), new ScreenRect(0, 690, 1250, 210), new ScreenRect(1250, 620, 190, 280) };
            var right = CardPlacement.Place(new ScreenPoint(835, 414), card, screen, keepOut);
            Check(right.Kind == CardKind.Card && right.Rect.X > 835 && !keepOut.Any(k => k.Intersects(right.Rect)) && screen.Contains(right.Rect));
            var left = CardPlacement.Place(new ScreenPoint(1300, 300), card, screen, keepOut);
            Check(left.Kind == CardKind.Card && left.Rect.Right < 1300 && !keepOut.Any(k => k.Intersects(left.Rect)));
            var label = CardPlacement.Place(new ScreenPoint(700, 600), card, new ScreenRect(0, 0, 1280, 720), keepOut);
            Check(label.Kind == CardKind.LabelOnly && label.Rect.Width == 260 && label.Rect.Height == 36 && label.Rect.Bottom <= 600);
            Check(new ScreenRect(0, 0, 10, 10).Intersects(new ScreenRect(5, 5, 10, 10)) && !new ScreenRect(0, 0, 10, 10).Intersects(new ScreenRect(10, 0, 5, 5)));
        });
    }

    static void ReviseCommandTests()
    {
        Test("revise command line quotes paths and allows at most three photos", () =>
        {
            Check(SceneEngine.ReviseArguments(@"\P\my scene", @"\T\r.txt", new[] { @"\a b.jpg" }, "Oda · v2") ==
                  "-m web.engine revise --project \"\\P\\my scene\" --request-file \\T\\r.txt --photo \"\\a b.jpg\" --title \"Oda · v2\"");
            Check(SceneEngine.ReviseArguments(@"\P\x", null, new[] { @"\1.jpg", @"\2.jpg" }, "") == "-m web.engine revise --project \\P\\x --photo \\1.jpg --photo \\2.jpg");
            Reject(() => SceneEngine.ReviseArguments(@"\P", @"\r.txt", new[] { "1", "2", "3", "4" }, "x"));
            Check(!SceneEngine.CanRevise("  ", 0) && SceneEngine.CanRevise("", 1) && SceneEngine.CanRevise("Add a lamp", 0) && !SceneEngine.CanRevise(null, 0));
        });
        Test("a revision result reports its job folder and dropped points", () =>
        {
            var job = new SceneJob();
            job.Apply("{\"type\":\"result\",\"title\":\"Oda · v2\",\"studio_dir\":\"/P/y\",\"job_dir\":\"/E/output/_atelier/abc\",\"dropped\":[\"Bed\",\"Lamp\"]}");
            job.Exited(0);
            Check(job.Succeeded && job.JobFolder == "/E/output/_atelier/abc" && job.Dropped.SequenceEqual(new[] { "Bed", "Lamp" }));
            var plain = new SceneJob(); plain.Apply("{\"type\":\"result\",\"title\":\"x\",\"studio_dir\":\"/P/x\"}");
            Check(plain.Dropped.Count == 0 && plain.JobFolder == null && new SceneJob().Dropped.Count == 0);
        });
        Test("video command line quotes paths and omits a blank title", () =>
        {
            Check(SceneEngine.VideoArguments(@"\V\my room.mp4", "Student room") ==
                  "-m web.engine run --mode video --video \"\\V\\my room.mp4\" --title \"Student room\"");
            Check(SceneEngine.VideoArguments(@"\V\my room.mp4", "Student room", true) ==
                  "-m web.engine run --mode video --video \"\\V\\my room.mp4\" --title \"Student room\" --finish");
            Check(SceneEngine.VideoArguments(@"\V\my room.mp4", "   ") ==
                  "-m web.engine run --mode video --video \"\\V\\my room.mp4\"");
            Check(SceneEngine.VideoArguments(@"\V\room.mov", null) ==
                  "-m web.engine run --mode video --video \\V\\room.mov");
        });
        Test("a video job records five stages, voice and the folder without job_dir", () =>
        {
            var job = new SceneJob { Mode = "video" };
            for (int n = 1; n <= 5; n++)
                job.Apply("{\"type\":\"stage_shot\",\"stage\":" + n + ",\"name\":\"" + SceneEngine.VideoStageNames[n - 1] + "\",\"seconds\":" + (n * 10) + "}");
            job.Apply("{\"type\":\"voice\",\"text\":\"Cleaning up the room\"}");
            job.Apply("{\"type\":\"result\",\"title\":\"Student room\",\"studio_dir\":\"/P/room\"}");
            job.Exited(0);
            Check(job.Finished && job.Succeeded && job.Stages.Count == 5 && job.LatestStage == 5);
            Check(job.Voice == "Cleaning up the room" && job.StudioFolder == "/P/room" && job.JobFolder == null && job.Progress == 1);
        });
        Test("a finishing video job records nine stages while photo jobs cap at seven", () =>
        {
            Check(SceneEngine.VideoNames(false).Length == 5 && SceneEngine.VideoNames(true).Length == 9);
            var ends = SceneEngine.VideoEnds(true);
            Check(ends.Length == 9 && ends[ends.Length - 1] == 1);
            for (int i = 1; i < ends.Length; i++) Check(ends[i] > ends[i - 1]);

            var job = new SceneJob { Mode = "video" };
            job.Apply("{\"type\":\"started\",\"job_id\":\"a\",\"mode\":\"video\",\"finish\":true}");
            var names = SceneEngine.VideoNames(true);
            for (int n = 1; n <= 9; n++)
                job.Apply("{\"type\":\"stage_shot\",\"stage\":" + n + ",\"name\":\"" + names[n - 1] + "\",\"seconds\":" + (n * 10) + "}");
            Check(job.Finish && job.Stages.Count == 9 && job.LatestStage == 9);

            var photo = new SceneJob { Mode = "atelier" };
            photo.Apply("{\"type\":\"stage_shot\",\"stage\":7,\"name\":\"Camera\",\"seconds\":10}");
            photo.Apply("{\"type\":\"stage_shot\",\"stage\":8,\"name\":\"Extra\",\"seconds\":10}");
            Check(photo.Stages.Count == 1 && photo.LatestStage == 7);

            var skipped = new SceneJob { Mode = "video" };
            skipped.Apply("{\"type\":\"started\",\"job_id\":\"b\",\"mode\":\"video\",\"finish\":true}");
            skipped.Apply("{\"type\":\"stage_shot\",\"stage\":5,\"name\":\"Making the scene\",\"seconds\":10}");
            skipped.Apply("{\"type\":\"stage_skip\",\"stage\":6,\"name\":\"Colour\"}");
            Check(skipped.Stages[6].Skipped && skipped.LatestStage == 6 && !skipped.Stages[5].Skipped);
            skipped.Apply("{\"type\":\"stage_skip\",\"stage\":10,\"name\":\"Extra\"}");
            Check(skipped.Stages.Count == 2);
        });
    }

    static void PikoLanguageTests()
    {
        Test("every Piko text exists in English and Turkish", () =>
        {
            Check(PikoText.Keys.Count >= 20);
            foreach (var key in PikoText.Keys)
                Check(!string.IsNullOrWhiteSpace(PikoText.Get(PikoLanguage.English, key)) && !string.IsNullOrWhiteSpace(PikoText.Get(PikoLanguage.Turkish, key)), key);
            Check(PikoText.Parse("tr") == PikoLanguage.Turkish && PikoText.Parse("de") == PikoLanguage.English && PikoText.Parse(null) == PikoLanguage.English);
            Check(PikoText.Code(PikoLanguage.Turkish) == "tr" && PikoText.Code(PikoLanguage.English) == "en");
            Check(PikoText.Format(PikoLanguage.Turkish, "took", "Yatak", "Açıklama") == "Seni 'Yatak' bilgi noktasına götürdüm. Açıklama");
            Reject(() => PikoText.Get(PikoLanguage.English, "no-such-text"));
        });
        Test("Piko's portrait takes every text from the table", () =>
        {
            var source = File.ReadAllText(Path.Combine(root, "Assets", "_Project", "Desktop", "Runtime", "PikoPortrait.cs"));
            var used = System.Text.RegularExpressions.Regex.Matches(source, @"\bT\(""(\w+)""").Select(m => m.Groups[1].Value).Distinct().ToList();
            Check(used.Count >= 20, used.Count.ToString());
            foreach (var key in used) Check(PikoText.Keys.Contains(key), key);
            foreach (System.Text.RegularExpressions.Match literal in System.Text.RegularExpressions.Regex.Matches(source, "\"(?:[^\"\\\\]|\\\\.)*\""))
                Check(literal.Value.IndexOfAny("çğıöşüÇĞİÖŞÜ".ToCharArray()) < 0, literal.Value);
        });
        Test("the Gemini instruction follows the chosen language", () =>
        {
            var en = PikoGeminiPayload.BuildSystemInstruction(null, PikoLanguage.English);
            Check(en.Contains("Answer in English unless the user writes in another language.") && !en.Contains("Sen 'Piko'"));
            Check(PikoGeminiPayload.BuildSystemInstruction(null, PikoLanguage.Turkish).Contains("Sen 'Piko'"));
            Check(PikoGeminiPayload.BuildSystemInstruction(null) == PikoGeminiPayload.BuildSystemInstruction(null, PikoLanguage.Turkish));
            Check(PikoGeminiPayload.BuildRequestJson(null, new List<PikoChatMessage>(), PikoLanguage.English).Contains("Answer in English"));
            var quiz = new List<PikoChatMessage> { new PikoChatMessage { role = "user", text = "quiz me" } };
            var english = PikoGeminiPayload.BuildRequestJson(null, quiz, PikoLanguage.English);
            Check(english.Contains("System note") && !english.Contains("Sistem Notu"));
        });
        Test("a key from the environment is never written to piko-ai.json", () =>
        {
            var file = Path.Combine(temporary, "piko", "piko-ai.json");
            WithSecrets(store =>
            {
                Check(PikoAiConfig.KeyFromEnvironment());
                Check(PikoAiConfig.Load(file).apiKey == "env-key-123" && !PikoAiConfig.HasStoredKey() && !File.Exists(file));
                PikoAiConfig.StoreKey(" typed-key ");
                Check(PikoAiConfig.HasStoredKey() && store.Read("gemini") == "typed-key" && !File.Exists(file));
                Check(PikoAiConfig.Load(file).apiKey == "typed-key");
                PikoAiConfig.StoreKey("");
                Check(!PikoAiConfig.HasStoredKey() && PikoAiConfig.Load(file).apiKey == "env-key-123");
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllText(file, "{\"apiKey\":\"\",\"model\":\"gemini-2.5-flash\"}");
                var migrated = PikoAiConfig.Load(file);
                Check(migrated.apiKey == "env-key-123" && migrated.model == PikoAiConfig.DefaultModel);
                var rewritten = File.ReadAllText(file);
                Check(rewritten.Contains(PikoAiConfig.DefaultModel) && !rewritten.Contains("apiKey") && !rewritten.Contains("env-key-123"));
                File.WriteAllText(file, "{\"model\":\"gemini-3.5-flash-lite\"}");
                PikoAiConfig.StoreKey("new");
                var reread = PikoAiConfig.Load(file);
                Check(reread.model == PikoAiConfig.FallbackModel && reread.apiKey == "new");
                Check(!File.ReadAllText(file).Contains("new"));
            }, geminiEnv: "env-key-123");
        });
        Test("stored key returns the store key only", () =>
        {
            WithSecrets(_ =>
            {
                Check(PikoAiConfig.StoredKey() == "");
                PikoAiConfig.StoreKey(" saved-key ");
                Check(PikoAiConfig.StoredKey() == "saved-key");
                PikoAiConfig.StoreKey("");
                Check(PikoAiConfig.StoredKey() == "");
                PikoAiConfig.Secrets = null;
                Check(PikoAiConfig.StoredKey() == "" && !PikoAiConfig.HasStoredKey());
                Reject(() => PikoAiConfig.StoreKey("x"));
            }, geminiEnv: "env-key-123");
        });
        Test("migration from piko-ai.json moves plain key to store and backs up old file", () =>
        {
            var dir = Path.Combine(temporary, "piko-migrate");
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, "piko-ai.json");
            var oldContent = "{\"apiKey\":\" legacy-key \",\"model\":\"gemini-3.5-flash-lite\"}";
            File.WriteAllText(file, oldContent);
            WithSecrets(store =>
            {
                var config = PikoAiConfig.Load(file);
                Check(config.apiKey == "legacy-key" && config.model == PikoAiConfig.FallbackModel);
                Check(store.Read("gemini") == "legacy-key" && PikoAiConfig.StoredKey() == "legacy-key");
                var rewritten = File.ReadAllText(file);
                Check(!rewritten.Contains("apiKey") && !rewritten.Contains("legacy-key") && rewritten.Contains(PikoAiConfig.FallbackModel));
                Check(File.Exists(file + ".bak") && File.ReadAllText(file + ".bak") == oldContent);
                Check(File.Exists(file + ".migrated"));
            });
        });
        Test("store wins when both store and piko-ai.json hold a key", () =>
        {
            var dir = Path.Combine(temporary, "piko-store-wins");
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, "piko-ai.json");
            var oldContent = "{\"apiKey\":\"plain-key\",\"model\":\"gemini-3.5-flash-lite\"}";
            File.WriteAllText(file, oldContent);
            WithSecrets(store =>
            {
                store.Write("gemini", "store-key");
                var config = PikoAiConfig.Load(file);
                Check(config.apiKey == "store-key" && config.model == PikoAiConfig.FallbackModel);
                Check(store.Read("gemini") == "store-key");
                var rewritten = File.ReadAllText(file);
                Check(!rewritten.Contains("apiKey") && !rewritten.Contains("plain-key"));
                Check(File.Exists(file + ".bak") && File.ReadAllText(file + ".bak") == oldContent);
            });
        });
        Test("delete, restart, key stays deleted", () =>
        {
            var dir = Path.Combine(temporary, "piko-delete-restart");
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, "piko-ai.json");
            File.WriteAllText(file, "{\"apiKey\":\"legacy-key\",\"model\":\"gemini-3.5-flash\"}");
            WithSecrets(_ =>
            {
                Check(PikoAiConfig.Load(file).apiKey == "legacy-key");
                PikoAiConfig.StoreKey("");
                var restarted = PikoAiConfig.Load(file);
                Check(!PikoAiConfig.HasStoredKey() && restarted.apiKey == "");
                Check(!File.ReadAllText(file).Contains("legacy-key"));
            });
        });
        Test("older build writing a plain key after delete leaves file untouched and ignores key", () =>
        {
            var dir = Path.Combine(temporary, "piko-older-build");
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, "piko-ai.json");
            File.WriteAllText(file, "{\"apiKey\":\"first-key\",\"model\":\"gemini-3.5-flash\"}");
            WithSecrets(_ =>
            {
                Check(PikoAiConfig.Load(file).apiKey == "first-key");
                PikoAiConfig.StoreKey("");
                var olderJson = "{\"apiKey\":\"readded-key\",\"model\":\"gemini-3.5-flash-lite\"}";
                File.WriteAllText(file, olderJson);
                var loaded = PikoAiConfig.Load(file);
                Check(File.ReadAllText(file) == olderJson);
                Check(!PikoAiConfig.HasStoredKey() && loaded.apiKey == "" && loaded.model == PikoAiConfig.FallbackModel);
            });
        });
        Test("a failing or lossy secret store leaves the plain key in piko-ai.json", () =>
        {
            foreach (var mode in new[] { "throw", "drop" })
            {
                var dir = Path.Combine(temporary, "piko-store-" + mode);
                Directory.CreateDirectory(dir);
                var file = Path.Combine(dir, "piko-ai.json");
                var oldContent = "{\"apiKey\":\"keep-key\",\"model\":\"gemini-3.5-flash\"}";
                File.WriteAllText(file, oldContent);
                WithSecrets(store =>
                {
                    store.Fail = mode;
                    PikoAiConfig.Load(file);
                    Check(File.ReadAllText(file) == oldContent && !File.Exists(file + ".migrated") && !File.Exists(file + ".bak"));
                    store.Fail = null;
                    Check(PikoAiConfig.Load(file).apiKey == "keep-key" && store.Read("gemini") == "keep-key");
                });
            }
        });
        Test("Remove key deletes piko-ai.json.bak and a plain apiKey, and survives a copy it cannot delete", () =>
        {
            var file = PikoAiConfig.ConfigFilePath; // under WORKPLACE_STUDIO_DATA, which Main points at a temporary folder
            Check(file.StartsWith(temporary, StringComparison.OrdinalIgnoreCase));
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            var oldContent = "{\"apiKey\":\"fake-remove-key\",\"model\":\"gemini-3.5-flash\"}";
            File.WriteAllText(file, oldContent);
            WithSecrets(store =>
            {
                PikoAiConfig.Load(file);
                Check(File.Exists(file + ".bak") && store.Read("gemini") == "fake-remove-key");
                Check(PikoAiConfig.StoreKey(""));
                Check(!File.Exists(file + ".bak") && store.Read("gemini") == null && !File.ReadAllText(file).Contains("fake-remove-key"));
                // An older build left a plain key behind, and the backup cannot be deleted (a folder in its place).
                File.WriteAllText(file, oldContent);
                Directory.CreateDirectory(file + ".bak"); File.WriteAllText(Path.Combine(file + ".bak", "x"), "x");
                Check(!PikoAiConfig.StoreKey(""));
                Check(Directory.Exists(file + ".bak") && File.ReadAllText(file) == oldContent);
                Directory.Delete(file + ".bak", true);
                Check(PikoAiConfig.StoreKey("") && !File.ReadAllText(file).Contains("fake-remove-key"));
            });
        });
    }

    static void WithSecrets(Action<MemorySecrets> body, string geminiEnv = null)
    {
        var prevGemini = Environment.GetEnvironmentVariable("GEMINI_API_KEY");
        var prevPiko = Environment.GetEnvironmentVariable("PIKO_API_KEY");
        var store = new MemorySecrets();
        PikoAiConfig.Secrets = store;
        Environment.SetEnvironmentVariable("GEMINI_API_KEY", geminiEnv);
        Environment.SetEnvironmentVariable("PIKO_API_KEY", null);
        try { body(store); }
        finally
        {
            PikoAiConfig.Secrets = null;
            Environment.SetEnvironmentVariable("GEMINI_API_KEY", prevGemini);
            Environment.SetEnvironmentVariable("PIKO_API_KEY", prevPiko);
        }
    }

    sealed class MemorySecrets : ISecretStore
    {
        readonly Dictionary<string, string> keys = new Dictionary<string, string>();
        public string Read(string provider) => keys.TryGetValue(CheckProvider(provider), out var value) ? value : null;
        public string Fail; // "throw": Write fails; "drop": Write keeps nothing
        public void Write(string provider, string key)
        {
            CheckProvider(provider);
            if (Fail == "throw") throw new InvalidOperationException("store failed");
            if (Fail == "drop") return;
            var trimmed = key?.Trim() ?? "";
            if (trimmed.Length == 0) keys.Remove(provider); else keys[provider] = trimmed;
        }
        public void Delete(string provider) => keys.Remove(CheckProvider(provider));
        static string CheckProvider(string provider)
        {
            if (provider != "gemini" && provider != "claude") throw new ArgumentException(provider);
            return provider;
        }
    }
}
