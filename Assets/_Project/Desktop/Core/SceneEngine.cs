using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;

namespace WorkplaceStudio.Core
{
    // The photo-to-scene engine is the Python "ai-scene-generator" (web/engine.py). Studio starts it as a child process
    // for one photo and reads one JSON event per line from its output. This file holds the parts that need no Unity:
    // finding the engine, building its command line and following its events.
    public static class SceneEngine
    {
        public const string Variable = "WORKPLACE_SCENE_ENGINE";
        public static readonly string[] FolderNames = { "ai-scene-generator" };
        public static readonly string[] StageNames = { "Form", "Colour", "Material", "Light", "Detail", "Atmosphere", "Camera" };
        public static readonly string[] VideoStageNames = { "Choosing frames", "Finding the camera path", "Building the room", "Cleaning up", "Making the scene" };
        public static readonly string[] FinishStageNames = { "Colour", "Light", "Detail", "Camera" };
        static readonly string[] VideoFinishNames = VideoStageNames.Concat(FinishStageNames).ToArray();
        // The engine's video2scene/pipeline.py reports these progress values at the end of each step.
        public static readonly double[] VideoStageEnds = { .03, .30, .90, .96, 1 };
        public static readonly double[] VideoFinishEnds = { .03, .27, .80, .86, .90, .93, .96, .98, 1 };
        public static readonly string[] VideoExtensions = { ".mp4", ".mov" };

        public static string[] VideoNames(bool finish) => finish ? VideoFinishNames : VideoStageNames;
        public static double[] VideoEnds(bool finish) => finish ? VideoFinishEnds : VideoStageEnds;

        public static string Python(string root) => Path.Combine(root, ".venv", "Scripts", "python.exe");

        // A usable engine folder has web/engine.py and its own Python environment.
        public static bool IsEngine(string root) =>
            !string.IsNullOrWhiteSpace(root) && File.Exists(Path.Combine(root, "web", "engine.py")) && File.Exists(Python(root));

        // Order: the environment variable, the saved choice, then an engine folder next to the app or any of its parents.
        public static string Locate(string variable, string saved, IEnumerable<string> startFolders)
        {
            if (IsEngine(variable)) return Path.GetFullPath(variable);
            if (IsEngine(saved)) return Path.GetFullPath(saved);
            foreach (var start in startFolders.Where(s => !string.IsNullOrWhiteSpace(s)))
            {
                for (var folder = new DirectoryInfo(start); folder != null; folder = folder.Parent)
                {
                    if (IsEngine(folder.FullName)) return folder.FullName;
                    foreach (var name in FolderNames)
                    {
                        var candidate = Path.Combine(folder.FullName, name);
                        if (IsEngine(candidate)) return candidate;
                    }
                }
            }
            return null;
        }

        // The engine root from a picked web/engine.py file.
        public static string RootFromEngineFile(string file)
        {
            var web = Path.GetDirectoryName(Path.GetFullPath(file));
            return web == null ? null : Path.GetDirectoryName(web);
        }

        public static string Arguments(string photo, string requestFile, bool atelier, string title = "", int maxHotspots = 8)
        {
            var parts = new List<string> { "-m", "web.engine", "run", "--photo", photo, "--mode", atelier ? "atelier" : "fast",
                "--max-hotspots", Math.Max(1, Math.Min(12, maxHotspots)).ToString(System.Globalization.CultureInfo.InvariantCulture) };
            if (!string.IsNullOrEmpty(requestFile)) { parts.Add("--request-file"); parts.Add(requestFile); }
            if (!string.IsNullOrWhiteSpace(title)) { parts.Add("--title"); parts.Add(title.Trim()); }
            return string.Join(" ", parts.Select(Quote));
        }

        public static string VideoArguments(string video, string title, bool finish = false)
        {
            var parts = new List<string> { "-m", "web.engine", "run", "--mode", "video", "--video", video };
            if (!string.IsNullOrWhiteSpace(title)) { parts.Add("--title"); parts.Add(title.Trim()); }
            if (finish) parts.Add("--finish");
            return string.Join(" ", parts.Select(Quote));
        }

        public const int MaxRevisePhotos = 3;

        // Changes a saved scene: a request, up to three new photos, or both. The engine makes a new project.
        public static string ReviseArguments(string projectFolder, string requestFile, IReadOnlyList<string> photos, string title)
        {
            photos = photos ?? new string[0];
            if (photos.Count > MaxRevisePhotos) throw new ArgumentException("At most three new photos can be added.", nameof(photos));
            var parts = new List<string> { "-m", "web.engine", "revise", "--project", projectFolder };
            if (!string.IsNullOrEmpty(requestFile)) { parts.Add("--request-file"); parts.Add(requestFile); }
            foreach (var photo in photos) { parts.Add("--photo"); parts.Add(photo); }
            if (!string.IsNullOrWhiteSpace(title)) { parts.Add("--title"); parts.Add(title.Trim()); }
            return string.Join(" ", parts.Select(Quote));
        }

        // Models one thing from words, pictures or both; the engine answers with a .glb and its texts.
        public static string ModelArguments(string requestFile, IReadOnlyList<string> photos, string voice)
        {
            photos = photos ?? new string[0];
            if (photos.Count > MaxRevisePhotos) throw new ArgumentException("At most three pictures can be added.", nameof(photos));
            var parts = new List<string> { "-m", "web.engine", "model", "--request", requestFile };
            foreach (var photo in photos) { parts.Add("--photo"); parts.Add(photo); }
            parts.Add("--voice"); parts.Add(voice);
            return string.Join(" ", parts.Select(Quote));
        }

        public static bool CanRevise(string request, int newPhotos) => !string.IsNullOrWhiteSpace(request) || newPhotos > 0;

        // Windows command-line quoting (CommandLineToArgvW rules): backslashes double only before a quote.
        public static string Quote(string value)
        {
            if (value.Length > 0 && value.IndexOfAny(new[] { ' ', '\t', '"' }) < 0) return value;
            var text = new StringBuilder("\"");
            for (int i = 0; i < value.Length; i++)
            {
                int slashes = 0;
                while (i < value.Length && value[i] == '\\') { slashes++; i++; }
                if (i == value.Length) { text.Append('\\', slashes * 2); break; }
                if (value[i] == '"') text.Append('\\', slashes * 2 + 1).Append('"');
                else text.Append('\\', slashes).Append(value[i]);
            }
            return text.Append('"').ToString();
        }
    }

    public sealed class SceneStage
    {
        public int Number; public string Name, Voice, ImagePath, Caption; public bool Redone, Skipped; public double Seconds;
    }

    // Everything Studio shows about one running photo-to-scene job, built from the engine's events.
    public sealed class SceneJob
    {
        public const int MaxLog = 300;
        public string Mode = "atelier", JobId, Title, Summary, StudioFolder, PreviewPath, Error, Voice;
        public string JobFolder;                                   // the engine's job folder (Atelier)
        public IReadOnlyList<string> Dropped = new string[0];      // revision: points removed with their objects
        public double Progress;
        public bool Finished, Succeeded, Finish;
        public int LatestStage;
        public SceneStage Picture;                                 // video: the newest picture (a step's result or a live preview) with its caption
        public readonly SortedDictionary<int, SceneStage> Stages = new SortedDictionary<int, SceneStage>();
        public readonly List<string> Log = new List<string>();
        public DateTime Started = DateTime.Now;

        // Applies one output line; lines that are not engine events are kept in the log so nothing is hidden.
        public void Apply(string line)
        {
            if (string.IsNullOrWhiteSpace(line)) return;
            JObject e;
            try { e = JObject.Parse(line); }
            catch (Exception) { AddLog("ENGINE", line.Trim()); return; }
            string type = (string)e["type"];
            switch (type)
            {
                case "started": JobId = (string)e["job_id"]; Mode = (string)e["mode"] ?? Mode; Finish = (bool?)e["finish"] ?? Finish; break;
                case "progress": Progress = Math.Max(Progress, Math.Min(1, (double?)e["value"] ?? 0)); break;
                case "log": AddLog((string)e["tag"] ?? "", (string)e["text"] ?? ""); break;
                case "voice": Voice = (string)e["text"] ?? Voice; break;
                case "analysis": Title = (string)e["title_tr"] ?? Title; Summary = (string)e["summary_tr"] ?? Summary; break;
                case "picture": SetPicture(e); break;
                case "stage_skip":  // video: a Claude stage that was not done (a bad answer, or Claude could not be reached)
                {
                    int n = (int?)e["stage"] ?? 0; if (n < 1 || n > (Mode == "video" ? 9 : 7)) break;
                    Stages[n] = new SceneStage { Number = n, Name = (string)e["name"], Voice = "", Skipped = true };
                    LatestStage = Math.Max(LatestStage, n);
                    break;
                }
                case "stage_shot":
                {
                    int maxStage = Mode == "video" ? 9 : 7;
                    int n = (int?)e["stage"] ?? 0; if (n < 1 || n > maxStage) break;
                    Stages[n] = new SceneStage { Number = n, Name = (string)e["name"], Voice = (string)e["voice"] ?? "",
                        ImagePath = (string)e["path"], Redone = (bool?)e["redo"] ?? false, Seconds = (double?)e["seconds"] ?? 0 };
                    LatestStage = n; if (!string.IsNullOrWhiteSpace(Stages[n].Voice)) Voice = Stages[n].Voice;
                    if (Mode == "video") SetPicture(e);
                    break;
                }
                case "result":
                    Title = (string)e["title"] ?? Title; Summary = (string)e["summary"] ?? Summary;
                    StudioFolder = (string)e["studio_dir"]; PreviewPath = (string)e["preview_path"]; JobFolder = (string)e["job_dir"];
                    Dropped = e["dropped"] is JArray dropped ? dropped.Where(t => t.Type == JTokenType.String).Select(t => (string)t).ToList() : new List<string>();
                    Progress = 1; Succeeded = true; break;
                case "error": Error = (string)e["message"] ?? "The scene engine stopped."; Finished = true; break;
            }
        }

        // The process ended: without a result it failed even if it printed no error.
        public void Exited(int code)
        {
            Finished = true;
            if (!Succeeded && Error == null) Error = $"The scene engine stopped (exit code {code}).";
        }

        void SetPicture(JObject e)
        {
            int n = (int?)e["stage"] ?? 0;
            Picture = new SceneStage { Number = n, ImagePath = (string)e["path"], Caption = (string)e["caption"] ?? "", Seconds = (double?)e["seconds"] ?? 0 };
        }

        void AddLog(string tag, string text)
        {
            Log.Add(string.IsNullOrEmpty(tag) ? text : tag + " · " + text);
            if (Log.Count > MaxLog) Log.RemoveRange(0, Log.Count - MaxLog);
        }
    }
}
