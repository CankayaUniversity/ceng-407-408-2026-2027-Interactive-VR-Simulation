using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace WorkplaceStudio.Core
{
    // studio-settings.json. A missing or broken file gives the defaults; a value Studio does not know
    // resets only its own field.
    public sealed class StudioSettings
    {
        public string defaultMode = "atelier";
        public bool playBuild = true, tourHome = true, reduceMotion;
        public string pikoLanguage = "en";
        // "" = never chosen (the app follows Windows), else "light" or "dark".
        public string theme = "";
        // Small point markers on the scene screen; the Points button and H turn them off and on.
        public bool showPoints = true;
        // Index of the home screen title line shown at the last start (-1 = none yet).
        public int homeLine = -1;

        // The saved choice, else Windows' own app theme.
        public bool IsDark(bool windowsUsesLightTheme) => theme == "" ? !windowsUsesLightTheme : theme == "dark";

        public static StudioSettings Load(string file)
        {
            var settings = new StudioSettings();
            JObject json;
            try
            {
                if (!File.Exists(file) || new FileInfo(file).Length > 64 * 1024) return settings;
                json = JObject.Parse(File.ReadAllText(file));
            }
            catch (Exception error) when (error is IOException || error is JsonException || error is UnauthorizedAccessException) { return settings; }
            settings.defaultMode = OneOf(json, "defaultMode", settings.defaultMode, "atelier", "fast");
            settings.pikoLanguage = OneOf(json, "pikoLanguage", settings.pikoLanguage, "en", "tr");
            settings.theme = OneOf(json, "theme", settings.theme, "", "light", "dark");
            settings.playBuild = Flag(json, "playBuild", settings.playBuild);
            settings.tourHome = Flag(json, "tourHome", settings.tourHome);
            settings.reduceMotion = Flag(json, "reduceMotion", settings.reduceMotion);
            settings.showPoints = Flag(json, "showPoints", settings.showPoints);
            settings.homeLine = Range(json, "homeLine", settings.homeLine, 0, HomeLines.All.Length - 1);
            return settings;
        }

        public void Save(string file) => AtomicFile.WriteAllText(file, JsonConvert.SerializeObject(this, Formatting.Indented));

        static string OneOf(JObject json, string name, string fallback, params string[] allowed)
        {
            var token = json[name];
            return token?.Type == JTokenType.String && allowed.Contains((string)token) ? (string)token : fallback;
        }

        static bool Flag(JObject json, string name, bool fallback)
        {
            var token = json[name];
            return token?.Type == JTokenType.Boolean ? (bool)token : fallback;
        }

        static int Range(JObject json, string name, int fallback, int min, int max)
        {
            var token = json[name];
            if (token?.Type != JTokenType.Integer) return fallback;
            return int.TryParse(token.ToString(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int value)
                && value >= min && value <= max ? value : fallback;
        }
    }
}
