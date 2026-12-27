using System.Linq;
using UnityEngine;
using WorkplaceStudio.Core;
using Pose = WorkplaceStudio.Core.Pose;

namespace WorkplaceStudio.Desktop
{
    // The view of a training's step: when a step starts, the camera goes to what the step is about, so it is large and
    // clear beside the card. In an exam the whole device comes into view, never the part that is asked for.
    public sealed partial class DesktopBootstrap
    {
        const int SceneMask = ~((1 << 30) | (1 << 31));
        const float LargestSubject = 2.6f;
        TrainingStep viewedStep;
        TrainingRun viewedRun;

        // Every frame during a run: once for each step, when no other glide is under way.
        void UpdateTrainingView()
        {
            if (!Running) { viewedStep = null; viewedRun = null; return; }
            if (cockpitLesson != null || trainingRunner.Run.Finished || navigation.Moving || busy) return;
            var step = trainingRunner.Run.Current;
            if (step == null || step == viewedStep && viewedRun == trainingRunner.Run) return;
            viewedStep = step; viewedRun = trainingRunner.Run;
            var view = StepView(step);
            if (view == null || SameView(view, navigation.Capture())) return;
            int request = ++navigationRevision;
            navigation.MoveTo(view, result => { if (!destroyed && request == navigationRevision) previewFocus = null; }, ignoreObstacles: true);
        }

        static bool SameView(Pose a, Pose b) =>
            (Coordinates.ToUnity(a.position) - Coordinates.ToUnity(b.position)).sqrMagnitude < .0025f && Mathf.Abs(a.fovDegrees - b.fovDegrees) < 1
            && Vector3.Angle(Coordinates.ToUnity(a.target) - Coordinates.ToUnity(a.position), Coordinates.ToUnity(b.target) - Coordinates.ToUnity(b.position)) < 3;

        // The step's own target; an explanation or a question without one keeps the view, and before the first target it
        // looks at the one that comes next.
        Pose StepView(TrainingStep step)
        {
            var target = step.target;
            if (target == null)
            {
                var steps = trainingRunner.Training.steps;
                int at = steps.IndexOf(step);
                if (steps.Take(Mathf.Max(0, at)).Any(s => s?.target != null)) return null;
                target = steps.Skip(at).FirstOrDefault(s => s?.target != null)?.target;
                if (target == null) return null;
            }
            var spot = project.editor.hotspots.Find(h => h.id == target);
            if (spot != null) return CloseView(spot, whole: RunningExam);
            var device = environment?.Equipment?.Definitions.FirstOrDefault(d => d.id == target);
            if (device?.nodeName == null || !environment.Nodes.TryGetValue(device.nodeName, out var node) || ShapeOf(node) is not Bounds shape) return null;
            var beside = HotspotForEquipment(device.id, null)
                ?? project.editor.hotspots.OrderBy(h => (HotspotWorldPosition(h) - shape.center).sqrMagnitude).FirstOrDefault(h => (HotspotWorldPosition(h) - shape.center).magnitude < .8f);
            return FrameSubject(shape, node, ViewSide(beside, shape.center, node), shape.center);
        }

        Pose CloseView(Hotspot spot, bool whole, bool besideCard = true)
        {
            var at = HotspotWorldPosition(spot);
            var (shape, node) = SubjectOf(spot);
            if (whole)
            {
                // Everything of the area: the device its first point stands on, with the area's other points.
                var points = project.editor.hotspots.Where(h => h.zoneId != null && h.zoneId == spot.zoneId).ToList();
                if (points.Count > 0)
                {
                    (shape, node) = SubjectOf(points[0]);
                    foreach (var point in points)
                        if ((HotspotWorldPosition(point) - shape.center).magnitude < 1) shape.Encapsulate(HotspotWorldPosition(point));
                }
                return FrameSubject(shape, node, ViewSide(spot, shape.center, node), shape.center);
            }
            var nearest = shape.ClosestPoint(at);
            return FrameSubject(shape, node, ViewSide(spot, shape.center, node), Vector3.Lerp(shape.center, nearest, .3f), besideCard);
        }

        // What a point is about: its node or device, else the smallest thing right at the point, else a space around it.
        (Bounds, Transform) SubjectOf(Hotspot spot)
        {
            var at = HotspotWorldPosition(spot);
            if (EquipmentForHotspot(spot) is string id && environment.Equipment.Definitions.FirstOrDefault(d => d.id == id)?.nodeName is string name
                && environment.Nodes.TryGetValue(name, out var device) && ShapeOf(device) is Bounds whole && Largest(whole) < LargestSubject) return (whole, device);
            if (spot.targetNode != null && environment.Nodes.TryGetValue(spot.targetNode, out var own) && ShapeOf(own) is Bounds part && Largest(part) < LargestSubject) return (part, own);
            Bounds? best = null; Transform found = null; float bestScore = float.MaxValue;
            foreach (var renderer in environment.Root.GetComponentsInChildren<Renderer>())
            {
                var box = renderer.bounds;
                float size = Largest(box), away = Mathf.Sqrt(box.SqrDistance(at));
                if (away > .13f || size > LargestSubject || size < .04f) continue;
                float score = size + 2 * away;
                if (score >= bestScore) continue;
                bestScore = score; best = box; found = renderer.transform;
            }
            if (!best.HasValue) return (new Bounds(at, Vector3.one * .5f), null);
            // A detail of something bigger (a shelf of a bookcase, a socket on a long strip) is shown itself, not the whole.
            bool detail = spot.zoneId != null && project.editor.hotspots.Find(h => h.zoneId == spot.zoneId) != spot;
            float most = detail ? .8f : 1.8f;
            var near = new Bounds(best.Value.ClosestPoint(at), Vector3.one * most);
            var clipped = new Bounds();
            clipped.SetMinMax(Vector3.Max(best.Value.min, near.min), Vector3.Min(best.Value.max, near.max));
            return (clipped, found);
        }

        static float Largest(Bounds box) => Mathf.Max(box.size.x, Mathf.Max(box.size.y, box.size.z));

        static Bounds? ShapeOf(Transform node)
        {
            Bounds? shape = null;
            foreach (var part in node.GetComponentsInChildren<Renderer>()) { if (part.name.StartsWith("Curtain")) continue; var all = shape ?? part.bounds; all.Encapsulate(part.bounds); shape = all; }
            return shape;
        }

        // The side the area's saved view looks from; without one, the front of the device.
        Vector3 ViewSide(Hotspot spot, Vector3 centre, Transform node)
        {
            var area = spot == null ? null : project.editor.zones.Find(a => a.id == spot.zoneId);
            var side = area?.camera != null ? Coordinates.ToUnity(area.camera.position) - centre
                : node != null ? Vector3.ProjectOnPlane(node.forward, Vector3.up).normalized + Vector3.up * .4f
                : navigation.View.transform.position - centre;
            return side.sqrMagnitude < .01f ? new Vector3(0, .5f, 1).normalized : side.normalized;
        }

        // The subject fills most of the part of the screen the training's card leaves free, from the first side with
        // nothing in the way.
        Pose FrameSubject(Bounds shape, Transform node, Vector3 side, Vector3 centre, bool besideCard = true)
        {
            const float fov = 42f, fill = .74f;
            var size = stage.contentRect.size;
            float aspect = size.x > 0 && size.y > 0 ? size.x / size.y : navigation.View.aspect;
            float free = besideCard && size.x > 900 ? (size.x - 360) / size.x : 1;
            float vertical = Mathf.Tan(fov * .5f * Mathf.Deg2Rad), horizontal = vertical * aspect;
            float Distance(Vector3 direction)
            {
                var toView = Quaternion.Inverse(Quaternion.LookRotation(-direction, Vector3.up));
                float distance = .32f;
                for (int i = 0; i < 8; i++)
                {
                    var corner = toView * (shape.center - centre + Vector3.Scale(shape.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                    distance = Mathf.Max(distance, Mathf.Max(Mathf.Abs(corner.x) / (horizontal * free * fill), Mathf.Abs(corner.y) / (vertical * fill)) - corner.z);
                }
                return Mathf.Min(distance, 5f);
            }
            // Looked at both ways: a wall seen from outside the room has no surface on that side.
            bool Blocked(Vector3 from, Vector3 to) => Physics.Linecast(from, to, out var hit, SceneMask, QueryTriggerInteraction.Ignore)
                && !(node != null && (hit.transform == node || hit.transform.IsChildOf(node))) && shape.SqrDistance(hit.point) > .0025f;
            Vector3 best = side; float bestScore = float.MinValue;
            foreach (float lift in new[] { 0f, .35f, .8f })
                foreach (float turn in new[] { 0f, 25f, -25f, 50f, -50f, 80f, -80f, 130f, -130f, 180f })
                {
                    var direction = (Quaternion.Euler(0, turn, 0) * side + Vector3.up * lift).normalized;
                    float distance = Distance(direction);
                    var eye = centre + direction * distance;
                    float score = -Mathf.Abs(turn) / 200 - lift * .3f;
                    if (Physics.CheckSphere(eye, .1f, SceneMask, QueryTriggerInteraction.Ignore)) score -= 2;
                    var right = Vector3.Cross(Vector3.up, -direction).normalized;
                    var up = Vector3.Cross(-direction, right);
                    float reach = Mathf.Min(shape.extents.x + shape.extents.z, shape.extents.y * 2) * .3f;
                    foreach (var aim in new[] { centre, centre + right * reach, centre - right * reach, centre + up * reach * .5f })
                        if (Blocked(eye, aim) || Blocked(aim, eye)) score -= .5f;
                    if (score > bestScore) { bestScore = score; best = direction; }
                }
            float away = Distance(best);
            // Off the middle, to the left of the card.
            var aside = Vector3.Cross(Vector3.up, -best).normalized * (away * horizontal * (1 - free));
            return new Pose { position = Coordinates.ToSource(centre + best * away + aside), target = Coordinates.ToSource(centre + aside), fovDegrees = fov };
        }
    }
}
