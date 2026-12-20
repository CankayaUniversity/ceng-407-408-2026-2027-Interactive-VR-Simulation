using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace WorkplaceStudio.Core
{
    public enum SceneKind { Team, Atelier, Fast, Imported, Captured }

    // One scene in the strip and the library: a team scene from the catalogue or a saved project folder.
    public sealed class SceneEntry
    {
        public string Key, Title, EnvironmentId, ProjectId;
        public SceneKind Kind;
        public string Folder;                       // null for team scenes
        public int Points, Areas, Version = 1;
        public DateTime? LastOpenedUtc;
        public DateTime ChangedUtc;
        public string Thumbnail, SourcePhoto;
        public IReadOnlyList<string> Stages = new string[0];
        public string Problem;                      // set when the project cannot be read
        public bool IsUserScene => Folder != null;
    }

    public static class SceneLibrary
    {
        const long MaxProjectFile = 2 * 1024 * 1024;

        public static List<SceneEntry> Build(IReadOnlyList<TrainingProject> team, string projectsDirectory, RecentScenes recent, string thumbnailsDirectory)
        {
            recent = recent ?? new RecentScenes();
            var teamIds = new HashSet<string>((team ?? new TrainingProject[0]).Select(p => p.environmentId), StringComparer.OrdinalIgnoreCase);
            var all = new List<SceneEntry>();
            foreach (var project in team ?? new TrainingProject[0])
            {
                var key = SceneKeys.Team(project.environmentId);
                all.Add(new SceneEntry
                {
                    Key = key, Title = project.title, EnvironmentId = project.environmentId, ProjectId = project.id, Kind = SceneKind.Team,
                    Points = project.editor?.hotspots?.Count ?? 0, Areas = project.editor?.zones?.Count ?? 0,
                    LastOpenedUtc = recent.Opened(key), Thumbnail = ExistingFile(thumbnailsDirectory, project.environmentId + ".jpg")
                });
            }
            if (Directory.Exists(projectsDirectory))
                foreach (var folder in Directory.GetDirectories(projectsDirectory).OrderBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase))
                {
                    var name = Path.GetFileName(folder);
                    if (name.StartsWith(".") || !File.Exists(Path.Combine(folder, "project.json"))) continue;
                    all.Add(UserScene(folder, recent, teamIds));
                }
            var timed = all.Where(e => e.IsUserScene || e.LastOpenedUtc != null).OrderByDescending(SortTime).ToList();
            return timed.Concat(all.Where(e => !e.IsUserScene && e.LastOpenedUtc == null)).ToList();
        }

        public static SceneKind KindOf(TrainingProject project, SceneBuildRecord record, ISet<string> teamIds)
        {
            if (project?.splatFile != null) return SceneKind.Captured;
            if (record?.mode == "atelier") return SceneKind.Atelier;
            if (record?.mode == "fast") return SceneKind.Fast;
            var author = project?.attribution?.author ?? "";
            if (author.IndexOf("Claude", StringComparison.OrdinalIgnoreCase) >= 0) return SceneKind.Atelier;
            if (author.IndexOf("Yerel AI", StringComparison.OrdinalIgnoreCase) >= 0 || author.IndexOf("Local AI", StringComparison.OrdinalIgnoreCase) >= 0) return SceneKind.Fast;
            if (project?.environmentId != null && teamIds != null && teamIds.Contains(project.environmentId)) return SceneKind.Team;
            return SceneKind.Imported;
        }

        public static string Ago(DateTime thenUtc, DateTime nowUtc)
        {
            var age = nowUtc - thenUtc;
            if (age.TotalMinutes < 1) return "just now";
            if (age.TotalMinutes < 60) return (int)age.TotalMinutes + " min ago";
            if (age.TotalHours < 24) return (int)age.TotalHours + " h ago";
            if (age.TotalHours < 48) return "yesterday";
            if (age.TotalDays < 7) return (int)age.TotalDays + " days ago";
            return thenUtc.ToString("d MMM", CultureInfo.InvariantCulture);
        }

        // The library's two lines under a scene: "Detailed · v2 · 12 points · 4 areas" (a saved copy of a team scene is
        // "Team · copy", a splat room without points only "Captured room", one that cannot be read "Needs repair") and
        // "opened 2 h ago" or "never opened".
        public static string Details(SceneEntry entry)
        {
            if (entry.Problem != null) return "Needs repair";
            var kind = KindText(entry) + (entry.Version > 1 ? " · v" + entry.Version : "");
            if (entry.Kind == SceneKind.Captured && entry.Points == 0 && entry.Areas == 0) return kind;
            return kind + " · " + Count(entry.Points, "point") + " · " + Count(entry.Areas, "area");
        }

        public static string Opened(SceneEntry entry, DateTime nowUtc) =>
            entry.LastOpenedUtc is DateTime opened ? "opened " + Ago(opened, nowUtc) : "never opened";

        public static string KindText(SceneEntry entry)
        {
            switch (entry.Kind)
            {
                case SceneKind.Team: return entry.IsUserScene ? "Team · copy" : "Team";
                case SceneKind.Atelier: return "Detailed";
                case SceneKind.Fast: return "Quick";
                case SceneKind.Captured: return "Captured room";
                default: return "Imported";
            }
        }

        static string Count(int count, string word) => count + " " + word + (count == 1 ? "" : "s");

        static SceneEntry UserScene(string folder, RecentScenes recent, ISet<string> teamIds)
        {
            var key = SceneKeys.Folder(folder);
            var manifest = Path.Combine(folder, "project.json");
            var entry = new SceneEntry
            {
                Key = key, Folder = folder, Title = Path.GetFileName(folder), Kind = SceneKind.Imported, LastOpenedUtc = recent.Opened(key),
                ChangedUtc = File.GetLastWriteTimeUtc(manifest), Thumbnail = ExistingFile(folder, "thumbnail.jpg")
            };
            var record = SceneSource.Read(folder);
            try
            {
                if (new FileInfo(manifest).Length > MaxProjectFile) throw new InvalidDataException("the project file is too large");
                var project = TrainingJson.Read<TrainingProject>(File.ReadAllText(manifest, Encoding.UTF8));
                TrainingValidation.Project(project);
                entry.Title = project.title; entry.EnvironmentId = project.environmentId; entry.ProjectId = project.id;
                entry.Kind = KindOf(project, record, teamIds);
                entry.Points = project.editor?.hotspots?.Count ?? 0; entry.Areas = project.editor?.zones?.Count ?? 0;
                if (!File.Exists(LocalPaths.Resolve(folder, project.modelFile))) entry.Problem = "Needs repair: the model file is missing";
                else if (project.splatFile != null && !File.Exists(LocalPaths.Resolve(folder, project.splatFile))) entry.Problem = "Needs repair: the splat file is missing";
            }
            catch (Exception error)
            {
                entry.Problem = "Needs repair: " + error.Message;
                entry.Kind = KindOf(null, record, teamIds);
            }
            entry.Version = record?.version ?? SceneVersions.VersionOf(entry.Title);
            entry.SourcePhoto = SceneSource.Photo(folder);
            entry.Stages = SceneSource.Stages(folder);
            return entry;
        }

        static DateTime SortTime(SceneEntry entry)
        {
            var opened = entry.LastOpenedUtc ?? DateTime.MinValue;
            return entry.IsUserScene && entry.ChangedUtc > opened ? entry.ChangedUtc : opened;
        }

        static string ExistingFile(string folder, string name)
        {
            if (string.IsNullOrEmpty(folder)) return null;
            var file = Path.Combine(folder, name);
            return File.Exists(file) ? file : null;
        }
    }

    // The scene behind the home screen: the most recent one that still opens, else the nursing room, else any team scene.
    public static class HomeBackdrop
    {
        public const string NursingKey = "team:nursing-skills-room";

        public static SceneEntry Choose(RecentScenes recent, IReadOnlyList<SceneEntry> scenes)
        {
            foreach (var key in recent?.Keys ?? new string[0])
            {
                var scene = scenes.FirstOrDefault(s => SceneKeys.Same(s.Key, key));
                if (scene != null && scene.Problem == null) return scene;
            }
            return scenes.FirstOrDefault(s => s.Key == NursingKey) ?? scenes.FirstOrDefault(s => !s.IsUserScene);
        }
    }
}
