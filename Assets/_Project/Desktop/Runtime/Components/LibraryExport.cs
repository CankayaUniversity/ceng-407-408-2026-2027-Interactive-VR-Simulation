using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GLTFast;
using GLTFast.Export;
using UnityEngine;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // Cuts a recognized device (bed, monitor, pump, call, or whole cockpit) out of the open scene into the shared
    // library as a self-contained GLB.
    public sealed class LibraryExport : ISceneComponent
    {
        readonly Func<string> folder;
        readonly Func<IReadOnlyList<GameObject>, string, Task<bool>> write;
        SceneContext context;
        // Kept, so the export shaders glTFast looks up by name stay loaded.
        static ShaderVariantCollection exportShaders;

        public LibraryExport(Func<string> folder, Func<IReadOnlyList<GameObject>, string, Task<bool>> write = null)
        {
            this.folder = folder ?? throw new ArgumentNullException(nameof(folder));
            this.write = write ?? WriteGlb;
        }

        public void Attach(SceneContext context) => this.context = context;
        public void Detach() => context = null;

        public bool CanAdd(Hotspot spot, out string equipmentKind)
        {
            equipmentKind = null;
            var scene = context?.Scene;
            if (scene?.Root == null || spot == null) return false;
            var node = PartAt(scene, spot);
            if (node == null) return false;
            if (node.GetComponentInParent<LibraryDeviceMarker>(true) != null) return false;
            var sceneRoot = scene.Root.transform;
            for (var current = node; current != null && current != sceneRoot; current = current.parent)
            {
                foreach (var pack in ContentPacks.All)
                {
                    if (!pack.Recognizes(current, out var kind)) continue;
                    var device = DeviceLibrary.Find(kind);
                    if (device != null && !device.FromModel) return false;
                    equipmentKind = kind;
                    return true;
                }
            }
            return false;
        }

        // The part a hotspot sits on: the node it names, else (the points of a generated scene name none) the smallest
        // part within 10 cm of it.
        static Transform PartAt(LoadedScene scene, Hotspot spot)
        {
            if (!string.IsNullOrEmpty(spot.targetNode)) return scene.Nodes.TryGetValue(spot.targetNode, out var named) ? named : null;
            if (spot.position == null) return null;
            var root = scene.Root.transform;
            return Physics.OverlapSphere(root.TransformPoint(Coordinates.ToUnity(spot.position)), .1f, ~((1 << 30) | (1 << 31)), QueryTriggerInteraction.Ignore)
                .Where(part => part.transform.IsChildOf(root)).OrderBy(part => part.bounds.size.sqrMagnitude).Select(part => part.transform).FirstOrDefault();
        }

        public async Task<LibraryItem> Add(Hotspot spot, CancellationToken cancellation = default)
        {
            if (!CanAdd(spot, out var kind)) throw new InvalidOperationException("This hotspot does not point at a recognized device.");
            // The scene may close while the file is written: what is needed later is taken now.
            var scene = context.Scene; var project = context.Project;
            var device = DeviceLibrary.Find(kind);
            IReadOnlyList<string> sourceNames;
            LocalText title;
            DeviceMount mount;
            if (kind == CockpitChecklist.Kind)
            {
                var roots = scene.Cockpit?.AircraftRoots;
                if (roots == null || roots.Count == 0) throw new InvalidOperationException("This scene has no cockpit rig.");
                sourceNames = roots.Where(r => r != null).Select(r => r.name).Distinct().ToArray();
                title = new LocalText { en = "Cockpit", tr = "Kokpit" };
                mount = DeviceMount.Floor;
            }
            else if (device != null)
            {
                sourceNames = new[] { device.SourceNode };
                var equipmentTitle = project?.equipment?.FirstOrDefault(e => e != null && e.nodeName == device.SourceNode && !string.IsNullOrWhiteSpace(e.title))?.title;
                title = new LocalText { en = equipmentTitle ?? device.Title };
                mount = device.Mount;
            }
            else throw new InvalidOperationException("Unknown library device kind: " + kind);
            return await Cut(scene, sourceNames, kind == CockpitChecklist.Kind ? scene.Cockpit.AircraftRoots : null,
                new LibraryItem { equipmentKind = kind, title = title, sourceScene = project?.title, mount = mount }, cancellation);
        }

        // Keeps any model of the open scene (SceneModels lists them).
        public async Task<LibraryItem> Add(SceneModel model, CancellationToken cancellation = default)
        {
            var scene = context?.Scene ?? throw new InvalidOperationException("No scene is open.");
            var item = new LibraryItem
            {
                equipmentKind = model.Kind, title = new LocalText { en = model.Title }, description = model.Description?.Copy(),
                sourceScene = context.Project?.title, sourceNode = model.Key, mount = model.Mount,
            };
            if (model.Sha256 == null) return await Cut(scene, model.Parts.Where(p => p != null).Select(p => p.name).Distinct().ToArray(), model.Parts, item, cancellation);
            if (model.Marked?.title != null) item.title = model.Marked.title.Copy();
            var libraryFolder = folder();
            var added = LibraryIndex.Add(libraryFolder, ProjectStore.DeviceModel(scene.ModelFile, model.Sha256), item);
            await SavePicture(libraryFolder, added, scene.ModelFile, cancellation);
            return added;
        }

        // The picture of a model that has no node in the scene: it is loaded, photographed and thrown away.
        internal static async Task SavePicture(string libraryFolder, LibraryItem item, string sceneModel, CancellationToken cancellation)
        {
            var stage = new GameObject("Library picture");
            stage.SetActive(false);
            try
            {
                var model = await LibraryDevices.Build(item.equipmentKind, stage.transform, null, false, cancellation, item.sha256, sceneModel);
                await SaveThumbnail(libraryFolder, item.sha256, new[] { model.gameObject }, cancellation);
            }
            catch (Exception error) when (!(error is OperationCanceledException)) { Debug.LogWarning("Could not render library thumbnail: " + error.Message); }
            finally { Discard(stage); }
        }

        async Task<LibraryItem> Cut(LoadedScene scene, IReadOnlyList<string> sourceNames, IReadOnlyList<Transform> live, LibraryItem item, CancellationToken cancellation)
        {
            item.sourceNode ??= item.equipmentKind == CockpitChecklist.Kind ? CockpitChecklist.Kind : sourceNames.FirstOrDefault();
            var libraryFolder = folder();
            Directory.CreateDirectory(libraryFolder);
            var tempGlb = Path.Combine(libraryFolder, "." + Guid.NewGuid().ToString("N") + ".tmp.glb");
            GameObject pristine = null, cloneHolder = null;
            try
            {
                cancellation.ThrowIfCancellationRequested();
                pristine = await scene.Pristine(cancellation);
                // Built by the app in this room (the nursing workstation): the file has no such node, the open room has.
                if (pristine != null && live != null && sourceNames.Any(name => !Has(pristine.transform, name))) { Discard(pristine); pristine = null; }
                List<GameObject> targets;
                if (pristine != null) targets = FindNodes(pristine.transform, sourceNames);
                else
                {
                    cloneHolder = new GameObject("Library export clones");
                    cloneHolder.SetActive(false);
                    targets = CloneNodes(live != null ? live.Where(r => r != null).Select(r => r.gameObject).ToList()
                        : FindNodes(scene.Root.transform, sourceNames), cloneHolder.transform);
                }
                if (targets.Count == 0) throw new InvalidDataException("Could not find the device nodes to export.");
                cancellation.ThrowIfCancellationRequested();
                bool ok = await write(targets, tempGlb);
                cancellation.ThrowIfCancellationRequested();
                if (!ok || !File.Exists(tempGlb)) throw new InvalidDataException("Could not export the device to GLB.");
                var added = LibraryIndex.Add(libraryFolder, tempGlb, item);
                await SaveThumbnail(libraryFolder, added.sha256, targets, cancellation);
                return added;
            }
            catch (OperationCanceledException error)
            {
                throw new InvalidDataException("The library export was cancelled.", error);
            }
            finally
            {
                if (File.Exists(tempGlb)) File.Delete(tempGlb);
                Discard(pristine);
                Discard(cloneHolder);
            }
        }

        static async Task<bool> WriteGlb(IReadOnlyList<GameObject> objects, string path)
        {
            if (exportShaders == null) exportShaders = Resources.Load<ShaderVariantCollection>("GltfExportShaders");
            var exportSettings = new ExportSettings
            {
                Format = GltfFormat.Binary,
                ImageDestination = ImageDestination.MainBuffer,
                ComponentMask = ComponentType.Mesh,
                FileConflictResolution = FileConflictResolution.Overwrite,
                JpgQuality = 90,
            };
            var objectSettings = new GameObjectExportSettings
            {
                OnlyActiveInHierarchy = false,
                DisabledComponents = true,
            };
            var export = new GameObjectExport(exportSettings, objectSettings);
            bool added = export.AddScene(objects is GameObject[] array ? array : objects.ToArray());
            bool saved = await export.SaveToFileAndDispose(path);
            return added && saved;
        }

        static bool Has(Transform root, string name) => root.GetComponentsInChildren<Transform>(true).Any(node => node != root && node.name == name);

        static List<GameObject> FindNodes(Transform root, IReadOnlyList<string> names)
        {
            var byName = new Dictionary<string, GameObject>(StringComparer.Ordinal);
            var queue = new Queue<Transform>();
            for (int i = 0; i < root.childCount; i++) queue.Enqueue(root.GetChild(i));
            while (queue.Count > 0)
            {
                var node = queue.Dequeue();
                if (!byName.ContainsKey(node.name)) byName.Add(node.name, node.gameObject);
                for (int i = 0; i < node.childCount; i++) queue.Enqueue(node.GetChild(i));
            }
            var result = new List<GameObject>(names.Count);
            foreach (var name in names)
            {
                if (!byName.TryGetValue(name, out var found)) throw new InvalidDataException("Could not find " + name + " in the scene model.");
                result.Add(found);
            }
            return result;
        }

        static List<GameObject> CloneNodes(IReadOnlyList<GameObject> live, Transform holder)
        {
            var clones = new List<GameObject>(live.Count);
            foreach (var source in live)
            {
                var clone = UnityEngine.Object.Instantiate(source, holder, true);
                clone.name = source.name;
                clones.Add(clone);
            }
            return clones;
        }

        static async Task SaveThumbnail(string libraryFolder, string sha256, IReadOnlyList<GameObject> targets, CancellationToken cancellation)
        {
            if (targets == null || targets.Count == 0 || cancellation.IsCancellationRequested) return;
            var pngPath = Path.ChangeExtension(LibraryIndex.FileOf(libraryFolder, sha256), ".png");
            if (File.Exists(pngPath)) return;
            GameObject subject = null;
            Texture2D texture = null;
            try
            {
                Transform root;
                if (targets.Count == 1) root = targets[0].transform;
                else
                {
                    subject = new GameObject("Thumbnail subject");
                    subject.SetActive(false);
                    CloneNodes(targets, subject.transform);
                    root = subject.transform;
                }
                texture = await DeviceThumbnail.Render(root, cancellation);
                if (texture != null) File.WriteAllBytes(pngPath, texture.EncodeToPNG());
            }
            catch (Exception error)
            {
                Debug.LogWarning("Could not render library thumbnail: " + error.Message);
            }
            finally
            {
                if (texture != null) Discard(texture);
                Discard(subject);
            }
        }

        static void Discard(UnityEngine.Object thing)
        {
            if (thing == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(thing); else UnityEngine.Object.DestroyImmediate(thing);
        }
    }
}
