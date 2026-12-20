using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // One scene in the home strip and the library (232x140): its thumbnail, or the Threshold mark and its name while it has
    // none; the photo it was made from in a circle at the bottom left; below, its name and "<kind> · <n> points" (the
    // open library shows "<kind>[ · v<n>] · <n> points · <n> areas" and when it was opened instead). Click or Enter opens
    // it. Hovering a scene made from a photo plays how it was built (spec "Film şeridi"): the picture fades to the photo,
    // then the seven layers rise over it one by one from the bottom while the corner names each one.
    public sealed class FilmstripItem : VisualElement
    {
        public const float ItemWidth = 232, FrameHeight = 140;
        // The photo shows alone for 450 ms; then a layer starts rising every 420 ms (each takes 0.5 s).
        const float PhotoSeconds = .45f, LayerSeconds = .42f;
        static readonly string[] Roman = { "I", "II", "III", "IV", "V", "VI", "VII" };

        readonly Func<string, Texture> layerImage;
        readonly VisualElement cover, heading;
        readonly Label title, stripMeta, libraryMeta;
        readonly List<Layer> layers = new List<Layer>();
        VisualElement layerBox, actions;
        Button more;
        TextField renameField;
        Action<string> renameCommit;
        Image photo;
        Label step;
        IVisualElementScheduledItem layerTick;
        float layersAt;
        int risen;

        public SceneEntry Entry { get; }
        public VisualElement Frame { get; }
        // Only a scene made from a photo has layers to show; the others only zoom in a little.
        public bool HasLayers => Entry.SourcePhoto != null;
        // The item's height in the closed strip: its picture, with the name on it. NaN until laid out.
        public float StripHeight => Frame.layout.yMax;

        sealed class Layer
        {
            public VisualElement Box;
            public Image Image;
            public string Path;
            public int Number;
        }

        public FilmstripItem(SceneEntry entry, Texture thumbnail, Texture sourcePhoto, bool current, Action<FilmstripItem> open, Func<string, Texture> layerImage = null)
        {
            Entry = entry ?? throw new ArgumentNullException(nameof(entry));
            this.layerImage = layerImage;
            name = entry.IsUserScene ? Path.GetFileName(entry.Folder) : entry.EnvironmentId;
            AddToClassList("scene-item");
            focusable = true; tabIndex = 0;
            tooltip = entry.Problem ?? entry.Title;

            Frame = new VisualElement { pickingMode = PickingMode.Ignore }; Frame.AddToClassList("scene-frame"); Add(Frame);
            if (thumbnail != null)
            {
                var image = new Image { image = thumbnail, scaleMode = ScaleMode.ScaleAndCrop, pickingMode = PickingMode.Ignore };
                image.AddToClassList("scene-thumb"); cover = image;
            }
            else
            {
                cover = new VisualElement { pickingMode = PickingMode.Ignore }; cover.AddToClassList("scene-placeholder");
                cover.Add(new BrandMark(26));
                var title = new Label(entry.Title); title.AddToClassList("scene-placeholder-name"); title.pickingMode = PickingMode.Ignore;
                cover.Add(title);
            }
            cover.AddToClassList("scene-cover"); Frame.Add(cover);
            if (sourcePhoto != null)
            {
                var ring = new VisualElement(); ring.AddToClassList("scene-source"); ring.pickingMode = PickingMode.Ignore;
                var circle = new Image { image = sourcePhoto, scaleMode = ScaleMode.ScaleAndCrop, pickingMode = PickingMode.Ignore };
                circle.AddToClassList("scene-source-photo"); ring.Add(circle); Frame.Add(ring);
            }

            // On the closed strip the name stands on the picture, over this shade; the open library has it below.
            var shade = new VisualElement { pickingMode = PickingMode.Ignore }; shade.AddToClassList("scene-fade");
            shade.style.backgroundImage = IrisWindow.ScrimTexture(); Frame.Add(shade);

            heading = new VisualElement(); heading.AddToClassList("scene-heading"); heading.pickingMode = PickingMode.Ignore; Add(heading);
            if (current) { var dot = new VisualElement(); dot.AddToClassList("scene-current-dot"); dot.pickingMode = PickingMode.Ignore; heading.Add(dot); }
            title = new Label(entry.Title); title.AddToClassList("scene-title"); title.pickingMode = PickingMode.Ignore; heading.Add(title);
            // The strip's line, then the library's two lines; the sheet's class shows one or the other.
            stripMeta = Line(Meta(entry), "scene-meta", "scene-meta--strip");
            libraryMeta = Line(SceneLibrary.Details(entry), "scene-meta", "scene-meta--library");
            Line(SceneLibrary.Opened(entry, DateTime.UtcNow), "scene-opened");
            EnableInClassList("scene-item--current", current);

            // Only the scene's own click or Enter opens it, not one on its buttons or its name field (stopping those
            // events on a button kept the button itself from acting on them).
            RegisterCallback<ClickEvent>(e => { if (e.button == 0 && e.target == this) open?.Invoke(this); });
            RegisterCallback<NavigationSubmitEvent>(e => { if (e.target != this) return; open?.Invoke(this); e.StopPropagation(); });
            RegisterCallback<PointerEnterEvent>(_ => PlayLayers());
            RegisterCallback<PointerLeaveEvent>(_ => ResetLayers());
            RegisterCallback<DetachFromPanelEvent>(_ => layerTick?.Pause());
            // The item or one of its buttons has the keyboard: its buttons show as on hover.
            RegisterCallback<FocusInEvent>(_ => AddToClassList("scene-item--active"));
            RegisterCallback<FocusOutEvent>(_ => RemoveFromClassList("scene-item--active"));
        }

        // The open library's controls (spec "Scenes kütüphanesi"): Watch build and Revise over the picture's bottom
        // right while the pointer is on the scene, and the ⋯ button beside its name for the rest. On the closed strip only
        // Revise shows there (spec "Film şeridi"). An action that is off keeps its reason as its tooltip.
        public void SetActions(IEnumerable<ActionState> hover, Action<SceneAction> run, Action<Button> menu)
        {
            actions?.RemoveFromHierarchy(); more?.RemoveFromHierarchy(); more = null;
            actions = new VisualElement { pickingMode = PickingMode.Ignore };
            actions.AddToClassList("item-actions"); Frame.Add(actions);
            foreach (var state in hover ?? new ActionState[0])
            {
                var action = state.Action;
                var chip = Control(ActionText(action), "item-action", () => run?.Invoke(action));
                chip.AddToClassList("item-action--" + action.ToString().ToLowerInvariant());
                if (!state.Enabled) { chip.SetEnabled(false); chip.tooltip = state.Reason; }
                actions.Add(chip);
            }
            if (menu == null) return;
            more = Control("⋯", "item-more", null);
            more.clicked += () => menu(more);
            more.tooltip = "More for this scene";
            heading.Add(more);
        }

        // Rename in place: the name becomes a field with the text selected. Enter, or leaving the field, hands the text
        // to `commit`; EndEditTitle puts the name back without it (Esc is the library's).
        public void EditTitle(Action<string> commit)
        {
            if (renameField != null) return;
            renameCommit = commit;
            var field = renameField = new TextField { value = Entry.Title, maxLength = SceneVersions.MaxTitle };
            field.AddToClassList("scene-rename");
            title.style.display = DisplayStyle.None;
            heading.Insert(heading.IndexOf(title) + 1, field);
            // Not the scene's own click or Enter, which open it.
            field.RegisterCallback<ClickEvent>(e => e.StopPropagation());
            field.RegisterCallback<NavigationSubmitEvent>(e => { e.StopPropagation(); FinishTitle(field); });
            field.RegisterCallback<KeyDownEvent>(e =>
            {
                // Esc is the library's (it puts the name back): the field must not take it first, put its text back
                // and lose its focus, which would save the name.
                if (e.keyCode == KeyCode.Escape) { e.StopPropagation(); return; }
                if (e.keyCode != KeyCode.Return && e.keyCode != KeyCode.KeypadEnter) return;
                e.StopPropagation(); FinishTitle(field);
            }, TrickleDown.TrickleDown);
            field.RegisterCallback<FocusOutEvent>(_ => FinishTitle(field));
            field.schedule.Execute(() => { if (renameField != field) return; field.Focus(); field.SelectAll(); });
        }

        public void EndEditTitle()
        {
            renameCommit = null;
            if (renameField == null) return;
            var field = renameField; renameField = null;
            field.RemoveFromHierarchy();
            title.style.display = DisplayStyle.Flex;
        }

        void FinishTitle(TextField field)
        {
            if (field != renameField || renameCommit == null) return;
            var commit = renameCommit; renameCommit = null;
            commit(field.value);
        }

        Label Line(string text, params string[] classes)
        {
            var line = new Label(text) { pickingMode = PickingMode.Ignore };
            foreach (var name in classes) line.AddToClassList(name);
            Add(line);
            return line;
        }

        static Button Control(string text, string className, Action click)
        {
            var button = new Button(click) { text = text };
            button.AddToClassList(className);
            return button;
        }

        static string ActionText(SceneAction action) => action == SceneAction.WatchBuild ? "Watch build" : action.ToString();

        // From the start: the photo, then the layers. The images are read the first time they are needed.
        public void PlayLayers()
        {
            if (!HasLayers || layerImage == null) return;
            BuildLayers();
            if (photo.image == null) photo.image = layerImage(Entry.SourcePhoto);
            // The layers drop back at once (no transition), then rise on the tick.
            layerBox.AddToClassList("scene-layers--still");
            foreach (var layer in layers) layer.Box.RemoveFromClassList("scene-layer--up");
            cover.AddToClassList("scene-cover--hidden");
            step.text = "PHOTO";
            AddToClassList("scene-item--layers");
            risen = 0; layersAt = Time.unscaledTime;
            Load(0);
            layerTick?.Pause();
            layerTick = schedule.Execute(StepLayers).Every(30);
        }

        // Back to the picture; the layers stay where they are under it until the next hover.
        public void ResetLayers()
        {
            layerTick?.Pause();
            RemoveFromClassList("scene-item--layers");
            cover.RemoveFromClassList("scene-cover--hidden");
        }

        void StepLayers()
        {
            layerBox.RemoveFromClassList("scene-layers--still");
            float since = Time.unscaledTime - layersAt;
            int due = since < PhotoSeconds ? 0 : Mathf.Min(layers.Count, 1 + Mathf.FloorToInt((since - PhotoSeconds) / LayerSeconds));
            while (risen < due)
            {
                var layer = layers[risen];
                Load(risen);
                layer.Box.AddToClassList("scene-layer--up");
                step.text = StageText(layer.Number);
                risen++;
                Load(risen);   // the next one, ahead of time
            }
            if (risen >= layers.Count) layerTick.Pause();
        }

        void Load(int index)
        {
            if (index < 0 || index >= layers.Count || layers[index].Image.image != null) return;
            layers[index].Image.image = layerImage(layers[index].Path);
        }

        // The photo at the bottom, one box per layer above it (each grows from the bottom and shows its image fixed to
        // the frame's bottom edge), all under the picture; the step name in the top right corner.
        void BuildLayers()
        {
            if (layerBox != null) return;
            layerBox = new VisualElement { pickingMode = PickingMode.Ignore };
            layerBox.AddToClassList("scene-layers");
            photo = new Image { scaleMode = ScaleMode.ScaleAndCrop, pickingMode = PickingMode.Ignore };
            photo.AddToClassList("scene-layer-photo"); layerBox.Add(photo);
            for (int i = 0; i < Entry.Stages.Count; i++)
            {
                var path = Entry.Stages[i];
                var box = new VisualElement { pickingMode = PickingMode.Ignore }; box.AddToClassList("scene-layer");
                var image = new Image { scaleMode = ScaleMode.ScaleAndCrop, pickingMode = PickingMode.Ignore };
                image.AddToClassList("scene-layer-image"); box.Add(image); layerBox.Add(box);
                layers.Add(new Layer { Box = box, Image = image, Path = path, Number = StageNumber(path, i + 1) });
            }
            Frame.Insert(0, layerBox);
            step = new Label { pickingMode = PickingMode.Ignore };
            step.AddToClassList("scene-step");
            StudioTheme.ApplyMono(step);
            Frame.Add(step);
        }

        // "III · MATERIAL"
        public static string StageText(int number) =>
            number >= 1 && number <= Roman.Length ? Roman[number - 1] + " · " + SceneEngine.StageNames[number - 1].ToUpperInvariant() : "PHOTO";

        // stage-3.jpg is the third layer.
        static int StageNumber(string path, int fallback)
        {
            var name = Path.GetFileNameWithoutExtension(path) ?? "";
            return name.StartsWith("stage-", StringComparison.OrdinalIgnoreCase) && int.TryParse(name.Substring(6), out var number) ? number : fallback;
        }

        // "Atelier · 12 points"; a scene that cannot be read says so instead.
        public static string Meta(SceneEntry entry)
        {
            if (entry.Problem != null) return "Needs repair";
            if (entry.Kind == SceneKind.Captured && entry.Points == 0) return SceneLibrary.KindText(entry);
            return SceneLibrary.KindText(entry) + " · " + entry.Points + (entry.Points == 1 ? " point" : " points");
        }
    }
}
