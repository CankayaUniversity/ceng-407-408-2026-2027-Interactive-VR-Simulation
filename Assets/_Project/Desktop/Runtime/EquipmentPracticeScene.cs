using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GLTFast;
using UnityEngine;
using UnityEngine.Rendering;
using WorkplaceStudio.Core;
using Object = UnityEngine.Object;

namespace WorkplaceStudio.Desktop
{
    public sealed class EquipmentPracticeScene : IDisposable
    {
        public GameObject Root { get; }
        public EquipmentRig Rig { get; }
        public Bounds Bounds { get; private set; }
        public InfusionSet InfusionSet { get; private set; }
        readonly Transform device;
        readonly List<Material> roomMaterials = new List<Material>();

        EquipmentPracticeScene(GameObject root, EquipmentRig rig, Bounds bounds, Transform device)
        {
            Root = root;
            Rig = rig;
            Bounds = bounds;
            this.device = device;
        }

        // Hands-on props placed relative to the viewer: the pump gets an infusion set on a
        // tray to its right. Call before framing the camera, as the props widen the bounds.
        internal void AddProps(Vector3 towardViewer)
        {
            var definition = Rig.Definitions[0];
            if (definition.kind != "pump" || InfusionSet != null) return;
            InfusionSet = InfusionSet.Create(Root.transform, Rig, definition, device, Bounds, towardViewer, out var area);
            var bounds = Bounds;
            bounds.Encapsulate(area);
            Bounds = bounds;
        }

        internal static async Task<EquipmentPracticeScene> Create(Transform source, GltfImport importer,
            EquipmentDefinition definition, CancellationToken cancellation)
        {
            var staging = new GameObject("Practice import");
            staging.SetActive(false);
            staging.transform.SetPositionAndRotation(source.position, source.rotation);
            staging.transform.localScale = source.lossyScale;
            var room = new GameObject("Equipment practice: " + definition.title);
            room.SetActive(false);
            try
            {
                var instantiator = new GameObjectInstantiator(importer, staging.transform,
                    settings: new InstantiationSettings { Mask = ComponentType.Mesh });
                if (!await importer.InstantiateMainSceneAsync(instantiator, cancellation))
                    throw new InvalidDataException("The practice equipment could not be loaded.");
                cancellation.ThrowIfCancellationRequested();

                var nodes = staging.GetComponentsInChildren<Transform>(true).ToLookup(node => node.name, StringComparer.Ordinal);
                var parts = new Dictionary<string, Transform>(StringComparer.Ordinal);
                foreach (var name in new[] { definition.nodeName, definition.screenNode, definition.motionNode, definition.auxiliaryNode })
                {
                    if (string.IsNullOrEmpty(name) || parts.ContainsKey(name)) continue;
                    var matches = nodes[name].Take(2).ToArray();
                    if (matches.Length != 1) throw new InvalidDataException("Missing or ambiguous practice equipment part: " + name);
                    parts.Add(name, matches[0]);
                }
                var looseParts = parts.Values.Where(part => !parts.Values.Any(other => other != part && part.IsChildOf(other))).ToList();
                foreach (var part in looseParts) part.SetParent(room.transform, true);

                var renderers = room.GetComponentsInChildren<MeshRenderer>(true);
                if (renderers.Length == 0) throw new InvalidDataException("The practice equipment has no visible model.");
                var bounds = renderers[0].bounds;
                foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
                room.transform.position = -new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
                bounds.center += room.transform.position;
                foreach (var mesh in room.GetComponentsInChildren<MeshFilter>(true))
                    if (mesh.sharedMesh != null) mesh.gameObject.AddComponent<MeshCollider>().sharedMesh = mesh.sharedMesh;

                var rig = EquipmentRig.Create(room, new List<EquipmentDefinition> { definition }, parts);
                return new EquipmentPracticeScene(room, rig, bounds, parts[definition.nodeName]);
            }
            catch
            {
                Object.Destroy(room);
                throw;
            }
            finally { Object.Destroy(staging); }
        }

        internal void BuildRoom(Vector3 eye)
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) throw new InvalidOperationException("The training room shader is missing.");
            Material SurfaceMaterial(string name, Color color)
            {
                var material = new Material(shader) { name = name };
                roomMaterials.Add(material);
                material.SetColor("_BaseColor", color);
                return material;
            }
            var shell = new GameObject("Training room shell").transform;
            shell.SetParent(Root.transform, false);
            shell.position = Vector3.zero;
            var floor = SurfaceMaterial("Training room floor", new Color(.32f, .39f, .44f));
            var walls = SurfaceMaterial("Training room walls", new Color(.69f, .75f, .77f));
            var endWall = SurfaceMaterial("Training room end walls", new Color(.56f, .65f, .68f));

            // Keep the framing camera inside the room even for a wide device or a narrow viewport.
            const float thickness = .08f;
            float x = Mathf.Max(2.2f, Bounds.extents.x + .9f, Mathf.Abs(eye.x) + .7f);
            float z = Mathf.Max(2.2f, Bounds.extents.z + .9f, Mathf.Abs(eye.z) + .7f);
            float height = Mathf.Max(2.7f, Bounds.max.y + .9f, eye.y + .7f);
            void Surface(string name, Vector3 position, Vector3 size, Material material)
            {
                var surface = GameObject.CreatePrimitive(PrimitiveType.Cube);
                surface.name = name;
                surface.transform.SetParent(shell, false);
                surface.transform.localPosition = position;
                surface.transform.localScale = size;
                surface.GetComponent<Collider>().enabled = false;
                var renderer = surface.GetComponent<Renderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
            Surface("Floor", new Vector3(0, -.5f * thickness, 0), new Vector3(2 * x, thickness, 2 * z), floor);
            Surface("Ceiling", new Vector3(0, height, 0), new Vector3(2 * x, thickness, 2 * z), walls);
            Surface("Left wall", new Vector3(-x, height * .5f, 0), new Vector3(thickness, height, 2 * z), walls);
            Surface("Right wall", new Vector3(x, height * .5f, 0), new Vector3(thickness, height, 2 * z), walls);
            Surface("Front wall", new Vector3(0, height * .5f, z), new Vector3(2 * x, height, thickness), endWall);
            Surface("Back wall", new Vector3(0, height * .5f, -z), new Vector3(2 * x, height, thickness), endWall);
        }

        public void Dispose()
        {
            Root.SetActive(false);
            Object.Destroy(Root);
            foreach (var material in roomMaterials) Object.Destroy(material);
        }
    }
}
