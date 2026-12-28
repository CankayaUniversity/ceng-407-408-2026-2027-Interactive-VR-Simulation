using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GLTFast;
using GLTFast.Loading;
using GLTFast.Logging;
using UnityEngine;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    public static class Coordinates
    {
        // glTFast mirrors X when importing right-handed glTF into Unity.
        public static Vector3 ToUnity(float[] value) => new Vector3(-value[0], value[1], value[2]);
        public static float[] ToSource(Vector3 value) => new[] { -value.x, value.y, value.z };
        public static Quaternion Rotation(float[] r) => Quaternion.AngleAxis(-r[1] * Mathf.Rad2Deg, Vector3.up) *
            Quaternion.AngleAxis(r[0] * Mathf.Rad2Deg, Vector3.right) * Quaternion.AngleAxis(-r[2] * Mathf.Rad2Deg, Vector3.forward);
    }

    sealed class NoExternalDownloads : IDownloadProvider
    {
        public Task<IDownload> Request(Uri url) => Task.FromException<IDownload>(new InvalidDataException("External model resources are blocked."));
        public Task<ITextureDownload> RequestTexture(Uri url, bool nonReadable) => Task.FromException<ITextureDownload>(new InvalidDataException("External texture resources are blocked."));
    }

    public sealed class LoadedScene : IDisposable
    {
        public GameObject Root { get; }
        public Bounds Bounds { get; }
        public string ModelFile { get; internal set; }
        public IReadOnlyDictionary<string, Transform> Nodes => nodes;
        readonly Dictionary<string, Transform> nodes;
        public EquipmentRig Equipment { get; internal set; }
        // The visible look of a splat project; the model's own parts only collide then. Null for every other scene.
        public SplatCloud Splat { get; internal set; }
        // Set when the model is recognized as the cockpit (see CockpitRecognition); null for every other scene.
        public CockpitRig Cockpit { get; internal set; }
        readonly GltfImport importer;
        // A scene made of plain objects, for tests of code that only reads nodes.
        internal LoadedScene(GameObject root, Bounds bounds) : this(root, null, bounds) { }
        public LoadedScene(GameObject root, GltfImport importer, Bounds bounds)
        {
            Root = root; this.importer = importer; Bounds = bounds;
            // A library device contributes only its root: its parts repeat the names of the room's own devices.
            nodes = root.GetComponentsInChildren<Transform>(true)
                .Where(t => { var device = t.GetComponentInParent<LibraryDeviceMarker>(true); return device == null || device.transform == t; })
                .GroupBy(t => t.name).Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        }
        public Task<EquipmentPracticeScene> CreatePractice(EquipmentDefinition definition, CancellationToken cancellation) =>
            EquipmentPracticeScene.Create(Root.transform, importer, definition, cancellation, ModelFile);

        // A fresh, inactive copy of the imported model, without repairs, rigs or drawn dial faces.
        internal async Task<GameObject> Pristine(CancellationToken cancellation)
        {
            if (importer == null) return null;
            cancellation.ThrowIfCancellationRequested();
            var copy = new GameObject("Pristine - " + (Root != null ? Root.name : "model"));
            copy.SetActive(false);
            try
            {
                var instantiator = new GameObjectInstantiator(importer, copy.transform, settings: new InstantiationSettings { Mask = ComponentType.Mesh });
                if (!await importer.InstantiateMainSceneAsync(instantiator, cancellation))
                    throw new InvalidDataException("Could not instantiate the GLB scene.");
                cancellation.ThrowIfCancellationRequested();
                return copy;
            }
            catch
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(copy); else UnityEngine.Object.DestroyImmediate(copy);
                throw;
            }
        }

        // A library device added or removed while the room is open.
        internal void AddNode(Transform device) => nodes[device.name] = device;
        internal void RemoveNode(string name) => nodes.Remove(name);
        public void Dispose() { if (Root != null) UnityEngine.Object.Destroy(Root); importer?.Dispose(); }
    }

    public static class LocalSceneLoader
    {
        // Checks the hash and reads the splats off the main thread; the cloud is mirrored like the model.
        static Task<SplatCloudData> ReadSplat(string file, string sha256, CancellationToken cancellation) => Task.Run(() =>
        {
            SplatPly.Verify(file, sha256);
            cancellation.ThrowIfCancellationRequested();
            var data = SplatPly.Read(file);
            SplatCloud.ToUnity(data);
            return data;
        }, cancellation);

        public static async Task<LoadedScene> Load(string path, TrainingProject project, CancellationToken cancellation)
        {
            GlbFiles.Verify(path, project.modelSha256);
            cancellation.ThrowIfCancellationRequested();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var splat = project.splatFile == null ? null : ReadSplat(ProjectStore.SplatSource(path, project), project.splatSha256, cancellation);
            var root = new GameObject("Environment - " + project.environmentId);
            root.SetActive(false);
            var logger = new CollectingLogger();
            var importer = new GltfImport(downloadProvider: new NoExternalDownloads(), logger: logger);
            try
            {
                if (!await importer.LoadFile(path, importSettings: new ImportSettings { AnimationMethod = AnimationMethod.None }, cancellationToken: cancellation))
                    throw new InvalidDataException("Could not load the GLB model. Check format and texture support.");
                var instantiator = new GameObjectInstantiator(importer, root.transform, logger, new InstantiationSettings { Mask = ComponentType.Mesh });
                if (!await importer.InstantiateMainSceneAsync(instantiator, cancellation)) throw new InvalidDataException("Could not instantiate the GLB scene.");
                if (logger.Items != null && logger.Items.Any(item => item.Type == LogType.Error)) throw new InvalidDataException("The model could not be opened because some geometry or materials failed to load.");
                cancellation.ThrowIfCancellationRequested();
                var modelParts = splat == null ? null : root.GetComponentsInChildren<Renderer>(true);
                // Devices the model does not contain (oxygen, hand rub, waste, blood pressure) are built before colliders are added.
                ProceduralEquipment.Ensure(root.transform, project.equipment, practice: false);
                RoomRepairs.Apply(root.transform, NursingPack.IsRoom(root.transform));
                var template = DetailMaterials.FindTemplate(root.transform);
                foreach (var device in project.equipment.Where(d => d.library != null))
                    await LibraryDevices.Create(device, root.transform, template, practice: false, cancellation, path);
                var transform = project.editor.modelTransform;
                root.transform.position = Coordinates.ToUnity(transform.position);
                root.transform.rotation = Coordinates.Rotation(transform.rotation);
                root.transform.localScale = new Vector3(transform.scale[0], transform.scale[1], transform.scale[2]);
                var renderers = root.GetComponentsInChildren<Renderer>(true);
                if (renderers.Length == 0) throw new InvalidDataException("The model has no renderable geometry.");
                root.SetActive(true);
                var bounds = renderers[0].bounds;
                foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
                int count = 0;
                foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
                {
                    cancellation.ThrowIfCancellationRequested();
                    if (filter.sharedMesh == null) continue;
                    if (!filter.sharedMesh.isReadable) throw new InvalidDataException("Mesh data is not readable for collision. Use the desktop build settings.");
                    filter.gameObject.AddComponent<MeshCollider>().sharedMesh = filter.sharedMesh;
                    if (++count % 32 == 0) await Task.Yield();
                }
                cancellation.ThrowIfCancellationRequested();
                SplatCloud cloud = null;
                if (splat != null)
                {
                    // The splats are the look; the model only collides. Devices were made after modelParts was taken and stay visible.
                    foreach (var part in modelParts) part.enabled = false;
                    var data = await splat;
                    cancellation.ThrowIfCancellationRequested();
                    cloud = SplatCloud.Create(root.transform, data); cloud.LoadMilliseconds = watch.Elapsed.TotalMilliseconds;
                }
                ScenePartMarker.Create(root.transform, project.parts);
                var loaded = new LoadedScene(root, importer, bounds) { ModelFile = path, Splat = cloud };
                if (project.equipment.Count > 0) loaded.Equipment = EquipmentRig.Create(root, project.equipment, loaded.Nodes);
                return loaded;
            }
            catch { UnityEngine.Object.Destroy(root); importer.Dispose(); throw; }
        }
    }
}
