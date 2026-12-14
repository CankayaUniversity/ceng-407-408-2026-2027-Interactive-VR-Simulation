using System;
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
        VisualElement cockpitStartCard, cockpitLessonCard, cockpitRing;
        Label cockpitReadout;
        PikoLanguage cockpitStartLanguage;
        string cockpitNudge;
        float cockpitSeatedAt;
        int cockpitLookStep = -1;

        PikoLanguage CockpitLanguage => PikoText.Parse(settings.pikoLanguage);

        // Every frame: the start card comes and goes, the lesson's ring, look and readout follow.
        void UpdateCockpitLesson()
        {
            bool offer = cockpitLesson == null && environment?.Cockpit != null && project != null && PreviewLayout && !busy &&
                forge == null && activeExam == null && trainingCard == null && examCard == null;
            if (!offer) { cockpitStartCard?.RemoveFromHierarchy(); cockpitStartCard = null; }
            else if (cockpitStartCard == null || cockpitStartLanguage != CockpitLanguage) BuildCockpitStartCard();
            if (cockpitLesson == null) return;
            var state = cockpitLesson.Rig.Session.Read(CockpitChecklist.EquipmentId);
            var nudge = cockpitLesson.Guide.Nudge(state);
            if (nudge != cockpitNudge) RenderCockpitCard();
            if (cockpitReadout != null)
            {
                var sample = cockpitLesson.Flight.Sample;
                cockpitReadout.text = CockpitText.Format(cockpitLesson.Guide.Language, "readout", Mathf.RoundToInt((float)sample.Knots), Mathf.RoundToInt((float)sample.AltitudeFeet));
            }
            UpdateCockpitRing();
            UpdateCockpitLook();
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
            cockpitLessonCard?.RemoveFromHierarchy(); cockpitLessonCard = null; cockpitReadout = null; cockpitNudge = null;
            cockpitRing?.RemoveFromHierarchy(); cockpitRing = null;
            if (hap != null) { UpdateScenePreview(); UpdateCockpitLesson(); }
        }

        // The card follows the guide, and the camera turns in the same frame as the step changes.
        void OnCockpitChanged()
        {
            RenderCockpitCard();
            if (cockpitLesson != null) UpdateCockpitLook();
        }

        void RenderCockpitCard()
        {
            var lesson = cockpitLesson;
            if (lesson == null) return;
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
        // wider than the box; hidden when the control is off the scene.
        void UpdateCockpitRing()
        {
            var lesson = cockpitLesson;
            var next = lesson.Exam || lesson.Phase >= CockpitPhase.Flying ? null : lesson.Next;
            Vector2? centre = next == null ? null : StagePoint(lesson.Rig.ControlBounds(next).center);
            var size = stage.contentRect.size;
            if (!centre.HasValue || centre.Value.x < 0 || centre.Value.y < 0 || centre.Value.x > size.x || centre.Value.y > size.y)
            {
                if (cockpitRing != null) cockpitRing.style.display = DisplayStyle.None;
                return;
            }
            var box = lesson.Rig.ControlBounds(next);
            Vector2 min = centre.Value, max = centre.Value;
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3(i % 2 == 0 ? box.min.x : box.max.x, (i / 2) % 2 == 0 ? box.min.y : box.max.y, i / 4 == 0 ? box.min.z : box.max.z);
                var point = StagePoint(corner);
                if (!point.HasValue) continue;
                min = Vector2.Min(min, point.Value); max = Vector2.Max(max, point.Value);
            }
            float diameter = Mathf.Max(RingMinimum, Mathf.Max(max.x - min.x, max.y - min.y) + RingMargin);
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
