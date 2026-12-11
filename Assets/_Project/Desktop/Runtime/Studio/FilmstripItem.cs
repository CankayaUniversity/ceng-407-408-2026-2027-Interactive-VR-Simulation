using System;
using System.IO;
using UnityEngine;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // One scene in the home strip (232x140): its thumbnail, or the pin logo and its name while it has none; the photo
    // it was made from in a circle at the bottom left; below, its name and "<kind> · <n> points". Click or Enter opens it.
    public sealed class FilmstripItem : VisualElement
    {
        public const float ItemWidth = 232, FrameHeight = 140;
        public SceneEntry Entry { get; }

        public FilmstripItem(SceneEntry entry, Texture thumbnail, Texture sourcePhoto, bool current, Action<SceneEntry> open)
        {
            Entry = entry ?? throw new ArgumentNullException(nameof(entry));
            name = entry.IsUserScene ? Path.GetFileName(entry.Folder) : entry.EnvironmentId;
            AddToClassList("scene-item");
            focusable = true; tabIndex = 0;
            tooltip = entry.Problem ?? entry.Title;

            var frame = new VisualElement(); frame.AddToClassList("scene-frame"); frame.pickingMode = PickingMode.Ignore; Add(frame);
            if (thumbnail != null)
            {
                var image = new Image { image = thumbnail, scaleMode = ScaleMode.ScaleAndCrop, pickingMode = PickingMode.Ignore };
                image.AddToClassList("scene-thumb"); frame.Add(image);
            }
            else
            {
                var placeholder = new VisualElement(); placeholder.AddToClassList("scene-placeholder"); placeholder.pickingMode = PickingMode.Ignore;
                placeholder.Add(new PinLogo(26));
                var title = new Label(entry.Title); title.AddToClassList("scene-placeholder-name"); title.pickingMode = PickingMode.Ignore;
                placeholder.Add(title); frame.Add(placeholder);
            }
            if (sourcePhoto != null)
            {
                var ring = new VisualElement(); ring.AddToClassList("scene-source"); ring.pickingMode = PickingMode.Ignore;
                var photo = new Image { image = sourcePhoto, scaleMode = ScaleMode.ScaleAndCrop, pickingMode = PickingMode.Ignore };
                photo.AddToClassList("scene-source-photo"); ring.Add(photo); frame.Add(ring);
            }

            var heading = new VisualElement(); heading.AddToClassList("scene-heading"); heading.pickingMode = PickingMode.Ignore; Add(heading);
            if (current) { var dot = new VisualElement(); dot.AddToClassList("scene-current-dot"); dot.pickingMode = PickingMode.Ignore; heading.Add(dot); }
            var label = new Label(entry.Title); label.AddToClassList("scene-title"); label.pickingMode = PickingMode.Ignore; heading.Add(label);
            var meta = new Label(Meta(entry)); meta.AddToClassList("scene-meta"); meta.pickingMode = PickingMode.Ignore; Add(meta);
            EnableInClassList("scene-item--current", current);

            RegisterCallback<ClickEvent>(e => { if (e.button == 0) open?.Invoke(entry); });
            RegisterCallback<NavigationSubmitEvent>(e => { open?.Invoke(entry); e.StopPropagation(); });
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
