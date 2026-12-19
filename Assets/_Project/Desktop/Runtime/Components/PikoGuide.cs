using System;
using System.Linq;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // Piko in every training: in Training mode Piko says each step as it starts, and has the next one's speech made in
    // the background so it plays at once. In an exam Piko says nothing. It follows the runner's events only, so it works
    // in any scene that has a training.
    public sealed class PikoGuide : ISceneComponent
    {
        // Some hints name their speaker on the card ("Piko · Pull the T-handle"); Piko does not say its own name.
        const string Speaker = "Piko · ";
        readonly TrainingRunner runner;
        readonly Func<PikoLanguage> language;
        readonly Action<string> speak, prepare;
        TrainingRun run;
        TrainingStep spoken;

        // speak(null) stops Piko; prepare makes a sentence ready without saying it.
        public PikoGuide(TrainingRunner runner, Func<PikoLanguage> language, Action<string> speak, Action<string> prepare)
        {
            this.runner = runner ?? throw new ArgumentNullException(nameof(runner));
            this.language = language; this.speak = speak; this.prepare = prepare;
        }

        public void Attach(SceneContext context) { runner.Started += Begin; runner.Ended += End; }
        public void Detach() { runner.Started -= Begin; runner.Ended -= End; Release(); }

        // Also for Again: the runner replaces the run without Ended.
        void Begin(TrainingRun started)
        {
            Release();
            if (runner.Mode != TrainingMode.Training) return;
            run = started;
            run.StepStarted += Say;
            run.RunFinished += End;
            Say(run.Current);
        }

        void End(TrainingRun ended) => Release();

        void Release()
        {
            if (run != null) { run.StepStarted -= Say; run.RunFinished -= End; }
            run = null;
            if (spoken == null) return;
            spoken = null;
            speak(null);
        }

        void Say(TrainingStep step)
        {
            // An unordered run starts its current step again after a later one is done out of turn.
            if (step == null || step == spoken) return;
            spoken = step;
            speak(Words(step));
            var next = runner.Training.steps.SkipWhile(s => s != step).Skip(1).FirstOrDefault(s => !runner.IsDone(s));
            if (next != null) prepare(Words(next));
        }

        // What the step card says: the step, then its hint.
        string Words(TrainingStep step)
        {
            var words = runner.Describe(step, language()).Replace(" · ", " ");
            var hint = step.hint?.In(language()) ?? "";
            if (hint.StartsWith(Speaker, StringComparison.Ordinal)) hint = hint.Substring(Speaker.Length);
            if (hint.Length == 0 || words.Length == 0) return words + hint;
            return words + (char.IsPunctuation(words[words.Length - 1]) ? " " : ". ") + hint;
        }
    }
}
