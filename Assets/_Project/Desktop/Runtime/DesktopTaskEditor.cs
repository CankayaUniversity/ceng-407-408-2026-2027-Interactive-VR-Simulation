using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // Lets an instructor arrange the bed practice task in its training room: which steps, their
    // order (drag a step by its handle or use the arrows) and their settings (backrest angle, bed
    // height). Saving writes the project to disk and restarts the task with the new steps.
    public sealed partial class DesktopBootstrap
    {
        List<PracticeTaskStep> taskDraft;
        PracticeTaskCatalogue taskCatalogue;
        VisualElement taskEditor, taskEditorList, taskDragGhost;
        List<(int Step, string Text)> taskWarnings = new List<(int Step, string Text)>();
        ScrollView taskEditorScroll;
        bool taskAddOpen;
        int? taskDragFrom;
        int taskDragTo;

        bool TaskEditorOpen => taskEditor != null;

        void OpenTaskEditor()
        {
            if (practiceGuide == null || modal != null || equipmentPractice == null) return;
            var catalogue = PracticeTasks.For(equipmentPractice.Rig.Definitions[0].kind);
            if (catalogue == null) return;
            navigation.ReleasePointer();
            taskCatalogue = catalogue;
            taskDraft = catalogue.Copy(practiceGuide is BedPracticeGuide bed ? bed.Task
                : practiceGuide is CustomPracticeGuide custom ? custom.Task : catalogue.Default());
            taskAddOpen = false;
            modal = Box("modal-overlay");
            taskEditor = Box("task-editor");
            modal.Add(taskEditor);
            root.Add(modal);
            RenderTaskEditor(0);
            Message("Editing the practice task. Save task applies it and restarts the task.");
        }

        void CloseTaskEditor()
        {
            if (modal != null && taskEditor != null && taskEditor.parent == modal)
            {
                root.Remove(modal);
                modal = null;
            }
            EndTaskDrag();
            taskEditor = taskEditorList = null;
            taskEditorScroll = null;
            taskDraft = null;
            taskCatalogue = null;
            taskDragFrom = null;
        }

        void RenderTaskEditor(float? scrollTo = null)
        {
            var card = taskEditor;
            float previousScroll = taskEditorScroll?.scrollOffset.y ?? 0;
            card.Clear();

            var header = Box("task-editor-header");
            var titles = Box("task-editor-titles");
            titles.Add(Label("EDIT PRACTICE TASK", "eyebrow"));
            titles.Add(Label(practiceGuide?.Title ?? "Practice task", "task-editor-title"));
            titles.Add(Label("Choose the steps the learner follows, their order and their settings. " +
                "Drag a step by its handle or use the arrows to move it.", "task-editor-intro"));
            header.Add(titles);
            var close = Button("×", CloseTaskEditor, "task-editor-close");
            close.tooltip = "Close without saving";
            header.Add(close);
            card.Add(header);

            taskEditorScroll = new ScrollView(ScrollViewMode.Vertical);
            taskEditorScroll.AddToClassList("task-editor-scroll");
            var content = taskEditorScroll.contentContainer.style;
            content.paddingLeft = 20; content.paddingRight = 20; content.paddingTop = 12; content.paddingBottom = 8;
            taskEditorList = Box("task-editor-list");
            var warnings = taskCatalogue.Warnings(taskDraft);
            taskWarnings = warnings.ToList();
            for (int i = 0; i < taskDraft.Count; i++)
            {
                int index = i;
                taskEditorList.Add(TaskStepRow(index, warnings.Where(w => w.Step == index).Select(w => w.Text)));
            }
            taskEditorScroll.Add(taskEditorList);

            var add = Box("task-add");
            if (taskDraft.Count >= PracticeTasks.MaximumSteps)
                add.Add(Label("A task can have up to " + PracticeTasks.MaximumSteps + " steps.", "task-editor-note"));
            else if (!taskAddOpen)
                add.Add(Button("+  Add a step", () => { taskAddOpen = true; RenderTaskEditor(); }, "task-add-button"));
            else
            {
                add.Add(Label("Add a step at the end:", "task-add-title"));
                var options = Box("task-add-options");
                foreach (var type in taskCatalogue.Types)
                {
                    var chosen = type;
                    options.Add(Button(chosen.Title, () =>
                    {
                        taskDraft.Add(new PracticeTaskStep(chosen.Id, chosen.DefaultValue));
                        taskAddOpen = false;
                        RenderTaskEditor(float.MaxValue);
                    }, "task-chip"));
                }
                options.Add(Button("Cancel", () => { taskAddOpen = false; RenderTaskEditor(); }, "quiet"));
                add.Add(options);
            }
            taskEditorScroll.Add(add);
            foreach (var general in warnings.Where(w => w.Step < 0))
                taskEditorScroll.Add(TaskWarning(general.Text));
            card.Add(taskEditorScroll);

            var footer = Box("task-editor-footer");
            var restore = Button("Restore standard task", () => { taskDraft = taskCatalogue.Default(); taskAddOpen = false; RenderTaskEditor(0); }, "quiet");
            restore.SetEnabled(!taskCatalogue.IsDefault(taskDraft));
            restore.tooltip = "Go back to the original steps of this task";
            footer.Add(restore);
            footer.Add(Box("toolbar-spacer"));
            footer.Add(Button("Cancel", CloseTaskEditor));
            var save = Button("Save task", SavePracticeTask, "primary");
            footer.Add(save);
            card.Add(footer);

            float target = scrollTo ?? previousScroll;
            // The list is laid out on the next frame; restore the scroll position then.
            taskEditorScroll.schedule.Execute(() =>
            {
                if (taskEditorScroll == null) return;
                taskEditorScroll.scrollOffset = new Vector2(0, Mathf.Min(target, Mathf.Max(0,
                    taskEditorScroll.contentContainer.layout.height - taskEditorScroll.contentViewport.layout.height)));
            });
        }

        VisualElement TaskStepRow(int index, IEnumerable<string> warnings)
        {
            var step = taskDraft[index];
            var type = taskCatalogue.Type(step.action) ?? taskCatalogue.Types[0];
            var row = Box("task-step");
            row.userData = index;

            var line = Box("task-step-line");
            var handle = Box("task-step-handle");
            handle.tooltip = "Drag to move this step";
            for (int dot = 0; dot < 6; dot++) handle.Add(Box("task-step-handle-dot"));
            RegisterTaskDrag(handle, index);
            line.Add(handle);
            line.Add(Label((index + 1).ToString(), "task-step-number"));

            var titles = taskCatalogue.Types.Select(t => t.Title).ToList();
            var kind = new DropdownField(titles, Math.Max(0, titles.IndexOf(type.Title)));
            kind.AddToClassList("task-step-type");
            kind.RegisterValueChangedCallback(_ =>
            {
                var chosen = taskCatalogue.Types[kind.index];
                if (chosen.Id == taskDraft[index].action) return;
                taskDraft[index] = new PracticeTaskStep(chosen.Id, chosen.DefaultValue);
                RenderTaskEditor();
            });
            line.Add(kind);

            var up = Button("▲", () => MoveTaskStep(index, index - 1), "task-icon");
            up.tooltip = "Move up";
            up.SetEnabled(index > 0);
            var down = Button("▼", () => MoveTaskStep(index, index + 1), "task-icon");
            down.tooltip = "Move down";
            down.SetEnabled(index < taskDraft.Count - 1);
            var remove = Button("×", () => { taskDraft.RemoveAt(index); RenderTaskEditor(); }, "task-icon");
            remove.AddToClassList("task-remove");
            remove.tooltip = "Remove this step";
            remove.SetEnabled(taskDraft.Count > 1);
            line.Add(up); line.Add(down); line.Add(remove);
            row.Add(line);

            if (type.HasValue)
            {
                // Settings as a row of chips: one click, and every option stays visible.
                var values = Box("task-step-values");
                values.Add(Label(type.ValueName, "task-step-values-label"));
                foreach (int value in type.Values)
                {
                    int chosen = value;
                    var chip = Button(type.ValueLabel(chosen).Replace(" (flat)", ""), () =>
                    {
                        taskDraft[index].value = chosen;
                        RenderTaskEditor();
                    }, "task-value");
                    chip.EnableInClassList("selected", chosen == step.value);
                    values.Add(chip);
                }
                row.Add(values);
            }

            row.Add(Label("Learner sees:  " + taskCatalogue.Instruction(step), "task-step-preview"));
            foreach (var warning in warnings) row.Add(TaskWarning(warning));
            return row;
        }

        static VisualElement TaskWarning(string text)
        {
            var warning = Box("task-warning");
            warning.Add(Label("!", "task-warning-icon"));
            warning.Add(Label(text, "task-warning-text"));
            return warning;
        }

        void MoveTaskStep(int from, int to)
        {
            if (from == to || from < 0 || to < 0 || from >= taskDraft.Count || to >= taskDraft.Count) return;
            var step = taskDraft[from];
            taskDraft.RemoveAt(from);
            taskDraft.Insert(to, step);
            RenderTaskEditor();
        }

        // Dragging a step works like a sortable list: a copy of the step follows the pointer, a faded
        // version of it marks where it will land, and the other steps slide out of the way.
        void RegisterTaskDrag(VisualElement handle, int index)
        {
            List<VisualElement> rows = null;
            float[] tops = null, pitches = null;
            float grabOffset = 0;
            handle.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.button != 0 || taskEditorList == null) return;
                rows = taskEditorList.Children().Where(child => child.userData is int).ToList();
                if (index >= rows.Count) return;
                // Where every step sits now, and how much room it takes including its margins.
                tops = rows.Select(row => row.layout.yMin - row.resolvedStyle.marginTop).ToArray();
                pitches = rows.Select(row => row.layout.height + row.resolvedStyle.marginTop + row.resolvedStyle.marginBottom).ToArray();
                var dragged = rows[index];
                grabOffset = evt.position.y - dragged.worldBound.yMin;
                taskDragFrom = index;
                taskDragTo = index;
                foreach (var row in rows) row.AddToClassList("task-step-sliding");
                dragged.AddToClassList("dragging");

                taskDragGhost = TaskStepRow(index, taskWarnings.Where(w => w.Step == index).Select(w => w.Text));
                taskDragGhost.AddToClassList("task-step-ghost");
                taskDragGhost.pickingMode = PickingMode.Ignore;
                taskDragGhost.Query<VisualElement>().ForEach(child => child.pickingMode = PickingMode.Ignore);
                // Inside the list, so it scrolls with it and keeps the editor's styles.
                taskDragGhost.style.left = dragged.layout.xMin;
                taskDragGhost.style.top = dragged.layout.yMin;
                taskDragGhost.style.width = dragged.layout.width;
                taskEditorList.Add(taskDragGhost);

                handle.CapturePointer(evt.pointerId);
                evt.StopPropagation();
            });
            handle.RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (taskDragFrom == null || rows == null || !handle.HasPointerCapture(evt.pointerId)) return;
                int from = taskDragFrom.Value;
                AutoScrollTaskEditor(evt.position.y);
                if (taskDragGhost != null)
                    taskDragGhost.style.top = taskEditorList.WorldToLocal(new Vector2(0, evt.position.y - grabOffset)).y;

                // The middle of the dragged copy, in the list's own coordinates (scrolling included).
                float centre = taskEditorList.WorldToLocal(new Vector2(0, evt.position.y - grabOffset)).y + pitches[from] / 2;
                int to = from;
                for (int i = from - 1; i >= 0 && centre < tops[i] + pitches[i] / 2; i--) to = i;
                for (int i = from + 1; i < rows.Count && centre > tops[i] + pitches[i] / 2; i++) to = i;
                if (to == taskDragTo) return;
                taskDragTo = to;

                // Steps between the old and the new place move up or down by the dragged step's height;
                // the faded step moves to the new place.
                float placeholder = 0;
                for (int i = 0; i < rows.Count; i++)
                {
                    float shift = 0;
                    if (i < from && i >= to) { shift = pitches[from]; placeholder -= pitches[i]; }
                    else if (i > from && i <= to) { shift = -pitches[from]; placeholder += pitches[i]; }
                    if (i != from) rows[i].style.translate = new Translate(0, shift);
                }
                rows[from].style.translate = new Translate(0, placeholder);
            });
            handle.RegisterCallback<PointerUpEvent>(evt =>
            {
                if (taskDragFrom == null || !handle.HasPointerCapture(evt.pointerId)) return;
                int from = taskDragFrom.Value, to = taskDragTo;
                EndTaskDrag();
                handle.ReleasePointer(evt.pointerId);
                if (to != from) MoveTaskStep(from, to);
                else RenderTaskEditor();
            });
            handle.RegisterCallback<PointerCaptureOutEvent>(_ =>
            {
                if (taskDragFrom == null) return;
                EndTaskDrag();
                if (taskEditor != null) RenderTaskEditor();
            });
        }

        void EndTaskDrag()
        {
            taskDragFrom = null;
            taskDragGhost?.RemoveFromHierarchy();
            taskDragGhost = null;
        }
        void AutoScrollTaskEditor(float pointerY)
        {
            var view = taskEditorScroll?.contentViewport.worldBound;
            if (view == null) return;
            float step = pointerY < view.Value.yMin + 28 ? -8 : pointerY > view.Value.yMax - 28 ? 8 : 0;
            if (step != 0) taskEditorScroll.scrollOffset += new Vector2(0, step);
        }

        void SavePracticeTask()
        {
            if (equipmentPractice == null || taskDraft == null || taskCatalogue == null) return;
            var catalogue = taskCatalogue;
            var device = equipmentPractice.Rig.Definitions[0];
            var stored = project.equipment.Find(item => item.id == device.id);
            var previous = device.task;
            var saved = catalogue.IsDefault(taskDraft) ? null : catalogue.Copy(taskDraft);
            try
            {
                catalogue.Validate(taskDraft);
                device.task = saved;
                if (stored != null) stored.task = saved;
                TrainingValidation.Project(project);
            }
            catch (Exception error)
            {
                device.task = previous;
                if (stored != null) stored.task = previous;
                Message("Could not save the task: " + error.Message);
                return;
            }
            CloseTaskEditor();
            dirty = true;
            SaveProject();
            bool written = !dirty;

            // Start the task again with the new steps.
            if (practiceGuide != null)
            {
                practiceGuide.PikoHintChanged -= ShowPracticeHint;
                practiceGuide.PikoHintLikely -= PreparePracticeHint;
                if (piko != null) piko.PracticeHintDismissed -= DismissPracticeHint;
            }
            DismissPracticeHint();
            practiceGuide = EquipmentPracticeGuide.For(device);
            if (practiceGuide != null)
            {
                practiceGuide.PikoHintChanged += ShowPracticeHint;
                practiceGuide.PikoHintLikely += PreparePracticeHint;
                piko?.WarmPracticeVoice();
                if (piko != null) piko.PracticeHintDismissed += DismissPracticeHint;
            }
            // A hand-hygiene step added to a task that had none needs the stand in the room.
            if (practiceGuide?.UsesHandRub == true) equipmentPractice.EnsureHandRubStand();
            RestartPracticeTask(device, equipmentPractice.Rig);
            Message(written ? "Task saved to the project. The practice task restarts with your steps."
                : "The task is changed for this session, but the project could not be written. Use Save in the environment.");
        }
    }
}
