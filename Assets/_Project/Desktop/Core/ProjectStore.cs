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
            return project;
        }
        public static void Save(string directory, TrainingProject project, string sourceModel, string pendingVideos = null)
        {
            // Validate and copy first; publish the manifest only after all assets exist.
            TrainingValidation.Project(project); GlbFiles.Verify(sourceModel, project.modelSha256);
            var saved = TrainingJson.Clone(project);
            TrainingMigration.Upgrade(saved); TrainingValidation.Project(saved);
            saved.modelFile = "assets/" + saved.modelSha256.ToLowerInvariant() + ".glb";
            Directory.CreateDirectory(directory);
            CopyGlb(sourceModel, LocalPaths.Resolve(directory, saved.modelFile), saved.modelSha256);
            foreach (var sha in saved.equipment.Where(d => d?.librarySha256 != null).Select(d => d.librarySha256).Distinct(StringComparer.OrdinalIgnoreCase))
                CopyGlb(DeviceModel(sourceModel, sha), LocalPaths.Resolve(directory, "assets/" + sha.ToLowerInvariant() + ".glb"), sha);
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
        static void CopyGlb(string source, string destination, string sha256)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            if (File.Exists(destination)) { GlbFiles.Verify(destination, sha256); return; }
            var temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp.glb";
            try
            {
                File.Copy(source, temporary); GlbFiles.Verify(temporary, sha256);
                File.Move(temporary, destination);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
    }
}
