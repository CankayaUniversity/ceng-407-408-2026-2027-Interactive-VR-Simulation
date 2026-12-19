using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;
using Object = UnityEngine.Object;

namespace WorkplaceStudio.Desktop
{
    // Create (spec "Create penceresi"), an iris window with three ways to a new scene, without boxes: from a photo
    // (chosen or dropped onto the window, with what the scene should teach and the mode), a GLB model, or a project
    // folder. Start stays off until there is a photo, the engine is on this computer, no other scene is being built and,
    // for Atelier, Atelier is ready; the reason shows beside it.
    public sealed class CreateWindow : IrisWindow
    {
        public const string NoEngine = "The scene engine was not found on this computer.";
        public const string NoPhoto = "Choose or drop a photo first.";
        public const string AtelierNotReady = "Atelier needs Claude Code signed in on this computer (run claude, then /login). Fast works without it.";
        // The preview's texture size: large enough for the split picture panel as well as the frame.
        const int PreviewWidth = 960, PreviewHeight = 600;
        static readonly string[] PhotoExtensions = { ".jpg", ".jpeg", ".png" };

        readonly IStudioHost host;
        readonly SceneImages images = new SceneImages();
        readonly IVisualElementScheduledItem poll;
        string photo;
        Texture2D preview;
        bool atelier;
        VisualElement frame, engineMissing;
        Image previewImage;
        Label dropHint, fileName, reason, modeHint;
        TextField request;
        Button choose, start;
        Button[] modes;

        public CreateWindow(IStudioHost host) : base(host, "create-window", "Create")
        {
            this.host = host;
            atelier = host.Settings?.defaultMode != "fast";
            poll = schedule.Execute(UpdateStart).Every(500);
            poll.Pause();
        }

        public string Photo => photo;
        protected override float PictureShare => .42f;

        // A chosen or dropped file: kept when it reads as a photo, else the user is told why not.
        public bool UsePhoto(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            var extension = Path.GetExtension(path).ToLowerInvariant();
            var loaded = PhotoExtensions.Contains(extension) ? ThumbnailCapture.Load(path, PreviewWidth, PreviewHeight) : null;
            if (loaded == null) { host.Notice("Not a photo", "Choose a JPG or PNG photo of a workplace."); return false; }
            if (preview != null) Object.Destroy(preview);
            preview = loaded; photo = path;
            ShowPhoto();
            return true;
        }

        // A scene was made from this photo: the window starts empty next time.
        public void ClearPhoto()
        {
            photo = null;
            if (preview != null) Object.Destroy(preview);
            preview = null;
            if (request != null) request.value = "";
            ShowPhoto();
        }

        public void Dispose()
        {
            ShowPicture(null, "", "");
            if (preview != null) Object.Destroy(preview);
            preview = null;
            images.Dispose();
        }

        protected override void Build(VisualElement content)
        {
            content.Add(Kicker("From a photo"));
            engineMissing = Box("create-engine-missing"); content.Add(engineMissing);
            engineMissing.Add(Text(NoEngine, "create-engine-text"));
            Button settings = null;
            settings = StudioButtons.Make("Open Settings", "tertiary", () => { Close(true); host.ShowSettings(settings); });
            engineMissing.Add(settings);

            var photoRow = Box("create-photo"); content.Add(photoRow);
            frame = Box("create-photo-frame"); photoRow.Add(frame);
            previewImage = new Image { scaleMode = ScaleMode.ScaleAndCrop, pickingMode = PickingMode.Ignore };
            previewImage.AddToClassList("create-photo-image"); frame.Add(previewImage);
            dropHint = Text("Drop a photo here", "create-photo-drop"); frame.Add(dropHint);
            var side = Box("create-photo-side"); photoRow.Add(side);
            choose = StudioButtons.Make("Choose photo…", "secondary", () => { var picked = host.PickPhoto(); if (picked != null) UsePhoto(picked); });
            side.Add(choose);
            fileName = Text("", "create-file"); side.Add(fileName);
            side.Add(Text("or drop a photo onto this window", "create-hint"));

            content.Add(Text("What should the scene teach? (optional)", "create-label"));
            request = new TextField { multiline = true, maxLength = 2000 };
            request.AddToClassList("create-request");
            request.textEdition.placeholder = "Hand hygiene before touching the patient. Where the fire extinguisher is.";
            content.Add(request);

            content.Add(Text("Mode", "create-label"));
            modes = Segments(content, index => SetMode(index == 0), "Atelier · ~15 min", "Fast · ~1 min");
            modeHint = Text("", "create-mode-hint"); content.Add(modeHint);

            var foot = Box("create-foot"); content.Add(foot);
            start = StudioButtons.Make("Create scene", "primary", Start, StudioIconKind.Create, "create-start");
            foot.Add(start);
            reason = Text("", "create-reason"); foot.Add(reason);

            content.Add(Kicker("From a file"));
            content.Add(Row("Import a GLB model", "A 3D model made elsewhere, opened as a new scene.", () => { if (host.ImportModel()) Close(true); }));
            content.Add(Row("Open a project folder", "A Studio project saved on this computer or shared with you.", () => { if (host.OpenProjectFolder()) Close(true); }));

            SetMode(atelier);
            ShowPhoto();
        }

        protected override void OnOpened()
        {
            host.CheckEngine();
            UpdatePicture();
            UpdateStart();
            poll.Resume();
        }

        protected override void OnClosed() => poll.Pause();

        void SetMode(bool value)
        {
            atelier = value;
            Select(modes, value ? 0 : 1);
            modeHint.text = value
                ? "Claude Code and Blender build it layer by layer on this computer, with your Claude subscription."
                : "A depth mesh made from the photo on this computer: quicker, rougher.";
            UpdateStart();
        }

        void UpdatePicture()
        {
            if (preview != null) ShowPicture(preview, "Your photo", "It becomes one walkable scene");
            else ShowPicture(images.Picture(host.Backdrop), "Photos become a scene", "Choose a photo to start");
        }

        void ShowPhoto()
        {
            UpdatePicture();
            if (frame == null) return;
            previewImage.image = preview;
            previewImage.style.display = preview != null ? DisplayStyle.Flex : DisplayStyle.None;
            dropHint.style.display = preview != null ? DisplayStyle.None : DisplayStyle.Flex;
            frame.EnableInClassList("create-photo-frame--filled", preview != null);
            choose.text = photo == null ? "Choose photo…" : "Change photo…";
            fileName.text = photo != null ? Path.GetFileName(photo) : "";
            fileName.style.display = photo != null ? DisplayStyle.Flex : DisplayStyle.None;
            UpdateStart();
        }

        void UpdateStart()
        {
            if (start == null) return;
            var engine = host.Engine ?? new EngineState();
            engineMissing.style.display = engine.Found ? DisplayStyle.None : DisplayStyle.Flex;
            string why = null;
            if (!engine.Found) why = SceneActions.NeedsEngine + ".";
            else if (engine.JobRunning) why = SceneActions.JobRunning;
            else if (photo == null) why = NoPhoto;
            else if (atelier && !engine.Checked) why = SceneActions.CheckingEngine;
            else if (atelier && !engine.AtelierReady) why = AtelierNotReady;
            StudioButtons.Lock(start, why != null);
            reason.text = why ?? (atelier ? "About 15 minutes. You can leave this screen meanwhile." : "About a minute.");
        }

        void Start()
        {
            if (photo == null) return;
            host.StartPhotoJob(photo, request.value ?? "", atelier);
        }

        // One way in from a file: its name and a line under it, the arrow on the right.
        static Button Row(string title, string line, Action click)
        {
            var row = new Button(click); row.AddToClassList("iris-row");
            var words = Box("iris-row-words"); row.Add(words);
            var name = Text(title, "iris-row-title"); StudioTheme.ApplyDisplay(name); words.Add(name);
            words.Add(Text(line, "iris-row-line"));
            row.Add(Text("→", "iris-row-arrow"));
            return row;
        }
    }
}
