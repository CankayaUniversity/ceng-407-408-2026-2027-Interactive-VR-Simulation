using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace WorkplaceStudio.Core
{
    // Decides from node names alone whether a scene is the cockpit; no engine types, so it runs in the .NET tests.
    public static class CockpitRecognition
    {
        public static IReadOnlyList<string> RequiredRoots { get; } = new[]
        {
            "Airframe", "ParkingBrake", "MasterSwitch", "FuelSelector", "Mixture", "CarbHeat",
            "IgnitionKey", "FlapSwitch", "TrimWheel", "Yoke_Left", "Throttle", "Airspeed",
        };
        public static IReadOnlyList<string> FixedSuffixes { get; } = new[] { "_plate", "_slot", "_scale", "_boot", "_bushing" };
        static readonly Regex NeedlePattern = new Regex("^.+_needle[0-9]+$");

        public static bool IsNeedle(string name) => name != null && NeedlePattern.IsMatch(name);
        public static bool IsFixedPart(string name) => Prefix(name) != null;

        // Every required name is a root, and the bake left a needle or a fixed part apart (an old bake has neither).
        public static bool Recognize(IEnumerable<string> rootNames, IEnumerable<string> childNames)
        {
            var roots = new HashSet<string>(rootNames ?? Enumerable.Empty<string>());
            if (!RequiredRoots.All(roots.Contains)) return false;
            return (childNames ?? Enumerable.Empty<string>()).Any(IsNeedle) || roots.Any(IsFixedPart);
        }

        // The control a fixed part belongs to ("Yoke_Right_boot" is the left yoke's), or null.
        public static string ControlOfPart(string name)
        {
            var prefix = Prefix(name);
            return prefix == null ? null : CockpitChecklist.ControlFor(prefix);
        }

        static string Prefix(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            foreach (var suffix in FixedSuffixes)
                if (name.Length > suffix.Length && name.EndsWith(suffix, System.StringComparison.Ordinal))
                    return name.Substring(0, name.Length - suffix.Length);
            return null;
        }
    }
}
