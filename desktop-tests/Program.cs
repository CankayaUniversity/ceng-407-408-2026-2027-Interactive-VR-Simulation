using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using WorkplaceStudio.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

static partial class Program
{
    static int passed, failed;
    static string root, temporary, model;
    static void Check(bool condition, string message = "Assertion failed") { if (!condition) throw new Exception(message); }
    static void Reject(Action action) { try { action(); } catch { return; } throw new Exception("Invalid input was accepted"); }
    static void Test(string title, Action action)
    {
        try { action(); passed++; Console.WriteLine("PASS " + title); }
        catch (Exception error) { failed++; Console.WriteLine("FAIL " + title + ": " + error.Message); }
    }
    static TrainingProject Sample() => new TrainingProject
    {
        id = "test", title = "Test project", environmentId = "test-environment", modelFile = "environment.glb", modelSha256 = GlbFiles.Sha256(model),
        editor = new EditorDocument { environmentId = "test-environment", modelUrl = "/test.glb", zones = new List<Area>
        {
            new Area { id = "root", title = "Root", environmentId = "test-environment", order = 0 },
            new Area { id = "child", title = "Child", environmentId = "test-environment", parentZoneId = "root", order = 0 },
            new Area { id = "grandchild", title = "Grandchild", environmentId = "test-environment", parentZoneId = "child", order = 0 },
        }, hotspots = new List<Hotspot> { new Hotspot { id = "point", title = "Point", description = "Original note", zoneId = "child", position = new[] { 1f, 2f, 3f } } } }
    };
    static void WriteGlb(string file, string json)
    {
        var bytes = Encoding.UTF8.GetBytes(json); var padded = new byte[(bytes.Length + 3) / 4 * 4];
        for (int i = 0; i < padded.Length; i++) padded[i] = i < bytes.Length ? bytes[i] : (byte)32;
        using (var writer = new BinaryWriter(File.Create(file)))
        {
            writer.Write(0x46546C67u); writer.Write(2u); writer.Write((uint)(12 + 8 + padded.Length + 8 + 4));
            writer.Write((uint)padded.Length); writer.Write(0x4E4F534Au); writer.Write(padded); writer.Write(4u); writer.Write(0x004E4942u); writer.Write(0u);
        }
    }
    static int Main(string[] args)
    {
        root = Path.GetFullPath(args.Length > 0 ? args[0] : Directory.GetCurrentDirectory());
        var tempBase = args.Length > 1 && !string.IsNullOrWhiteSpace(args[1])
            ? Path.GetFullPath(args[1]) : Path.Combine(root, "Builds", "DesktopCoreTests");
        temporary = Path.Combine(tempBase, Guid.NewGuid().ToString("N")); Directory.CreateDirectory(temporary);
        // No test may read or write the owner's real Studio data or keys: every path under StudioPaths.DataRoot lands here.
        Environment.SetEnvironmentVariable(StudioPaths.DataVariable, Path.Combine(temporary, "studio-data"));
        model = Path.Combine(temporary, "model.glb"); WriteGlb(model, "{\"asset\":{\"version\":\"2.0\"},\"buffers\":[{\"byteLength\":4}]}");
        Test("valid self-contained GLB header and digest", () => GlbFiles.Verify(model, GlbFiles.Sha256(model)));
        Test("LFS pointer and truncated GLB are rejected", () =>
        {
            var pointer = Path.Combine(temporary, "pointer.glb"); File.WriteAllText(pointer, "version https://git-lfs.github.com/spec/v1\noid sha256:invalid\nsize 999\n"); Reject(() => GlbFiles.Validate(pointer));
            var truncated = Path.Combine(temporary, "truncated.glb"); File.WriteAllBytes(truncated, File.ReadAllBytes(model).Take(25).ToArray()); Reject(() => GlbFiles.Validate(truncated));
        });
        Test("remote, relative and data URI dependencies are denied", () =>
        {
            // Build drive prefixes at run time so tests hold no literal absolute path (test_no_absolute_paths).
            foreach (var uri in new[] { "https://example.com/image.jpg", "../outside.bin", "file:///" + "C" + ":/secret", "data:application/octet-stream;base64,AAAA" })
            {
                var file = Path.Combine(temporary, "external.glb"); WriteGlb(file, "{\"asset\":{\"version\":\"2.0\"},\"buffers\":[{\"byteLength\":4,\"uri\":" + Newtonsoft.Json.JsonConvert.SerializeObject(uri) + "}]}"); Reject(() => GlbFiles.Validate(file));
            }
        });
        Test("project JSON round-trips source-space coordinates and hierarchy", () =>
        {
            var project = Sample(); var reread = TrainingJson.Read<TrainingProject>(TrainingJson.Write(project)); TrainingValidation.Project(reread);
            Check(reread.editor.hotspots[0].position.SequenceEqual(new[] { 1f, 2f, 3f })); Check(reread.editor.zones[2].parentZoneId == "child");
        });
        Test("unknown versions, nonfinite vectors and duplicate IDs are rejected", () =>
        {
            var p = Sample(); p.formatVersion = 3; Reject(() => TrainingValidation.Project(p));
            p = Sample(); p.editor.hotspots[0].position[0] = float.NaN; Reject(() => TrainingValidation.Project(p));
            p = Sample(); p.editor.zones.Add(p.editor.zones[0]); Reject(() => TrainingValidation.Project(p));
            p = Sample(); p.overview.target = p.overview.position; Reject(() => TrainingValidation.Project(p));
        });
        Test("hierarchy cycles, missing parents and cross-environment areas are rejected", () =>
        {
            var p = Sample(); p.editor.zones[0].parentZoneId = "grandchild"; Reject(() => TrainingValidation.Project(p));
            p = Sample(); p.editor.zones[1].parentZoneId = "missing"; Reject(() => TrainingValidation.Project(p));
            p = Sample(); p.editor.zones[1].environmentId = "cockpit"; Reject(() => TrainingValidation.Project(p));
        });
        Test("moving a parent under its descendant leaves existing data intact", () =>
        {
            var p = Sample(); var before = TrainingJson.Write(p); Reject(() => AreaHierarchy.Move(p.editor, "root", "grandchild")); Check(TrainingJson.Write(p) == before);
        });
        Test("saving an existing area under the same parent preserves sibling order", () =>
        {
            var p = Sample(); p.editor.zones[0].order = null;
            var before = TrainingJson.Write(p); AreaHierarchy.Move(p.editor, "root", null);
            Check(TrainingJson.Write(p) == before);
            p.editor.zones[1].order = 4; before = TrainingJson.Write(p);
            AreaHierarchy.Move(p.editor, "child", "root"); Check(TrainingJson.Write(p) == before);
        });
        Test("reparenting appends after siblings with legacy implicit ordering", () =>
        {
            var p = Sample(); p.editor.zones[1].order = null;
            p.editor.zones.Add(new Area { id = "peer", title = "Peer", environmentId = "test-environment", parentZoneId = "root" });
            AreaHierarchy.Move(p.editor, "grandchild", "root"); TrainingValidation.Project(p);
            Check(AreaHierarchy.Children(p.editor, "root").Select(a => a.id).SequenceEqual(new[] { "child", "peer", "grandchild" }));
        });
        Test("removing an area reparents direct children and points without deleting deeper content", () =>
        {
            var p = Sample(); AreaHierarchy.Remove(p.editor, "child"); TrainingValidation.Project(p);
            Check(p.editor.zones.Count == 2); Check(p.editor.zones[1].parentZoneId == "root"); Check(p.editor.hotspots[0].zoneId == "root"); Check(p.editor.hotspots[0].id == "point");
        });
        Test("path resolution blocks traversal, absolute paths and prefix siblings", () =>
        {
            foreach (var path in new[] { "../outside.glb", "assets/../../outside.glb", "C" + ":\\secret.glb", "https://example.com/model.glb", "/etc/model.glb", "assets//model.glb" }) Reject(() => LocalPaths.Resolve(temporary, path));
            Check(LocalPaths.Resolve(temporary, "assets/model.glb").StartsWith(temporary + Path.DirectorySeparatorChar));
        });
        Test("save and reopen portable project verifies copied GLB and preserves source", () =>
        {
            var folder = Path.Combine(temporary, "saved"); var p = Sample(); ProjectStore.Save(folder, p, model);
            var read = ProjectStore.Open(folder); Check(read.title == p.title); Check(read.editor.hotspots[0].description == "Original note");
            Check(read.modelFile.StartsWith("assets/")); Check(p.modelFile == "environment.glb"); Check(File.Exists(model));
        });
        Test("hotspot video files travel with the project and previous manifests keep their assets", () =>
        {
            var staging = Path.Combine(temporary, "video-staging");
            var source = Path.Combine(temporary, "demo.mp4");
            var bytes = new byte[] { 3, 5, 7, 9 };
            File.WriteAllBytes(source, bytes);
            var p = Sample();
            var spot = p.editor.hotspots.Single();
            spot.video = HotspotVideo.StageLocal(source, staging);
            File.Delete(source);
            var folder = Path.Combine(temporary, "with-video");
            ProjectStore.Save(folder, p, model, staging);
            var stored = ProjectStore.Open(folder).editor.hotspots.Single().video;
            Check(stored.name == "demo.mp4" && stored.LocalFile == spot.video.LocalFile);
            Check(File.ReadAllBytes(LocalPaths.Resolve(folder, stored.LocalFile)).SequenceEqual(bytes));
            spot.video = HotspotVideo.FromYoutube("https://youtu.be/M7lc1UVf-VE?t=15");
            ProjectStore.Save(folder, p, model);
            Check(ProjectStore.Open(folder).editor.hotspots.Single().video.youtubeId == "M7lc1UVf-VE");
            var previous = TrainingJson.Read<TrainingProject>(File.ReadAllText(Path.Combine(folder, "project.previous.json")));
            Check(File.Exists(LocalPaths.Resolve(folder, previous.editor.hotspots.Single().video.LocalFile)));
        });
        Test("YouTube references accept video links and reject other domains and invalid IDs", () =>
        {
            foreach (var link in new[] { "https://www.youtube.com/watch?feature=share&v=M7lc1UVf-VE",
                "https://youtu.be/M7lc1UVf-VE", "https://www.youtube.com/shorts/M7lc1UVf-VE", "https://www.youtube-nocookie.com/embed/M7lc1UVf-VE" })
                Check(HotspotVideo.FromYoutube(link).youtubeId == "M7lc1UVf-VE");
            foreach (var link in new[] { "https://youtube.com.example.org/watch?v=M7lc1UVf-VE",
                "https://www.youtube.com/watch?v=short", "file:///" + "C" + ":/M7lc1UVf-VE", "https://www.youtube.com/playlist?list=M7lc1UVf-VE" })
                Reject(() => HotspotVideo.FromYoutube(link));
        });
        Test("second save keeps a valid previous manifest", () =>
        {
            var folder = Path.Combine(temporary, "backup"); var p = Sample(); ProjectStore.Save(folder, p, model); p.title = "Updated"; ProjectStore.Save(folder, p, model);
            Check(ProjectStore.Open(folder).title == "Updated"); var previous = TrainingJson.Read<TrainingProject>(File.ReadAllText(Path.Combine(folder, "project.previous.json"))); Check(previous.title == "Test project");
        });
        Test("bad input never overwrites an existing saved project", () =>
        {
            var folder = Path.Combine(temporary, "preserved"); var p = Sample(); ProjectStore.Save(folder, p, model); var before = File.ReadAllText(Path.Combine(folder, "project.json"));
            p.editor.zones[0].parentZoneId = "grandchild"; Reject(() => ProjectStore.Save(folder, p, model)); Check(File.ReadAllText(Path.Combine(folder, "project.json")) == before);
        });
        Test("corrupted project assets are detected without rewriting metadata", () =>
        {
            var folder = Path.Combine(temporary, "corrupt"); ProjectStore.Save(folder, Sample(), model); var before = File.ReadAllText(Path.Combine(folder, "project.json"));
            var p = TrainingJson.Read<TrainingProject>(before); File.WriteAllText(LocalPaths.Resolve(folder, p.modelFile), "corrupted"); Reject(() => ProjectStore.Open(folder)); Check(File.ReadAllText(Path.Combine(folder, "project.json")) == before);
        });
        var catalogueFile = Path.Combine(root, "Assets", "_Project", "Desktop", "Resources", "DesktopCatalogue.json");
        Test("combined-final catalogue validates with ten hospital areas and source points", () =>
        {
            var catalogue = TrainingJson.Read<Catalogue>(File.ReadAllText(catalogueFile)); Check(catalogue.environments.Count == 3);
            foreach (var project in catalogue.environments) TrainingValidation.Project(project);
            var hospital = catalogue.environments.Find(p => p.environmentId == "charite-operating-room");
            Check(hospital.editor.zones.Count == 10 && hospital.editor.hotspots.Count == 10); Check(hospital.editor.hotspots[0].title == "Patient bed socket");
            Check(hospital.editor.hotspots[0].position[1] > 1); Check(hospital.editor.hotspots.All(s => hospital.editor.zones.Any(a => a.id == s.zoneId)));
        });
        var nursing = TrainingJson.Read<Catalogue>(File.ReadAllText(catalogueFile)).environments.Find(p => p.environmentId == "nursing-skills-room");
        Test("nursing room preserves equipment bindings and moving hotspot anchors on save/reopen", () =>
        {
            TrainingValidation.Project(nursing); Check(nursing.equipment.Count == 7); Check(nursing.editor.hotspots.Count == 7);
            var folder = Path.Combine(temporary, "nursing"); ProjectStore.Save(folder, nursing, Path.Combine(root, nursing.editor.modelUrl));
            var reopened = ProjectStore.Open(folder);
            Check(reopened.equipment.Select(e => e.id).SequenceEqual(nursing.equipment.Select(e => e.id)));
            Check(reopened.editor.hotspots.All(p => p.targetPosition != null && p.targetNode != null));
            // Saved as formatVersion 2: the lesson and its exam twin became one training with an exam step.
            Check(reopened.formatVersion == 2 && reopened.bedTrainings.Count == 0);
            var lesson = reopened.trainings.Single(t => t.steps[0].target == "bed-01").steps.Single();
            Check(lesson.action == BedTask.Backrest && lesson.value == 30 && lesson.exam);
            Check(lesson.text.en == nursing.bedTrainings.Single().patientRequest);
        });
        Test("legacy shared scenarios become independent exams and are saved as trainings", () =>
        {
            var old = Newtonsoft.Json.Linq.JObject.Parse(TrainingJson.Write(nursing));
            old["bedTrainings"] = Newtonsoft.Json.Linq.JArray.FromObject(nursing.bedTrainings);
            var migrated = TrainingJson.Read<TrainingProject>(old.ToString());
            var training = migrated.bedTrainings.Single();
            var exam = migrated.bedExams.Single();
            Check(training.title == exam.title && training.patientRequest == exam.patientRequest);
            Check(training.equipmentId == exam.equipmentId && training.targetDegrees == exam.targetDegrees);
            exam.targetDegrees = 45;
            Check(training.targetDegrees == 30);
            var folder = Path.Combine(temporary, "independent-exams");
            ProjectStore.Save(folder, migrated, Path.Combine(root, nursing.editor.modelUrl));
            var saved = ProjectStore.Open(folder);
            var bed = saved.trainings.Where(t => t.steps[0].target == "bed-01").ToList();
            Check(bed.Count == 2 && bed.Single(t => t.steps[0].exam).steps[0].value == 45 && bed.Single(t => !t.steps[0].exam).steps[0].value == 30);
        });
        Test("bed training requires a reachable target and starts without a learner action", () =>
        {
            var p = TrainingJson.Clone(nursing);
            p.bedTrainings[0].targetDegrees = 20; Reject(() => TrainingValidation.Project(p));
            p.bedTrainings[0].targetDegrees = 30; p.bedTrainings[0].equipmentId = "monitor-01";
            Reject(() => TrainingValidation.Project(p));
            var session = new EquipmentSession(nursing.equipment);
            session.Execute("bed-01", EquipmentAction.ToggleRail, out _);
            var events = new List<EquipmentEvent>(); session.Performed += events.Add;
            session.StartBedTraining("bed-01");
            Check(events.Count == 0 && session.Read("bed-01").BackrestDegrees == 0 && session.Read("bed-01").RailLowered);
        });
        Test("equipment metadata rejects duplicate IDs and malformed moving anchors", () =>
        {
            var p = TrainingJson.Clone(nursing); p.equipment[1].id = p.equipment[0].id; Reject(() => TrainingValidation.Project(p));
            p = TrainingJson.Clone(nursing); p.editor.hotspots[0].targetPosition = new[] { float.NaN, 0, 0 }; Reject(() => TrainingValidation.Project(p));
        });
        Test("pump guards reject impossible actions without emitting lesson events", () =>
        {
            var session = new EquipmentSession(nursing.equipment); var events = new List<EquipmentEvent>(); session.Performed += events.Add;
            var rejected = new List<EquipmentRejection>(); session.Rejected += rejected.Add;
            Check(!session.Execute("pump-01", EquipmentAction.ToggleRun, out _)); Check(events.Count == 0);
            Check(session.Execute("pump-01", EquipmentAction.TogglePower, out _));
            Check(!session.Execute("pump-01", EquipmentAction.ToggleSet, out _));
            Check(session.Execute("pump-01", EquipmentAction.ToggleDoor, out _));
            Check(!session.Execute("pump-01", EquipmentAction.ToggleRun, out _));
            Check(session.Execute("pump-01", EquipmentAction.ToggleSet, out _));
            Check(session.Execute("pump-01", EquipmentAction.ToggleDoor, out _));
            Check(!session.Execute("pump-01", EquipmentAction.ToggleRun, out var noRate) && noRate.Contains("rate"));
            for (int i = 0; i < 4; i++) Check(session.Execute("pump-01", EquipmentAction.IncreaseRate, out _));
            Check(session.Read("pump-01").RateMlPerHour == 100);
            Check(session.Execute("pump-01", EquipmentAction.ToggleRun, out _));
            Check(!session.Execute("pump-01", EquipmentAction.ToggleDoor, out _));
            Check(!session.Execute("pump-01", EquipmentAction.IncreaseRate, out _));
            Check(session.Execute("pump-01", EquipmentAction.TogglePower, out _)); Check(!session.Read("pump-01").Running);
            Check(events.Select(e => e.Sequence).SequenceEqual(Enumerable.Range(1, 10).Select(n => (long)n)));
            Check(!events[0].Before.Powered && events[0].After.Powered && events[8].After.Running);
            Check(rejected.Count == 6 && rejected.All(r => r.EquipmentId == "pump-01" && r.Reason.Length > 0));
            // Unsupported controls are not learner mistakes.
            Check(!session.Execute("pump-01", EquipmentAction.RaiseBackrest, out _)); Check(rejected.Count == 6);
        });
        Test("monitor alarm demo rotates parameters, silences and resets to normal values", () =>
        {
            var session = new EquipmentSession(nursing.equipment);
            var normal = session.Read("monitor-01");
            Check(normal.Powered && normal.Alarm == null && normal.HeartRate == 72 && normal.SpO2 == 98 && normal.RespirationRate == 16);
            Check(!session.Execute("monitor-01", EquipmentAction.SilenceAlarm, out _));
            var seen = new List<string>();
            for (int i = 0; i < 3; i++)
            {
                Check(session.Execute("monitor-01", EquipmentAction.StartAlarmDemo, out _));
                var s = session.Read("monitor-01"); seen.Add(s.Alarm);
                Check(!s.AlarmSilenced && (s.SpO2 < 90 || s.HeartRate > 120 || s.RespirationRate > 24));
                Check(!session.Execute("monitor-01", EquipmentAction.StartAlarmDemo, out _));
                Check(session.Execute("monitor-01", EquipmentAction.SilenceAlarm, out _)); Check(session.Read("monitor-01").AlarmSilenced);
                Check(!session.Execute("monitor-01", EquipmentAction.SilenceAlarm, out _));
                Check(session.Execute("monitor-01", EquipmentAction.Reset, out _));
                Check(session.Read("monitor-01").Alarm == null && session.Read("monitor-01").SpO2 == 98);
            }
            Check(seen.Distinct().Count() == 3);
            Check(session.Execute("monitor-01", EquipmentAction.TogglePower, out _));
            Check(!session.Execute("monitor-01", EquipmentAction.StartAlarmDemo, out _));
        });
        Test("pump practice guide follows the safe start order and counts blocked actions", () =>
        {
            var session = new EquipmentSession(nursing.equipment);
            var guide = (PumpPracticeGuide)EquipmentPracticeGuide.For(nursing.equipment.Find(e => e.id == "pump-01"));
            session.Performed += e => guide.Observe(e, 0); session.Rejected += guide.Reject;
            guide.Start(session.Read("pump-01"));
            Check(guide.Steps.Count == 6 && guide.CurrentStep == 0 && !guide.Completed && guide.Hygiene == HandHygiene.None);
            Check(!guide.CleanHands(session.Read("pump-01")));
            session.Execute("pump-01", EquipmentAction.ToggleRun, out _); Check(guide.Mistakes == 1 && guide.Feedback != null);
            session.Execute("pump-01", EquipmentAction.TogglePower, out _); Check(guide.CurrentStep == 1 && guide.Mistakes == 1);
            session.Execute("pump-01", EquipmentAction.ToggleDoor, out _); Check(guide.CurrentStep == 2 && guide.Mistakes == 1);
            session.Execute("pump-01", EquipmentAction.ToggleSet, out _); Check(guide.CurrentStep == 3);
            session.Execute("pump-01", EquipmentAction.ToggleDoor, out _); Check(guide.CurrentStep == 4);
            for (int i = 0; i < 5; i++) session.Execute("pump-01", EquipmentAction.IncreaseRate, out _);
            session.Execute("pump-01", EquipmentAction.ToggleRun, out _);
            Check(!guide.Completed && guide.Mistakes == 2 && guide.CurrentStep == 4, "Running at the wrong rate must not complete the task.");
            session.Execute("pump-01", EquipmentAction.ToggleRun, out _); session.Execute("pump-01", EquipmentAction.DecreaseRate, out _);
            session.Execute("pump-01", EquipmentAction.ToggleRun, out _);
            Check(guide.Completed && guide.CurrentStep == 6 && guide.Mistakes == 2 && guide.Feedback.Contains("2"));
            session.Execute("pump-01", EquipmentAction.TogglePower, out _); Check(guide.Completed, "A completed task stays completed.");
            session.Execute("pump-01", EquipmentAction.Reset, out _); guide.Start(session.Read("pump-01"));
            Check(!guide.Completed && guide.Mistakes == 0 && guide.CurrentStep == 0 && !guide.HandsClean);
        });
        Test("monitor practice guide asks for the abnormal value before silencing completes", () =>
        {
            var session = new EquipmentSession(nursing.equipment);
            var guide = (MonitorPracticeGuide)EquipmentPracticeGuide.For(nursing.equipment.Find(e => e.id == "monitor-01"));
            session.Performed += e => guide.Observe(e, 0); session.Rejected += guide.Reject;
            guide.Start(session.Read("monitor-01"));
            Check(guide.CurrentStep == 0 && guide.CleanHands(session.Read("monitor-01")) && guide.CurrentStep == 2 && guide.Choices.Count == 0);
            session.Execute("monitor-01", EquipmentAction.StartAlarmDemo, out _);
            var alarm = session.Read("monitor-01").Alarm;
            Check(guide.CurrentStep == 3 && guide.Choices.Count == 3);
            var wrong = guide.Choices.First(c => c.Id != alarm).Id;
            Check(!guide.Answer(wrong, session.Read("monitor-01")) && guide.Mistakes == 1);
            Check(guide.Answer(alarm, session.Read("monitor-01")) && guide.CurrentStep == 4 && guide.Choices.Count == 0);
            session.Execute("monitor-01", EquipmentAction.SilenceAlarm, out _); Check(guide.CurrentStep == 5);
            session.Execute("monitor-01", EquipmentAction.Reset, out _);
            Check(guide.Completed && guide.Mistakes == 1);
            // Clearing an alarm before silencing it restarts the alarm steps and counts a mistake.
            guide.Start(session.Read("monitor-01"));
            guide.CleanHands(session.Read("monitor-01"));
            session.Execute("monitor-01", EquipmentAction.StartAlarmDemo, out _);
            session.Execute("monitor-01", EquipmentAction.Reset, out _);
            Check(!guide.Completed && guide.CurrentStep == 2 && guide.Mistakes == 1);
        });
        Test("call practice guide measures the response time from call to acknowledgement", () =>
        {
            var session = new EquipmentSession(nursing.equipment);
            var guide = (CallPracticeGuide)EquipmentPracticeGuide.For(nursing.equipment.Find(e => e.id == "call-01"));
            double clock = 10;
            session.Performed += e => guide.Observe(e, clock); session.Rejected += guide.Reject;
            guide.Start(session.Read("call-01"));
            session.Execute("call-01", EquipmentAction.Acknowledge, out _); Check(guide.Mistakes == 1 && guide.CurrentStep == 0);
            session.Execute("call-01", EquipmentAction.Call, out _); Check(guide.CurrentStep == 1);
            clock = 13.5;
            session.Execute("call-01", EquipmentAction.Acknowledge, out _);
            Check(guide.Completed && Math.Abs(guide.ResponseSeconds.Value - 3.5) < 1e-9 && guide.Feedback.Contains("3.5"));
        });
        Test("room beds start parked; practice beds need the brake before any adjustment", () =>
        {
            var room = new EquipmentSession(nursing.equipment).Read("bed-01");
            Check(room.BrakeLocked && room.BedHeight == 0 && !room.CurtainClosed && room.BackrestDegrees == 15);
            var session = new EquipmentSession(nursing.equipment, practice: true);
            var start = session.Read("bed-01");
            Check(!start.BrakeLocked && start.BedHeight == 0 && !start.CurtainClosed && start.BackrestDegrees == 0);
            var rejected = new List<EquipmentRejection>(); session.Rejected += rejected.Add;
            Check(!session.Execute("bed-01", EquipmentAction.RaiseBed, out var brakeFirst) && brakeFirst.Contains("brake"));
            Check(!session.Execute("bed-01", EquipmentAction.RaiseBackrest, out _));
            Check(session.Execute("bed-01", EquipmentAction.ToggleRail, out _) && session.Execute("bed-01", EquipmentAction.ToggleCurtain, out _));
            Check(session.Execute("bed-01", EquipmentAction.ToggleBrake, out _));
            Check(!session.Execute("bed-01", EquipmentAction.LowerBed, out _));
            for (int i = 0; i < 5; i++) session.Execute("bed-01", EquipmentAction.RaiseBed, out _);
            Check(session.Read("bed-01").BedHeight == EquipmentSession.MaximumBedHeight && rejected.Count == 5);
            Check(!EquipmentSession.Supports("pump", EquipmentAction.ToggleBrake) && EquipmentSession.Supports("bed", EquipmentAction.ToggleCurtain));
            Check(session.Execute("bed-01", EquipmentAction.Reset, out _));
            var reset = session.Read("bed-01");
            Check(!reset.BrakeLocked && reset.BedHeight == 0 && !reset.CurtainClosed && reset.BackrestDegrees == 0);
        });
        Test("bed practice guide prepares the bed privately and leaves it low", () =>
        {
            var session = new EquipmentSession(nursing.equipment, practice: true);
            var guide = (BedPracticeGuide)EquipmentPracticeGuide.For(nursing.equipment.Find(e => e.id == "bed-01"));
            session.Performed += e => guide.Observe(e, 0); session.Rejected += guide.Reject;
            guide.Start(session.Read("bed-01"));
            Check(guide.Steps.Count == 7 && guide.CurrentStep == 0);
            session.Execute("bed-01", EquipmentAction.RaiseBed, out _); Check(guide.Mistakes == 1 && guide.Feedback.Contains("brake"));
            Check(guide.CleanHands(session.Read("bed-01")) && guide.CurrentStep == 1);
            session.Execute("bed-01", EquipmentAction.ToggleBrake, out _); Check(guide.CurrentStep == 2);
            session.Execute("bed-01", EquipmentAction.ToggleCurtain, out _); Check(guide.CurrentStep == 3);
            for (int i = 0; i < 3; i++) session.Execute("bed-01", EquipmentAction.RaiseBed, out _);
            Check(guide.CurrentStep == 4);
            session.Execute("bed-01", EquipmentAction.RaiseBackrest, out _); session.Execute("bed-01", EquipmentAction.RaiseBackrest, out _);
            Check(guide.CurrentStep == 5);
            // Opening the curtain in the middle of the procedure is a mistake.
            session.Execute("bed-01", EquipmentAction.ToggleCurtain, out _); Check(guide.Mistakes == 2);
            session.Execute("bed-01", EquipmentAction.ToggleCurtain, out _);
            for (int i = 0; i < 3; i++) session.Execute("bed-01", EquipmentAction.LowerBed, out _);
            Check(guide.CurrentStep == 6 && !guide.Completed);
            session.Execute("bed-01", EquipmentAction.ToggleCurtain, out _);
            Check(guide.Completed && guide.Mistakes == 2 && guide.Feedback.Contains("2"));
            session.Execute("bed-01", EquipmentAction.Reset, out _); guide.Start(session.Read("bed-01"));
            Check(!guide.Completed && guide.CurrentStep == 0 && guide.Mistakes == 0);
        });
        Test("an instructor's bed task: own order and settings, saved with the project", () =>
        {
            var p = TrainingJson.Clone(nursing);
            var bed = p.equipment.Find(e => e.id == "bed-01");
            Check(bed.task == null && BedTask.IsDefault(((BedPracticeGuide)EquipmentPracticeGuide.For(bed)).Task));
            // Brake, then the backrest to 60°, then clean hands, then the highest bed position.
            bed.task = new List<PracticeTaskStep> { new PracticeTaskStep(BedTask.LockBrake), new PracticeTaskStep(BedTask.Backrest, 60),
                new PracticeTaskStep(BedTask.CleanHands), new PracticeTaskStep(BedTask.BedHeight, EquipmentSession.MaximumBedHeight) };
            TrainingValidation.Project(p);
            var reopened = TrainingJson.Clone(p).equipment.Find(e => e.id == "bed-01");
            Check(reopened.task.Count == 4 && reopened.task[1].action == BedTask.Backrest && reopened.task[1].value == 60);
            Check(TrainingJson.Clone(nursing).equipment.Find(e => e.id == "bed-01").task == null, "The catalogue keeps the standard task.");

            var session = new EquipmentSession(p.equipment, practice: true);
            var guide = (BedPracticeGuide)EquipmentPracticeGuide.For(reopened);
            session.Performed += e => guide.Observe(e, 0); session.Rejected += guide.Reject;
            guide.Start(session.Read("bed-01"));
            Check(guide.Custom && guide.Steps.Count == 4 && guide.Steps[1].Contains("60°") && guide.UsesHandRub && !guide.StartsWithHandRub);
            session.Execute("bed-01", EquipmentAction.ToggleBrake, out _); Check(guide.CurrentStep == 1 && guide.Mistakes == 0);
            for (int i = 0; i < 4; i++) session.Execute("bed-01", EquipmentAction.RaiseBackrest, out _);
            Check(guide.CurrentStep == 2);
            // Hands must be cleaned before going on; using the bed first is one mistake.
            session.Execute("bed-01", EquipmentAction.RaiseBed, out _); Check(guide.Mistakes == 1 && guide.CurrentStep == 2);
            Check(guide.CleanHands(session.Read("bed-01")) && guide.CurrentStep == 3);
            // Releasing the brake while the task still needs it locked is a mistake.
            session.Execute("bed-01", EquipmentAction.ToggleBrake, out _); Check(guide.Mistakes == 2);
            session.Execute("bed-01", EquipmentAction.ToggleBrake, out _);
            session.Execute("bed-01", EquipmentAction.RaiseBed, out _); session.Execute("bed-01", EquipmentAction.RaiseBed, out _);
            Check(guide.Completed && guide.Mistakes == 2 && guide.Feedback.Contains("2"));

            // 90° is reachable; the editor points out steps that are already done and a bed moved with the brake released.
            Check(BedTask.Type(BedTask.Backrest).Values.Contains(90) && BedTask.Type(BedTask.BedHeight).Values.Count == 4);
            var warnings = BedTask.Warnings(new[] { new PracticeTaskStep(BedTask.OpenCurtain), new PracticeTaskStep(BedTask.Backrest, 45) });
            Check(warnings.Any(w => w.Step == 0 && w.Text.Contains("already")) && warnings.Any(w => w.Step == 1 && w.Text.Contains("brake"))
                && warnings.Any(w => w.Step == -1));
            Check(!BedTask.Warnings(BedTask.Default()).Any());
            bed.task = new List<PracticeTaskStep> { new PracticeTaskStep(BedTask.Backrest, 20) }; Reject(() => TrainingValidation.Project(p));
            bed.task = new List<PracticeTaskStep>(); Reject(() => TrainingValidation.Project(p));
            bed.task = new List<PracticeTaskStep> { new PracticeTaskStep("fly") }; Reject(() => TrainingValidation.Project(p));
            bed.task = null; p.equipment.Find(e => e.kind == "monitor").task = BedTask.Default(); Reject(() => TrainingValidation.Project(p));
        });
        Test("bench supply holds its current limit and bench oscilloscope catches the test signal", () =>
        {
            var bench = new EquipmentSession(new List<EquipmentDefinition>
            {
                new EquipmentDefinition { id = "supply-01", kind = BenchDevices.Supply }, new EquipmentDefinition { id = "scope-01", kind = BenchDevices.Scope }
            }, practice: true);
            Check(!bench.Execute("supply-01", EquipmentAction.VoltageUp, out _), "A device that is off takes no setting.");
            Check(bench.Execute("supply-01", EquipmentAction.TogglePower, out _) && bench.Execute("supply-01", EquipmentAction.ToggleLoad, out _));
            var free = BenchDevices.Output(bench.Read("supply-01"));
            Check(free.millivolts == 12000 && free.milliamps == 240 && !free.limited);
            for (int i = 0; i < 9; i++) bench.Execute("supply-01", EquipmentAction.CurrentDown, out _);
            var held = BenchDevices.Output(bench.Read("supply-01"));
            Check(held.limited && held.milliamps == 100 && held.millivolts == 5000);
            bench.Execute("scope-01", EquipmentAction.TogglePower, out _);
            Check(!bench.Execute("scope-01", EquipmentAction.AutoSet, out _), "There is no signal without the probe.");
            Check(bench.Execute("scope-01", EquipmentAction.ToggleProbe, out _) && !BenchDevices.Triggered(bench.Read("scope-01")));
            Check(bench.Execute("scope-01", EquipmentAction.AutoSet, out _) && BenchDevices.Triggered(bench.Read("scope-01")));
        });

        Test("the device library offers all eight devices and places them in a project", () =>
        {
            // Bench devices are part of their room's model, so the library does not offer them.
            Check(DeviceLibrary.All.Select(d => d.Kind).OrderBy(k => k).SequenceEqual(EquipmentSession.Kinds.Where(k => !BenchDevices.Is(k)).OrderBy(k => k)));
            var p = TrainingJson.Clone(nursing);
            var floor = new DevicePlacement { position = new[] { 1f, 0, 2f }, yawDegrees = 90, mount = DevicePlacement.Floor };
            var wall = new DevicePlacement { position = new[] { -3f, 1.4f, 0f }, yawDegrees = -90, mount = DevicePlacement.Wall };
            var pump = DeviceLibrary.Create(DeviceLibrary.Find("pump"), p.equipment, floor);
            Check(pump.id == "pump-02" && pump.title == "Infusion pump 2" && pump.nodeName == "LIB_pump-02" && pump.motionNode == "NR_Pump_Door");
            p.equipment.Add(pump);
            var second = DeviceLibrary.Create(DeviceLibrary.Find("pump"), p.equipment, wall);
            Check(second.id == "pump-03" && second.title == "Infusion pump 3");
            p.equipment.Add(second);
            p.equipment.Add(DeviceLibrary.Create(DeviceLibrary.Find("oxygen"), p.equipment, wall));
            TrainingValidation.Project(p);
            var reopened = TrainingJson.Clone(p).equipment.Single(e => e.id == "pump-02");
            Check(reopened.library == "pump" && reopened.placement.mount == "floor" && reopened.placement.yawDegrees == 90 && reopened.placement.position[2] == 2f);
            Check(!TrainingJson.Write(nursing).Contains("placement"), "Room devices keep their old format.");
            // The new device has its own state and training.
            var session = new EquipmentSession(nursing.equipment, practice: true);
            session.Add(pump);
            Check(session.Execute("pump-02", EquipmentAction.TogglePower, out _) && session.Read("pump-02").Powered && !session.Read("pump-01").Powered);
            session.Remove("pump-02");
            Check(session.Read("pump-02") == null);
            Check(EquipmentPracticeGuide.For(pump) is PumpPracticeGuide);

            void Bad(Action<EquipmentDefinition> change)
            {
                var copy = TrainingJson.Clone(p);
                change(copy.equipment.Single(e => e.id == "pump-02"));
                Reject(() => TrainingValidation.Project(copy));
            }
            Bad(d => d.placement = null);
            Bad(d => d.placement.position = new[] { float.NaN, 0, 0 });
            Bad(d => d.library = "ventilator");
            Bad(d => d.kind = "monitor");
            Bad(d => d.nodeName = "NR_Pump");
            Bad(d => d.screenNode = "Something else");
            Bad(d => { d.library = "bed"; d.kind = "bed"; d.screenNode = null; d.motionNode = "NR_Bed_Backrest"; d.auxiliaryNode = "NR_Bed_Rail"; d.placement.mount = "wall"; });
            var copy2 = TrainingJson.Clone(p);
            copy2.equipment.Single(e => e.id == "pump-01").placement = floor;
            Reject(() => TrainingValidation.Project(copy2));
            Check(DeviceLibrary.Find("bed").Allows("floor") && !DeviceLibrary.Find("bed").Allows("wall") && DeviceLibrary.Find("pump").Allows("wall")
                && !DeviceLibrary.Find("call").Allows("floor"));
        });
        Test("every device has an editable task whose standard steps are clean and valid", () =>
        {
            foreach (var device in nursing.equipment)
            {
                var catalogue = PracticeTasks.For(device.kind);
                Check(catalogue != null && catalogue.Kind == device.kind, device.kind);
                var standard = catalogue.Default();
                catalogue.Validate(standard);
                Check(catalogue.IsDefault(standard) && !catalogue.Warnings(standard).Any(), device.kind + " " +
                    string.Join("; ", catalogue.Warnings(standard).Select(w => w.Step + ": " + w.Text)));
                Check(standard.All(step => catalogue.Instruction(step) != "Unknown step."), device.kind);
                Check(EquipmentPracticeGuide.For(device).GetType() != typeof(CustomPracticeGuide), "No task saved: the standard guide.");
            }
            Check(PracticeTasks.For("ventilator") == null);
        });
        // Runs a custom task: each item executes actions, answers a question (prefix "?"), cleans hands ("hands") or moves the clock ("t=").
        CustomPracticeGuide RunTask(string id, List<PracticeTaskStep> steps, params string[] script)
        {
            var p = TrainingJson.Clone(nursing);
            var device = p.equipment.Find(e => e.id == id);
            device.task = steps;
            TrainingValidation.Project(p);
            device = TrainingJson.Clone(p).equipment.Find(e => e.id == id);
            double clock = 0;
            var session = new EquipmentSession(p.equipment, practice: true);
            var guide = (CustomPracticeGuide)EquipmentPracticeGuide.For(device);
            session.Performed += e => guide.Observe(e, clock); session.Rejected += guide.Reject;
            guide.Start(session.Read(id));
            Check(guide.Steps.Count == steps.Count && guide.Goal.Contains("instructor"));
            foreach (var line in script)
            {
                if (line == "sort") Check(session.Execute(id, WasteItems.ActionFor(WasteItems.Current(session.Read(id)).Bin), out _));
                else if (line == "hands") guide.CleanHands(session.Read(id));
                else if (line.StartsWith("t=")) clock = double.Parse(line.Substring(2), System.Globalization.CultureInfo.InvariantCulture);
                else if (line == "?") guide.Answer(guide.Choices.Single(c => c.Id == Correct(guide, session.Read(id))).Id, session.Read(id));
                else if (line.StartsWith("?")) guide.Answer(line.Substring(1), session.Read(id));
                else session.Execute(id, (EquipmentAction)Enum.Parse(typeof(EquipmentAction), line), out _);
            }
            return guide;
        }
        // The right answer to the question on screen, worked out from the device state.
        string Correct(CustomPracticeGuide guide, EquipmentState s) =>
            guide.Kind == "monitor" ? s.Alarm : guide.Kind == "bp" ? BloodPressureReadings.Category(s.Systolic, s.Diastolic) : "correct";
        PracticeTaskStep S(string action, int value = 0) => new PracticeTaskStep(action, value);
        Test("custom pump task: the rate set before the set is loaded, and starting at another rate is a mistake", () =>
        {
            var steps = new List<PracticeTaskStep> { S(PracticeTasks.PowerOn), S(PracticeTasks.SetRate, 150), S(PracticeTasks.OpenDoor),
                S(PracticeTasks.LoadSet), S(PracticeTasks.CloseDoor), S(PracticeTasks.StartInfusion) };
            var up = Enumerable.Repeat("IncreaseRate", 6);
            var guide = RunTask("pump-01", steps, new[] { "TogglePower" }.Concat(up).Concat(new[] { "ToggleDoor", "ToggleSet", "ToggleDoor", "ToggleRun" }).ToArray());
            Check(guide.Completed && guide.Mistakes == 0 && guide.Steps[1].Contains("150 mL/h"));
            guide = RunTask("pump-01", steps, new[] { "TogglePower" }.Concat(up).Concat(new[] { "ToggleDoor", "ToggleSet", "ToggleDoor", "IncreaseRate", "ToggleRun" }).ToArray());
            Check(!guide.Completed && guide.Mistakes == 1 && guide.Feedback.Contains("150"));
            var notes = PracticeTasks.For("pump").Warnings(new[] { S(PracticeTasks.PowerOn), S(PracticeTasks.LoadSet) });
            Check(notes.Single().Step == 1 && notes.Single().Text.Contains("door"));
            Check(!PracticeTasks.For("pump").Warnings(new[] { S(PracticeTasks.PowerOn) }).Any(w => w.Step == -1), "The pump task has no hand hygiene by default.");
        });
        Test("custom oxygen task: another flow, a wrong reading, then the flow turned off", () =>
        {
            var guide = RunTask("oxygen-01", new List<PracticeTaskStep> { S(PracticeTasks.PlugIn), S(PracticeTasks.ConnectCannula),
                S(PracticeTasks.SetFlow, 4), S(PracticeTasks.CheckFlow), S(PracticeTasks.FlowOff) },
                "ToggleFlowmeter", "ToggleCannula", "IncreaseFlow", "IncreaseFlow", "IncreaseFlow", "DecreaseFlow");
            Check(guide.CurrentStep == 2 && guide.Mistakes == 0);
            var reading = RunTask("oxygen-01", new List<PracticeTaskStep> { S(PracticeTasks.PlugIn), S(PracticeTasks.SetFlow, 4), S(PracticeTasks.CheckFlow), S(PracticeTasks.FlowOff) },
                "ToggleFlowmeter", "IncreaseFlow", "IncreaseFlow", "IncreaseFlow", "IncreaseFlow", "DecreaseFlow", "CheckFlow");
            Check(reading.Mistakes == 1 && reading.CurrentStep == 2, "No cannula step: opening the flow is not a mistake, but reading 3 L/min after setting 4 is.");
            reading = RunTask("oxygen-01", new List<PracticeTaskStep> { S(PracticeTasks.PlugIn), S(PracticeTasks.SetFlow, 4), S(PracticeTasks.CheckFlow), S(PracticeTasks.FlowOff) },
                "ToggleFlowmeter", "IncreaseFlow", "IncreaseFlow", "IncreaseFlow", "IncreaseFlow", "DecreaseFlow", "IncreaseFlow", "CheckFlow",
                "DecreaseFlow", "DecreaseFlow", "DecreaseFlow", "DecreaseFlow");
            Check(reading.Completed && reading.Mistakes == 0);
            var wrong = RunTask("oxygen-01", new List<PracticeTaskStep> { S(PracticeTasks.PlugIn), S(PracticeTasks.ConnectCannula), S(PracticeTasks.SetFlow, 2), S(PracticeTasks.CheckFlow) },
                "ToggleFlowmeter", "IncreaseFlow", "ToggleCannula", "IncreaseFlow", "IncreaseFlow", "CheckFlow", "DecreaseFlow", "CheckFlow");
            Check(wrong.Completed && wrong.Mistakes == 2, "Flow before the cannula, and reading 3 L/min, are mistakes.");
        });
        Test("custom monitor task: two alarm rounds, named from the screen", () =>
        {
            var round = new[] { S(PracticeTasks.StartAlarm), S(PracticeTasks.IdentifyAlarm), S(PracticeTasks.SilenceAlarm), S(PracticeTasks.ResetMonitor) };
            var guide = RunTask("monitor-01", round.Concat(round).ToList(),
                "StartAlarmDemo", "?wrong", "?", "SilenceAlarm", "Reset", "StartAlarmDemo", "?", "SilenceAlarm", "Reset");
            Check(guide.Completed && guide.Mistakes == 1 && !guide.UsesHandRub);
            var monitor = PracticeTasks.For("monitor");
            var late = monitor.Default(); var silence = late[4]; late.RemoveAt(4); late.Add(silence);
            var note = monitor.Warnings(late).Single();
            Check(note.Step == 5 && note.Text.StartsWith("Step 5 (Reset the monitor) clears the alarm"), note.Text);
            Check(monitor.Warnings(new[] { S(PracticeTasks.SilenceAlarm) }).Any(w => w.Text.Contains("Add \"Start the alarm demo\"")));
            var cleared = RunTask("monitor-01", round.ToList(), "StartAlarmDemo", "?", "Reset");
            Check(cleared.Mistakes == 1 && cleared.CurrentStep == 0, "Resetting before silencing starts the round again.");
        });
        Test("custom call task: a time limit", () =>
        {
            var steps = new List<PracticeTaskStep> { S(PracticeTasks.WaitForCall), S(PracticeTasks.AnswerCall, 5) };
            var slow = RunTask("call-01", steps, "t=2", "Call", "t=9", "Acknowledge");
            Check(slow.Completed && slow.Mistakes == 1 && Math.Abs(slow.ResponseSeconds.Value - 7) < 1e-9 && slow.Feedback.Contains("7.0"));
            var quick = RunTask("call-01", steps, "t=2", "Call", "t=4", "Acknowledge");
            Check(quick.Completed && quick.Mistakes == 0 && !quick.UsesHandRub);
        });
        Test("custom blood pressure task checks the cuff and the reading", () =>
        {
            var bp = RunTask("bp-01", new List<PracticeTaskStep> { S(PracticeTasks.ApplyCuff), S(PracticeTasks.Measure), S(PracticeTasks.ReadRange), S(PracticeTasks.RemoveCuff) },
                "StartMeasurement", "ToggleCuff", "StartMeasurement", "?", "ToggleCuff");
            Check(bp.Completed && bp.Mistakes == 1, "Measuring without the cuff is refused and counted.");
            var p = TrainingJson.Clone(nursing);
            p.equipment.Find(e => e.id == "pump-01").task = new List<PracticeTaskStep> { S(PracticeTasks.SetRate, 33) }; Reject(() => TrainingValidation.Project(p));
            p.equipment.Find(e => e.id == "pump-01").task = new List<PracticeTaskStep> { S(BedTask.LockBrake) }; Reject(() => TrainingValidation.Project(p));
        });
        Test("custom waste task sorts only the items asked for", () =>
        {
            var guide = RunTask("waste-01", new List<PracticeTaskStep> { S(PracticeTasks.SortItems, 2) }, "sort", "sort");
            Check(guide.Completed && guide.Mistakes == 0 && guide.Steps[0].Contains("2 items"));
        });
        Test("nursing room offers seven hotspots and starts contact training with hand rub", () =>
        {
            var kinds = nursing.equipment.Select(e => e.kind).ToList();
            Check(new[] { "oxygen", "waste", "bp" }.All(kinds.Contains) && !kinds.Contains("hygiene") && nursing.equipment.Count == 7);
            Check(nursing.editor.hotspots.Count == 7 && nursing.editor.zones.Count == 7);
            foreach (var device in nursing.equipment.Skip(4))
                Check(nursing.editor.hotspots.Any(spot => spot.targetNode != null && spot.targetNode.StartsWith(device.nodeName))
                    && EquipmentPracticeGuide.For(device) != null, device.id);
            foreach (var device in nursing.equipment)
            {
                bool usesHandRub = device.kind is "bed" or "monitor" or "bp";
                var guide = EquipmentPracticeGuide.For(device);
                Check(guide.UsesHandRub == usesHandRub && guide.StartsWithHandRub == usesHandRub);
                Check((PracticeTasks.For(device.kind).Type(PracticeTasks.CleanHands) != null) == usesHandRub);
            }
            var bad = TrainingJson.Clone(nursing); bad.equipment[4].kind = "ventilator"; Reject(() => TrainingValidation.Project(bad));
        });
        Test("older nursing saves retain custom content when the original dispenser and obsolete steps are removed", () =>
        {
            var old = TrainingJson.Clone(nursing);
            old.equipment.Add(new EquipmentDefinition { id = "hygiene-01", kind = "hygiene", nodeName = "NR_HandRub", title = "Hand-rub dispenser" });
            old.editor.zones.Add(new Area { id = "nursing-hygiene", title = "Hand-rub dispenser", environmentId = old.environmentId });
            old.editor.hotspots.Add(new Hotspot { id = "nursing-hygiene-point", title = "Hand-rub dispenser", zoneId = "nursing-hygiene" });
            old.editor.hotspots.Add(new Hotspot { id = "custom-note", title = "Custom note", zoneId = "nursing-hygiene" });
            old.equipment.Single(d => d.kind == "waste").task = new List<PracticeTaskStep> { S(PracticeTasks.CleanHands), S(PracticeTasks.SortItems, 2) };
            var added = DeviceLibrary.Create(DeviceLibrary.Find("hygiene"), old.equipment,
                new DevicePlacement { position = new[] { 2f, 1.4f, 2f }, mount = DevicePlacement.Wall });
            old.equipment.Add(added);

            var oldJson = Newtonsoft.Json.Linq.JObject.Parse(TrainingJson.Write(old));
            foreach (var device in (Newtonsoft.Json.Linq.JArray)oldJson["equipment"])
            {
                var source = old.equipment.Single(d => d.id == (string)device["id"]);
                if (source.task != null) device["task"] = Newtonsoft.Json.Linq.JArray.FromObject(source.task);
            }
            var reopened = TrainingJson.Read<TrainingProject>(oldJson.ToString());
            TrainingValidation.Project(reopened);
            Check(!reopened.equipment.Any(d => d.id == "hygiene-01") && reopened.equipment.Any(d => d.id == added.id));
            Check(!reopened.editor.zones.Any(a => a.id == "nursing-hygiene") && !reopened.editor.hotspots.Any(h => h.id == "nursing-hygiene-point"));
            Check(reopened.editor.hotspots.Single(h => h.id == "custom-note").zoneId == null);
            var wasteStep = reopened.equipment.Single(d => d.kind == "waste").task.Single();
            Check(wasteStep.action == PracticeTasks.SortItems && wasteStep.value == 2);
        });
        Test("oxygen flowmeter: plug in, cannula, flow limits and the practice task", () =>
        {
            var room = new EquipmentSession(nursing.equipment).Read("oxygen-01");
            Check(room.FlowmeterConnected && !room.CannulaConnected && room.FlowLitresPerMinute == 0);
            var session = new EquipmentSession(nursing.equipment, practice: true);
            var guide = (OxygenPracticeGuide)EquipmentPracticeGuide.For(nursing.equipment.Find(e => e.id == "oxygen-01"));
            session.Performed += e => guide.Observe(e, 0); session.Rejected += guide.Reject;
            guide.Start(session.Read("oxygen-01"));
            Check(guide.Steps.Count == 4 && !guide.UsesHandRub && guide.CurrentStep == 0);
            Check(!session.Execute("oxygen-01", EquipmentAction.IncreaseFlow, out var plugFirst) && plugFirst.Contains("outlet") && guide.Mistakes == 1);
            Check(session.Execute("oxygen-01", EquipmentAction.ToggleFlowmeter, out _) && guide.CurrentStep == 1);
            // Opening the flow before the cannula is connected is a mistake.
            Check(session.Execute("oxygen-01", EquipmentAction.IncreaseFlow, out _) && guide.Mistakes == 2);
            Check(!session.Execute("oxygen-01", EquipmentAction.ToggleFlowmeter, out _) && guide.Mistakes == 3);
            session.Execute("oxygen-01", EquipmentAction.ToggleCannula, out _); Check(guide.CurrentStep == 2);
            session.Execute("oxygen-01", EquipmentAction.IncreaseFlow, out _); session.Execute("oxygen-01", EquipmentAction.IncreaseFlow, out _);
            session.Execute("oxygen-01", EquipmentAction.CheckFlow, out _); Check(guide.Mistakes == 4 && guide.Feedback.Contains("3 L/min"));
            session.Execute("oxygen-01", EquipmentAction.DecreaseFlow, out _); Check(guide.CurrentStep == 3);
            session.Execute("oxygen-01", EquipmentAction.CheckFlow, out _);
            Check(guide.Completed && guide.Mistakes == 4 && session.Read("oxygen-01").FlowLitresPerMinute == 2);
            for (int i = 0; i < 20; i++) session.Execute("oxygen-01", EquipmentAction.IncreaseFlow, out _);
            Check(session.Read("oxygen-01").FlowLitresPerMinute == EquipmentSession.MaximumFlow);
        });
        Test("a device-library hand-rub dispenser still offers its own questions", () =>
        {
            var device = DeviceLibrary.Create(DeviceLibrary.Find("hygiene"), nursing.equipment,
                new DevicePlacement { position = new[] { 2f, 1.4f, 2f }, mount = DevicePlacement.Wall });
            var session = new EquipmentSession(new[] { device }, practice: true);
            var guide = (HygienePracticeGuide)EquipmentPracticeGuide.For(device);
            session.Performed += e => guide.Observe(e, 0); session.Rejected += guide.Reject;
            guide.Start(session.Read(device.id));
            Check(guide.Hygiene == HandHygiene.None && guide.Question == null && !guide.CleanHands(session.Read(device.id)));
            session.Execute(device.id, EquipmentAction.DispenseHandRub, out _);
            Check(guide.CurrentStep == 1 && guide.Question != null && guide.Choices.Count == 3);
            var positions = new List<int>();
            for (int q = 0; q < 3; q++)
            {
                var choices = guide.Choices.ToList();
                positions.Add(choices.FindIndex(c => c.Id == "correct"));
                Check(!guide.Answer(choices.First(c => c.Id != "correct").Id, session.Read(device.id)));
                Check(guide.Answer("correct", session.Read(device.id)));
            }
            Check(guide.Completed && guide.Mistakes == 3 && positions.Distinct().Count() == 3 && session.Read(device.id).HandRubDoses == 1);
        });
        Test("waste draws six or seven unique items from 24 and gives a fresh restart", () =>
        {
            Check(WasteItems.All.Count == 24 && WasteItems.All.Select(item => item.Id).Distinct().Count() == 24);
            var random = new Random(407408);
            IReadOnlyList<WasteItem> previous = null;
            var lengths = new HashSet<int>();
            var seen = new HashSet<WasteItem>();
            for (int i = 0; i < 80; i++)
            {
                var selected = WasteItems.Draw(random, null, previous);
                Check(selected.Count is 6 or 7 && selected.Distinct().Count() == selected.Count);
                Check(Enum.GetValues(typeof(WasteBin)).Cast<WasteBin>().All(bin => selected.Count(w => w.Bin == bin) >= 2));
                Check(previous == null || (previous[0] != selected[0] && (previous.Count != selected.Count || !previous.All(selected.Contains))));
                lengths.Add(selected.Count);
                seen.UnionWith(selected);
                previous = selected;
            }
            Check(lengths.Count == 2 && seen.Count == WasteItems.All.Count);
            Check(WasteItems.Draw(random, new[] { S(PracticeTasks.SortItems, 7) }, null).Count == 7);
            Check(WasteItems.Draw(random, new[] { S(PracticeTasks.SortItems, 0), S(PracticeTasks.SortItems, 7) }, null).Count == 7);
        });
        Test("waste sorting refuses the wrong container and completes after the last item", () =>
        {
            var session = new EquipmentSession(nursing.equipment, practice: true);
            var guide = (WastePracticeGuide)EquipmentPracticeGuide.For(nursing.equipment.Find(e => e.id == "waste-01"));
            session.Performed += e => guide.Observe(e, 0); session.Rejected += guide.Reject;
            guide.Start(session.Read("waste-01"));
            Check(!guide.UsesHandRub && guide.Steps.Count == 1);
            var initial = session.Read("waste-01");
            var first = WasteItems.Current(initial);
            var wrongBin = first.Bin == WasteBin.General ? WasteBin.Medical : WasteBin.General;
            Check(!session.Execute("waste-01", WasteItems.ActionFor(wrongBin), out var refusal) && refusal.Contains(first.Title.ToLowerInvariant()) && guide.Mistakes == 1);
            var seen = new HashSet<string>();
            while (WasteItems.Current(session.Read("waste-01")) is WasteItem item)
            {
                Check(seen.Add(item.Id) && WasteItems.At(initial, seen.Count - 1) == item);
                Check(session.Execute("waste-01", WasteItems.ActionFor(item.Bin), out _));
            }
            Check(seen.Count == initial.WasteTotal && guide.CurrentStep == 1 && guide.Completed && guide.Mistakes == 1);
            Check(!session.Execute("waste-01", EquipmentAction.DisposeGeneral, out _));
            session.Execute("waste-01", EquipmentAction.Reset, out _);
            Check(WasteItems.Current(session.Read("waste-01")).Id != first.Id, "The next round starts with another item.");
        });
        Test("blood pressure needs the cuff, gives rotating readings and asks for the range", () =>
        {
            var session = new EquipmentSession(nursing.equipment, practice: true);
            var guide = (BloodPressurePracticeGuide)EquipmentPracticeGuide.For(nursing.equipment.Find(e => e.id == "bp-01"));
            session.Performed += e => guide.Observe(e, 0); session.Rejected += guide.Reject;
            guide.Start(session.Read("bp-01"));
            guide.CleanHands(session.Read("bp-01"));
            Check(!session.Execute("bp-01", EquipmentAction.StartMeasurement, out var cuffFirst) && cuffFirst.Contains("cuff") && guide.Mistakes == 1);
            session.Execute("bp-01", EquipmentAction.ToggleCuff, out _); Check(guide.CurrentStep == 2);
            session.Execute("bp-01", EquipmentAction.StartMeasurement, out _);
            var s = session.Read("bp-01");
            Check(guide.CurrentStep == 3 && guide.Choices.Count == 3 && s.Systolic == 118 && s.Diastolic == 76);
            Check(!guide.Answer(BloodPressureReadings.High, s) && guide.Answer(BloodPressureReadings.Normal, s) && guide.CurrentStep == 4);
            session.Execute("bp-01", EquipmentAction.ToggleCuff, out _);
            Check(guide.Completed && guide.Mistakes == 2);
            session.Execute("bp-01", EquipmentAction.ToggleCuff, out _); session.Execute("bp-01", EquipmentAction.StartMeasurement, out _);
            s = session.Read("bp-01");
            Check(BloodPressureReadings.Category(s.Systolic, s.Diastolic) == BloodPressureReadings.High);
            Check(BloodPressureReadings.Category(86, 54) == BloodPressureReadings.Low);
        });
        Test("Piko explains the right bin immediately for each waste type in standard and custom tasks", () =>
        {
            foreach (bool custom in new[] { false, true })
            {
                var device = new EquipmentDefinition { id = "waste-01", kind = "waste" };
                if (custom) device.task = new List<PracticeTaskStep> { new PracticeTaskStep(PracticeTasks.SortItems, 6) };
                var session = new EquipmentSession(new[] { device }, practice: true);
                var guide = EquipmentPracticeGuide.For(device);
                var hints = new List<PracticeHint>();
                var bins = (WasteBin[])Enum.GetValues(typeof(WasteBin));
                var seen = new HashSet<WasteBin>();
                guide.PikoHintChanged += hints.Add;
                session.Performed += e => guide.Observe(e, 0);
                session.Rejected += guide.Reject;
                guide.Start(session.Read(device.id));
                while (WasteItems.Current(session.Read(device.id)) is WasteItem item)
                {
                    var correct = WasteItems.ActionFor(item.Bin);
                    int sorted = session.Read(device.id).WasteSorted;
                    if (seen.Add(item.Bin))
                    {
                        var (binName, reason) = item.Bin switch
                        {
                            WasteBin.Sharps => ("yellow sharps container", "cut or puncture"),
                            WasteBin.Medical => ("red medical waste bin", "contaminated with blood"),
                            _ => ("black general waste bin", "uncontaminated")
                        };
                        int count = hints.Count;
                        foreach (var wrong in bins.Where(bin => bin != item.Bin))
                        {
                            Check(!session.Execute(device.id, WasteItems.ActionFor(wrong), out _), item.Title);
                            Check(hints.Count == ++count, "The wrong choice should immediately show a hint.");
                            var hint = hints[count - 1];
                            Check(hint.Control == correct && hint.Subject == PracticeHintSubject.WasteItem, item.Title);
                            Check(hint.Text.Contains(item.Title.ToLowerInvariant()) &&
                                  hint.Text.Contains(binName) &&
                                  hint.Text.Contains(reason), hint.Text);
                            Check(session.Read(device.id).WasteSorted == sorted, "The wrong choice must keep the item.");
                        }
                        Check(session.Execute(device.id, correct, out _), item.Title);
                        Check(hints.Count == count + 1 && hints[count] == null, "Sorting the item should clear its hint.");
                    }
                    else Check(session.Execute(device.id, correct, out _), item.Title);
                }
                Check(seen.SetEquals(bins) && guide.Completed && guide.Mistakes == 6);
            }
        });
        Test("Piko gives a device-specific hint after two consecutive mistakes in the other training rooms", () =>
        {
            var cases = new (string Id, EquipmentAction[] Setup, EquipmentAction? Mistake, string WrongAnswer, string HintText,
                EquipmentAction? Control, PracticeHintSubject Subject)[]
            {
                ("bed-01", Array.Empty<EquipmentAction>(), EquipmentAction.RaiseBed, null, "red brake pedal", EquipmentAction.ToggleBrake, PracticeHintSubject.None),
                ("monitor-01", new[] { EquipmentAction.StartAlarmDemo }, null, MonitorAlarms.HeartRate, "number marked in red", null, PracticeHintSubject.Display),
                ("pump-01", new[] { EquipmentAction.TogglePower }, EquipmentAction.ToggleRun, null, "drag the set", EquipmentAction.ToggleDoor, PracticeHintSubject.None),
                ("call-01", Array.Empty<EquipmentAction>(), EquipmentAction.Acknowledge, null, "call light to flash", EquipmentAction.Call, PracticeHintSubject.None),
                ("oxygen-01", new[] { EquipmentAction.ToggleFlowmeter }, EquipmentAction.IncreaseFlow, null, "cannula on the hook", EquipmentAction.ToggleCannula, PracticeHintSubject.None),
                ("bp-01", new[] { EquipmentAction.ToggleCuff, EquipmentAction.StartMeasurement }, null, BloodPressureReadings.High, "SYS and DIA", null, PracticeHintSubject.Display)
            };
            foreach (var entry in cases)
            {
                var session = new EquipmentSession(nursing.equipment, practice: true);
                var guide = EquipmentPracticeGuide.For(nursing.equipment.Single(d => d.id == entry.Id));
                var hints = new List<PracticeHint>();
                var likely = new List<PracticeHint>();
                guide.PikoHintChanged += hints.Add;
                // The first mistake lets Piko's voice prepare the hint it would give next.
                guide.PikoHintLikely += likely.Add;
                session.Performed += e => guide.Observe(e, 0);
                session.Rejected += guide.Reject;
                guide.Start(session.Read(entry.Id));
                if (guide.Hygiene == HandHygiene.Before) guide.CleanHands(session.Read(entry.Id));
                foreach (var action in entry.Setup) Check(session.Execute(entry.Id, action, out _), entry.Id);
                for (int attempt = 1; attempt <= 3; attempt++)
                {
                    if (entry.Mistake.HasValue) session.Execute(entry.Id, entry.Mistake.Value, out _);
                    else Check(!guide.Answer(entry.WrongAnswer, session.Read(entry.Id)), entry.Id);
                    Check(guide.Mistakes == attempt && hints.Count == (attempt < 2 ? 0 : 1), entry.Id);
                }
                Check(hints[0].Text.Contains(entry.HintText), entry.Id + ": " + hints[0].Text);
                Check(likely.Count >= 1 && likely[0].Text == hints[0].Text, entry.Id + ": the prepared hint is the one shown");
                Check(hints[0].Control == entry.Control && hints[0].Subject == entry.Subject, entry.Id + ": hint target");
                guide.Restart();
                Check(hints.Count == 2 && hints[1] == null && guide.Mistakes == 0, entry.Id);
            }
        });
        Test("Piko follows the current bed step and distinguishes height from backrest", () =>
        {
            const string id = "bed-01";
            var session = new EquipmentSession(nursing.equipment, practice: true);
            var guide = EquipmentPracticeGuide.For(nursing.equipment.Single(d => d.id == id));
            var hints = new List<PracticeHint>();
            var state = session.Read(id);
            guide.Start(state);
            guide.PikoHintChanged += hints.Add;
            session.Performed += e => guide.Observe(e, 0);
            session.Rejected += guide.Reject;

            void Press(EquipmentAction action) => session.Execute(id, action, out _);
            void CheckHint(EquipmentAction expected, string words)
            {
                Check(hints.LastOrDefault()?.Control == expected && hints.Last().Text.Contains(words), expected.ToString());
            }

            Press(EquipmentAction.ToggleRail);
            Check(hints.Count == 0);
            Press(EquipmentAction.ToggleRail);
            CheckHint(EquipmentAction.DispenseHandRub, "hands");
            guide.CleanHands(session.Read(id));
            Press(EquipmentAction.ToggleBrake);
            Press(EquipmentAction.RaiseBackrest);
            Press(EquipmentAction.LowerBackrest);
            CheckHint(EquipmentAction.ToggleCurtain, "privacy curtain");
            Press(EquipmentAction.ToggleCurtain);
            Press(EquipmentAction.RaiseBackrest);
            Press(EquipmentAction.LowerBackrest);
            CheckHint(EquipmentAction.RaiseBed, "bed-height ▲");
            for (int i = 0; i < EquipmentSession.MaximumBedHeight; i++) Press(EquipmentAction.RaiseBed);
            Press(EquipmentAction.LowerBed);
            Press(EquipmentAction.RaiseBed);
            CheckHint(EquipmentAction.RaiseBackrest, "upper backrest arrow");
            Press(EquipmentAction.RaiseBackrest);
            Press(EquipmentAction.RaiseBackrest);
            Press(EquipmentAction.ToggleRail);
            Press(EquipmentAction.ToggleRail);
            CheckHint(EquipmentAction.LowerBed, "bed-height ▼");
        });
        Test("Piko counts separate attempts and clears the streak after a successful action", () =>
        {
            var session = new EquipmentSession(nursing.equipment, practice: true);
            const string oxygen = "oxygen-01";
            Check(session.Execute(oxygen, EquipmentAction.ToggleFlowmeter, out _));
            var guide = EquipmentPracticeGuide.For(nursing.equipment.Single(d => d.id == oxygen));
            var hints = new List<PracticeHint>();
            guide.PikoHintChanged += hints.Add;
            session.Performed += e => guide.Observe(e, 0);
            session.Rejected += guide.Reject;
            guide.Start(session.Read(oxygen));

            session.Execute(oxygen, EquipmentAction.IncreaseFlow, out _);
            Check(guide.Mistakes == 1 && hints.Count == 0, "Opening oxygen flow with no cannula is one mistake.");
            session.Execute("call-01", EquipmentAction.Acknowledge, out _);
            session.Execute(oxygen, EquipmentAction.IncreaseFlow, out _);
            Check(hints.Count == 1 && hints[0].Control == EquipmentAction.ToggleCannula);

            session.Execute(oxygen, EquipmentAction.ToggleCannula, out _);
            Check(hints.Count == 2 && hints[1] == null);
            session.Execute(oxygen, EquipmentAction.ToggleFlowmeter, out _);
            session.Execute(oxygen, EquipmentAction.IncreaseFlow, out _);
            session.Execute(oxygen, EquipmentAction.CheckFlow, out _);
            Check(hints.Count == 2, "A successful action separates the two errors.");
            session.Execute(oxygen, EquipmentAction.CheckFlow, out _);
            Check(hints.Count == 3);
        });
        Test("bed limits, call acknowledge and reset remain isolated between equipment", () =>
        {
            var session = new EquipmentSession(nursing.equipment);
            for (int i = 0; i < 8; i++) session.Execute("bed-01", EquipmentAction.RaiseBackrest, out _);
            Check(session.Read("bed-01").BackrestDegrees == EquipmentSession.MaximumBackrest && EquipmentSession.MaximumBackrest == 90);
            Check(!session.Execute("bed-01", EquipmentAction.ToggleRun, out _));
            Check(!session.Execute("unknown", EquipmentAction.Reset, out _));
            Check(session.Execute("call-01", EquipmentAction.Call, out _)); Check(session.Read("call-01").CallActive);
            Check(session.Execute("call-01", EquipmentAction.Acknowledge, out _)); Check(!session.Read("call-01").CallActive);
            Check(session.Execute("bed-01", EquipmentAction.ToggleRail, out _)); Check(session.Read("bed-01").RailLowered);
            Check(session.Execute("bed-01", EquipmentAction.Reset, out _)); Check(session.Read("bed-01").BackrestDegrees == 15 && !session.Read("bed-01").RailLowered);
            Check(session.Read("monitor-01").Powered && !session.Read("pump-01").Powered);
        });
        foreach (var relative in new[] { "web-editor/public/environments/charite_university_hospital_-_operating_room.glb", "web-editor/public/environments/cockpit/boeing_737-800_cockpit.glb", "web-editor/public/guides/piko/piko.glb", "desktop-content/nursing-room/nursing-room.glb" })
        {
            var path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(path)) Test("real bundled asset validates: " + Path.GetFileName(path), () => GlbFiles.Validate(path));
            else Console.WriteLine("SKIP local model not installed: " + relative);
        }
        Test("piko learning state unlocks quiz after five visited hotspots and builds Gemini payload", () =>
        {
            var catalogue = TrainingJson.Read<Catalogue>(File.ReadAllText(catalogueFile));
            var hospital = catalogue.environments.Find(p => p.environmentId == "charite-operating-room");
            var state = new PikoLearningState();
            state.SetProject(hospital);
            Check(!state.IsQuizUnlocked && state.RequiredHotspotsForQuiz == 5);
            for (int i = 0; i < 4; i++) state.RecordHotspotVisit(hospital.editor.hotspots[i].id);
            Check(state.VisitedHotspotCount == 4 && !state.IsQuizUnlocked);
            Check(PikoGeminiPayload.IsQuizIntent("Piko bana quiz yap"));
            var lockedInstruction = PikoGeminiPayload.BuildSystemInstruction(state);
            Check(lockedInstruction.Contains("QUIZ KİLİTLİ"));
            state.RecordHotspotVisit(hospital.editor.hotspots[4].id);
            Check(state.VisitedHotspotCount == 5 && state.IsQuizUnlocked);
            var unlockedInstruction = PikoGeminiPayload.BuildSystemInstruction(state);
            Check(unlockedInstruction.Contains("QUIZ AÇIK"));
            var history = new List<PikoChatMessage>
            {
                new PikoChatMessage { role = "user", text = "Bana quiz yap" }
            };
            var requestJson = PikoGeminiPayload.BuildRequestJson(state, history);
            Check(requestJson.Contains("system_instruction") && requestJson.Contains("Bana quiz yap") && requestJson.Contains("8192"));
            var parsed = PikoGeminiPayload.ParseResponseText("{\"candidates\":[{\"content\":{\"role\":\"model\",\"parts\":[{\"text\":\"Soru 1/3: Patient bed socket ne işe yarar?\"}]}}]}");
            Check(parsed.StartsWith("Soru 1/3:"));
            var cleanGoto = PikoGeminiPayload.ExtractGotoHotspot("Seni hasta yatağı soketine götürüyorum. [GOTO_HOTSPOT:" + hospital.editor.hotspots[0].id + "]", out var gotoId);
            Check(cleanGoto == "Seni hasta yatağı soketine götürüyorum." && state.ResolveHotspotId(gotoId) == hospital.editor.hotspots[0].id);
        });
        Test("Piko tells questions from quiz requests and camera commands", () =>
        {
            foreach (var quiz in new[] { "Bana quiz yap", "Beni test et", "Bana soru sor", "Bana soru sorar mısın?", "Beni sına", "Sınav yap", "quiz me", "BENİ SINA" })
                Check(PikoGeminiPayload.IsQuizIntent(quiz));
            foreach (var question in new[] { "Sana bir soru sorabilir miyim?", "Bir soru soracağım", "Sınav modu nasıl çalışıyor?", "Devreyi nasıl test ederim?" })
                Check(!PikoGeminiPayload.IsQuizIntent(question));
            PikoLearningState Room(params string[] titles)
            {
                var room = new TrainingProject { id = "room" };
                foreach (var title in titles) room.editor.hotspots.Add(new Hotspot { id = "p" + room.editor.hotspots.Count, title = title });
                var learning = new PikoLearningState(); learning.SetProject(room); return learning;
            }
            var lab = Room("Osiloskop (Tektronix TDS 210)", "DC güç kaynağı (PS-3005D)", "Akım ve gerilim göstergesi");
            string Goes(PikoLearningState state, string text) => state.TryMatchNavigationCommand(text, out var spot, out _) ? spot.title : null;
            Check(Goes(lab, "Beni osiloskopa götür").StartsWith("Osiloskop") && Goes(lab, "Osiloskopa git").StartsWith("Osiloskop") && Goes(lab, "Osiloskopa yaklaş").StartsWith("Osiloskop"));
            Check(Goes(lab, "Osiloskop yaklaşık kaç volt ölçer?") == null && Goes(lab, "Dijital osiloskop ne işe yarar?") == null);
            Check(Goes(lab, "Kapıya git ve bekle") == null);
            var ward = Room("Bed controls", "Patient monitor", "Infusion pump", "Blood pressure monitor");
            Check(Goes(ward, "Can I read digital values on the patient monitor?") == null);
            Check(Goes(ward, "Beni infüzyon pompasına götür") == "Infusion pump" && Goes(ward, "Beni yatağa götür") == "Bed controls");
            Check(Goes(ward, "take me to the patient monitor") == "Patient monitor" && Goes(ward, "Beni tansiyon aletine götür") == "Blood pressure monitor");
            Check(lab.PointAbout("Osiloskop ne işe yarar?").title.StartsWith("Osiloskop") && lab.PointAbout("Merhaba, nasılsın?") == null && lab.PointAbout("Bu ne?") == null);
            lab.RecordHotspotVisit("p1");
            Check(lab.PointAbout("Bu ne?").id == "p1" && lab.PointAbout("Merhaba") == null);
        });
        Test("Piko knows the training, the current step and the mistakes, but not a question's answer", () =>
        {
            LocalText Words(string text) => new LocalText { en = text, tr = text };
            var training = new Training { id = "t", title = Words("Ölçme"), ordered = true, steps = new List<TrainingStep>
            {
                new TrainingStep { kind = StepKinds.Say, text = Words("Hazırlan") },
                new TrainingStep { kind = StepKinds.Question, hint = Words("Ekrana bak"), question = new StepQuestion { prompt = Words("Kaç volt?"), choices = new List<LocalText> { Words("beş"), Words("dokuz") }, answer = 1 } }
            } };
            var run = new TrainingRun(training, TrainingMode.Training, id => null, null);
            run.Start(); run.Next(); run.Answer(0);
            string Text(Training running) => PikoGeminiPayload.DescribeTraining(new[] { training }, running, run, s => s.text?.tr ?? s.question.prompt.tr, "Yanlış cevap", PikoLanguage.Turkish);
            var now = Text(training);
            Check(now.Contains("2. [CURRENT STEP] Kaç volt?") && now.Contains("Mistakes so far: 1") && now.Contains("Ekrana bak") && now.Contains("Yanlış cevap"));
            Check(!now.Contains("dokuz") && now.Contains("do not tell them the answer"));
            Check(Text(null).Contains("Ölçme") && !Text(null).Contains("CURRENT STEP"));
            var cut = "{\"candidates\":[{\"finishReason\":\"MAX_TOKENS\",\"content\":{\"parts\":[{\"text\":\"Yarım\"}]}}]}";
            Check(PikoGeminiPayload.ParseResponseText(cut) == "Yarım …" && PikoGeminiPayload.ParseResponseText(cut.Replace("MAX_TOKENS", "STOP")) == "Yarım");
        });
        Test("scene engine command line quotes paths and finds the engine next to the app", () =>
        {
            Check(SceneEngine.Quote("plain") == "plain");
            Check(SceneEngine.Quote(@"\My Photos\oda 1.jpg") == @"""\My Photos\oda 1.jpg""");
            Check(SceneEngine.Quote(@"\dir with space\") == @"""\dir with space\\""");
            Check(SceneEngine.Quote("say \"hi\"") == "\"say \\\"hi\\\"\"");
            Check(SceneEngine.Quote("") == "\"\"");
            var line = SceneEngine.Arguments(@"\a b\photo.jpg", @"\t\req.txt", true, "", 40);
            Check(line == @"-m web.engine run --photo ""\a b\photo.jpg"" --mode atelier --max-hotspots 12 --request-file \t\req.txt", line);
            Check(SceneEngine.Arguments("p.jpg", null, false).Contains("--mode fast") && !SceneEngine.Arguments("p.jpg", null, false).Contains("--request-file"));
            var workspace = Path.Combine(Path.GetTempPath(), "workplace-scene-engine-" + Guid.NewGuid().ToString("N")); // outside the repository: its parents hold the real engine
            var engine = Path.Combine(workspace, "ai-scene-generator");
            Directory.CreateDirectory(Path.Combine(engine, "web")); Directory.CreateDirectory(Path.Combine(engine, ".venv", "Scripts"));
            var app = Path.Combine(workspace, "WorkplaceStudio-Windows", "WorkplaceStudio-Windows"); Directory.CreateDirectory(app);
            Check(SceneEngine.Locate(null, null, new[] { app }) == null, "a folder without engine.py must not count");
            File.WriteAllText(Path.Combine(engine, "web", "engine.py"), ""); File.WriteAllText(SceneEngine.Python(engine), "");
            Check(SceneEngine.Locate(null, null, new[] { app }) == Path.GetFullPath(engine));
            Check(SceneEngine.Locate(engine, null, new string[0]) == Path.GetFullPath(engine));
            Check(SceneEngine.Locate(Path.Combine(workspace, "missing"), engine, new string[0]) == Path.GetFullPath(engine), "a broken variable falls back to the saved folder");
            Check(SceneEngine.RootFromEngineFile(Path.Combine(engine, "web", "engine.py")) == Path.GetFullPath(engine));
        });
        Test("scene job follows engine events: stages, voice, progress, result and failures", () =>
        {
            var job = new SceneJob();
            job.Apply("{\"type\":\"started\",\"job_id\":\"abc\",\"mode\":\"atelier\"}");
            job.Apply("{\"type\":\"progress\",\"value\":0.2}"); job.Apply("{\"type\":\"progress\",\"value\":0.1}");
            Check(job.JobId == "abc" && Math.Abs(job.Progress - 0.2) < 1e-9, "progress never goes back");
            job.Apply("{\"type\":\"stage_shot\",\"stage\":1,\"name\":\"form\",\"voice\":\"Önce biçim.\",\"redo\":false,\"seconds\":12.5,\"path\":\"/s/1.jpg\"}");
            job.Apply("{\"type\":\"stage_shot\",\"stage\":1,\"name\":\"form\",\"voice\":\"Yeniden.\",\"redo\":true,\"path\":\"/s/1.jpg\"}");
            job.Apply("{\"type\":\"stage_shot\",\"stage\":9,\"name\":\"bad\"}");
            Check(job.LatestStage == 1 && job.Stages.Count == 1 && job.Stages[1].Redone && job.Voice == "Yeniden." && job.Stages[1].ImagePath == "/s/1.jpg");
            job.Apply("{\"type\":\"log\",\"tag\":\"BLENDER\",\"text\":\"Katman 1 hazır\"}"); job.Apply("not json");
            Check(job.Log.Count == 2 && job.Log[0] == "BLENDER · Katman 1 hazır" && job.Log[1] == "ENGINE · not json");
            for (int i = 0; i < SceneJob.MaxLog + 20; i++) job.Apply("{\"type\":\"log\",\"tag\":\"T\",\"text\":\"" + i + "\"}");
            Check(job.Log.Count == SceneJob.MaxLog);
            job.Apply("{\"type\":\"result\",\"title\":\"Öğrenci Odası\",\"summary\":\"S\",\"studio_dir\":\"/P/x\",\"preview_path\":\"/o/7.jpg\"}");
            job.Exited(0);
            Check(job.Succeeded && job.Finished && job.Error == null && job.Title == "Öğrenci Odası" && job.StudioFolder == "/P/x" && job.Progress == 1);
            var failed = new SceneJob(); failed.Exited(3);
            Check(!failed.Succeeded && failed.Error.Contains("exit code 3"));
            var reported = new SceneJob(); reported.Apply("{\"type\":\"error\",\"message\":\"Atölye modu hazır değil\"}"); reported.Exited(1);
            Check(reported.Error == "Atölye modu hazır değil");
        });
        WorkspaceLookupTests();
        StudioCoreTests();
        TrainingModelTests();
        TrainingMigrationTests();
        TrainingRunTests();
        PracticeLessonTests(root, nursing);
        SceneScreenCoreTests();
        CockpitCoreTests();
        StepCatalogueTests();
        DefaultTrainingTests();
        SplatPlyTests();
        LibraryDeviceTests();
        LibraryIndexTests();
        TrainingDraftTests();
        Test("all desktop Unity sources have valid C# 9 syntax (engine type-check requires Unity)", () =>
        {
            var options = new CSharpParseOptions(LanguageVersion.CSharp9, preprocessorSymbols: new[] { "UNITY_EDITOR", "UNITY_EDITOR_WIN", "UNITY_STANDALONE_WIN", "UNITY_6000_0_OR_NEWER" });
            foreach (var file in Directory.GetFiles(Path.Combine(root, "Assets", "_Project", "Desktop"), "*.cs", SearchOption.AllDirectories))
            {
                var errors = CSharpSyntaxTree.ParseText(File.ReadAllText(file), options, file).GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
                Check(errors.Count == 0, string.Join("; ", errors.Select(d => d.ToString())));
            }
        });
        Console.WriteLine($"Desktop core: {passed} passed, {failed} failed. Unity runtime is tested separately.");
        return failed == 0 ? 0 : 1;
    }
}
