using System;
using UnityEngine;
using UnityEngine.InputSystem;
using WorkplaceStudio.Core;
using Pose = WorkplaceStudio.Core.Pose;

namespace WorkplaceStudio.Desktop
{
    public enum DesktopMoveResult { Completed, Blocked, Cancelled }
    public sealed class DesktopNavigation : MonoBehaviour
    {
        public Camera View { get; private set; }
        public bool Captured => Cursor.lockState == CursorLockMode.Locked;
        public bool Moving { get; private set; }
        bool spectator, walkingNeedsGrounding = true;
        public bool Spectator
        {
            get => spectator;
            set { if (spectator != value) { spectator = value; walkingNeedsGrounding = true; vertical = 0; } }
        }
        public bool Ready { get; set; }
        public event Action Released;
        CharacterController body;
        float yaw, pitch, vertical;
        public float EyeHeight { get; private set; } = 1.65f;
        // Metres per second in every room; Shift multiplies it.
        public const float DefaultWalkSpeed = 2.6f, RunFactor = 1.8f;
        public float MovementSpeed { get; private set; } = DefaultWalkSpeed;
        Pose destination;
        Vector3 startPosition;
        Quaternion startRotation;
        float startFov, progress, moveSeconds = .8f;
        Func<float, float> moveEase;
        Action<DesktopMoveResult> moveCompleted;
        // Seated: the rig is a child of the seat, so a moving seat carries the camera with no per-frame correction.
        public bool Seated { get; private set; }
        // On a chair of the scene (not in the cockpit): the captured mouse looks around as it does while walking.
        public bool OnChair { get; private set; }
        public bool Looking { get; private set; }
        public bool HoldingToLook { get; private set; }
        Transform seatParent;
        Vector3 glideFrom, glideTo;
        Quaternion glideFromRotation;
        float glideProgress, glideSeconds;
        public bool GlidingToSeat { get; private set; }
        float lookProgress, lookSeconds, lookFromYaw, lookFromPitch, lookToYaw, lookToPitch;

        public void Initialize()
        {
            gameObject.layer = 31;
            body = gameObject.AddComponent<CharacterController>();
            body.height = 1.7f; body.radius = .18f; body.center = new Vector3(0, .85f, 0); body.skinWidth = .02f; body.stepOffset = .2f;
            var cameraObject = new GameObject("Desktop camera"); cameraObject.transform.SetParent(transform, false);
            cameraObject.transform.localPosition = Vector3.up * EyeHeight;
            View = cameraObject.AddComponent<Camera>(); View.tag = "MainCamera"; View.nearClipPlane = .02f; View.farClipPlane = 200;
            View.backgroundColor = StudioTheme.Page; View.clearFlags = CameraClearFlags.SolidColor;
            View.cullingMask = ~(1 << 30);
            StudioTheme.Changed += OnThemeChanged;
        }
        public void ConfigureForEnvironment(string environmentId, float? packSpeed = null)
        {
            CancelMove();
            var eye = View.transform.position;
            bool hospital = environmentId == "charite-operating-room";
            EyeHeight = hospital ? 2.4f : 1.65f;
            MovementSpeed = hospital ? 3.6f : packSpeed ?? DefaultWalkSpeed;
            body.enabled = false;
            body.height = EyeHeight + .05f;
            body.center = Vector3.up * (body.height * .5f);
            View.transform.localPosition = Vector3.up * EyeHeight;
            transform.position = eye - Vector3.up * EyeHeight;
            vertical = 0; walkingNeedsGrounding = true; body.enabled = true;
        }
        public Pose Capture() => new Pose { position = Coordinates.ToSource(View.transform.position), target = Coordinates.ToSource(View.transform.position + View.transform.forward), fovDegrees = View.fieldOfView };
        public Pose CaptureBeforeMove() => Moving
            ? new Pose
            {
                position = Coordinates.ToSource(startPosition),
                target = Coordinates.ToSource(startPosition + startRotation * Vector3.forward),
                fovDegrees = startFov
            }
            : Capture();
        public void Apply(Pose pose)
        {
            LeaveSeat(); CancelMove(); body.enabled = false;
            transform.position = Coordinates.ToUnity(pose.position) - Vector3.up * EyeHeight;
            var direction = Coordinates.ToUnity(pose.target) - View.transform.position;
            var look = Quaternion.LookRotation(direction.normalized, Vector3.up).eulerAngles;
            yaw = look.y; pitch = Mathf.Clamp(Mathf.DeltaAngle(0, look.x), -85, 85);
            transform.rotation = Quaternion.Euler(0, yaw, 0); View.transform.localRotation = Quaternion.Euler(pitch, 0, 0);
            View.fieldOfView = pose.fovDegrees; vertical = 0; walkingNeedsGrounding = true; body.enabled = true;
        }
        public void CapturePointer()
        {
            if (!Ready || Moving || Seated && !OnChair) return;
            if (!Spectator && !Seated) PrepareWalking();
            Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
        }
        public void ReleasePointer()
        {
            HoldingToLook = false;
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true; vertical = 0; Released?.Invoke();
        }
        void ApplySeatedLook()
        {
            transform.localRotation = Quaternion.Euler(0, yaw, 0); View.transform.localRotation = Quaternion.Euler(pitch, 0, 0);
        }
        // The rig goes under `seat` with the eye at `eyeLocal`; yaw and pitch are relative to the seat. seconds > 0 glides from the current pose.
        public void Seat(Transform seat, Vector3 eyeLocal, float yaw, float pitch, float seconds = 0f)
        {
            CancelMove(); EndSeatedLook();
            if (HoldingToLook) ReleasePointer();
            var fromEye = View.transform.position; var fromRotation = View.transform.rotation;
            if (!Seated) seatParent = transform.parent;
            Seated = true; body.enabled = false; vertical = 0;
            transform.SetParent(seat, false);
            View.transform.localPosition = Vector3.zero;
            this.yaw = yaw; this.pitch = Mathf.Clamp(pitch, -85, 85);
            glideTo = eyeLocal; GlidingToSeat = seconds > 0;
            if (GlidingToSeat)
            {
                glideFrom = seat.InverseTransformPoint(fromEye); glideFromRotation = Quaternion.Inverse(seat.rotation) * fromRotation;
                glideProgress = 0; glideSeconds = seconds;
                transform.localPosition = glideFrom; transform.localRotation = glideFromRotation; View.transform.localRotation = Quaternion.identity;
            }
            else { transform.localPosition = eyeLocal; ApplySeatedLook(); }
        }
        public void SitDown(Transform place, Vector3 eyeLocal, float yaw, float pitch, float seconds)
        {
            Seat(place, eyeLocal, yaw, pitch, seconds); OnChair = true;
        }
        public void Unseat(Pose pose)
        {
            LeaveSeat(); Apply(pose);
        }
        // Back to the old parent with the camera where it is now; Apply and MoveTo call it first, so no other move runs under a seat.
        void LeaveSeat()
        {
            if (!Seated) return;
            EndSeatedLook(); GlidingToSeat = false;
            if (HoldingToLook) ReleasePointer();
            var eye = View.transform.position; var look = View.transform.rotation.eulerAngles;
            Seated = false; OnChair = false;
            transform.SetParent(seatParent, false); seatParent = null;
            View.transform.localPosition = Vector3.up * EyeHeight;
            yaw = look.y; pitch = Mathf.Clamp(Mathf.DeltaAngle(0, look.x), -85, 85);
            transform.position = eye - Vector3.up * EyeHeight;
            transform.rotation = Quaternion.Euler(0, yaw, 0); View.transform.localRotation = Quaternion.Euler(pitch, 0, 0);
            vertical = 0; walkingNeedsGrounding = true; body.enabled = true;
        }
        void EndSeatedLook() { Looking = false; }
        // Eases the seated yaw/pitch so `world` lands on `viewport` (x right, y up, 0..1).
        public void LookAt(Vector3 world, Vector2 viewport, float seconds)
        {
            if (!Seated) return;
            // A glide keeps running; the look is solved from where the eye will be.
            var origin = GlidingToSeat ? glideTo : transform.localPosition;
            var target = transform.parent != null ? transform.parent.InverseTransformPoint(world) : world;
            var d = (target - origin).normalized;
            if (d.sqrMagnitude < .5f) return;
            float tan = Mathf.Tan(View.fieldOfView * .5f * Mathf.Deg2Rad);
            var r = new Vector3((viewport.x - .5f) * 2 * tan * View.aspect, (viewport.y - .5f) * 2 * tan, 1).normalized;
            // (Rx(p) r).y = d.y with y' = ry cos p - rz sin p; take the root nearest the current pitch.
            float radius = Mathf.Sqrt(r.y * r.y + r.z * r.z), phase = Mathf.Atan2(r.z, r.y) * Mathf.Rad2Deg;
            float arc = Mathf.Acos(Mathf.Clamp(d.y / radius, -1, 1)) * Mathf.Rad2Deg;
            float a = Mathf.DeltaAngle(0, arc - phase), b = Mathf.DeltaAngle(0, -arc - phase);
            float toPitch = Mathf.Clamp(Mathf.Abs(a - pitch) <= Mathf.Abs(b - pitch) ? a : b, -85, 85);
            float p = toPitch * Mathf.Deg2Rad;
            var v = new Vector3(r.x, r.y * Mathf.Cos(p) - r.z * Mathf.Sin(p), r.y * Mathf.Sin(p) + r.z * Mathf.Cos(p));
            float toYaw = (Mathf.Atan2(d.x, d.z) - Mathf.Atan2(v.x, v.z)) * Mathf.Rad2Deg;
            toYaw = yaw + Mathf.DeltaAngle(yaw, toYaw);
            if (seconds <= 0) { yaw = toYaw; pitch = toPitch; ApplySeatedLook(); Looking = false; return; }
            lookFromYaw = yaw; lookFromPitch = pitch; lookToYaw = toYaw; lookToPitch = toPitch;
            lookProgress = 0; lookSeconds = seconds; Looking = true;
        }
        // Seated right-button press: the pointer is captured for looking.
        public void BeginHoldToLook()
        {
            if (!Seated) return;
            HoldingToLook = true; Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
        }
        public void HoldToLook(bool rightPressed)
        {
            if (!Seated || !HoldingToLook) return;
            if (!rightPressed) ReleasePointer();
        }
        void UpdateSeated()
        {
            var mouse = Mouse.current;
            if (HoldingToLook) HoldToLook(mouse != null && mouse.rightButton.isPressed);
            if ((HoldingToLook || OnChair && !GlidingToSeat) && Captured && Application.isFocused && mouse != null)
            {
                var movement = mouse.delta.ReadValue();
                if (movement.sqrMagnitude > 0)
                {
                    Looking = false;
                    yaw += movement.x * .12f; pitch = Mathf.Clamp(pitch - movement.y * .12f, -85, 85); ApplySeatedLook();
                }
            }
            AdvanceSeated(Time.unscaledDeltaTime);
        }
        // The seat glide and the eased look, per frame; public so tests can step them without a player loop.
        public void AdvanceSeated(float dt)
        {
            if (!Seated) return;
            if (Looking)
            {
                lookProgress = Mathf.Min(1, lookProgress + dt / lookSeconds);
                float t = lookProgress * lookProgress * (3 - 2 * lookProgress);
                yaw = Mathf.Lerp(lookFromYaw, lookToYaw, t); pitch = Mathf.Lerp(lookFromPitch, lookToPitch, t);
                if (lookProgress >= 1) Looking = false;
                if (!GlidingToSeat) ApplySeatedLook();
            }
            if (GlidingToSeat)
            {
                glideProgress = Mathf.Min(1, glideProgress + dt / glideSeconds);
                float t = 1 - Mathf.Pow(1 - glideProgress, 3);
                var to = Quaternion.Euler(pitch, yaw, 0);
                transform.localPosition = Vector3.Lerp(glideFrom, glideTo, t);
                var angles = Quaternion.Slerp(glideFromRotation, to, t).eulerAngles;
                transform.localRotation = Quaternion.Euler(0, angles.y, 0); View.transform.localRotation = Quaternion.Euler(Mathf.Clamp(Mathf.DeltaAngle(0, angles.x), -85, 85), 0, 0);
                if (glideProgress >= 1) { GlidingToSeat = false; transform.localPosition = glideTo; ApplySeatedLook(); }
            }
        }
        // A move of `seconds` along `ease` (smoothstep when null), in real time so a paused game does not stop it.
        public void MoveTo(Pose pose, Action<DesktopMoveResult> completed, bool ignoreObstacles = false, float seconds = .8f, Func<float, float> ease = null)
        {
            LeaveSeat(); CancelMove(); ReleasePointer();
            Vector3 to = Coordinates.ToUnity(pose.position), from = View.transform.position;
            Vector3 delta = to - from;
            // Preserve the existing editor's blocked-path behavior; no teleport through equipment.
            if (!ignoreObstacles && delta.magnitude > .03f)
                foreach (var offset in new[] { Vector3.zero, Vector3.right * .08f, Vector3.left * .08f, Vector3.up * .08f, Vector3.down * .08f })
                    if (Physics.Raycast(from + offset, delta.normalized, delta.magnitude, ~((1 << 30) | (1 << 31)), QueryTriggerInteraction.Ignore)) { completed(DesktopMoveResult.Blocked); return; }
            startPosition = from; startRotation = View.transform.rotation; startFov = View.fieldOfView;
            destination = pose; progress = 0; moveSeconds = Mathf.Max(.01f, seconds); moveEase = ease;
            Moving = true; body.enabled = false; moveCompleted = completed;
        }
        public void CancelMove()
        {
            if (!Moving) return;
            Moving = false; walkingNeedsGrounding = true; if (body != null) body.enabled = true;
            var callback = moveCompleted; moveCompleted = null; callback?.Invoke(DesktopMoveResult.Cancelled);
        }
        void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame) { CancelMove(); ReleasePointer(); }
            if (Moving)
            {
                progress = Mathf.Min(1, progress + Time.unscaledDeltaTime / moveSeconds);
                float t = moveEase != null ? moveEase(progress) : progress * progress * (3 - 2 * progress);
                Vector3 eye = Vector3.Lerp(startPosition, Coordinates.ToUnity(destination.position), t);
                transform.position = eye - Vector3.up * EyeHeight;
                var targetRotation = Quaternion.LookRotation(Coordinates.ToUnity(destination.target) - Coordinates.ToUnity(destination.position), Vector3.up);
                var angles = Quaternion.Slerp(startRotation, targetRotation, t).eulerAngles;
                yaw = angles.y; pitch = Mathf.Clamp(Mathf.DeltaAngle(0, angles.x), -85, 85);
                transform.rotation = Quaternion.Euler(0, yaw, 0); View.transform.localRotation = Quaternion.Euler(pitch, 0, 0);
                View.fieldOfView = Mathf.Lerp(startFov, destination.fovDegrees, t);
                if (progress >= 1) { Moving = false; walkingNeedsGrounding = true; body.enabled = true; var callback = moveCompleted; moveCompleted = null; callback?.Invoke(DesktopMoveResult.Completed); }
                return;
            }
            if (Seated) { UpdateSeated(); return; }
            if (!Ready || !Captured || keyboard == null || !Application.isFocused) return;
            var mouse = Mouse.current;
            if (mouse != null)
            {
                var movement = mouse.delta.ReadValue(); yaw += movement.x * .12f; pitch = Mathf.Clamp(pitch - movement.y * .12f, -85, 85);
                transform.rotation = Quaternion.Euler(0, yaw, 0); View.transform.localRotation = Quaternion.Euler(pitch, 0, 0);
            }
            float x = (keyboard.dKey.isPressed ? 1 : 0) - (keyboard.aKey.isPressed ? 1 : 0);
            float z = (keyboard.wKey.isPressed ? 1 : 0) - (keyboard.sKey.isPressed ? 1 : 0);
            var direction = transform.right * x + (Spectator ? View.transform.forward : transform.forward) * z;
            bool shift = keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed;
            bool control = keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed;
            if (Spectator) direction += Vector3.up * ((shift ? 1 : 0) - (control ? 1 : 0));
            float dt = Mathf.Min(Time.deltaTime, .05f);
            if (Spectator) { body.enabled = false; transform.position += Vector3.ClampMagnitude(direction, 1) * MovementSpeed * dt; body.enabled = true; }
            else MoveWalking(direction, shift, dt);
        }
        void PrepareWalking()
        {
            if (!walkingNeedsGrounding) return;
            walkingNeedsGrounding = false; vertical = 0;
            // Saved poses describe the eye, not the feet. A taller walking profile can
            // otherwise spawn the capsule below a single-sided scanned floor.
            Physics.SyncTransforms();
            var hits = Physics.RaycastAll(View.transform.position, Vector3.down, EyeHeight * 4,
                ~((1 << 30) | (1 << 31)), QueryTriggerInteraction.Ignore);
            float nearest = float.PositiveInfinity;
            RaycastHit floor = default;
            float minNormal = Mathf.Cos(body.slopeLimit * Mathf.Deg2Rad);
            foreach (var hit in hits)
                if (hit.normal.y >= minNormal && hit.distance < nearest) { nearest = hit.distance; floor = hit; }
            if (float.IsPositiveInfinity(nearest)) return;
            body.enabled = false;
            var feet = transform.position; feet.y = floor.point.y + body.skinWidth;
            transform.position = feet; body.enabled = true;
        }
        // Shared walking step for desktop input and future device adapters.
        public void MoveWalking(Vector3 direction, bool faster, float deltaTime)
        {
            if (!Ready || Moving || Spectator || Seated) return;
            PrepareWalking();
            float dt = Mathf.Clamp(deltaTime, 0, .05f);
            direction = Vector3.ClampMagnitude(Vector3.ProjectOnPlane(direction, Vector3.up), 1);
            vertical = body.isGrounded ? -1 : Mathf.Max(-12, vertical - 9.81f * dt);
            var collisions = body.Move((direction * MovementSpeed * (faster ? RunFactor : 1) + Vector3.up * vertical) * dt);
            if ((collisions & CollisionFlags.Below) != 0) vertical = -1;
        }
        void OnApplicationFocus(bool focused) { if (!focused) { CancelMove(); ReleasePointer(); } }
        void OnDisable() { CancelMove(); ReleasePointer(); }
        void OnThemeChanged() { if (View != null) View.backgroundColor = StudioTheme.Page; }
        void OnDestroy() => StudioTheme.Changed -= OnThemeChanged;
    }
}
