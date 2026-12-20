using System;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // Settings (spec "Settings penceresi"), an iris window from the gear: Language, Default mode for new scenes, Piko
    // (the Gemini key), Motion, and About. Every change applies and is saved at once. The key is typed into a masked
    // field, saved to piko-ai.json and the field emptied; it is never shown or logged.
    public sealed class SettingsWindow : IrisWindow
    {
        public const string About = "Scenes are saved on this computer. Review world scale and training content before use.";
        public const string KeySaved = "Saved on this computer";
        public const string KeyFromEnvironment = "Using GEMINI_API_KEY from the environment";
        public const string NoKey = "No key: Piko uses its built-in answers";

        readonly IStudioHost host;
        readonly SceneImages images = new SceneImages();
        readonly IVisualElementScheduledItem poll;
        readonly Button[] menuItems = new Button[5];
        readonly VisualElement[] sections = new VisualElement[5];
        VisualElement pictureDot, engineDot, engineMissing, aiDirectorRow;
        Label pictureStatus, engineFolder, engineStatus, keyStatus, aboutEngine, aboutAiDirector;
        Button[] modes, languages;
        Button playBuild, tourHome, reduceMotion, saveKey, removeKey, themeButton;
        TextField key;
        int selectedSection;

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

            content.Add(Box("settings-rule"));
            var columns = Box("settings-columns"); content.Add(columns);
            var menu = Box("settings-menu"); columns.Add(menu);
            menu.RegisterCallback<NavigationMoveEvent>(OnMenuMove, TrickleDown.TrickleDown);
            var divider = Box("settings-divider"); divider.pickingMode = PickingMode.Ignore; columns.Add(divider);
            var pane = Box("settings-pane"); columns.Add(pane);

            var languageSection = AddSection(menu, pane, 0, "Piko and training language", StudioIconKind.Language);
            languageSection.Add(Text("Piko and trainings use this language.", "pane-lead"));
            languages = Segments(languageSection, index =>
            {
                settings.pikoLanguage = index == 0 ? "en" : "tr"; Select(languages, index); host.SaveSettings();
            }, "English", "Türkçe");

            var modeSection = AddSection(menu, pane, 1, "Default mode for new scenes", StudioIconKind.Layers);
            modeSection.Add(Text("The mode Create starts with. Detailed builds the room layer by layer with Claude Code and Blender on this computer; Quick is local only and rougher.", "pane-lead"));
            modes = Segments(modeSection, index =>
            {
                settings.defaultMode = index == 0 ? "atelier" : "fast"; Select(modes, index); host.SaveSettings();
            }, "Detailed · about 15 min", "Quick · about 1 min");
            var engine = Box("settings-line"); modeSection.Add(engine);
            engine.Add(Text("Engine folder", "settings-field-label"));
            engineFolder = Text("", "settings-value"); engine.Add(engineFolder);
            engine.Add(StudioButtons.Make("Change…", "tertiary", () => { if (host.LocateEngine()) ShowEngine(); }));
            var statusRow = Box("settings-status-row"); modeSection.Add(statusRow);
            engineDot = Box("settings-status-dot"); engineDot.pickingMode = PickingMode.Ignore; statusRow.Add(engineDot);
            engineStatus = Text("", "settings-status"); statusRow.Add(engineStatus);
            engineMissing = EngineBanner.Build(host); modeSection.Add(engineMissing);

            var pikoSection = AddSection(menu, pane, 2, "Piko", StudioIconKind.Piko);
            pikoSection.Add(Text("Piko answers questions inside a scene. It needs a Gemini API key.", "pane-lead"));
            pikoSection.Add(Text("API key", "create-label"));
            var keyBox = Box("settings-key-box"); pikoSection.Add(keyBox);
            key = new TextField { isPasswordField = true, maskChar = '•', maxLength = 200 };
            key.AddToClassList("settings-key");
            key.textEdition.placeholder = "Paste a key to save it on this computer";
            key.RegisterValueChangedCallback(_ => UpdateSaveKey());
            key.RegisterCallback<FocusInEvent>(_ => keyBox.AddToClassList("settings-key-box--focused"));
            key.RegisterCallback<FocusOutEvent>(_ => keyBox.RemoveFromClassList("settings-key-box--focused"));
            keyBox.Add(key);
            keyStatus = Text("", "settings-key-status"); keyBox.Add(keyStatus);
            var keyActions = Box("settings-key-actions"); pikoSection.Add(keyActions);
            saveKey = StudioButtons.Make("Save key", "primary", SaveKey);
            keyActions.Add(saveKey);
            removeKey = StudioButtons.Make("Remove key", "secondary", RemoveKey, StudioIconKind.Trash);
            keyActions.Add(removeKey);

            var motionSection = AddSection(menu, pane, 3, "Motion", StudioIconKind.Motion);
            playBuild = Toggle("Play the build when a new scene opens", () => settings.playBuild, value => settings.playBuild = value);
            playBuild.AddToClassList("settings-toggle--first");
            tourHome = Toggle("Tour the points on the home screen", () => settings.tourHome, value => settings.tourHome = value);
            reduceMotion = Toggle("Reduce motion", () => settings.reduceMotion, value => settings.reduceMotion = value);
            motionSection.Add(playBuild); motionSection.Add(tourHome); motionSection.Add(reduceMotion);

            var aboutSection = AddSection(menu, pane, 4, "About", StudioIconKind.About);
            aboutSection.Add(Text(About, "settings-about"));
            var info = Box("settings-info-list"); aboutSection.Add(info);
            InfoRow(info, "Version", Application.version);
            aboutEngine = InfoRow(info, "Engine", "");
            aiDirectorRow = InfoRowRow(info, "AI director", "", out aboutAiDirector);
            var openData = StudioButtons.Make("Open data folder", "secondary", OpenDataFolder, StudioIconKind.Folder);
            openData.AddToClassList("settings-data-folder");
            aboutSection.Add(openData);
            aboutSection.Add(Text("Keyboard", "settings-subheading"));
            var shortcuts = Box("settings-shortcuts"); aboutSection.Add(shortcuts);
            Shortcut(shortcuts, "Ctrl+N", "Create a scene");
            Shortcut(shortcuts, "Esc", "Close a window or release the mouse");
            Shortcut(shortcuts, "F11", "Toggle full screen");
            Shortcut(shortcuts, "H", "Show or hide points in a scene");
            Shortcut(shortcuts, "Right-click", "Capture the mouse");
            Shortcut(shortcuts, "WASD", "Walk");
            Shortcut(shortcuts, "Shift", "Walk faster");
            Shortcut(shortcuts, "E", "Inspect equipment");

            SelectSection(0);
        }

        VisualElement AddSection(VisualElement menu, VisualElement pane, int index, string title, StudioIconKind icon)
        {
            var item = new Button(() => SelectSection(index));
            item.AddToClassList("settings-menu-item");
            var glyph = new StudioIcon(icon, 18); glyph.AddToClassList("settings-menu-icon");
            item.Add(glyph);
            var label = Text(title, "settings-menu-label");
            item.Add(label);
            menu.Add(item);
            menuItems[index] = item;

            var section = Box("settings-section");
            section.Add(Kicker(title));
            pane.Add(section);
            sections[index] = section;
            return section;
        }

        void SelectSection(int index)
        {
            selectedSection = index;
            for (int i = 0; i < sections.Length; i++)
            {
                bool on = i == index;
                menuItems[i]?.EnableInClassList("is-selected", on);
                if (sections[i] != null) sections[i].style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        void OnMenuMove(NavigationMoveEvent evt)
        {
            if (evt.direction != NavigationMoveEvent.Direction.Up && evt.direction != NavigationMoveEvent.Direction.Down) return;
            int current = Array.IndexOf(menuItems, panel?.focusController?.focusedElement as Button);
            if (current < 0) return;
            int delta = evt.direction == NavigationMoveEvent.Direction.Down ? 1 : -1;
            int next = (current + delta + menuItems.Length) % menuItems.Length;
            SelectSection(next);
            menuItems[next].Focus();
            evt.StopPropagation();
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
            EngineBanner.Show(engineMissing, state);
            engineFolder.text = state.Root ?? "Not found";
            if (aboutEngine != null) aboutEngine.text = state.Root ?? "Not found";
            engineDot.EnableInClassList("settings-status-dot--checking", state.Found && !state.Checked);
            engineDot.EnableInClassList("settings-status-dot--ready", state.Found && state.Checked);
            engineStatus.text = state.Describe();
            UpdateAiDirector(state);
            if (pictureDot == null || pictureStatus == null) return;
            pictureDot.EnableInClassList("iris-picture-dot--ready", state.Found && state.Checked);
            pictureStatus.text = !state.Found ? "Scene engine missing" : state.Checked ? "Scene engine ready" : "Checking the scene engine";
        }

        void UpdateAiDirector(EngineState state)
        {
            if (aiDirectorRow == null || aboutAiDirector == null) return;
            string director = !string.IsNullOrEmpty(state.AiDirector)
                ? state.AiDirector
                : PikoAiConfig.HasStoredKey(PikoAiConfig.ConfigFilePath) ? "Gemini" : null;
            aiDirectorRow.style.display = string.IsNullOrEmpty(director) ? DisplayStyle.None : DisplayStyle.Flex;
            aboutAiDirector.text = director ?? "";
        }

        void UpdateSaveKey()
        {
            bool empty = string.IsNullOrWhiteSpace(key?.value);
            if (saveKey != null) StudioButtons.Lock(saveKey, empty);
            if (keyStatus == null) return;
            if (!empty) keyStatus.text = "Not saved yet";
            else ShowKey();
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
            if (keyStatus != null && string.IsNullOrWhiteSpace(key?.value))
                keyStatus.text = stored ? KeySaved : PikoAiConfig.KeyFromEnvironment() ? KeyFromEnvironment : NoKey;
            if (removeKey != null) removeKey.style.display = stored ? DisplayStyle.Flex : DisplayStyle.None;
            UpdateAiDirector(host.Engine ?? new EngineState());
        }

        void OpenDataFolder()
        {
            try { Process.Start("explorer.exe", StudioPaths.DataRoot); }
            catch (Exception error) { host.Notice("Could not open data folder", error.Message); }
        }

        static Label InfoRow(VisualElement parent, string name, string value)
        {
            InfoRowRow(parent, name, value, out var valueLabel);
            return valueLabel;
        }

        static VisualElement InfoRowRow(VisualElement parent, string name, string value, out Label valueLabel)
        {
            var row = Box("settings-info-row");
            row.Add(Text(name, "settings-info-label"));
            valueLabel = Text(value ?? "", "settings-info-value");
            row.Add(valueLabel);
            parent.Add(row);
            return row;
        }

        static void Shortcut(VisualElement parent, string keycap, string description)
        {
            var row = Box("settings-shortcut-row");
            var cap = Text(keycap, "iris-keycap");
            cap.AddToClassList("settings-shortcut-key");
            row.Add(cap);
            row.Add(Text(description, "settings-shortcut-text"));
            parent.Add(row);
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
