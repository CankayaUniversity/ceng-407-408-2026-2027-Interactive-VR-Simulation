using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // Host boundary for TrainingEditor so it edits trainings without depending on DesktopBootstrap.
    internal interface ITrainingEditorHost
    {
        VisualElement Host { get; }
        void Message(string text);
        void Confirm(string title, string text, Action accepted);
        void Changed();
        PikoLanguage Language { get; }
        void DropDown(GenericDropdownMenu menu, VisualElement anchor);
    }

    // Editor-mode side panel for editing the scene's trainings and reviewing AI-drafted steps before accepting.
    public sealed class TrainingEditor : ISceneComponent
    {
        readonly ITrainingEditorHost host;
        readonly ItemPicker picker;
        readonly Func<string, CancellationToken, Task<string>> generate;
        readonly Func<bool> hasKey;

        SceneContext context;
        VisualElement panel, panelHost;
        Training currentTraining;
        TrainingDraft draft;
        int openStepIndex = -1;
        string requestText = "", draftError;
        bool renaming, drafting, waitingForPicker, selfChanging;
        CancellationTokenSource draftCts;

        int dragFromIndex = -1, dragToIndex = -1, dragPointerId = -1;
        readonly List<VisualElement> stepRows = new List<VisualElement>();

        internal TrainingEditor(ITrainingEditorHost host, ItemPicker picker, Func<string, CancellationToken, Task<string>> generate, Func<bool> hasKey)
        {
            this.host = host ?? throw new ArgumentNullException(nameof(host));
            this.picker = picker;
            if (picker != null) picker.Closed += () => { if (waitingForPicker) RestoreFromPicker(); };
            this.generate = generate ?? throw new ArgumentNullException(nameof(generate));
            this.hasKey = hasKey ?? (() => false);
        }

        public bool IsOpen { get; private set; }
        public string TrainingId { get; private set; }
        public event Action Toggled;

        public void Attach(SceneContext context)
        {
            this.context = context;
            if (context != null) context.Changed += OnContextChanged;
        }

        public void Detach()
        {
            Close();
            if (context != null) context.Changed -= OnContextChanged;
            context = null;
            currentTraining = null;
            TrainingId = null;
        }

        public void Open(VisualElement hostElement, string trainingId = null)
        {
            if (context?.Project == null || hostElement == null) return;
            CancelDraftRequest();
            panelHost = hostElement;
            var all = AllTrainings();
            currentTraining = (trainingId != null ? all.FirstOrDefault(t => t.id == trainingId) : null)
                ?? DefaultTraining.Choose(context.Project, PackDefaults);
            TrainingId = currentTraining?.id;
            openStepIndex = -1;
            draft = null;
            draftError = null;
            renaming = false;
            waitingForPicker = false;
            if (panel == null)
            {
                panel = new VisualElement();
                panel.AddToClassList("training-editor");
                panel.AddToClassList("side-panel");
                panel.RegisterCallback<PointerDownEvent>(evt => evt.StopPropagation());
            }
            if (panel.parent != panelHost) panelHost.Add(panel);
            panel.style.display = DisplayStyle.Flex;
            panel.BringToFront();
            bool wasOpen = IsOpen;
            IsOpen = true;
            ItemPicker.SyncSidePanel(panelHost);
            Render();
            if (!wasOpen) Toggled?.Invoke();
        }

        public void Close()
        {
            CancelDraftRequest();
            if (waitingForPicker)
            {
                waitingForPicker = false;
                picker?.Close();
            }
            draft = null;
            draftError = null;
            renaming = false;
            openStepIndex = -1;
            ClearDrag();
            panel?.RemoveFromHierarchy();
            ItemPicker.SyncSidePanel(panelHost);
            bool wasOpen = IsOpen;
            IsOpen = false;
            if (wasOpen) Toggled?.Invoke();
        }

        // Inserts a new step after the open one (or at the end) and opens it.
        internal void AddStep(string stepKind, string targetId, int insertAt = -1)
        {
            if (context?.Project == null || currentTraining == null || string.IsNullOrEmpty(stepKind)) return;
            int at = insertAt >= 0 ? insertAt
                : openStepIndex >= 0 && currentTraining.steps != null && openStepIndex < currentTraining.steps.Count ? openStepIndex + 1 : -1;
            int addedIndex = -1;
            if (!Edit(t =>
            {
                var step = TrainingEditing.NewStep(Vocabulary(), context.Catalogue, stepKind, targetId);
                TrainingEditing.Add(t, step, at);
                addedIndex = t.steps.IndexOf(step);
            })) return;
            openStepIndex = addedIndex;
            Render();
        }

        void OnContextChanged()
        {
            if (selfChanging || !IsOpen || context?.Project == null) return;
            var all = AllTrainings();
            currentTraining = (TrainingId != null ? all.FirstOrDefault(t => t.id == TrainingId) : null)
                ?? DefaultTraining.Choose(context.Project, PackDefaults);
            TrainingId = currentTraining?.id;
            if (currentTraining?.steps == null || openStepIndex >= currentTraining.steps.Count) openStepIndex = -1;
            Render();
        }

        IEnumerable<Training> PackDefaults => (context?.ActivePacks ?? Array.Empty<IContentPack>())
            .Select(pack => pack.DefaultTraining(context.Project)).Where(t => t != null);

        List<Training> AllTrainings()
        {
            var project = context?.Project;
            var all = project?.trainings?.Where(t => t != null).ToList() ?? new List<Training>();
            foreach (var more in PackDefaults.Append(DefaultTraining.Tour(project)))
                if (more != null && all.All(t => t.id != more.id)) all.Add(more);
            return all;
        }

        // A cockpit scene's own cockpit has no equipment entry; add it for prompt, NewStep and validation.
        TrainingProject Vocabulary()
        {
            var project = context?.Project;
            if (project == null) return null;
            if (context.Scene?.Cockpit == null || (project.equipment != null && project.equipment.Any(e => e != null && e.id == CockpitChecklist.EquipmentId)))
                return project;
            var equipment = (project.equipment ?? new List<EquipmentDefinition>()).ToList();
            equipment.Add(CockpitChecklist.Definition());
            return new TrainingProject
            {
                id = project.id, title = project.title, environmentId = project.environmentId,
                editor = project.editor, equipment = equipment,
                trainings = project.trainings, defaultTrainingId = project.defaultTrainingId
            };
        }

        bool Edit(Action<Training> change, Label errorLabel = null)
        {
            var project = context?.Project;
            if (project == null || currentTraining == null) return false;
            var vocabulary = Vocabulary();
            int existingIndex = project.trainings != null ? project.trainings.FindIndex(t => t != null && t.id == currentTraining.id) : -1;
            if (existingIndex < 0 && (project.trainings?.Count ?? 0) >= TrainingLimits.MaximumTrainings)
            {
                ShowError(errorLabel, $"A scene supports up to {TrainingLimits.MaximumTrainings} trainings.");
                return false;
            }
            var copy = currentTraining.Copy();
            try
            {
                change(copy);
                TrainingValidation.Training(copy, vocabulary, context.Catalogue);
            }
            catch (Exception error)
            {
                ShowError(errorLabel, error.Message);
                return false;
            }
            if (existingIndex >= 0) project.trainings[existingIndex] = copy;
            else copy = TrainingEditing.Editable(project, copy);
            currentTraining = copy;
            TrainingId = copy.id;
            ShowError(errorLabel, null);
            NotifyChanged();
            return true;
        }

        void NotifyChanged()
        {
            selfChanging = true;
            try { host.Changed(); }
            finally { selfChanging = false; }
        }

        void ShowError(Label errorLabel, string message)
        {
            if (errorLabel != null)
            {
                errorLabel.text = message ?? "";
                errorLabel.style.display = string.IsNullOrEmpty(message) ? DisplayStyle.None : DisplayStyle.Flex;
            }
            else if (!string.IsNullOrEmpty(message)) host.Message(message);
        }

        void Render()
        {
            if (panel == null || context?.Project == null || currentTraining == null) return;
            panel.Clear();
            stepRows.Clear();
            ClearDrag();
            panel.EnableInClassList("training-editor--draft", draft != null);
            if (draft != null) RenderDraft();
            else RenderList();
        }

        void RenderList()
        {
            var scroll = new ScrollView();
            scroll.AddToClassList("training-editor-scroll");
            scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            panel.Add(scroll);

            var content = scroll.contentContainer;
            content.AddToClassList("training-editor-body");
            BuildTitleRow(content);
            BuildMetaRow(content);
            content.Add(BuildRequestBox());
            BuildStepList(content);

            var addButton = new Button(OpenAddStepPicker);
            addButton.AddToClassList("training-editor-btn");
            addButton.AddToClassList("training-editor-btn-secondary");
            addButton.AddToClassList("training-editor-add-step-btn");
            addButton.text = "+  Add a step";
            content.Add(addButton);
        }

        void BuildTitleRow(VisualElement parent)
        {
            var language = host.Language;
            var row = Box("training-editor-title-row");
            parent.Add(row);
            if (renaming)
            {
                var renameError = ErrorLabel();
                var field = new TextField { value = currentTraining.title?.In(language) ?? "", maxLength = 100 };
                field.AddToClassList("training-editor-input");
                field.AddToClassList("training-editor-rename-input");
                row.Add(field);

                void SaveRename()
                {
                    if (!Edit(t => t.title = UpdateText(t.title, field.value?.Trim() ?? "", language, allowNull: false), renameError)) return;
                    renaming = false;
                    Render();
                }

                field.RegisterCallback<KeyDownEvent>(evt =>
                {
                    if (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter) { evt.StopPropagation(); SaveRename(); }
                    else if (evt.keyCode == KeyCode.Escape) { evt.StopPropagation(); renaming = false; Render(); }
                }, TrickleDown.TrickleDown);

                var save = SmallTextButton("Save", SaveRename);
                var cancel = SmallTextButton("Cancel", () => { renaming = false; Render(); });
                row.Add(save);
                row.Add(cancel);
                parent.Add(renameError);
                field.Focus();
                return;
            }

            var titleText = currentTraining.title?.In(language);
            if (string.IsNullOrEmpty(titleText)) titleText = "Untitled";
            var titleBtn = new Button();
            titleBtn.AddToClassList("training-editor-title-btn");
            var label = new Label(titleText);
            label.AddToClassList("training-editor-title-text");
            label.pickingMode = PickingMode.Ignore;
            var chevron = new Label("▾");
            chevron.AddToClassList("training-editor-chevron");
            chevron.pickingMode = PickingMode.Ignore;
            titleBtn.Add(label);
            titleBtn.Add(chevron);
            titleBtn.clicked += () => OpenTrainingDropdown(titleBtn);
            row.Add(titleBtn);

            var moreBtn = new Button { text = "⋯", tooltip = "Training actions" };
            moreBtn.AddToClassList("training-editor-icon-btn");
            moreBtn.clicked += () => OpenTrainingMenu(moreBtn);
            row.Add(moreBtn);
        }

        void OpenTrainingDropdown(VisualElement anchor)
        {
            var menu = new GenericDropdownMenu();
            var names = new HashSet<string>();
            var language = host.Language;
            foreach (var training in AllTrainings())
            {
                var name = training.title?.In(language);
                if (string.IsNullOrEmpty(name)) name = "Untitled";
                while (!names.Add(name)) name += "\u00a0";
                var id = training.id;
                menu.AddItem(name, currentTraining?.id == id, () => SelectTraining(id));
            }
            menu.AddSeparator("");
            menu.AddItem("New training", false, CreateNewTraining);
            host.DropDown(menu, anchor);
        }

        void OpenTrainingMenu(VisualElement anchor)
        {
            var project = context?.Project;
            bool isOwn = project?.trainings != null && currentTraining != null && project.trainings.Any(t => t != null && t.id == currentTraining.id);
            var menu = new GenericDropdownMenu();
            menu.AddItem("Rename", false, () => { renaming = true; Render(); });
            menu.AddItem("Duplicate", false, DuplicateCurrentTraining);
            if (isOwn) menu.AddItem("Delete training", false, ConfirmDeleteTraining);
            else menu.AddDisabledItem("Delete training", false);
            host.DropDown(menu, anchor);
        }

        void SelectTraining(string id)
        {
            var chosen = AllTrainings().FirstOrDefault(t => t.id == id);
            if (chosen == null) return;
            currentTraining = chosen;
            TrainingId = chosen.id;
            openStepIndex = -1;
            renaming = false;
            draft = null;
            draftError = null;
            Render();
        }

        void CreateNewTraining()
        {
            var project = context?.Project;
            if (project == null) return;
            Training created = null;
            try
            {
                created = TrainingEditing.Create(project);
                TrainingValidation.Training(created, Vocabulary(), context.Catalogue);
                currentTraining = created;
                TrainingId = created.id;
                openStepIndex = 0;
                draft = null;
                draftError = null;
                NotifyChanged();
                Render();
            }
            catch (Exception error)
            {
                if (created != null) project.trainings?.Remove(created);
                host.Message(error.Message);
            }
        }

        void DuplicateCurrentTraining()
        {
            var project = context?.Project;
            if (project == null || currentTraining == null) return;
            Training copy = null;
            try
            {
                copy = TrainingEditing.DuplicateTraining(project, currentTraining);
                TrainingValidation.Training(copy, Vocabulary(), context.Catalogue);
                currentTraining = copy;
                TrainingId = copy.id;
                openStepIndex = -1;
                draft = null;
                draftError = null;
                NotifyChanged();
                Render();
            }
            catch (Exception error)
            {
                if (copy != null) project.trainings?.Remove(copy);
                host.Message(error.Message);
            }
        }

        void ConfirmDeleteTraining()
        {
            var project = context?.Project;
            if (project?.trainings == null || currentTraining == null) return;
            var target = project.trainings.FirstOrDefault(t => t != null && t.id == currentTraining.id);
            if (target == null) return;
            var title = target.title?.In(host.Language);
            if (string.IsNullOrEmpty(title)) title = "this training";
            host.Confirm("Delete training?", $"Remove \u201c{title}\u201d from this scene? Nothing is written to disk until you save.", () =>
            {
                project.trainings.Remove(target);
                if (project.defaultTrainingId == target.id) project.defaultTrainingId = null;
                currentTraining = DefaultTraining.Choose(project, PackDefaults);
                TrainingId = currentTraining?.id;
                openStepIndex = -1;
                draft = null;
                NotifyChanged();
                Render();
            });
        }

        void BuildMetaRow(VisualElement parent)
        {
            var row = Box("training-editor-meta-row");
            var left = Box("training-editor-meta-left");
            row.Add(left);

            var orderBtn = SwitchControl("In order", currentTraining.ordered, false, () =>
            {
                if (Edit(t => t.ordered = !t.ordered)) Render();
            });
            orderBtn.name = "training-in-order";
            left.Add(orderBtn);

            var stepperWrap = Box("training-editor-stepper-wrap");
            var stepperLabel = new Label("Mistakes allowed");
            stepperLabel.AddToClassList("training-editor-meta-label");
            stepperWrap.Add(stepperLabel);

            var stepper = Box("training-editor-stepper");
            int mistakes = Mathf.Clamp(currentTraining.allowedMistakes, 0, 20);
            var dec = new Button(() => { if (Edit(t => t.allowedMistakes = Mathf.Clamp(t.allowedMistakes - 1, 0, 20))) Render(); }) { text = "−", tooltip = "Decrease mistakes allowed" };
            dec.AddToClassList("training-editor-stepper-btn");
            dec.SetEnabled(mistakes > 0);
            var val = new Label(mistakes.ToString(CultureInfo.InvariantCulture));
            val.AddToClassList("training-editor-stepper-val");
            var inc = new Button(() => { if (Edit(t => t.allowedMistakes = Mathf.Clamp(t.allowedMistakes + 1, 0, 20))) Render(); }) { text = "+", tooltip = "Increase mistakes allowed" };
            inc.AddToClassList("training-editor-stepper-btn");
            inc.SetEnabled(mistakes < 20);
            stepper.Add(dec); stepper.Add(val); stepper.Add(inc);
            stepperWrap.Add(stepper);
            left.Add(stepperWrap);

            bool isDefault = DefaultTraining.Choose(context?.Project, PackDefaults)?.id == currentTraining.id;
            var defaultBtn = new Button(SetAsDefault) { text = isDefault ? "Default" : "Set as default" };
            defaultBtn.AddToClassList("training-editor-btn");
            defaultBtn.AddToClassList("training-editor-btn-text");
            defaultBtn.AddToClassList("training-editor-btn-sm");
            defaultBtn.SetEnabled(!isDefault);
            row.Add(defaultBtn);
            parent.Add(row);
        }

        void SetAsDefault()
        {
            var project = context?.Project;
            if (project == null || currentTraining == null) return;
            int existingIndex = project.trainings != null ? project.trainings.FindIndex(t => t != null && t.id == currentTraining.id) : -1;
            if (existingIndex < 0 && (project.trainings?.Count ?? 0) >= TrainingLimits.MaximumTrainings)
            {
                host.Message($"A scene supports up to {TrainingLimits.MaximumTrainings} trainings.");
                return;
            }
            var copy = currentTraining.Copy();
            try { TrainingValidation.Training(copy, Vocabulary(), context.Catalogue); }
            catch (Exception error) { host.Message(error.Message); return; }
            if (existingIndex >= 0) project.trainings[existingIndex] = copy;
            else copy = TrainingEditing.Editable(project, copy);
            currentTraining = copy;
            TrainingId = copy.id;
            project.defaultTrainingId = copy.id;
            NotifyChanged();
            Render();
        }

        VisualElement BuildRequestBox()
        {
            bool keyReady = hasKey();
            var box = Box("training-editor-request-box");
            var label = new Label("Describe the training you want");
            label.AddToClassList("training-editor-request-label");
            box.Add(label);

            var field = new TextField { value = requestText, multiline = true, maxLength = TrainingLimits.MaximumText };
            field.AddToClassList("training-editor-request-input");
            field.RegisterValueChangedCallback(evt => requestText = evt.newValue ?? "");
            box.Add(field);

            if (!string.IsNullOrEmpty(draftError))
            {
                var err = new Label(draftError);
                err.AddToClassList("training-editor-error");
                box.Add(err);
            }

            var foot = Box("training-editor-request-foot");
            var hint = new Label(keyReady
                ? "Piko drafts the steps from this scene's devices and points. Nothing changes until you accept."
                : "Piko needs a Gemini API key. Add it in Settings.");
            hint.AddToClassList("training-editor-request-hint");
            foot.Add(hint);

            var actions = Box("training-editor-request-actions");
            if (drafting)
            {
                var cancelBtn = SmallTextButton("Cancel", CancelDraftRequest);
                cancelBtn.name = "training-draft-cancel";
                actions.Add(cancelBtn);
            }
            var draftBtn = new Button(StartDraft) { text = drafting ? "Drafting…" : "Draft steps" };
            draftBtn.name = "training-draft-btn";
            draftBtn.AddToClassList("training-editor-btn");
            draftBtn.AddToClassList("training-editor-btn-secondary");
            draftBtn.SetEnabled(keyReady && !drafting);
            actions.Add(draftBtn);
            foot.Add(actions);
            box.Add(foot);
            return box;
        }

        async void StartDraft()
        {
            if (drafting || !hasKey() || context?.Project == null) return;
            var vocabulary = Vocabulary();
            var revising = currentTraining != null && currentTraining.steps != null && currentTraining.steps.Count > 0 ? currentTraining : null;
            var language = host.Language;
            var requestJson = TrainingDraftPrompt.BuildRequestJson(requestText, vocabulary, context.Catalogue, revising, language);

            draftError = null;
            drafting = true;
            draftCts?.Cancel();
            draftCts?.Dispose();
            var cts = draftCts = new CancellationTokenSource();
            var token = cts.Token;
            Render();

            try
            {
                var reply = await generate(requestJson, token);
                if (token.IsCancellationRequested || context?.Project == null) return;
                draft = TrainingDraftPrompt.Parse(reply, vocabulary, context.Catalogue, language);
                draftError = null;
            }
            catch (OperationCanceledException)
            {
                if (token.IsCancellationRequested) draftError = null;
            }
            catch (Exception error)
            {
                if (!token.IsCancellationRequested) draftError = error.Message;
            }
            finally
            {
                if (draftCts == cts)
                {
                    drafting = false;
                    draftCts = null;
                    cts.Dispose();
                    if (IsOpen && context?.Project != null) Render();
                }
            }
        }

        void CancelDraftRequest()
        {
            if (draftCts == null) return;
            draftCts.Cancel();
            draftCts.Dispose();
            draftCts = null;
            drafting = false;
            if (IsOpen && context?.Project != null) Render();
        }

        void BuildStepList(VisualElement parent)
        {
            var list = Box("training-editor-steps");
            parent.Add(list);
            var steps = currentTraining.steps ?? new List<TrainingStep>();
            for (int i = 0; i < steps.Count; i++)
            {
                var row = BuildStepRow(steps[i], i, steps.Count, editable: true);
                stepRows.Add(row);
                list.Add(row);
            }
        }

        VisualElement BuildStepRow(TrainingStep step, int index, int count, bool editable)
        {
            var language = host.Language;
            bool isOpen = editable && index == openStepIndex;
            var row = Box("training-editor-step");
            row.EnableInClassList("training-editor-step--open", isOpen);

            var head = Box("training-editor-step-head");
            row.Add(head);

            var grip = BuildGrip();
            if (editable) RegisterDrag(grip, row, index);
            head.Add(grip);

            if (editable)
            {
                var moveUp = new Button(() => MoveStep(index, index - 1)) { text = "↑", tooltip = "Move up", name = "step-move-up" };
                moveUp.AddToClassList("training-editor-move-btn");
                moveUp.SetEnabled(index > 0);
                var moveDown = new Button(() => MoveStep(index, index + 1)) { text = "↓", tooltip = "Move down", name = "step-move-down" };
                moveDown.AddToClassList("training-editor-move-btn");
                moveDown.SetEnabled(index < count - 1);
                head.Add(moveUp);
                head.Add(moveDown);
            }

            var num = new Label((index + 1).ToString(CultureInfo.InvariantCulture));
            num.AddToClassList("training-editor-step-num");
            head.Add(num);

            var titleLabel = new Label(StepTitle(step, language));
            titleLabel.AddToClassList("training-editor-step-title");
            titleLabel.pickingMode = PickingMode.Ignore;
            Label subLabel = null;
            if (!isOpen)
            {
                subLabel = new Label(StepSubtitle(step, language));
                subLabel.AddToClassList("training-editor-step-sub");
                subLabel.pickingMode = PickingMode.Ignore;
            }

            if (editable)
            {
                var toggle = new Button(() =>
                {
                    openStepIndex = openStepIndex == index ? -1 : index;
                    Render();
                });
                toggle.AddToClassList("training-editor-step-main");
                toggle.AddToClassList("training-editor-step-toggle");
                toggle.Add(titleLabel);
                if (subLabel != null) toggle.Add(subLabel);
                head.Add(toggle);
            }
            else
            {
                var main = Box("training-editor-step-main");
                main.Add(titleLabel);
                if (subLabel != null) main.Add(subLabel);
                head.Add(main);
            }

            var examSwitch = SwitchControl("Exam", step.exam, labelFirst: true, () =>
            {
                if (!editable) return;
                if (Edit(t => t.steps[index].exam = !t.steps[index].exam)) Render();
            });
            examSwitch.name = "step-exam";
            examSwitch.SetEnabled(editable);
            head.Add(examSwitch);

            if (isOpen) BuildOpenStepBody(row, step, index, titleLabel);
            return row;
        }

        void BuildOpenStepBody(VisualElement row, TrainingStep step, int index, Label titleLabel)
        {
            var language = host.Language;
            var vocabulary = Vocabulary();
            var body = Box("training-editor-step-body");
            row.Add(body);
            var stepError = ErrorLabel();

            if (step.kind == StepKinds.Device)
            {
                var device = vocabulary?.equipment?.FirstOrDefault(e => e != null && e.id == step.target);
                var actions = device != null && context?.Catalogue != null ? context.Catalogue.For(device.kind) : Array.Empty<StepAction>();
                var currentAction = actions.FirstOrDefault(a => a.Action == step.action);

                var dropdowns = Box("training-editor-dropdowns");
                var deviceBtn = SelectButton(device?.title ?? step.target ?? "");
                deviceBtn.name = "step-device-select";
                deviceBtn.clicked += () => OpenDeviceMenu(deviceBtn, index, vocabulary, stepError);
                var actionBtn = SelectButton(currentAction?.Title?.In(language) ?? step.action ?? "");
                actionBtn.name = "step-action-select";
                actionBtn.clicked += () => OpenActionMenu(actionBtn, index, actions, stepError);
                dropdowns.Add(deviceBtn);
                dropdowns.Add(actionBtn);
                body.Add(dropdowns);

                if (currentAction?.Values != null && currentAction.Values.Count > 0)
                {
                    var chips = Box("training-editor-chips");
                    foreach (var v in currentAction.Values)
                    {
                        int value = v;
                        bool selected = step.value == value;
                        var chip = new Button(() =>
                        {
                            if (Edit(t => t.steps[index].value = value, stepError)) Render();
                        });
                        chip.AddToClassList("training-editor-chip");
                        chip.EnableInClassList("training-editor-chip--selected", selected);
                        if (selected) chip.Add(IrisDot());
                        chip.Add(new Label(FormatStepValue(device?.kind, currentAction.Action, value)) { pickingMode = PickingMode.Ignore });
                        chips.Add(chip);
                    }
                    body.Add(chips);
                }
            }
            else if (step.kind == StepKinds.Visit)
            {
                var spot = vocabulary?.editor?.hotspots?.FirstOrDefault(h => h != null && h.id == step.target);
                var pointBtn = SelectButton(spot?.title ?? step.target ?? "");
                pointBtn.name = "step-point-select";
                pointBtn.clicked += () => OpenPointMenu(pointBtn, index, vocabulary, stepError);
                body.Add(pointBtn);
            }
            else if (step.kind == StepKinds.Question)
            {
                step.question ??= new StepQuestion();
                step.question.choices ??= new List<LocalText>();

                body.Add(FieldGroup("Question", step.question.prompt?.In(language) ?? "", "", val =>
                {
                    Edit(t =>
                    {
                        t.steps[index].question ??= new StepQuestion();
                        t.steps[index].question.prompt = UpdateText(t.steps[index].question.prompt, val, language, allowNull: false);
                    }, stepError);
                    titleLabel.text = StepTitle(currentTraining.steps[index], language);
                }, "step-prompt"));

                for (int c = 0; c < step.question.choices.Count; c++)
                {
                    int choiceIndex = c;
                    bool isAnswer = step.question.answer == choiceIndex;
                    var choiceRow = Box("training-editor-choice-row");

                    var radio = new Button(() =>
                    {
                        if (Edit(t => t.steps[index].question.answer = choiceIndex, stepError)) Render();
                    }) { tooltip = "Right answer", name = "step-choice-radio-" + choiceIndex };
                    radio.AddToClassList("training-editor-radio");
                    radio.EnableInClassList("training-editor-radio--selected", isAnswer);
                    if (isAnswer) radio.Add(IrisDot());
                    choiceRow.Add(radio);

                    var choiceField = new TextField { value = step.question.choices[choiceIndex]?.In(language) ?? "" };
                    choiceField.name = "step-choice-" + choiceIndex;
                    choiceField.AddToClassList("training-editor-input");
                    choiceField.AddToClassList("training-editor-choice-input");
                    choiceField.RegisterValueChangedCallback(evt =>
                    {
                        Edit(t => t.steps[index].question.choices[choiceIndex] = UpdateText(t.steps[index].question.choices[choiceIndex], evt.newValue, language, allowNull: false), stepError);
                    });
                    choiceRow.Add(choiceField);

                    var removeChoice = SmallTextButton("×", () =>
                    {
                        if (Edit(t =>
                        {
                            var q = t.steps[index].question;
                            q.choices.RemoveAt(choiceIndex);
                            if (q.answer == choiceIndex) q.answer = 0;
                            else if (q.answer > choiceIndex) q.answer--;
                        }, stepError)) Render();
                    });
                    removeChoice.tooltip = "Remove choice";
                    removeChoice.SetEnabled(step.question.choices.Count > TrainingLimits.MinimumChoices);
                    choiceRow.Add(removeChoice);
                    body.Add(choiceRow);
                }

                if (step.question.choices.Count < TrainingLimits.MaximumChoices)
                {
                    var addChoice = SmallTextButton("+ Add a choice", () =>
                    {
                        if (Edit(t =>
                        {
                            var choices = t.steps[index].question.choices;
                            int n = choices.Count + 1;
                            choices.Add(new LocalText { en = "Choice " + n, tr = "Seçenek " + n });
                        }, stepError)) Render();
                    });
                    addChoice.AddToClassList("training-editor-add-choice");
                    body.Add(addChoice);
                }
            }

            if (step.kind == StepKinds.Question)
                body.Add(FieldGroup("What practice teaches instead", step.lesson?.In(language) ?? "", "Practice asks nothing: explain the answer here", val =>
                {
                    Edit(t => t.steps[index].lesson = UpdateText(t.steps[index].lesson, val, language, allowNull: true), stepError);
                }, "step-lesson"));
            else
            {
                bool allowNull = step.kind != StepKinds.Say;
                body.Add(FieldGroup("What the trainee reads", step.text?.In(language) ?? "", "", val =>
                {
                    Edit(t => t.steps[index].text = UpdateText(t.steps[index].text, val, language, allowNull), stepError);
                    titleLabel.text = StepTitle(currentTraining.steps[index], language);
                }, "step-text"));
            }

            body.Add(FieldGroup("Hint", step.hint?.In(language) ?? "", "Only shown in training", val =>
            {
                Edit(t => t.steps[index].hint = UpdateText(t.steps[index].hint, val, language, allowNull: true), stepError);
            }, "step-hint"));

            body.Add(stepError);

            var stepActions = Box("training-editor-step-actions");
            var dupBtn = SmallTextButton("Duplicate", () =>
            {
                if (Edit(t => TrainingEditing.Duplicate(t, index), stepError))
                {
                    openStepIndex = index + 1;
                    Render();
                }
            });
            var removeBtn = SmallTextButton("Remove", () => RemoveStep(index, stepError));
            stepActions.Add(dupBtn);
            stepActions.Add(removeBtn);
            body.Add(stepActions);
        }

        void RemoveStep(int index, Label errorLabel)
        {
            if (currentTraining?.steps == null) return;
            if (currentTraining.steps.Count <= 1)
            {
                const string sole = "The first step of a training cannot be removed when it is the only one.";
                ShowError(errorLabel, sole);
                host.Message(sole);
                return;
            }
            if (!Edit(t => TrainingEditing.Remove(t, index), errorLabel)) return;
            openStepIndex = -1;
            Render();
        }

        void MoveStep(int from, int to)
        {
            if (!Edit(t => TrainingEditing.Move(t, from, to))) return;
            if (openStepIndex == from) openStepIndex = to;
            else if (from < to && openStepIndex > from && openStepIndex <= to) openStepIndex--;
            else if (from > to && openStepIndex >= to && openStepIndex < from) openStepIndex++;
            Render();
        }

        void OpenDeviceMenu(VisualElement anchor, int stepIndex, TrainingProject vocabulary, Label errorLabel)
        {
            if (vocabulary?.equipment == null) return;
            var menu = new GenericDropdownMenu();
            var names = new HashSet<string>();
            var currentId = currentTraining.steps[stepIndex].target;
            foreach (var device in vocabulary.equipment)
            {
                if (device == null || context?.Catalogue == null || context.Catalogue.For(device.kind).Count == 0) continue;
                var name = string.IsNullOrEmpty(device.title) ? device.id : device.title;
                while (!names.Add(name)) name += "\u00a0";
                var id = device.id;
                var kind = device.kind;
                menu.AddItem(name, id == currentId, () =>
                {
                    var first = context.Catalogue.For(kind).FirstOrDefault();
                    if (first == null) return;
                    if (Edit(t =>
                    {
                        t.steps[stepIndex].target = id;
                        t.steps[stepIndex].action = first.Action;
                        t.steps[stepIndex].value = first.Values != null && first.Values.Count > 0 ? first.Values[0] : 0;
                    }, errorLabel)) Render();
                });
            }
            host.DropDown(menu, anchor);
        }

        void OpenActionMenu(VisualElement anchor, int stepIndex, IReadOnlyList<StepAction> actions, Label errorLabel)
        {
            if (actions == null || actions.Count == 0) return;
            var menu = new GenericDropdownMenu();
            var names = new HashSet<string>();
            var language = host.Language;
            var current = currentTraining.steps[stepIndex].action;
            foreach (var action in actions)
            {
                var name = action.Title?.In(language);
                if (string.IsNullOrEmpty(name)) name = action.Action;
                while (!names.Add(name)) name += "\u00a0";
                var picked = action;
                menu.AddItem(name, picked.Action == current, () =>
                {
                    if (Edit(t =>
                    {
                        t.steps[stepIndex].action = picked.Action;
                        t.steps[stepIndex].value = picked.Values != null && picked.Values.Count > 0 ? picked.Values[0] : 0;
                    }, errorLabel)) Render();
                });
            }
            host.DropDown(menu, anchor);
        }

        void OpenPointMenu(VisualElement anchor, int stepIndex, TrainingProject vocabulary, Label errorLabel)
        {
            var points = PointOrder.For(vocabulary?.editor);
            if (points.Count == 0) return;
            var menu = new GenericDropdownMenu();
            var names = new HashSet<string>();
            var current = currentTraining.steps[stepIndex].target;
            foreach (var spot in points)
            {
                var name = string.IsNullOrEmpty(spot.title) ? spot.id : spot.title;
                while (!names.Add(name)) name += "\u00a0";
                var id = spot.id;
                menu.AddItem(name, id == current, () =>
                {
                    if (Edit(t => t.steps[stepIndex].target = id, errorLabel)) Render();
                });
            }
            host.DropDown(menu, anchor);
        }

        void OpenAddStepPicker()
        {
            if (picker == null || panelHost == null || currentTraining == null) return;
            int insertAt = openStepIndex >= 0 && currentTraining.steps != null && openStepIndex < currentTraining.steps.Count
                ? openStepIndex + 1 : -1;
            waitingForPicker = true;
            if (panel != null) panel.style.display = DisplayStyle.None;
            picker.Open(panelHost, "Add a step", new[] { PickerSection.Steps },
                choice => OnStepPicked(choice, insertAt), () => { RestoreFromPicker(); picker?.Close(); });
        }

        void OnStepPicked(PickerChoice choice, int insertAt)
        {
            RestoreFromPicker();
            picker?.Close();
            if (choice != null && !string.IsNullOrEmpty(choice.StepKind)) AddStep(choice.StepKind, choice.TargetId, insertAt);
        }

        void RestoreFromPicker()
        {
            waitingForPicker = false;
            if (panel != null && IsOpen)
            {
                panel.style.display = DisplayStyle.Flex;
                panel.BringToFront();
                ItemPicker.SyncSidePanel(panelHost);
            }
        }

        void RenderDraft()
        {
            var body = new ScrollView();
            body.AddToClassList("training-editor-scroll");
            body.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            body.AddToClassList("training-editor-draft-body");
            panel.Add(body);

            var content = body.contentContainer;
            content.Add(BuildRequestBox());

            var columns = Box("training-editor-draft-columns");
            content.Add(columns);

            var nowCol = Box("training-editor-draft-col");
            var nowSteps = currentTraining.steps ?? new List<TrainingStep>();
            nowCol.Add(DraftColumnHead("Now", nowSteps.Count));
            var nowList = Box("training-editor-steps");
            for (int i = 0; i < nowSteps.Count; i++) nowList.Add(BuildStepRow(nowSteps[i], i, nowSteps.Count, editable: false));
            nowCol.Add(nowList);
            columns.Add(nowCol);

            var draftCol = Box("training-editor-draft-col");
            var draftSteps = draft.Training?.steps ?? new List<TrainingStep>();
            draftCol.Add(DraftColumnHead("Draft", draftSteps.Count));
            if (draft.Dropped != null)
            {
                foreach (var dropped in draft.Dropped)
                {
                    if (string.IsNullOrEmpty(dropped)) continue;
                    var note = Box("training-editor-draft-note");
                    var icon = new Label("i");
                    icon.AddToClassList("training-editor-draft-note-icon");
                    var text = new Label(dropped);
                    text.AddToClassList("training-editor-draft-note-text");
                    note.Add(icon); note.Add(text);
                    draftCol.Add(note);
                }
            }
            var draftList = Box("training-editor-steps");
            for (int i = 0; i < draftSteps.Count; i++) draftList.Add(BuildStepRow(draftSteps[i], i, draftSteps.Count, editable: false));
            draftCol.Add(draftList);

            columns.Add(draftCol);

            var acceptError = ErrorLabel();
            content.Add(acceptError);

            var footer = Box("training-editor-footer");
            var noteLabel = new Label("Nothing is saved yet.");
            noteLabel.AddToClassList("training-editor-footer-note");
            footer.Add(noteLabel);

            var footerActions = Box("training-editor-footer-actions");
            var discard = SmallTextButton("Discard", () => { draft = null; draftError = null; Render(); });
            discard.AddToClassList("training-editor-btn-md");

            bool hasSteps = draftSteps.Count > 0;
            var append = new Button(() =>
            {
                if ((currentTraining.steps?.Count ?? 0) >= TrainingLimits.MaximumSteps)
                {
                    ShowError(acceptError, $"A training holds {TrainingLimits.MaximumSteps} steps at most.");
                    return;
                }
                if (!Edit(t => TrainingEditing.Append(t, draft), acceptError)) return;
                draft = null; draftError = null; openStepIndex = -1; Render();
            }) { text = "Add to the end" };
            append.AddToClassList("training-editor-btn");
            append.AddToClassList("training-editor-btn-secondary");
            append.SetEnabled(hasSteps);

            var replace = new Button(() =>
            {
                if (!Edit(t => TrainingEditing.Replace(t, draft), acceptError)) return;
                draft = null; draftError = null; openStepIndex = -1; Render();
            }) { text = "Replace steps" };
            replace.AddToClassList("training-editor-btn");
            replace.AddToClassList("training-editor-btn-primary");
            replace.SetEnabled(hasSteps);

            footerActions.Add(discard);
            footerActions.Add(append);
            footerActions.Add(replace);
            footer.Add(footerActions);
            panel.Add(footer);
        }

        static VisualElement DraftColumnHead(string title, int count)
        {
            var head = Box("training-editor-draft-head");
            var t = new Label(title); t.AddToClassList("training-editor-draft-title");
            var c = new Label(count == 1 ? "1 step" : count + " steps"); c.AddToClassList("training-editor-draft-count");
            head.Add(t); head.Add(c);
            return head;
        }

        string StepTitle(TrainingStep step, PikoLanguage language)
        {
            if (step == null) return "";
            var text = step.text?.In(language);
            if (!string.IsNullOrEmpty(text)) return text;
            if (step.kind == StepKinds.Question)
            {
                var prompt = step.question?.prompt?.In(language);
                return string.IsNullOrEmpty(prompt) ? "Question" : prompt;
            }
            if (step.kind == StepKinds.Visit)
            {
                var spot = Vocabulary()?.editor?.hotspots?.FirstOrDefault(h => h != null && h.id == step.target);
                return string.IsNullOrEmpty(spot?.title) ? "Visit a point" : spot.title;
            }
            var device = Vocabulary()?.equipment?.FirstOrDefault(e => e != null && e.id == step.target);
            var action = device != null ? context?.Catalogue?.For(device.kind).FirstOrDefault(a => a.Action == step.action) : null;
            return action?.Title?.In(language) ?? step.action ?? "Device step";
        }

        string StepSubtitle(TrainingStep step, PikoLanguage language)
        {
            if (step == null) return "";
            switch (step.kind)
            {
                case StepKinds.Device:
                    var device = Vocabulary()?.equipment?.FirstOrDefault(e => e != null && e.id == step.target);
                    var action = device != null ? context?.Catalogue?.For(device.kind).FirstOrDefault(a => a.Action == step.action) : null;
                    var devName = device?.title ?? step.target ?? "";
                    var actName = action?.Title?.In(language) ?? step.action ?? "";
                    if (action?.Values != null && action.Values.Count > 0)
                        return $"{devName} · {actName} · {FormatStepValue(device?.kind, action.Action, step.value)}";
                    return $"{devName} · {actName}";
                case StepKinds.Visit:
                    var spot = Vocabulary()?.editor?.hotspots?.FirstOrDefault(h => h != null && h.id == step.target);
                    return "Visit a point · " + (spot?.title ?? step.target ?? "");
                case StepKinds.Say:
                    return "Piko says";
                case StepKinds.Question:
                    int choices = step.question?.choices?.Count ?? 0;
                    return "Question · " + (choices == 1 ? "1 choice" : choices + " choices");
                default:
                    return step.kind ?? "";
            }
        }

        static string FormatStepValue(string deviceKind, string action, int value)
        {
            var label = PracticeTasks.For(deviceKind)?.Type(action)?.ValueLabel(value);
            return !string.IsNullOrEmpty(label) ? label : value.ToString(CultureInfo.InvariantCulture);
        }

        static LocalText UpdateText(LocalText existing, string next, PikoLanguage language, bool allowNull)
        {
            if (string.IsNullOrWhiteSpace(next)) return allowNull ? null : new LocalText();
            var copy = existing?.Copy() ?? new LocalText();
            bool synced = string.Equals(copy.en ?? "", copy.tr ?? "", StringComparison.Ordinal);
            if (language == PikoLanguage.Turkish) { copy.tr = next; if (synced) copy.en = next; }
            else { copy.en = next; if (synced) copy.tr = next; }
            return copy;
        }

        void RegisterDrag(VisualElement grip, VisualElement row, int index)
        {
            grip.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.button != 0 || (currentTraining?.steps?.Count ?? 0) < 2) return;
                dragFromIndex = dragToIndex = index;
                dragPointerId = evt.pointerId;
                row.AddToClassList("training-editor-step--dragging");
                grip.CapturePointer(evt.pointerId);
                evt.StopPropagation();
            });
            grip.RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (evt.pointerId != dragPointerId || dragFromIndex < 0) return;
                int target = stepRows.Count - 1;
                for (int i = 0; i < stepRows.Count; i++)
                {
                    if (evt.position.y < stepRows[i].worldBound.center.y) { target = i; break; }
                }
                dragToIndex = target;
                for (int i = 0; i < stepRows.Count; i++)
                {
                    stepRows[i].EnableInClassList("training-editor-step--drop-before", i == target && target < dragFromIndex);
                    stepRows[i].EnableInClassList("training-editor-step--drop-after", i == target && target > dragFromIndex);
                }
            });
            grip.RegisterCallback<PointerUpEvent>(evt =>
            {
                if (evt.pointerId != dragPointerId) return;
                int from = dragFromIndex, to = dragToIndex;
                ClearDrag();
                if (grip.HasPointerCapture(evt.pointerId)) grip.ReleasePointer(evt.pointerId);
                if (from >= 0 && to >= 0 && from != to) MoveStep(from, to);
            });
            grip.RegisterCallback<PointerCaptureOutEvent>(_ => ClearDrag());
        }

        void ClearDrag()
        {
            dragFromIndex = dragToIndex = dragPointerId = -1;
            foreach (var r in stepRows)
            {
                r.RemoveFromClassList("training-editor-step--dragging");
                r.RemoveFromClassList("training-editor-step--drop-before");
                r.RemoveFromClassList("training-editor-step--drop-after");
            }
        }

        static VisualElement BuildGrip()
        {
            var grip = Box("training-editor-grip");
            for (int i = 0; i < 6; i++)
            {
                var dot = Box("training-editor-grip-dot");
                dot.pickingMode = PickingMode.Ignore;
                grip.Add(dot);
            }
            return grip;
        }

        static Button SwitchControl(string labelText, bool on, bool labelFirst, Action clicked)
        {
            var wrap = new Button(clicked);
            wrap.AddToClassList("training-editor-switch-wrap");
            var label = new Label(labelText) { pickingMode = PickingMode.Ignore };
            label.AddToClassList("training-editor-meta-label");
            var track = Box("training-editor-switch"); track.pickingMode = PickingMode.Ignore;
            track.EnableInClassList("is-on", on);
            var knob = Box("training-editor-switch-knob"); knob.pickingMode = PickingMode.Ignore;
            track.Add(knob);
            if (labelFirst) { wrap.Add(label); wrap.Add(track); }
            else { wrap.Add(track); wrap.Add(label); }
            return wrap;
        }

        static Button SelectButton(string text)
        {
            var btn = new Button();
            btn.AddToClassList("training-editor-select-btn");
            var label = new Label(text) { pickingMode = PickingMode.Ignore };
            label.AddToClassList("training-editor-select-text");
            var chevron = new Label("▾") { pickingMode = PickingMode.Ignore };
            chevron.AddToClassList("training-editor-chevron");
            btn.Add(label);
            btn.Add(chevron);
            return btn;
        }

        static VisualElement FieldGroup(string labelText, string value, string placeholder, Action<string> changed, string inputName)
        {
            var group = Box("training-editor-field-group");
            var label = new Label(labelText);
            label.AddToClassList("training-editor-field-label");
            var field = new TextField { value = value, name = inputName };
            field.AddToClassList("training-editor-input");
            field.AddToClassList("training-editor-step-input");
            if (!string.IsNullOrEmpty(placeholder)) field.textEdition.placeholder = placeholder;
            field.RegisterValueChangedCallback(evt => changed(evt.newValue));
            group.Add(label);
            group.Add(field);
            return group;
        }

        static Button SmallTextButton(string text, Action clicked)
        {
            var btn = new Button(clicked) { text = text };
            btn.AddToClassList("training-editor-btn");
            btn.AddToClassList("training-editor-btn-text");
            btn.AddToClassList("training-editor-btn-sm");
            return btn;
        }

        static Label ErrorLabel()
        {
            var label = new Label("");
            label.AddToClassList("training-editor-error");
            label.style.display = DisplayStyle.None;
            return label;
        }

        static VisualElement IrisDot()
        {
            var dot = Box("training-editor-iris-dot");
            dot.pickingMode = PickingMode.Ignore;
            return dot;
        }

        static VisualElement Box(string className)
        {
            var element = new VisualElement();
            element.AddToClassList(className);
            return element;
        }
    }
}
