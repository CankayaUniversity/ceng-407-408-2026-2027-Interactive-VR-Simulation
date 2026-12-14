#if UNITY_EDITOR
using System;
using System.Collections;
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
            Assert.That(Glow().maxColorComponent, Is.LessThan(.01f), "The panel lights are on before the master switch.");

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
                    case 1: Assert.That(Glow().maxColorComponent, Is.GreaterThan(.1f), "The panel lights stay dark " + at); break;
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

        // A click on the middle of a node, as the mouse does it.
        IEnumerator ClickNode(string name)
        {
            var rig = UnityEngine.Object.FindAnyObjectByType<CockpitRig>();
            var stage = ui.Q(className: "stage");
            testWindow.Repaint();
            yield return null;
            var renderers = rig.GetComponentsInChildren<Transform>(true).First(t => t.name == name).GetComponentsInChildren<Renderer>();
            var bounds = renderers[0].bounds;
            foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
            var viewport = host.Navigation.View.WorldToViewportPoint(bounds.center);
            Assert.That(viewport.z, Is.GreaterThan(0), name);
            var click = stage.LocalToWorld(new Vector2(stage.contentRect.width * viewport.x, stage.contentRect.height * (1 - viewport.y)));
            foreach (var type in new[] { EventType.MouseMove, EventType.MouseDown, EventType.MouseUp })
                testWindow.SendEvent(new Event { type = type, mousePosition = click, button = 0 });
            yield return null;
        }
    }
}
#endif
