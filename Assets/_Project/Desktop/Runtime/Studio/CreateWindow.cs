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
    // optional teach prompt and Detailed/Quick mode) or importing a GLB model, plus the live seven-layer building view
    // while a scene job runs.
    public sealed class CreateWindow : IrisWindow
    {
        public const string NoEngine = "The scene engine was not found on this computer.";
        public const string NoPhoto = "Add at least one photo to start.";
        public const string AtelierNotReady = "Detailed needs Claude Code signed in on this computer (run claude, then /login). Quick works without it.";
        const int PreviewWidth = 960, PreviewHeight = 600;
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
        string photo, invalidFile, buildingImageKey, voiceText = "";
        Texture2D preview, buildingTexture;
        bool atelier, buildingShown;
        VisualElement form, building, engineMissing, errorRow, dropArea, tray, validThumb, invalidThumb, foot, otherSources, quickRow, quickFill, voiceRow, voiceDot;
        Image previewImage;
        Label errorText, invalidCaption, trayHint, countLabel, reason, modeHint, buildSub;
        FadingLabel voiceLabel;
        IVisualElementScheduledItem voiceSwap;
        TextField request;
        Button start;
        Button[] modes;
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
                ShowPhoto();
                return false;
            }
            if (preview != null) Object.Destroy(preview);
            preview = loaded; photo = path; invalidFile = null;
            ShowPhoto();
            return true;
        }

        // A scene was made from this photo: the window starts empty next time.
        public void ClearPhoto()
        {
            photo = null; invalidFile = null;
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

            var mediaBlock = Box("create-media-block"); form.Add(mediaBlock);
            errorRow = Box("create-error-row"); errorRow.style.display = DisplayStyle.None; mediaBlock.Add(errorRow);
            var errorMain = Box("create-error-main"); errorRow.Add(errorMain);
            var alertIcon = new StudioIcon(StudioIconKind.Alert, 18); alertIcon.AddToClassList("create-error-icon"); errorMain.Add(alertIcon);
            errorText = Text("", "create-error-text"); errorMain.Add(errorText);
            errorRow.Add(StudioButtons.Make("Remove it", "tertiary", ClearInvalid));

            dropArea = Box("create-drop-area"); mediaBlock.Add(dropArea);
            var dropIcon = new StudioIcon(StudioIconKind.Photos, 24); dropIcon.AddToClassList("create-drop-icon"); dropArea.Add(dropIcon);
            dropArea.Add(Text("Drop a photo of one room", "create-drop-title"));
            dropArea.Add(StudioButtons.Make("Choose photo…", "secondary", () => { var picked = host.PickPhoto(); if (picked != null) UsePhoto(picked); }));

            tray = new ScrollView(ScrollViewMode.Horizontal); tray.AddToClassList("create-media-tray");
            tray.style.display = DisplayStyle.None; mediaBlock.Add(tray);
            validThumb = Box("media-thumb"); validThumb.style.marginRight = 12;
            previewImage = new Image { scaleMode = ScaleMode.ScaleAndCrop, pickingMode = PickingMode.Ignore };
            previewImage.AddToClassList("media-thumb-image"); validThumb.Add(previewImage);
            var remove = new Button(RemovePhoto) { tooltip = "Remove photo" };
            remove.AddToClassList("thumb-remove"); remove.Add(new StudioIcon(StudioIconKind.Close, 12));
            validThumb.Add(remove);
            tray.Add(validThumb);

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

            var fieldBlock = Box("create-field-block"); form.Add(fieldBlock);
            var labelRow = Box("create-field-label-row"); fieldBlock.Add(labelRow);
            labelRow.Add(Text("What should the scene teach?", "create-label"));
            labelRow.Add(Text(" (optional)", "create-label-optional"));
            request = new TextField { multiline = true, maxLength = 2000 };
            request.AddToClassList("create-request");
            request.textEdition.placeholder = "Hand hygiene before touching the patient. Where the fire extinguisher is.";
            fieldBlock.Add(request);

            form.Add(Text("Mode", "create-label"));
            modes = Segments(form, index => SetMode(index == 0), "Detailed · about 15 min", "Quick · about 1 min");
            modeHint = Text("", "create-mode-hint"); form.Add(modeHint);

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
            ShowPhoto();
        }

        void BuildBuilding(VisualElement content)
        {
            building = Box("create-building"); building.style.display = DisplayStyle.None; content.Add(building);
            buildSub = Text("", "create-build-sub"); building.Add(buildSub);
            var layerList = Box("create-layer-list"); building.Add(layerList);
            layerRows = new LayerRow[SceneEngine.StageNames.Length];
            for (int i = 0; i < SceneEngine.StageNames.Length; i++)
            {
                var row = new LayerRow
                {
                    Root = Box("create-layer-row"),
                    Dot = Box("create-layer-dot"),
                    Check = new StudioIcon(StudioIconKind.Check, 16),
                    Name = Text(SceneEngine.StageNames[i], "create-layer-name"),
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
            int totalMinutes = quick ? 1 : 15;
            int elapsedMinutes = Math.Max(0, (int)Math.Floor((DateTime.Now - job.Started).TotalMinutes));
            string remaining = elapsedMinutes >= totalMinutes ? "taking longer than usual" : $"about {Math.Max(1, totalMinutes - elapsedMinutes)} min left";
            string modeLabel = quick ? "Quick" : "Detailed";
            string started = job.Started.ToString("HH:mm", CultureInfo.InvariantCulture);
            buildSub.text = job.Finished
                ? $"{modeLabel} mode · started {started}"
                : $"{modeLabel} mode · started {started} · {remaining}";

            quickRow.style.display = quick ? DisplayStyle.Flex : DisplayStyle.None;
            if (quick) quickFill.style.width = Length.Percent(Mathf.Clamp01((float)job.Progress) * 100f);

            int current = job.Finished ? 8 : job.LatestStage + 1;
            for (int i = 0; i < layerRows.Length; i++)
            {
                int stageNumber = i + 1;
                var row = layerRows[i];
                row.Root.style.display = quick ? DisplayStyle.None : DisplayStyle.Flex;
                if (quick) continue;
                bool hasStage = job.Stages.TryGetValue(stageNumber, out var stage);
                bool done = hasStage && stageNumber < current;
                bool isCurrent = stageNumber == current && !hasStage;
                row.Root.EnableInClassList("create-layer-row--done", done);
                row.Root.EnableInClassList("create-layer-row--current", isCurrent);
                row.Check.style.display = done ? DisplayStyle.Flex : DisplayStyle.None;
                row.Dot.style.display = isCurrent ? DisplayStyle.Flex : DisplayStyle.None;
                row.Time.style.display = done ? DisplayStyle.Flex : DisplayStyle.None;
                if (done)
                {
                    int sec = Math.Max(0, Mathf.RoundToInt((float)stage.Seconds));
                    row.Time.text = $"{sec / 60}:{sec % 60:00}";
                }
                row.Track.style.display = isCurrent ? DisplayStyle.Flex : DisplayStyle.None;
                if (isCurrent)
                {
                    float frac = Mathf.Clamp01((float)(job.Progress * 7.0 - (current - 1)));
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

        void UpdateBuildingPicture(SceneJob job)
        {
            SceneStage latest = job.LatestStage > 0 && job.Stages.TryGetValue(job.LatestStage, out var s) ? s : null;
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
                string caption = $"Layer {latest.Number} of 7 · {SceneEngine.StageNames[latest.Number - 1]}";
                ShowPicture(buildingTexture ?? preview, caption, "");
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
            if (preview != null) ShowPicture(preview, "Your photo", "It becomes one walkable scene");
            else ShowPicture(null, "", "", "Your room will appear here");
        }

        void RemovePhoto()
        {
            photo = null;
            if (preview != null) Object.Destroy(preview);
            preview = null;
            ShowPhoto();
        }

        void ClearInvalid()
        {
            invalidFile = null;
            ShowPhoto();
        }

        void ShowPhoto()
        {
            UpdatePicture();
            if (form == null) return;
            bool hasValid = preview != null && photo != null;
            bool hasInvalid = !string.IsNullOrEmpty(invalidFile);
            bool showTray = hasValid || hasInvalid;

            dropArea.style.display = showTray ? DisplayStyle.None : DisplayStyle.Flex;
            tray.style.display = showTray ? DisplayStyle.Flex : DisplayStyle.None;
            validThumb.style.display = hasValid ? DisplayStyle.Flex : DisplayStyle.None;
            previewImage.image = preview;

            errorRow.style.display = hasInvalid ? DisplayStyle.Flex : DisplayStyle.None;
            invalidThumb.style.display = hasInvalid ? DisplayStyle.Flex : DisplayStyle.None;
            if (hasInvalid)
            {
                var ext = Path.GetExtension(invalidFile);
                var extLabel = string.IsNullOrEmpty(ext) ? "This file" : ext.TrimStart('.').ToUpperInvariant();
                errorText.text = $"1 file can't be used: {extLabel} isn't supported. Use JPG or PNG.";
                invalidCaption.text = Path.GetFileName(invalidFile) + " · Not supported";
            }

            if (showTray)
            {
                trayHint.text = "JPG or PNG photo. Drop it anywhere on this window.";
                countLabel.style.display = DisplayStyle.Flex;
                countLabel.text = hasInvalid ? (hasValid ? "1 of 1 usable" : "0 of 1 usable") : "1 of 1";
            }
            else
            {
                trayHint.text = "JPG or PNG photo. A clear, well-lit view of one room works best.";
                countLabel.style.display = DisplayStyle.None;
            }
            UpdateStart();
        }

        void UpdateStart()
        {
            if (start == null) return;
            var engine = host.Engine ?? new EngineState();
            EngineBanner.Show(engineMissing, engine);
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
            if (photo == null || start == null || !start.enabledSelf) return;
            host.StartPhotoJob(photo, request.value ?? "", atelier);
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
