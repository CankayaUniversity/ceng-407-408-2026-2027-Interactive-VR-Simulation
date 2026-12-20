using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;
using Object = UnityEngine.Object;

namespace WorkplaceStudio.Desktop
{
    // Revise (spec "Revise penceresi"), an iris window from a scene's Revise button: what should change, and up to three
    // new photos of the same place beside the one the scene was made from (amber frame). One of the two is needed;
    // Start also waits for the Revise action to be on (the engine found, Atelier ready, no other job). The line beside
    // Start names the new version; the scene revised stays as it is.
    public sealed class ReviseWindow : IrisWindow
    {
        public const string Placeholder = "Add a fire extinguisher next to the door. Make the light warmer.";
        public const string NeedsSomething = "Write what should change, or add a photo.";
        const int ThumbWidth = 160, ThumbHeight = 100;
        static readonly string[] PhotoExtensions = { ".jpg", ".jpeg", ".png" };

        readonly IStudioHost host;
        readonly SceneEntry scene;
        readonly SceneImages images = new SceneImages();
        readonly IVisualElementScheduledItem poll;
        readonly List<string> photos = new List<string>();
        readonly List<Texture2D> textures = new List<Texture2D>();
        Texture2D sourceTexture;
        VisualElement photoRow;
        Button add, start;
        Label result, reason;
        TextField request;

        public ReviseWindow(IStudioHost host, SceneEntry scene) : base(host, "revise-window", "Revise")
        {
            this.host = host;
            this.scene = scene;
            poll = schedule.Execute(UpdateStart).Every(500);
            poll.Pause();
        }

        protected override float PictureShare => .30f;

        public SceneEntry Scene => scene;
        public string NextTitle => SceneVersions.Next(scene.Title, (host.Scenes ?? new SceneEntry[0]).Select(s => s.Title));

        // A chosen or dropped photo, while there is room for it.
        public bool AddPhoto(string path)
        {
            if (string.IsNullOrEmpty(path) || photos.Count >= SceneEngine.MaxRevisePhotos) return false;
            if (photos.Any(p => string.Equals(p, path, System.StringComparison.OrdinalIgnoreCase))) return false;
            var extension = Path.GetExtension(path).ToLowerInvariant();
            var loaded = PhotoExtensions.Contains(extension) ? ThumbnailCapture.Load(path, ThumbWidth * 2, ThumbHeight * 2) : null;
            if (loaded == null) { host.Notice("Not a photo", "Choose a JPG or PNG photo of the same place."); return false; }
            photos.Add(path); textures.Add(loaded);
            ShowPhotos();
            return true;
        }

        public void Dispose()
        {
            ShowPicture(null, "", "");
            images.Dispose();
            foreach (var texture in textures) if (texture != null) Object.Destroy(texture);
            textures.Clear(); photos.Clear();
            if (sourceTexture != null) Object.Destroy(sourceTexture);
            sourceTexture = null;
        }

        protected override void Build(VisualElement content)
        {
            content.Add(Kicker("What should change?"));
            request = new TextField { multiline = true, maxLength = 2000 };
            request.AddToClassList("create-request"); request.AddToClassList("revise-request");
            request.textEdition.placeholder = Placeholder;
            request.RegisterValueChangedCallback(_ => UpdateStart());
            content.Add(request);

            content.Add(Kicker("Add photos"));
            photoRow = Box("revise-photos"); content.Add(photoRow);
            content.Add(Text("Another angle or a close-up of the same place. Up to 3.", "create-hint"));

            var foot = Box("create-foot"); content.Add(foot);
            start = StudioButtons.Make("Start", "primary", Start, StudioIconKind.Create, "revise-start");
            foot.Add(start);
            result = Text("", "revise-result"); foot.Add(result);
            reason = Text("", "create-reason"); reason.AddToClassList("revise-reason"); content.Add(reason);

            var source = scene.Folder != null ? SceneSource.Photo(scene.Folder) : null;
            if (source != null) sourceTexture = ThumbnailCapture.Load(source, ThumbWidth * 2, ThumbHeight * 2);
            ShowPhotos();
        }

        protected override void OnOpened()
        {
            var picture = images.Picture(scene);
            if (picture != null) ShowPicture(picture, scene.Title, "Current scene");
            else ShowPicture(null, "", "", scene.Title);
            UpdateStart();
            poll.Resume();
        }

        protected override void OnClosed()
        {
            poll.Pause();
            ShowPicture(null, "", "");
            images.Dispose();
        }

        // The source photo first (amber frame), then the new ones with a ✕ on hover, then "+ Add photo" while there is room.
        void ShowPhotos()
        {
            if (photoRow == null) return;
            photoRow.Clear();
            var first = Thumb(sourceTexture, "revise-photo--source");
            first.tooltip = "The photo this scene was made from";
            photoRow.Add(first);
            for (int i = 0; i < photos.Count; i++)
            {
                int index = i;
                var thumb = Thumb(textures[i], "revise-photo--added");
                thumb.tooltip = Path.GetFileName(photos[i]);
                var remove = Plain("✕", "revise-photo-remove", () => RemovePhoto(index));
                remove.tooltip = "Remove this photo";
                thumb.Add(remove);
                photoRow.Add(thumb);
            }
            add = Plain("+ Add photo", "revise-add", () => { var picked = host.PickPhoto(); if (picked != null) AddPhoto(picked); });
            add.style.display = photos.Count < SceneEngine.MaxRevisePhotos ? DisplayStyle.Flex : DisplayStyle.None;
            photoRow.Add(add);
            UpdateStart();
        }

        void RemovePhoto(int index)
        {
            if (index < 0 || index >= photos.Count) return;
            if (textures[index] != null) Object.Destroy(textures[index]);
            photos.RemoveAt(index); textures.RemoveAt(index);
            ShowPhotos();
            add?.Focus();
        }

        static VisualElement Thumb(Texture texture, string className)
        {
            var thumb = Box("revise-photo"); thumb.AddToClassList(className);
            if (texture != null)
            {
                var image = new Image { image = texture, scaleMode = ScaleMode.ScaleAndCrop, pickingMode = PickingMode.Ignore };
                image.AddToClassList("revise-photo-image");
                thumb.Add(image);
            }
            return thumb;
        }

        // Start needs a request or a photo, and the Revise action on (SceneActions); the reason shows under it otherwise.
        void UpdateStart()
        {
            if (start == null) return;
            var action = SceneActions.For(scene, host.Engine).First(s => s.Action == SceneAction.Revise);
            bool something = SceneEngine.CanRevise(request.value, photos.Count);
            string why = !action.Enabled ? (action.Reason ?? SceneActions.NeedsEngine) : !something ? NeedsSomething : null;
            StudioButtons.Lock(start, why != null);
            result.text = "Creates " + NextTitle + ". The current version stays.";
            reason.text = why ?? "";
            reason.style.display = why != null ? DisplayStyle.Flex : DisplayStyle.None;
        }

        void Start()
        {
            if (!start.enabledSelf) return;
            host.StartRevision(scene, request.value ?? "", photos.ToList());
        }
    }
}
