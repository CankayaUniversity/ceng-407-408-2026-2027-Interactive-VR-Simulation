using System;
using System.IO;
using System.Text.RegularExpressions;

namespace WorkplaceStudio.Core
{
    // Where Studio keeps its own data. Tests and the HUD tour move both roots with environment variables,
    // so they never touch the user's settings or scenes.
    public static class StudioPaths
    {
        public const string DataVariable = "WORKPLACE_STUDIO_DATA";
        public const string ProjectsVariable = "WORKPLACE_STUDIO_PROJECTS";
        static readonly Regex EnvironmentId = new Regex("^[A-Za-z0-9_-]{1,100}$");

        public static string DataRoot => FromVariable(DataVariable)
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Cengaverler", "WorkplaceStudio");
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

        static string FromVariable(string name)
        {
            var value = Environment.GetEnvironmentVariable(name);
            return string.IsNullOrWhiteSpace(value) ? null : Path.GetFullPath(value.Trim());
        }
    }
}
