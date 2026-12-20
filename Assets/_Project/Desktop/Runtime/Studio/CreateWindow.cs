using System;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;
using Object = UnityEngine.Object;

namespace WorkplaceStudio.Desktop
{
    // Create a scene (spec "Create penceresi"): a split iris window for building a scene from one photo (with an
    // optional teach prompt and Detailed/Quick mode), one phone video, or importing a GLB model, plus the live
    // building view while a scene job runs.
    public sealed class CreateWindow : IrisWindow
    {
        public const string NoEngine = "The scene engine was not found on this computer.";
        public const string NoPhoto = "Add at least one photo to start.";
        public const string NoVideo = "Add a video to start.";
        public const string NoVideoTools = "The video tools are not installed.";
        public const string AtelierNotReady = "Detailed needs Claude Code signed in on this computer (run claude, then /login). Quick works without it.";
        const int PreviewWidth = 960, PreviewHeight = 600, VideoMinutes = 25, FinishMinutes = 5;
        const float NarrowHeight = 800f;
        static readonly string[] PhotoExtensions = { ".jpg", ".jpeg", ".png" };

        sealed class LayerRow
        {
            public VisualElement Root, Dot, Track, Fill;
            public StudioIcon Check;
            public Label Name, Time;
        }

        readonly IStudioHost host;
        readonly IVisualElementScheduledItem poll;
        string photo, invalidFile, video, invalidVideo, buildingImageKey, voiceText = "";
        Texture2D preview, buildingTexture;
        bool atelier, videoMode, buildingShown, finishWithClaude = true;
        VisualElement form, building, engineMissing, errorRow, dropArea, tray, validWrap, validThumb, invalidThumb, photoFieldBlock, videoFieldBlock, photoModeBlock, videoModeBlock, foot, otherSources, quickRow, quickFill, voiceRow, voiceDot;
        StudioIcon dropIcon, videoTileIcon;
        Image previewImage;
        Label errorText, dropTitle, validCaption, invalidCaption, trayHint, countLabel, reason, modeHint, videoHint, buildSub;
        FadingLabel voiceLabel;
        IVisualElementScheduledItem voiceSwap;
        TextField request, videoName;
        Button start, dropButton, removeButton, finishToggle;
        Button[] kindTabs, modes;
        LayerRow[] layerRows;

        public CreateWindow(IStudioHost host) : base(host, "create-window", "Create a scene")
        {
            this.host = host;
            atelier = host.Settings?.defaultMode != "fast";
            poll = schedule.Execute(RefreshJob).Every(500);
            poll.Pause();
            RegisterCallback<KeyDownEvent>(OnKeyDown, TrickleDown.TrickleDown);
            RegisterCallback<GeometryChangedEvent>(_ => LayoutFooter());
            Footer.RegisterCallback<GeometryChangedEvent>(_ => UpdateScrollPadding());
        }

        public string Photo => photo;
        public bool VideoMode => videoMode;
        public bool ShowingBuilding => buildingShown;
        protected override float PictureShare => .42f;

        // A chosen or dropped file: kept when it reads as a photo, else shown as an inline error tile in the tray.
        public bool UsePhoto(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            var extension = Path.GetExtension(path).ToLowerInvariant();
            var loaded = PhotoExtensions.Contains(extension) ? ThumbnailCapture.Load(path, PreviewWidth, PreviewHeight) : null;
            if (loaded == null)
            {
                invalidFile = path;
                ShowMedia();
                return false;
            }
            if (preview != null) Object.Destroy(preview);
            preview = loaded; photo = path; invalidFile = null;
            ShowMedia();
            return true;
        }

        public bool UseVideo(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            var extension = Path.GetExtension(path).ToLowerInvariant();
            if (!SceneEngine.VideoExtensions.Contains(extension) || !File.Exists(path))
            {
                invalidVideo = path;
                ShowMedia();
                return false;
            }
            video = path; invalidVideo = null;
            ShowMedia();
            return true;
        }

        public void UseFiles(string[] files)
        {
            if (files == null || files.Length == 0) return;
            foreach (var file in files)
            {
                if (string.IsNullOrEmpty(file)) continue;
                var ext = Path.GetExtension(file).ToLowerInvariant();
                if (PhotoExtensions.Contains(ext)) { SetVideoMode(false); UsePhoto(file); return; }
                if (SceneEngine.VideoExtensions.Contains(ext)) { SetVideoMode(true); UseVideo(file); return; }
            }
            var first = files.FirstOrDefault(f => !string.IsNullOrEmpty(f));
            if (first == null) return;
            if (videoMode) UseVideo(first); else UsePhoto(first);
        }

        // A scene was made: the window starts empty next time, keeping the chosen tab.
        public void Clear()
        {
            photo = null; invalidFile = null; video = null; invalidVideo = null;
            if (preview != null) Object.Destroy(preview);
            preview = null;
            if (request != null) request.value = "";
            if (videoName != null) videoName.value = "";
            ShowMedia();
        }

        public void Dispose()
        {
            ShowPicture(null, "", "");
            if (preview != null) Object.Destroy(preview);
            preview = null;
            DisposeBuildingTexture();
        }

        public void RefreshJob()
        {
            if (form == null) return;
            var job = host.Job;
            if (host.JobRunning && job != null)
            {
                ShowBuilding(true);
                UpdateBuilding(job);
                return;
            }
            if (buildingShown) ShowBuilding(false);
            UpdateStart();
        }

        protected override void Build(VisualElement content)
        {
            form = Box("create-form"); content.Add(form);
            Button openSettings = null;
            engineMissing = EngineBanner.Build(host, () => { Close(true); host.ShowSettings(openSettings); });
            openSettings = engineMissing.Query<Button>().ToList().FirstOrDefault(b => b.text == "Open Settings");
            form.Add(engineMissing);

            kindTabs = Segments(form, index => SetVideoMode(index == 1), "Photo", "Video");
            kindTabs[0].parent.AddToClassList("create-tabs");

            var mediaBlock = Box("create-media-block"); form.Add(mediaBlock);
            errorRow = Box("create-error-row"); errorRow.style.display = DisplayStyle.None; mediaBlock.Add(errorRow);
            var errorMain = Box("create-error-main"); errorRow.Add(errorMain);
            var alertIcon = new StudioIcon(StudioIconKind.Alert, 18); alertIcon.AddToClassList("create-error-icon"); errorMain.Add(alertIcon);
            errorText = Text("", "create-error-text"); errorMain.Add(errorText);
            errorRow.Add(StudioButtons.Make("Remove it", "tertiary", ClearInvalid));

            dropArea = Box("create-drop-area"); mediaBlock.Add(dropArea);
            dropIcon = new StudioIcon(StudioIconKind.Photos, 24); dropIcon.AddToClassList("create-drop-icon"); dropArea.Add(dropIcon);
            dropTitle = Text("Drop a photo of one room", "create-drop-title"); dropArea.Add(dropTitle);
            dropButton = StudioButtons.Make("Choose photo…", "secondary", () =>
            {
                var picked = videoMode ? host.PickVideo() : host.PickPhoto();
                if (picked == null) return;
                if (videoMode) UseVideo(picked); else UsePhoto(picked);
            });
            dropArea.Add(dropButton);

            tray = new ScrollView(ScrollViewMode.Horizontal); tray.AddToClassList("create-media-tray");
            tray.style.display = DisplayStyle.None; mediaBlock.Add(tray);
            validWrap = Box("media-thumb-wrap");
            validThumb = Box("media-thumb");
            previewImage = new Image { scaleMode = ScaleMode.ScaleAndCrop, pickingMode = PickingMode.Ignore };
            previewImage.AddToClassList("media-thumb-image"); validThumb.Add(previewImage);
            videoTileIcon = new StudioIcon(StudioIconKind.Video, 24); videoTileIcon.AddToClassList("media-thumb-video-icon");
            validThumb.Add(videoTileIcon);
            removeButton = new Button(RemoveMedia) { tooltip = "Remove photo" };
            removeButton.AddToClassList("thumb-remove"); removeButton.Add(new StudioIcon(StudioIconKind.Close, 12));
            validThumb.Add(removeButton);
            validWrap.Add(validThumb);
            validCaption = Text("", "media-thumb-name");
            validWrap.Add(validCaption);
            tray.Add(validWrap);

            invalidThumb = Box("media-thumb-wrap");
            var badBox = Box("media-thumb"); badBox.AddToClassList("media-thumb--invalid");
            var badBadge = Box("media-thumb-invalid-badge"); badBadge.pickingMode = PickingMode.Ignore;
            var badIcon = new StudioIcon(StudioIconKind.Alert, 16); badIcon.AddToClassList("media-thumb-invalid-icon");
            badBadge.Add(badIcon); badBox.Add(badBadge); invalidThumb.Add(badBox);
            invalidCaption = Text("", "media-thumb-caption"); invalidThumb.Add(invalidCaption);
            tray.Add(invalidThumb);

            var trayMeta = Box("create-tray-meta"); mediaBlock.Add(trayMeta);
            trayHint = Text("", "create-hint"); trayMeta.Add(trayHint);
            countLabel = Text("", "create-count"); trayMeta.Add(countLabel);

            photoFieldBlock = Box("create-field-block"); form.Add(photoFieldBlock);
            var labelRow = Box("create-field-label-row"); photoFieldBlock.Add(labelRow);
            labelRow.Add(Text("What should the scene teach?", "create-label"));
            labelRow.Add(Text(" (optional)", "create-label-optional"));
            request = new TextField { multiline = true, maxLength = 2000 };
            request.AddToClassList("create-request");
            request.textEdition.placeholder = "Hand hygiene before touching the patient. Where the fire extinguisher is.";
            photoFieldBlock.Add(request);

            videoFieldBlock = Box("create-field-block"); form.Add(videoFieldBlock);
            var nameLabelRow = Box("create-field-label-row"); videoFieldBlock.Add(nameLabelRow);
            nameLabelRow.Add(Text("Name", "create-label"));
            nameLabelRow.Add(Text(" (optional)", "create-label-optional"));
            videoName = new TextField { maxLength = 100 };
            videoName.AddToClassList("create-request"); videoName.AddToClassList("create-name");
            videoName.textEdition.placeholder = "Captured room";
            videoFieldBlock.Add(videoName);

            photoModeBlock = Box("create-mode-block"); form.Add(photoModeBlock);
            photoModeBlock.Add(Text("Mode", "create-label"));
            modes = Segments(photoModeBlock, index => SetMode(index == 0), "Detailed · about 15 min", "Quick · about 1 min");
            modeHint = Text("", "create-mode-hint"); photoModeBlock.Add(modeHint);

            videoModeBlock = Box("create-mode-block"); form.Add(videoModeBlock);
            videoModeBlock.Add(Text("Built on this computer", "create-label"));
            finishToggle = new Button(ToggleFinish) { name = "create-finish" };
            finishToggle.AddToClassList("settings-toggle");
            finishToggle.EnableInClassList("settings-toggle--on", finishWithClaude);
            finishToggle.Add(Text("Finish with Claude", "settings-toggle-text"));
            var track = Box("settings-switch"); track.pickingMode = PickingMode.Ignore;
            var knob = Box("settings-switch-knob"); knob.pickingMode = PickingMode.Ignore;
            track.Add(knob); finishToggle.Add(track);
            videoModeBlock.Add(finishToggle);
            videoHint = Text("", "create-mode-hint"); videoModeBlock.Add(videoHint);

            foot = Box("create-foot"); form.Add(foot);
            reason = Text("", "create-reason"); foot.Add(reason);
            var footActions = Box("create-foot-actions"); foot.Add(footActions);
            start = StudioButtons.Make("Create scene", "primary", Start, StudioIconKind.Create, "create-start");
            footActions.Add(start);
            footActions.Add(Text("Enter", "iris-keycap"));

            otherSources = Box("create-other-sources"); form.Add(otherSources);
            otherSources.Add(Text("Other sources", "create-other-label"));
            otherSources.Add(StudioButtons.Make("Import a GLB model", "secondary", () => { if (host.ImportModel()) Close(true); }, StudioIconKind.Glb));

            BuildBuilding(content);
            SetMode(atelier);
            SetVideoMode(false);
        }

        void BuildBuilding(VisualElement content)
        {
            building = Box("create-building"); building.style.display = DisplayStyle.None; content.Add(building);
            buildSub = Text("", "create-build-sub"); building.Add(buildSub);
            var layerList = Box("create-layer-list"); building.Add(layerList);
            int maxRows = Math.Max(SceneEngine.StageNames.Length, SceneEngine.VideoNames(true).Length);
            layerRows = new LayerRow[maxRows];
            for (int i = 0; i < maxRows; i++)
            {
                var row = new LayerRow
                {
                    Root = Box("create-layer-row"),
                    Dot = Box("create-layer-dot"),
                    Check = new StudioIcon(StudioIconKind.Check, 16),
                    Name = Text(i < SceneEngine.StageNames.Length ? SceneEngine.StageNames[i] : "", "create-layer-name"),
                    Time = Text("", "create-layer-time"),
                    Track = Box("create-layer-track"),
                    Fill = Box("create-layer-fill")
                };
                row.Check.AddToClassList("create-layer-check");
                var left = Box("create-layer-left"); row.Root.Add(left);
                var slot = Box("create-layer-slot"); left.Add(slot);
                slot.Add(row.Check); slot.Add(row.Dot);
                left.Add(row.Name);
                row.Root.Add(row.Time);
                row.Track.Add(row.Fill); row.Root.Add(row.Track);
                layerList.Add(row.Root);
                layerRows[i] = row;
            }
            quickRow = Box("create-layer-row"); quickRow.AddToClassList("create-layer-row--current");
            var qLeft = Box("create-layer-left"); quickRow.Add(qLeft);
            var qSlot = Box("create-layer-slot"); qSlot.Add(Box("create-layer-dot")); qLeft.Add(qSlot);
            qLeft.Add(Text("Building", "create-layer-name"));
            var qTrack = Box("create-layer-track");
            quickFill = Box("create-layer-fill");
            qTrack.Add(quickFill); quickRow.Add(qTrack);
            layerList.Add(quickRow);

            voiceRow = Box("create-voice"); voiceRow.pickingMode = PickingMode.Ignore;
            voiceDot = Box("create-voice-dot"); voiceDot.pickingMode = PickingMode.Ignore;
            voiceDot.style.display = DisplayStyle.None;
            voiceRow.Add(voiceDot);
            voiceLabel = new FadingLabel(voiceRow, "create-voice-text");
            building.Add(voiceRow);

            building.Add(Text("You can close this window. Dryrun keeps building and tells you when the room is ready.", "create-build-note"));
            var actions = Box("create-build-actions"); building.Add(actions);
            actions.Add(StudioButtons.Make("Hide", "secondary", Close));
            actions.Add(StudioButtons.Make("Stop building", "tertiary", () =>
                host.Confirm("Stop and lose this build?", "The engine is stopped and this scene is not saved.", host.StopPhotoJob)));
        }

        protected override void OnOpened()
        {
            host.Shell.SetCurrent("topbar-create");
            host.CheckEngine();
            RefreshJob();
            if (!buildingShown) UpdatePicture();
            LayoutFooter();
            poll.Resume();
        }

        protected override void OnClosed()
        {
            host.Shell.SetCurrent(null);
            poll.Pause();
            Footer.style.display = DisplayStyle.None;
            DisposeBuildingTexture();
            ResetVoice();
        }

        void ShowBuilding(bool show)
        {
            if (buildingShown == show) return;
            buildingShown = show;
            form.style.display = show ? DisplayStyle.None : DisplayStyle.Flex;
            building.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (!show)
            {
                SetTitle("Create a scene");
                DisposeBuildingTexture();
                ResetVoice();
                UpdatePicture();
            }
            LayoutFooter();
        }

        void UpdateBuilding(SceneJob job)
        {
            SetTitle(BuildingTitle(job));
            bool quick = job.Mode == "fast";
            bool videoJob = job.Mode == "video";
            int totalMinutes = quick ? 1 : videoJob ? VideoMinutes + (job.Finish ? FinishMinutes : 0) : 15;
            int elapsedMinutes = Math.Max(0, (int)Math.Floor((DateTime.Now - job.Started).TotalMinutes));
            string remaining = elapsedMinutes >= totalMinutes ? "taking longer than usual" : $"about {Math.Max(1, totalMinutes - elapsedMinutes)} min left";
            string modeLabel = quick ? "Quick mode" : videoJob ? "Video" : "Detailed mode";
            string started = job.Started.ToString("HH:mm", CultureInfo.InvariantCulture);
            buildSub.text = job.Finished
                ? $"{modeLabel} · started {started}"
                : $"{modeLabel} · started {started} · {remaining}";

            quickRow.style.display = quick ? DisplayStyle.Flex : DisplayStyle.None;
            if (quick) quickFill.style.width = Length.Percent(Mathf.Clamp01((float)job.Progress) * 100f);

            var names = videoJob ? SceneEngine.VideoNames(job.Finish) : SceneEngine.StageNames;
            var ends = videoJob ? SceneEngine.VideoEnds(job.Finish) : null;
            int stageCount = names.Length;
            int current = videoJob ? Math.Min(stageCount, job.LatestStage + 1) : (job.Finished ? stageCount + 1 : job.LatestStage + 1);
            for (int i = 0; i < layerRows.Length; i++)
            {
                int stageNumber = i + 1;
                var row = layerRows[i];
                bool showRow = !quick && i < stageCount;
                row.Root.style.display = showRow ? DisplayStyle.Flex : DisplayStyle.None;
                if (!showRow) continue;
                row.Name.text = names[i];
                bool hasStage = job.Stages.TryGetValue(stageNumber, out var stage);
                bool skipped = hasStage && stage.Skipped;
                bool done = hasStage && !skipped && (stageNumber < current || (videoJob && stageNumber == stageCount));
                bool isCurrent = !job.Finished && stageNumber == current && !hasStage;
                row.Root.EnableInClassList("create-layer-row--done", done);
                row.Root.EnableInClassList("create-layer-row--current", isCurrent);
                row.Check.style.display = done ? DisplayStyle.Flex : DisplayStyle.None;
                row.Dot.style.display = isCurrent ? DisplayStyle.Flex : DisplayStyle.None;
                row.Time.style.display = done || skipped ? DisplayStyle.Flex : DisplayStyle.None;
                if (done)
                {
                    int sec = Math.Max(0, Mathf.RoundToInt((float)stage.Seconds));
                    row.Time.text = $"{sec / 60}:{sec % 60:00}";
                }
                else if (skipped) row.Time.text = "Skipped";
                row.Track.style.display = isCurrent ? DisplayStyle.Flex : DisplayStyle.None;
                if (isCurrent)
                {
                    float frac;
                    if (videoJob)
                    {
                        double startAt = current > 1 ? ends[current - 2] : 0;
                        double endAt = ends[current - 1];
                        frac = endAt > startAt ? Mathf.Clamp01((float)((job.Progress - startAt) / (endAt - startAt))) : 1f;
                    }
                    else
                    {
                        frac = Mathf.Clamp01((float)(job.Progress * 7.0 - (current - 1)));
                    }
                    row.Fill.style.width = Length.Percent(frac * 100f);
                }
            }
            if (voiceRow != null) voiceRow.style.display = quick ? DisplayStyle.None : DisplayStyle.Flex;
            if (quick) ResetVoice();
            else ShowVoice(job.Voice);
            UpdateBuildingPicture(job);
        }

        void ShowVoice(string text)
        {
            if (voiceLabel == null) return;
            text = (text ?? "").Trim();
            if (text == voiceText) return;
            voiceSwap?.Pause();
            voiceSwap = null;
            if (text.Length == 0)
            {
                voiceText = "";
                voiceDot.style.display = DisplayStyle.None;
                voiceLabel.SetText("");
                voiceLabel.Hide();
                return;
            }
            bool first = voiceText.Length == 0;
            voiceText = text;
            voiceDot.style.display = DisplayStyle.Flex;
            if (first || host.Settings?.reduceMotion == true)
            {
                voiceLabel.Show(text, 3600f);
                return;
            }
            voiceLabel.Hide();
            string wanted = text;
            voiceSwap = schedule.Execute(() =>
            {
                voiceSwap = null;
                if (voiceText == wanted && buildingShown) voiceLabel.Show(wanted, 3600f);
            });
            voiceSwap.ExecuteLater(800);
        }

        void ResetVoice()
        {
            voiceSwap?.Pause();
            voiceSwap = null;
            voiceText = "";
            if (voiceDot != null) voiceDot.style.display = DisplayStyle.None;
            if (voiceLabel != null)
            {
                voiceLabel.SetText("");
                voiceLabel.Hide();
            }
        }

        string BuildingTitle(SceneJob job)
        {
            if (!string.IsNullOrWhiteSpace(job.Title)) return "Building " + job.Title;
            if (!string.IsNullOrWhiteSpace(host.JobHeading)) return host.JobHeading;
            return "Building a scene";
        }

        static string StageCaption(SceneJob job, int number, string fact = null)
        {
            bool video = job.Mode == "video";
            var names = video ? SceneEngine.VideoNames(job.Finish) : SceneEngine.StageNames;
            if (number < 1 || number > names.Length) return video ? "Reading the video" : "Reading the photo";
            return video ? $"Step {number} of {names.Length} · {(string.IsNullOrEmpty(fact) ? names[number - 1] : fact)}" : $"Layer {number} of {names.Length} · {names[number - 1]}";
        }

        void UpdateBuildingPicture(SceneJob job)
        {
            bool videoJob = job.Mode == "video";
            SceneStage latest = videoJob && job.Picture != null ? job.Picture
                : job.LatestStage > 0 && job.Stages.TryGetValue(job.LatestStage, out var s) ? s : null;
            if (latest?.ImagePath != null && File.Exists(latest.ImagePath))
            {
                string key = latest.ImagePath + "|" + latest.Redone + "|" + latest.Seconds;
                if (key != buildingImageKey)
                {
                    var loaded = ThumbnailCapture.Load(latest.ImagePath, PreviewWidth, PreviewHeight);
                    if (loaded != null)
                    {
                        DisposeBuildingTexture();
                        buildingTexture = loaded;
                        buildingImageKey = key;
                    }
                }
                ShowPicture(buildingTexture ?? preview, StageCaption(job, latest.Number, latest.Caption), "");
                return;
            }
            if (videoJob)
            {
                ShowPicture(latest != null ? buildingTexture : null, latest != null ? StageCaption(job, latest.Number) : "Reading the video", "");
                return;
            }
            Texture source = preview;
            if (source == null && !string.IsNullOrEmpty(host.JobPhoto) && File.Exists(host.JobPhoto))
            {
                if (buildingImageKey != host.JobPhoto)
                {
                    var loaded = ThumbnailCapture.Load(host.JobPhoto, PreviewWidth, PreviewHeight);
                    if (loaded != null)
                    {
                        DisposeBuildingTexture();
                        buildingTexture = loaded;
                        buildingImageKey = host.JobPhoto;
                    }
                }
                source = buildingTexture;
            }
            ShowPicture(source, job.Mode == "fast" ? "Building" : "Reading the photo", "");
        }

        void DisposeBuildingTexture()
        {
            if (buildingTexture != null) Object.Destroy(buildingTexture);
            buildingTexture = null;
            buildingImageKey = null;
        }

        void SetVideoMode(bool value)
        {
            videoMode = value;
            Select(kindTabs, value ? 1 : 0);
            dropIcon.Kind = value ? StudioIconKind.Video : StudioIconKind.Photos;
            dropTitle.text = value ? "Drop a video that walks around one room" : "Drop a photo of one room";
            dropButton.text = value ? "Choose video…" : "Choose photo…";
            removeButton.tooltip = value ? "Remove video" : "Remove photo";
            photoFieldBlock.style.display = value ? DisplayStyle.None : DisplayStyle.Flex;
            videoFieldBlock.style.display = value ? DisplayStyle.Flex : DisplayStyle.None;
            photoModeBlock.style.display = value ? DisplayStyle.None : DisplayStyle.Flex;
            videoModeBlock.style.display = value ? DisplayStyle.Flex : DisplayStyle.None;
            ShowMedia();
        }

        void SetMode(bool value)
        {
            atelier = value;
            Select(modes, value ? 0 : 1);
            modeHint.text = value
                ? "Detailed builds the room layer by layer on this computer, with your Claude subscription."
                : "Quick gives a rough room in a minute, made on this computer.";
            UpdateStart();
        }

        void UpdatePicture()
        {
            if (buildingShown) return;
            if (!videoMode && preview != null) ShowPicture(preview, "Your photo", "It becomes one walkable scene");
            else ShowPicture(null, "", "", "Your room will appear here");
        }

        void RemoveMedia()
        {
            if (videoMode) { video = null; ShowMedia(); return; }
            photo = null;
            if (preview != null) Object.Destroy(preview);
            preview = null;
            ShowMedia();
        }

        void ClearInvalid()
        {
            if (videoMode) invalidVideo = null; else invalidFile = null;
            ShowMedia();
        }

        void ShowMedia()
        {
            UpdatePicture();
            if (form == null) return;
            bool hasValid = videoMode ? video != null : (preview != null && photo != null);
            string badFile = videoMode ? invalidVideo : invalidFile;
            bool hasInvalid = !string.IsNullOrEmpty(badFile);
            bool showTray = hasValid || hasInvalid;

            dropArea.style.display = showTray ? DisplayStyle.None : DisplayStyle.Flex;
            tray.style.display = showTray ? DisplayStyle.Flex : DisplayStyle.None;
            validWrap.style.display = hasValid ? DisplayStyle.Flex : DisplayStyle.None;
            validThumb.EnableInClassList("media-thumb--video", videoMode);
            previewImage.style.display = !videoMode && hasValid ? DisplayStyle.Flex : DisplayStyle.None;
            previewImage.image = !videoMode ? preview : null;
            videoTileIcon.style.display = videoMode && hasValid ? DisplayStyle.Flex : DisplayStyle.None;
            validCaption.style.display = videoMode && hasValid ? DisplayStyle.Flex : DisplayStyle.None;
            validCaption.text = videoMode && video != null ? Path.GetFileName(video) : "";

            errorRow.style.display = hasInvalid ? DisplayStyle.Flex : DisplayStyle.None;
            invalidThumb.style.display = hasInvalid ? DisplayStyle.Flex : DisplayStyle.None;
            if (hasInvalid)
            {
                var ext = Path.GetExtension(badFile);
                var extLabel = string.IsNullOrEmpty(ext) ? "This file" : ext.TrimStart('.').ToUpperInvariant();
                errorText.text = $"1 file can't be used: {extLabel} isn't supported. Use {(videoMode ? "MP4 or MOV" : "JPG or PNG")}.";
                invalidCaption.text = Path.GetFileName(badFile) + " · Not supported";
            }

            if (showTray)
            {
                trayHint.text = videoMode
                    ? "MP4 or MOV, 30 to 120 seconds, one slow walk around the room with the floor in view."
                    : "JPG or PNG photo. Drop it anywhere on this window.";
                countLabel.style.display = DisplayStyle.Flex;
                countLabel.text = hasInvalid ? (hasValid ? "1 of 1 usable" : "0 of 1 usable") : "1 of 1";
            }
            else
            {
                trayHint.text = videoMode
                    ? "MP4 or MOV, 30 to 120 seconds, one slow walk around the room with the floor in view."
                    : "JPG or PNG photo. A clear, well-lit view of one room works best.";
                countLabel.style.display = DisplayStyle.None;
            }
            UpdateStart();
        }

        void ToggleFinish()
        {
            finishWithClaude = !finishWithClaude;
            finishToggle.EnableInClassList("settings-toggle--on", finishWithClaude);
            UpdateStart();
        }

        void UpdateVideoHint(EngineState engine)
        {
            if (videoHint == null) return;
            if (!finishWithClaude)
                videoHint.text = "Your graphics card builds the room from the video. Claude is not used, and the video stays here.";
            else if (engine.Checked && !engine.ClaudeReady)
                videoHint.text = "Claude Code is not signed in on this computer (run claude, then /login), so the room stays as built. Your graphics card builds it, and the video stays here.";
            else
                videoHint.text = "Your graphics card builds the room from the video. Then Claude looks at a few pictures of the finished room, never the video, and sets its colour and light, adds training points and plans a start view and a short camera tour. The video stays here.";
        }

        void UpdateStart()
        {
            if (start == null) return;
            var engine = host.Engine ?? new EngineState();
            EngineBanner.Show(engineMissing, engine, videoMode);
            UpdateVideoHint(engine);
            string why = null;
            if (!engine.Found) why = SceneActions.NeedsEngine + ".";
            else if (engine.JobRunning) why = SceneActions.JobRunning;
            else if (videoMode)
            {
                if (!engine.Checked) why = SceneActions.CheckingEngine;
                else if (!engine.VideoTools) why = NoVideoTools;
                else if (video == null) why = NoVideo;
            }
            else
            {
                if (photo == null) why = NoPhoto;
                else if (atelier && !engine.Checked) why = SceneActions.CheckingEngine;
                else if (atelier && !engine.AtelierReady) why = AtelierNotReady;
            }
            StudioButtons.Lock(start, why != null);
            bool finish = finishWithClaude && engine.ClaudeReady;
            reason.text = why ?? (videoMode
                ? (finish ? "About 25 minutes, then a few more with Claude. You can leave this screen meanwhile." : "About 25 minutes. You can leave this screen meanwhile.")
                : atelier ? "About 15 minutes. You can leave this screen meanwhile." : "About a minute.");
        }

        void Start()
        {
            if (start == null || !start.enabledSelf) return;
            if (videoMode)
            {
                if (video != null) host.StartVideoJob(video, videoName?.value ?? "", finishWithClaude && (host.Engine?.ClaudeReady ?? false));
                return;
            }
            if (photo != null) host.StartPhotoJob(photo, request?.value ?? "", atelier);
        }

        void OnKeyDown(KeyDownEvent evt)
        {
            if (!IsOpen || buildingShown) return;
            if (evt.keyCode != KeyCode.Return && evt.keyCode != KeyCode.KeypadEnter) return;
            bool ctrl = evt.ctrlKey || evt.commandKey;
            var focused = panel?.focusController?.focusedElement as VisualElement;
            if (!ctrl && focused != null && (focused == request || request.Contains(focused))) return;
            if (!ctrl && focused is Button button && button != start) return;
            if (start == null || !start.enabledSelf) return;
            evt.StopPropagation();
            Start();
        }

        void LayoutFooter()
        {
            if (foot == null || form == null) return;
            float height = resolvedStyle.height;
            if (float.IsNaN(height) || height <= 0) height = host.Root?.layout.height ?? 0;
            bool pin = IsOpen && !buildingShown && height > 0 && height < NarrowHeight;
            if (pin)
            {
                if (foot.parent != Footer) Footer.Add(foot);
                Footer.style.display = DisplayStyle.Flex;
                UpdateScrollPadding();
                return;
            }
            Footer.style.display = DisplayStyle.None;
            Scroll.style.paddingBottom = StyleKeyword.Null;
            if (foot.parent != form)
            {
                int index = form.IndexOf(otherSources);
                form.Insert(index >= 0 ? index : form.childCount, foot);
            }
        }

        void UpdateScrollPadding()
        {
            if (Footer.style.display != DisplayStyle.Flex) return;
            float height = Footer.layout.height;
            if (!float.IsNaN(height) && height > 0) Scroll.style.paddingBottom = height;
        }
    }
}
