using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // The takeoff lesson's screen in the Studio: the start card, the checklist card with the ring around the next
    // control, the exam, and the clicks. The cockpit's guide never talks through Piko: the card shows the hint itself.
    public sealed partial class DesktopBootstrap
    {
        const float RingMargin = 16f, RingMinimum = 28f;
        CockpitLesson cockpitLesson;
        VisualElement cockpitStartCard, cockpitLessonCard, cockpitRing, cockpitFlightCard, cockpitResultCard, cockpitDim;
        Label cockpitReadout, cockpitFlightLine;
        PikoLanguage cockpitStartLanguage;
        string cockpitNudge;
        float cockpitSeatedAt;
        int cockpitLookStep = -1, cockpitKnots = -1, cockpitFeet = -1;

        PikoLanguage CockpitLanguage => PikoText.Parse(settings.pikoLanguage);

        // Every frame: the start card comes and goes, the lesson's ring, look and readout follow.
        void UpdateCockpitLesson()
        {
            bool offer = cockpitLesson == null && environment?.Cockpit != null && project != null && PreviewLayout && !busy &&
                forge == null && activeExam == null && trainingCard == null && examCard == null;
            if (!offer) { cockpitStartCard?.RemoveFromHierarchy(); cockpitStartCard = null; }
            else if (cockpitStartCard == null || cockpitStartLanguage != CockpitLanguage) BuildCockpitStartCard();
            if (cockpitLesson == null) return;
            var phase = cockpitLesson.Phase;
            // The cards' text is set in place, and only when a number changed: no frame rebuilds a card.
            if (phase <= CockpitPhase.Rolling)
            {
                var nudge = cockpitLesson.Guide.Nudge(cockpitLesson.Rig.Session.Read(CockpitChecklist.EquipmentId));
                if (nudge != cockpitNudge) RenderCockpitCard();
                if (cockpitReadout != null && ReadingsChanged()) cockpitReadout.text = CockpitText.Format(cockpitLesson.Guide.Language, "readout", cockpitKnots, cockpitFeet);
            }
            else if (phase == CockpitPhase.Flying && cockpitFlightLine != null && ReadingsChanged(10))
                cockpitFlightLine.text = CockpitText.Format(cockpitLesson.Guide.Language, "flightLine", cockpitKnots, cockpitFeet);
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

        void BuildCockpitStartCard()
        {
            cockpitStartCard?.RemoveFromHierarchy();
            var language = cockpitStartLanguage = CockpitLanguage;
            var card = cockpitStartCard = Box("cockpit-card"); card.AddToClassList("cockpit-start");
            card.Add(Label(CockpitText.Get(language, "startTitle"), "cockpit-title"));
            card.Add(Label(CockpitText.Get(language, "startSubtitle"), "cockpit-subtitle"));
            var buttons = Box("cockpit-buttons"); card.Add(buttons);
            buttons.Add(Button(CockpitText.Get(language, "begin"), () => BeginCockpitLesson(false), "cockpit-begin"));
            buttons.Add(Button(CockpitText.Get(language, "exam"), () => BeginCockpitLesson(true), "cockpit-plain"));
            stage.Add(card);
        }

        void BeginCockpitLesson(bool exam)
        {
            var rig = environment?.Cockpit;
            if (cockpitLesson != null || rig == null || project == null || busy) return;
            CloseDrawer(); CloseClusterList(); CloseCard();
            navigationRevision++; navigation.ReleasePointer();
            workspace.AddToClassList("cockpit-lesson");
            workspace.EnableInClassList("cockpit-exam", exam);
            cockpitLesson = CockpitLesson.Begin(rig, navigation, CockpitLanguage, exam);
            cockpitLesson.Changed += OnCockpitChanged;
            cockpitKnots = cockpitFeet = -1;
            cockpitSeatedAt = Time.unscaledTime; cockpitLookStep = -1;
            RenderCockpitCard();
            UpdateScenePreview();
            UpdateCockpitLesson();
        }

        // The seat is left before the lesson ends: the aircraft node the camera rides is destroyed with the flight. Runs
        // wherever the scene changes or the app goes home, before the old scene is disposed; safe to call at any time.
        void EndCockpitLesson()
        {
            var lesson = cockpitLesson;
            if (lesson == null) return;
            cockpitLesson = null;
            lesson.Changed -= OnCockpitChanged;
            // Not while the app shuts down: the camera rig is being destroyed with its parent and cannot be moved.
            if (!destroyed && navigation != null && project != null) navigation.Unseat(project.overview);
            lesson.End();
            workspace?.RemoveFromClassList("cockpit-lesson"); workspace?.RemoveFromClassList("cockpit-exam");
            RemoveCockpitCards();
            cockpitDim?.RemoveFromHierarchy(); cockpitDim = null;
            cockpitRing?.RemoveFromHierarchy(); cockpitRing = null;
            if (hap != null) { UpdateScenePreview(); UpdateCockpitLesson(); }
        }

        void RemoveCockpitCards()
        {
            cockpitLessonCard?.RemoveFromHierarchy(); cockpitLessonCard = null; cockpitReadout = null; cockpitNudge = null;
            cockpitFlightCard?.RemoveFromHierarchy(); cockpitFlightCard = null; cockpitFlightLine = null;
            cockpitResultCard?.RemoveFromHierarchy(); cockpitResultCard = null;
        }

        // The card follows the guide, and the camera turns in the same frame as the step changes. The lesson card is
        // for the checklist and the run, the flight card for the air, the result card (under the dim) for the end.
        void OnCockpitChanged()
        {
            var lesson = cockpitLesson;
            if (lesson == null) return;
            switch (lesson.Phase)
            {
                case CockpitPhase.Flying: if (cockpitFlightCard == null) { RemoveCockpitCards(); BuildCockpitFlightCard(); } break;
                case CockpitPhase.Result: if (cockpitResultCard == null) { RemoveCockpitCards(); BuildCockpitResultCard(); } break;
                default:
                    if (cockpitLessonCard == null) RemoveCockpitCards();
                    RenderCockpitCard();
                    UpdateCockpitLook();
                    break;
            }
        }

        void BuildCockpitFlightCard()
        {
            var lesson = cockpitLesson; var language = lesson.Guide.Language;
            var card = cockpitFlightCard = Box("cockpit-card"); card.AddToClassList("cockpit-flight-card");
            cockpitKnots = cockpitFeet = -1; ReadingsChanged(10);
            cockpitFlightLine = Label(CockpitText.Format(language, "flightLine", cockpitKnots, cockpitFeet), "cockpit-title");
            card.Add(cockpitFlightLine);
            var buttons = Box("cockpit-buttons"); card.Add(buttons);
            buttons.Add(Button(CockpitText.Get(language, lesson.Exam ? "leaveExam" : "leaveTraining"), EndCockpitLesson, "cockpit-plain"));
            stage.Add(card);
        }

        // The screen dims over 0,8 s and the result card stands in the middle: the title, the time, the mistakes and the
        // steps they were made at, then Again and Finish. Nothing is saved.
        void BuildCockpitResultCard()
        {
            var lesson = cockpitLesson; var guide = lesson.Guide; var language = guide.Language;
            if (cockpitDim == null)
            {
                cockpitDim = Box("cockpit-dim"); cockpitDim.pickingMode = PickingMode.Ignore;
                stage.Add(cockpitDim);
            }
            var dim = cockpitDim;
            // The class comes on the next tick, so the opacity transition has a start to run from.
            dim.schedule.Execute(() => dim.AddToClassList("cockpit-dim--shown"));
            var card = cockpitResultCard = Box("cockpit-card"); card.AddToClassList("cockpit-result");
            card.Add(Label(CockpitText.Get(language, !lesson.Exam ? "resultTraining" : guide.Passed ? "resultPassed" : "resultFailed"), "cockpit-title"));
            card.Add(Label(CockpitText.Format(language, "resultTime", CockpitText.Duration(lesson.LiftOffSeconds ?? 0)), "cockpit-subtitle"));
            card.Add(Label(CockpitText.Format(language, "mistakes", guide.Mistakes), "cockpit-subtitle"));
            var steps = guide.MistakeSteps.Distinct().OrderBy(step => step).ToList();
            if (steps.Count == 0) card.Add(Label(CockpitText.Get(language, "resultClean"), "cockpit-hint"));
            foreach (var step in steps)
                card.Add(Label(CockpitText.Format(language, "resultStep", step + 1, CockpitText.Step(language, step)), "cockpit-feedback"));
            var buttons = Box("cockpit-buttons"); card.Add(buttons);
            buttons.Add(Button(CockpitText.Get(language, "again"), RestartCockpitLesson, "cockpit-begin"));
            buttons.Add(Button(CockpitText.Get(language, "finish"), EndCockpitLesson, "cockpit-plain"));
            stage.Add(card);
        }

        // Again: the same mode from the first step; the dim closes and the lesson card comes back.
        void RestartCockpitLesson()
        {
            var lesson = cockpitLesson;
            if (lesson == null) return;
            cockpitDim?.RemoveFromClassList("cockpit-dim--shown");
            RemoveCockpitCards();
            cockpitKnots = cockpitFeet = -1;
            cockpitSeatedAt = Time.unscaledTime; cockpitLookStep = -1;
            lesson.Restart();
        }

        void RenderCockpitCard()
        {
            var lesson = cockpitLesson;
            if (lesson == null) return;
            cockpitKnots = cockpitFeet = -1;
            if (cockpitLessonCard == null)
            {
                cockpitLessonCard = Box("cockpit-card"); cockpitLessonCard.AddToClassList("cockpit-lesson-card");
                stage.Add(cockpitLessonCard);
            }
            var card = cockpitLessonCard; card.Clear();
            var guide = lesson.Guide; var language = guide.Language;
            var state = lesson.Rig.Session.Read(CockpitChecklist.EquipmentId);
            var head = Box("cockpit-head"); card.Add(head);
            head.Add(Label(guide.Title, "cockpit-title"));
            head.Add(Label(CockpitText.Format(language, "progress", Math.Min(guide.CurrentStep + 1, CockpitChecklist.StepCount), CockpitChecklist.StepCount), "cockpit-progress"));
            for (int i = 0; i < CockpitChecklist.StepCount; i++)
            {
                bool done = guide.Completed || i < guide.CurrentStep, current = !done && i == guide.CurrentStep;
                var row = Label((done ? "✓ " : current ? "▶ " : "○ ") + guide.Steps[i], "cockpit-row");
                row.AddToClassList(done ? "cockpit-row--done" : current ? "cockpit-row--current" : "cockpit-row--pending");
                card.Add(row);
            }
            if (lesson.Next != null) card.Add(Label(guide.Steps[guide.CurrentStep], "cockpit-current"));
            if (guide.Hint != null) card.Add(Label(guide.Hint, "cockpit-hint"));
            cockpitNudge = guide.Nudge(state);
            var feedback = cockpitNudge ?? guide.Feedback;
            if (!string.IsNullOrEmpty(feedback)) card.Add(Label(feedback, "cockpit-feedback"));
            if (!lesson.Exam) card.Add(Label(CockpitText.Format(language, "mistakes", guide.Mistakes), "cockpit-subtitle"));
            cockpitReadout = null;
            if (!lesson.Rig.HasNeedles) { cockpitReadout = Label("", "cockpit-subtitle"); card.Add(cockpitReadout); }
            var buttons = Box("cockpit-buttons"); card.Add(buttons);
            buttons.Add(Button(CockpitText.Get(language, lesson.Exam ? "leaveExam" : "leaveTraining"), EndCockpitLesson, "cockpit-plain"));
        }

        // The ring around the next control (training only, until the pull): centred on the box's projection, a little
        // wider than the box; hidden when the control is off the scene. The yoke's box is its grip (see RingBounds),
        // and its ring is never larger than the largest ring the other controls on the screen get.
        void UpdateCockpitRing()
        {
            var lesson = cockpitLesson;
            var next = lesson.Exam || lesson.Phase >= CockpitPhase.Flying ? null : lesson.Next;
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
            int step = lesson.Guide.CurrentStep;
            var next = lesson.Next;
            if (lesson.Exam || next == null || step == cockpitLookStep || Time.unscaledTime < cockpitSeatedAt + 1f) return;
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
