using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace WorkplaceStudio.Core
{
    // source/build.json: how a scene was made. The project opens without it.
    [Serializable] public sealed class SceneBuildRecord
    {
        public int formatVersion = 1;
        public string mode;                 // "atelier" | "fast"
        public DateTime createdUtc;
        public string request = "";
        public List<string> photos = new List<string>();   // relative to the project folder, e.g. "source/photo.jpg"
        public List<SceneStageRecord> stages = new List<SceneStageRecord>();
        public int version = 1;
        public string derivedFrom;          // id of the project this one was made from
        public string atelierJob;
    }

    [Serializable] public sealed class SceneStageRecord
    {
        public int number;
        public string name, voice;
    }

    // What a finished engine job (or an old job folder) left behind.
    public sealed class SceneJobSources
    {
        public string Mode, Request, JobId, JobFolder, DerivedFrom;
        public int Version = 1;
        public IReadOnlyList<string> Photos = new string[0];
        public IReadOnlyList<SceneStage> Stages = new SceneStage[0];
    }

    // The source/ folder Studio keeps next to project.json: photos, layer shots, the Blender script and build.json.
    public static class SceneSource
    {
        public const string Folder = "source";
        public const int StageCount = 7;
        static readonly string[] PhotoExtensions = { ".jpg", ".jpeg", ".png", ".webp" };

        public static SceneBuildRecord Read(string projectFolder)
        {
            var file = Path.Combine(projectFolder, Folder, "build.json");
            try
            {
                if (!File.Exists(file) || new FileInfo(file).Length > 256 * 1024) return null;
                return JsonConvert.DeserializeObject<SceneBuildRecord>(File.ReadAllText(file));
            }
            catch (Exception error) when (error is IOException || error is JsonException || error is UnauthorizedAccessException) { return null; }
        }

        public static void Write(string projectFolder, SceneBuildRecord record) =>
            AtomicFile.WriteAllText(Path.Combine(projectFolder, Folder, "build.json"), JsonConvert.SerializeObject(record, Formatting.Indented));

        public static string Photo(string projectFolder) => Existing(projectFolder, "photo");

        public static IReadOnlyList<string> Photos(string projectFolder)
        {
            var photos = new List<string>();
            for (int n = 1; n <= 16; n++)
            {
                var photo = Existing(projectFolder, n == 1 ? "photo" : "photo-" + n);
                if (photo == null) break;
                photos.Add(photo);
            }
            return photos;
        }

        public static IReadOnlyList<string> Stages(string projectFolder) =>
            Enumerable.Range(1, StageCount).Select(n => Path.Combine(projectFolder, Folder, "stage-" + n + ".jpg")).Where(File.Exists).ToList();

        public static string ScenePy(string projectFolder)
        {
            var file = Path.Combine(projectFolder, Folder, "scene.py");
            return File.Exists(file) ? file : null;
        }

        // Copies a job's photos, layer shots and Blender script into source/ and writes build.json.
        // Nothing that already exists is overwritten.
        public static void SaveFromJob(string projectFolder, SceneJobSources sources)
        {
            var folder = Path.Combine(projectFolder, Folder);
            Directory.CreateDirectory(folder);
            var photos = new List<string>();
            var given = sources.Photos ?? new string[0];
            for (int i = 0; i < given.Count; i++)
            {
                var name = i == 0 ? "photo" : "photo-" + (i + 1);
                var existing = Existing(projectFolder, name);
                if (existing == null && File.Exists(given[i]))
                {
                    var extension = Path.GetExtension(given[i]).ToLowerInvariant();
                    if (!PhotoExtensions.Contains(extension)) continue;
                    existing = Path.Combine(folder, name + extension);
                    File.Copy(given[i], existing);
                }
                if (existing != null) photos.Add(Folder + "/" + Path.GetFileName(existing));
            }
            foreach (var stage in sources.Stages ?? new SceneStage[0])
            {
                if (stage == null || stage.Number < 1 || stage.Number > StageCount || !File.Exists(stage.ImagePath)) continue;
                var target = Path.Combine(folder, "stage-" + stage.Number + ".jpg");
                if (!File.Exists(target)) File.Copy(stage.ImagePath, target);
            }
            if (!string.IsNullOrEmpty(sources.JobFolder))
            {
                var script = Path.Combine(sources.JobFolder, "scene.py");
                var target = Path.Combine(folder, "scene.py");
                if (File.Exists(script) && !File.Exists(target)) File.Copy(script, target);
            }
            if (File.Exists(Path.Combine(folder, "build.json"))) return;
            Write(projectFolder, new SceneBuildRecord
            {
                mode = sources.Mode, createdUtc = DateTime.UtcNow, request = sources.Request ?? "", photos = photos,
                stages = (sources.Stages ?? new SceneStage[0]).Where(stage => stage != null)
                    .Select(stage => new SceneStageRecord { number = stage.Number, name = stage.Name, voice = stage.Voice }).ToList(),
                version = Math.Max(1, sources.Version), derivedFrom = sources.DerivedFrom, atelierJob = sources.JobId
            });
        }

        static string Existing(string projectFolder, string name) =>
            PhotoExtensions.Select(extension => Path.Combine(projectFolder, Folder, name + extension)).FirstOrDefault(File.Exists);
    }
}
