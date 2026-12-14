using System;
using UnityEngine;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    public enum CockpitPhase { Checklist, Rolling, Flying, Result }

    // One run of the takeoff lesson on a cockpit rig: the learner clicks the controls, the session and the guide judge
    // them, the flight rolls and climbs once the brake is off. It lives on the rig's GameObject while the lesson runs.
    // The caller leaves the seat (DesktopNavigation.Unseat) before End: End destroys the aircraft node the camera rides.
    public sealed class CockpitLesson : MonoBehaviour
    {
        const string Id = CockpitChecklist.EquipmentId;
        const float GlideSeconds = 1f;
        float startedAt;
        double? liftOff;
        bool ended;

        public CockpitRig Rig { get; private set; }
        public CockpitPracticeGuide Guide { get; private set; }
        public bool Exam { get; private set; }
        public CockpitPhase Phase { get; private set; }
        public CockpitFlight Flight { get; private set; }
        // The control of the current step; null after the pull.
        public string Next => Guide.Completed || Guide.CurrentStep >= CockpitChecklist.StepCount ? null : CockpitChecklist.Steps[Guide.CurrentStep].Control;
        // Since Begin.
        public double Seconds => Time.unscaledTime - startedAt;
        public double? LiftOffSeconds => liftOff;
        public event Action Changed;
        public event Action Finished;

        // Cold start, then the camera glides to the pilot's eye in the aircraft node.
        public static CockpitLesson Begin(CockpitRig rig, DesktopNavigation navigation, PikoLanguage language, bool exam)
        {
            var lesson = rig.gameObject.AddComponent<CockpitLesson>();
            lesson.Rig = rig; lesson.Exam = exam; lesson.startedAt = Time.unscaledTime;
            rig.ColdStart();
            lesson.Guide = new CockpitPracticeGuide(Id, language, exam);
            lesson.Guide.Start(rig.Session.Read(Id));
            rig.Session.Performed += lesson.OnPerformed;
            rig.Session.Rejected += lesson.OnRejected;
            lesson.Flight = new CockpitFlight(rig, navigation.View);
            lesson.Flight.Begin();
            navigation.Seat(lesson.Flight.Aircraft, lesson.Flight.Aircraft.InverseTransformPoint(rig.Eye), 0, -8, GlideSeconds);
            return lesson;
        }

        // A click on a control. False when ignored: no control, the flight is on, or the control is still moving.
        public bool Use(string control)
        {
            if (ended || control == null || Phase >= CockpitPhase.Flying || Rig.IsMoving(control)) return false;
            var action = CockpitChecklist.ActionFor(control, Rig.Session.Read(Id).CockpitStep);
            if (!action.HasValue) return false;
            Rig.Session.Execute(Id, action.Value, out _);
            return true;
        }

        // Puts the flight, the rig and the session back. The caller has already left the seat.
        public void End()
        {
            if (ended) return;
            ended = true;
            Unsubscribe();
            Flight.End();
            Rig.ColdStart();
            Destroy(this);
        }

        void OnPerformed(EquipmentEvent e)
        {
            if (e.EquipmentId != Id) return;
            Guide.Observe(e, Seconds);
            if (e.Action == EquipmentAction.ReleaseParkingBrake) { Flight.Release(); Phase = CockpitPhase.Rolling; }
            else if (e.Action == EquipmentAction.PullYoke) { Flight.Pull(); Phase = CockpitPhase.Flying; }
            ShowReadings();
            Changed?.Invoke();
        }

        void OnRejected(EquipmentRejection rejection)
        {
            if (rejection.EquipmentId != Id) return;
            Guide.Reject(rejection);
            Changed?.Invoke();
        }

        void Update()
        {
            if (ended || Phase == CockpitPhase.Checklist || Phase == CockpitPhase.Result) return;
            Flight.Advance(Time.unscaledDeltaTime);
            var sample = Flight.Sample;
            Rig.Session.SetAirspeed(Id, Mathf.RoundToInt((float)sample.Knots));
            if (sample.Airborne && !liftOff.HasValue) liftOff = Seconds;
            ShowReadings();
            if (!Flight.Finished) return;
            Phase = CockpitPhase.Result;
            Changed?.Invoke();
            Finished?.Invoke();
        }

        void ShowReadings() =>
            Rig.Show(CockpitDials.Read(Rig.Session.Read(Id).CockpitStep, Phase >= CockpitPhase.Rolling ? Flight.Sample : (TakeoffSample?)null));

        void Unsubscribe()
        {
            if (Rig == null || Rig.Session == null) return;
            Rig.Session.Performed -= OnPerformed;
            Rig.Session.Rejected -= OnRejected;
        }

        void OnDestroy() => Unsubscribe();
    }
}
