using System;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace WorkplaceStudio.Core
{
    // Projects\.trash\: a deleted scene waits here (as "<name>@<UTC time>") so Undo can bring it back.
    // Purge empties what is older than the given age.
    public static class SceneTrash
    {
        public const string FolderName = ".trash";
        const string StampFormat = "yyyyMMdd'T'HHmmss'Z'";
        static readonly Regex Stamp = new Regex(@"@(\d{8}T\d{6}Z)(-\d+)?$");

        public static string Move(string projectsDirectory, string sceneFolder, string openFolder, DateTime utc)
        {
            var projects = Normal(projectsDirectory); var scene = Normal(sceneFolder);
            var name = Path.GetFileName(scene);
            if (!Same(Normal(Path.GetDirectoryName(scene)), projects) || name.StartsWith("."))
                throw new InvalidOperationException("Only scene folders inside Projects can be deleted.");
            if (openFolder != null && Same(Normal(openFolder), scene)) throw new InvalidOperationException("Close the scene before deleting it.");
            if (!Directory.Exists(scene)) throw new DirectoryNotFoundException("The scene folder no longer exists.");
            var trash = Path.Combine(projects, FolderName);
            Directory.CreateDirectory(trash);
            var stamp = (utc.Kind == DateTimeKind.Local ? utc.ToUniversalTime() : utc).ToString(StampFormat, CultureInfo.InvariantCulture);
            var target = Path.Combine(trash, name + "@" + stamp);
            for (int n = 2; Directory.Exists(target) || File.Exists(target); n++) target = Path.Combine(trash, name + "@" + stamp + "-" + n);
            Directory.Move(scene, target);
            return target;
        }

        public static string Restore(string trashedFolder, string projectsDirectory)
        {
            var projects = Normal(projectsDirectory); var trashed = Normal(trashedFolder);
            if (!Same(Normal(Path.GetDirectoryName(trashed)), Path.Combine(projects, FolderName)))
                throw new InvalidOperationException("Only folders in the trash can be restored.");
            var name = Path.GetFileName(trashed);
            var at = name.LastIndexOf('@');
            if (at > 0) name = name.Substring(0, at);
            var target = Path.Combine(projects, name);
            for (int n = 1; Directory.Exists(target) || File.Exists(target); n++)
                target = Path.Combine(projects, name + (n == 1 ? "-restored" : "-restored-" + n));
            Directory.Move(trashed, target);
            return target;
        }

        public static int Purge(string projectsDirectory, DateTime utcNow, TimeSpan maxAge)
        {
            var trash = Path.Combine(projectsDirectory, FolderName);
            if (!Directory.Exists(trash)) return 0;
            int removed = 0;
            foreach (var folder in Directory.GetDirectories(trash))
            {
                var match = Stamp.Match(Path.GetFileName(folder));
                if (!match.Success || !DateTime.TryParseExact(match.Groups[1].Value, StampFormat, CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var deleted)) continue;
                if (utcNow - deleted <= maxAge) continue;
                try { Directory.Delete(folder, true); removed++; }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) { }
            }
            return removed;
        }

        static string Normal(string path) => Path.GetFullPath(path).TrimEnd('\\', '/');
        static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }
}
