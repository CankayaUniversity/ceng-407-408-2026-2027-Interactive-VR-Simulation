using System;
using System.IO;
using System.Text.RegularExpressions;

namespace WorkplaceStudio.Core
{
    // Where Studio keeps its own data. Tests and the HUD tour move both roots with environment variables,
    // so they never touch the user's settings or scenes.
    public static class StudioPaths
    {
        public const string WorkspaceVariable = "BITIRME_WORKSPACE";
        public const string DataVariable = "WORKPLACE_STUDIO_DATA";
        public const string ProjectsVariable = "WORKPLACE_STUDIO_PROJECTS";
        const string MarkerFile = ".bitirme-workspace";
        static readonly Regex EnvironmentId = new Regex("^[A-Za-z0-9_-]{1,100}$");
        static string markerWorkspace;

        public static void Configure(string startFolder) => markerWorkspace = FindMarker(startFolder);

        public static string Workspace => FromVariable(WorkspaceVariable) ?? markerWorkspace;
        public static string WorkspaceRule => FromVariable(WorkspaceVariable) != null ? "env" : markerWorkspace != null ? "marker" : "none";

        public static string DataRoot
        {
            get
            {
                var ws = Workspace;
                return FromVariable(DataVariable) ?? (ws != null ? Path.Combine(ws, "studio")
                    : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Cengaverler", "WorkplaceStudio"));
            }
        }

        public static string EngineDir(string kind)
        {
            if (string.IsNullOrWhiteSpace(kind)) throw new ArgumentException("Invalid engine directory kind.", nameof(kind));
            var ws = Workspace;
            return ws == null ? null : Path.Combine(ws, "engine", kind);
        }

        public static string Describe()
        {
            var env = FromVariable(WorkspaceVariable);
            if (env != null) return "Workspace: " + env + " (rule env)";
            if (markerWorkspace != null) return "Workspace: " + markerWorkspace + " (rule marker)";
            return "Workspace: none, current locations";
        }
        // The child process gets Studio's answer, so it never computes the folders itself.
        public static void PassTo(System.Diagnostics.ProcessStartInfo info)
        {
            var ws = Workspace;
            if (ws != null) info.EnvironmentVariables[WorkspaceVariable] = ws;
            info.EnvironmentVariables[DataVariable] = DataRoot;
            info.EnvironmentVariables[ProjectsVariable] = Projects;
        }

        public static string Projects => FromVariable(ProjectsVariable) ?? Path.Combine(DataRoot, "Projects");
        public static string SettingsFile => Path.Combine(DataRoot, "studio-settings.json");
        public static string RecentFile => Path.Combine(DataRoot, "recent.json");
        public static string Thumbnails => Path.Combine(DataRoot, "Thumbnails");
        public static string Library => Path.Combine(DataRoot, "Library");

        public static string TeamThumbnail(string environmentId)
        {
            if (environmentId == null || !EnvironmentId.IsMatch(environmentId)) throw new ArgumentException("Invalid environment id.", nameof(environmentId));
            return Path.Combine(Thumbnails, environmentId + ".jpg");
        }

        static string FindMarker(string startFolder)
        {
            if (string.IsNullOrWhiteSpace(startFolder)) return null;
            var full = Path.GetFullPath(startFolder.Trim());
            var root = Path.GetPathRoot(full);
            if (full.Length > root.Length) full = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            for (var dir = new DirectoryInfo(full); dir != null; dir = dir.Parent)
            {
                if (File.Exists(Path.Combine(dir.FullName, MarkerFile))) return dir.FullName;
                var child = Path.Combine(dir.FullName, "workspace");
                if (File.Exists(Path.Combine(child, MarkerFile))) return child;
            }
            return null;
        }

        static string FromVariable(string name)
        {
            var value = Environment.GetEnvironmentVariable(name);
            return string.IsNullOrWhiteSpace(value) ? null : Path.GetFullPath(value.Trim());
        }
    }
}
