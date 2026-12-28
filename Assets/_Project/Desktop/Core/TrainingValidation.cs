using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace WorkplaceStudio.Core
{
    public static class TrainingJson
    {
        static readonly JsonSerializerSettings Settings = new JsonSerializerSettings
        {
            TypeNameHandling = TypeNameHandling.None,
            MaxDepth = 48,
            DateParseHandling = DateParseHandling.None,
            NullValueHandling = NullValueHandling.Ignore
        };
        public static T Read<T>(string json) where T : class
        {
            if (json == null || json.Length > 2 * 1024 * 1024) throw new InvalidDataException("The project file is too large.");
            return JsonConvert.DeserializeObject<T>(json, Settings) ?? throw new InvalidDataException("The project file is empty.");
        }
        public static string Write(object value) => JsonConvert.SerializeObject(value, Formatting.Indented, Settings);
        // The legacy lists are not serialized, so the copy takes them over by hand.
        public static TrainingProject Clone(TrainingProject project)
        {
            var copy = Read<TrainingProject>(Write(project));
            copy.bedTrainings = project.bedTrainings?.Select(l => l?.Copy()).ToList() ?? new List<BedTraining>();
            copy.bedExams = project.bedExams?.Select(l => l?.Copy()).ToList() ?? new List<BedTraining>();
            if (project.equipment != null && copy.equipment != null)
                for (var i = 0; i < project.equipment.Count && i < copy.equipment.Count; i++)
                    if (project.equipment[i]?.task != null && copy.equipment[i] != null)
                        copy.equipment[i].task = project.equipment[i].task.Select(step => step?.Copy()).ToList();
            return copy;
        }
    }

    public static class TrainingValidation
    {
        public static void Text(string value, int maximum, string field, bool required = true)
        {
            if ((required && string.IsNullOrWhiteSpace(value)) || (value != null && value.Length > maximum))
                throw new InvalidDataException(field + " is invalid.");
        }
        public static void Vector(float[] value, string field, bool nonzero = false)
        {
            if (value == null || value.Length != 3 || value.Any(n => float.IsNaN(n) || float.IsInfinity(n) || Math.Abs(n) > 100000) ||
                (nonzero && value.Any(n => Math.Abs(n) < .000001f))) throw new InvalidDataException(field + " is invalid.");
        }
        public static void Camera(Pose pose)
        {
            if (pose == null) throw new InvalidDataException("Camera pose is missing.");
            Vector(pose.position, "Camera position"); Vector(pose.target, "Camera target");
            if (float.IsNaN(pose.fovDegrees) || pose.fovDegrees < 10 || pose.fovDegrees > 120 ||
                !pose.position.Where((n, i) => Math.Abs(n - pose.target[i]) > .000001f).Any())
                throw new InvalidDataException("Camera pose is invalid.");
        }
        public static void Editor(EditorDocument data)
        {
            if (data == null || data.schemaVersion != 1 || (data.hierarchyVersion.HasValue && data.hierarchyVersion != 1))
                throw new InvalidDataException("Unsupported training data version.");
            Text(data.environmentId, 100, "Environment ID"); Text(data.modelUrl, 1000, "Model reference");
            if (data.modelTransform == null) throw new InvalidDataException("Model transform is missing.");
            Vector(data.modelTransform.position, "Model position"); Vector(data.modelTransform.rotation, "Model rotation"); Vector(data.modelTransform.scale, "Model scale", true);
            if (data.zones == null || data.hotspots == null || data.zones.Count > 32 || data.hotspots.Count > 100)
                throw new InvalidDataException("A project supports up to 32 areas and 100 hotspots.");
            var areas = new Dictionary<string, Area>(StringComparer.Ordinal);
            foreach (var area in data.zones)
            {
                if (area == null) throw new InvalidDataException("Area is missing.");
                Text(area.id, 100, "Area ID"); Text(area.title, 100, "Area title"); Camera(area.camera);
                if (area.environmentId != data.environmentId || area.calibration != "reviewed" || areas.ContainsKey(area.id) || area.order < 0)
                    throw new InvalidDataException("Area ID, order or environment is invalid.");
                areas.Add(area.id, area);
            }
            foreach (var area in data.zones)
            {
                var visited = new HashSet<string>(StringComparer.Ordinal) { area.id };
                var parent = area.parentZoneId;
                while (parent != null)
                {
                    if (!areas.TryGetValue(parent, out var ancestor) || !visited.Add(parent)) throw new InvalidDataException("The area hierarchy contains a missing parent or a cycle.");
                    parent = ancestor.parentZoneId;
                }
            }
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var spot in data.hotspots)
            {
                if (spot == null) throw new InvalidDataException("Hotspot is missing.");
                Text(spot.id, 100, "Hotspot ID"); Text(spot.title, 100, "Hotspot title"); Text(spot.description, 2000, "Training information", false); Text(spot.descriptionTr, 2000, "Turkish training information", false); Vector(spot.position, "Hotspot position");
                Text(spot.targetNode, 200, "Target node", false);
                if (spot.targetPosition != null) { Vector(spot.targetPosition, "Node-local hotspot position"); Text(spot.targetNode, 200, "Target node"); }
                if (!ids.Add(spot.id)) throw new InvalidDataException("Duplicate hotspot ID.");
                if (spot.zoneId != null) Text(spot.zoneId, 100, "Move to area");
                spot.video?.Validate();
            }
        }
        static void ValidateParts(List<ScenePart> parts)
        {
            if (parts == null) return;
            if (parts.Count > ScenePart.Maximum) throw new InvalidDataException("A scene can mark up to " + ScenePart.Maximum + " things.");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var part in parts)
            {
                if (part == null) throw new InvalidDataException("A marked thing is missing.");
                Text(part.id, 50, "Marked thing ID");
                if (!ids.Add(part.id)) throw new InvalidDataException("Two marked things share an ID.");
                Text(part.title?.en ?? part.title?.tr, 100, "Marked thing title"); Text(part.title?.tr, 100, "Marked thing title", false);
                Text(part.description?.en, LibraryIndex.MaximumDescription, "Marked thing description", false);
                Text(part.description?.tr, LibraryIndex.MaximumDescription, "Marked thing description", false);
                Vector(part.center, "Marked thing position"); Vector(part.size, "Marked thing size");
                if (part.size.Any(side => side <= 0 || side > 50) || float.IsNaN(part.yawDegrees) || float.IsInfinity(part.yawDegrees))
                    throw new InvalidDataException("The box of a marked thing is invalid.");
                if (part.modelSha256 != null && !GlbFiles.IsSha256(part.modelSha256)) throw new InvalidDataException("The model of a marked thing is invalid.");
                if (!Enum.IsDefined(typeof(DeviceMount), part.mount)) throw new InvalidDataException("The mount of a marked thing is invalid.");
            }
        }
        public static void Project(TrainingProject project)
        {
            if (project == null || (project.formatVersion != 1 && project.formatVersion != 2)) throw new InvalidDataException("Unsupported project version.");
            Text(project.id, 100, "Project ID"); Text(project.title, 100, "Project name"); Camera(project.overview); Editor(project.editor);
            if (project.equipment == null || project.equipment.Count > 64) throw new InvalidDataException("Equipment list is invalid.");
            var equipmentIds = new HashSet<string>(StringComparer.Ordinal);
            var equipmentNodes = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in project.equipment)
            {
                if (item == null) throw new InvalidDataException("Equipment definition is missing.");
                Text(item.id, 100, "Equipment ID"); Text(item.title, 100, "Equipment title"); Text(item.nodeName, 200, "Equipment node");
                foreach (var node in new[] { item.screenNode, item.motionNode, item.auxiliaryNode }) Text(node, 200, "Equipment part", false);
                if (!equipmentIds.Add(item.id) || !equipmentNodes.Add(item.nodeName) ||
                    !(EquipmentSession.Kinds.Contains(item.kind) || (item.library != null && DeviceLibrary.FromScenes.Any(d => d.Kind == item.kind))))
                    throw new InvalidDataException("Equipment ID, node or kind is invalid.");
                if (item.library != null) DeviceLibrary.Validate(item);
                else if (item.placement != null || item.nodeName.StartsWith(DeviceLibrary.NodePrefix, StringComparison.Ordinal))
                    throw new InvalidDataException("Only library devices have a placement.");
                if (item.task != null)
                {
                    var catalogue = PracticeTasks.For(item.kind) ?? throw new InvalidDataException("This equipment has no editable practice task.");
                    catalogue.Validate(item.task);
                }
            }
            ValidateBedLessons(project.bedTrainings, project.equipment);
            ValidateBedLessons(project.bedExams, project.equipment);
            ValidateTrainings(project);
            ValidateParts(project.parts);
            if (project.environmentId != project.editor.environmentId ||
                (project.navigationMode != "walking" && project.navigationMode != "seated" && project.navigationMode != "spectator"))
                throw new InvalidDataException("Project environment or navigation mode is invalid.");
            if (project.modelSha256 == null || project.modelSha256.Length != 64 || project.modelSha256.Any(c => !Uri.IsHexDigit(c)))
                throw new InvalidDataException("The model integrity hash is missing.");
            LocalPaths.ValidateRelative(project.modelFile);
            if ((project.splatFile == null) != (project.splatSha256 == null))
                throw new InvalidDataException("A splat needs both its file and its hash.");
            if (project.splatFile != null)
            {
                LocalPaths.ValidateRelative(project.splatFile);
                if (!GlbFiles.IsSha256(project.splatSha256)) throw new InvalidDataException("The splat integrity hash is invalid.");
                if (!project.splatFile.EndsWith(".ply", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("The splat file must be a .ply file.");
            }
        }

        // Catalogue null: action/value rules are skipped (callers without a pack registry); all other rules apply.
        public static void Training(Training training, TrainingProject project, IStepCatalogue catalogue)
        {
            if (training == null) throw new InvalidDataException("Training is missing.");
            Text(training.id, 100, "Training ID"); LocalName(training.title, "Training title");
            if (training.allowedMistakes < 0 || training.allowedMistakes > TrainingLimits.MaximumSteps) throw new InvalidDataException("Allowed mistakes is invalid.");
            if (training.steps == null || training.steps.Count < 1 || training.steps.Count > TrainingLimits.MaximumSteps)
                throw new InvalidDataException("A training needs 1 to " + TrainingLimits.MaximumSteps + " steps.");
            var hotspots = new HashSet<string>(project.editor?.hotspots?.Select(h => h.id) ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var step in training.steps)
            {
                if (step == null) throw new InvalidDataException("Step is missing.");
                Text(step.id, 100, "Step ID");
                if (!ids.Add(step.id)) throw new InvalidDataException("Duplicate step ID.");
                LocalText(step.text, "Step text"); LocalText(step.hint, "Step hint"); LocalText(step.lesson, "Practice explanation");
                switch (step.kind)
                {
                    case StepKinds.Visit:
                        if (!hotspots.Contains(step.target ?? "")) throw new InvalidDataException("A visit step points at a missing hotspot.");
                        break;
                    case StepKinds.Device:
                        var device = project.equipment?.FirstOrDefault(e => e?.id == step.target)
                            ?? (step.target == CockpitChecklist.EquipmentId ? CockpitChecklist.Definition() : null)
                            ?? throw new InvalidDataException("A device step points at a missing device.");
                        Text(step.action, 100, "Step action");
                        if (catalogue != null && !catalogue.Accepts(device.kind, step.action, step.value)) throw new InvalidDataException("The device does not accept this action.");
                        break;
                    case StepKinds.Say:
                        if (step.text == null || string.IsNullOrWhiteSpace(step.text.en + step.text.tr)) throw new InvalidDataException("A say step needs text.");
                        break;
                    case StepKinds.Question:
                        var q = step.question ?? throw new InvalidDataException("A question step needs a question.");
                        LocalName(q.prompt, "Question");
                        if (q.choices == null || q.choices.Count < TrainingLimits.MinimumChoices || q.choices.Count > TrainingLimits.MaximumChoices ||
                            q.answer < 0 || q.answer >= q.choices.Count)
                            throw new InvalidDataException("A question needs 2 to 4 choices and a valid answer.");
                        foreach (var choice in q.choices) LocalName(choice, "Choice");
                        break;
                    default: throw new InvalidDataException("Unknown step kind.");
                }
            }
        }

        static void LocalText(LocalText text, string field)
        {
            if (text == null) return;
            Text(text.en, TrainingLimits.MaximumText, field, false); Text(text.tr, TrainingLimits.MaximumText, field, false);
        }
        static void LocalName(LocalText text, string field)
        {
            if (text == null || string.IsNullOrWhiteSpace((text.en ?? "") + (text.tr ?? ""))) throw new InvalidDataException(field + " is invalid.");
            LocalText(text, field);
        }

        static void ValidateTrainings(TrainingProject project)
        {
            if (project.trainings == null || project.trainings.Count > TrainingLimits.MaximumTrainings)
                throw new InvalidDataException("A scene supports up to " + TrainingLimits.MaximumTrainings + " trainings.");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var training in project.trainings)
            {
                Training(training, project, null);
                if (!ids.Add(training.id)) throw new InvalidDataException("Duplicate training ID.");
            }
            if (project.defaultTrainingId != null && !ids.Contains(project.defaultTrainingId)) throw new InvalidDataException("The default training does not exist.");
        }

        static void ValidateBedLessons(List<BedTraining> lessons, List<EquipmentDefinition> equipment)
        {
            if (lessons == null) throw new InvalidDataException("Scenario list is missing.");
            var lessonTitles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var lesson in lessons)
            {
                if (lesson == null) throw new InvalidDataException("Bed scenario is missing.");
                Text(lesson.title, 100, "Scenario title"); Text(lesson.patientRequest, 300, "Patient request");
                if (!lessonTitles.Add(lesson.title) || !equipment.Any(e => e.id == lesson.equipmentId && e.kind == "bed"))
                    throw new InvalidDataException("A scenario requires a unique title and an existing bed.");
                if (lesson.targetDegrees < 15 || lesson.targetDegrees > EquipmentSession.MaximumBackrest || lesson.targetDegrees % 15 != 0)
                    throw new InvalidDataException("Choose a backrest target between 15 and 90 degrees, in 15-degree steps.");
            }
        }
    }

    public static class LocalPaths
    {
        public static void ValidateRelative(string relative)
        {
            if (string.IsNullOrWhiteSpace(relative) || relative.Length > 500 || Path.IsPathRooted(relative) || relative.Contains(":") ||
                relative.IndexOf('\0') >= 0 || relative.Split('/', '\\').Any(part => part == ".." || part == "." || part.Length == 0))
                throw new InvalidDataException("The model path must stay inside the project folder.");
        }
        public static string Resolve(string root, string relative)
        {
            ValidateRelative(relative);
            var canonicalRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var full = Path.GetFullPath(Path.Combine(canonicalRoot, relative.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar)));
            if (!full.StartsWith(canonicalRoot, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("A path outside the project folder was rejected.");
            var current = new DirectoryInfo(Path.GetDirectoryName(full));
            while (current != null && current.FullName.Length >= canonicalRoot.TrimEnd(Path.DirectorySeparatorChar).Length)
            {
                if (current.Exists && (current.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Linked folders inside a project are not supported.");
                current = current.Parent;
            }
            if (File.Exists(full) && (File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Linked files are not supported.");
            return full;
        }
    }
}
