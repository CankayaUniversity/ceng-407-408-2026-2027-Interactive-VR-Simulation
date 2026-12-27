using System;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.InputSystem;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // Sitting down: a click on a stool, a chair or a sofa of the scene takes the visitor onto it, at a sitting person's
    // eye height and turned to the nearest thing to work on. A walking key or "Stand up" brings them back to where they stood.
    public sealed partial class DesktopBootstrap
    {
        // By the names the models carry. A pilot's seat belongs to the cockpit's own lesson, so "seat" alone is no chair.
        static readonly Regex SeatName = new Regex("tabure|sandalye|koltuk|stool|chair|sofa|couch", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex NoSeatName = new Regex("plant|ustu|wheelchair|table", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        const float SittingReach = 5f, SittingEye = .78f, SeatWithBack = .46f;

        Transform seatHolder;
        WorkplaceStudio.Core.Pose standingView;

        bool Sitting => navigation != null && navigation.OnChair;

        // The chair a hit belongs to: the highest named node that is no bigger than a sofa.
        Transform SeatOf(Transform hit, out Bounds bounds)
        {
            bounds = default; Transform found = null;
            if (environment?.Root == null || equipmentPractice != null || cockpitLesson != null) return null;
            for (var node = hit; node != null && node != environment.Root.transform; node = node.parent)
            {
                if (!SeatName.IsMatch(node.name) || NoSeatName.IsMatch(node.name)) continue;
                var parts = node.GetComponentsInChildren<Renderer>();
                if (parts.Length == 0) continue;
                var whole = parts[0].bounds;
                foreach (var part in parts) whole.Encapsulate(part.bounds);
                if (whole.size.y < .3f || whole.size.y > 1.6f || Mathf.Max(whole.size.x, whole.size.z) > 3.2f) continue;
                bounds = whole; found = node;
            }
            return found;
        }

        bool TrySit(RaycastHit hit)
        {
            if (hit.distance > SittingReach || !(SeatOf(hit.transform, out var bounds) is Transform)) return false;
            SitOn(bounds, hit.point);
            return true;
        }

        void SitOn(Bounds chair, Vector3 pressed)
        {
            var view = Sitting ? standingView : navigation.Capture();
            // A stool is as high as its seat; a chair's back stands above it. On a sofa one sits where one pressed.
            float seat = chair.min.y + (chair.size.y <= .75f ? chair.size.y : SeatWithBack);
            var place = new Vector3(chair.center.x, chair.min.y, chair.center.z);
            if (chair.size.x > 1.4f) place.x = Mathf.Clamp(pressed.x, chair.min.x + .4f, chair.max.x - .4f);
            if (chair.size.z > 1.4f) place.z = Mathf.Clamp(pressed.z, chair.min.z + .4f, chair.max.z - .4f);
            var eye = new Vector3(place.x, seat + SittingEye, place.z);

            var look = navigation.View.transform.forward;
            var work = project.editor.hotspots.Select(HotspotWorldPosition)
                .Concat(project.equipment.Select(e => environment.Nodes.TryGetValue(e.nodeName ?? "", out var node) ? node.position : eye))
                .Where(p => { float far = Flat(p - eye).magnitude; return far > .25f && far < 1.8f && Mathf.Abs(p.y - eye.y) < .8f; })
                .OrderBy(p => Flat(p - eye).sqrMagnitude).ToList();
            if (work.Count > 0) look = work[0] - eye;
            float yaw = Quaternion.LookRotation(Flat(look).sqrMagnitude > .001f ? Flat(look) : Vector3.forward).eulerAngles.y;
            float pitch = work.Count > 0 ? Mathf.Clamp(-Mathf.Atan2(look.y, Flat(look).magnitude) * Mathf.Rad2Deg, -10, 25) : 5;

            CloseCard();
            navigation.Spectator = false;
            var old = seatHolder;
            seatHolder = new GameObject("Sitting place").transform;
            seatHolder.position = place;
            navigation.SitDown(seatHolder, eye - place, yaw, pitch, .7f);
            if (old != null) Destroy(old.gameObject);
            standingView = view;
            sceneHelp?.Show("You are sitting · Right-click: look around · WASD: stand up");
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0, v.z);

        // Back on the feet where the visitor stood, still looking the same way.
        void StandUp()
        {
            if (!Sitting) return;
            var eye = Coordinates.ToUnity(standingView.position);
            var pose = navigation.Capture();
            pose.target = Coordinates.ToSource(eye + navigation.View.transform.forward * 2);
            pose.position = standingView.position; pose.fovDegrees = standingView.fovDegrees;
            bool captured = navigation.Captured;
            navigation.Unseat(pose);
            if (captured) navigation.CapturePointer();
        }

        // Every frame. Any other move (a point, Overview, a lesson's step) leaves the chair by itself.
        void UpdateSitting()
        {
            if (Sitting && !navigation.GlidingToSeat && navigation.Captured && Keyboard.current is Keyboard keys
                && (keys.wKey.wasPressedThisFrame || keys.aKey.wasPressedThisFrame || keys.sKey.wasPressedThisFrame || keys.dKey.wasPressedThisFrame)) StandUp();
            if (!Sitting && seatHolder != null) { Destroy(seatHolder.gameObject); seatHolder = null; }
            hap?.SetShown("hap-stand", Sitting);
        }
    }
}
