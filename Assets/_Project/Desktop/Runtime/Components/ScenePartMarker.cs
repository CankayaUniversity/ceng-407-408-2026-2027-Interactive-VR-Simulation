using System.Collections.Generic;
using UnityEngine;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // A thing marked in a captured room. Splats have no objects, so a box says where the thing is: a click in the box
    // opens the thing's own point and the splats in it light up. It has no collider, so walking stays as it was.
    public sealed class ScenePartMarker : MonoBehaviour
    {
        public ScenePart Part { get; private set; }

        // From the world into the box, which runs from -.5 to .5 there.
        public Matrix4x4 ToBox => Matrix4x4.Scale(new Vector3(1 / Part.size[0], 1 / Part.size[1], 1 / Part.size[2])) * transform.worldToLocalMatrix;

        public static void Create(Transform room, IReadOnlyList<ScenePart> parts)
        {
            if (parts == null) return;
            foreach (var part in parts)
            {
                var node = new GameObject(ScenePart.NodePrefix + part.id).transform;
                node.SetParent(room, false);
                node.localPosition = Coordinates.ToUnity(part.center);
                // Unity's x axis is mirrored, so the turn goes the other way.
                node.localRotation = Quaternion.Euler(0, -part.yawDegrees, 0);
                node.gameObject.AddComponent<ScenePartMarker>().Part = part;
            }
        }

        float Volume => Part.size[0] * Part.size[1] * Part.size[2];

        static bool Holds(Vector3 p) => Mathf.Abs(p.x) <= .55f && Mathf.Abs(p.y) <= .55f && Mathf.Abs(p.z) <= .55f;

        // The marked thing a ray meets first within reach. One the viewer stands in (a desk they lean over) is no target.
        // Boxes overlap (a bin under a desk): when the ray's surface is known, the smallest box around it wins.
        public static ScenePartMarker Under(Transform room, Ray ray, float reach, Vector3? surface = null)
        {
            ScenePartMarker nearest = null, around = null;
            float first = 0;
            foreach (var thing in room.GetComponentsInChildren<ScenePartMarker>())
            {
                var box = thing.ToBox;
                Vector3 from = box.MultiplyPoint3x4(ray.origin), along = box.MultiplyVector(ray.direction);
                float enter = 0, leave = reach;
                for (int axis = 0; axis < 3; axis++)
                {
                    if (Mathf.Abs(along[axis]) < 1e-6f) { if (Mathf.Abs(from[axis]) > .5f) leave = -1; continue; }
                    float a = (-.5f - from[axis]) / along[axis], b = (.5f - from[axis]) / along[axis];
                    enter = Mathf.Max(enter, Mathf.Min(a, b)); leave = Mathf.Min(leave, Mathf.Max(a, b));
                }
                if (enter <= 0 || enter > leave) continue;
                if (nearest == null || enter < first) { first = enter; nearest = thing; }
                if (surface is Vector3 point && Holds(box.MultiplyPoint3x4(point)) && (around == null || thing.Volume < around.Volume)) around = thing;
            }
            return around != null ? around : nearest;
        }
    }
}
