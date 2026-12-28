using System.Linq;
using UnityEngine;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // Things marked in a captured room: what the centre dot (or the mouse) is on lights up softly, and the thing whose
    // point is open stays lit.
    public sealed partial class DesktopBootstrap
    {
        const float PartReach = 8f, AimedGlow = .22f, OpenGlow = .42f, GlowPerSecond = 2.2f;
        ScenePartMarker glowing;
        float glow;

        // The marked thing on a ray. The room's rough collider can stand a little in front of the thing's splats.
        ScenePartMarker PartUnder(Ray ray)
        {
            if (project?.parts == null || project.parts.Count == 0 || environment?.Root == null) return null;
            bool solid = Physics.Raycast(ray, out var hit, PartReach, ~((1 << 30) | (1 << 31)), QueryTriggerInteraction.Ignore);
            return ScenePartMarker.Under(environment.Root.transform, ray, solid ? hit.distance + .35f : PartReach, solid ? hit.point : (Vector3?)null);
        }

        Hotspot PointOf(ScenePartMarker thing) => thing == null ? null
            : project.editor.hotspots.FirstOrDefault(spot => spot.targetNode == thing.name && PointOpen(spot.id));

        void UpdateParts()
        {
            var cloud = environment?.Splat;
            if (cloud == null || project?.parts == null || project.parts.Count == 0) { glowing = null; glow = 0; return; }
            var open = selectedHotspot == null ? null : project.editor.hotspots.Find(spot => spot.id == selectedHotspot)?.targetNode;
            var wanted = open != null && environment.Nodes.TryGetValue(open, out var node) ? node.GetComponent<ScenePartMarker>() : null;
            float strength = OpenGlow;
            if (wanted == null && equipmentPractice == null && modal == null && ((ILibraryHost)this).PointerRay() is Ray ray)
            {
                strength = AimedGlow;
                var aimed = PartUnder(ray);
                wanted = editing || PointOf(aimed) != null ? aimed : null;
            }
            // One thing at a time: the last one fades out before the next lights up.
            float target = wanted != null && (wanted == glowing || glow <= 0) ? strength : 0;
            if (glow <= 0) glowing = wanted;
            glow = Mathf.MoveTowards(glow, target, Time.unscaledDeltaTime * GlowPerSecond);
            if (glowing == null) return;
            var tint = StudioTheme.Accent; tint.a = glow;
            cloud.Glow(glowing.ToBox, tint);
        }
    }
}
