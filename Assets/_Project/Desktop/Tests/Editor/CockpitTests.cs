#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;
using WorkplaceStudio.Desktop;

namespace WorkplaceStudio.Tests
{
    // The cockpit rig (spec 2026-12-13-cockpit-takeoff-training-design.md): a loaded scene whose node names say it is
    // the cockpit gets its controls, needles and panel lights bound; any other scene gets nothing.
    public sealed partial class StudioShellTests
    {
        [UnityTest] public IEnumerator CockpitRigBindsTheNewBakeOnly()
        {
            yield return new EnterPlayMode();
            yield return CockpitRigBindsTheNewBakeOnlyInPlayMode();
        }

        IEnumerator CockpitRigBindsTheNewBakeOnlyInPlayMode()
        {
            string old = null;
            yield return OpenCockpit(TestCockpitBake.New, projects => old = TestCockpitModel.WriteProject(projects, TestCockpitBake.Old));
            var rig = UnityEngine.Object.FindAnyObjectByType<CockpitRig>();
            Assert.That(rig, Is.Not.Null, "The new bake was not recognized.");
            Assert.That(rig.Session.Read(CockpitChecklist.EquipmentId).CockpitStep, Is.EqualTo(0));
            Transform Node(string name) => rig.GetComponentsInChildren<Transform>(true).First(t => t.name == name);
            void Angle(string name, float expected) =>
                Assert.That(Mathf.Abs(Mathf.DeltaAngle(CockpitGauges.ClockAngle(Node(name), rig.Eye, rig.Up), expected)), Is.LessThan(1.5f), name);

            // The needles start at their cold values, the fuel lever points to the pilot's left, the radio is dark.
            Assert.That(rig.HasNeedles, Is.True);
            Angle("Airspeed_needle0", 30);
            var fuel = Node("FuelSelector");
            var tip = fuel.GetComponent<MeshFilter>().sharedMesh.vertices.Select(v => fuel.TransformPoint(v) - fuel.position)
                .OrderByDescending(v => v.sqrMagnitude).First();
            Assert.That(Vector3.Dot(tip, rig.Right), Is.LessThan(0f), "The fuel lever does not point to the pilot's left.");
            Assert.That(Node("Avionics_COM1_face.001").GetComponent<Renderer>().sharedMaterial.GetColor("emissiveFactor").maxColorComponent, Is.LessThan(.01f));

            var roots = rig.AircraftRoots.Select(t => t.name).ToList();
            Assert.That(roots, Is.SupersetOf(new[] { "Airframe", "Panel", "Seat_Left", "Yoke_Left", "FuelSelector_plate" }));
            foreach (var world in new[] { "Hangar", "Airfield", "HorizonHaze_far.001", "RunwayMark" }) Assert.That(roots, Does.Not.Contain(world));

            rig.Show(new CockpitReadings(100, 250, 0, 270, 0, 0, 2300));
            Angle("Airspeed_needle0", 180);
            Angle("Altimeter_needle0", 90);
            Angle("Altimeter_needle1", 9);
            Angle("Tachometer_needle0", 45.9f);

            // Picking: the control under the ray, else the nearest control's box within 24 px of the click.
            yield return Settle();
            var camera = host.Navigation.View;
            Func<Vector3, Vector2?> toStage = world =>
            {
                var viewport = camera.WorldToViewportPoint(world);
                return viewport.z > 0 ? new Vector2(viewport.x * 1200, (1 - viewport.y) * 700) : (Vector2?)null;
            };
            Ray RayAt(Vector2 click) => camera.ViewportPointToRay(new Vector3(click.x / 1200, 1 - click.y / 700, 0));
            Vector2 Centre(string control) => toStage(rig.ControlBounds(control).center).Value;
            string Pick(Vector2 click) => rig.Pick(RayAt(click), click, toStage);
            string HitName(Vector2 click)
            {
                Physics.SyncTransforms();
                return Physics.Raycast(RayAt(click), out var hit, 5f, ~((1 << 30) | (1 << 31)), QueryTriggerInteraction.Ignore) ? hit.transform.name : null;
            }
            Assert.That(Pick(Centre("IgnitionKey")), Is.EqualTo("IgnitionKey"));
            // Beside the mixture lever, away from its neighbour: the ray meets the panel, the box is 15 px away.
            var mixture = Centre("Mixture");
            var beside = mixture + (mixture - Centre("Throttle")).normalized * 15f;
            Assert.That(HitName(beside), Is.EqualTo("Panel"));
            Assert.That(Pick(beside), Is.EqualTo("Mixture"));
            var plate = Node("FuelSelector_plate").GetComponent<Renderer>().bounds.center + rig.Right * .04f;
            Assert.That(Pick(toStage(plate).Value), Is.EqualTo("FuelSelector"));
            var controls = CockpitChecklist.Controls;
            Vector2? far = null;
            for (float y = .6f; y <= .9f && far == null; y += .05f)
                for (float x = -.5f; x <= .5f && far == null; x += .05f)
                {
                    // Glide to the panel's face: Unity's x is the mirror of glTF's.
                    var click = toStage(new Vector3(-x, y, -.5595f));
                    if (click.HasValue && HitName(click.Value) == "Panel" && controls.All(c => Vector2.Distance(Centre(c), click.Value) >= 60f)) far = click;
                }
            Assert.That(far.HasValue, Is.True, "No point of the panel is 60 px from every control.");
            Assert.That(Pick(far.Value), Is.Null);

            // The old bake (no needles, no fixed parts) is no cockpit.
            host.GoHome(false);
            yield return Until(() => UiTestHelpers.IsShown(ui.Q(className: "home-screen")), 10f, () => "The home screen did not come back.");
            yield return EnterCockpit(old);
            yield return Until(() => UnityEngine.Object.FindAnyObjectByType<CockpitRig>() == null, 10f, () => "The old bake got a rig.");
        }

        // The yoke hides controls from the eye: a click on it that also meets a control right behind it picks that
        // control, whatever the step; a click on a yoke spot with nothing behind it picks the yoke.
        [UnityTest] public IEnumerator CockpitClickPassesThroughTheYoke()
        {
            yield return new EnterPlayMode();
            yield return CockpitClickPassesThroughTheYokeInPlayMode();
        }

        IEnumerator CockpitClickPassesThroughTheYokeInPlayMode()
        {
            yield return OpenCockpit();
            var rig = UnityEngine.Object.FindAnyObjectByType<CockpitRig>();
            Assert.That(rig, Is.Not.Null);
            yield return Settle();
            var camera = host.Navigation.View;
            Func<Vector3, Vector2?> toStage = world =>
            {
                var viewport = camera.WorldToViewportPoint(world);
                return viewport.z > 0 ? new Vector2(viewport.x * 1200, (1 - viewport.y) * 700) : (Vector2?)null;
            };
            Transform Node(string name) => rig.GetComponentsInChildren<Transform>(true).First(t => t.name == name);
            int mask = ~((1 << 30) | (1 << 31));
            var click = toStage(Node("Yoke_Right").GetComponent<Renderer>().bounds.center).Value;
            var ray = camera.ViewportPointToRay(new Vector3(click.x / 1200, 1 - click.y / 700, 0));
            Physics.SyncTransforms();
            var hits = Physics.RaycastAll(ray, 5f, mask, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance).ToList();
            Assert.That(hits.Count, Is.GreaterThanOrEqualTo(2), "The ray meets no yoke and panel.");
            Assert.That(hits[0].transform.name, Does.StartWith("Yoke_Right"), "The ray does not meet the yoke first.");
            var panel = hits.First(h => h.transform.name == "Panel");

            // Nothing behind this spot but the panel: the yoke.
            Assert.That(rig.Pick(ray, click, toStage), Is.EqualTo("Yoke_Left"), "A yoke spot with nothing behind it does not pick the yoke.");

            // The flap lever right in front of the panel, on the same ray: it hides behind the yoke and is picked.
            Node("FlapSwitch").position = panel.point - ray.direction * .01f;
            Physics.SyncTransforms();
            Assert.That(rig.Pick(ray, click, toStage), Is.EqualTo("FlapSwitch"), "The click stops at the yoke in front of the flap lever.");
        }

        [UnityTest] public IEnumerator CockpitControlsMoveWithoutTheirFixedParts()
        {
            yield return new EnterPlayMode();
            yield return CockpitControlsMoveWithoutTheirFixedPartsInPlayMode();
        }

        IEnumerator CockpitControlsMoveWithoutTheirFixedPartsInPlayMode()
        {
            yield return OpenCockpit();
            var rig = UnityEngine.Object.FindAnyObjectByType<CockpitRig>();
            Assert.That(rig, Is.Not.Null);
            var id = CockpitChecklist.EquipmentId;
            var pilot = -rig.Forward;
            Transform Node(string name) => rig.GetComponentsInChildren<Transform>(true).First(t => t.name == name);
            var fixedParts = new[] { "FuelSelector_plate", "MasterSwitch_plate", "Throttle_bushing", "FlapSwitch_slot", "FlapSwitch_scale", "Yoke_Left_boot" };
            var fixedBefore = fixedParts.ToDictionary(name => name, name => (Position: Node(name).position, Rotation: Node(name).rotation));
            var cold = new[] { "ParkingBrake", "Throttle", "Yoke_Left" }.ToDictionary(name => name, name => Node(name).position);
            float Moved(string name, Vector3 direction) => Vector3.Dot(Node(name).position - cold[name], direction);
            Color Glow() => Node("Avionics_COM1_face.001").GetComponent<Renderer>().sharedMaterial.GetColor("emissiveFactor");
            // The real model bakes the digits into the base colour picture as well as the emissive one, so a light's face
            // goes dark with its glow: its face colour is a fraction of the model's value before the master, the whole of
            // it after.
            Color Face() => Node("Avionics_COM1_face.001").GetComponent<Renderer>().sharedMaterial.GetColor("baseColorFactor");
            Assert.That(Glow().maxColorComponent, Is.LessThan(.01f), "The panel lights are on before the master switch.");
            float faceDark = Face().maxColorComponent;

            for (int step = 0; step < CockpitChecklist.StepCount; step++)
            {
                if (step == 11) rig.Session.SetAirspeed(id, 55);
                var flapBefore = Node("FlapSwitch").position;
                Assert.That(rig.Session.Execute(id, CockpitChecklist.Steps[step].Action, out var feedback), Is.True, "Step " + (step + 1) + ": " + feedback);
                yield return Settle(.7f);
                yield return Until(() => !rig.Animating, 5f, () => "Step " + (step + 1) + " is still moving.");
                string at = "after step " + (step + 1);
                switch (step)
                {
                    case 0: Assert.That(Moved("ParkingBrake", pilot), Is.EqualTo(.04f).Within(.002f), "The brake did not come out " + at); break;
                    case 1:
                        Assert.That(Glow().maxColorComponent, Is.GreaterThan(.1f), "The panel lights stay dark " + at);
                        Assert.That(Face().maxColorComponent, Is.GreaterThan(faceDark * 3f), "The panel's faces stay dark " + at);
                        break;
                    case 6: Assert.That(Vector3.Dot(Node("FlapSwitch").position - flapBefore, rig.Up), Is.LessThan(-.005f), "The flap lever did not go down " + at); break;
                    case 8: Assert.That(Moved("Yoke_Left", pilot), Is.EqualTo(0f).Within(.002f), "The yoke did not return " + at); break;
                    case 9: Assert.That(Moved("Throttle", pilot), Is.LessThan(-.02f), "The throttle did not go in " + at); break;
                    case 10: Assert.That(Moved("ParkingBrake", pilot), Is.EqualTo(0f).Within(.002f), "The brake did not go back " + at); break;
                    case 11: Assert.That(Moved("Yoke_Left", pilot), Is.EqualTo(.05f).Within(.002f), "The yoke did not come back " + at); break;
                }
            }
            foreach (var name in fixedParts)
            {
                Assert.That(Vector3.Distance(Node(name).position, fixedBefore[name].Position), Is.LessThan(1e-5f), name + " moved.");
                Assert.That(Quaternion.Angle(Node(name).rotation, fixedBefore[name].Rotation), Is.LessThan(.01f), name + " turned.");
            }
        }

        [UnityTest] public IEnumerator CockpitFlightRollsClimbsAndRestores()
        {
            yield return new EnterPlayMode();
            yield return CockpitFlightRollsClimbsAndRestoresInPlayMode();
        }

        IEnumerator CockpitFlightRollsClimbsAndRestoresInPlayMode()
        {
            yield return OpenCockpit();
            var rig = UnityEngine.Object.FindAnyObjectByType<CockpitRig>();
            Assert.That(rig, Is.Not.Null);
            var view = host.Navigation.View;
            var environment = rig.transform;
            var before = environment.Cast<Transform>().ToDictionary(t => t, t => (Parent: t.parent, Position: t.position, Rotation: t.rotation));
            var fog = (On: RenderSettings.fog, Mode: RenderSettings.fogMode, Start: RenderSettings.fogStartDistance, End: RenderSettings.fogEndDistance, Colour: RenderSettings.fogColor);
            float far = view.farClipPlane;
            var clear = (Flags: view.clearFlags, Colour: view.backgroundColor);
            Transform Root(string prefix) => before.Keys.First(t => t.name.StartsWith(prefix, StringComparison.Ordinal));
            var overview = host.Navigation.Capture();
            var start = rig.Airframe.position;

            var flight = new CockpitFlight(rig, view);
            Assert.That(flight.Sample.Knots, Is.EqualTo(0).Within(1e-6));
            Assert.That(flight.Sample.HeadingDegrees, Is.EqualTo(270).Within(1e-6));
            Assert.That(flight.Rolling, Is.False);
            flight.Begin();
            var ground = GameObject.Find("Cockpit ground");
            Assert.That(ground, Is.Not.Null, "No ground.");
            float half = ground.GetComponent<Renderer>().bounds.extents.x;
            Assert.That(half, Is.GreaterThanOrEqualTo(20000f));
            Assert.That(RenderSettings.fog, Is.True);
            Assert.That(RenderSettings.fogEndDistance, Is.LessThanOrEqualTo(view.farClipPlane));
            Assert.That(view.farClipPlane, Is.LessThanOrEqualTo(half));
            Assert.That(Root("HorizonHaze").gameObject.activeSelf, Is.False, "The haze root stays visible.");
            // No black sky: the camera clears to the horizon's fog colour, so the ground's far edge melts into it.
            Assert.That(view.clearFlags, Is.EqualTo(CameraClearFlags.SolidColor), "The sky is not a solid colour in flight.");
            Assert.That(view.backgroundColor, Is.EqualTo(RenderSettings.fogColor), "The sky is not the fog colour in flight.");
            Assert.That(rig.Airframe.parent, Is.SameAs(flight.Aircraft));
            var eyeLocal = flight.Aircraft.InverseTransformPoint(rig.Eye);
            host.Navigation.Seat(flight.Aircraft, eyeLocal, 0, -8);

            flight.Release();
            for (int i = 0; i < 400; i++) flight.Advance(.1f);
            Assert.That(flight.Sample.Knots, Is.EqualTo(70).Within(1e-3));
            Assert.That(flight.Sample.Airborne, Is.False, "Left the ground without a pull.");
            Assert.That(rig.Airframe.position.y, Is.EqualTo(start.y).Within(.05f));

            flight.ResetToStart();
            Assert.That(flight.Rolling, Is.False);
            Assert.That(Vector3.Distance(rig.Airframe.position, start), Is.LessThan(1e-3f));
            flight.Release();
            for (int i = 0; i < 105; i++) flight.Advance(.1f);
            Assert.That(flight.Sample.Knots, Is.EqualTo(57.75).Within(.05));
            flight.Pull();
            for (int i = 0; i < 220; i++) flight.Advance(.1f);
            Assert.That(flight.Sample.Airborne, Is.True);
            Assert.That(rig.Airframe.position.y - start.y, Is.GreaterThanOrEqualTo(60f));
            Assert.That(Vector3.Distance(view.transform.position, flight.Aircraft.TransformPoint(eyeLocal)), Is.LessThan(1e-3f));
            Assert.That(Root("Hangar").position, Is.EqualTo(before[Root("Hangar")].Position));
            Assert.That(Root("Airfield").position, Is.EqualTo(before[Root("Airfield")].Position));

            host.Navigation.Unseat(overview);
            flight.End();
            foreach (var pair in before)
            {
                Assert.That(pair.Key.parent, Is.SameAs(pair.Value.Parent), pair.Key.name);
                Assert.That(Vector3.Distance(pair.Key.position, pair.Value.Position), Is.LessThan(1e-4f), pair.Key.name);
                Assert.That(Quaternion.Angle(pair.Key.rotation, pair.Value.Rotation), Is.LessThan(.01f), pair.Key.name);
            }
            Assert.That(RenderSettings.fog, Is.EqualTo(fog.On));
            Assert.That(RenderSettings.fogMode, Is.EqualTo(fog.Mode));
            Assert.That(RenderSettings.fogStartDistance, Is.EqualTo(fog.Start));
            Assert.That(RenderSettings.fogEndDistance, Is.EqualTo(fog.End));
            Assert.That(RenderSettings.fogColor, Is.EqualTo(fog.Colour));
            Assert.That(view.farClipPlane, Is.EqualTo(far));
            Assert.That(far, Is.EqualTo(200f));
            Assert.That(view.clearFlags, Is.EqualTo(clear.Flags), "The clear flags did not come back.");
            Assert.That(view.backgroundColor, Is.EqualTo(clear.Colour), "The background colour did not come back.");
            Assert.That(GameObject.Find("Cockpit ground"), Is.Null);
            Assert.That(GameObject.Find("Aircraft (lesson)"), Is.Null);
            Assert.That(Root("HorizonHaze").gameObject.activeSelf, Is.True);
        }

        // The start card, the Training menu and the lesson's switches (spec "Ders ekranı").
        [UnityTest] public IEnumerator CockpitStartCardAndMenu()
        {
            yield return new EnterPlayMode();
            yield return CockpitStartCardAndMenuInPlayMode();
        }

        IEnumerator CockpitStartCardAndMenuInPlayMode()
        {
            string noNeedles = null, old = null;
            yield return OpenCockpit(TestCockpitBake.New, projects =>
            {
                noNeedles = TestCockpitModel.WriteProject(projects, TestCockpitBake.NoNeedles);
                old = TestCockpitModel.WriteProject(projects, TestCockpitBake.Old);
            });
            var stage = ui.Q(className: "stage");
            var card = ui.Q(className: "cockpit-start");
            Assert.That(UiTestHelpers.IsShown(card), Is.True, "No start card.");
            foreach (var text in new[] { "Takeoff training", "12 steps", "Start training", "Take exam" })
                Assert.That(HasText(card, text), Is.True, text);
            Assert.That(card.worldBound.center.x, Is.GreaterThan(stage.worldBound.center.x), "The card is not on the right half.");
            AssertClearOfPiko(card);
            AssertNoLanguageSwitch();

            // The Editor has no card, Preview brings it back.
            Press(ui.Q<Button>("hap-editor"));
            yield return Settle();
            Assert.That(UiTestHelpers.IsShown(ui.Q(className: "cockpit-start")), Is.False, "The card stays in the Editor.");
            Press(ui.Query<Button>().ToList().First(b => b.text == "Preview" && UiTestHelpers.IsShown(b)));
            yield return Until(() => UiTestHelpers.IsShown(ui.Q(className: "cockpit-start")), 5f, () => "The card did not come back in Preview.");

            // The Training menu lists the takeoff; choosing it offers its start card, and the exam starts and ends.
            Press(ui.Q<Button>("hap-training"));
            yield return null;
            yield return UiTestHelpers.ChooseMenuRow(ui, "Takeoff training");
            yield return Until(() => UiTestHelpers.IsShown(ui.Q(className: "cockpit-start")), 5f, () => "No start card from the menu.");
            Press(Visible("Take exam"));
            yield return Until(() => LessonOf() != null, 5f, () => "The exam did not start.");
            Assert.That(LessonOf().Exam, Is.True);
            Press(Visible("Leave exam"));
            yield return Until(() => LessonOf() == null && UiTestHelpers.IsShown(ui.Q(className: "cockpit-start")), 5f, () => "The start card did not come back.");
            Press(ui.Q<Button>("hap-training"));
            yield return null;
            yield return UiTestHelpers.ChooseMenuRow(ui, "Takeoff training");
            yield return Until(() => UiTestHelpers.IsShown(ui.Q(className: "cockpit-start")), 5f, () => "No start card from the menu.");
            Press(Visible("Start training"));
            yield return Until(() => LessonOf() != null && !LessonOf().Exam, 5f, () => "The training did not start from the menu.");
            Press(Visible("Leave training"));
            yield return Until(() => LessonOf() == null, 5f);

            // No needles: the card shows the readout.
            host.GoHome(false);
            yield return Until(() => UiTestHelpers.IsShown(ui.Q(className: "home-screen")), 10f, () => "The home screen did not come back.");
            yield return EnterCockpit(noNeedles);
            yield return Until(() => UiTestHelpers.IsShown(ui.Q(className: "cockpit-start")), 5f);
            Press(Visible("Start training"));
            yield return Until(() => LessonCard() != null && HasText(LessonCard(), "Speed 0 kt · Altitude 0 ft"), 5f, () => "No readout without needles.");
            AssertNoLanguageSwitch();
            Press(Visible("Leave training"));
            yield return Until(() => LessonOf() == null, 5f);

            // The old bake is no cockpit: it offers the tour of its points, not the takeoff.
            host.GoHome(false);
            yield return Until(() => UiTestHelpers.IsShown(ui.Q(className: "home-screen")), 10f, () => "The home screen did not come back.");
            yield return EnterCockpit(old);
            yield return Until(() => HasText(ui.Q(className: "cockpit-start"), "Tour of the scene"), 5f, () => "The old bake does not offer its tour.");

            // The nursing room offers its own training.
            host.GoHome(false);
            yield return Until(() => UiTestHelpers.IsShown(ui.Q(className: "home-screen")), 10f, () => "The home screen did not come back.");
            Func<SceneEntry> room = () => host.Scenes.FirstOrDefault(e => e.Kind == SceneKind.Team && e.EnvironmentId == "nursing-skills-room");
            yield return WaitUntil(() => room() != null, 60f, () => "The nursing room is not in the library.");
            var entering = host.EnterScene(room(), EnterMode.Open);
            yield return Until(() => host.Navigation.Ready && UiTestHelpers.IsShown(ui.Q(className: "scene-hap")), 60f,
                () => "The room did not open" + (entering.IsFaulted ? ": " + entering.Exception : "."));
            yield return Settle();
            Assert.That(ui.Q(className: "cockpit-start"), Is.Null);
            Press(ui.Q<Button>("hap-training"));
            yield return null;
            yield return UiTestHelpers.ChooseMenuRow(ui, "Adjust the bed backrest");
            yield return Until(() => HasText(ui.Q(className: "cockpit-start"), "Adjust the bed backrest"), 5f,
                () => "The nursing room does not offer its own training.");
            Assert.That(ui.panel.visualTree.Query<TextElement>().ToList().Any(t => t.text == "Takeoff training"), Is.False, "The menu offers the takeoff to the nursing room.");
        }

        [UnityTest] public IEnumerator CockpitTrainingWalksTheChecklist()
        {
            yield return new EnterPlayMode();
            yield return CockpitTrainingWalksTheChecklistInPlayMode();
        }

        IEnumerator CockpitTrainingWalksTheChecklistInPlayMode()
        {
            yield return OpenCockpit();
            var rig = UnityEngine.Object.FindAnyObjectByType<CockpitRig>();
            var view = host.Navigation.View;
            var stage = ui.Q(className: "stage");
            var hap = ui.Q(className: "scene-hap");
            var home = view.transform.position;
            bool points = host.Settings.showPoints;
            Press(Visible("Start training"));
            yield return Until(() => host.Navigation.Seated && !host.Navigation.GlidingToSeat, 5f, () => "The camera is still moving to the seat.");
            yield return null;
            var lesson = LessonOf();
            Assert.That(lesson, Is.Not.Null, "No lesson.");
            Assert.That(Vector3.Distance(view.transform.position, rig.Eye), Is.LessThanOrEqualTo(.05f), "The camera is not at the pilot's eye.");
            var hull = rig.Airframe.GetComponentsInChildren<Renderer>().Select(r => r.bounds).Aggregate((a, b) => { a.Encapsulate(b); return a; });
            Assert.That(Vector3.Dot(view.transform.position - hull.center, rig.Right), Is.LessThan(0f), "The eye is not in the left seat.");
            Assert.That(UiTestHelpers.IsShown(hap), Is.False, "The hap stays during the lesson.");
            Assert.That(ui.Query(className: "scene-dot").ToList().Any(UiTestHelpers.IsShown), Is.False, "Dots show during the lesson.");
            Assert.That(HasText(LessonCard(), "1/12"), Is.True);

            for (int step = 0; step < 10; step++)
            {
                string next = lesson.Next;
                yield return Until(() => !host.Navigation.Looking, 5f, () => "The camera is still turning to " + next);
                yield return Settle(.1f);
                var card = LessonCard();
                var at = StageCentre(next);
                Assert.That(stage.worldBound.Contains(at), Is.True, "Step " + (step + 1) + ": " + next + " is off the scene.");
                Assert.That(card.worldBound.Contains(at), Is.False, "Step " + (step + 1) + ": the card covers " + next);
                var ring = ui.Q(className: "cockpit-ring");
                Assert.That(UiTestHelpers.IsShown(ring), Is.True, "Step " + (step + 1) + ": no ring.");
                Assert.That(ring.worldBound.Overlaps(card.worldBound), Is.False, "Step " + (step + 1) + ": the ring touches the card.");
                Assert.That(Vector2.Distance(ring.worldBound.center, at), Is.LessThan(2f), "Step " + (step + 1) + ": the ring is off " + next);
                Assert.That(stage.worldBound.Contains(card.worldBound.min) && stage.worldBound.Contains(card.worldBound.max), Is.True, "The card leaves the scene.");
                AssertClearOfPiko(card);
                if (step == 0)
                {
                    // Two quick clicks on the brake: the second one finds it still moving and is ignored.
                    yield return ClickNode("ParkingBrake");
                    yield return ClickNode("ParkingBrake");
                    yield return Until(() => HasText(LessonCard(), "2/12"), 5f, () => "The brake did not count.");
                    Assert.That(HasText(LessonCard(), "Mistakes: 0"), Is.True, "The second click counted as a mistake.");
                    continue;
                }
                if (step == 2)
                {
                    // The carb heat is below the view while the fuel selector is looked at: the wrong control goes in by the lesson's entry.
                    Assert.That(lesson.Use("CarbHeat"), Is.True);
                    yield return null;
                    yield return Until(() => HasText(LessonCard(), "Mistakes: 1"), 5f, () => "The wrong control was not counted.");
                    Assert.That(HasText(LessonCard(), "That is the carb heat. Next: the fuel selector."), Is.True, "No explanation: " + string.Join(" | ", LessonCard().Query<TextElement>().ToList().Select(t => t.text)));
                    Assert.That(Vector2.Distance(ui.Q(className: "cockpit-ring").worldBound.center, StageCentre("FuelSelector")), Is.LessThan(2f), "The ring left the fuel selector.");
                }
                yield return ClickNode(next);
                yield return Until(() => HasText(LessonCard(), (step + 2) + "/12"), 5f, () => "Step " + (step + 1) + " did not count.");
            }

            host.Shell.HandleEscape();
            yield return Settle(.1f);
            Assert.That(LessonOf(), Is.Not.Null, "Esc ended the lesson.");
            typeof(DesktopBootstrap).GetMethod("TogglePoints", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(host, null);
            Assert.That(host.Settings.showPoints, Is.EqualTo(points), "H changed Points during the lesson.");
            Assert.That(host.Navigation.Captured, Is.False);

            Press(Visible("Leave training"));
            yield return Until(() => LessonOf() == null && UiTestHelpers.IsShown(ui.Q(className: "cockpit-start")), 5f, () => "The start card did not come back.");
            yield return Until(() => UiTestHelpers.IsShown(hap), 5f, () => "The hap did not come back.");
            Assert.That(Vector3.Distance(view.transform.position, home), Is.LessThan(.05f), "The camera is not at the overview.");
        }

        // Step 12 (the pull): the ring is small and sits on the left yoke's grip, the upper part of its box, and is never
        // larger than the largest ring the other controls get in the same view.
        [UnityTest] public IEnumerator CockpitYokeRingSitsSmallOnTheGrip()
        {
            yield return new EnterPlayMode();
            yield return CockpitYokeRingSitsSmallOnTheGripInPlayMode();
        }

        IEnumerator CockpitYokeRingSitsSmallOnTheGripInPlayMode()
        {
            yield return OpenCockpit();
            var rig = UnityEngine.Object.FindAnyObjectByType<CockpitRig>();
            Press(Visible("Start training"));
            yield return Settle(1.2f);
            var lesson = LessonOf();
            Assert.That(lesson, Is.Not.Null, "No lesson.");
            Time.timeScale = 8f;
            try
            {
                for (int step = 0; step < 11; step++)
                {
                    yield return UseControl(lesson, lesson.Next);
                    yield return Until(() => lesson.Step == step + 1, 5f);
                }
                yield return Until(() => lesson.Flight.Sample.Knots >= 58, 30f, () => "The run does not speed up.");
            }
            finally { Time.timeScale = 1f; }
            Assert.That(lesson.Next, Is.EqualTo("Yoke_Left"), "Step 12 is not the pull.");
            yield return Until(() => !host.Navigation.Looking, 5f, () => "The camera is still turning.");
            yield return Settle(.3f);

            var stage = ui.Q(className: "stage");
            var camera = host.Navigation.View;
            Vector2? Stage(Vector3 world)
            {
                var v = camera.WorldToViewportPoint(world);
                return v.z > 0 ? stage.LocalToWorld(new Vector2(stage.contentRect.width * v.x, stage.contentRect.height * (1 - v.y))) : (Vector2?)null;
            }
            // The extent of a box on the stage, y from the top.
            (Vector2 Min, Vector2 Max)? Extent(Bounds box)
            {
                Vector2? min = null, max = null;
                for (int i = 0; i < 8; i++)
                {
                    var point = Stage(new Vector3(i % 2 == 0 ? box.min.x : box.max.x, (i / 2) % 2 == 0 ? box.min.y : box.max.y, i / 4 == 0 ? box.min.z : box.max.z));
                    if (!point.HasValue) continue;
                    min = min.HasValue ? Vector2.Min(min.Value, point.Value) : point.Value;
                    max = max.HasValue ? Vector2.Max(max.Value, point.Value) : point.Value;
                }
                return min.HasValue ? (min.Value, max.Value) : ((Vector2, Vector2)?)null;
            }
            // The size rule of every ring: the box's widest projected side and 16 px, at least 28 px.
            float Diameter(Bounds box)
            {
                var extent = Extent(box).Value;
                return Mathf.Max(28f, Mathf.Max(extent.Max.x - extent.Min.x, extent.Max.y - extent.Min.y) + 16f);
            }
            // The other controls on the screen (a control below the view has a ring of its own size and does not count).
            bool OnScreen(Vector3 world) { var p = Stage(world); return p.HasValue && stage.worldBound.Contains(p.Value); }
            float cap = CockpitChecklist.Controls.Where(c => c != "Yoke_Left" && OnScreen(rig.ControlBounds(c).center))
                .Max(c => Diameter(rig.ControlBounds(c)));
            var ring = ui.Q(className: "cockpit-ring");
            Assert.That(UiTestHelpers.IsShown(ring), Is.True, "No ring at step 12.");
            Assert.That(ring.worldBound.width, Is.LessThanOrEqualTo(cap + 1f), "The yoke's ring is larger than the other rings (" + cap + ").");
            Assert.That(ring.worldBound.width, Is.LessThan(Diameter(rig.ControlBounds("Yoke_Left")) / 2), "The yoke's ring is as big as the yoke.");
            // The cabin rides the lesson's aircraft node now.
            var yoke = Extent(lesson.Flight.Aircraft.GetComponentsInChildren<Transform>(true).First(t => t.name == "Yoke_Left").GetComponent<Renderer>().bounds).Value;
            float centre = ring.worldBound.center.y;
            Assert.That(centre, Is.LessThan(yoke.Min.y + (yoke.Max.y - yoke.Min.y) * .45f), "The ring is not on the upper half of the yoke.");
            Assert.That(centre, Is.GreaterThan(yoke.Min.y - 2f), "The ring is above the yoke.");
            Assert.That(ring.worldBound.center.x, Is.InRange(yoke.Min.x, yoke.Max.x), "The ring is beside the left yoke.");
        }

        [UnityTest] public IEnumerator CockpitExamHidesTheHelp()
        {
            yield return new EnterPlayMode();
            yield return CockpitExamHidesTheHelpInPlayMode();
        }

        IEnumerator CockpitExamHidesTheHelpInPlayMode()
        {
            yield return OpenCockpit();
            var view = host.Navigation.View;
            Press(Visible("Take exam"));
            yield return Settle(1.2f);
            var lesson = LessonOf();
            Assert.That(lesson != null && lesson.Exam, Is.True, "No exam.");
            Assert.That(ui.Q(className: "workspace").ClassListContains("cockpit-exam"), Is.True);
            Assert.That(ui.Query(className: "piko-scene-ask").ToList().Any(UiTestHelpers.IsShown), Is.False, "Piko's ask bar shows during the exam.");
            Assert.That(UiTestHelpers.IsShown(ui.Q(className: "cockpit-ring")), Is.False, "A ring in the exam.");
            var card = LessonCard();
            Assert.That(HasText(card, "Takeoff training") && card.Query<Label>().ToList().Any(l => l.text == "Exam"), Is.True, "The card does not say it is the exam.");
            Assert.That(card.Q(className: "cockpit-hint"), Is.Null, "A hint in the exam.");
            Assert.That(card.Query<TextElement>().ToList().Any(t => t.text.StartsWith("Mistakes")), Is.False, "A mistake count in the exam.");

            // The exam does not turn the camera: the learner looks down at the panel himself.
            var rig = UnityEngine.Object.FindAnyObjectByType<CockpitRig>();
            host.Navigation.LookAt((rig.ControlBounds("ParkingBrake").center + rig.ControlBounds("CarbHeat").center) / 2, new Vector2(.5f, .5f), 0);
            yield return Settle(.2f);
            yield return ClickNode("CarbHeat");
            yield return Until(() => HasText(LessonCard(), "Wrong control."), 5f, () => "No 'Wrong control.'");
            var facing = view.transform.rotation;
            yield return ClickNode("ParkingBrake");
            yield return Until(() => HasText(LessonCard(), "2/12"), 5f, () => "The brake did not count.");
            yield return Settle(1.2f);
            Assert.That(Quaternion.Angle(view.transform.rotation, facing), Is.LessThan(.5f), "The camera turned by itself in the exam.");

            Press(Visible("Leave exam"));
            yield return Until(() => LessonOf() == null, 5f);
            yield return Until(() => ui.Query(className: "piko-scene-ask").ToList().Any(UiTestHelpers.IsShown), 5f, () => "Piko did not come back.");
        }

        [UnityTest] public IEnumerator CockpitTextsFollowTheLanguage()
        {
            yield return new EnterPlayMode();
            yield return CockpitTextsFollowTheLanguageInPlayMode();
        }

        IEnumerator CockpitTextsFollowTheLanguageInPlayMode()
        {
            yield return OpenCockpit(TestCockpitBake.New, projects => new StudioSettings { pikoLanguage = "tr" }.Save(StudioPaths.SettingsFile));
            var card = ui.Q(className: "cockpit-start");
            Assert.That(UiTestHelpers.IsShown(card), Is.True);
            foreach (var text in new[] { "Kalkış eğitimi", "Eğitime başla", "Sınava gir" }) Assert.That(HasText(card, text), Is.True, text);
            Press(Visible("Eğitime başla"));
            yield return Until(() => LessonCard() != null && HasText(LessonCard(), "Park frenini çek"), 5f, () => "The lesson is not in Turkish.");
        }

        [UnityTest] public IEnumerator CockpitTrainingFliesToTheResult()
        {
            yield return new EnterPlayMode();
            yield return CockpitTrainingFliesToTheResultInPlayMode();
        }

        IEnumerator CockpitTrainingFliesToTheResultInPlayMode()
        {
            yield return OpenCockpit();
            var rig = UnityEngine.Object.FindAnyObjectByType<CockpitRig>();
            var view = host.Navigation.View;
            Press(Visible("Start training"));
            yield return Settle(1.2f);
            var lesson = LessonOf();
            Assert.That(lesson, Is.Not.Null, "No lesson.");
            var eyeLocal = lesson.Flight.Aircraft.InverseTransformPoint(rig.Eye);
            float startHeight = rig.Airframe.position.y;
            Vector3 PanelLook(string control) => rig.ControlBounds(control).center;

            Time.timeScale = 8f;
            try
            {
                for (int step = 0; step < 11; step++)
                {
                    string next = lesson.Next;
                    Time.timeScale = 1f;
                    yield return Until(() => !host.Navigation.Looking, 5f, () => "The camera is still turning to " + next);
                    if (step >= 9) host.Navigation.LookAt(PanelLook(next), new Vector2(.4f, .45f), 0);
                    yield return Settle(.1f);
                    yield return ClickNode(next);
                    yield return Until(() => HasText(LessonCard(), (step + 2) + "/12"), 5f, () => "Step " + (step + 1) + " did not count.");
                }
                Assert.That(lesson.Phase, Is.EqualTo(CockpitPhase.Rolling));
                Time.timeScale = 8f;

                // On the run a control that is done is "already done": no step, no mistake.
                host.Navigation.LookAt(PanelLook("Mixture"), new Vector2(.4f, .45f), 0);
                yield return null;
                yield return ClickNode("Mixture");
                yield return Until(() => HasText(LessonCard(), "Already done. Next: the yoke."), 5f, () => "No 'Already done.' on the run.");
                Assert.That(Runner.Run.Mistakes, Is.EqualTo(0));

                // The yoke at 40 knots is early, at 70 late.
                host.Navigation.LookAt(PanelLook("Yoke_Left"), new Vector2(.4f, .45f), 0);
                yield return Until(() => lesson.Flight.Sample.Knots >= 40, 30f, () => "The run does not speed up.");
                yield return ClickNode("Yoke_Left");
                yield return Until(() => HasText(LessonCard(), "Too early: wait for 55 knots."), 5f, () => "No early-pull feedback.");
                Assert.That(lesson.Phase, Is.EqualTo(CockpitPhase.Rolling));
                Assert.That(Runner.Run.Mistakes, Is.EqualTo(1));
                yield return Until(() => lesson.Flight.Sample.Knots >= 70, 30f, () => "The run stops below 70 knots.");
                yield return Until(() => HasText(LessonCard(), "Pull now!"), 5f, () => "No 'Pull now!'.");
                yield return ClickNode("Yoke_Left");
                yield return Until(() => lesson.Phase == CockpitPhase.Flying, 30f, () => "The aircraft did not lift off.");
                Assert.That(Runner.Run.Mistakes, Is.EqualTo(2));
                Assert.That(lesson.LiftOffSeconds.HasValue, Is.True);

                var flightCard = ui.Q(className: "cockpit-flight-card");
                Assert.That(UiTestHelpers.IsShown(flightCard), Is.True, "No flight card.");
                Assert.That(LessonCard(), Is.Null, "The lesson card stays in flight.");
                Assert.That(flightCard.Query<Label>().ToList().Any(l => System.Text.RegularExpressions.Regex.IsMatch(l.text, @"^Takeoff · \d+ kt · \d+ ft$")), Is.True,
                    "The flight line is wrong: " + string.Join(" | ", flightCard.Query<TextElement>().ToList().Select(t => t.text)));
                yield return Until(() => rig.Airframe.position.y > startHeight + 1f, 30f, () => "The airframe does not climb.");
                Assert.That(Vector3.Distance(view.transform.position, lesson.Flight.Aircraft.TransformPoint(eyeLocal)), Is.LessThan(1e-3f), "The camera left the eye.");

                // Clicks in flight are ignored.
                host.Navigation.LookAt(PanelLook("Mixture"), new Vector2(.4f, .45f), 0);
                yield return null;
                yield return ClickNode("Mixture");
                Assert.That(Runner.Run.Mistakes, Is.EqualTo(2));
                Assert.That(lesson.Use("Mixture"), Is.False);

                yield return Until(() => lesson.Phase == CockpitPhase.Result, 90f, () => "The flight did not finish.");
            }
            finally { Time.timeScale = 1f; }

            var result = ui.Q(className: "cockpit-result");
            yield return Until(() => UiTestHelpers.IsShown(result = ui.Q(className: "cockpit-result")), 5f, () => "No result card.");
            foreach (var text in new[] { "Training complete", "Mistakes: 2", "Step 12 · At 55 knots, pull the yoke" })
                Assert.That(HasText(result, text), Is.True, text + " | " + string.Join(" | ", result.Query<TextElement>().ToList().Select(t => t.text)));
            Assert.That(result.Query<TextElement>().ToList().Any(t => t.text.StartsWith("Time ")), Is.True, "No time line.");
            Assert.That(result.Query<Button>().ToList().Select(b => b.text), Is.EquivalentTo(new[] { "Again", "Finish" }));
            yield return Until(() => ui.Q(className: "cockpit-dim--shown") != null, 5f, () => "The screen is not dimmed.");
            Assert.That(lesson.Use("Mixture"), Is.False, "A click counts in the result.");
            Press(Visible("Finish"));
            yield return Until(() => LessonOf() == null && UiTestHelpers.IsShown(ui.Q(className: "cockpit-start")), 5f, () => "Finish did not end the lesson.");
        }

        [UnityTest] public IEnumerator CockpitExamResultAndFinishRestore()
        {
            yield return new EnterPlayMode();
            yield return CockpitExamResultAndFinishRestoreInPlayMode();
        }

        IEnumerator CockpitExamResultAndFinishRestoreInPlayMode()
        {
            yield return OpenCockpit();
            var rig = UnityEngine.Object.FindAnyObjectByType<CockpitRig>();
            var view = host.Navigation.View;
            var before = rig.transform.Cast<Transform>().ToDictionary(t => t, t => (Parent: t.parent, Position: t.position, Rotation: t.rotation));
            var fog = (On: RenderSettings.fog, Mode: RenderSettings.fogMode, Start: RenderSettings.fogStartDistance, End: RenderSettings.fogEndDistance, Colour: RenderSettings.fogColor);
            bool points = host.Settings.showPoints;
            Assert.That(view.farClipPlane, Is.EqualTo(200f));

            Press(Visible("Take exam"));
            yield return Settle(1.2f);
            var lesson = LessonOf();
            Assert.That(lesson != null && lesson.Exam, Is.True, "No exam.");
            host.Navigation.LookAt((rig.ControlBounds("ParkingBrake").center + rig.ControlBounds("CarbHeat").center) / 2, new Vector2(.5f, .5f), 0);
            yield return Settle(.2f);
            for (int i = 0; i < 3; i++)
            {
                yield return ClickNode("CarbHeat");
                int count = i + 1;
                yield return Until(() => Runner.Run.Mistakes == count, 5f, () => "Wrong control " + count + " did not count.");
            }

            Time.timeScale = 8f;
            try
            {
                for (int step = 0; step < 11; step++)
                {
                    string next = lesson.Next;
                    yield return UseControl(lesson, next);
                    yield return Until(() => lesson.Step == step + 1, 5f);
                }
                yield return Until(() => lesson.Flight.Sample.Knots >= 58, 30f, () => "The run does not speed up.");
                yield return UseControl(lesson, "Yoke_Left");
                yield return Until(() => lesson.Phase == CockpitPhase.Result, 90f, () => "The flight did not finish.");
            }
            finally { Time.timeScale = 1f; }

            var result = ui.Q(className: "cockpit-result");
            Assert.That(UiTestHelpers.IsShown(result), Is.True, "No result card.");
            Assert.That(HasText(result, "Exam · Not passed"), Is.True);
            Assert.That(HasText(result, "Mistakes: 3"), Is.True);

            Press(Visible("Again"));
            yield return Until(() => HasText(LessonCard(), "1/12"), 5f, () => "Again did not start over.");
            Assert.That(LessonOf(), Is.SameAs(lesson));
            Assert.That(lesson.Exam, Is.True, "The mode changed.");
            Assert.That(lesson.Phase, Is.EqualTo(CockpitPhase.Checklist));
            Assert.That(ui.Q(className: "cockpit-result"), Is.Null, "The result card stays.");
            Assert.That(LessonCard().Query<TextElement>().ToList().Any(t => t.text.StartsWith("Mistakes")), Is.False, "A mistake count in the exam.");
            Assert.That(Vector3.Distance(view.transform.position, rig.Eye), Is.LessThan(.05f), "The camera is not back at the eye.");

            Press(Visible("Leave exam"));
            yield return Until(() => LessonOf() == null && UiTestHelpers.IsShown(ui.Q(className: "cockpit-start")), 5f, () => "The start card did not come back.");
            foreach (var pair in before)
            {
                Assert.That(pair.Key.parent, Is.SameAs(pair.Value.Parent), pair.Key.name);
                Assert.That(Vector3.Distance(pair.Key.position, pair.Value.Position), Is.LessThan(1e-4f), pair.Key.name);
                Assert.That(Quaternion.Angle(pair.Key.rotation, pair.Value.Rotation), Is.LessThan(.01f), pair.Key.name);
            }
            Assert.That(view.farClipPlane, Is.EqualTo(200f));
            Assert.That(RenderSettings.fog, Is.EqualTo(fog.On));
            Assert.That(RenderSettings.fogMode, Is.EqualTo(fog.Mode));
            Assert.That(RenderSettings.fogStartDistance, Is.EqualTo(fog.Start));
            Assert.That(RenderSettings.fogEndDistance, Is.EqualTo(fog.End));
            Assert.That(RenderSettings.fogColor, Is.EqualTo(fog.Colour));
            Assert.That(host.Settings.showPoints, Is.EqualTo(points));
            yield return Until(() => UiTestHelpers.IsShown(ui.Q(className: "scene-hap")), 5f, () => "The hap did not come back.");
            var workspace = ui.Q(className: "workspace");
            Assert.That(workspace.ClassListContains("cockpit-lesson"), Is.False);
            Assert.That(workspace.ClassListContains("cockpit-exam"), Is.False);
            Assert.That(UnityEngine.Object.FindAnyObjectByType<CockpitLesson>(), Is.Null);
        }

        [UnityTest] public IEnumerator CockpitLeavingMidFlightRestoresEverything()
        {
            yield return new EnterPlayMode();
            yield return CockpitLeavingMidFlightRestoresEverythingInPlayMode();
        }

        IEnumerator CockpitLeavingMidFlightRestoresEverythingInPlayMode()
        {
            string folder = null;
            yield return LoadStudio(projects => folder = TestCockpitModel.WriteProject(projects, TestCockpitBake.New));
            yield return EnterCockpit(folder);
            var rig = UnityEngine.Object.FindAnyObjectByType<CockpitRig>();
            var view = host.Navigation.View;
            var first = rig.transform.Cast<Transform>().ToDictionary(t => t.name, t => (Parent: t.parent.name, Position: t.position, Rotation: t.rotation));
            var fog = (On: RenderSettings.fog, Mode: RenderSettings.fogMode, Start: RenderSettings.fogStartDistance, End: RenderSettings.fogEndDistance, Colour: RenderSettings.fogColor);
            var clear = (Flags: view.clearFlags, Colour: view.backgroundColor);

            Press(Visible("Start training"));
            yield return Settle(1.2f);
            var lesson = LessonOf();
            Assert.That(lesson, Is.Not.Null, "No lesson.");
            Time.timeScale = 8f;
            try
            {
                for (int step = 0; step < 11; step++)
                {
                    string next = lesson.Next;
                    yield return UseControl(lesson, next);
                    yield return Until(() => lesson.Step == step + 1, 5f);
                }
                yield return Until(() => lesson.Flight.Sample.Knots >= 58, 30f, () => "The run does not speed up.");
                yield return UseControl(lesson, "Yoke_Left");
                yield return Until(() => lesson.Phase == CockpitPhase.Flying, 30f, () => "The aircraft did not lift off.");
                Assert.That(GameObject.Find("Cockpit ground"), Is.Not.Null);
                Assert.That(view.farClipPlane, Is.GreaterThan(200f));
            }
            finally { Time.timeScale = 1f; }

            host.GoHome(false);
            yield return Until(() => UiTestHelpers.IsShown(ui.Q(className: "home-screen")), 10f, () => "The home screen did not come back.");
            yield return Settle();
            Assert.That(UnityEngine.Object.FindAnyObjectByType<CockpitLesson>(), Is.Null);
            Assert.That(host.Navigation.View.farClipPlane, Is.EqualTo(200f));
            Assert.That(view.clearFlags, Is.EqualTo(clear.Flags), "The camera still clears to the flight's sky.");
            Assert.That(view.backgroundColor, Is.EqualTo(clear.Colour), "The camera keeps the flight's background.");
            Assert.That(RenderSettings.fog, Is.EqualTo(fog.On));
            Assert.That(RenderSettings.fogMode, Is.EqualTo(fog.Mode));
            Assert.That(RenderSettings.fogStartDistance, Is.EqualTo(fog.Start));
            Assert.That(RenderSettings.fogEndDistance, Is.EqualTo(fog.End));
            Assert.That(RenderSettings.fogColor, Is.EqualTo(fog.Colour));
            Assert.That(GameObject.Find("Cockpit ground"), Is.Null);
            Assert.That(GameObject.Find("Aircraft (lesson)"), Is.Null);
            Assert.That(UnityEngine.Object.FindObjectsByType<AudioSource>().Any(a => a.isPlaying), Is.False, "A sound plays.");

            yield return EnterCockpit(folder);
            Assert.That(UiTestHelpers.IsShown(ui.Q(className: "cockpit-start")), Is.True, "No start card after the scene reopens.");
            var again = UnityEngine.Object.FindAnyObjectByType<CockpitRig>();
            Assert.That(again, Is.Not.Null);
            foreach (var t in again.transform.Cast<Transform>())
            {
                Assert.That(first.ContainsKey(t.name), Is.True, t.name);
                Assert.That(t.parent.name, Is.EqualTo(first[t.name].Parent), t.name);
                Assert.That(Vector3.Distance(t.position, first[t.name].Position), Is.LessThan(1e-4f), t.name);
                Assert.That(Quaternion.Angle(t.rotation, first[t.name].Rotation), Is.LessThan(.01f), t.name);
            }
            Assert.That(again.transform.childCount, Is.EqualTo(first.Count));
        }

        [UnityTest] public IEnumerator CockpitEngineSoundAndPropDisc()
        {
            yield return new EnterPlayMode();
            yield return CockpitEngineSoundAndPropDiscInPlayMode();
        }

        IEnumerator CockpitEngineSoundAndPropDiscInPlayMode()
        {
            yield return OpenCockpit();
            var rig = UnityEngine.Object.FindAnyObjectByType<CockpitRig>();
            Press(Visible("Start training"));
            yield return Settle(1.2f);
            var lesson = LessonOf();
            Assert.That(lesson, Is.Not.Null, "No lesson.");
            var engine = rig.GetComponent<CockpitEngine>();
            Assert.That(engine, Is.Not.Null, "No engine.");
            Assert.That(engine.PropDisc.parent, Is.EqualTo(lesson.Flight.Aircraft), "The disc is not on the aircraft.");

            // The loop joins without a tick: the step from its last sample to its first is no bigger than the steps
            // between any two neighbours inside it (the noise layer's filter used to start at 0 and end at a random value).
            var loop = engine.EngineSource.clip;
            var samples = new float[loop.samples];
            Assert.That(loop.GetData(samples, 0), Is.True);
            double squares = 0;
            for (int i = 1; i < samples.Length; i++) squares += (samples[i] - samples[i - 1]) * (double)(samples[i] - samples[i - 1]);
            double typical = Math.Sqrt(squares / (samples.Length - 1));
            Assert.That(Math.Abs(samples[0] - samples[samples.Length - 1]), Is.LessThan(typical * 2),
                "The engine loop ticks at its seam (the jump is more than twice the usual step " + typical + ").");

            for (int step = 0; step < 5; step++)
            {
                yield return UseControl(lesson, lesson.Next);
                yield return Until(() => lesson.Step == step + 1, 5f);
                Assert.That(engine.EngineSource.isPlaying, Is.False, "The engine runs before the start.");
                Assert.That(engine.PropDisc.gameObject.activeInHierarchy, Is.False, "The disc shows before the start.");
            }
            yield return UseControl(lesson, lesson.Next);
            yield return Until(() => engine.EngineSource.isPlaying, 1.5f, () => "The engine does not run after the start.");
            Assert.That(engine.EngineSource.pitch, Is.EqualTo(1f).Within(.05f));
            Assert.That(engine.PropDisc.gameObject.activeInHierarchy, Is.True, "The disc stays hidden.");
            var before = engine.PropDisc.localRotation;
            yield return Settle(.2f);
            Assert.That(Quaternion.Angle(before, engine.PropDisc.localRotation), Is.GreaterThan(1f), "The disc does not spin.");

            for (int step = 6; step < 10; step++)
            {
                yield return Until(() => lesson.Step == step, 5f);
                yield return UseControl(lesson, lesson.Next);
            }
            yield return Until(() => lesson.Step == 10, 5f);
            yield return Settle(2f);
            Assert.That(engine.EngineSource.pitch, Is.EqualTo(2.3f).Within(.05f), "The full throttle pitch.");

            host.GoHome(false);
            yield return Until(() => UnityEngine.Object.FindAnyObjectByType<CockpitEngine>() == null, 5f, () => "The engine stays.");
            Assert.That(UnityEngine.Object.FindObjectsByType<AudioSource>().Any(a => a.isPlaying), Is.False, "A sound plays after leaving.");
        }

        // The lesson's own entry for a click, once the control has stopped moving.
        static IEnumerator UseControl(CockpitLesson lesson, string control)
        {
            float deadline = Time.realtimeSinceStartup + 5f;
            while (!lesson.Use(control))
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline), control + " was not accepted.");
                yield return null;
            }
        }

        static CockpitLesson LessonOf() => UnityEngine.Object.FindAnyObjectByType<CockpitLesson>();
        VisualElement LessonCard() => ui.Q(className: "cockpit-lesson-card");
        static bool HasText(VisualElement scope, string text) => scope != null && scope.Query<TextElement>().ToList().Any(t => t.text.Contains(text));

        // Where the centre of a control's ring box falls on the panel, in panel coordinates.
        Vector2 StageCentre(string control)
        {
            var rig = UnityEngine.Object.FindAnyObjectByType<CockpitRig>();
            var stage = ui.Q(className: "stage");
            var viewport = host.Navigation.View.WorldToViewportPoint(rig.RingBounds(control).center);
            return stage.LocalToWorld(new Vector2(stage.contentRect.width * viewport.x, stage.contentRect.height * (1 - viewport.y)));
        }

        void AssertClearOfPiko(VisualElement card)
        {
            foreach (var part in new[] { "piko-capsule", "piko-avatar", "piko-chat-panel", "piko-practice-help", "piko-scene-ask", "piko-scene-bubble" })
                foreach (var piko in ui.Query(className: part).ToList().Where(UiTestHelpers.IsShown))
                    Assert.That(card.worldBound.Overlaps(piko.worldBound), Is.False, "The card covers " + part + ".");
        }

        // The language is chosen in Settings only.
        void AssertNoLanguageSwitch()
        {
            foreach (var text in ui.Query<TextElement>().ToList().Where(UiTestHelpers.IsShown))
                Assert.That(new[] { "English", "Türkçe", "Language" }, Does.Not.Contain(text.text), "A language element in the scene.");
        }

        // The picture a face renderer shows, whichever property the model's shader keeps it in.
        static Texture FaceTexture(Renderer renderer)
        {
            foreach (var property in new[] { "baseColorTexture", "_BaseMap", "_MainTex" })
                if (renderer.sharedMaterial.HasProperty(property)) return renderer.sharedMaterial.GetTexture(property);
            return null;
        }

        // Studio draws the dial faces (spec 2026-12-14-cockpit-dials-design.md).
        [UnityTest] public IEnumerator CockpitDialFacesAreDrawnSharp()
        {
            yield return new EnterPlayMode();
            yield return OpenCockpit();
            var rig = UnityEngine.Object.FindAnyObjectByType<CockpitRig>();
            Assert.That(rig, Is.Not.Null);
            var face = rig.GetComponentsInChildren<Transform>(true).First(t => t.name == "Airspeed_face.001").GetComponent<Renderer>();
            var drawn = rig.DialFaceOf("Airspeed");
            Assert.That(drawn, Is.Not.Null, "Studio drew no airspeed face.");
            Assert.That(drawn.width, Is.GreaterThanOrEqualTo(1024));
            Assert.That(FaceTexture(face), Is.SameAs(drawn), "The speed face still shows the model's own picture.");
            Assert.That(rig.DialPaintMilliseconds, Is.GreaterThan(0));
        }

        [UnityTest] public IEnumerator CockpitAirspeedFaceShowsTheFiftyFiveKnotTick()
        {
            yield return new EnterPlayMode();
            yield return OpenCockpit();
            var rig = UnityEngine.Object.FindAnyObjectByType<CockpitRig>();
            Assert.That(rig, Is.Not.Null);
            var texture = rig.DialFaceOf("Airspeed");
            Assert.That(texture, Is.Not.Null);
            var tick = CockpitDialFaces.Describe(DialKind.Airspeed).Ticks.First(t => Math.Abs(t.Angle - CockpitDials.Airspeed(55)) < 1e-6);
            float radius = (float)(tick.Inner + tick.Outer) / 2;
            // y up, angle clockwise from 12 o'clock, radius 1 at half the texture width: the pixel rule of the model's UVs.
            float Bright(double angle)
            {
                double x = radius * Math.Sin(angle * Math.PI / 180), y = radius * Math.Cos(angle * Math.PI / 180);
                var pixel = texture.GetPixel((int)((x + 1) / 2 * texture.width), (int)((y + 1) / 2 * texture.height));
                return Mathf.Max(pixel.r, pixel.g, pixel.b);
            }
            Assert.That(Bright(CockpitDials.Airspeed(55)), Is.GreaterThan(.7f), "No tick at 55 knots.");
            Assert.That(Bright(CockpitDials.Airspeed(57.5)), Is.LessThan(.2f), "A mark between the ticks.");
        }

        // A baked model has no face node: the picture goes on a disc in front of the face, laid out in the pilot's view
        // (the top of the texture up, its right to his right), whatever the mesh's UVs are.
        [UnityTest] public IEnumerator CockpitDialFacesStandUprightForThePilot()
        {
            yield return new EnterPlayMode();
            yield return OpenCockpit();
            var rig = UnityEngine.Object.FindAnyObjectByType<CockpitRig>();
            Assert.That(rig, Is.Not.Null);
            // North up and wings level: the cards of the heading and the horizon stand at their model pose.
            rig.Show(new CockpitReadings(0, 0, 0, 0, 0, 0, 0));
            foreach (var gauge in new[] { "Altimeter", "VerticalSpeed", "Tachometer", "TurnCoordinator", "Attitude", "Heading" })
            {
                var disc = rig.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Dial face (" + gauge + ")");
                Assert.That(disc, Is.Not.Null, "No disc on " + gauge + ".");
                var drawn = rig.DialFaceOf(gauge);
                Assert.That(drawn, Is.Not.Null, gauge);
                Assert.That(drawn.width, Is.GreaterThanOrEqualTo(1024), gauge);
                var shown = FaceTexture(disc.GetComponent<Renderer>());
                Assert.That(shown, Is.SameAs(drawn), gauge + " shows another picture.");
                var mesh = disc.GetComponent<MeshFilter>().sharedMesh;
                Vector3 At(int vertex) => disc.TransformPoint(mesh.vertices[vertex]);
                // The vertex at the top of the texture and the one at its right.
                int top = 0, right = 0;
                for (int i = 1; i < mesh.vertexCount; i++)
                {
                    if (mesh.uv[i].y > mesh.uv[top].y) top = i;
                    if (mesh.uv[i].x > mesh.uv[right].x) right = i;
                }
                var centre = At(0);
                Assert.That(Vector3.Dot(At(top) - centre, rig.Up), Is.GreaterThan(.02f), gauge + " is not upright.");
                Assert.That(Vector3.Dot(At(right) - centre, rig.Right), Is.GreaterThan(.02f), gauge + " is mirrored.");
                Assert.That(Vector3.Dot(disc.TransformDirection(mesh.normals[0]), rig.Eye - centre), Is.GreaterThan(0f), gauge + " looks away from the pilot.");
            }

            // The card turns with the heading: at 270 degrees the north of the card (its top) points to the pilot's right,
            // and the model's own card is out of sight.
            rig.Show(new CockpitReadings(0, 0, 0, 270, 0, 0, 0));
            var card = rig.GetComponentsInChildren<Transform>(true).First(t => t.name == "Dial face (Heading)");
            var cardMesh = card.GetComponent<MeshFilter>().sharedMesh;
            int north = 0;
            for (int i = 1; i < cardMesh.vertexCount; i++) if (cardMesh.uv[i].y > cardMesh.uv[north].y) north = i;
            Assert.That(Vector3.Dot(card.TransformPoint(cardMesh.vertices[north]) - card.position, rig.Right), Is.GreaterThan(.01f), "The heading card did not turn.");
            Assert.That(rig.GetComponentsInChildren<Transform>(true).First(t => t.name == "Heading_card").GetComponent<Renderer>().enabled, Is.False);
        }

        // A painter that fails must not take the cockpit with it: it binds, with the model's own faces and nothing of ours.
        [UnityTest] public IEnumerator CockpitDialFailureLeavesTheRigBoundWithTheModelsFaces()
        {
            yield return new EnterPlayMode();
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("Cockpit dial faces failed"));
            CockpitRig.DialFault = () => throw new InvalidOperationException("test failure");
            try { yield return OpenCockpit(); }
            finally { CockpitRig.DialFault = null; }
            var rig = UnityEngine.Object.FindAnyObjectByType<CockpitRig>();
            Assert.That(rig, Is.Not.Null, "The cockpit did not bind.");
            var face = rig.GetComponentsInChildren<Transform>(true).First(t => t.name == "Airspeed_face.001").GetComponent<Renderer>();
            Assert.That(FaceTexture(face).width, Is.EqualTo(256), "The model's own speed face was not put back.");
            Assert.That(rig.DialFaceOf("Airspeed"), Is.Null);
            Assert.That(rig.GetComponentsInChildren<Transform>(true).Any(t => t.name.StartsWith("Dial face (")), Is.False, "A disc was left behind.");
            Assert.That(rig.GetComponentsInChildren<Transform>(true).First(t => t.name == "Heading_card").GetComponent<Renderer>().enabled, Is.True);
            for (float until = Time.realtimeSinceStartup + 5f; Resources.FindObjectsOfTypeAll<Texture2D>().Any(x => x.name == "Cockpit dial face") && Time.realtimeSinceStartup < until;)
            {
                testWindow.Repaint();
                yield return null;
            }
            Assert.That(Resources.FindObjectsOfTypeAll<Texture2D>().Any(x => x.name == "Cockpit dial face"), Is.False, "A texture was left behind.");
        }

        // A cockpit that cannot be bound still opens, as a plain scene without the lesson.
        [UnityTest] public IEnumerator CockpitBindingFailureLeavesTheSceneOpenWithoutARig()
        {
            yield return new EnterPlayMode();
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("Cockpit binding failed"));
            CockpitRig.BindFault = () => throw new InvalidOperationException("test failure");
            try { yield return OpenCockpit(); }
            finally { CockpitRig.BindFault = null; }
            yield return Settle();
            Assert.That(host.Navigation.Ready, Is.True, "The scene did not open.");
            Assert.That(UnityEngine.Object.FindAnyObjectByType<CockpitRig>(), Is.Null, "A rig was left behind.");
            Assert.That(UnityEngine.Object.FindAnyObjectByType<CockpitLesson>(), Is.Null);
        }

        // Quitting can destroy the aircraft node before the flight ends: the camera and the fog still come back.
        [UnityTest] public IEnumerator CockpitFlightEndsAfterItsAircraftIsDestroyed()
        {
            yield return new EnterPlayMode();
            yield return OpenCockpit();
            var rig = UnityEngine.Object.FindAnyObjectByType<CockpitRig>();
            Assert.That(rig, Is.Not.Null);
            var view = host.Navigation.View;
            Assert.That(view, Is.Not.Null, "No camera.");
            var fog = (On: RenderSettings.fog, Start: RenderSettings.fogStartDistance, End: RenderSettings.fogEndDistance, Colour: RenderSettings.fogColor);
            float far = view.farClipPlane;
            var clear = (Flags: view.clearFlags, Colour: view.backgroundColor);
            var flight = new CockpitFlight(rig, view);
            try { flight.Begin(); } catch (Exception problem) { Assert.Fail("Begin: " + problem); }
            Assert.That(flight.Aircraft, Is.Not.Null, "The flight did not begin.");
            Assert.That(view.clearFlags, Is.EqualTo(CameraClearFlags.SolidColor));
            UnityEngine.Object.DestroyImmediate(flight.Aircraft.gameObject);
            try { flight.End(); } catch (Exception problem) { Assert.Fail("End: " + problem); }
            Assert.That(view.farClipPlane, Is.EqualTo(far));
            Assert.That(view.clearFlags, Is.EqualTo(clear.Flags));
            Assert.That(view.backgroundColor, Is.EqualTo(clear.Colour));
            Assert.That(RenderSettings.fog, Is.EqualTo(fog.On));
            Assert.That(RenderSettings.fogStartDistance, Is.EqualTo(fog.Start));
            Assert.That(RenderSettings.fogEndDistance, Is.EqualTo(fog.End));
            Assert.That(RenderSettings.fogColor, Is.EqualTo(fog.Colour));
            yield return null;
            Assert.That(GameObject.Find("Cockpit ground"), Is.Null);
        }

        [UnityTest] public IEnumerator CockpitUnknownGaugeKeepsItsFace()
        {
            yield return new EnterPlayMode();
            yield return OpenCockpit();
            var rig = UnityEngine.Object.FindAnyObjectByType<CockpitRig>();
            Assert.That(rig, Is.Not.Null);
            var hobbs = rig.GetComponentsInChildren<Transform>(true).First(t => t.name == "Hobbs_face").GetComponent<Renderer>();
            Assert.That(rig.DialFaceOf("Hobbs"), Is.Null);
            Assert.That(hobbs.sharedMaterial.name, Is.EqualTo("HobbsFace"));
            var texture = FaceTexture(hobbs);
            Assert.That(texture, Is.Not.Null);
            Assert.That(texture.width, Is.EqualTo(256));
        }

        [UnityTest] public IEnumerator CockpitDialFacesAreReleasedWithTheRig()
        {
            yield return new EnterPlayMode();
            yield return OpenCockpit();
            var rig = UnityEngine.Object.FindAnyObjectByType<CockpitRig>();
            Assert.That(rig, Is.Not.Null);
            var drawn = rig.DialFaceOf("Airspeed");
            Assert.That(drawn, Is.Not.Null);
            var disc = rig.GetComponentsInChildren<Transform>(true).First(t => t.name == "Dial face (Altimeter)").gameObject;
            UnityEngine.Object.Destroy(rig);
            // The game's frames can fall behind the clock: wait up to five seconds for the rig and its pictures to go.
            for (float until = Time.realtimeSinceStartup + 5f; (rig != null || drawn != null || disc != null) && Time.realtimeSinceStartup < until;)
            {
                testWindow.Repaint();
                yield return null;
            }
            Assert.That(rig == null, Is.True, "The rig is still there.");
            Assert.That(drawn == null, Is.True, "The drawn face outlived the rig.");
            Assert.That(disc == null, Is.True, "A disc outlived the rig.");
        }

        // Opens the primitive cockpit (and whatever else `prepare` writes into the projects folder) and waits until the
        // scene shows with its control bar.
        IEnumerator OpenCockpit(TestCockpitBake bake = TestCockpitBake.New, Action<string> prepare = null)
        {
            string folder = null;
            yield return LoadStudio(projects => { folder = TestCockpitModel.WriteProject(projects, bake); prepare?.Invoke(projects); });
            yield return EnterCockpit(folder);
        }

        IEnumerator EnterCockpit(string folder)
        {
            Func<SceneEntry> find = () => host.Scenes.FirstOrDefault(e => e.Folder != null && Path.GetFileName(e.Folder) == folder);
            yield return WaitUntil(() => find() != null && FogGone(), 120f, () => "The scene " + folder + " is not in the library.");
            openedScene = find();
            var entering = host.EnterScene(openedScene, EnterMode.Open);
            yield return Until(() => host.Navigation.Ready && UiTestHelpers.IsShown(ui.Q(className: "scene-hap")), 60f,
                () => "The scene did not open" + (entering.IsFaulted ? ": " + entering.Exception : "."));
            sceneReadyAt = Time.realtimeSinceStartup;
            yield return Until(() => !UiTestHelpers.IsShown(ui.Q(className: "home-screen")), 2f, () => "The home screen did not go.");
            yield return Settle();
        }

        // A click on a control, as the mouse does it: at the box centre, or where that is covered (the primitive yoke
        // hides the master switch's middle) at the nearest point the picker still reads as this control.
        IEnumerator ClickNode(string name)
        {
            var rig = UnityEngine.Object.FindAnyObjectByType<CockpitRig>();
            var stage = ui.Q(className: "stage");
            var camera = host.Navigation.View;
            testWindow.Repaint();
            yield return null;
            Vector2? ToStage(Vector3 world)
            {
                var v = camera.WorldToViewportPoint(world);
                return v.z > 0 ? new Vector2(v.x * stage.contentRect.width, (1 - v.y) * stage.contentRect.height) : (Vector2?)null;
            }
            var centre = ToStage(rig.ControlBounds(name).center);
            Assert.That(centre.HasValue, Is.True, name + " is behind the camera.");
            Vector2? click = null;
            string tried = "";
            for (float radius = 0; radius <= 30 && !click.HasValue; radius += 6)
                for (int i = 0; i < (radius == 0 ? 1 : 12) && !click.HasValue; i++)
                {
                    float angle = i * Mathf.PI / 6;
                    var point = centre.Value + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                    var ray = camera.ViewportPointToRay(new Vector3(point.x / stage.contentRect.width, 1 - point.y / stage.contentRect.height, 0));
                    var picked = rig.Pick(ray, point, ToStage);
                    if (radius == 0) tried = "centre " + centre.Value + " picks " + (picked ?? "nothing");
                    if (picked == name) click = point;
                }
            Assert.That(stage.contentRect.Contains(click ?? Vector2.one * -1), Is.True, name + " cannot be clicked on the scene: " + tried);
            var world = stage.LocalToWorld(click.Value);
            foreach (var type in new[] { EventType.MouseMove, EventType.MouseDown, EventType.MouseUp })
                testWindow.SendEvent(new Event { type = type, mousePosition = world, button = 0 });
            yield return null;
        }
    }

    // The panel lights' own materials: a renderer that mixes a light with other materials keeps the others, and nothing leaks.
    public sealed class CockpitGaugesLightTests
    {
        [UnityTest] public IEnumerator MixedRendererKeepsItsOtherMaterialsAndLeaksNothing()
        {
            yield return new EnterPlayMode();
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            Assert.That(shader, Is.Not.Null);
            var grey = new Material(shader) { name = "TestGrey" };
            var light = new Material(shader) { name = "EmitTestLight" };
            light.SetColor("_EmissionColor", new Color(.2f, .9f, .6f));
            var environment = new GameObject("env").transform;
            var airframe = new GameObject("Airframe").transform; airframe.SetParent(environment, false);
            var part = GameObject.CreatePrimitive(PrimitiveType.Cube); part.transform.SetParent(environment, false);
            var renderer = part.GetComponent<MeshRenderer>();
            renderer.sharedMaterials = new[] { grey, light };
            int Count(string name) => Resources.FindObjectsOfTypeAll<Material>().Count(m => m.name == name);
            try
            {
                var gauges = new CockpitGauges(airframe, environment, new Dictionary<string, Transform>(), new Vector3(0, 0, 1), Vector3.up);
                Assert.That(renderer.sharedMaterials[0], Is.SameAs(grey), "The other material was replaced.");
                Assert.That(renderer.sharedMaterials[1], Is.Not.SameAs(light), "The light has no copy of its own.");
                Assert.That(Count("TestGrey"), Is.EqualTo(1), "The other material was copied.");
                gauges.SetLights(false);
                Assert.That(light.GetColor("_EmissionColor"), Is.EqualTo(new Color(.2f, .9f, .6f)), "The model's own light changed.");
                Assert.That(renderer.sharedMaterials[1].GetColor("_EmissionColor"), Is.EqualTo(Color.black));
                gauges.Release();
                Assert.That(renderer.sharedMaterials[0], Is.SameAs(grey));
                Assert.That(renderer.sharedMaterials[1], Is.SameAs(light), "The model's light was not put back.");
                yield return null;
                Assert.That(Count("EmitTestLight"), Is.EqualTo(1), "A light copy leaked.");
                Assert.That(Count("TestGrey"), Is.EqualTo(1));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(environment.gameObject);
                UnityEngine.Object.DestroyImmediate(grey); UnityEngine.Object.DestroyImmediate(light);
            }
        }
    }
}
#endif
