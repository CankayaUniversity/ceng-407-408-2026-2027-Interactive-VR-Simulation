using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // One thing of the open scene that the library can keep.
    public sealed class SceneModel
    {
        public string Key, Title, Kind = DeviceLibrary.ModelKind;
        // The file it already has: a placed library model or a thing marked in a captured room.
        public string Sha256;
        public LocalText Description;
        public DeviceMount Mount = DeviceMount.FloorOrWall;
        // The nodes it is made of; none for a thing marked in a captured room.
        public IReadOnlyList<Transform> Parts = Array.Empty<Transform>();
        public ScenePart Marked;
        // The nodes of all that are alike, to find the model somebody clicked.
        public IReadOnlyList<Transform> Everywhere = Array.Empty<Transform>();
        // How many alike stand in the scene (twenty lab stools are one entry).
        public int Count = 1;
    }

    // Finds the models of an open scene: the groups its file is made of, without the room itself.
    public static class SceneModels
    {
        // A group that covers this much of the scene's floor is the room, not a thing in it.
        const float RoomShare = .5f;
        static readonly HashSet<string> Shell = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "room", "floor", "wall", "walls", "ceiling", "ground", "terrain", "sky", "exterior", "collider", "airfield",
            "zemin", "tavan", "duvar", "duvarlar", "oda",
        };

        static readonly Regex Building = new Regex(@"\b(ceiling|door|window|glass|glazing|trim|skirting|frame|rail|light|lights|panel|panels|partition|column|beam|blind|curtain|socket|switch|services|vent|duct|pipe|sign)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public static IReadOnlyList<SceneModel> List(LoadedScene scene, TrainingProject project)
        {
            var result = new List<SceneModel>();
            if (scene?.Root == null) return result;
            var root = scene.Root.transform;
            foreach (var part in project?.parts ?? new List<ScenePart>())
                if (part?.modelSha256 != null)
                    result.Add(new SceneModel { Key = ScenePart.NodePrefix + part.id, Title = part.title?.en ?? part.title?.tr ?? part.id, Sha256 = part.modelSha256,
                        Description = part.description?.Copy(), Mount = part.mount, Marked = part });
            foreach (var device in project?.equipment ?? new List<EquipmentDefinition>())
                if (device?.librarySha256 != null && scene.Nodes.TryGetValue(device.nodeName, out var placed) && placed != null)
                {
                    var spot = project.editor?.hotspots?.FirstOrDefault(s => s.targetNode == device.nodeName);
                    result.Add(new SceneModel { Key = device.nodeName, Title = device.title, Kind = device.kind, Sha256 = device.librarySha256, Parts = new[] { placed },
                        Description = string.IsNullOrWhiteSpace(spot?.description) ? null : new LocalText { en = Short(spot.description), tr = Short(spot.descriptionTr) },
                        Mount = device.placement?.mount == DevicePlacement.Wall ? DeviceMount.Wall : DeviceMount.Floor });
                }
            var cockpit = scene.Cockpit?.AircraftRoots?.Where(r => r != null).ToArray();
            if (cockpit?.Length > 0 && !cockpit.Any(r => r.GetComponentInParent<LibraryDeviceMarker>(true) != null))
                result.Add(new SceneModel { Key = CockpitChecklist.Kind, Title = "Cockpit", Kind = CockpitChecklist.Kind, Mount = DeviceMount.Floor, Parts = cockpit });

            var bounds = LibraryDevices.MeshBounds(root, root);
            if (bounds == null) return result;
            var found = new List<SceneModel>();
            Collect(Level(root), root, bounds.Value, project, found, 0);
            // The same thing many times (stools, benches) is listed once.
            // Known devices first, then furniture; what belongs to the building comes last.
            foreach (var alike in found.OrderBy(m => m.Kind != DeviceLibrary.ModelKind ? 0 : Building.IsMatch(m.Title) ? 2 : 1).GroupBy(m => (m.Kind, Base: Regex.Replace(m.Title, @"\s*\d+$", ""), Vertices: m.Parts.Sum(Vertices))))
            {
                var first = alike.First(); first.Count = alike.Count();
                first.Everywhere = alike.SelectMany(m => m.Parts).ToArray();
                if (first.Count > 1) first.Title = alike.Key.Base;
                result.Add(first);
            }
            return result;
        }

        // The library entry this model already has, or null.
        public static LibraryItem InLibrary(SceneModel model, TrainingProject project, IEnumerable<LibraryItem> items) => items?.FirstOrDefault(i =>
            model.Sha256 != null ? string.Equals(i.sha256, model.Sha256, StringComparison.OrdinalIgnoreCase) : i.sourceNode == model.Key && i.sourceScene == project?.title);

        // The model a node of the scene belongs to, or null (the room itself).
        public static SceneModel At(IEnumerable<SceneModel> models, Transform node) => node == null ? null : models?.FirstOrDefault(m =>
            (m.Everywhere.Count > 0 ? m.Everywhere : m.Parts).Any(part => part != null && node.IsChildOf(part)));

        // The nodes the scene is made of: single wrapping nodes are skipped.
        static List<Transform> Level(Transform root)
        {
            var node = root;
            while (true)
            {
                var children = Children(node);
                if (children.Count != 1 || children[0].GetComponent<MeshFilter>() != null || Children(children[0]).Count == 0) return children;
                node = children[0];
            }
        }

        static List<Transform> Children(Transform node) =>
            Enumerable.Range(0, node.childCount).Select(node.GetChild).Where(c => c.GetComponentInParent<LibraryDeviceMarker>(true) == null).ToList();

        static void Collect(List<Transform> nodes, Transform root, Bounds room, TrainingProject project, List<SceneModel> found, int depth)
        {
            var names = new HashSet<string>(nodes.Select(n => n.name), StringComparer.Ordinal);
            // "Computer_fanring.001" belongs to "Computer" when both are there.
            string Owner(string name)
            {
                for (int cut = name.IndexOf('_', 1); cut > 0; cut = name.IndexOf('_', cut + 1))
                    if (names.Contains(name.Substring(0, cut))) return name.Substring(0, cut);
                return name;
            }
            foreach (var group in nodes.GroupBy(n => Owner(n.name)))
            {
                var parts = group.OrderBy(n => n.name == group.Key ? 0 : 1).ToArray();
                Bounds? size = null;
                foreach (var part in parts)
                    if (LibraryDevices.MeshBounds(part, root) is Bounds b) { if (size is Bounds s) { s.Encapsulate(b); size = s; } else size = b; }
                if (!(size is Bounds box)) continue;
                var title = Pretty(group.Key);
                bool shell = Shell.Contains(title.Split(' ').Last(w => !w.All(char.IsDigit) || title.All(c => char.IsDigit(c) || c == ' ')));
                if (shell || box.size.x * box.size.z >= RoomShare * room.size.x * room.size.z)
                {
                    // A room file can hold the furniture below its own node.
                    if (depth < 2 && parts.Length == 1 && Children(parts[0]).Count > 1) Collect(Children(parts[0]), root, room, project, found, depth + 1);
                    continue;
                }
                if (box.size.magnitude < .03f) continue;
                string kind = DeviceLibrary.ModelKind;
                foreach (var pack in ContentPacks.All)
                    if (pack.Recognizes(parts[0], out var known) && known != CockpitChecklist.Kind) { kind = known; break; }
                var device = DeviceLibrary.Find(kind);
                // Built in code and always offered under Devices: nothing to cut out.
                if (device != null && !device.FromModel) continue;
                var own = project?.equipment?.FirstOrDefault(e => e != null && e.nodeName == parts[0].name && !string.IsNullOrWhiteSpace(e.title))?.title;
                var spot = project?.editor?.hotspots?.FirstOrDefault(s => s.targetNode != null && parts.Any(p => p.name == s.targetNode));
                found.Add(new SceneModel
                {
                    Key = parts[0].name, Kind = kind, Parts = parts, Mount = device?.Kind == DeviceLibrary.ModelKind ? DeviceMount.FloorOrWall : device?.Mount ?? DeviceMount.FloorOrWall,
                    Title = own ?? (kind != DeviceLibrary.ModelKind ? device.Title : title),
                    Description = string.IsNullOrWhiteSpace(spot?.description) ? null : new LocalText { en = Short(spot.description), tr = Short(spot.descriptionTr) },
                });
            }
        }

        static int Vertices(Transform part) => part.GetComponentsInChildren<MeshFilter>(true).Sum(f => f.sharedMesh != null ? f.sharedMesh.vertexCount : 0);

        static string Short(string text) => text == null || text.Length <= LibraryIndex.MaximumDescription ? text : text.Substring(0, LibraryIndex.MaximumDescription - 1) + "…";

        // "NR_VisitorChair.001" -> "Visitor chair 1"
        internal static string Pretty(string name)
        {
            var text = Regex.Replace(name ?? "", @"^[A-Z]{2,3}_(?=[A-Z])", "");
            text = Regex.Replace(text, @"\.0*(\d+)$", " $1").Replace('_', ' ');
            text = Regex.Replace(text, @"(?<=[\p{Ll}])(?=[\p{Lu}])|(?<=\p{L})(?=\d)", " ");
            var words = Regex.Replace(text, @"\s+", " ").Trim().Split(' ');
            for (int i = 1; i < words.Length; i++)
                if (words[i].Length > 1 && char.IsUpper(words[i][0]) && words[i].Skip(1).All(char.IsLower)) words[i] = char.ToLowerInvariant(words[i][0]) + words[i].Substring(1);
            var pretty = string.Join(" ", words);
            return pretty.Length == 0 ? "Model" : char.ToUpperInvariant(pretty[0]) + pretty.Substring(1);
        }
    }
}
