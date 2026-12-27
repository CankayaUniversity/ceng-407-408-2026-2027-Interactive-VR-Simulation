using UnityEngine;

namespace WorkplaceStudio.Desktop
{
    // Piko's body in a scene. Piko has no feet: he glides through the air, bobbing a little, keeps beside the learner,
    // or flies to a point and hovers there facing the learner. Beside the learner he picks a place and stays there: looking
    // around never moves him, only walking away does (ShouldMove). A pinned Piko does not move at all. He rises over furniture in his way and stays inside the
    // room's bounds, so any scene works: a shipped room, a generated one or a splat room (its parts still collide).
    public sealed class PikoCompanion : MonoBehaviour
    {
        public enum Pose { Idle, Talk, Point, Wave, Success }

        const float Height = .5f, Radius = .18f, MaxSpeed = 2.4f, ArriveDistance = .12f;
        // Every layer but the learner's body (31) and the portrait's (30).
        const int Obstacles = ~((1 << 31) | (1 << 30));
        Camera view;
        Bounds room;
        Transform model;
        Animation clips;
        Vector3 velocity, goal, lookAt;
        bool following = true, hasLook, placed;
        float bobPhase;
        string playing;
        Vector3 modelOffset;

        Vector3 heading;
        public bool Arrived => (Position - heading).sqrMagnitude < ArriveDistance * ArriveDistance && velocity.sqrMagnitude < .05f;
        public bool Following => following;
        // Held where he is, whatever he is asked to do meanwhile; another room ends it.
        public bool Pinned { get; private set; }
        // Sent away: his body is not in the room. His voice and words go on.
        public bool Away { get; private set; }
        const float FarAway = 2.4f, FarAwaySmall = 1.6f, LeftBehind = 4.5f;
        Vector3 pinnedAt, visitAt, eyeThen, eyeBefore;
        bool settled;
        float still, hiddenFor;

        public void SetPinned(bool value)
        {
            if (Pinned == value) return;
            Pinned = value;
            if (value) pinnedAt = transform.position;
            // Free again: he stays here until the learner walks away.
            else if (following) { goal = transform.position; eyeThen = view.transform.position; settled = true; }
        }

        public void SetAway(bool value)
        {
            if (Away == value) return;
            Away = value; playing = null;
            if (model != null) model.gameObject.SetActive(!value);
            if (value) Pinned = false;
            else { if (!parked) { Follow(); Place(); } Play(Pose.Wave); }
        }

        // Whether a Piko waiting at `at` should pick a new place. The learner stood at `eyeThen` when he took this one;
        // `still` is how long the learner has stood still. Turning the head alone is never a reason.
        public static bool ShouldMove(Vector3 eye, Vector3 forward, Vector3 eyeThen, Vector3 at, float still, float hiddenFor, bool smallRoom)
        {
            var toPiko = at - eye; toPiko.y = 0; forward.y = 0;
            float distance = toPiko.magnitude;
            if (distance > LeftBehind) return true;
            if (still < .5f || (eye - eyeThen).sqrMagnitude < .25f) return false;
            if (distance > (smallRoom ? FarAwaySmall : FarAway) || hiddenFor > 1f) return true;
            // The learner walked up to him: too close, or in front of what they look at.
            return distance < .45f || (distance < .9f && Vector3.Dot(toPiko.normalized, forward.normalized) > .94f);
        }
        public Vector3 Position => transform.position;
        // Where a speech bubble goes: just over Piko's head.
        public Vector3 Head => transform.position + Vector3.up * (Height * .62f);
        // Kept further back and quiet (an exam).
        public bool Reserved { get; set; }

        public void Initialize(Camera camera, Bounds roomBounds)
        {
            view = camera; room = roomBounds;
            room.Expand(-.3f);
            if (room.size.x <= 0 || room.size.y <= 0 || room.size.z <= 0) room = roomBounds;
        }

        // Another room for Piko to fly in (the training room of a device); Initialize's room comes back with null.
        Bounds sceneRoom;
        bool hasSceneRoom;
        public void UseRoom(Bounds? other)
        {
            if (!hasSceneRoom) { sceneRoom = room; hasSceneRoom = true; }
            if (other is Bounds b) { room = b; room.Expand(-.3f); if (room.size.x <= 0 || room.size.z <= 0) room = b; }
            else room = sceneRoom;
            placed = false; Pinned = false;
        }

        // Puts a model copy (PikoPortrait.CreateSceneModel) inside, scaled to Piko's flying size and centred.
        public void Dress(GameObject copy)
        {
            if (copy == null) return;
            if (model != null) Destroy(model.gameObject);
            model = copy.transform;
            model.SetParent(transform, false);
            model.localPosition = Vector3.zero; model.localRotation = Quaternion.identity; model.localScale = Vector3.one;
            clips = copy.GetComponentInChildren<Animation>(true);
            playing = null;
            Play(Pose.Idle);
            var renderers = copy.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return;
            var bounds = renderers[0].bounds; foreach (var r in renderers) bounds.Encapsulate(r.bounds);
            float scale = bounds.size.y > 1e-4f ? Height / bounds.size.y : 1f;
            model.localScale = Vector3.one * scale;
            modelOffset = (transform.position - bounds.center) * scale;
            model.localPosition = modelOffset;
            foreach (var r in renderers) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            copy.SetActive(!Away);
        }

        // Comes beside the learner and waits there.
        public void Follow() { following = true; hasLook = false; parked = false; settled = false; }

        // Put at a waiting spot at once and keep him there, even in the middle of the view (a training room).
        bool parked;
        public void Park(Vector3 spot)
        {
            following = false; hasLook = false; parked = true; Pinned = false;
            goal = Inside(spot); transform.position = goal; velocity = Vector3.zero; placed = true;
        }

        // Fly back to the waiting spot.
        public void Return(Vector3 spot)
        {
            following = false; hasLook = false; parked = true;
            goal = Inside(spot);
        }

        // Flies to hover beside a point, between it and the learner, and turns to the learner.
        public void Visit(Vector3 point, Vector3? surfaceTop = null)
        {
            following = false; parked = false; settled = false;
            lookAt = point; hasLook = true;
            var eye = view.transform.position;
            var toLearner = eye - point; toLearner.y = 0;
            if (toLearner.sqrMagnitude < 1e-4f) toLearner = -view.transform.forward;
            toLearner.Normalize();
            var side = Vector3.Cross(Vector3.up, toLearner);
            float top = surfaceTop?.y ?? point.y;
            var hover = point + toLearner * .2f + side * .5f;
            hover.y = Mathf.Max(top + .25f, point.y + .15f);
            goal = Clear(Inside(hover), point);
        }

        // Straight to a place at once (a scene just opened).
        public void Place()
        {
            goal = FollowPoint(); Settle(); Pinned = false;
            transform.position = goal; velocity = Vector3.zero; placed = true;
        }

        public void Play(Pose pose)
        {
            if (clips == null || Away) return;
            string name = pose.ToString();
            if (clips[name] == null) name = pose == Pose.Talk ? "Idle" : pose == Pose.Point ? "Wave" : "Idle";
            if (clips[name] == null) return;
            bool loop = name == "Idle" || name == "Talk";
            if (playing == name && clips.IsPlaying(name)) return;
            clips[name].wrapMode = loop ? WrapMode.Loop : WrapMode.Once;
            clips.CrossFade(name, .25f);
            playing = name;
        }

        void Update()
        {
            if (view == null) return;
            if (!placed) Place();
            float dt = Mathf.Min(Time.deltaTime, .05f);
            Choose(dt);
            var position = Vector3.SmoothDamp(transform.position, heading, ref velocity, following ? .8f : .6f, MaxSpeed, dt);
            position = AvoidWalls(transform.position, position);
            bobPhase += dt * 1.6f;
            transform.position = position;
            if (model != null) model.localPosition = modelOffset + Vector3.up * (Mathf.Sin(bobPhase) * .035f);
            Face(dt);
            if (clips != null && playing != null && !clips.isPlaying) Play(Pose.Idle);
        }

        void Settle() { eyeThen = view.transform.position; settled = true; hiddenFor = 0; }

        // Where he heads now. A place is chosen once and kept while the learner only looks around.
        void Choose(float dt)
        {
            var eye = view.transform.position;
            still = (eye - eyeBefore).magnitude > .1f * dt ? 0 : still + dt;
            eyeBefore = eye;
            if (Pinned) { heading = pinnedAt; return; }
            if (parked) { heading = goal; return; }
            if (following)
            {
                bool seen = !Physics.Linecast(eye, transform.position, Obstacles, QueryTriggerInteraction.Ignore);
                hiddenFor = seen ? 0 : hiddenFor + dt;
                bool small = Mathf.Min(room.size.x, room.size.z) < 3f;
                if (!settled || ShouldMove(eye, view.transform.forward, eyeThen, goal, still, hiddenFor, small)) { goal = FollowPoint(); Settle(); }
                heading = goal;
                return;
            }
            // At a point: out of the middle of the view, chosen again only after the learner has moved there.
            if (!settled || (still > .15f && (eye - eyeThen).sqrMagnitude > .06f)) { visitAt = OutOfSight(goal); Settle(); }
            heading = visitAt;
        }

        // Front right of the learner, a little under the eyes; the left side when the right is in a wall.
        Vector3 FollowPoint()
        {
            var eye = view.transform.position;
            var forward = view.transform.forward; forward.y = 0;
            if (forward.sqrMagnitude < 1e-4f) forward = view.transform.up; forward.y = 0; forward.Normalize();
            var right = Vector3.Cross(Vector3.up, forward);
            float ahead = Reserved ? .5f : .95f, aside = Reserved ? .9f : .7f;
            // A small room (a cockpit) keeps Piko close and out of the view's middle.
            if (Mathf.Min(room.size.x, room.size.z) < 3f) { ahead *= .7f; aside *= .8f; }
            // Close to a bench the usual places are inside the furniture: then beside the learner at eye level, not in the middle of the view.
            foreach (var (front, side, lift) in new[] { (ahead, aside, -.25f), (.5f, Mathf.Max(aside, .6f), 0f), (.3f, Mathf.Max(aside, .6f), .1f) })
            foreach (var sign in new[] { 1f, -1f })
            {
                var spot = Inside(eye + forward * front + right * (side * sign) + Vector3.up * lift);
                if (!Physics.CheckSphere(spot, Radius, Obstacles, QueryTriggerInteraction.Ignore)
                    && !Physics.Linecast(eye, spot, Obstacles, QueryTriggerInteraction.Ignore)) return spot;
            }
            return Inside(eye + forward * .5f + Vector3.up * .15f);
        }

        // Beside a point, never between it and the learner: a hover spot in the middle of a close view moves out to
        // the side the learner sees it on (the right when in doubt).
        Vector3 OutOfSight(Vector3 spot)
        {
            var eye = view.transform;
            var local = eye.InverseTransformPoint(spot);
            if (local.z <= 0 || local.z > 2.2f) return spot;
            float halfWidth = Mathf.Tan(view.fieldOfView * .5f * Mathf.Deg2Rad) * view.aspect * local.z;
            float edge = halfWidth * .7f + Radius;
            if (Mathf.Abs(local.x) >= edge) return spot;
            local.x = local.x < -.05f ? -edge : edge;
            return Inside(eye.TransformPoint(local));
        }

        // A hover point that is in a wall or a cabinet moves up until it is free, and toward the target otherwise.
        Vector3 Clear(Vector3 spot, Vector3 target)
        {
            for (int i = 0; i < 8 && Physics.CheckSphere(spot, Radius, Obstacles, QueryTriggerInteraction.Ignore); i++)
                spot = Inside(spot + Vector3.up * .15f + (target - spot) * .1f);
            return spot;
        }

        // A step into a wall or furniture is turned into a rise over it.
        Vector3 AvoidWalls(Vector3 from, Vector3 to)
        {
            var move = to - from;
            float length = move.magnitude;
            if (length < 1e-4f) return to;
            if (!Physics.SphereCast(from, Radius * .8f, move / length, out var hit, length, Obstacles, QueryTriggerInteraction.Ignore)) return to;
            var rise = from + Vector3.up * Mathf.Min(length + .02f, MaxSpeed * Time.deltaTime);
            rise = Inside(rise);
            var slide = Vector3.ProjectOnPlane(move, hit.normal);
            var candidate = from + slide;
            if (!Physics.CheckSphere(candidate, Radius * .8f, Obstacles, QueryTriggerInteraction.Ignore)) return Inside(candidate + Vector3.up * .01f);
            return rise;
        }

        Vector3 Inside(Vector3 p)
        {
            if (room.size == Vector3.zero) return p;
            return new Vector3(Mathf.Clamp(p.x, room.min.x, room.max.x), Mathf.Clamp(p.y, room.min.y + .3f, room.max.y), Mathf.Clamp(p.z, room.min.z, room.max.z));
        }

        void Face(float dt)
        {
            Vector3 look;
            var travel = velocity; travel.y = 0;
            if (travel.sqrMagnitude > .6f) look = travel;
            else
            {
                look = view.transform.position - transform.position;
                // At the point: half toward it, half toward the learner, as if showing it.
                if (hasLook && Arrived) look = Vector3.Lerp(look.normalized, (lookAt - transform.position).normalized, .35f);
                look.y = 0;
            }
            if (look.sqrMagnitude < 1e-4f) return;
            var target = Quaternion.LookRotation(look.normalized, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, target, 1 - Mathf.Exp(-6f * dt));
        }
    }
}
