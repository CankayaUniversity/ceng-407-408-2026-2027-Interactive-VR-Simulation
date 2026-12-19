using System;
using System.Collections.Generic;
using System.Linq;
using WorkplaceStudio.Core;

static partial class Program
{
    sealed class LateRules : IStepRules
    {
        public int Resets;
        public string Check(TrainingStep current, string equipmentKind, string action, int value, IReadOnlyDictionary<string, double> signals) => "late";
        public void Reset() => Resets++;
    }

    static TrainingStep DeviceStep(string target, string action, int value = 0, bool exam = false) =>
        new TrainingStep { id = Guid.NewGuid().ToString("N"), kind = StepKinds.Device, target = target, action = action, value = value, exam = exam };

    static TrainingRun NewRun(Training training, TrainingMode mode = TrainingMode.Training, IStepRules rules = null)
    {
        var run = new TrainingRun(training, mode, id => "kind", rules);
        run.Start();
        return run;
    }

    static void Act(TrainingRun run, string target, string action, int value = 0) =>
        run.DeviceActed(target, action, value, id => null, new Dictionary<string, double>());

    static void TrainingRunTests()
    {
        Test("OrderedEarlyAndDone", () =>
        {
            var training = new Training { id = "t", ordered = true, steps = new List<TrainingStep> { DeviceStep("a", "one"), DeviceStep("b", "two"), DeviceStep("c", "three") } };
            var run = NewRun(training);
            var codes = new List<string>();
            run.Mistake += (step, code) => codes.Add(code);
            Act(run, "b", "two");
            Check(codes.SequenceEqual(new[] { "early" }) && run.Mistakes == 1 && run.Current == training.steps[0]);
            Act(run, "a", "one");
            Check(run.Current == training.steps[1]);
            Act(run, "a", "one");
            Check(codes.SequenceEqual(new[] { "early", "done" }) && run.Mistakes == 2);
            Act(run, "b", "nothing");
            Check(codes.Last() == "wrong" && run.Mistakes == 3);
            Act(run, "b", "two"); Act(run, "c", "three");
            Check(run.Finished && run.Current == null && !run.Passed);
        });
        Test("UnorderedAnyOrder", () =>
        {
            var training = new Training { id = "t", ordered = false, steps = new List<TrainingStep> { DeviceStep("a", "one"), DeviceStep("b", "two", 5) } };
            var run = NewRun(training);
            Act(run, "b", "two", 4);
            Check(!run.Finished);
            Act(run, "b", "two", 5);
            Check(run.Current == training.steps[0]);
            Act(run, "a", "one");
            Check(run.Finished && run.Mistakes == 0 && run.Passed);
        });
        Test("ExamScoresOnlyMarked", () =>
        {
            var training = new Training { id = "t", ordered = true, steps = new List<TrainingStep> { DeviceStep("a", "one"), DeviceStep("b", "two"), DeviceStep("c", "three", exam: true) } };
            var run = NewRun(training, TrainingMode.Exam);
            Check(!run.HintsShown && run.Scored == 1);
            Act(run, "a", "bad");
            Check(run.Mistakes == 0);
            Act(run, "a", "one"); Act(run, "b", "two");
            Act(run, "c", "bad");
            Check(run.Mistakes == 1 && run.Correct == 0);
            Act(run, "c", "three");
            Check(run.Finished && run.Correct == 1 && run.Scored == 1);
        });
        Test("ExamNeedsExamSteps", () =>
        {
            var training = new Training { id = "t", steps = new List<TrainingStep> { DeviceStep("a", "one") } };
            Check(!TrainingRun.HasExamSteps(training));
            Reject(() => new TrainingRun(training, TrainingMode.Exam, id => "kind", null).Start());
        });
        Test("QuestionTrainingVsExam", () =>
        {
            Training Ask() => new Training
            {
                id = "t", ordered = true, steps = new List<TrainingStep> { new TrainingStep
                {
                    id = "q", kind = StepKinds.Question, exam = true,
                    question = new StepQuestion { prompt = new LocalText { en = "?" }, choices = new List<LocalText> { new LocalText { en = "a" }, new LocalText { en = "b" } }, answer = 1 }
                } }
            };
            var training = NewRun(Ask());
            training.Answer(0);
            Check(training.Current != null && training.Mistakes == 1 && training.HintsShown);
            training.Answer(1);
            Check(training.Finished);
            var exam = NewRun(Ask(), TrainingMode.Exam);
            exam.Answer(0);
            Check(exam.Finished && exam.Mistakes == 1 && exam.Correct == 0);
        });
        Test("PackRuleCountsMistake", () =>
        {
            var rules = new LateRules();
            var training = new Training { id = "t", ordered = true, steps = new List<TrainingStep> { DeviceStep("a", "one") } };
            var run = NewRun(training, TrainingMode.Training, rules);
            string code = null;
            run.Mistake += (step, c) => code = c;
            Act(run, "a", "one");
            Check(rules.Resets == 1 && code == "late" && run.Mistakes == 1 && run.Finished);
        });
        Test("PassAgainstAllowed", () =>
        {
            Training Make() => new Training { id = "t", ordered = true, allowedMistakes = 2, steps = new List<TrainingStep> { DeviceStep("a", "one") } };
            var run = NewRun(Make());
            Act(run, "a", "x"); Act(run, "a", "x");
            Check(run.Mistakes == 2 && run.Passed);
            Act(run, "a", "x");
            Check(run.Mistakes == 3 && !run.Passed);
        });
        Test("SayAndVisitSteps", () =>
        {
            var training = new Training { id = "t", ordered = true, steps = new List<TrainingStep> { new TrainingStep { id = "s", kind = StepKinds.Say }, VisitStep("p") } };
            var run = NewRun(training);
            run.Arrived("p");
            Check(run.Current == training.steps[0]);
            run.Next(); run.Arrived("other");
            Check(!run.Finished);
            run.Arrived("p");
            Check(run.Finished);
        });
        Test("OrderedAdjustingTowardTheValueIsNoMistake", () =>
        {
            var training = new Training { id = "t", ordered = true, steps = new List<TrainingStep> { DeviceStep("bed", "backrest", 60) } };
            var run = NewRun(training);
            Act(run, "bed", "backrest", 30);
            Act(run, "bed", "backrest", 45);
            Check(run.Mistakes == 0 && !run.Finished);
            Act(run, "bed", "backrest", 30);
            Check(run.Mistakes == 1, "Moving away from the value is a mistake.");
            Act(run, "bed", "backrest", 60);
            Check(run.Finished && run.Mistakes == 1);
        });
        Test("RefusedJudgesOrderedRunsOnly", () =>
        {
            var training = new Training { id = "t", ordered = true, steps = new List<TrainingStep> { DeviceStep("a", "one"), DeviceStep("a", "two") } };
            var run = NewRun(training);
            var codes = new List<string>();
            run.Mistake += (step, code) => codes.Add(code);
            run.Refused("a", "two");
            run.Refused("a", "one");
            Check(codes.SequenceEqual(new[] { "wrong", "early" }) && run.Mistakes == 2 && run.Current == training.steps[0]);
            Act(run, "a", "one");
            run.Refused("a", "one");
            Check(codes.Last() == "done" && run.Mistakes == 2 && run.Current == training.steps[1]);
            var loose = NewRun(new Training { id = "u", steps = new List<TrainingStep> { DeviceStep("a", "one") } });
            loose.Refused("a", "two");
            Check(loose.Mistakes == 0);
        });
    }
}
