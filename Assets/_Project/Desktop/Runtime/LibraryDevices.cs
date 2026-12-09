using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GLTFast;
using UnityEngine;
using WorkplaceStudio.Core;
using Object = UnityEngine.Object;

namespace WorkplaceStudio.Desktop
{
    // Marks the root of a device added from the device library and keeps what is needed to move it:
    // where its anchor (the middle of its base, or of its back for a wall device) lies relative to
    // its origin, and the rotation it has when it faces the room's +Z.
    public sealed class LibraryDeviceMarker : MonoBehaviour
    {
        public string EquipmentId { get; internal set; }
        public LibraryDevice Item { get; internal set; }
        internal Vector3 FloorOffset, WallOffset;
        internal Quaternion BaseRotation;

        // Puts the device with its anchor at a point of its parent's space, turned by yaw degrees.
        internal void Place(Vector3 point, float yaw, string mount)
        {
            var turn = Quaternion.Euler(0, yaw, 0);
            transform.localRotation = turn * BaseRotation;
            transform.localPosition = point + turn * (mount == DevicePlacement.Wall ? WallOffset : FloorOffset);
        }
        internal void Place(DevicePlacement placement) =>
            Place(Coordinates.ToUnity(placement.position), LibraryDevices.UnityYaw(placement.yawDegrees), placement.mount);
    }

    // Builds library devices: the bed, monitor, pump and nurse call are taken from the nursing
    // skills room model, the other four are built in code.
    public static class LibraryDevices
    {
        static string sourcePath, sourceSha;
        static Task<GltfImport> source;

        // The model the bed, monitor, pump and nurse call come from.
        public static void Configure(string path, string sha256) { sourcePath = path; sourceSha = sha256; }

        // Placements are stored like hotspot positions, in the model's own (mirrored) coordinates.
        internal static float UnityYaw(float storedYaw) => -storedYaw;
        internal static float StoredYaw(float unityYaw) => Mathf.Round(Mathf.Repeat(-unityYaw, 360f) * 10f) / 10f;

        static Task<GltfImport> Source()
        {
            if (source == null || source.IsFaulted || source.IsCanceled) source = LoadSource();
            return source;
        }

        static async Task<GltfImport> LoadSource()
        {
            if (sourcePath == null || !File.Exists(sourcePath)) throw new FileNotFoundException("The device library model is missing. Open the complete application folder.");
            GlbFiles.Verify(sourcePath, sourceSha);
            var importer = new GltfImport(downloadProvider: new NoExternalDownloads());
            if (!await importer.LoadFile(sourcePath, importSettings: new ImportSettings { AnimationMethod = AnimationMethod.None }))
            {
                importer.Dispose();
                throw new InvalidDataException("The device library model could not be loaded.");
            }
            return importer;
        }

        // Builds the device of a library definition under parent (the room, or a training room's staging
        // root) at its placement. Practice devices start unprepared, like the room's own in training,
        // and face the room's +Z there like every training-room device.
        internal static async Task<Transform> Create(EquipmentDefinition definition, Transform parent, Material template, bool practice, CancellationToken cancellation)
        {
            var device = await Build(definition.library, parent, template, practice, cancellation);
            device.name = definition.nodeName;
            var marker = device.GetComponent<LibraryDeviceMarker>();
            marker.EquipmentId = definition.id;
            if (practice) marker.Place(Coordinates.ToUnity(definition.placement.position), 0, definition.placement.mount);
            else marker.Place(definition.placement);
            return device;
        }

        // Frees the library model when the application closes; its devices must be gone by then.
        public static void Release()
        {
            if (source != null && source.Status == TaskStatus.RanToCompletion) source.Result.Dispose();
            source = null;
        }

        // The device of a library entry under parent, facing +Z; place it with its LibraryDeviceMarker.
        internal static async Task<Transform> Build(string kind, Transform parent, Material template, bool practice, CancellationToken cancellation)
        {
            var item = DeviceLibrary.Find(kind) ?? throw new InvalidDataException("The device library has no \"" + kind + "\".");
            var holder = new GameObject("Library device holder");
            holder.SetActive(false);
            try
            {
                Transform device;
                if (item.FromModel)
                {
                    var importer = await Source();
                    cancellation.ThrowIfCancellationRequested();
                    var staging = new GameObject("Library import");
                    staging.SetActive(false);
                    try
                    {
                        var instantiator = new GameObjectInstantiator(importer, staging.transform, settings: new InstantiationSettings { Mask = ComponentType.Mesh });
                        if (!await importer.InstantiateMainSceneAsync(instantiator, cancellation))
                            throw new InvalidDataException("The device library model could not be instantiated.");
                        cancellation.ThrowIfCancellationRequested();
                        var matches = staging.GetComponentsInChildren<Transform>(true).Where(t => t.name == item.SourceNode).Take(2).ToArray();
                        if (matches.Length != 1) throw new InvalidDataException("The device library model has no single " + item.SourceNode + ".");
                        device = matches[0];
                        device.SetParent(holder.transform, true);
                    }
                    finally { Object.Destroy(staging); }
                }
                else
                {
                    device = new GameObject(item.SourceNode).transform;
                    device.SetParent(holder.transform, false);
                    ProceduralEquipment.Build(kind, device, template, practice);
                }

                // The anchor from the shown meshes, in the holder's space (the room's axes).
                var bounds = MeshBounds(device, holder.transform) ?? new Bounds(device.localPosition, Vector3.zero);
                var marker = device.gameObject.AddComponent<LibraryDeviceMarker>();
                marker.Item = item;
                marker.BaseRotation = device.localRotation;
                marker.FloorOffset = device.localPosition - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
                marker.WallOffset = device.localPosition - new Vector3(bounds.center.x, bounds.center.y, bounds.min.z);
                device.SetParent(parent, false);
                return device;
            }
            // A device that failed to build is still in the holder and goes with it.
            finally { Object.Destroy(holder); }
        }

        // Bounds of the visible meshes below a node, in another transform's space; renderer bounds are
        // not reliable while the objects are inactive.
        public static Bounds? MeshBounds(Transform node, Transform space)
        {
            Bounds? result = null;
            var toSpace = space.worldToLocalMatrix;
            foreach (var filter in node.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null || filter.GetComponent<MeshRenderer>() == null) continue;
                bool shown = true;
                for (var t = filter.transform; t != null && t != node.parent; t = t.parent) shown &= t.gameObject.activeSelf;
                if (!shown) continue;
                var matrix = toSpace * filter.transform.localToWorldMatrix;
                var local = filter.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = matrix.MultiplyPoint3x4(local.center + Vector3.Scale(local.extents,
                        new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                    if (result is Bounds b) { b.Encapsulate(corner); result = b; } else result = new Bounds(corner, Vector3.zero);
                }
            }
            return result;
        }
    }
}
