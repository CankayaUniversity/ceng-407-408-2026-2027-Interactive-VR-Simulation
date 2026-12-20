using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace WorkplaceStudio.Core
{
    // Finds the sources of a scene made before Studio kept source/: the Atelier job folder or the Fast upload.
    public static class SourceLocator
    {
        static readonly Regex AtelierId = new Regex("-atolye-([0-9a-f]{6})$");
        static readonly Regex SafeId = new Regex("^[A-Za-z0-9_-]{1,100}$");
        static readonly string[] StageNames = { "form", "colour", "material", "light", "detail", "atmosphere", "camera" };

        public static SceneJobSources Find(string engineRoot, TrainingProject project)
        {
            if (string.IsNullOrEmpty(engineRoot) || project?.environmentId == null || !SafeId.IsMatch(project.environmentId)) return null;
            try
            {
                var atelier = AtelierId.Match(project.environmentId);
                return atelier.Success ? FindAtelier(engineRoot, atelier.Groups[1].Value, project.modelSha256) : FindFast(engineRoot, project.environmentId);
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is JsonException) { return null; }
        }

        // Copies what Find returns into source/. True when the project has a source photo afterwards.
        public static bool Backfill(string projectFolder, TrainingProject project, string engineRoot)
        {
            if (SceneSource.Photo(projectFolder) != null) return true;
            var sources = Find(engineRoot, project);
            if (sources == null) return false;
            try { SceneSource.SaveFromJob(projectFolder, sources); }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) { return false; }
            return SceneSource.Photo(projectFolder) != null;
        }

        static IEnumerable<string> Candidates(params string[] paths) => paths.Where(p => p != null);

        static SceneJobSources FindAtelier(string engineRoot, string prefix, string modelSha256)
        {
            foreach (var jobs in Candidates(StudioPaths.EngineDir("jobs"), Path.Combine(engineRoot, "output", "_atelier")))
            {
                var found = FindAtelierIn(jobs, prefix, modelSha256);
                if (found != null) return found;
            }
            return null;
        }

        static SceneJobSources FindAtelierIn(string jobs, string prefix, string modelSha256)
        {
            if (!Directory.Exists(jobs)) return null;
            var candidates = Directory.GetDirectories(jobs)
                .Where(job => Path.GetFileName(job).StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && File.Exists(Path.Combine(job, "out", "scene.glb")))
                .OrderBy(job => job, StringComparer.OrdinalIgnoreCase).ToList();
            var chosen = candidates.FirstOrDefault(job => string.Equals(GlbFiles.Sha256(Path.Combine(job, "out", "scene.glb")), modelSha256, StringComparison.OrdinalIgnoreCase))
                ?? (candidates.Count == 1 ? candidates[0] : null);
            if (chosen == null) return null;
            var photo = Path.Combine(chosen, "photo.jpg");
            if (!File.Exists(photo)) return null;
            var requestFile = Path.Combine(chosen, "request.txt");
            var request = File.Exists(requestFile) ? File.ReadAllText(requestFile).Trim() : "";
            if (request == "(boş)") request = "";
            var (names, voices) = StageEvents(Path.Combine(chosen, "events.jsonl"));
            var stages = new List<SceneStage>();
            for (int n = 1; n <= SceneSource.StageCount; n++)
            {
                var image = Path.Combine(chosen, "stages", n + ".jpg");
                if (!File.Exists(image)) continue;
                stages.Add(new SceneStage
                {
                    Number = n, ImagePath = image, Voice = voices.TryGetValue(n, out var voice) ? voice : null,
                    Name = names.TryGetValue(n, out var name) ? name : StageNames[n - 1]
                });
            }
            return new SceneJobSources { Mode = "atelier", Request = request, JobId = Path.GetFileName(chosen), JobFolder = chosen, Photos = new[] { photo }, Stages = stages };
        }

        static SceneJobSources FindFast(string engineRoot, string environmentId)
        {
            var scenes = StudioPaths.EngineDir("scenes");
            var report = Candidates(scenes != null ? Path.Combine(scenes, environmentId, "ai_report.json") : null,
                Path.Combine(engineRoot, "output", environmentId, "ai_report.json")).FirstOrDefault(File.Exists);
            if (report == null || new FileInfo(report).Length > 1024 * 1024) return null;
            var json = JObject.Parse(File.ReadAllText(report));
            if (json["photo"]?.Type != JTokenType.String) return null;
            var name = (string)json["photo"];
            if (string.IsNullOrWhiteSpace(name) || name.IndexOfAny(new[] { '/', '\\', ':' }) >= 0 || name.Contains("..") || Path.GetFileName(name) != name) return null;
            var uploads = StudioPaths.EngineDir("uploads");
            var photo = Candidates(uploads != null ? Path.Combine(uploads, name) : null,
                Path.Combine(engineRoot, "output", "_uploads", name), Path.Combine(engineRoot, "samples", name)).FirstOrDefault(File.Exists);
            if (photo == null) return null;
            var request = json["request"]?.Type == JTokenType.String ? ((string)json["request"]).Trim() : "";
            return new SceneJobSources { Mode = "fast", Request = request, Photos = new[] { photo } };
        }

        // The last name and voice line Claude gave each stage (a stage can be redone).
        static (Dictionary<int, string> names, Dictionary<int, string> voices) StageEvents(string file)
        {
            var names = new Dictionary<int, string>(); var voices = new Dictionary<int, string>();
            if (!File.Exists(file) || new FileInfo(file).Length > 8 * 1024 * 1024) return (names, voices);
            foreach (var line in File.ReadLines(file))
            {
                JObject item;
                try { item = JObject.Parse(line); }
                catch (JsonException) { continue; }
                if ((string)item["type"] != "stage" || item["stage"]?.Type != JTokenType.Integer) continue;
                var n = (int)item["stage"];
                if (item["name"]?.Type == JTokenType.String) names[n] = (string)item["name"];
                if (item["voice"]?.Type == JTokenType.String) voices[n] = (string)item["voice"];
            }
            return (names, voices);
        }
    }
}
