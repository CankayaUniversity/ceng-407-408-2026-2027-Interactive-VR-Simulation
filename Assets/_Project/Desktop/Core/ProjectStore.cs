using System;
using System.IO;
using System.Linq;
using System.Text;

namespace WorkplaceStudio.Core
{
    public static class ProjectStore
    {
        public static string DeviceModel(string sceneModel, string sha256)
        {
            var libraryFile = LibraryIndex.FileOf(StudioPaths.Library, sha256);
            var folder = string.IsNullOrEmpty(sceneModel) ? null : Path.GetDirectoryName(sceneModel);
            if (!string.IsNullOrEmpty(folder))
            {
                var local = Path.Combine(folder, sha256.ToLowerInvariant() + ".glb");
                if (File.Exists(local)) return local;
            }
            if (File.Exists(libraryFile)) return libraryFile;
            throw new FileNotFoundException("The model of a library device is missing.");
        }
        public static TrainingProject Open(string directory)
        {
            var path = LocalPaths.Resolve(directory, "project.json");
            if (new FileInfo(path).Length > 2 * 1024 * 1024) throw new InvalidDataException("The project file is too large.");
            var project = TrainingJson.Read<TrainingProject>(File.ReadAllText(path, Encoding.UTF8));
            TrainingMigration.Upgrade(project);
            TrainingValidation.Project(project);
            GlbFiles.Verify(LocalPaths.Resolve(directory, project.modelFile), project.modelSha256);
            if (project.splatFile != null)
            {
                var splatPath = LocalPaths.Resolve(directory, project.splatFile);
                if (!File.Exists(splatPath)) throw new FileNotFoundException("The splat file is missing.", splatPath);
                SplatPly.Validate(splatPath);
            }
            return project;
        }
        public static void Save(string directory, TrainingProject project, string sourceModel, string pendingVideos = null)
        {
            // Validate and copy first; publish the manifest only after all assets exist.
            TrainingValidation.Project(project); GlbFiles.Verify(sourceModel, project.modelSha256);
            string sourceSplat = null;
            if (project.splatFile != null)
            {
                sourceSplat = SplatSource(sourceModel, project);
                SplatPly.Verify(sourceSplat, project.splatSha256);
            }
            var saved = TrainingJson.Clone(project);
            TrainingMigration.Upgrade(saved); TrainingValidation.Project(saved);
            saved.modelFile = "assets/" + saved.modelSha256.ToLowerInvariant() + ".glb";
            if (saved.splatFile != null) saved.splatFile = "assets/" + saved.splatSha256.ToLowerInvariant() + ".ply";
            Directory.CreateDirectory(directory);
            CopyAsset(sourceModel, LocalPaths.Resolve(directory, saved.modelFile), saved.modelSha256, GlbFiles.Verify);
            if (saved.splatFile != null)
                CopyAsset(sourceSplat, LocalPaths.Resolve(directory, saved.splatFile), saved.splatSha256, SplatPly.Verify);
            foreach (var sha in saved.equipment.Where(d => d?.librarySha256 != null).Select(d => d.librarySha256)
                .Concat((saved.parts ?? Enumerable.Empty<ScenePart>()).Where(p => p?.modelSha256 != null).Select(p => p.modelSha256)).Distinct(StringComparer.OrdinalIgnoreCase))
                CopyAsset(DeviceModel(sourceModel, sha), LocalPaths.Resolve(directory, "assets/" + sha.ToLowerInvariant() + ".glb"), sha, GlbFiles.Verify);
            foreach (var spot in saved.editor.hotspots)
            {
                var video = spot.video;
                if (video?.LocalFile == null) continue;
                var target = LocalPaths.Resolve(directory, video.LocalFile);
                if (!File.Exists(target))
                {
                    if (pendingVideos == null) throw new FileNotFoundException("A hotspot video file is missing.", target);
                    video.CopyToProject(LocalPaths.Resolve(pendingVideos, video.LocalFile), target);
                }
                else video.VerifyFile(target);
            }
            WriteManifest(directory, saved);
        }
        // Changes only the title; the old manifest stays as project.previous.json.
        public static void Rename(string directory, string title)
        {
            title = title?.Trim();
            TrainingValidation.Text(title, 100, "Project name");
            var path = LocalPaths.Resolve(directory, "project.json");
            if (new FileInfo(path).Length > 2 * 1024 * 1024) throw new InvalidDataException("The project file is too large.");
            var project = TrainingJson.Read<TrainingProject>(File.ReadAllText(path, Encoding.UTF8));
            TrainingMigration.Upgrade(project);
            TrainingValidation.Project(project);
            project.title = title;
            TrainingValidation.Project(project);
            WriteManifest(directory, project);
        }
        static void WriteManifest(string directory, TrainingProject project)
        {
            var manifest = LocalPaths.Resolve(directory, "project.json");
            var temporary = LocalPaths.Resolve(directory, "project-" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    var bytes = new UTF8Encoding(false).GetBytes(TrainingJson.Write(project)); stream.Write(bytes, 0, bytes.Length); stream.Flush(true);
                }
                if (File.Exists(manifest)) File.Replace(temporary, manifest, LocalPaths.Resolve(directory, "project.previous.json"));
                else File.Move(temporary, manifest);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        // The splat of the scene whose model is sceneModel: where the manifest says (the model's own project folder), else beside the model.
        public static string SplatSource(string sceneModel, TrainingProject project)
        {
            var full = Path.GetFullPath(sceneModel); var model = (project.modelFile ?? "").Replace('/', Path.DirectorySeparatorChar);
            if (full.Length > model.Length && full.EndsWith(model, StringComparison.OrdinalIgnoreCase))
            {
                var inProject = LocalPaths.Resolve(full.Substring(0, full.Length - model.Length), project.splatFile);
                if (File.Exists(inProject)) return inProject;
            }
            var folder = Path.GetDirectoryName(full);
            var byHash = Path.Combine(folder, project.splatSha256.ToLowerInvariant() + ".ply");
            if (File.Exists(byHash)) return byHash;
            var byName = Path.Combine(folder, Path.GetFileName(project.splatFile));
            if (File.Exists(byName)) return byName;
            throw new FileNotFoundException("The splat file is missing.");
        }
        static void CopyAsset(string source, string destination, string sha256, Action<string, string> verify)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            if (File.Exists(destination)) { verify(destination, sha256); return; }
            // Keep the asset extension on the temporary file so Validate's extension check passes before the move.
            var temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp" + Path.GetExtension(destination);
            try
            {
                File.Copy(source, temporary); verify(temporary, sha256);
                File.Move(temporary, destination);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
    }
}
