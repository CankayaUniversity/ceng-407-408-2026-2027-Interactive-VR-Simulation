using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using WorkplaceStudio.Core;

// Practice teaches and never asks; the exam keeps its questions.
static partial class Program
{
    static bool Asks(string text) => text != null && text.Contains("?");

    static void PracticeLessonTests(string repo, TrainingProject nursing)
    {
        TrainingStep Step(string id, string kind, string target = null, string action = null, string text = null) => new TrainingStep
        {
            id = id, kind = kind, target = target, action = action, exam = true, text = text == null ? null : new LocalText { en = text }
        };
        TrainingStep Question(string id, string lesson = null) => new TrainingStep
        {
            id = id, kind = StepKinds.Question, exam = true, lesson = lesson == null ? null : new LocalText { en = lesson },
            hint = new LocalText { en = "Look closer.", tr = "Yakından bak." },
            question = new StepQuestion
            {
                prompt = new LocalText { en = "Which one?", tr = "Hangisi?" }, answer = 1,
                choices = new List<LocalText> { new LocalText { en = "Left", tr = "Sol" }, new LocalText { en = "Right", tr = "Sağ" } }
            }
        };

        Test("practice turns questions into explanations and leaves the saved training alone", () =>
        {
            var training = new Training { id = "t", title = new LocalText { en = "T" }, ordered = true, steps = { Question("q1", "It is the right one."), Question("q2") } };
            var before = TrainingJson.Write(training);
            var practice = PracticeLesson.For(training, new TrainingProject(), id => null);
            Check(practice.steps.All(s => s.kind == StepKinds.Say) && practice.steps.Select(s => s.id).SequenceEqual(new[] { "q1", "q2" }));
            Check(practice.steps[0].text.In(PikoLanguage.English) == "It is the right one.");
            Check(practice.steps[1].text.en == "Which one?\nAnswer: Right\nLook closer." && practice.steps[1].text.tr == "Hangisi?\nDoğrusu: Sağ\nYakından bak.");
            Check(TrainingJson.Write(training) == before, "The saved training changed.");
            var run = NewRun(practice);
            run.Next(); run.Next();
            Check(run.Finished && run.Mistakes == 0);
            var exam = NewRun(training, TrainingMode.Exam);
            exam.Answer(0); exam.Answer(1);
            Check(exam.Finished && exam.Mistakes == 1 && exam.Correct == 1 && exam.Scored == 2, "The exam no longer asks.");
        });
        Test("practice explains a reached point once and a device before its first step", () =>
        {
            var project = new TrainingProject();
            project.editor.hotspots.Add(new Hotspot { id = "a", title = "A", description = "About A.", descriptionTr = "A hakkında." });
            project.editor.hotspots.Add(new Hotspot { id = "b", title = "B" });
            var training = new Training
            {
                id = "t", title = new LocalText { en = "T" }, ordered = true,
                steps =
                {
                    Step("1", StepKinds.Visit, "a", text: "Go to A"), Step("2", StepKinds.Visit, "b"), Step("3", StepKinds.Visit, "a"),
                    Step("4", StepKinds.Device, "pump-01", PracticeTasks.PowerOn), Step("5", StepKinds.Device, "pump-01", PracticeTasks.OpenDoor),
                    Step("6", StepKinds.Device, "cockpit", "MasterOn")
                }
            };
            var practice = PracticeLesson.For(training, project, id => id == "pump-01" ? "pump" : "cockpit");
            Check(practice.steps.Select(s => s.id).SequenceEqual(new[] { "1", "1:about", "2", "3", "4:about", "4", "5", "6" }), string.Join(" ", practice.steps.Select(s => s.id)));
            Check(practice.steps[1].text.In(PikoLanguage.Turkish) == "A hakkında." && practice.steps.Count(PracticeLesson.IsAdded) == 2 && practice.steps[4].target == "pump-01");
            foreach (var language in new[] { PikoLanguage.English, PikoLanguage.Turkish })
                foreach (var (title, text) in DeviceLessons.For("pump").Parts)
                    Check(practice.steps[4].text.In(language).Contains(title.In(language)) && practice.steps[4].text.In(language).Contains(text.In(language)));
            var run = NewRun(practice);
            run.Arrived("a"); Check(PracticeLesson.IsAdded(run.Current)); run.Next();
            run.Arrived("b"); run.Arrived("a"); run.Next();
            Check(run.Current.id == "4" && run.Mistakes == 0);
        });
        Test("a scene's tour teaches every described point", () =>
        {
            var practice = PracticeLesson.For(DefaultTraining.Tour(nursing), nursing, id => null);
            Check(practice.steps.Count(PracticeLesson.IsAdded) == nursing.editor.hotspots.Count(h => !string.IsNullOrWhiteSpace(h.description)) && practice.steps.Count > 7);
        });
        Test("no training of a shipped scene asks in practice, and every exam still can", () =>
        {
            int trainings = 0, questions = 0;
            foreach (var file in Directory.GetFiles(Path.Combine(repo, "scenes"), "project.json", SearchOption.AllDirectories))
            {
                var project = TrainingJson.Read<TrainingProject>(File.ReadAllText(file));
                TrainingValidation.Project(project);
                foreach (var training in project.trainings)
                {
                    trainings++;
                    foreach (var step in training.steps.Where(s => s.kind == StepKinds.Question))
                    {
                        questions++;
                        Check(!string.IsNullOrWhiteSpace(step.lesson?.en) && !string.IsNullOrWhiteSpace(step.lesson.tr), step.id + " has no explanation.");
                        Check(step.exam, step.id + " is not in the exam.");
                    }
                    var practice = PracticeLesson.For(training, project, id => project.equipment.Find(e => e.id == id)?.kind);
                    foreach (var step in practice.steps)
                        Check(step.kind != StepKinds.Question && !Asks(step.text?.en) && !Asks(step.text?.tr), training.id + ": " + step.id + " asks in practice.");
                    var exam = new TrainingRun(training, TrainingMode.Exam, id => null, null);
                    exam.Start();
                    while (!exam.Finished)
                    {
                        var step = exam.Current;
                        if (step.kind == StepKinds.Question) exam.Answer(step.question.answer);
                        else if (step.kind == StepKinds.Say) exam.Next();
                        else if (step.kind == StepKinds.Visit) exam.Arrived(step.target);
                        else exam.DeviceActed(step.target, step.action, step.value, id => null, new Dictionary<string, double>());
                    }
                    Check(exam.Mistakes == 0 && exam.Correct == exam.Scored && exam.Passed, training.id);
                }
            }
            Check(trainings == 8 && questions == 18, trainings + " trainings, " + questions + " questions");
        });
        Test("every device kind has a lesson, and every action a reason, in both languages", () =>
        {
            void Both(LocalText text, string what) =>
                Check(!string.IsNullOrWhiteSpace(text?.en) && !string.IsNullOrWhiteSpace(text.tr) && !Asks(text.en) && !Asks(text.tr), what);
            foreach (var kind in DeviceLibrary.All.Select(d => d.Kind).Concat(new[] { BenchDevices.Supply, BenchDevices.Scope }))
                foreach (var (title, text) in (DeviceLessons.For(kind) ?? throw new Exception(kind)).Parts) { Both(title, kind); Both(text, kind); }
            foreach (var action in NursingActions.All.Concat(CockpitActions.All).Concat(BenchDevices.Steps))
                if (DeviceLessons.ReadingInstruction(action.Action, 0) == null) Both(DeviceLessons.Note(action.Action), action.Kind + " " + action.Action);
            Check(DeviceLessons.For(CockpitChecklist.Kind) == null && DeviceLessons.For(null) == null && DeviceLessons.Note(null) == null);
        });
        Test("device practice reads where the exam asks, in standard and arranged tasks", () =>
        {
            foreach (bool custom in new[] { false, true })
                foreach (var kind in new[] { "monitor", "bp", "hygiene" })
                {
                    var device = new EquipmentDefinition { id = "d", kind = kind, title = "D", nodeName = "D" };
                    if (custom)
                    {
                        device.task = PracticeTasks.For(kind).Default();
                        if (kind == "hygiene") { device.task.Add(new PracticeTaskStep(PracticeTasks.MomentQuestion, 3)); device.task.Add(new PracticeTaskStep(PracticeTasks.MomentQuestion, 4)); }
                    }
                    string what = kind + (custom ? " arranged" : "");
                    var session = new EquipmentSession(new[] { device }, practice: true);
                    var guide = EquipmentPracticeGuide.For(device, teach: true);
                    session.Performed += e => guide.Observe(e, 0); session.Rejected += guide.Reject;
                    EquipmentState Now() => session.Read("d");
                    guide.Start(Now());
                    Check(guide.Steps.All(s => !Asks(s) && !s.Contains("question")), what + ": " + string.Join(" | ", guide.Steps));
                    void Do(EquipmentAction action) => Check(session.Execute("d", action, out var refusal), what + ": " + refusal);
                    int read = 0;
                    void Read()
                    {
                        var text = guide.Reading(Now());
                        Check(text != null && guide.Note == null && !Asks(text.en) && !Asks(text.tr) && text.tr.Length > 60, what + " has nothing to read.");
                        guide.MissedControl(Now());
                        int step = guide.CurrentStep;
                        guide.Continue(Now()); read++;
                        Check(guide.CurrentStep == step + 1 || guide.Completed, what + ": Continue did not go on.");
                    }
                    if (kind == "hygiene") { Do(EquipmentAction.DispenseHandRub); while (!guide.Completed) Read(); }
                    else
                    {
                        Check(guide.Reading(Now()) == null && guide.Note != null);
                        guide.Continue(Now()); Check(guide.CurrentStep == 0, "Continue skipped a step done on the device.");
                        guide.CleanHands(Now());
                        if (kind == "monitor")
                        {
                            Do(EquipmentAction.StartAlarmDemo); Read(); Do(EquipmentAction.SilenceAlarm); Do(EquipmentAction.Reset);
                        }
                        else { Do(EquipmentAction.ToggleCuff); Do(EquipmentAction.StartMeasurement); Read(); Do(EquipmentAction.ToggleCuff); }
                    }
                    Check(guide.Completed && guide.Mistakes == 0 && read == (kind == "hygiene" ? (custom ? 5 : 3) : 1), what + ": " + guide.Mistakes + " mistakes, read " + read);

                    var exam = EquipmentPracticeGuide.For(device, teach: false);
                    Check(!exam.Teaching && exam.Steps.Any(s => Asks(s) || s.Contains("question")) && exam.Reading(Now()) == null, what + ": the exam changed.");
                }
        });
        Test("every alarm and every pressure range is explained", () =>
        {
            foreach (var alarm in MonitorAlarms.All) Check(DeviceLessons.Reading(PracticeTasks.IdentifyAlarm, 0, alarm, null)?.tr != null, alarm);
            var device = new EquipmentDefinition { id = "d", kind = "bp", title = "D", nodeName = "D" };
            var session = new EquipmentSession(new[] { device }, practice: true);
            session.Execute("d", EquipmentAction.ToggleCuff, out _);
            var words = new Dictionary<string, string> { [BloodPressureReadings.Normal] = "normal aralıkta", [BloodPressureReadings.High] = "yüksek", [BloodPressureReadings.Low] = "düşük" };
            var seen = new HashSet<string>();
            for (int i = 0; i < 3; i++)
            {
                session.Execute("d", EquipmentAction.StartMeasurement, out _);
                var s = session.Read("d");
                var range = BloodPressureReadings.Category(s.Systolic, s.Diastolic);
                var text = DeviceLessons.Reading(PracticeTasks.ReadRange, 0, range, s).tr;
                Check(seen.Add(range) && text.Contains(s.Systolic + "/" + s.Diastolic) && text.Contains("yani " + words[range]), text);
            }
        });
        Test("a drafted question brings its explanation, and the project keeps it", () =>
        {
            var json = "{\"title\":\"T\",\"ordered\":true,\"steps\":[{\"kind\":\"question\",\"lesson\":\"Right is right.\",\"exam\":true,\"question\":{\"prompt\":\"Which?\",\"choices\":[\"Left\",\"Right\"],\"answer\":1}}]}";
            var draft = TrainingDraftPrompt.Parse(json, nursing, null, PikoLanguage.English);
            Check(draft.Training.steps.Single().lesson.en == "Right is right.");
            var copy = TrainingJson.Read<Training>(TrainingJson.Write(draft.Training.Copy()));
            Check(copy.steps[0].lesson.tr == "Right is right." && !TrainingJson.Write(Question("q")).Contains("lesson"));
            copy.steps[0].lesson.en = new string('x', TrainingLimits.MaximumText + 1);
            Reject(() => TrainingValidation.Training(copy, nursing, null));
        });
    }
}
