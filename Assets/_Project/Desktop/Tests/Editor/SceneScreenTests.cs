#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;
using WorkplaceStudio.Desktop;

namespace WorkplaceStudio.Tests
{
    // The scene screen (spec 2026-12-13-scene-screen-design.md): in Preview the scene fills the window and a small
    // control bar (the hap) sits over it; the Editor keeps its panels.
    public sealed partial class StudioShellTests
    {
        SceneEntry openedScene;

        [Test] public void ShortcutsIgnoreKeysWhileTyping()
        {
            Assert.That(ShortcutGuard.Allows(null), Is.True);
            Assert.That(ShortcutGuard.Allows(new Button()), Is.True);
            var field = new TextField();
            Assert.That(ShortcutGuard.Allows(field), Is.False);
            Assert.That(ShortcutGuard.Allows(field.Q(className: TextField.inputUssClassName)), Is.False);
        }

        [UnityTest] public IEnumerator PreviewFillsTheWindowAndEditorBringsThePanelsBack()
        {
            yield return new EnterPlayMode();
            yield return PreviewFillsTheWindowAndEditorBringsThePanelsBackInPlayMode();
        }

        IEnumerator PreviewFillsTheWindowAndEditorBringsThePanelsBackInPlayMode()
        {
            yield return OpenScene();
            var bars = new[] { "studio-topbar", "toolbar", "statusbar" };
            foreach (var bar in bars) Assert.That(UiTestHelpers.IsShown(ui.Q(className: bar)), Is.False, bar + " shows in Preview.");
            var stage = ui.Q(className: "stage");
            var window = testWindow.rootVisualElement.worldBound;
            Assert.That(stage.worldBound.yMin, Is.EqualTo(window.yMin).Within(1f), "The scene does not reach the top.");
            Assert.That(stage.worldBound.yMax, Is.EqualTo(window.yMax).Within(1f), "The scene does not reach the bottom.");
            Assert.That(host.Navigation.View.rect.y, Is.EqualTo(0f).Within(.01f));
            Assert.That(host.Navigation.View.rect.height, Is.EqualTo(1f).Within(.01f));
            var hap = ui.Q(className: "scene-hap");
            Assert.That(hap.Query<Button>(className: "hap-button").ToList().Where(UiTestHelpers.IsShown).Select(b => b.text),
                Is.EqualTo(new[] { "Overview", "Training", "Editor", "⋯", "Home" }));

            Press(ui.Q<Button>("hap-editor"));
            yield return Settle();
            foreach (var part in new[] { "studio-topbar", "toolbar", "sidebar", "inspector", "statusbar" })
                Assert.That(UiTestHelpers.IsShown(ui.Q(className: part)), Is.True, part + " is missing in the Editor.");
            Assert.That(UiTestHelpers.IsShown(hap), Is.False, "The hap shows in the Editor.");

            Press(Visible("Preview"));
            yield return Settle();
            foreach (var bar in bars) Assert.That(UiTestHelpers.IsShown(ui.Q(className: bar)), Is.False, bar + " came back in Preview.");
            Assert.That(UiTestHelpers.IsShown(hap), Is.True, "The hap did not come back in Preview.");
        }

        [UnityTest] public IEnumerator HapHidesWhileAJobRunsAndComesBack()
        {
            yield return new EnterPlayMode();
            yield return HapHidesWhileAJobRunsAndComesBackInPlayMode();
        }

        IEnumerator HapHidesWhileAJobRunsAndComesBackInPlayMode()
        {
            yield return OpenScene();
            var room = NursingRoom();
            var hap = ui.Q(className: "scene-hap");

            Press(ui.Q<Button>("hap-training"));
            yield return null;
            yield return ChooseMenuRow(room.bedTrainings[0].title, after: "Training");
            yield return Until(() => !UiTestHelpers.IsShown(hap), 5f, () => "The hap stays during the training.");
            yield return Until(() => Visible("Leave training") != null, 5f, () => "The training did not start.");
            Press(Visible("Leave training"));
            yield return Until(() => UiTestHelpers.IsShown(hap), 5f, () => "The hap did not come back after the training.");

            Press(ui.Q<Button>("hap-training"));
            yield return null;
            yield return ChooseMenuRow(room.bedExams[0].title, after: "Exam");
            yield return Until(() => !UiTestHelpers.IsShown(hap), 5f, () => "The hap stays during the exam.");
            yield return Until(() => Visible("Finish exam") != null, 5f, () => "The exam did not start.");
            Press(Visible("Finish exam"));
            yield return Settle();
            var ok = Visible("OK");
            if (ok != null) Press(ok);
            yield return Until(() => UiTestHelpers.IsShown(hap), 5f, () => "The hap did not come back after the exam.");
        }

        [UnityTest] public IEnumerator HapSlidesAwayFromPikoChatAndComesBack()
        {
            yield return new EnterPlayMode();
            yield return HapSlidesAwayFromPikoChatAndComesBackInPlayMode();
        }

        // Piko's code is not changed: the test opens the chat panel by its style, as Piko itself does.
        IEnumerator HapSlidesAwayFromPikoChatAndComesBackInPlayMode()
        {
            yield return OpenScene();
            var chat = ui.Q(className: "piko-chat-panel");
            Assert.That(chat, Is.Not.Null, "Piko has no chat panel in the scene.");
            var hap = ui.Q(className: "scene-hap");
            yield return Settle();
            var centred = hap.worldBound;
            chat.style.display = DisplayStyle.Flex;
            yield return Settle(.05f);
            Assert.That(centred.Overlaps(chat.worldBound), Is.True, $"The chat {chat.worldBound} does not reach the centred hap {centred}.");
            yield return Until(() => !hap.worldBound.Overlaps(chat.worldBound) && hap.worldBound.center.x < centred.center.x - 1, 3f,
                () => $"hap {hap.worldBound}, chat {chat.worldBound}");
            chat.style.display = DisplayStyle.None;
            yield return Until(() => Mathf.Abs(hap.worldBound.center.x - centred.center.x) <= 2, 3f,
                () => $"hap {hap.worldBound}, centred {centred}");
        }

        [UnityTest] public IEnumerator SceneTitleAndHelpFadeAfterFourSeconds()
        {
            yield return new EnterPlayMode();
            yield return SceneTitleAndHelpFadeAfterFourSecondsInPlayMode();
        }

        IEnumerator SceneTitleAndHelpFadeAfterFourSecondsInPlayMode()
        {
            yield return OpenScene();
            float entered = Time.realtimeSinceStartup;
            var title = ui.Q<Label>(className: "scene-title");
            var help = ui.Q<Label>(className: "scene-help");
            Assert.That(title.text, Is.EqualTo(openedScene.Title));
            Assert.That(help.text, Does.Contain("WASD"));
            Assert.That(title.ClassListContains("fading-label--shown"), Is.True, "The title does not show on entering.");
            Assert.That(help.ClassListContains("fading-label--shown"), Is.True, "The controls do not show on entering.");
            yield return Settle();
            foreach (var old in new[] { "stage-help", "equipment-badge" })
                Assert.That(UiTestHelpers.IsShown(ui.Q(className: old)), Is.False, old + " shows in Preview.");

            // Still there after three seconds, gone by four and a half.
            yield return Settle(3f - (Time.realtimeSinceStartup - entered));
            Assert.That(title.ClassListContains("fading-label--shown") && help.ClassListContains("fading-label--shown"), Is.True,
                "The title or the controls went before four seconds.");
            yield return Until(() => !title.ClassListContains("fading-label--shown") && !help.ClassListContains("fading-label--shown"),
                4.5f - (Time.realtimeSinceStartup - entered), () => "The title or the controls still show after 4.5 s.");

            Press(ui.Q<Button>("hap-more"));
            yield return null;
            yield return ChooseMenuRow("Controls");
            Assert.That(help.ClassListContains("fading-label--shown"), Is.True, "Controls did not show the controls again.");
        }

        // Opens the team's nursing room, or (with `change`) a copy of it changed by `change` and saved as "Scene copy",
        // and waits until the scene shows with its control bar.
        IEnumerator OpenScene(Action<TrainingProject> change = null)
        {
            yield return LoadStudio(change == null ? null : (Action<string>)(projects =>
            {
                var copy = NursingRoom();
                copy.title = "Scene copy";
                change(copy);
                ProjectStore.Save(Path.Combine(projects, "scene-copy"), copy,
                    LocalPaths.Resolve(Application.streamingAssetsPath, "WorkplaceStudio/" + copy.modelFile));
            }));
            Func<SceneEntry> find = change == null
                ? (Func<SceneEntry>)(() => host.Scenes.FirstOrDefault(e => e.Kind == SceneKind.Team && e.EnvironmentId == "nursing-skills-room"))
                : () => host.Scenes.FirstOrDefault(e => e.Folder != null && Path.GetFileName(e.Folder) == "scene-copy");
            yield return WaitUntil(() => find() != null && FogGone(), 120f, () => "The scene is not in the library.");
            openedScene = find();
            var entering = host.EnterScene(openedScene, EnterMode.Open);
            yield return Until(() => host.Navigation.Ready && UiTestHelpers.IsShown(ui.Q(className: "scene-hap")), 60f,
                () => "The scene did not open" + (entering.IsFaulted ? ": " + entering.Exception : "."));
            // The styles that follow the layout change (the hidden bars) resolve on the next passes.
            yield return Settle();
        }

        static TrainingProject NursingRoom() => TrainingJson.Clone(TrainingJson.Read<Catalogue>(Resources.Load<TextAsset>("DesktopCatalogue").text)
            .environments.First(e => e.environmentId == "nursing-skills-room"));

        // The first shown button with this text.
        Button Visible(string text) => ui.Query<Button>().ToList().FirstOrDefault(b => b.text == text && UiTestHelpers.IsShown(b));

        IEnumerator ChooseMenuRow(string text, string after = null)
        {
            yield return UiTestHelpers.ChooseMenuRow(ui, text, after);
            yield return Settle(.05f);
        }

        // The test window's panel lays out and resolves styles when it repaints.
        IEnumerator Settle(float seconds = .25f)
        {
            float until = Time.realtimeSinceStartup + seconds;
            do { testWindow.Repaint(); yield return null; } while (Time.realtimeSinceStartup < until);
        }

        IEnumerator Until(Func<bool> done, float seconds, Func<string> state = null)
        {
            float deadline = Time.realtimeSinceStartup + seconds;
            while (!done() && Time.realtimeSinceStartup < deadline) { testWindow.Repaint(); yield return null; }
            Assert.That(done(), Is.True, "Still waiting after " + seconds + " s." + (state != null ? " " + state() : ""));
        }
    }
}
#endif
