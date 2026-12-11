using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // One scene in the home strip (232x140): its thumbnail, or the pin logo and its name while it has none; the photo
    // it was made from in a circle at the bottom left; below, its name and "<kind> · <n> points". Click or Enter opens it.
    // Hovering a scene made from a photo plays how it was built (spec "Film şeridi"): the picture fades to the photo,
    // then the seven layers rise over it one by one from the bottom while the corner names each one.
    public sealed class FilmstripItem : VisualElement
    {
        public const float ItemWidth = 232, FrameHeight = 140;
        // The photo shows alone for 450 ms; then a layer starts rising every 420 ms (each takes 0.5 s).
        const float PhotoSeconds = .45f, LayerSeconds = .42f;
        static readonly string[] Roman = { "I", "II", "III", "IV", "V", "VI", "VII" };

        readonly Func<string, Texture> layerImage;
        readonly VisualElement cover;
        readonly List<Layer> layers = new List<Layer>();
        VisualElement layerBox;
        Image photo;
        Label step;
        IVisualElementScheduledItem layerTick;
        float layersAt;
        int risen;

        public SceneEntry Entry { get; }
        public VisualElement Frame { get; }
        // Only a scene made from a photo has layers to show; the others only zoom in a little.
        public bool HasLayers => Entry.SourcePhoto != null;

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
                cover.Add(new PinLogo(26));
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

            var heading = new VisualElement(); heading.AddToClassList("scene-heading"); heading.pickingMode = PickingMode.Ignore; Add(heading);
            if (current) { var dot = new VisualElement(); dot.AddToClassList("scene-current-dot"); dot.pickingMode = PickingMode.Ignore; heading.Add(dot); }
            var label = new Label(entry.Title); label.AddToClassList("scene-title"); label.pickingMode = PickingMode.Ignore; heading.Add(label);
            var meta = new Label(Meta(entry)); meta.AddToClassList("scene-meta"); meta.pickingMode = PickingMode.Ignore; Add(meta);
            EnableInClassList("scene-item--current", current);

            RegisterCallback<ClickEvent>(e => { if (e.button == 0) open?.Invoke(this); });
            RegisterCallback<NavigationSubmitEvent>(e => { open?.Invoke(this); e.StopPropagation(); });
            RegisterCallback<PointerEnterEvent>(_ => PlayLayers());
            RegisterCallback<PointerLeaveEvent>(_ => ResetLayers());
            RegisterCallback<DetachFromPanelEvent>(_ => layerTick?.Pause());
        }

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
            return KindLabel(entry.Kind) + " · " + entry.Points + (entry.Points == 1 ? " point" : " points");
        }

        public static string KindLabel(SceneKind kind)
        {
            switch (kind)
            {
                case SceneKind.Team: return "Team";
                case SceneKind.Atelier: return "Atelier";
                case SceneKind.Fast: return "Fast";
                default: return "Imported";
            }
        }
    }
}
