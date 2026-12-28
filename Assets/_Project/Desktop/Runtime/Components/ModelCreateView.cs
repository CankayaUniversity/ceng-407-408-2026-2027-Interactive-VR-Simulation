using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;
using Object = UnityEngine.Object;

namespace WorkplaceStudio.Desktop
{
    // The Create tab inside the Library side panel: asks Claude to model one thing from text and/or up to three
    // pictures, and lists the background jobs with their newest renders and controls.
    public sealed class ModelCreateView : IDisposable
    {
        public const int MaxRequestLength = 1000;
        const int ThumbWidth = 160, ThumbHeight = 120;
        static readonly string[] PhotoExtensions = { ".png", ".jpg", ".jpeg" };

        // Kept on ItemPicker across panel closes/reopens while the same scene stays open.
        public sealed class Draft
        {
            public string Request = "";
            public readonly List<string> Photos = new List<string>();
        }

        readonly Draft draft;
        readonly Func<ModelJobs> jobsSource;
        readonly Func<EngineState> engineState;
        readonly Func<string> pickPhoto;
        readonly Func<string, IReadOnlyList<string>, ModelJob> startJob;
        readonly Func<SceneContext> contextSource;
        readonly Func<PikoLanguage> language;
        readonly Func<string> libraryFolder;
        readonly IStudioHost studioHost;
        readonly Action<string> message;

        readonly Dictionary<string, Texture2D> photoTextures = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<(string Path, int Rounds, ModelJobState State), Texture2D> jobTextures =
            new Dictionary<(string, int, ModelJobState), Texture2D>();

        VisualElement root, engineBanner, formBlock, previewsRow, jobsList;
        TextField requestField;
        Button addPhotoButton, makeButton;
        Label checkingNote;
        ModelJobs subscribedJobs;
        IVisualElementScheduledItem enginePoll;

        public ModelCreateView(Draft draft, Func<ModelJobs> jobsSource, Func<EngineState> engineState, Func<string> pickPhoto,
            Func<string, IReadOnlyList<string>, ModelJob> startJob, Func<SceneContext> contextSource, Func<PikoLanguage> language,
            Func<string> libraryFolder, IStudioHost studioHost = null, Action<string> message = null)
        {
            this.draft = draft ?? new Draft();
            this.jobsSource = jobsSource;
            this.engineState = engineState ?? (() => new EngineState());
            this.pickPhoto = pickPhoto;
            this.startJob = startJob;
            this.contextSource = contextSource;
            this.language = language ?? (() => PikoLanguage.English);
            this.libraryFolder = libraryFolder ?? (() => StudioPaths.Library);
            this.studioHost = studioHost;
            this.message = message;
        }

        public VisualElement Build()
        {
            root = new VisualElement { name = "model-create-view" };
            root.AddToClassList("model-create");

            Button openSettings = null;
            engineBanner = EngineBanner.Build(studioHost, studioHost == null ? null : () => studioHost.ShowSettings(openSettings));
            openSettings = engineBanner.Query<Button>().ToList().FirstOrDefault(b => b.text == "Open Settings");
            engineBanner.style.display = DisplayStyle.None;
            root.Add(engineBanner);

            formBlock = new VisualElement { name = "model-create-form" };
            formBlock.AddToClassList("model-create-form");
            root.Add(formBlock);

            var fieldLabel = new Label("What should Claude make?") { pickingMode = PickingMode.Ignore };
            fieldLabel.AddToClassList("create-label");
            formBlock.Add(fieldLabel);

            requestField = new TextField { name = "model-create-request", multiline = true, maxLength = MaxRequestLength, value = draft.Request ?? "" };
            requestField.AddToClassList("create-request");
            requestField.AddToClassList("model-create-request");
            requestField.textEdition.placeholder = "A white pedal waste bin, 60 cm tall";
            requestField.RegisterValueChangedCallback(evt =>
            {
                draft.Request = evt.newValue ?? "";
                UpdateButtons();
            });
            formBlock.Add(requestField);

            previewsRow = new VisualElement { name = "model-create-previews" };
            previewsRow.AddToClassList("model-create-previews");
            formBlock.Add(previewsRow);

            var actions = new VisualElement();
            actions.AddToClassList("model-create-actions");
            addPhotoButton = StudioButtons.Make("Add a picture…", "secondary", PickAndAddPhoto, StudioIconKind.Photos, "model-create-add-photo");
            addPhotoButton.AddToClassList("model-create-add-photo");
            makeButton = StudioButtons.Make("Make it", "primary", Submit, StudioIconKind.Create, "model-create-submit");
            makeButton.AddToClassList("model-create-submit");
            actions.Add(addPhotoButton);
            actions.Add(makeButton);
            formBlock.Add(actions);

            checkingNote = new Label("Checking the scene engine…") { pickingMode = PickingMode.Ignore };
            checkingNote.AddToClassList("model-create-note");
            checkingNote.style.display = DisplayStyle.None;
            formBlock.Add(checkingNote);

            var note = new Label("Claude models it in the background with your Claude plan. This takes some minutes; you can go on working.")
            {
                pickingMode = PickingMode.Ignore
            };
            note.AddToClassList("model-create-note");
            formBlock.Add(note);

            jobsList = new VisualElement { name = "model-create-jobs" };
            jobsList.AddToClassList("model-create-jobs");
            root.Add(jobsList);

            BindJobs();
            RefreshPreviews();
            RefreshEngine();
            RefreshJobs();

            var state = engineState();
            if (studioHost != null && state != null && state.Found && !state.Checked)
            {
                studioHost.CheckEngine();
                enginePoll = root.schedule.Execute(() =>
                {
                    RefreshEngine();
                    if (engineState()?.Checked != false) enginePoll?.Pause();
                }).Every(500);
            }
            return root;
        }

        public bool AddPhotos(IEnumerable<string> paths)
        {
            if (paths == null) return false;
            bool addedAny = false;
            foreach (var path in paths)
            {
                if (draft.Photos.Count >= SceneEngine.MaxRevisePhotos) break;
                if (AddPhoto(path, quiet: true)) addedAny = true;
            }
            if (addedAny) { RefreshPreviews(); UpdateButtons(); }
            return addedAny;
        }

        public void Refresh()
        {
            RefreshEngine();
            RefreshJobs();
        }

        public void Dispose()
        {
            enginePoll?.Pause();
            enginePoll = null;
            if (subscribedJobs != null) subscribedJobs.Changed -= RefreshJobs;
            subscribedJobs = null;
            foreach (var tex in photoTextures.Values) DestroyTexture(tex);
            photoTextures.Clear();
            foreach (var tex in jobTextures.Values) DestroyTexture(tex);
            jobTextures.Clear();
        }

        void BindJobs()
        {
            var jobs = jobsSource?.Invoke();
            if (subscribedJobs == jobs) return;
            if (subscribedJobs != null) subscribedJobs.Changed -= RefreshJobs;
            subscribedJobs = jobs;
            if (subscribedJobs != null) subscribedJobs.Changed += RefreshJobs;
        }

        void PickAndAddPhoto()
        {
            var picked = pickPhoto?.Invoke();
            if (string.IsNullOrEmpty(picked)) return;
            if (AddPhoto(picked, quiet: false)) { RefreshPreviews(); UpdateButtons(); }
        }

        bool AddPhoto(string path, bool quiet)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            if (draft.Photos.Count >= SceneEngine.MaxRevisePhotos)
            {
                if (!quiet) message?.Invoke("Up to " + SceneEngine.MaxRevisePhotos + " pictures can be added.");
                return false;
            }
            if (draft.Photos.Any(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase))) return false;
            var ext = Path.GetExtension(path).ToLowerInvariant();
            var tex = PhotoExtensions.Contains(ext) ? ThumbnailCapture.Load(path, ThumbWidth * 2, ThumbHeight * 2) : null;
            if (tex == null)
            {
                if (!quiet) message?.Invoke("Choose a PNG or JPG picture.");
                return false;
            }
            photoTextures[path] = tex;
            draft.Photos.Add(path);
            return true;
        }

        void RemovePhoto(int index)
        {
            if (index < 0 || index >= draft.Photos.Count) return;
            var path = draft.Photos[index];
            draft.Photos.RemoveAt(index);
            if (photoTextures.TryGetValue(path, out var tex))
            {
                DestroyTexture(tex);
                photoTextures.Remove(path);
            }
            RefreshPreviews();
            UpdateButtons();
        }

        void RefreshPreviews()
        {
            if (previewsRow == null) return;
            previewsRow.Clear();
            previewsRow.style.display = draft.Photos.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            for (int i = 0; i < draft.Photos.Count; i++)
            {
                int index = i;
                var path = draft.Photos[i];
                if (!photoTextures.TryGetValue(path, out var tex) || tex == null)
                {
                    tex = ThumbnailCapture.Load(path, ThumbWidth * 2, ThumbHeight * 2);
                    if (tex != null) photoTextures[path] = tex;
                }
                var thumb = new VisualElement { name = "model-create-photo-" + i, tooltip = Path.GetFileName(path) };
                thumb.AddToClassList("model-create-thumb");
                if (tex != null)
                {
                    var img = new Image { image = tex, scaleMode = ScaleMode.ScaleAndCrop, pickingMode = PickingMode.Ignore };
                    img.AddToClassList("model-create-thumb-image");
                    thumb.Add(img);
                }
                var remove = new Button(() => RemovePhoto(index))
                {
                    name = "model-create-photo-remove-" + i,
                    text = "×",
                    tooltip = "Remove picture",
                };
                remove.AddToClassList("thumb-remove");
                thumb.Add(remove);
                previewsRow.Add(thumb);
            }
        }

        void RefreshEngine()
        {
            if (engineBanner == null || formBlock == null) return;
            var state = engineState() ?? new EngineState();
            bool missing = !state.Found || (state.Checked && !state.AtelierReady);
            EngineBanner.Show(engineBanner, state, videoMode: false, requireAtelier: true);
            formBlock.style.display = missing ? DisplayStyle.None : DisplayStyle.Flex;
            if (checkingNote != null)
                checkingNote.style.display = state.Found && !state.Checked ? DisplayStyle.Flex : DisplayStyle.None;
            UpdateButtons();
        }

        void UpdateButtons()
        {
            if (makeButton == null) return;
            var state = engineState() ?? new EngineState();
            bool ready = state.Found && (!state.Checked || state.AtelierReady);
            bool hasInput = SceneEngine.CanRevise(draft.Request, draft.Photos.Count);
            var jobs = jobsSource?.Invoke();
            bool queueFull = jobs != null && jobs.Jobs.Count(j => j.Open) >= ModelJobs.MaximumOpen;
            StudioButtons.Lock(makeButton, !ready || !hasInput || queueFull || !state.Checked);
            addPhotoButton?.SetEnabled(draft.Photos.Count < SceneEngine.MaxRevisePhotos);
        }

        void Submit()
        {
            if (makeButton == null || !makeButton.enabledSelf) return;
            var photos = draft.Photos.ToArray();
            var request = draft.Request ?? "";
            if (!SceneEngine.CanRevise(request, photos.Length)) return;
            ModelJob started;
            try { started = startJob != null ? startJob(request, photos) : jobsSource?.Invoke()?.Add(request, photos); }
            catch (Exception error) { message?.Invoke(error.Message); return; }
            if (started == null)
            {
                message?.Invoke("Up to " + ModelJobs.MaximumOpen + " models can be queued at once.");
                return;
            }
            draft.Request = "";
            draft.Photos.Clear();
            foreach (var tex in photoTextures.Values) DestroyTexture(tex);
            photoTextures.Clear();
            if (requestField != null) requestField.SetValueWithoutNotify("");
            RefreshPreviews();
            UpdateButtons();
            RefreshJobs();
        }

        void RefreshJobs()
        {
            if (jobsList == null) return;
            BindJobs();
            jobsList.Clear();
            var jobs = subscribedJobs?.Jobs;
            if (jobs == null || jobs.Count == 0)
            {
                jobsList.style.display = DisplayStyle.None;
                UpdateButtons();
                return;
            }
            jobsList.style.display = DisplayStyle.Flex;
            var lang = language();
            var equipment = contextSource?.Invoke()?.Project?.equipment;
            var folder = libraryFolder();

            for (int i = 0; i < jobs.Count; i++)
            {
                var job = jobs[i];
                var card = new VisualElement { name = "model-job-" + i };
                card.AddToClassList("model-job-card");

                var top = new VisualElement();
                top.AddToClassList("model-job-top");

                var thumbWrap = new VisualElement { pickingMode = PickingMode.Ignore };
                thumbWrap.AddToClassList("model-job-thumb");
                var tex = LoadJobPicture(job, folder);
                if (tex != null)
                {
                    var img = new Image { image = tex, scaleMode = ScaleMode.ScaleAndCrop, pickingMode = PickingMode.Ignore };
                    img.AddToClassList("model-job-thumb-image");
                    thumbWrap.Add(img);
                }
                else
                {
                    var badge = new Label("3D") { pickingMode = PickingMode.Ignore };
                    badge.AddToClassList("picker-badge");
                    thumbWrap.Add(badge);
                }
                top.Add(thumbWrap);

                var info = new VisualElement { pickingMode = PickingMode.Ignore };
                info.AddToClassList("model-job-info");
                var reqText = !string.IsNullOrWhiteSpace(job.Request) ? job.Request
                    : !string.IsNullOrWhiteSpace(job.Item?.title?.In(lang)) ? job.Item.title.In(lang)
                    : "From picture";
                var req = new Label(reqText) { pickingMode = PickingMode.Ignore };
                req.AddToClassList("model-job-request");
                info.Add(req);

                var stateLabel = new Label(StateText(job, equipment)) { pickingMode = PickingMode.Ignore };
                stateLabel.AddToClassList("model-job-state");
                if (job.State == ModelJobState.Failed) stateLabel.AddToClassList("model-job-state--error");
                else if (job.State == ModelJobState.Done) stateLabel.AddToClassList("model-job-state--done");
                info.Add(stateLabel);
                top.Add(info);
                card.Add(top);

                if (job.State == ModelJobState.Working)
                {
                    var track = new VisualElement { pickingMode = PickingMode.Ignore };
                    track.AddToClassList("model-job-progress");
                    var fill = new VisualElement { pickingMode = PickingMode.Ignore };
                    fill.AddToClassList("model-job-progress-fill");
                    float pct = Mathf.Clamp((float)job.Progress * 100f, 3f, 100f);
                    fill.style.width = Length.Percent(pct);
                    track.Add(fill);
                    card.Add(track);
                }

                var rowActions = new VisualElement();
                rowActions.AddToClassList("model-job-actions");
                if (job.Open)
                {
                    var stop = new Button(() => subscribedJobs?.Cancel(job)) { name = "model-job-stop-" + i, text = "Stop" };
                    stop.AddToClassList("model-job-btn");
                    rowActions.Add(stop);
                }
                else
                {
                    if (job.State == ModelJobState.Failed)
                    {
                        var retry = new Button(() => Retry(job)) { name = "model-job-retry-" + i, text = "Try again" };
                        retry.AddToClassList("model-job-btn");
                        rowActions.Add(retry);
                    }
                    var dismiss = new Button(() => subscribedJobs?.Dismiss(job)) { name = "model-job-dismiss-" + i, text = "Dismiss" };
                    dismiss.AddToClassList("model-job-btn");
                    rowActions.Add(dismiss);
                }
                card.Add(rowActions);
                jobsList.Add(card);
            }
            UpdateButtons();
        }

        void Retry(ModelJob job)
        {
            if (job == null) return;
            draft.Request = job.Request ?? "";
            if (requestField != null) requestField.SetValueWithoutNotify(draft.Request);
            draft.Photos.Clear();
            foreach (var tex in photoTextures.Values) DestroyTexture(tex);
            photoTextures.Clear();
            if (job.Photos != null)
            {
                foreach (var p in job.Photos)
                {
                    if (draft.Photos.Count >= SceneEngine.MaxRevisePhotos) break;
                    AddPhoto(p, quiet: true);
                }
            }
            RefreshPreviews();
            UpdateButtons();
        }

        static string StateText(ModelJob job, List<EquipmentDefinition> equipment)
        {
            switch (job.State)
            {
                case ModelJobState.Waiting: return "Waiting";
                case ModelJobState.Working: return !string.IsNullOrWhiteSpace(job.Message) ? job.Message : "Working…";
                case ModelJobState.Done:
                    bool inScene = job.Item?.sha256 != null && equipment != null &&
                        equipment.Any(d => d != null && string.Equals(d.librarySha256, job.Item.sha256, StringComparison.OrdinalIgnoreCase));
                    return inScene ? "In the scene" : "In your library";
                case ModelJobState.Failed: return !string.IsNullOrWhiteSpace(job.Message) ? job.Message : "Could not make the model.";
                case ModelJobState.Cancelled: return "Stopped";
                default: return "";
            }
        }

        Texture2D LoadJobPicture(ModelJob job, string folder)
        {
            string path = job.Picture;
            if (string.IsNullOrEmpty(path) && job.State == ModelJobState.Done && !string.IsNullOrEmpty(job.Item?.sha256))
            {
                try { path = Path.ChangeExtension(LibraryIndex.FileOf(folder, job.Item.sha256), ".png"); }
                catch (Exception) { path = null; }
            }
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            var key = (path, job.Rounds, job.State);
            if (jobTextures.TryGetValue(key, out var cached) && cached != null) return cached;
            var loaded = ThumbnailCapture.Load(path, ThumbWidth * 2, ThumbHeight * 2);
            if (loaded != null) jobTextures[key] = loaded;
            return loaded;
        }

        static void DestroyTexture(Texture2D tex)
        {
            if (tex == null) return;
            if (Application.isPlaying) Object.Destroy(tex); else Object.DestroyImmediate(tex);
        }
    }
}
