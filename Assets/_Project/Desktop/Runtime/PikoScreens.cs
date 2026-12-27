using System.Linq;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // What each screen shows and what its controls do, in plain words, for Piko: asked about a button ("what does
    // Create scene do?"), he explains it from this. English only: Piko answers in the learner's language.
    public sealed partial class DesktopBootstrap
    {
        const string HomeScreenText =
            "The home screen of Dryrun. A 3D scene moves slowly behind the page.\n" +
            "- 'Create scene' (big green button, left): makes a new training scene. The user describes a room or picks a 3D model or photos; Dryrun builds a walkable room and its information points from it. It opens the Create window.\n" +
            "- 'Continue' (next to Create scene): opens the scene the user had open last, where they left off.\n" +
            "- 'Recent scenes' (cards at the bottom): the last scenes opened; click a card to open that scene. A card shows its name and how many information points it has.\n" +
            "- 'All scenes' (last card) and 'Scenes' (top right): the library with every scene, to open, rename, copy or delete one.\n" +
            "- 'Create' (top right): the same as Create scene.\n" +
            "- '?' (top right): help and a short tour of the screen.\n" +
            "- The round settings button (top right, last): Settings, such as Piko's language, the theme and the graphics.\n" +
            "- Piko (bottom right, that is you): 'Chat' opens the written chat, the microphone button turns voice chat on or off.";

        const string SceneScreenText =
            "A training scene: a walkable 3D copy of a real room with information points (round markers) on its equipment and areas.\n" +
            "- Moving: right-click to capture the mouse and walk with WASD (Shift is faster); Esc releases the mouse. Click a point marker to open its card.\n" +
            "- Bottom bar: 'Points' shows or hides the point markers (key H). 'List' opens the list of areas, devices and points to jump to one. 'Overview' flies back to the view of the whole room. 'Training' starts a guided lesson or an exam made of steps in this room. 'Editor' switches to editing: add or move points, areas and lessons. '⋯' has Previous view, Spectator (fly freely), Full screen (F11) and Controls. 'Home' goes back to the home screen.\n" +
            "- A device point's card has 'Practice' (the device in its own training room, step by step with Piko's hints) and 'Exam' (the same task on your own; mistakes are counted).\n" +
            "- Piko (you) flies in the room. The ask bar bottom right: 'Chat' shows the written chat, the microphone button turns voice chat on or off, and the field takes a typed question (Enter).";

        const string PracticeScreenText =
            "A device training room (practice or exam). There are no side panels: everything is done with the equipment itself, as with a VR headset.\n" +
            "- Task list (see-through card, top right): the task, steps done out of all, and in practice each step with a tick when done. The current step is highlighted.\n" +
            "- Use the parts of the device by clicking them: keys, the door, a lever, the cuff, a tube. Click the hand-rub stand's dispenser to clean the hands. Practice opens with what the device is for, how it works and how to use it ('About this device' shows it again). Where the exam asks a question, practice explains the answer on a card at the bottom left with 'Continue'; in the exam the card there is the question.\n" +
            "- When the task is finished a card in the middle shows the result with 'Practise again', 'Take the exam' (or 'Try again' and 'Practise' after an exam) and 'Back to the scene'.\n" +
            "- '← Back to environment' (top left) leaves the training room.\n" +
            "- In practice Piko (you) flies to the part to use and says each hint; in an exam Piko stays quiet.";

        string DescribeScreen()
        {
            if (equipmentPractice != null)
                return PracticeScreenText + "\nNow: " + (practiceExam ? "exam" : "practice") + " · " + practiceGuide?.Title
                    + (practiceGuide != null && !practiceGuide.Completed && practiceGuide.CurrentStep < practiceGuide.Steps.Count && !practiceExam
                        ? " · current step: " + practiceGuide.Steps[practiceGuide.CurrentStep] : "")
                    + (practiceGuide != null && !practiceExam ? " · mistakes so far: " + practiceGuide.Mistakes
                        + (string.IsNullOrWhiteSpace(practiceGuide.Feedback) ? "" : " · last message: " + practiceGuide.Feedback) : "");
            if (project != null && workspace != null && workspace.resolvedStyle.display != UnityEngine.UIElements.DisplayStyle.None)
                return SceneScreenText + "\n" + PikoGeminiPayload.DescribeTraining(trainingRunner?.Trainings.Where(CanRun),
                    Running && !RunningExam ? trainingRunner.Training : null, trainingRunner?.Run, step => trainingRunner.Describe(step, TrainingLanguage),
                    Running && !RunningExam && trainingRunner.LastMistake.HasValue ? TrainingCards.MistakeText(TrainingLanguage, false, trainingRunner.LastMistake.Value.Code) : null, TrainingLanguage);
            return HomeScreenText;
        }
    }
}
