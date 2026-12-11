using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
        Test("recent scenes keep the newest first without duplicates, capped at 50", () =>
        {
            var t = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc); var recent = new RecentScenes();
            recent.Touch("team:a", t); recent.Touch("folder:C:\\P\\x", t.AddMinutes(1)); recent.Touch("TEAM:A", t.AddMinutes(2));
            Check(recent.Last == "team:a" && recent.Keys.Count == 2 && recent.Opened("folder:C:\\P\\x") == t.AddMinutes(1));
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
    }
}
