using System;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // Settings (spec "Settings penceresi"), an iris window from the gear: where scenes are made (the mode Create starts
    // with, the engine folder and its status), the language, Piko (the Gemini key), motion, and the note that used to
    // sit on the home screen. Every change applies and is saved at once. The key is typed into a masked field, saved
    // to piko-ai.json and the field emptied; it is never shown or logged.
    public sealed class SettingsWindow : IrisWindow
    {
        public const string About = "Scenes are saved on this computer. Review world scale and training content before use.";
        public const string KeySaved = "Saved on this computer";
        public const string KeyFromEnvironment = "Using GEMINI_API_KEY from the environment";
        public const string NoKey = "No key: Piko uses its built-in answers";

        readonly IStudioHost host;
        readonly SceneImages images = new SceneImages();
        readonly IVisualElementScheduledItem poll;
        VisualElement pictureDot, engineMissing;
        Label pictureStatus;
        Button[] modes, languages;
        Button playBuild, tourHome, reduceMotion, saveKey, removeKey, themeButton;
        Label engineFolder, engineStatus, keyStatus;
        TextField key;

        public SettingsWindow(IStudioHost host) : base(host, "settings-window", "Settings")
        {
            this.host = host;
            poll = schedule.Execute(ShowEngine).Every(500);
            poll.Pause();
        }

        protected override float PictureShare => .30f;

        public void Dispose()
        {
            ShowPicture(null, "", "");
            images.Dispose();
        }

        protected override void Build(VisualElement content)
        {
            var settings = host.Settings;

            if (PictureExtra != null)
            {
                pictureDot = Box("iris-picture-dot"); pictureDot.pickingMode = PickingMode.Ignore;
                pictureStatus = Text("", "iris-picture-status");
                PictureExtra.Add(pictureDot); PictureExtra.Add(pictureStatus);
            }

            themeButton = StudioButtons.Icon(StudioIconKind.Sun, "Switch to light theme", ToggleTheme, "settings-theme");
            themeButton.AddToClassList("settings-theme");
            AddHeaderButton(themeButton);

            content.Add(Kicker("Language"));
            languages = Segments(content, index =>
            {
                settings.pikoLanguage = index == 0 ? "en" : "tr"; Select(languages, index); host.SaveSettings();
            }, "English", "Türkçe");
            content.Add(Text("Piko and trainings use this language.", "settings-note"));

            content.Add(Kicker("Where scenes are made"));
            modes = Segments(content, index => { settings.defaultMode = index == 0 ? "atelier" : "fast"; Select(modes, index); host.SaveSettings(); },
                "Atelier · ~15 min", "Fast · ~1 min");
            content.Add(Text("The mode Create starts with. Atelier: Claude Code and Blender on this computer. Fast: local only, rougher.", "settings-note"));
            engineMissing = CreateWindow.EngineMissingBanner(host); content.Add(engineMissing);
            var engine = Box("settings-line"); content.Add(engine);
            engineFolder = Text("", "settings-value"); engine.Add(engineFolder);
            engine.Add(StudioButtons.Make("Change…", "tertiary", () => { if (host.LocateEngine()) ShowEngine(); }));
            engineStatus = Text("", "settings-status"); content.Add(engineStatus);

            content.Add(Kicker("Piko"));
            content.Add(Text("Gemini API key", "create-label"));
            var keyRow = Box("settings-key-row"); content.Add(keyRow);
            key = new TextField { isPasswordField = true, maskChar = '•', maxLength = 200 };
            key.AddToClassList("settings-key");
            key.textEdition.placeholder = "Paste a key to save it on this computer";
            key.RegisterValueChangedCallback(_ => UpdateSaveKey());
            keyRow.Add(key);
            saveKey = StudioButtons.Make("Save key", "primary", SaveKey);
            keyRow.Add(saveKey);
            removeKey = StudioButtons.Make("Remove key", "secondary", RemoveKey, StudioIconKind.Trash);
            keyRow.Add(removeKey);
            keyStatus = Text("", "settings-status"); content.Add(keyStatus);

            content.Add(Kicker("Motion"));
            playBuild = Toggle("Play the build when a new scene opens", () => settings.playBuild, value => settings.playBuild = value);
            tourHome = Toggle("Tour the points on the home screen", () => settings.tourHome, value => settings.tourHome = value);
            reduceMotion = Toggle("Reduce motion", () => settings.reduceMotion, value => settings.reduceMotion = value);
            content.Add(playBuild); content.Add(tourHome); content.Add(reduceMotion);

            content.Add(Kicker("About"));
            content.Add(Text(About, "settings-about"));
        }

        protected override void OnOpened()
        {
            var settings = host.Settings;
            Select(modes, settings.defaultMode == "fast" ? 1 : 0);
            Select(languages, settings.pikoLanguage == "tr" ? 1 : 0);
            foreach (var toggle in new[] { playBuild, tourHome, reduceMotion }) ShowToggle(toggle);
            key.value = "";
            UpdateSaveKey();
            ShowKey();
            StudioTheme.Changed -= RefreshTheme;
            StudioTheme.Changed += RefreshTheme;
            RefreshTheme();
            UpdatePicture();
            host.RefreshEngine(() => { if (IsOpen) UpdatePicture(); ShowEngine(); });
            ShowEngine();
            poll.Resume();
        }

        protected override void OnClosed()
        {
            poll.Pause();
            StudioTheme.Changed -= RefreshTheme;
            key.value = "";
            ShowPicture(null, "", "");
            images.Dispose();
        }

        void UpdatePicture() => ShowPicture(images.Picture(host.Backdrop), host.Backdrop?.Title ?? "No scene", "Current scene");

        void ShowEngine()
        {
            if (engineStatus == null) return;
            var state = host.Engine ?? new EngineState();
            if (engineMissing != null) engineMissing.style.display = state.Found ? DisplayStyle.None : DisplayStyle.Flex;
            engineFolder.text = "Engine folder: " + (state.Root ?? "not found");
            engineStatus.text = state.Describe();
            if (pictureDot == null || pictureStatus == null) return;
            pictureDot.EnableInClassList("iris-picture-dot--ready", state.Found && state.Checked);
            pictureStatus.text = !state.Found ? "Scene engine missing" : state.Checked ? "Scene engine ready" : "Checking the scene engine";
        }

        void UpdateSaveKey()
        {
            if (saveKey != null) StudioButtons.Lock(saveKey, string.IsNullOrWhiteSpace(key?.value));
        }

        void SaveKey()
        {
            var typed = key.value?.Trim() ?? "";
            if (typed.Length == 0) return;
            StoreKey(typed);
        }

        void RemoveKey()
        {
            var old = PikoAiConfig.StoredKey(PikoAiConfig.ConfigFilePath);
            if (string.IsNullOrEmpty(old) || !StoreKey("")) return;
            host.Shell.ShowToast("Key removed.", "Undo", () => StoreKey(old), StudioTheme.UndoSeconds);
        }

        // Writes the key (empty removes it), empties the field and tells Piko.
        bool StoreKey(string value)
        {
            try { PikoAiConfig.StoreKey(PikoAiConfig.ConfigFilePath, value); }
            catch (Exception error) { host.Notice("Could not save the key", error.Message); return false; }
            key.value = "";
            UpdateSaveKey();
            host.SaveSettings();
            ShowKey();
            return true;
        }

        void ToggleTheme()
        {
            StudioTheme.Toggle();
            host.Settings.theme = StudioTheme.Dark ? "dark" : "light";
            host.SaveSettings();
        }

        void RefreshTheme()
        {
            if (themeButton == null) return;
            bool dark = StudioTheme.Dark;
            var icon = themeButton.Q<StudioIcon>();
            if (icon != null) icon.Kind = dark ? StudioIconKind.Sun : StudioIconKind.Moon;
            themeButton.tooltip = dark ? "Switch to light theme" : "Switch to dark theme";
        }

        void ShowKey()
        {
            bool stored = PikoAiConfig.HasStoredKey(PikoAiConfig.ConfigFilePath);
            keyStatus.text = stored ? KeySaved : PikoAiConfig.KeyFromEnvironment() ? KeyFromEnvironment : NoKey;
            removeKey.style.display = stored ? DisplayStyle.Flex : DisplayStyle.None;
        }

        // A row with its words on the left and a switch on the right; pressing it flips the setting and saves it.
        Button Toggle(string words, Func<bool> get, Action<bool> set)
        {
            Button row = null;
            row = new Button(() => { set(!get()); ShowToggle(row); host.SaveSettings(); });
            row.AddToClassList("settings-toggle");
            row.userData = get;
            row.Add(Text(words, "settings-toggle-text"));
            var track = Box("settings-switch"); track.pickingMode = PickingMode.Ignore;
            var knob = Box("settings-switch-knob"); knob.pickingMode = PickingMode.Ignore;
            track.Add(knob); row.Add(track);
            return row;
        }

        static void ShowToggle(Button row)
        {
            if (row?.userData is Func<bool> get) row.EnableInClassList("settings-toggle--on", get());
        }
    }
}
