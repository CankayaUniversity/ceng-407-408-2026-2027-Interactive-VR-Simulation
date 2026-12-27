#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Threading;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using WorkplaceStudio.Core;
using WorkplaceStudio.Desktop;
using Pose = WorkplaceStudio.Core.Pose;

namespace WorkplaceStudio.Tests
{
    public sealed class DesktopNavigationTests
    {
        GameObject rig, obstacle, seatObject;
        DesktopNavigation navigation;
        [SetUp] public void SetUp()
        {
            rig = new GameObject("Desktop navigation test");
            navigation = rig.AddComponent<DesktopNavigation>(); navigation.Initialize();
            navigation.Apply(new Pose { position = new[] { -3000f, 2f, 3000f }, target = new[] { -3000f, 2f, 2990f } });
        }
        [TearDown] public void TearDown() { Object.DestroyImmediate(rig); if (seatObject != null) Object.DestroyImmediate(seatObject); if (obstacle != null) Object.DestroyImmediate(obstacle); }
        [Test] public void SourceCoordinatesRoundTripWithoutHandednessDrift()
        {
            var source = new[] { -5.1407764f, 2.7760885f, -4.3897204f };
            CollectionAssert.AreEqual(source, Coordinates.ToSource(Coordinates.ToUnity(source)));
            Assert.That(Coordinates.ToUnity(source).x, Is.GreaterThan(0));
        }
        [Test] public void ApplyAndCaptureKeepEyePositionAndWorldUp()
        {
            var capture = navigation.Capture();
            Assert.That(capture.position[0], Is.EqualTo(-3000).Within(.001));
            Assert.That(capture.position[1], Is.EqualTo(2).Within(.001));
            Assert.That(capture.position[2], Is.EqualTo(3000).Within(.001));
            Assert.That(Vector3.Dot(navigation.View.transform.up, Vector3.up), Is.EqualTo(1).Within(.0001));
        }
        [Test] public void CancellationSettlesAsCancelledRatherThanBlocked()
        {
            DesktopMoveResult? result = null;
            navigation.MoveTo(new Pose { position = new[] { -3000f, 2f, 2997f }, target = new[] { -3000f, 2f, 2990f } }, value => result = value);
            Assert.That(navigation.Moving, Is.True); navigation.CancelMove();
            Assert.That(result, Is.EqualTo(DesktopMoveResult.Cancelled)); Assert.That(navigation.Moving, Is.False);
        }
        [Test] public void EquipmentBlocksCameraPathWithoutMovingTheEye()
        {
            obstacle = GameObject.CreatePrimitive(PrimitiveType.Cube); obstacle.transform.position = new Vector3(3000, 2, 2998);
            Physics.SyncTransforms(); var before = navigation.View.transform.position; DesktopMoveResult? result = null;
            navigation.MoveTo(new Pose { position = new[] { -3000f, 2f, 2996f }, target = new[] { -3000f, 2f, 2990f } }, value => result = value);
            Assert.That(result, Is.EqualTo(DesktopMoveResult.Blocked)); Assert.That(navigation.View.transform.position, Is.EqualTo(before));
        }
        void CreateFloor()
        {
            obstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
            obstacle.transform.position = new Vector3(3000, -.25f, 3000);
            obstacle.transform.localScale = new Vector3(20, .5f, 20);
            navigation.ConfigureForEnvironment("charite-operating-room");
            navigation.Ready = true;
        }
        [Test] public void TallerHospitalProfileGroundsOldEyePoseBeforeWalking()
        {
            CreateFloor();
            navigation.Apply(new Pose { position = new[] { -3000f, 1.65f, 3000f }, target = new[] { -3000f, 1.65f, 2990f } });
            Assert.That(rig.transform.position.y, Is.LessThan(0), "Reproduce feet below the floor after the height change.");
            Assert.That(navigation.Capture().position[1], Is.EqualTo(1.65f).Within(.001), "Inspection pose must stay unchanged until walking.");
            for (int i = 0; i < 600; i++) navigation.MoveWalking(Vector3.forward, false, .005f);
            Assert.That(navigation.View.transform.position.y, Is.EqualTo(2.4f).Within(.06));
            Assert.That(rig.transform.position.z, Is.GreaterThan(3006), "Grounding must still allow horizontal movement.");
        }
        [Test] public void ReturningFromSpectatorReestablishesStandingHeight()
        {
            CreateFloor();
            navigation.MoveWalking(Vector3.zero, false, .02f);
            navigation.Spectator = true;
            navigation.Apply(new Pose { position = new[] { -3000f, 1f, 3000f }, target = new[] { -3000f, 1f, 2990f } });
            navigation.MoveWalking(Vector3.zero, false, .02f);
            Assert.That(navigation.View.transform.position.y, Is.EqualTo(1).Within(.001));
            navigation.Spectator = false;
            for (int i = 0; i < 120; i++) navigation.MoveWalking(Vector3.zero, false, .02f);
            Assert.That(navigation.View.transform.position.y, Is.EqualTo(2.4f).Within(.06));
        }
        Transform CreateSeat(Vector3 position, float yawDegrees)
        {
            seatObject = new GameObject("Seat"); seatObject.transform.position = position; seatObject.transform.rotation = Quaternion.Euler(0, yawDegrees, 0);
            return seatObject.transform;
        }
        [Test] public void SeatPutsTheEyeOnTheSeatAndFollowsIt()
        {
            var seat = CreateSeat(new Vector3(5, 0, 5), 30); var eye = new Vector3(.3f, 1.2f, .2f);
            navigation.Seat(seat, eye, 0, -8);
            Assert.That(navigation.Seated, Is.True);
            Assert.That(Vector3.Distance(navigation.View.transform.position, seat.TransformPoint(eye)), Is.LessThan(1e-4f));
            seat.position += new Vector3(0, 10, 100); seat.rotation = Quaternion.Euler(8, 30, 0);
            Assert.That(Vector3.Distance(navigation.View.transform.position, seat.TransformPoint(eye)), Is.LessThan(1e-4f));
            Assert.That(Vector3.Angle(navigation.View.transform.forward, seat.forward), Is.EqualTo(8).Within(.1f));
        }
        [Test] public void UnseatRestoresWalkingAndThePose()
        {
            var seat = CreateSeat(new Vector3(5, 0, 5), 30); var oldParent = rig.transform.parent;
            navigation.Seat(seat, new Vector3(0, 1.2f, 0), 0, 0);
            var pose = new Pose { position = new[] { -3000f, 2f, 3000f }, target = new[] { -3000f, 2f, 2990f } };
            navigation.Unseat(pose);
            Assert.That(navigation.Seated, Is.False);
            Assert.That(rig.transform.parent, Is.EqualTo(oldParent));
            Assert.That(rig.GetComponent<CharacterController>().enabled, Is.True);
            Assert.That(Vector3.Distance(navigation.View.transform.position, Coordinates.ToUnity(pose.position)), Is.LessThan(1e-3f));
        }
        [Test] public void LookAtBringsAPointFarBelowTheEyeIntoView()
        {
            var seat = CreateSeat(Vector3.zero, 0); navigation.Seat(seat, new Vector3(0, 1.5f, 0), 0, 0);
            var point = navigation.View.transform.position + Quaternion.Euler(71, 44, 0) * Vector3.forward * .9f;
            Assert.That(navigation.View.WorldToViewportPoint(point).y, Is.LessThan(0));
            navigation.LookAt(point, new Vector2(.4f, .45f), 0);
            var view = navigation.View.WorldToViewportPoint(point);
            Assert.That(view.z, Is.GreaterThan(0));
            Assert.That(view.x, Is.EqualTo(.4f).Within(.04f)); Assert.That(view.y, Is.EqualTo(.45f).Within(.04f));
        }
        [Test] public void SeatedPitchStaysWithinLimits()
        {
            var seat = CreateSeat(Vector3.zero, 0); navigation.Seat(seat, new Vector3(0, 1.5f, 0), 0, 0);
            navigation.LookAt(navigation.View.transform.position + Vector3.down * 2, new Vector2(.5f, .5f), 0);
            Assert.That(Mathf.DeltaAngle(0, navigation.View.transform.localEulerAngles.x), Is.GreaterThanOrEqualTo(-85.001f));
            Assert.That(Mathf.DeltaAngle(0, navigation.View.transform.localEulerAngles.x), Is.LessThanOrEqualTo(85.001f));
        }
        [Test] public void SeatedLookEndsWhenTheRightButtonIsUp()
        {
            var seat = CreateSeat(Vector3.zero, 0); navigation.Seat(seat, new Vector3(0, 1.5f, 0), 0, 0);
            navigation.BeginHoldToLook(); Assert.That(navigation.HoldingToLook, Is.True);
            navigation.HoldToLook(true); Assert.That(navigation.HoldingToLook, Is.True);
            navigation.HoldToLook(false); Assert.That(navigation.HoldingToLook, Is.False);
            navigation.BeginHoldToLook(); navigation.Unseat(new Pose { position = new[] { 0f, 2f, 0f }, target = new[] { 0f, 2f, -10f } });
            Assert.That(navigation.HoldingToLook, Is.False);
        }
        [Test] public void SeatedIgnoresWalking()
        {
            var seat = CreateSeat(Vector3.zero, 0); navigation.Ready = true; navigation.Seat(seat, new Vector3(0, 1.5f, 0), 0, 0);
            var before = navigation.View.transform.position;
            navigation.MoveWalking(Vector3.forward, false, 1);
            Assert.That(navigation.View.transform.position, Is.EqualTo(before));
        }
        [Test] public void AChairIsLeftByStandingUpAndByAnyOtherMove()
        {
            var seat = CreateSeat(new Vector3(5, 0, 5), 0); navigation.Ready = true;
            navigation.SitDown(seat, new Vector3(0, 1.3f, 0), 90, 5, 0);
            Assert.That(navigation.Seated && navigation.OnChair, Is.True);
            Assert.That(navigation.View.transform.position.y, Is.EqualTo(1.3f).Within(1e-3f));
            var pose = new Pose { position = new[] { -3000f, 2f, 3000f }, target = new[] { -3000f, 2f, 2990f } };
            navigation.Unseat(pose);
            Assert.That(navigation.Seated || navigation.OnChair, Is.False);
            navigation.SitDown(seat, new Vector3(0, 1.3f, 0), 90, 5, 0);
            navigation.Apply(pose);
            Assert.That(navigation.Seated || navigation.OnChair, Is.False);
            // The cockpit's seat is no chair: walking keys and the mouse stay with its own lesson.
            navigation.Seat(seat, new Vector3(0, 1.3f, 0), 0, 0);
            Assert.That(navigation.OnChair, Is.False);
        }
        [Test] public void ApplyWhileSeatedLeavesTheSeatFirst()
        {
            var seat = CreateSeat(new Vector3(5, 0, 5), 30); var oldParent = rig.transform.parent;
            navigation.Seat(seat, new Vector3(0, 1.2f, 0), 0, 0);
            var pose = new Pose { position = new[] { -3000f, 2f, 3000f }, target = new[] { -3000f, 2f, 2990f } };
            navigation.Apply(pose);
            Assert.That(navigation.Seated, Is.False);
            Assert.That(rig.transform.parent, Is.EqualTo(oldParent));
            Assert.That(rig.GetComponent<CharacterController>().enabled, Is.True);
            Assert.That(Vector3.Distance(navigation.View.transform.position, Coordinates.ToUnity(pose.position)), Is.LessThan(1e-3f));
        }
        [Test] public void MoveToWhileSeatedLeavesTheSeatFirst()
        {
            var seat = CreateSeat(new Vector3(5, 0, 5), 30); var oldParent = rig.transform.parent;
            navigation.Seat(seat, new Vector3(0, 1.2f, 0), 0, 0);
            navigation.MoveTo(new Pose { position = new[] { -3000f, 2f, 2997f }, target = new[] { -3000f, 2f, 2990f } }, value => { });
            Assert.That(navigation.Seated, Is.False);
            Assert.That(rig.transform.parent, Is.EqualTo(oldParent));
            Assert.That(navigation.Moving, Is.True);
        }
        [Test] public void CapturePointerWhileSeatedDoesNothing()
        {
            var seat = CreateSeat(new Vector3(5, 0, 5), 30); navigation.Ready = true;
            navigation.Seat(seat, new Vector3(0, 1.2f, 0), 0, 0);
            var before = navigation.View.transform.position;
            navigation.CapturePointer();
            Assert.That(navigation.Seated, Is.True);
            Assert.That(navigation.View.transform.position, Is.EqualTo(before));
            Assert.That(rig.GetComponent<CharacterController>().enabled, Is.False);
            Assert.That(navigation.HoldingToLook, Is.False);
        }
        [Test] public void AGlideSurvivesALookAt()
        {
            var seat = CreateSeat(Vector3.zero, 0); var eye = new Vector3(0, 1.5f, 0);
            navigation.Seat(seat, eye, 0, 0, 1);
            var point = seat.TransformPoint(eye + Quaternion.Euler(30, 40, 0) * Vector3.forward * 2);
            navigation.LookAt(point, new Vector2(.4f, .45f), .5f);
            for (int i = 0; i < 25; i++) navigation.AdvanceSeated(.1f);
            Assert.That(navigation.Looking, Is.False);
            Assert.That(Vector3.Distance(navigation.View.transform.position, seat.TransformPoint(eye)), Is.LessThan(1e-3f));
            var view = navigation.View.WorldToViewportPoint(point);
            Assert.That(view.x, Is.EqualTo(.4f).Within(.01f)); Assert.That(view.y, Is.EqualTo(.45f).Within(.01f));
        }
    }
    public sealed class HospitalFloorTests
    {
        GameObject rig;
        LoadedScene scene;
        [UnityTearDown] public IEnumerator TearDown()
        {
            scene?.Dispose();
            if (rig != null) Object.Destroy(rig);
            if (Application.isPlaying) yield return new ExitPlayMode();
        }
        [UnityTest] public IEnumerator ActualHospitalFloorSupportsWalkingFromOriginalOverview()
        {
            // glTFast's runtime defer agent requires Play Mode (DontDestroyOnLoad).
            yield return new EnterPlayMode();
            rig = new GameObject("Hospital walking integration test");
            var navigation = rig.AddComponent<DesktopNavigation>(); navigation.Initialize();
            var catalogue = TrainingJson.Read<Catalogue>(Resources.Load<TextAsset>("DesktopCatalogue").text);
            var hospital = catalogue.environments.Find(item => item.environmentId == "charite-operating-room");
            var path = Path.Combine(Application.streamingAssetsPath, "WorkplaceStudio", hospital.modelFile);
            using (var cancellation = new CancellationTokenSource(60000))
            {
                var loading = LocalSceneLoader.Load(path, hospital, cancellation.Token);
                while (!loading.IsCompleted) yield return null;
                scene = loading.GetAwaiter().GetResult();
                navigation.ConfigureForEnvironment(hospital.environmentId);
                navigation.Apply(hospital.overview); navigation.Ready = true;
                Physics.SyncTransforms();
                Assert.That(Physics.Raycast(navigation.View.transform.position, Vector3.down, out var floor, 5,
                    ~((1 << 30) | (1 << 31)), QueryTriggerInteraction.Ignore), Is.True, "Actual scanned floor must be available.");
                Assert.That(rig.transform.position.y, Is.LessThan(floor.point.y), "Original overview reproduces the embedded capsule.");
                for (int i = 0; i < 600; i++) navigation.MoveWalking(Vector3.zero, false, .02f);
                Assert.That(navigation.View.transform.position.y, Is.EqualTo(floor.point.y + navigation.EyeHeight).Within(.08));
                for (int i = 0; i < 60; i++) navigation.MoveWalking(Vector3.back, false, .01f);
                Assert.That(navigation.View.transform.position.z, Is.LessThan(3.5f), "WASD movement must traverse the scanned floor.");
                Assert.That(navigation.View.transform.position.y, Is.EqualTo(floor.point.y + navigation.EyeHeight).Within(.12));
            }
        }
    }
}
#endif
