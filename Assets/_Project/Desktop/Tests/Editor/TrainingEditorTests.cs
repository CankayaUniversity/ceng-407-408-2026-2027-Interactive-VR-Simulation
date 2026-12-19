#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;
using WorkplaceStudio.Desktop;
using Object = UnityEngine.Object;

namespace WorkplaceStudio.Tests
{
    public sealed class TrainingEditorTests
    {
        const string TestKey = "test-key-123";

        sealed class HostStub : ITrainingEditorHost
        {
            public VisualElement Host { get; set; }
            public PikoLanguage Language { get; set; } = PikoLanguage.English;
            public int ChangedCount;
            public bool Dirty;
            public readonly List<string> Messages = new List<string>();
            public void Message(string text) => Messages.Add(text);
            public void Confirm(string title, string text, Action accepted) => accepted();
            public void Changed() { ChangedCount++; Dirty = true; }
            public void DropDown(GenericDropdownMenu menu, VisualElement anchor) { }
        }

        sealed class StubHandler : HttpMessageHandler
        {
            public readonly Queue<HttpResponseMessage> Replies = new Queue<HttpResponseMessage>();
            public readonly List<string> Urls = new List<string>(), Keys = new List<string>();
            public TaskCompletionSource<bool> Gate;

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                Urls.Add(request.RequestUri.ToString());
                Keys.Add(request.Headers.TryGetValues("x-goog-api-key", out var values) ? string.Join(",", values) : null);
                if (Gate != null) using (token.Register(() => Gate.TrySetCanceled())) await Gate.Task;
                return Replies.Dequeue();
            }
        }

        InputGateTestWindow window;
        VisualElement ui;
        GameObject root;
        SceneSession session;

        [SetUp] public void SetUp()
        {
            window = ScriptableObject.CreateInstance<InputGateTestWindow>();
            window.ShowUtility();
            window.position = new Rect(50, 50, 1200, 800);
            ui = window.rootVisualElement;
        }

        [TearDown] public void TearDown()
        {
            session?.Dispose(); session = null;
            if (root != null) Object.DestroyImmediate(root);
            root = null;
            if (window != null) window.Close();
            window = null;
        }

        (TrainingProject Project, HostStub Host, TrainingEditor Editor) OpenEditor(
            Func<string, CancellationToken, Task<string>> generate = null,
            Func<bool> hasKey = null,
            bool emptyTrainings = false)
        {
            root = new GameObject("TrainingEditor test root");
            new GameObject("NR_Bed").transform.SetParent(root.transform);
            var project = new TrainingProject
            {
                id = "test", title = "Test room", environmentId = "test-env",
                equipment = new List<EquipmentDefinition>
                {
                    new EquipmentDefinition { id = "bed-01", kind = "bed", title = "Adjustable patient bed", nodeName = "NR_Bed" }
                },
                editor = new EditorDocument
                {
                    environmentId = "test-env", modelUrl = "/test.glb",
                    hotspots = new List<Hotspot>
                    {
                        new Hotspot { id = "spot-1", title = "Bed controls", position = new[] { 0f, 1f, 0f } },
                        new Hotspot { id = "spot-2", title = "Monitor", position = new[] { 1f, 1f, 0f } }
                    }
                }
            };
            if (!emptyTrainings)
            {
                project.defaultTrainingId = "t1";
                project.trainings.Add(new Training
                {
                    id = "t1",
                    title = new LocalText { en = "Sit up" },
                    ordered = true,
                    steps = new List<TrainingStep>
                    {
                        new TrainingStep { id = "s1", kind = StepKinds.Device, target = "bed-01", action = BedTask.Backrest, value = 30, exam = false }
                    }
                });
            }
            var host = new HostStub { Host = ui };
            var editor = new TrainingEditor(host, null, generate ?? ((_, __) => Task.FromResult("{}")), hasKey ?? (() => true));
            session = SceneSession.Open(new SceneContext { Scene = new LoadedScene(root, new Bounds()), Project = project }, new ISceneComponent[] { editor });
            editor.Open(ui);
            return (project, host, editor);
        }

        static void Press(Button button)
        {
            Assert.That(button, Is.Not.Null);
            button.Focus();
            using (var evt = NavigationSubmitEvent.GetPooled()) button.SendEvent(evt);
        }

        static Button FindButton(VisualElement scope, string text) =>
            scope.Query<Button>().ToList().FirstOrDefault(b => b.text == text);

        static HttpResponseMessage Reply(HttpStatusCode status, string body) =>
            new HttpResponseMessage(status) { Content = new StringContent(body) };

        static HttpResponseMessage Ok(string text) =>
            Reply(HttpStatusCode.OK, "{\"candidates\":[{\"content\":{\"parts\":[{\"text\":" + "\"" + text.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"" + "}]}}]}");

        static HttpResponseMessage Busy() =>
            Reply(HttpStatusCode.ServiceUnavailable, "{\"error\":{\"message\":\"overloaded\"}}");

        [UnityTest] public IEnumerator DraftShowsStepLeftOutNoteAboveTheSteps()
        {
            const string draftJson = "{\"title\":\"Care\",\"ordered\":true,\"steps\":[{\"kind\":\"say\",\"text\":\"Wash hands\"},{\"kind\":\"device\",\"target\":\"no-such-device\",\"action\":\"power\",\"value\":1}]}";
            OpenEditor(async (_, __) => { await Task.Yield(); return draftJson; });
            ui.Q<TextField>(className: "training-editor-request-input").value = "Wash hands";
            Press(ui.Q<Button>("training-draft-btn"));
            for (var end = DateTime.UtcNow.AddSeconds(5); ui.Q(className: "training-editor--draft") == null && DateTime.UtcNow < end;)
                yield return null;

            var note = ui.Q(className: "training-editor-draft-note");
            Assert.That(note, Is.Not.Null, "a dropped step must be reported");
            Assert.That(ui.Q<Label>(className: "training-editor-draft-note-text").text, Does.Contain("Step 2 left out"));
            var siblings = note.parent.Children().ToList();
            Assert.That(siblings.IndexOf(note), Is.LessThan(siblings.FindIndex(c => c.ClassListContains("training-editor-steps"))), "the note sits above the steps, not below the fold");
        }

        [UnityTest] public IEnumerator NothingSavedBeforeAccept()
        {
            const string draftJson = "{\"title\":\"Care\",\"ordered\":true,\"steps\":[{\"kind\":\"say\",\"text\":\"Wash hands\"},{\"kind\":\"device\",\"target\":\"bed-01\",\"action\":\"backrest\",\"value\":45,\"exam\":true}]}";
            var (project, host, _) = OpenEditor(async (_, __) => { await Task.Yield(); return draftJson; });
            var beforeJson = TrainingJson.Write(project);

            ui.Q<TextField>(className: "training-editor-request-input").value = "Wash hands and sit the patient up";
            Press(ui.Q<Button>("training-draft-btn"));

            for (var end = DateTime.UtcNow.AddSeconds(5); ui.Q(className: "training-editor--draft") == null && DateTime.UtcNow < end;)
                yield return null;

            Assert.That(ui.Q(className: "training-editor--draft"), Is.Not.Null);
            Assert.That(TrainingJson.Write(project), Is.EqualTo(beforeJson));
            Assert.That(host.Dirty, Is.False);
            Assert.That(host.ChangedCount, Is.Zero);

            Press(FindButton(ui, "Discard"));
            Assert.That(ui.Q(className: "training-editor--draft"), Is.Null);
            Assert.That(TrainingJson.Write(project), Is.EqualTo(beforeJson));
            Assert.That(host.Dirty, Is.False);
            Assert.That(host.ChangedCount, Is.Zero);

            // Accepting replaces steps and marks the project changed.
            Press(ui.Q<Button>("training-draft-btn"));
            for (var end = DateTime.UtcNow.AddSeconds(5); ui.Q(className: "training-editor--draft") == null && DateTime.UtcNow < end;)
                yield return null;
            Press(FindButton(ui, "Replace steps"));
            Assert.That(ui.Q(className: "training-editor--draft"), Is.Null);
            Assert.That(project.trainings[0].steps.Count, Is.EqualTo(2));
            Assert.That(project.trainings[0].steps[1].value, Is.EqualTo(45));
            Assert.That(host.Dirty, Is.True);
            Assert.That(host.ChangedCount, Is.EqualTo(1));

            // A tour or pack training stays out of project.trainings until the first accepted edit.
            session.Dispose(); session = null; Object.DestroyImmediate(root); root = null;
            var (tourProject, tourHost, tourEditor) = OpenEditor(emptyTrainings: true);
            Assert.That(tourEditor.TrainingId, Is.EqualTo(DefaultTraining.TourId));
            Assert.That(tourProject.trainings, Is.Empty);
            Press(ui.Q<Button>("step-exam"));
            Assert.That(tourProject.trainings.Count, Is.EqualTo(1));
            Assert.That(tourProject.trainings[0].steps[0].exam, Is.True);
            Assert.That(tourHost.Dirty, Is.True);
        }

        [Test] public void AddMoveRemoveAndExamSwitch()
        {
            var (project, host, editor) = OpenEditor();
            var training = project.trainings[0];

            // Open step 0 and try removing the sole step: refused and unchanged.
            Press(ui.Query<Button>(className: "training-editor-step-toggle").First());
            Assert.That(ui.Q(className: "training-editor-step--open"), Is.Not.Null);
            Press(FindButton(ui, "Remove"));
            Assert.That(training.steps.Count, Is.EqualTo(1));
            Assert.That(host.ChangedCount, Is.Zero);
            Assert.That(host.Messages.Any(m => m.Contains("only one")), Is.True);

            // Add a step after the open one, and verify it becomes the open step.
            editor.AddStep(StepKinds.Visit, "spot-1");
            training = project.trainings[0];
            Assert.That(training.steps.Count, Is.EqualTo(2));
            Assert.That(training.steps[1].kind, Is.EqualTo(StepKinds.Visit));
            Assert.That(training.steps[1].target, Is.EqualTo("spot-1"));
            Assert.That(host.ChangedCount, Is.EqualTo(1));
            var openRow = ui.Q(className: "training-editor-step--open");
            Assert.That(openRow.Q<Label>(className: "training-editor-step-num").text, Is.EqualTo("2"));

            // Move step 2 up to position 1, then back down.
            var rows = ui.Query(className: "training-editor-step").ToList();
            Press(rows[1].Q<Button>("step-move-up"));
            training = project.trainings[0];
            Assert.That(training.steps[0].kind, Is.EqualTo(StepKinds.Visit));
            Assert.That(training.steps[1].kind, Is.EqualTo(StepKinds.Device));

            rows = ui.Query(className: "training-editor-step").ToList();
            Press(rows[0].Q<Button>("step-move-down"));
            training = project.trainings[0];
            Assert.That(training.steps[0].kind, Is.EqualTo(StepKinds.Device));
            Assert.That(training.steps[1].kind, Is.EqualTo(StepKinds.Visit));

            // Toggle Exam switch on step 0.
            Assert.That(training.steps[0].exam, Is.False);
            Press(ui.Query<Button>(name: "step-exam").First());
            training = project.trainings[0];
            Assert.That(training.steps[0].exam, Is.True);

            // Collapse and reopen step 1, then remove it.
            Press(ui.Query<Button>(className: "training-editor-step-toggle").AtIndex(1));
            Assert.That(ui.Q(className: "training-editor-step--open"), Is.Null);
            Press(ui.Query<Button>(className: "training-editor-step-toggle").AtIndex(1));
            Assert.That(ui.Q(className: "training-editor-step--open"), Is.Not.Null);
            Press(FindButton(ui, "Remove"));
            training = project.trainings[0];
            Assert.That(training.steps.Count, Is.EqualTo(1));
            Assert.That(training.steps[0].kind, Is.EqualTo(StepKinds.Device));
            TrainingValidation.Training(training, project, session.Context.Catalogue);
        }

        [Test] public void DisabledWithoutKeyAndQuestionChoicesEdit()
        {
            var (project, _, editor) = OpenEditor(hasKey: () => false);
            var draftBtn = ui.Q<Button>("training-draft-btn");
            Assert.That(draftBtn.enabledSelf, Is.False);
            Assert.That(ui.Q<Label>(className: "training-editor-request-hint").text,
                Is.EqualTo("Piko needs a Gemini API key. Add it in Settings."));

            editor.AddStep(StepKinds.Question, null);
            var q = project.trainings[0].steps[1].question;
            Assert.That(q.choices.Count, Is.EqualTo(2));
            Assert.That(q.answer, Is.Zero);
            Press(FindButton(ui, "+ Add a choice"));
            Assert.That(project.trainings[0].steps[1].question.choices.Count, Is.EqualTo(3));
            Press(ui.Q<Button>("step-choice-radio-2"));
            Assert.That(project.trainings[0].steps[1].question.answer, Is.EqualTo(2));
            TrainingValidation.Training(project.trainings[0], project, session.Context.Catalogue);
        }

        [UnityTest] public IEnumerator PikoStillRetriesThroughClient()
        {
            var handler = new StubHandler();
            handler.Replies.Enqueue(Busy());
            handler.Replies.Enqueue(Ok("{\"title\":\"Bed\",\"ordered\":true,\"steps\":[{\"kind\":\"device\",\"target\":\"bed-01\",\"action\":\"backrest\",\"value\":60}]}"));
            var notices = new List<string>();
            var client = new GeminiClient(() => new PikoAiConfig { apiKey = TestKey }, () => PikoLanguage.English, notices.Add, handler);
            var started = DateTime.UtcNow;

            OpenEditor((json, token) => client.Generate(json, token));
            ui.Q<TextField>(className: "training-editor-request-input").value = "Set backrest to 60";
            Press(ui.Q<Button>("training-draft-btn"));

            for (var end = DateTime.UtcNow.AddSeconds(20); ui.Q(className: "training-editor--draft") == null && DateTime.UtcNow < end;)
                yield return null;

            Assert.That(ui.Q(className: "training-editor--draft"), Is.Not.Null);
            Assert.That(handler.Urls.Count, Is.EqualTo(2));
            Assert.That(handler.Keys, Is.EqualTo(new[] { TestKey, TestKey }));
            Assert.That((DateTime.UtcNow - started).TotalMilliseconds, Is.GreaterThanOrEqualTo(1250));
            Assert.That(notices, Is.EqualTo(new[] { PikoText.Format(PikoLanguage.English, "retrying", 503) }));
        }

        [UnityTest] public IEnumerator SecondRequestWhileOneRunsIsRefused()
        {
            var handler = new StubHandler { Gate = new TaskCompletionSource<bool>() };
            handler.Replies.Enqueue(Ok("{\"title\":\"First\",\"ordered\":true,\"steps\":[{\"kind\":\"say\",\"text\":\"Step 1\"}]}"));
            handler.Replies.Enqueue(Ok("{\"title\":\"Second\",\"ordered\":true,\"steps\":[{\"kind\":\"say\",\"text\":\"Step 2\"}]}"));
            var client = new GeminiClient(() => new PikoAiConfig { apiKey = TestKey }, () => PikoLanguage.English, null, handler);

            OpenEditor((json, token) => client.Generate(json, token));
            ui.Q<TextField>(className: "training-editor-request-input").value = "One step";
            Press(ui.Q<Button>("training-draft-btn"));

            for (var end = DateTime.UtcNow.AddSeconds(5); handler.Urls.Count < 1 && DateTime.UtcNow < end;)
                yield return null;

            var draftBtn = ui.Q<Button>("training-draft-btn");
            Assert.That(draftBtn.text, Is.EqualTo("Drafting…"));
            Assert.That(draftBtn.enabledSelf, Is.False);
            Assert.That(ui.Q<Button>("training-draft-cancel"), Is.Not.Null);
            Assert.That(client.Busy, Is.True);
            Assert.Throws<InvalidOperationException>(() => client.Generate("{}", CancellationToken.None));
            Assert.That(handler.Urls.Count, Is.EqualTo(1));

            handler.Gate.SetResult(true);
            for (var end = DateTime.UtcNow.AddSeconds(10); ui.Q(className: "training-editor--draft") == null && DateTime.UtcNow < end;)
                yield return null;

            Assert.That(client.Busy, Is.False);
            Press(FindButton(ui, "Discard"));
            Assert.That(ui.Q<Button>("training-draft-btn").enabledSelf, Is.True);
        }
    }
}
#endif
