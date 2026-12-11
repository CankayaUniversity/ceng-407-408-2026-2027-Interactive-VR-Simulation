using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace WorkplaceStudio.Core
{
    // Titles for scenes made from other scenes: "<name> · v2" for a revision, "<name> · rebuilt" for a rebuild.
    // Results stay within MaxTitle characters; a long name is shortened with "…" and the suffix always shows.
    public static class SceneVersions
    {
        public const int MaxTitle = 100;
        static readonly Regex VersionSuffix = new Regex(@" · v(\d{1,6})$", RegexOptions.IgnoreCase);
        static readonly Regex RebuiltSuffix = new Regex(@" · rebuilt( \d{1,6})?$", RegexOptions.IgnoreCase);

        public static int VersionOf(string title)
        {
            var match = VersionSuffix.Match(title ?? "");
            return match.Success && int.TryParse(match.Groups[1].Value, out var version) && version > 0 ? version : 1;
        }

        public static string BaseOf(string title)
        {
            var text = (title ?? "").Trim();
            while (true)
            {
                var stripped = RebuiltSuffix.Replace(VersionSuffix.Replace(text, ""), "");
                if (stripped == text) return text;
                text = stripped;
            }
        }

        public static string Next(string title, IEnumerable<string> existing)
        {
            var name = BaseOf(title);
            var taken = (existing ?? new string[0]).Where(t => t != null).ToList();
            var highest = Math.Max(VersionOf(title), taken.Where(t => SameBase(BaseOf(t), name)).Select(VersionOf).DefaultIfEmpty(1).Max());
            for (int version = highest + 1; ; version++)
            {
                var candidate = Fit(name, " · v" + version);
                if (!taken.Any(t => string.Equals(t, candidate, StringComparison.OrdinalIgnoreCase))) return candidate;
            }
        }

        public static string Rebuilt(string title, IEnumerable<string> existing)
        {
            var name = BaseOf(title);
            var taken = (existing ?? new string[0]).Where(t => t != null).ToList();
            for (int n = 1; ; n++)
            {
                var candidate = Fit(name, n == 1 ? " · rebuilt" : " · rebuilt " + n);
                if (!taken.Any(t => string.Equals(t, candidate, StringComparison.OrdinalIgnoreCase))) return candidate;
            }
        }

        // A shortened name ("…") still counts as the same scene.
        static bool SameBase(string other, string name)
        {
            if (string.Equals(other, name, StringComparison.CurrentCultureIgnoreCase)) return true;
            return other.EndsWith("…") && other.Length > 1 && name.StartsWith(other.Substring(0, other.Length - 1), StringComparison.CurrentCultureIgnoreCase);
        }

        static string Fit(string name, string suffix)
        {
            if (name.Length + suffix.Length <= MaxTitle) return name + suffix;
            var keep = MaxTitle - suffix.Length - 1;
            if (keep > 0 && char.IsHighSurrogate(name[keep - 1])) keep--;
            return name.Substring(0, keep).TrimEnd() + "…" + suffix;
        }
    }
}
