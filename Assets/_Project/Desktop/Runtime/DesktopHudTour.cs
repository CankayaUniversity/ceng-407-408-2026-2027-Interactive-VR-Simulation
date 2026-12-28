using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;
using Pose = WorkplaceStudio.Core.Pose;

namespace WorkplaceStudio.Desktop
{
    // Developer aid: "Dryrun.exe --hud-tour <folder>" walks through the main screens
    // (home, nursing room, a hotspot, the pump training room, the editor) and saves a
    // screenshot of each, so interface changes can be compared without clicking by hand.
    // "--hud-tour-only studio" stops after the Studio screens (desktop-tools/Run-HudTour.ps1 -Only studio);
    // "--hud-tour-only thumbnails" puts each team scene behind the home screen and copies its strip picture
    // into the folder (the pictures in Resources/StudioThumbnails come from here).
    // "--hud-tour-only scene" walks the scene screen in the team's nursing room and in a copy of Pist 27
    // (desktop-tools/Run-HudTour.ps1 -Only scene).
    // "--hud-tour-only cockpit" flies the takeoff training and then the exam in Pist 27's cockpit (v2)
    // (desktop-tools/Run-HudTour.ps1 -Only cockpit).
    // "--hud-tour-only library" exports the cockpit and the nursing-room bed to the shared library
    // (desktop-tools/Run-HudTour.ps1 -Only library).
    // "--hud-tour-only device-thumbnails" renders the eight built-in devices to <folder>/<kind>.png
    // (desktop-tools/Run-HudTour.ps1 -Only device-thumbnails).
    // "--hud-tour-only splat --splat-project <folder>" opens a splat project, puts the infusion pump on the floor and
    // takes the start view, two views from the sides and one looking back, with the frame times of each
    // (desktop-tools/Run-HudTour.ps1 -Only splat -SplatProject <folder>).
    public sealed partial class DesktopBootstrap
    {
        static string HudTourFolder()
        {
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "--hud-tour");
            return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
        }

        static string HudTourOnly()
        {
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "--hud-tour-only");
            return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
        }

        void StartHudTourIfRequested()
        {
            var folder = HudTourFolder();
            if (folder != null) StartCoroutine(HudTour(Path.GetFullPath(folder)));
            StartSceneTourIfRequested();
        }

        sealed class WaitingHandler : System.Net.Http.HttpMessageHandler
        {
            protected override async Task<System.Net.Http.HttpResponseMessage> SendAsync(System.Net.Http.HttpRequestMessage request, System.Threading.CancellationToken token)
            {
                await Task.Delay(-1, token);
                return null;
            }
        }

        IEnumerator ThumbnailTour(string folder, Func<float, Func<bool>, IEnumerator> wait)
        {
            yield return wait(120f, () => !LoadRunning);
            foreach (var entry in scenes.Where(s => !s.IsUserScene).ToList())
            {
                var file = StudioPaths.TeamThumbnail(entry.EnvironmentId);
                // A fresh picture each run: the capture only happens when the file is missing.
                if (File.Exists(file)) File.Delete(file);
                var shown = ShowBackdrop(entry);
                yield return wait(120f, () => shown.IsCompleted);
                yield return wait(30f, () => File.Exists(file));
                if (File.Exists(file)) File.Copy(file, Path.Combine(folder, entry.EnvironmentId + ".jpg"), true);
                else Debug.LogWarning("HUD tour: no thumbnail for " + entry.EnvironmentId);
            }
            File.WriteAllText(Path.Combine(folder, "done.txt"), DateTime.Now.ToString("s"));
        }

        // The scene screen (spec "Test ve doğrulama") in the team's nursing room and in Pist 27, a scene made from a
        // photo: just after entering (the name and the help), the first point's card in the list's order, the overview
        // (Pist 27's points gather into clusters), the list, Points off, and the Editor.
        IEnumerator SceneTour(string folder, Func<float, Func<bool>, IEnumerator> wait, Func<string, IEnumerator> shot)
        {
            yield return wait(120f, () => home.FogGone && backdrop != null && !LoadRunning);
            var stops = new[]
            {
                ("nursing", scenes.FirstOrDefault(s => !s.IsUserScene && s.EnvironmentId == "nursing-skills-room")),
                ("pist27", scenes.FirstOrDefault(s => s.IsUserScene && s.Folder != null
                    && Path.GetFileName(s.Folder).StartsWith("ai-pist-27", StringComparison.Ordinal)))
            };
            foreach (var (name, entry) in stops)
            {
                if (entry == null) { Debug.LogWarning("HUD tour: no scene " + name); continue; }
                if (project != null) { GoHome(false); yield return wait(10f, () => home.Visible); }
                var opening = EnterScene(entry, EnterMode.Open);
                yield return wait(180f, () => opening.IsCompleted && project != null && navigation.Ready && !busy);
                if (project == null) { Debug.LogWarning("HUD tour: " + name + " did not open"); continue; }
                yield return wait(1f, null);
                yield return shot("scene-" + name + "-01-enter");

                var order = PointOrder.For(project.editor);
                if (order.Count > 0)
                {
                    if (drawer != null && !drawer.IsOpen) ToggleDrawer();
                    yield return wait(.5f, null);
                    var item = root.Query<Button>(className: "point-item").ToList().FirstOrDefault(b => b.text == "• " + order[0].title)
                        ?? root.Query<Button>(className: "tree-item").ToList().FirstOrDefault(b => b.text == order[0].title);
                    if (item != null)
                    {
                        // A navigation event goes to the focused element (the rest of the tour presses the same way).
                        item.Focus();
                        using (var evt = NavigationSubmitEvent.GetPooled()) item.SendEvent(evt);
                        yield return wait(8f, () => !navigation.Moving && sceneCard != null && sceneCard.Shown);
                        yield return wait(1f, null);
                        if (sceneCard.AsLabel) Debug.LogWarning("HUD tour: the first point's card has no room beside its point in " + name);
                        yield return shot("scene-" + name + "-02-card");
                        CloseCard();
                    }
                    else Debug.LogWarning("HUD tour: the list has no " + order[0].title);
                }
                else Debug.LogWarning("HUD tour: " + name + " has no points");

                ReturnToOverview();
                yield return wait(5f, () => !navigation.Moving);
                yield return wait(1f, null);
                yield return shot("scene-" + name + "-03-cluster");
                ToggleDrawer();
                yield return wait(.8f, null);
                yield return shot("scene-" + name + "-04-list");
                CloseDrawer();
                yield return wait(.4f, null);
                bool pointsOn = settings.showPoints;
                if (pointsOn) TogglePoints();
                yield return wait(.6f, null);
                yield return shot("scene-" + name + "-05-points-off");
                if (pointsOn) TogglePoints();
                SetMode(true);
                yield return wait(1.2f, null);
                yield return shot("scene-" + name + "-06-editor");
                SetMode(false);
                yield return wait(.5f, null);
            }
            File.WriteAllText(Path.Combine(folder, "done.txt"), DateTime.Now.ToString("s"));
        }

        // The takeoff training and the exam in the rebaked Pist 27 (folder ai-pist-27…-v2): the start card, the checklist
        // with a look at the panel, the run, the climb and the turn, the result, then the exam with a mistake, a few
        // steps and the rest at four times the speed. Every step is clicked through UseCockpitControl, the same path as
        // a click at the control's centre; a control that does not take its click is named in the log.
        IEnumerator CockpitTour(string folder, Func<float, Func<bool>, IEnumerator> wait, Func<string, IEnumerator> shot, Func<string, VisualElement, bool> press)
        {
            // The frame times are measured at the focused pace even when another window has the focus.
            bool touring = true, failed = false;
            IEnumerator KeepPace() { while (touring) { OnApplicationFocus(true); yield return new WaitForSecondsRealtime(1f); } }
            StartCoroutine(KeepPace());
            yield return wait(120f, () => home.FogGone && !LoadRunning);
            var entry = scenes.FirstOrDefault(s => s.IsUserScene && s.Folder != null
                && Path.GetFileName(s.Folder).StartsWith("ai-pist-27", StringComparison.Ordinal)
                && Path.GetFileName(s.Folder).EndsWith("-v2", StringComparison.Ordinal));
            if (entry == null) { Debug.LogWarning("HUD tour: no Pist 27 v2 scene in the library"); File.WriteAllText(Path.Combine(folder, "done.txt"), "no scene"); yield break; }
            var opening = EnterScene(entry, EnterMode.Open);
            yield return wait(180f, () => opening.IsCompleted && project != null && navigation.Ready && !busy && environment?.Cockpit != null);
            if (environment?.Cockpit == null) { Debug.LogWarning("HUD tour: the scene opened without a cockpit"); File.WriteAllText(Path.Combine(folder, "done.txt"), "no cockpit"); yield break; }
            yield return wait(1.5f, null);
            yield return shot("cockpit-01-card");

            // One step: the click, then the wait for the step to count (and for the control to stop moving).
            IEnumerator Do(int step)
            {
                var lesson = cockpitLesson;
                var control = CockpitChecklist.Steps[step].Control;
                // A person reads the card and the camera turns to the control (1 s) before the click.
                yield return wait(1.3f, null);
                yield return wait(6f, () => !cockpitLesson.Rig.IsMoving(control));
                if (!UseCockpitControl(control)) Debug.LogWarning("HUD tour: step " + (step + 1) + " " + control + " was not used (picked " + PickedAt(control) + ")");
                yield return wait(3f, () => lesson.Step > step);
                if (lesson.Step > step) yield break;
                // A click that does not advance is a defect, not something to step around: the tour fails loudly (no
                // done.txt, an error in the log) and the app quits, so a hidden control cannot pass for a working one.
                failed = true;
                Debug.LogError("HUD tour FAILED: step " + (step + 1) + " " + control + " did not advance by click (picked " + PickedAt(control) + "); no done.txt");
                File.WriteAllText(Path.Combine(folder, "failed.txt"), "step " + (step + 1) + " " + control + " (picked " + PickedAt(control) + ")");
                Time.timeScale = 1;
                touring = false;
                Application.Quit();
            }
            Func<string> finish = () => TrainingCards.Get(TrainingLanguage, "finish");

            // Training.
            if (!press(TrainingCards.Get(TrainingLanguage, "begin"), trainingStartCard)) { Debug.LogWarning("HUD tour: no start button"); File.WriteAllText(Path.Combine(folder, "done.txt"), "no start"); yield break; }
            yield return wait(3f, () => cockpitLesson != null);
            yield return wait(2f, null);
            // The dark panel before the master switch, then the first two steps.
            var rig = cockpitLesson.Rig;
            navigation.LookAt(rig.ControlBounds("MasterSwitch").center, new Vector2(.5f, .5f), .2f);
            yield return wait(1f, null);
            yield return shot("cockpit-01b-dark-panel");
            for (int step = 0; step < 2; step++)
            {
                yield return Do(step);
                if (failed) yield break;
            }
            // The third step: the ring on the fuel selector with the lever at LEFT, then the lever at BOTH.
            yield return wait(1.3f, null);
            yield return shot("cockpit-02a-fuel-before");
            yield return Do(2);
            if (failed) yield break;
            yield return wait(.1f, null);
            yield return shot("cockpit-02c-fuel-after");
            yield return wait(2.5f, null);
            yield return shot("cockpit-02-step3");
            // A look at the panel (the dials and the lights), then back to the checklist.
            navigation.LookAt(rig.ControlBounds("MasterSwitch").center, new Vector2(.5f, .5f), .2f);
            yield return wait(1f, null);
            yield return shot("cockpit-02b-gauges");
            // The other dials close up (a narrow view), one frame each.
            foreach (var dial in new[] { "Altimeter", "Tachometer", "VerticalSpeed", "VOR1", "ADF" })
            {
                if (!environment.Nodes.TryGetValue(dial, out var dialNode)) continue;
                var closeView = navigation.View;
                float wide = closeView.fieldOfView;
                navigation.LookAt(dialNode.position, new Vector2(.5f, .5f), .1f);
                yield return wait(.3f, null);
                closeView.fieldOfView = 22f;
                yield return wait(.1f, null);
                yield return shot("cockpit-02d-" + dial);
                closeView.fieldOfView = wide;
            }
            navigation.LookAt(rig.ControlBounds("MasterSwitch").center, new Vector2(.5f, .5f), .2f);
            yield return wait(.5f, null);
            for (int step = 3; step < 10; step++)
            {
                yield return Do(step);
                if (failed) yield break;
            }
            yield return Do(10);
            if (failed) yield break;
            yield return wait(5f, null);
            // Where the propeller disc is for the eye: the log says whether it is on and in front of the camera.
            var disc = cockpitLesson.Engine != null ? cockpitLesson.Engine.PropDisc : null;
            if (disc != null)
                Debug.Log("HUD tour: prop disc active=" + disc.gameObject.activeInHierarchy + " viewport=" + navigation.View.WorldToViewportPoint(disc.position)
                    + " scale=" + disc.lossyScale.x.ToString("0.00") + " rpm=" + cockpitLesson.Engine.Rpm.ToString("0"));
            yield return shot("cockpit-03-roll");
            yield return wait(30f, () => cockpitLesson.Flight.Sample.Knots >= 55);
            // The moment to pull: a look at the speed dial, where the needle stands between 50 and 60.
            if (environment.Nodes.TryGetValue("Airspeed", out var speedDial))
            {
                navigation.LookAt(speedDial.position, new Vector2(.5f, .5f), .1f);
                yield return wait(.2f, null);
                Debug.Log("HUD tour: airspeed " + cockpitLesson.Flight.Sample.Knots.ToString("0.0") + " kt at the dial shot");
                yield return shot("cockpit-03b-airspeed");
                // The same dial close up (a narrow view), to read the needle against the numerals.
                var view = navigation.View;
                float fov = view.fieldOfView;
                view.fieldOfView = 22f;
                yield return wait(.1f, null);
                yield return shot("cockpit-03c-airspeed-close");
                view.fieldOfView = fov;
            }
            yield return Do(11);
            if (failed) yield break;
            yield return wait(30f, () => cockpitLesson.Phase == CockpitPhase.Flying);
            yield return wait(40f, () => cockpitLesson.Flight.Sample.FlightSeconds >= 10);
            yield return shot("cockpit-04-climb");
            yield return wait(40f, () => cockpitLesson.Flight.Sample.FlightSeconds >= 32);
            yield return shot("cockpit-05-turn");
            yield return wait(60f, () => cockpitLesson.Phase == CockpitPhase.Result);
            yield return wait(2f, null);
            yield return shot("cockpit-06-result");
            if (cockpitLesson.Phase != CockpitPhase.Result) Debug.LogWarning("HUD tour: the training did not reach the result");
            press(finish(), trainingResultCard);
            yield return wait(3f, () => cockpitLesson == null);
            if (cockpitLesson != null) StopTraining();
            yield return wait(2f, null);

            // Exam: one wrong control, two steps, then the rest quickly.
            if (!press(TrainingCards.Get(TrainingLanguage, "takeExam"), trainingStartCard)) { Debug.LogWarning("HUD tour: no exam button"); File.WriteAllText(Path.Combine(folder, "done.txt"), "no exam"); yield break; }
            yield return wait(3f, () => cockpitLesson != null);
            yield return wait(2f, null);
            UseCockpitControl("Throttle");
            yield return wait(.5f, null);
            for (int step = 0; step < 2; step++)
            {
                yield return Do(step);
                if (failed) yield break;
            }
            yield return wait(2.5f, null);
            yield return shot("cockpit-07-exam-step");
            Time.timeScale = 4;
            for (int step = 2; step < 10; step++)
            {
                yield return Do(step);
                if (failed) yield break;
            }
            yield return Do(10);
            if (failed) yield break;
            yield return wait(30f, () => cockpitLesson.Flight.Sample.Knots >= 55);
            yield return Do(11);
            if (failed) yield break;
            yield return wait(120f, () => cockpitLesson.Phase == CockpitPhase.Result);
            Time.timeScale = 1;
            yield return wait(2f, null);
            yield return shot("cockpit-08-exam-result");
            press(finish(), trainingResultCard);
            yield return wait(3f, () => cockpitLesson == null);
            if (cockpitLesson != null) StopTraining();
            Time.timeScale = 1;
            touring = false;
            File.WriteAllText(Path.Combine(folder, "done.txt"), DateTime.Now.ToString("s"));
        }

        // Exports the cockpit (Pist 27 v2) and the shipped nursing-room bed into the shared library.
        IEnumerator LibraryTour(string folder, Func<float, Func<bool>, IEnumerator> wait, Func<string, IEnumerator> shot)
        {
            QualitySettings.vSyncCount = 0; // a sleeping screen would hold every frame
            var savedData = Environment.GetEnvironmentVariable(StudioPaths.DataVariable);
            var savedProjects = Environment.GetEnvironmentVariable(StudioPaths.ProjectsVariable);
            string tempData = null;
            if (string.IsNullOrEmpty(savedData))
            {
                if (string.IsNullOrEmpty(savedProjects))
                    Environment.SetEnvironmentVariable(StudioPaths.ProjectsVariable, StudioPaths.Projects);
                tempData = Path.Combine(Path.GetTempPath(), "dryrun-library-tour-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(tempData);
                Environment.SetEnvironmentVariable(StudioPaths.DataVariable, tempData);
            }
            if (Directory.Exists(StudioPaths.Library)) Directory.Delete(StudioPaths.Library, true);
            Directory.CreateDirectory(StudioPaths.Library);

            EngineStateOverride = null;
            ModelJobs previousJobs = null;
            try
            {
                yield return wait(120f, () => home.FogGone && !LoadRunning);

                var nursing = scenes.FirstOrDefault(s => !s.IsUserScene && s.EnvironmentId == "nursing-skills-room");
                if (nursing == null) { Debug.LogError("HUD tour: no nursing room"); yield break; }
                var openNursing = EnterScene(nursing, EnterMode.Open);
                yield return wait(180f, () => openNursing.IsCompleted && project != null && navigation.Ready && !busy);
                if (project == null) { Debug.LogError("HUD tour: nursing room did not open"); yield break; }
                SetMode(true);
                yield return wait(.8f, null);

                ShowLibrary(PickerSection.Scene);
                yield return wait(30f, () => root.Query(className: "picker-thumb-missing").ToList().Count == 0);
                yield return wait(.6f, null);
                yield return shot("library-01-in-scene");

                var chairModel = SceneModelsList().FirstOrDefault(m => (m.Title ?? "").IndexOf("chair", StringComparison.OrdinalIgnoreCase) >= 0)
                    ?? SceneModelsList().FirstOrDefault();
                if (chairModel == null) { Debug.LogError("HUD tour: no scene models in nursing room"); yield break; }
                var addBtn = root.Q<Button>("add-scene-model-" + chairModel.Key);
                if (addBtn != null)
                {
                    addBtn.Focus();
                    using (var evt = NavigationSubmitEvent.GetPooled()) addBtn.SendEvent(evt);
                    yield return wait(60f, () => LibraryIndex.Load(StudioPaths.Library).Count > 0 && root.Q<Button>("add-scene-model-" + chairModel.Key)?.Q<Label>()?.text == "In your library");
                }
                var cardBtn = root.Q<Button>("scene-model-" + chairModel.Key);
                if (cardBtn != null)
                {
                    cardBtn.Focus();
                    using (var evt = NavigationSubmitEvent.GetPooled()) cardBtn.SendEvent(evt);
                    yield return wait(5f, () => !navigation.Moving);
                }
                ShowLibrary(PickerSection.Scene, chairModel.Key);
                yield return wait(.5f, null);
                yield return shot("library-02-added");

                var myLibTab = root.Q<Button>("picker-tab-models");
                if (myLibTab != null) { myLibTab.Focus(); using (var evt = NavigationSubmitEvent.GetPooled()) myLibTab.SendEvent(evt); }
                yield return wait(.5f, null);
                yield return shot("library-03-my-library");

                var devicesTab = root.Q<Button>("picker-tab-devices");
                if (devicesTab != null) { devicesTab.Focus(); using (var evt = NavigationSubmitEvent.GetPooled()) devicesTab.SendEvent(evt); }
                yield return wait(.5f, null);
                yield return shot("library-04-devices");

                EngineStateOverride = () => new EngineState { Found = true, Checked = true, AtelierReady = true, ClaudeReady = true };
                var runs = new System.Collections.Generic.List<(System.Collections.Concurrent.ConcurrentQueue<string> Lines, System.Collections.Concurrent.ConcurrentQueue<int> Exits)>();
                var fakeJobs = new ModelJobs((_, lines, exits) => { runs.Add((lines, exits)); return null; }, _ => { }, () => TrainingLanguage);
                previousJobs = UseModelJobs(fakeJobs);

                var createTab = root.Q<Button>("picker-tab-create");
                if (createTab != null) { createTab.Focus(); using (var evt = NavigationSubmitEvent.GetPooled()) createTab.SendEvent(evt); }
                yield return wait(.5f, null);
                yield return shot("library-05-create-empty");

                var libItem = LibraryIndex.Load(StudioPaths.Library).FirstOrDefault();
                var previewImg = libItem != null ? Path.ChangeExtension(LibraryIndex.FileOf(StudioPaths.Library, libItem.sha256), ".png") : null;
                if (previewImg == null || !File.Exists(previewImg)) previewImg = Path.Combine(StudioPaths.Thumbnails, "nursing-skills-room.jpg");
                var libGlb = libItem != null ? LibraryIndex.FileOf(StudioPaths.Library, libItem.sha256) : null;
                if (libGlb != null && File.Exists(libGlb))
                {
                    var doneJob = fakeJobs.Add("Nursing room visitor chair", null);
                    runs[0].Lines.Enqueue("{\"type\":\"stage_shot\",\"path\":" + TrainingJson.Write(previewImg) + "}");
                    runs[0].Lines.Enqueue("{\"type\":\"result\",\"mode\":\"model\",\"model\":" + TrainingJson.Write(libGlb) + ",\"preview\":" + TrainingJson.Write(previewImg) + ",\"title\":{\"en\":\"Visitor chair\"},\"mount\":\"floor\"}");
                    runs[0].Exits.Enqueue(0);
                    fakeJobs.Update();
                    yield return wait(15f, () => doneJob.State == ModelJobState.Done);
                }

                var workingJob = fakeJobs.Add("A white pedal waste bin, 60 cm tall", null);
                int runIdx = runs.Count - 1;
                runs[runIdx].Lines.Enqueue("{\"type\":\"progress\",\"value\":0.55}");
                runs[runIdx].Lines.Enqueue("{\"type\":\"stage_shot\",\"path\":" + TrainingJson.Write(previewImg) + ",\"voice\":\"Shaping the pedal and hinged lid.\"}");
                fakeJobs.Update();
                yield return wait(.5f, null);
                yield return shot("library-06-create-jobs");

                fakeJobs.Cancel(workingJob);
                itemPicker?.Close();

                // Models of three kinds of scenes in the empty training room: cut out of the nursing room (the chair above and two
                // more), a captured room's own models, and one made by Claude ("--library-model <glb>").
                foreach (var word in new[] { "bed", "workstation" })
                    if (SceneModelsList().FirstOrDefault(m => m.Title.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0 && m.Key != chairModel.Key) is SceneModel more)
                    {
                        var adding = libraryExport.Add(more);
                        yield return wait(60f, () => adding.IsCompleted);
                        if (adding.IsFaulted) Debug.LogError("HUD tour: " + more.Title + ": " + adding.Exception?.GetBaseException().Message);
                    }
                var captured = Path.Combine(StudioPaths.Projects, "hasan-room-4");
                if (Directory.Exists(captured))
                    foreach (var thing in ProjectStore.Open(captured).parts.Where(t => t.id == "bookcase" || t.id == "wall-shelf"))
                        LibraryIndex.Add(StudioPaths.Library, Path.Combine(captured, "assets", thing.modelSha256 + ".glb"), new LibraryItem { title = thing.title, equipmentKind = DeviceLibrary.ModelKind, mount = thing.mount, sourceScene = "Student bedroom" });
                var args = Environment.GetCommandLineArgs();
                int made = Array.IndexOf(args, "--library-model");
                if (made >= 0 && made + 1 < args.Length)
                    LibraryIndex.Add(StudioPaths.Library, args[made + 1], new LibraryItem { title = new LocalText { en = "Pedal waste bin", tr = "Pedallı çöp kovası" }, equipmentKind = DeviceLibrary.ModelKind, mount = DeviceMount.Floor, sourceScene = LibraryIndex.Created });

                var empty = scenes.FirstOrDefault(s => string.Equals(s.Title, "Training Room", StringComparison.OrdinalIgnoreCase));
                if (empty == null) { Debug.LogError("HUD tour: Training Room not found"); yield break; }
                GoHome(false);
                yield return wait(15f, () => home.Visible);
                var openEmpty = EnterScene(empty, EnterMode.Open);
                yield return wait(180f, () => openEmpty.IsCompleted && project != null && navigation.Ready && !busy);
                if (project == null) { Debug.LogError("HUD tour: Training Room did not open"); yield break; }
                yield return wait(1f, null);
                yield return shot("library-07-training-room");
                SetMode(true);
                yield return wait(.6f, null);
                ShowLibrary(PickerSection.Models);
                yield return wait(1f, null);
                yield return shot("library-08-my-library-there");
                var places = new[] { new Vector3(-1.6f, 0, -.2f), new Vector3(.6f, 0, -1.4f), new Vector3(2.6f, 0, .4f), new Vector3(3.6f, 0, -2.6f), new Vector3(-.4f, 0, 1.2f), new Vector3(-2.6f, 0, 1.2f) };
                int n = 0;
                foreach (var item in LibraryIndex.Load(StudioPaths.Library))
                {
                    var spot = places[Mathf.Min(n++, places.Length - 1)];
                    // A wall thing is aimed at the coloured wall, the others at the floor.
                    bool wall = item.mount == DeviceMount.Wall;
                    var from = Coordinates.ToUnity(wall ? new[] { 0f, 1.7f, 1f } : new[] { spot.x, 1.5f, spot.z });
                    var toward = wall ? Coordinates.ToUnity(new[] { 4.4f, 1.7f, 1f }) - from : Vector3.down + Coordinates.ToUnity(new[] { .01f, 0f, 0f });
                    var place = Placer.PlaceAt(item, new Ray(from, toward.normalized));
                    yield return wait(60f, () => place.IsCompleted);
                    if (place.IsFaulted || place.Result == null) Debug.LogError("HUD tour: " + item.title.en + " was not placed: " + place.Exception?.GetBaseException().Message);
                }
                itemPicker?.Close();
                navigation.Apply(project.overview);
                yield return wait(1.5f, null);
                yield return shot("library-09-filled-editor");
                SetMode(false);
                yield return wait(2f, null);
                yield return shot("library-10-filled");
                if (project.equipment.LastOrDefault() is EquipmentDefinition last)
                {
                    OpenEquipment(last.id, frameEquipment: true);
                    yield return wait(5f, () => sceneCard != null && sceneCard.Shown);
                    yield return wait(1.5f, null);
                    yield return shot("library-11-card");
                }
                File.WriteAllText(Path.Combine(folder, "done.txt"), DateTime.Now.ToString("s"));
            }
            finally
            {
                EngineStateOverride = null;
                if (previousJobs != null) UseModelJobs(previousJobs);
                if (tempData != null)
                {
                    Environment.SetEnvironmentVariable(StudioPaths.DataVariable, savedData);
                    Environment.SetEnvironmentVariable(StudioPaths.ProjectsVariable, savedProjects);
                    try { if (Directory.Exists(tempData)) Directory.Delete(tempData, true); } catch (Exception) { }
                }
            }
        }

        // A splat project with one library device on its floor, to show that splats and devices mix. The frame rate is
        // not capped here, so the logged times are what the cloud costs.
        IEnumerator SplatTour(string folder, Func<float, Func<bool>, IEnumerator> wait, Func<string, IEnumerator> shot)
        {
            yield return wait(120f, () => home.FogGone && !LoadRunning);
            var args = Environment.GetCommandLineArgs();
            int at = Array.IndexOf(args, "--splat-project");
            if (at < 0 || at + 1 >= args.Length) { Debug.LogError("HUD tour: --splat-project <folder> is missing"); yield break; }
            var directory = Path.GetFullPath(args[at + 1]);
            TrainingProject saved;
            try { saved = ProjectStore.Open(directory); if (saved.splatFile == null) throw new InvalidDataException("the project has no splat"); }
            catch (Exception error) { Debug.LogError("HUD tour: cannot open the splat project: " + error.Message); yield break; }
            Application.targetFrameRate = -1; QualitySettings.vSyncCount = 0;
            // Three metres ahead of the start view (the floor is in view from there), on the floor of the model (stored coordinates: y is up).
            var from = saved.overview.position; var to = saved.overview.target;
            var ahead = new Vector3(to[0] - from[0], 0, to[2] - from[2]);
            ahead = ahead.sqrMagnitude < 1e-6f ? new Vector3(0, 0, -1) : ahead.normalized;
            var pump = DeviceLibrary.Create(DeviceLibrary.Find("pump"), saved.equipment,
                new DevicePlacement { position = new[] { from[0] + ahead.x * 3f, 0f, from[2] + ahead.z * 3f }, mount = DevicePlacement.Floor }, "Infusion pump");
            saved.equipment.Add(pump);
            var opening = Open(saved, LocalPaths.Resolve(directory, saved.modelFile), directory);
            yield return wait(240f, () => opening.IsCompleted && project != null && navigation.Ready && !busy);
            if (project == null || environment?.Splat == null) { Debug.LogError("HUD tour: the splat project did not open: " + lastLoadError); yield break; }
            Debug.Log("HUD tour: splat project open, " + environment.Splat.Count + " splats");
            yield return wait(1f, null);
            var eye = navigation.View.transform.position; var fov = navigation.View.fieldOfView;
            var forward = Vector3.ProjectOnPlane(navigation.View.transform.forward, Vector3.up).normalized;
            var right = Vector3.Cross(Vector3.up, forward);
            var device = environment.Nodes.TryGetValue(pump.nodeName, out var node) ? node.position : eye + forward * 2f;
            IEnumerator View(string name, Vector3 position, Vector3 target)
            {
                navigation.Apply(new Pose { position = Coordinates.ToSource(position), target = Coordinates.ToSource(target), fovDegrees = fov });
                yield return wait(5.5f, null);
                yield return shot("splat-" + name);
            }
            var look = device + Vector3.up * .5f;
            yield return View("1-start", eye, eye + navigation.View.transform.forward);
            yield return View("2-left", eye - right * 1.5f, look);
            yield return View("3-right", eye + right * 1.5f, look);
            yield return View("4-back", device + forward * 1.5f + Vector3.up * (eye.y - device.y), eye);
            // Things marked in the room: each one's own point with its glow, then their cards in the Library.
            var marked = project.parts ?? new System.Collections.Generic.List<ScenePart>();
            if (marked.Count > 0) { navigation.Apply(project.overview); yield return wait(6f, null); yield return shot("part-0-overview"); }
            foreach (var part in marked)
            {
                var spot = project.editor.hotspots.FirstOrDefault(s => s.targetNode == ScenePart.NodePrefix + part.id);
                if (spot == null) { Debug.LogError("HUD tour: no point for " + part.id); continue; }
                ActivateHotspot(spot.id, moveToArea: true);
                yield return wait(4f, null);
                yield return shot("part-" + part.id);
                CloseCard();
                yield return wait(1.5f, null);
            }
            if (marked.Count > 0)
            {
                SetMode(true);
                yield return wait(1.5f, null);
                ShowLibrary(PickerSection.Scene, ScenePart.NodePrefix + marked[0].id);
                yield return wait(8f, null);
                yield return shot("part-library");
            }
            File.WriteAllText(Path.Combine(folder, "done.txt"), DateTime.Now.ToString("s"));
        }

        IEnumerator DeviceThumbnailTour(string folder, Func<float, Func<bool>, IEnumerator> wait)
        {
            yield return wait(120f, () => !LoadRunning && (environment != null || home.FogGone));
            var holder = new GameObject("Device thumbnail tour");
            holder.SetActive(false);
            try
            {
                var template = environment != null ? DetailMaterials.FindTemplate(environment.Root.transform) : null;
                foreach (var item in DeviceLibrary.All)
                {
                    var build = LibraryDevices.Build(item.Kind, holder.transform, template, false, System.Threading.CancellationToken.None);
                    yield return wait(60f, () => build.IsCompleted);
                    if (build.IsFaulted)
                    {
                        Debug.LogError("HUD tour: device thumbnail failed for " + item.Kind + ": " + build.Exception?.GetBaseException().Message);
                        continue;
                    }
                    var render = DeviceThumbnail.Render(build.Result);
                    yield return wait(30f, () => render.IsCompleted);
                    if (render.IsFaulted)
                    {
                        Debug.LogError("HUD tour: device thumbnail render failed for " + item.Kind + ": " + render.Exception?.GetBaseException().Message);
                    }
                    else if (render.Result != null)
                    {
                        File.WriteAllBytes(Path.Combine(folder, item.Kind + ".png"), render.Result.EncodeToPNG());
                        Destroy(render.Result);
                    }
                    if (build.Result != null) Destroy(build.Result.gameObject);
                }
            }
            finally { Destroy(holder); }
            File.WriteAllText(Path.Combine(folder, "done.txt"), DateTime.Now.ToString("s"));
        }

        // The picker (Library, Add a step) and the training editor over the nursing room in the Editor.
        IEnumerator PanelsTour(string folder, Func<float, Func<bool>, IEnumerator> wait, Func<string, IEnumerator> shot)
        {
            yield return wait(120f, () => home.FogGone && !LoadRunning);
            var nursing = scenes.FirstOrDefault(s => !s.IsUserScene && s.EnvironmentId == "nursing-skills-room");
            if (nursing == null) { Debug.LogError("HUD tour: no nursing room"); yield break; }
            var opening = EnterScene(nursing, EnterMode.Open);
            yield return wait(180f, () => opening.IsCompleted && project != null && navigation.Ready && !busy);
            SetMode(true);
            yield return wait(1f, null);
            ShowLibrary(PickerSection.Devices);
            yield return shot("20a-picker-devices");
            var pump = root.Q<Button>("library-pump");
            if (pump != null)
            {
                using (var submit = NavigationSubmitEvent.GetPooled()) { pump.Focus(); pump.SendEvent(submit); }
                yield return wait(20f, () => Placer.Active && Placer.Ready);
                yield return shot("20b-placing");
                // The real key through the Input System (the same path as the keyboard): the placement ends, the picker stays; the next one closes it.
                var keyboard = UnityEngine.InputSystem.Keyboard.current;
                Debug.Log("HUD tour: keyboard " + (keyboard != null) + " focus " + Application.isFocused);
                yield return PressKey(keyboard, UnityEngine.InputSystem.Key.Escape);
                Debug.Log("HUD tour: escape 1 placing " + Placer.Active + " picker " + itemPicker.IsOpen);
                yield return wait(.5f, null);
                yield return PressKey(keyboard, UnityEngine.InputSystem.Key.Escape);
                Debug.Log("HUD tour: escape 2 placing " + Placer.Active + " picker " + itemPicker.IsOpen);
            }
            yield return wait(.3f, null);
            ToggleTrainingEditor();
            yield return wait(.5f, null);
            yield return shot("21a-editor-list");
            var toggles = root.Query<Button>(className: "training-editor-step-toggle").ToList();
            if (toggles.Count > 0)
            {
                using (var submit = NavigationSubmitEvent.GetPooled()) { toggles[0].Focus(); toggles[0].SendEvent(submit); }
                yield return wait(.5f, null);
            }
            else Debug.LogError("HUD tour: the editor shows no step to open");
            yield return shot("21b-editor-open-step");
            var add = root.Query<Button>(className: "training-editor-add-step-btn").First();
            if (add != null)
            {
                using (var submit = NavigationSubmitEvent.GetPooled()) { add.Focus(); add.SendEvent(submit); }
                yield return wait(.5f, null);
                yield return shot("21c-add-a-step");
                itemPicker.Close();
                yield return wait(.3f, null);
            }
            // Now | Draft from a canned reply (never the real API).
            var bedId = project.equipment.FirstOrDefault(e => e != null && e.kind == "bed")?.id ?? "bed";
            var pointId = PointOrder.For(project.editor).FirstOrDefault()?.id ?? "point";
            var canned = "{\"title\":\"Sit the patient up\",\"ordered\":true,\"steps\":[" +
                "{\"kind\":\"say\",\"text\":\"Good morning. I will help you sit up.\"}," +
                "{\"kind\":\"visit\",\"target\":\"" + pointId + "\"}," +
                "{\"kind\":\"device\",\"target\":\"" + bedId + "\",\"action\":\"backrest\",\"value\":45,\"exam\":true}," +
                "{\"kind\":\"question\",\"text\":\"Check\",\"question\":{\"prompt\":\"When do you clean your hands?\",\"choices\":[\"Before touching the patient\",\"Only at the end\",\"Never\"],\"answer\":0},\"exam\":true}," +
                "{\"kind\":\"device\",\"target\":\"ventilator-01\",\"action\":\"power\",\"value\":1}]}";
            TrainingGenerateOverride = (_, __) => Task.FromResult(canned);
            var request = root.Q<TextField>(className: "training-editor-request-input");
            var draftButton = root.Q<Button>("training-draft-btn");
            if (request != null && draftButton != null)
            {
                request.value = "Put the patient to bed, raise the backrest to 45 degrees, then ask about hand hygiene.";
                using (var submit = NavigationSubmitEvent.GetPooled()) { draftButton.Focus(); draftButton.SendEvent(submit); }
                yield return wait(10f, () => root.Q(className: "training-editor--draft") != null);
                yield return wait(.5f, null);
                yield return shot("21d-editor-draft");
            }
            else Debug.LogError("HUD tour: no draft controls");
            File.WriteAllText(Path.Combine(folder, "done.txt"), DateTime.Now.ToString("s"));
        }

        IEnumerator PressKey(UnityEngine.InputSystem.Keyboard keyboard, UnityEngine.InputSystem.Key key)
        {
            if (keyboard == null) { Debug.LogError("HUD tour: no keyboard device"); yield break; }
            // The tour window may not have the focus; without this the Input System drops the queued key.
            UnityEngine.InputSystem.InputSystem.settings.backgroundBehavior = UnityEngine.InputSystem.InputSettings.BackgroundBehavior.IgnoreFocus;
            UnityEngine.InputSystem.InputSystem.EnableDevice(keyboard);
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard, new UnityEngine.InputSystem.LowLevel.KeyboardState(key));
            yield return null;
            Debug.Log("HUD tour: key down " + keyboard.escapeKey.isPressed + " device enabled " + keyboard.enabled + " captured " + navigation.Captured +
                " last " + capturedLastFrame + " placing " + placing + " modal " + (modal != null) + " windowOpen " + shell.WindowOpen + " placer " + Placer.Active);
            yield return null;
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard, new UnityEngine.InputSystem.LowLevel.KeyboardState());
            yield return null; yield return null;
        }

        // What a click at the control's centre would pick, for the tour's log.
        string PickedAt(string control)
        {
            var rig = cockpitLesson?.Rig;
            if (rig == null) return "no lesson";
            var point = StagePoint(rig.ControlBounds(control).center);
            if (!point.HasValue) return "off the screen";
            var size = stage.contentRect.size;
            var ray = navigation.View.ViewportPointToRay(new Vector3(point.Value.x / size.x, 1 - point.Value.y / size.y));
            return rig.Pick(ray, point.Value, StagePoint) ?? "nothing";
        }

        IEnumerator HudTour(string folder)
        {
            Directory.CreateDirectory(folder);
            IEnumerator Wait(float seconds, Func<bool> until = null)
            {
                float end = Time.realtimeSinceStartup + seconds;
                while (Time.realtimeSinceStartup < end && (until == null || !until())) yield return null;
            }
            IEnumerator Shot(string name)
            {
                yield return Wait(.3f);
                ScreenCapture.CaptureScreenshot(Path.Combine(folder, name + ".png"));
                yield return null; yield return null;
                Debug.Log("HUD tour: " + name + " (frame " + Time.frameCount + ", " + Time.realtimeSinceStartup.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " s)");
            }
            bool Press(string text, VisualElement scope = null)
            {
                var button = (scope ?? root).Query<Button>().ToList().FirstOrDefault(b => b.text == text && b.resolvedStyle.display != DisplayStyle.None);
                if (button == null) { Debug.LogWarning("HUD tour: no button " + text); return false; }
                button.Focus();
                using (var evt = NavigationSubmitEvent.GetPooled()) button.SendEvent(evt);
                return true;
            }
            // A point as a person picks it: from the list (List on the control bar) in Preview, from Scene Explorer in
            // the Editor.
            bool PressPoint(string title)
            {
                if (PreviewLayout && drawer != null && !drawer.IsOpen) ToggleDrawer();
                return Press("• " + title);
            }

            if (HudTourOnly() == "thumbnails")
            {
                yield return ThumbnailTour(folder, Wait);
                yield break;
            }
            if (HudTourOnly() == "scene")
            {
                yield return SceneTour(folder, Wait, Shot);
                yield break;
            }
            if (HudTourOnly() == "cockpit")
            {
                yield return CockpitTour(folder, Wait, Shot, Press);
                yield break;
            }
            if (HudTourOnly() == "library")
            {
                yield return LibraryTour(folder, Wait, Shot);
                yield break;
            }
            if (HudTourOnly() == "panels")
            {
                yield return PanelsTour(folder, Wait, Shot);
                yield break;
            }
            if (HudTourOnly() == "splat")
            {
                yield return SplatTour(folder, Wait, Shot);
                yield break;
            }
            if (HudTourOnly() == "device-thumbnails")
            {
                yield return DeviceThumbnailTour(folder, Wait);
                yield break;
            }
            // The tour waits, so the picture below shows the title at rest and not a glide to the first point.
            home.Tour.Pause(true);
            // The camera coming down onto the overview while the fog parts (about halfway).
            yield return Wait(120f, () => home.FogParting);
            if (home.FogParting)
            {
                yield return Wait(1.1f);
                yield return Shot("studio-00-descent");
            }
            // The home screen once the fog has parted and the headline has risen.
            yield return Wait(120f, () => home.FogGone && backdrop != null);
            yield return Wait(2f);
            yield return Shot("studio-01-home");

            // The tour: the first point's card, 1.5 s after it shows (a pointer resting on the window must not hold
            // the tour).
            home.Tour.Pause(false);
            // Half way through the glide to the first point: the titles fade, none is cut off or shows twice.
            yield return Wait(1.3f);
            yield return Shot("studio-01b-glide");
            yield return Wait(30f, () => home.Tour.CardShown);
            if (home.Tour.CardShown)
            {
                yield return Wait(1.5f);
                yield return Shot("studio-05-tour-card");
                // A card's glass taken in the same frame as a screenshot: the screenshot must stay whole (not black).
                SceneSnapshot.CaptureBlurred(this, SceneSnapshot.Release);
                ScreenCapture.CaptureScreenshot(Path.Combine(folder, "studio-05b-same-frame.png"));
                yield return null; yield return null;
            }
            else Debug.LogWarning("HUD tour: no point card showed");

            // A scene made from a photo plays how it was built: the photo, then the layers (five are up at 2.5 s).
            var layered = root.Query<FilmstripItem>().ToList().FirstOrDefault(i => i.HasLayers && i.resolvedStyle.display != DisplayStyle.None);
            if (layered != null)
            {
                // Shown as when the pointer is on it, so Revise shows in its corner (spec "Film şeridi").
                layered.AddToClassList("scene-item--active");
                layered.PlayLayers();
                yield return Wait(2.2f);
                yield return Shot("studio-04-strip-layers");
                layered.RemoveFromClassList("scene-item--active");
                layered.ResetLayers();
                yield return Wait(.6f);
            }
            else Debug.LogWarning("HUD tour: no scene in the strip has its photo and layers");

            // Into the scene behind the home screen through the pin: two shots while it rises and grows.
            var nursing = root.Query(className: "scene-item").ToList().FirstOrDefault(e => e.name == "nursing-skills-room");
            if (nursing != null)
            {
                nursing.Focus();
                using (var evt = NavigationSubmitEvent.GetPooled()) nursing.SendEvent(evt);
                yield return Wait(.45f);
                yield return Shot("studio-03-pin-mid");
                yield return Wait(.3f);
                yield return Shot("studio-03b-pin-later");
            }
            else Debug.LogWarning("HUD tour: the nursing room is not in the strip");
            yield return Wait(90f, () => navigation.Ready && !busy);
            yield return Wait(1.5f);
            yield return Shot("studio-02-scene");
            if (HudTourOnly() == "studio")
            {
                // Home again, then into a team scene that is not behind it: the nursing room holds still around the
                // pin while the other scene loads.
                GoHome(false);
                yield return Wait(10f, () => home.Visible && home.FogGone);
                yield return Wait(1.5f);
                var other = root.Query<FilmstripItem>().ToList().FirstOrDefault(i => !i.Entry.IsUserScene && i.Entry.Problem == null
                    && i.resolvedStyle.display != DisplayStyle.None && !SceneKeys.Same(i.Entry.Key, backdrop?.Key));
                if (other != null)
                {
                    other.Focus();
                    using (var evt = NavigationSubmitEvent.GetPooled()) other.SendEvent(evt);
                    yield return Wait(.6f);
                    yield return Shot("studio-03c-pin-still");
                    yield return Wait(90f, () => navigation.Ready && !busy && entering == null);
                    yield return Wait(1.5f);
                    yield return Shot("studio-02b-other-scene");
                }
                else Debug.LogWarning("HUD tour: no other team scene in the strip");

                // Ask Piko from a point card: the nursing room comes back behind the home screen, its first card shows
                // and the link opens the room at the point with Piko asked about it.
                GoHome(false);
                yield return Wait(10f, () => home.Visible);
                var nursingRoom = scenes.FirstOrDefault(s => !s.IsUserScene && s.EnvironmentId == "nursing-skills-room");
                if (nursingRoom != null)
                {
                    var shown = ShowBackdrop(nursingRoom);
                    yield return Wait(120f, () => shown.IsCompleted);
                    home.Tour.Pause(false);
                    yield return Wait(40f, () => home.Tour.CardShown);
                    // Piko's answer never comes in the tour (a handler that waits), so the "Stop" state stays on screen without the network or a key.
                    var hanging = new PikoAiConfig { apiKey = "tour" };
                    piko?.UseConfig(hanging); piko?.UseClient(new GeminiClient(() => hanging, () => PikoLanguage.English, null, new WaitingHandler()));
                    if (home.Tour.CardShown && Press("Ask Piko about this"))
                    {
                        yield return Wait(30f, () => project != null && navigation.Ready && !busy && !navigation.Moving);
                        yield return Wait(1f);
                        yield return Shot("studio-05c-ask-piko");
                    }
                    else Debug.LogWarning("HUD tour: could not ask Piko from a point card");
                }

                // The library: Scenes in the top bar takes the scene home with the library open; then the ⋯ menu of a
                // scene made from a photo.
                GoHome(true);
                yield return Wait(10f, () => home.Visible && home.Library.IsOpen);
                yield return Wait(1f);
                yield return Shot("studio-06-library");
                var withMenu = home.Library.Items.FirstOrDefault(i => i.Entry.IsUserScene && i.HasLayers && i.style.display != DisplayStyle.None)
                    ?? home.Library.Items.FirstOrDefault(i => i.style.display != DisplayStyle.None && i.Q<Button>(className: "item-more") != null);
                var more = withMenu?.Q<Button>(className: "item-more");
                if (more != null)
                {
                    more.Focus();
                    using (var evt = NavigationSubmitEvent.GetPooled()) more.SendEvent(evt);
                    yield return Wait(.3f);
                    yield return Shot("studio-07-item-menu");
                    shell.HandleEscape();
                }
                else Debug.LogWarning("HUD tour: no scene in the library has a ⋯ menu");
                shell.HandleEscape();

                // Create from the top bar: the circle opens from the link until it covers the window; Esc closes it,
                // caught halfway back (0.35 s of 0.7 s).
                var createLink = shell.TopBar.Q<Button>("topbar-create");
                yield return Wait(1f);
                createLink.Focus();
                using (var evt = NavigationSubmitEvent.GetPooled()) createLink.SendEvent(evt);
                yield return Wait(3f, () => create != null && create.IsOpen && !create.Moving);
                if (create != null && create.IsOpen)
                {
                    yield return Wait(.6f);
                    yield return Shot("studio-08-create");
                    var videoTab = create.Query<Button>(className: "iris-segment").ToList().FirstOrDefault(b => b.text == "Video");
                    if (videoTab != null)
                    {
                        videoTab.Focus();
                        using (var tabEvt = NavigationSubmitEvent.GetPooled()) videoTab.SendEvent(tabEvt);
                        yield return Wait(.6f);
                        yield return Shot("studio-08b-create-video");
                        var photoTab = create.Query<Button>(className: "iris-segment").ToList().FirstOrDefault(b => b.text == "Photo");
                        if (photoTab != null)
                        {
                            photoTab.Focus();
                            using (var tabEvt = NavigationSubmitEvent.GetPooled()) photoTab.SendEvent(tabEvt);
                        }
                    }
                    shell.HandleEscape();
                    yield return Wait(.35f);
                    ScreenCapture.CaptureScreenshot(Path.Combine(folder, "studio-09-create-closing.png"));
                    yield return null; yield return null;
                    Debug.Log("HUD tour: studio-09-create-closing (frame " + Time.frameCount + ")");
                    yield return Wait(1f);
                }
                else Debug.LogWarning("HUD tour: Create did not open");

                // Settings from the gear, once its status check has had time to finish.
                var gear = shell.TopBar.Q<Button>("topbar-settings");
                gear.Focus();
                using (var evt = NavigationSubmitEvent.GetPooled()) gear.SendEvent(evt);
                yield return Wait(3f, () => settingsWindow != null && settingsWindow.IsOpen && !settingsWindow.Moving);
                if (settingsWindow != null && settingsWindow.IsOpen)
                {
                    yield return Wait(4f, () => Engine.Checked || !Engine.Found);
                    yield return Wait(.6f);
                    yield return Shot("studio-10-settings");
                    shell.HandleEscape();
                    yield return Wait(1f);
                }
                else Debug.LogWarning("HUD tour: Settings did not open");

                // Revise from a scene made from a photo, with a request typed; Start is not pressed.
                GoHome(true);
                yield return Wait(10f, () => home.Visible && home.Library.IsOpen);
                yield return Wait(1f);
                var reviseButton = home.Library.Items.Where(i => i.style.display != DisplayStyle.None)
                    .Select(i => i.Q<Button>(className: "item-action--revise")).FirstOrDefault(b => b != null && b.enabledSelf);
                if (reviseButton != null)
                {
                    reviseButton.Focus();
                    using (var evt = NavigationSubmitEvent.GetPooled()) reviseButton.SendEvent(evt);
                    yield return Wait(3f, () => revise != null && revise.IsOpen && !revise.Moving);
                    var requestField = revise?.Q<TextField>(className: "revise-request");
                    if (requestField != null) requestField.value = "Add a fire extinguisher next to the gate. Make the light warmer.";
                    yield return Wait(.6f);
                    yield return Shot("studio-11-revise");
                    shell.HandleEscape();
                    yield return Wait(1f);
                }
                else Debug.LogWarning("HUD tour: no scene in the library has Revise on");
                shell.HandleEscape();

                // The "?" popover, the install guide and Create's building view with the layer line (a made-up job, no engine).
                GoHome(false);
                yield return Wait(10f, () => home.Visible);
                var helpButton = shell.TopBar.Q<Button>("topbar-help");
                helpButton.Focus();
                using (var evt = NavigationSubmitEvent.GetPooled()) helpButton.SendEvent(evt);
                yield return Wait(.8f);
                yield return Shot("studio-12-help");
                shell.HandleEscape();
                yield return Wait(.5f);
                EngineInstallGuide.Show(this);
                yield return Wait(.8f);
                yield return Shot("studio-13-install");
                shell.HandleEscape();
                yield return Wait(.5f);
                sceneJob = new SceneJob { Mode = "atelier", Title = "Nursing room", Progress = .4, LatestStage = 2, Started = DateTime.Now.AddMinutes(-5),
                    Voice = "Placing the ceiling lights above the bed and warming them a little." };
                sceneJob.Stages[1] = new SceneStage { Number = 1, Name = "form", Seconds = 83 };
                sceneJob.Stages[2] = new SceneStage { Number = 2, Name = "colour", Seconds = 61, ImagePath = Path.Combine(StudioPaths.Thumbnails, "nursing-skills-room.jpg") };
                var buildLink = shell.TopBar.Q<Button>("topbar-create");
                buildLink.Focus();
                using (var evt = NavigationSubmitEvent.GetPooled()) buildLink.SendEvent(evt);
                yield return Wait(3f, () => create != null && create.IsOpen && !create.Moving);
                yield return Wait(2.5f);
                yield return Shot("studio-14-building");
                shell.HandleEscape();
                yield return Wait(1f);
                sceneJob = new SceneJob { Mode = "video", Title = "Student room", Progress = .5, LatestStage = 2, Started = DateTime.Now.AddMinutes(-5) };
                sceneJob.Stages[1] = new SceneStage { Number = 1, Name = "Choosing frames", Seconds = 12 };
                sceneJob.Stages[2] = new SceneStage { Number = 2, Name = "Finding the camera path", Seconds = 341 };
                sceneJob.Picture = new SceneStage { Number = 3, Caption = "Room preview, 7,500 of 15,000 steps", ImagePath = Path.Combine(StudioPaths.Thumbnails, "nursing-skills-room.jpg") };
                buildLink.Focus();
                using (var videoEvt = NavigationSubmitEvent.GetPooled()) buildLink.SendEvent(videoEvt);
                yield return Wait(3f, () => create != null && create.IsOpen && !create.Moving);
                yield return Wait(2.5f);
                yield return Shot("studio-14b-building-video");
                shell.HandleEscape();
                yield return Wait(1f);
                // The same room in the finishing pass: Claude's colour step done, its light step skipped, now placing training points.
                sceneJob = new SceneJob { Mode = "video", Title = "Student room", Finish = true, Progress = .97, LatestStage = 7, Started = DateTime.Now.AddMinutes(-28),
                    Voice = "Marking the desk and the window as training points." };
                var took = new double[] { 12, 341, 1210, 25, 9 };
                for (var i = 1; i <= 5; i++) sceneJob.Stages[i] = new SceneStage { Number = i, Name = SceneEngine.VideoStageNames[i - 1], Seconds = took[i - 1] };
                sceneJob.Stages[6] = new SceneStage { Number = 6, Name = "Colour", Seconds = 48, Caption = "Colour: warmer, exposure +0.5, colour strength 1.20",
                    Voice = "Warming the walls a little and opening the exposure.", ImagePath = Path.Combine(StudioPaths.Thumbnails, "nursing-skills-room.jpg") };
                sceneJob.Stages[7] = new SceneStage { Number = 7, Name = "Light", Skipped = true };
                sceneJob.Picture = new SceneStage { Number = 6, Caption = sceneJob.Stages[6].Caption, ImagePath = sceneJob.Stages[6].ImagePath };  // a skipped step keeps the last picture
                buildLink.Focus();
                using (var finishEvt = NavigationSubmitEvent.GetPooled()) buildLink.SendEvent(finishEvt);
                yield return Wait(3f, () => create != null && create.IsOpen && !create.Moving);
                yield return Wait(2.5f);
                yield return Shot("studio-14c-finishing-with-claude");
                shell.HandleEscape();
                yield return Wait(1f);
                sceneJob = null;
                File.WriteAllText(Path.Combine(folder, "done.txt"), DateTime.Now.ToString("s"));
                yield break;
            }
            // The entrance door from inside the room: no open strips beside or above it.
            if (environment != null && environment.Nodes.TryGetValue("Entrance door", out var entrance))
            {
                var doorRenderer = entrance.GetComponentInChildren<Renderer>();
                var doorCentre = doorRenderer != null ? doorRenderer.bounds.center : entrance.position;
                var inward = environment.Bounds.center - doorCentre; inward.y = 0; inward.Normalize();
                navigation.Apply(new Pose { position = Coordinates.ToSource(doorCentre + inward * 3.2f + Vector3.up * .35f),
                    target = Coordinates.ToSource(doorCentre), fovDegrees = 60 });
                yield return Wait(1.5f);
                yield return Shot("02b-entrance");
            }
            if (environment != null && environment.Nodes.TryGetValue("Nursing workstation", out var workstation))
            {
                var focus = workstation.position + workstation.right * .65f + Vector3.up * .77f;
                var eye = focus + workstation.forward * 1.46f + Vector3.up * .61f + workstation.right * .10f;
                navigation.Apply(new Pose { position = Coordinates.ToSource(eye), target = Coordinates.ToSource(focus), fovDegrees = 66 });
                yield return Wait(1.5f);
                yield return Shot("02f-nursing-workstation");
            }
            // The window: glass, the view outside and the sun coming in across the floor.
            if (environment != null && environment.Nodes.TryGetValue("Window daylight", out var window))
            {
                var windowCentre = window.GetComponentInChildren<Renderer>(true)?.bounds.center ?? window.position;
                var inward = environment.Bounds.center - windowCentre; inward.y = 0; inward.Normalize();
                var side = Vector3.Cross(Vector3.up, inward);
                Vector3 At(float inwards, float sideways, float height) { var p = windowCentre + inward * inwards + side * sideways; p.y = height; return p; }
                navigation.Apply(new Pose { position = Coordinates.ToSource(At(5.8f, 2.2f, 1.6f)),
                    target = Coordinates.ToSource(At(0, -.4f, 1.5f)), fovDegrees = 65 });
                yield return Wait(1.5f);
                yield return Shot("02c-window");
                navigation.Apply(new Pose { position = Coordinates.ToSource(At(6.2f, -2.6f, 2.3f)),
                    target = Coordinates.ToSource(At(2.8f, .8f, .2f)), fovDegrees = 70 });
                yield return Wait(1.5f);
                yield return Shot("02d-sunlight");
                navigation.Apply(new Pose { position = Coordinates.ToSource(At(.45f, .6f, 1.6f)),
                    target = Coordinates.ToSource(At(-1f, -1.2f, 1.3f)), fovDegrees = 70 });
                yield return Wait(1.5f);
                yield return Shot("02e-window-close");
            }

            if (PressPoint("Infusion pump"))
            {
                yield return Wait(2.5f);
                yield return Shot("03-hotspot");
                if (Press(TrainingCards.Get(TrainingLanguage, "practice"), details))
                {
                    yield return Wait(15f, () => equipmentPractice != null && !busy);
                    yield return Wait(1.5f);
                    yield return Shot("04-training");
                    // Close-ups of the pump itself: door open with the set loaded, then closed and running.
                    var rig = equipmentPractice.Rig;
                    var pumpId = rig.Definitions[0].id;
                    foreach (var action in new[] { WorkplaceStudio.Core.EquipmentAction.TogglePower, WorkplaceStudio.Core.EquipmentAction.ToggleDoor,
                        WorkplaceStudio.Core.EquipmentAction.ToggleSet })
                        rig.Session.Execute(pumpId, action, out _);
                    yield return Wait(1.5f);
                    yield return Shot("04b-pump-open");
                    rig.Session.Execute(pumpId, WorkplaceStudio.Core.EquipmentAction.ToggleDoor, out _);
                    for (int i = 0; i < 4; i++) rig.Session.Execute(pumpId, WorkplaceStudio.Core.EquipmentAction.IncreaseRate, out _);
                    rig.Session.Execute(pumpId, WorkplaceStudio.Core.EquipmentAction.ToggleRun, out _);
                    yield return Wait(1.5f);
                    yield return Shot("04c-pump-running");
                    Press("←  Back to environment");
                    yield return Wait(1f);
                }
            }
            if (PressPoint("Bed controls"))
            {
                yield return Wait(2.5f);
                if (Press(TrainingCards.Get(TrainingLanguage, "practice"), details))
                {
                    yield return Wait(15f, () => equipmentPractice != null && !busy);
                    yield return Wait(1.5f);
                    yield return Shot("06-bed-training");
                    // Close-up of the foot end (brake pedals, handset with height keys), then the whole curtain.
                    var rig = equipmentPractice.Rig;
                    var bedId = rig.Definitions[0].id;
                    if (Press("Use the hand-rub stand", inspector))
                    {
                        rig.Session.Execute(bedId, EquipmentAction.ToggleBrake, out _);
                        rig.Session.Execute(bedId, EquipmentAction.ToggleRail, out _);
                        rig.Session.Execute(bedId, EquipmentAction.ToggleRail, out _);
                        yield return Wait(1.2f);
                        yield return Shot("06a-piko-curtain");
                        Press("Restart task", inspector);
                    }
                    var bed = rig.GetComponentInChildren<EquipmentTarget>().transform;
                    var handset = bed.Find("NR_Bed_Controls");
                    if (handset != null)
                    {
                        var foot = Vector3.ProjectOnPlane(handset.position - bed.position, Vector3.up).normalized;
                        var side = Vector3.Cross(Vector3.up, foot);
                        foreach (var action in new[] { WorkplaceStudio.Core.EquipmentAction.ToggleBrake, WorkplaceStudio.Core.EquipmentAction.RaiseBed,
                            WorkplaceStudio.Core.EquipmentAction.RaiseBed, WorkplaceStudio.Core.EquipmentAction.RaiseBed,
                            WorkplaceStudio.Core.EquipmentAction.RaiseBackrest, WorkplaceStudio.Core.EquipmentAction.RaiseBackrest })
                            rig.Session.Execute(bedId, action, out _);
                        var focus = handset.position + Vector3.down * .45f;
                        navigation.Apply(new Pose { position = Coordinates.ToSource(focus + foot * 1.6f + side * 1.2f + Vector3.up * .75f), target = Coordinates.ToSource(focus), fovDegrees = 50 });
                        yield return Wait(3f);
                        yield return Shot("06b-bed-raised");
                        rig.Session.Execute(bedId, WorkplaceStudio.Core.EquipmentAction.ToggleCurtain, out _);
                        navigation.Apply(new Pose { position = Coordinates.ToSource(bed.position + foot * 2.9f + side * 2.5f + Vector3.up * 2.45f),
                            target = Coordinates.ToSource(bed.position + Vector3.up * .5f), fovDegrees = 62 });
                        yield return Wait(3.5f);
                        yield return Shot("06c-curtain-closed");
                    }
                    Press("←  Back to environment");
                    yield return Wait(1f);
                }
            }
            // The newer devices: their spot in the room, the training room, then the device in use.
            IEnumerator Device(string hotspot, string prefix, Action<EquipmentRig, string> use, float settle)
            {
                // The previous training room must be fully closed and the environment reloaded first.
                yield return Wait(30f, () => equipmentPractice == null && navigation.Ready && !busy);
                yield return Wait(1f);
                if (!PressPoint(hotspot)) yield break;
                yield return Wait(2.5f);
                yield return Shot(prefix + "-room");
                if (!Press(TrainingCards.Get(TrainingLanguage, "practice"), details)) yield break;
                yield return Wait(15f, () => equipmentPractice != null && !busy);
                yield return Wait(1.5f);
                yield return Shot(prefix + "-training");
                var rig = equipmentPractice.Rig;
                use(rig, rig.Definitions[0].id);
                yield return Wait(settle);
                yield return Shot(prefix + "b-in-use");
                Press("←  Back to environment");
                yield return Wait(1f);
            }
            void Run(EquipmentRig rig, string id, params EquipmentAction[] actions) { foreach (var action in actions) rig.Session.Execute(id, action, out _); }
            yield return Device("Oxygen flowmeter", "07-oxygen", (rig, id) => Run(rig, id, EquipmentAction.ToggleFlowmeter, EquipmentAction.ToggleCannula,
                EquipmentAction.IncreaseFlow, EquipmentAction.IncreaseFlow), 1.5f);
            yield return Device("Waste containers", "09-waste", (rig, id) =>
            {
                for (int i = 0; i < 2; i++) Run(rig, id, WasteItems.ActionFor(WasteItems.Current(rig.Session.Read(id)).Bin));
            }, .35f);
            yield return Device("Blood pressure monitor", "10-bp", (rig, id) => Run(rig, id, EquipmentAction.ToggleCuff, EquipmentAction.StartMeasurement),
                EquipmentDisplay.MeasureSeconds + .8f);
            if (Press("Editor"))
            {
                yield return Wait(1f);
                yield return Shot("05-editor");

                // The device library: pick a device, aim the see-through copy, click to place it.
                bool Aim(Func<bool> wanted)
                {
                    var area = stage.worldBound;
                    for (float y = .92f; y > .2f; y -= .04f)
                        for (float x = .15f; x < .86f; x += .05f)
                        {
                            stagePointer = new Vector2(area.x + area.width * x, area.y + area.height * y);
                            Placer.Update();
                            if (Placer.Active && Placer.GhostVisible && wanted()) return true;
                        }
                    Debug.LogWarning("HUD tour: no spot for the device");
                    return false;
                }
                IEnumerator Pick(string kind)
                {
                    navigation.Apply(project.overview);
                    if (!Press("Library")) yield break;
                    yield return Wait(.4f);
                    itemPicker?.SwitchTab(PickerSection.Devices);
                    yield return Wait(.4f);
                    var tile = root.Q<Button>("library-" + kind);
                    if (tile == null) { Debug.LogWarning("HUD tour: no library card " + kind); yield break; }
                    tile.Focus();
                    using (var evt = NavigationSubmitEvent.GetPooled()) tile.SendEvent(evt);
                    yield return Wait(20f, () => !Placer.Active || Placer.Ready);
                }
                navigation.Apply(project.overview);
                Press("Library");
                yield return Wait(.6f);
                yield return Shot("11a-library");
                shell.HandleEscape();
                yield return Pick("pump");
                if (Placer.Active && Aim(() => Placer.Mount == DevicePlacement.Floor))
                {
                    yield return Wait(.2f);
                    yield return Shot("11b-pump-preview");
                    Placer.Commit();
                    itemPicker?.Close();
                    yield return Wait(1f);
                    yield return Shot("11c-pump-placed");
                    Press("Turn right 15°"); Press("Turn right 15°"); Press("Turn right 15°");
                    yield return Wait(.5f);
                    yield return Shot("11d-pump-turned");
                }
                yield return Pick("oxygen");
                if (Placer.Active && Aim(() => Placer.Mount == DevicePlacement.Wall))
                {
                    yield return Wait(.2f);
                    yield return Shot("11e-oxygen-preview");
                    Placer.Commit();
                    yield return Wait(1f);
                }
                yield return Pick("bed");
                if (Placer.Active && Aim(() => Placer.Mount == null && Placer.Problem != null && Placer.Problem.Contains("stands on the floor")))
                {
                    yield return Wait(.2f);
                    yield return Shot("11f-bed-not-on-wall");
                }
                Placer.Cancel(null);
                itemPicker?.Close();
                SaveProject();
                Debug.Log("HUD tour: library saved " + projectDirectory + " devices " + string.Join(",", project.equipment.Select(e => e.id)));
                if (Press("Exploration") && PressPoint("Infusion pump 2"))
                {
                    yield return Wait(2.5f);
                    yield return Shot("11g-library-pump-hotspot");
                    if (Press(TrainingCards.Get(TrainingLanguage, "practice"), details))
                    {
                        yield return Wait(15f, () => equipmentPractice != null && !busy);
                        yield return Wait(1.5f);
                        yield return Shot("11h-library-pump-training");
                        Press("←  Back to environment");
                        yield return Wait(30f, () => equipmentPractice == null && navigation.Ready && !busy);
                    }
                }
                if (projectDirectory != null)
                {
                    OpenSaved(projectDirectory);
                    yield return Wait(1f);
                    yield return Wait(60f, () => navigation.Ready && !busy);
                    yield return Wait(1.5f);
                    Debug.Log("HUD tour: reopened library devices " + string.Join(",", environment.Nodes.Keys.Where(k => k.StartsWith(DeviceLibrary.NodePrefix))));
                    if (PressPoint("Oxygen flowmeter 2"))
                    {
                        yield return Wait(2.5f);
                        yield return Shot("11i-reopened-oxygen");
                    }
                }
            }
            File.WriteAllText(Path.Combine(folder, "done.txt"), DateTime.Now.ToString("s"));
        }
    }
}
