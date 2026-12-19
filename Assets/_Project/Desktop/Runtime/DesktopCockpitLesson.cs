using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // The takeoff lesson's screen in the Studio: the start card, the checklist card with the ring around the next
    // control, the exam, and the clicks. The cockpit's guide never talks through Piko: the card shows the hint itself.
    // The takeoff's extras on the shared training screen (DesktopTrainingUI.cs): while the TrainingRunner runs a
    // training on the cockpit, the CockpitLesson flies it, the ring marks the next control, the camera turns to it, the
    // step card gets the readout, the flight card stands in the air and the result card gets the time. The cockpit
    // never talks through Piko: the card shows the hint itself.
    public sealed partial class DesktopBootstrap
    {
        const float RingMargin = 16f, RingMinimum = 28f;
        CockpitLesson cockpitLesson;
        VisualElement cockpitRing, cockpitFlightCard;
        Label cockpitReadout, cockpitFlightLine;
        string cockpitNudge;
        float cockpitSeatedAt;
        int cockpitLookStep = -1, cockpitKnots = -1, cockpitFeet = -1;

        // Every frame while the takeoff runs: the nudge, the readout, the ring and the look follow.
        void UpdateCockpitLesson()
        {
            if (cockpitLesson == null || !Running) return;
            var phase = cockpitLesson.Phase;
            // The cards' text is set in place, and only when a number changed: no frame rebuilds a card.
            if (phase <= CockpitPhase.Rolling)
            {
                var nudge = CockpitTraining.Nudge(TrainingLanguage, RunningExam, trainingRunner.Run.Current, cockpitLesson.Rig.Session.Read(CockpitChecklist.EquipmentId).AirspeedKnots);
                if (nudge != cockpitNudge) RenderTrainingCards();
                if (cockpitReadout != null && ReadingsChanged()) cockpitReadout.text = CockpitText.Format(TrainingLanguage, "readout", cockpitKnots, cockpitFeet);
            }
            else if (phase == CockpitPhase.Flying && cockpitFlightLine != null && ReadingsChanged(10))
                cockpitFlightLine.text = CockpitText.Format(TrainingLanguage, "flightLine", cockpitKnots, cockpitFeet);
            UpdateCockpitRing();
            UpdateCockpitLook();
        }

        // Takes the flight's knots and feet (rounded to `feetStep`) into the cached readings; true when either changed.
        bool ReadingsChanged(int feetStep = 1)
        {
            var sample = cockpitLesson.Flight.Sample;
            int knots = Mathf.RoundToInt((float)sample.Knots), feet = Mathf.RoundToInt((float)sample.AltitudeFeet / feetStep) * feetStep;
            if (knots == cockpitKnots && feet == cockpitFeet) return false;
            cockpitKnots = knots; cockpitFeet = feet;
            return true;
        }

        // A training started (or started over for Again): when it uses the cockpit and the scene has its rig, the flight
        // begins, or starts over at the pilot's eye without a glide.
        void StartCockpitFlight()
        {
            var rig = environment?.Cockpit;
            if (rig == null || !trainingRunner.Uses(CockpitChecklist.EquipmentId)) { EndCockpitLesson(); return; }
            cockpitKnots = cockpitFeet = -1;
            cockpitSeatedAt = Time.unscaledTime; cockpitLookStep = -1;
            if (cockpitLesson != null) { cockpitLesson.Restart(); return; }
            bool hideOthers = rig.GetComponentInParent<LibraryDeviceMarker>(true) != null
                && trainingRunner.Training.steps.All(s => s?.kind != StepKinds.Device || s.target == CockpitChecklist.EquipmentId);
            cockpitLesson = CockpitLesson.Begin(rig, navigation, RunningExam, hideOthers);
            cockpitLesson.Changed += OnCockpitChanged;
        }

        // The seat is left before the lesson ends: the aircraft node the camera rides is destroyed with the flight. Runs
        // when the run ends (the runner stops wherever the scene changes or the app goes home, before the old scene is
        // disposed); safe to call at any time.
        void EndCockpitLesson()
        {
            var lesson = cockpitLesson;
            if (lesson == null) return;
            cockpitLesson = null;
            lesson.Changed -= OnCockpitChanged;
            // Not while the app shuts down: the camera rig is being destroyed with its parent and cannot be moved.
            if (!destroyed && navigation != null && project != null) navigation.Unseat(project.overview);
            lesson.End();
            RemoveCockpitCards();
            cockpitRing?.RemoveFromHierarchy(); cockpitRing = null;
        }

        void RemoveCockpitCards()
        {
            cockpitReadout = null; cockpitNudge = null;
            cockpitFlightCard?.RemoveFromHierarchy(); cockpitFlightCard = null; cockpitFlightLine = null;
        }

        // The cards follow the flight's phase, and the camera turns in the same frame as the step changes.
        void OnCockpitChanged()
        {
            if (cockpitLesson == null) return;
            RenderTrainingCards();
            UpdateCockpitLook();
        }

        // No needles on the panel: the step card shows the speed and the altitude, filled in by UpdateCockpitLesson.
        void AddCockpitReadout(VisualElement card)
        {
            cockpitReadout = null;
            if (cockpitLesson == null || cockpitLesson.Rig.HasNeedles) return;
            cockpitKnots = cockpitFeet = -1;
            cockpitReadout = Label("", "cockpit-subtitle");
            card.Insert(card.childCount - 1, cockpitReadout);
        }

        void AddCockpitTime(VisualElement card)
        {
            if (cockpitLesson == null) return;
            card.Insert(1, Label(CockpitText.Format(TrainingLanguage, "resultTime", CockpitText.Duration(cockpitLesson.LiftOffSeconds ?? 0)), "cockpit-subtitle"));
        }

        void BuildCockpitFlightCard()
        {
            var language = TrainingLanguage;
            var card = cockpitFlightCard = Box("cockpit-card"); card.AddToClassList("cockpit-flight-card");
            cockpitKnots = cockpitFeet = -1; ReadingsChanged(10);
            cockpitFlightLine = Label(CockpitText.Format(language, "flightLine", cockpitKnots, cockpitFeet), "cockpit-title");
            card.Add(cockpitFlightLine);
            var buttons = Box("cockpit-buttons"); card.Add(buttons);
            buttons.Add(Button(TrainingCards.Get(language, RunningExam ? "leaveExam" : "leaveTraining"), StopTraining, "cockpit-plain"));
            stage.Add(card);
        }

        // The ring around the next control (training only, until the pull): centred on the box's projection, a little
        // wider than the box; hidden when the control is off the scene. The yoke's box is its grip (see RingBounds),
        // and its ring is never larger than the largest ring the other controls on the screen get.
        void UpdateCockpitRing()
        {
            var lesson = cockpitLesson;
            var next = RunningExam || lesson.Phase >= CockpitPhase.Flying ? null : lesson.Next;
            var box = next == null ? default : lesson.Rig.RingBounds(next);
            Vector2? centre = next == null ? null : StagePoint(box.center);
            var size = stage.contentRect.size;
            if (!centre.HasValue || centre.Value.x < 0 || centre.Value.y < 0 || centre.Value.x > size.x || centre.Value.y > size.y)
            {
                if (cockpitRing != null) cockpitRing.style.display = DisplayStyle.None;
                return;
            }
            float diameter = RingDiameter(box);
            if (CockpitChecklist.ControlFor(next) == "Yoke_Left")
            {
                float cap = 0;
                foreach (var control in CockpitChecklist.Controls)
                {
                    if (control == "Yoke_Left" || !lesson.Rig.HasControl(control)) continue;
                    var other = StagePoint(lesson.Rig.RingBounds(control).center);
                    if (other.HasValue && other.Value.x >= 0 && other.Value.y >= 0 && other.Value.x <= size.x && other.Value.y <= size.y)
                        cap = Mathf.Max(cap, RingDiameter(lesson.Rig.RingBounds(control)));
                }
                if (cap > 0) diameter = Mathf.Min(diameter, cap);
            }
            if (cockpitRing == null)
            {
                cockpitRing = Box("cockpit-ring"); cockpitRing.pickingMode = PickingMode.Ignore;
                stage.Add(cockpitRing);
            }
            var style = cockpitRing.style;
            style.display = DisplayStyle.Flex;
            style.left = centre.Value.x - diameter / 2; style.top = centre.Value.y - diameter / 2;
            style.width = diameter; style.height = diameter;
            style.borderTopLeftRadius = style.borderTopRightRadius = style.borderBottomLeftRadius = style.borderBottomRightRadius = diameter / 2;
        }

        // A ring's size: the box's widest projected side and a margin, at least the minimum.
        float RingDiameter(Bounds box)
        {
            var centre = StagePoint(box.center);
            if (!centre.HasValue) return RingMinimum;
            Vector2 min = centre.Value, max = centre.Value;
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3(i % 2 == 0 ? box.min.x : box.max.x, (i / 2) % 2 == 0 ? box.min.y : box.max.y, i / 4 == 0 ? box.min.z : box.max.z);
                var point = StagePoint(corner);
                if (!point.HasValue) continue;
                min = Vector2.Min(min, point.Value); max = Vector2.Max(max, point.Value);
            }
            return Mathf.Max(RingMinimum, Mathf.Max(max.x - min.x, max.y - min.y) + RingMargin);
        }

        // Training only: when the step changes (and the glide to the eye is over), the camera turns to a control that is
        // off the middle of the view; the last three steps look at the panel and the runway.
        void UpdateCockpitLook()
        {
            var lesson = cockpitLesson;
            int step = lesson.Step;
            var next = lesson.Next;
            if (RunningExam || next == null || step == cockpitLookStep || Time.unscaledTime < cockpitSeatedAt + 1f) return;
            cockpitLookStep = step;
            var rig = lesson.Rig;
            if (step >= 9) { navigation.LookAt(rig.Eye + rig.Forward * 10f - rig.Up * 1.76f, new Vector2(.5f, .5f), 1f); return; }
            var centre = rig.ControlBounds(next).center;
            var viewport = navigation.View.WorldToViewportPoint(centre);
            if (viewport.z <= 0 || viewport.x < .06f || viewport.x > .64f || viewport.y < .08f || viewport.y > .92f)
                navigation.LookAt(centre, new Vector2(.4f, .45f), 1f);
        }

        // Where a world point falls on the stage, in stage coordinates; null behind the camera.
        Vector2? StagePoint(Vector3 world)
        {
            var viewport = navigation.View.WorldToViewportPoint(world);
            if (viewport.z <= 0) return null;
            var size = stage.contentRect.size;
            return new Vector2(viewport.x * size.x, (1 - viewport.y) * size.y);
        }

        // A press on the stage while the lesson runs: the left button clicks a control, the right one looks around.
        void OnCockpitPointer(PointerDownEvent evt)
        {
            if (evt.button == 1)
            {
                stage.Focus(); navigation.BeginHoldToLook(); inputGate.SyncCapture(); evt.StopPropagation();
                return;
            }
            if (evt.button != 0) return;
            var size = stage.contentRect.size;
            if (size.x <= 0 || size.y <= 0) return;
            ClickCockpit(stage.WorldToLocal(evt.position) - stage.contentRect.min);
        }

        bool ClickCockpit(Vector2 point)
        {
            var size = stage.contentRect.size;
            var ray = navigation.View.ViewportPointToRay(new Vector3(point.x / size.x, 1 - point.y / size.y));
            return cockpitLesson.Use(cockpitLesson.Rig.Pick(ray, point, StagePoint));
        }

        // The tour's click: the same path as a click at the control's centre.
        internal bool UseCockpitControl(string control)
        {
            if (cockpitLesson == null) return false;
            var point = StagePoint(cockpitLesson.Rig.ControlBounds(control).center);
            return point.HasValue && ClickCockpit(point.Value);
        }
    }
}
