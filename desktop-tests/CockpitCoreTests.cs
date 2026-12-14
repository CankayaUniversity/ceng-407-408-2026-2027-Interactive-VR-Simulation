using System;
using System.Collections.Generic;
using System.Linq;
using WorkplaceStudio.Core;

// Cockpit checklist rules (actions, order, pose) that run without Unity.
static partial class Program
{
    static EquipmentSession Cockpit() => new EquipmentSession(new[] { CockpitChecklist.Definition() }, practice: true);

    static void CockpitCoreTests()
    {
        const string id = CockpitChecklist.EquipmentId;
        Test("cockpit steps follow the checklist in order", () =>
        {
            var session = Cockpit();
            var performed = new List<EquipmentEvent>();
            session.Performed += performed.Add;
            Check(CockpitChecklist.Steps.Count == CockpitChecklist.StepCount);
            foreach (var step in CockpitChecklist.Steps)
            {
                if (step.Action == EquipmentAction.PullYoke) session.SetAirspeed(id, CockpitChecklist.RotateKnots);
                Check(session.Execute(id, step.Action, out _), step.Action.ToString());
            }
            Check(session.Read(id).CockpitStep == 12);
            Check(performed.Count == 12);
        });
        Test("a control out of turn is refused as wrong", () =>
        {
            var session = Cockpit();
            var rejected = new List<EquipmentRejection>();
            session.Rejected += rejected.Add;
            Check(session.Execute(id, EquipmentAction.SetParkingBrake, out _));
            Check(session.Execute(id, EquipmentAction.MasterOn, out _));
            Check(!session.Execute(id, EquipmentAction.MixtureRich, out _));
            Check(rejected.Count == 1 && rejected[0].Reason == CockpitChecklist.WrongControl);
            Check(session.Read(id).CockpitStep == 2);
        });
        Test("a control already used is refused as done", () =>
        {
            var session = Cockpit();
            var rejected = new List<EquipmentRejection>();
            session.Rejected += rejected.Add;
            foreach (var step in CockpitChecklist.Steps.Take(4)) Check(session.Execute(id, step.Action, out _));
            Check(!session.Execute(id, EquipmentAction.MixtureRich, out _));
            Check(rejected.Count == 1 && rejected[0].Reason == CockpitChecklist.AlreadyDone);
            var other = Cockpit();
            other.Rejected += rejected.Add;
            Check(other.Execute(id, EquipmentAction.SetParkingBrake, out _));
            Check(!other.Execute(id, EquipmentAction.SetParkingBrake, out _));
            Check(rejected.Count == 2 && rejected[1].Reason == CockpitChecklist.AlreadyDone);
            Check(other.Read(id).CockpitStep == 1);
        });
        Test("brake and yoke map to their next use", () =>
        {
            Check(CockpitChecklist.ActionFor("ParkingBrake", 0) == EquipmentAction.SetParkingBrake);
            Check(CockpitChecklist.ActionFor("ParkingBrake", 1) == EquipmentAction.ReleaseParkingBrake);
            Check(CockpitChecklist.ActionFor("ParkingBrake", 11) == EquipmentAction.ReleaseParkingBrake);
            Check(CockpitChecklist.ActionFor("Yoke_Right", 3) == EquipmentAction.CheckControls);
            Check(CockpitChecklist.ActionFor("Yoke_Left", 9) == EquipmentAction.PullYoke);
            Check(CockpitChecklist.ActionFor("Pedals_Left", 0) == null);
            Check(CockpitChecklist.ControlFor("Seat_Left") == null);
        });
        Test("the pull waits for 55 knots", () =>
        {
            var session = Cockpit();
            var rejected = new List<EquipmentRejection>();
            session.Rejected += rejected.Add;
            foreach (var step in CockpitChecklist.Steps.Take(11)) Check(session.Execute(id, step.Action, out _));
            session.SetAirspeed(id, 54);
            Check(!session.Execute(id, EquipmentAction.PullYoke, out _));
            Check(rejected.Count == 1 && rejected[0].Reason == CockpitChecklist.TooEarly);
            Check(session.Read(id).CockpitStep == 11);
            session.SetAirspeed(id, 55);
            Check(session.Execute(id, EquipmentAction.PullYoke, out _));
            Check(session.Read(id).CockpitStep == 12);
        });
        Test("reset returns the cockpit to a cold start", () =>
        {
            var session = Cockpit();
            Check(session.Execute(id, EquipmentAction.SetParkingBrake, out _));
            session.SetAirspeed(id, 300);
            Check(session.Read(id).AirspeedKnots == 200);
            Check(session.Execute(id, EquipmentAction.Reset, out _));
            Check(session.Read(id).CockpitStep == 0 && session.Read(id).AirspeedKnots == 0);
            var pump = new EquipmentSession(new[] { new EquipmentDefinition { id = "pump-01", kind = "pump" } });
            Reject(() => pump.SetAirspeed("pump-01", 10));
        });
        Test("pose follows the steps", () =>
        {
            var none = CockpitChecklist.Pose(0);
            Check(!none.BrakeSet && !none.MasterOn && !none.FuelBoth && !none.MixtureRich && !none.CarbHeatCold && !none.EngineRunning
                && !none.FlapsTakeoff && !none.TrimTakeoff && !none.ThrottleFull && !none.YokePulled);
            Check(CockpitChecklist.Pose(1).BrakeSet);
            Check(CockpitChecklist.Pose(10).BrakeSet && CockpitChecklist.Pose(10).ThrottleFull);
            Check(!CockpitChecklist.Pose(11).BrakeSet);
            Check(CockpitChecklist.Pose(12).YokePulled);
        });

        Test("cockpit texts exist in both languages", () =>
        {
            Check(CockpitText.Keys.Count > 0);
            foreach (var key in CockpitText.Keys)
            {
                var tr = CockpitText.Get(PikoLanguage.Turkish, key);
                var en = CockpitText.Get(PikoLanguage.English, key);
                Check(!string.IsNullOrEmpty(tr) && !string.IsNullOrEmpty(en), key);
                if (key != "progress") Check(tr != en, key);
            }
            foreach (var language in new[] { PikoLanguage.Turkish, PikoLanguage.English })
            {
                for (var i = 0; i < CockpitChecklist.StepCount; i++)
                {
                    Check(!string.IsNullOrEmpty(CockpitText.Step(language, i)));
                    Check(CockpitText.Hint(language, i).StartsWith("Piko · "));
                }
                Check(CockpitChecklist.Controls.Count == 10);
                foreach (var control in CockpitChecklist.Controls) Check(!string.IsNullOrEmpty(CockpitText.ControlName(language, control)), control);
            }
            Check(CockpitText.Step(PikoLanguage.Turkish, 0) == "Park frenini çek");
            Check(CockpitText.Step(PikoLanguage.Turkish, 5) == "Motoru çalıştır: anahtarı START'a çevir");
            Check(CockpitText.Step(PikoLanguage.Turkish, 11) == "55 knot'ta lövyeyi çek");
            Reject(() => CockpitText.Get(PikoLanguage.English, "nope"));
        });
        Test("training names the clicked control and the next one", () =>
        {
            var (session, guide) = Guided(PikoLanguage.Turkish, false, 2);
            Check(!session.Execute(id, EquipmentAction.CarbHeatCold, out _));
            Check(guide.Feedback == "Bu karbüratör ısıtma. Sıradaki: yakıt seçici.", guide.Feedback);
            Check(guide.Mistakes == 1);
            Check(guide.MistakeSteps.SequenceEqual(new[] { 2 }));
        });
        Test("exam says only wrong control and hides help", () =>
        {
            var (session, guide) = Guided(PikoLanguage.Turkish, true, 2);
            Check(!session.Execute(id, EquipmentAction.CarbHeatCold, out _));
            Check(guide.Feedback == "Yanlış kumanda.", guide.Feedback);
            Check(guide.Hint == null);
            var late = Guided(PikoLanguage.Turkish, true, 11);
            late.session.SetAirspeed(id, CockpitChecklist.LateKnots);
            Check(late.guide.Nudge(late.session.Read(id)) == null);
            var training = Guided(PikoLanguage.Turkish, false, 2);
            Check(training.guide.Hint == CockpitText.Hint(PikoLanguage.Turkish, 2));
        });
        Test("an already used control is not a mistake", () =>
        {
            var (session, guide) = Guided(PikoLanguage.Turkish, false, 3);
            Check(!session.Execute(id, EquipmentAction.MasterOn, out _));
            Check(guide.Mistakes == 0 && guide.MistakeSteps.Count == 0);
            Check(guide.Feedback == "Bu zaten yapıldı. Sıradaki: karışım.", guide.Feedback);
            var exam = Guided(PikoLanguage.Turkish, true, 3);
            Check(!exam.session.Execute(id, EquipmentAction.MasterOn, out _));
            Check(exam.guide.Mistakes == 0 && exam.guide.Feedback == "");
        });
        Test("early and late pulls count", () =>
        {
            var (session, guide) = Guided(PikoLanguage.English, false, 11);
            session.SetAirspeed(id, 40);
            Check(!session.Execute(id, EquipmentAction.PullYoke, out _));
            Check(guide.Feedback == "Too early: wait for 55 knots.", guide.Feedback);
            Check(guide.Mistakes == 1);
            Check(guide.Nudge(session.Read(id)) == null);
            session.SetAirspeed(id, 70);
            Check(guide.Nudge(session.Read(id)) == "Pull now!");
            Check(session.Execute(id, EquipmentAction.PullYoke, out _));
            Check(guide.Mistakes == 2 && guide.Completed);
            Check(guide.MistakeSteps.SequenceEqual(new[] { 11, 11 }));
            Check(guide.Hint == null);
        });
        Test("exam passes with two mistakes and fails with three", () =>
        {
            var (session, guide) = Guided(PikoLanguage.English, true, 0);
            Check(guide.Passed);
            Check(!session.Execute(id, EquipmentAction.MixtureRich, out _));
            Check(!session.Execute(id, EquipmentAction.MixtureRich, out _));
            Check(guide.Mistakes == 2 && guide.Passed);
            Check(!session.Execute(id, EquipmentAction.MixtureRich, out _));
            Check(guide.Mistakes == 3 && !guide.Passed);
        });
        Test("restart clears mistakes", () =>
        {
            var (session, guide) = Guided(PikoLanguage.English, false, 3);
            Check(!session.Execute(id, EquipmentAction.CarbHeatCold, out _));
            Check(guide.Mistakes == 1 && guide.MistakeSteps.Count == 1);
            Check(session.Execute(id, EquipmentAction.Reset, out _));
            guide.Start(session.Read(id));
            Check(guide.Mistakes == 0 && guide.MistakeSteps.Count == 0 && guide.CurrentStep == 0);
        });
        Test("the cockpit guide never sends hints to Piko", () =>
        {
            foreach (var exam in new[] { false, true })
            {
                var (session, guide) = Guided(PikoLanguage.English, exam, 0);
                int raised = 0;
                guide.PikoHintChanged += _ => raised++;
                guide.PikoHintLikely += _ => raised++;
                Check(!session.Execute(id, EquipmentAction.MixtureRich, out _));
                Check(!session.Execute(id, EquipmentAction.MixtureRich, out _));
                Check(!session.Execute(id, EquipmentAction.MixtureRich, out _));
                Check(guide.Mistakes == 3);
                var late = Guided(PikoLanguage.English, exam, 11);
                late.guide.PikoHintChanged += _ => raised++;
                late.guide.PikoHintLikely += _ => raised++;
                late.session.SetAirspeed(id, 40);
                Check(!late.session.Execute(id, EquipmentAction.PullYoke, out _));
                Check(!late.session.Execute(id, EquipmentAction.PullYoke, out _));
                Check(late.guide.Mistakes == 2);
                Check(raised == 0, "exam=" + exam);
            }
        });
        Test("the guide titles are text in the chosen language", () =>
        {
            Check(new CockpitPracticeGuide(id, PikoLanguage.English, false).Title == "Takeoff training");
            Check(new CockpitPracticeGuide(id, PikoLanguage.Turkish, true).Title == "Kalkış sınavı");
            Check(new CockpitPracticeGuide(id, PikoLanguage.English, false).Goal == "12 steps · about 4 minutes");
        });
        Test("durations read as minutes and seconds", () =>
        {
            Check(CockpitText.Duration(0) == "0:00");
            Check(CockpitText.Duration(61.9) == "1:01");
            Check(CockpitText.Duration(600) == "10:00");
        });
        Test("the roll reaches 55 knots in about 10 seconds and holds 70", () =>
        {
            var k = TakeoffRoute.At(10, null).Knots;
            Check(k >= 54.9 && k <= 55.1, k.ToString());
            Check(TakeoffRoute.At(30, null).Knots == 70 && !TakeoffRoute.At(30, null).Airborne);
            Check(TakeoffRoute.At(30, null).AlongMetres > TakeoffRoute.At(20, null).AlongMetres);
        });
        Test("the aircraft lifts off two seconds after the pull", () =>
        {
            Check(!TakeoffRoute.At(11.9, 10).Airborne);
            var pitch = TakeoffRoute.At(11.9, 10).PitchDegrees;
            Check(pitch >= 7.9 && pitch <= 8.0, pitch.ToString());
            Check(TakeoffRoute.At(12.1, 10).Airborne);
        });
        Test("the route climbs to about 700 ft and turns from 270 to 180", () =>
        {
            const double p = 10;
            double Near(double v, double want) => Math.Abs(v - want);
            var end = TakeoffRoute.At(p + 2 + 60, p);
            Check(end.AltitudeFeet >= 650 && end.AltitudeFeet <= 720, end.AltitudeFeet.ToString());
            Check(Near(TakeoffRoute.At(p + 2 + 10, p).HeadingDegrees, 270) < 1e-9);
            Check(Near(TakeoffRoute.At(p + 2 + 45, p).HeadingDegrees, 180) <= 0.5);
            Check(Near(TakeoffRoute.At(p + 2 + 32.5, p).BankDegrees, -15) <= 0.5);
            Check(Near(TakeoffRoute.At(p + 2 + 50, p).BankDegrees, 0) <= 0.5);
            Check(Near(TakeoffRoute.At(p + 2 + 10, p).VerticalSpeedFpm, 700) < 1e-9);
            Check(end.RightMetres < -100, end.RightMetres.ToString());
        });
        Test("the flight ends after sixty seconds", () =>
        {
            Check(!TakeoffRoute.Finished(71.9, 10));
            Check(TakeoffRoute.Finished(72, 10));
            Check(!TakeoffRoute.Finished(500, null));
        });
        Test("dials match the painted scales", () =>
        {
            Check(CockpitDials.Airspeed(0) == 30);
            Check(CockpitDials.Airspeed(55) == 112.5);
            Check(CockpitDials.Tachometer(0) == 215);
            Check(Math.Abs(CockpitDials.Tachometer(2300) - 45.9) < 1e-6);
            Check(CockpitDials.VerticalSpeed(0) == 270);
            Check(CockpitDials.VerticalSpeed(700) == 333);
            Check(CockpitDials.AltimeterLong(250) == 90);
            Check(CockpitDials.AltimeterShort(2500) == 90);
            Check(CockpitDials.HeadingCard(270) == -270);
            Check(CockpitDials.TurnSymbol(-3.6) == -24);
            Check(CockpitDials.TurnSymbol(-9) == -25);
        });
        Test("readings follow the steps", () =>
        {
            Check(CockpitDials.Read(5, null).Rpm == 0);
            Check(CockpitDials.Read(6, null).Rpm == 1000);
            Check(CockpitDials.Read(10, null).Rpm == 2300);
            Check(CockpitDials.Read(0, null).HeadingDegrees == 270);
            Check(CockpitDials.Read(0, null).Knots == 0);
        });
        Test("a new bake with the cockpit names is recognized", () =>
        {
            var roots = new List<string>(CockpitRecognition.RequiredRoots) { "FuelSelector_plate" };
            Check(CockpitRecognition.Recognize(roots, new string[0]));
            Check(CockpitRecognition.Recognize(CockpitRecognition.RequiredRoots, new[] { "Airspeed_needle0" }));
        });
        Test("an old bake is not recognized", () =>
        {
            var roots = new List<string>(CockpitRecognition.RequiredRoots) { "Airfield", "HorizonHaze_far.001" };
            Check(!CockpitRecognition.Recognize(roots, new string[0]));
        });
        Test("a missing name is not recognized", () =>
        {
            var roots = CockpitRecognition.RequiredRoots.Where(r => r != "TrimWheel").Concat(new[] { "FuelSelector_plate" });
            Check(!CockpitRecognition.Recognize(roots, new string[0]));
        });
        Test("endings alone do not count", () =>
        {
            Check(!CockpitRecognition.IsFixedPart("_plate"));
            Check(!CockpitRecognition.IsNeedle("needle0"));
            Check(CockpitRecognition.IsNeedle("Altimeter_needle12"));
        });
        Test("fixed parts belong to their control", () =>
        {
            Check(CockpitRecognition.ControlOfPart("FuelSelector_plate") == "FuelSelector");
            Check(CockpitRecognition.ControlOfPart("Yoke_Left_boot") == "Yoke_Left");
            Check(CockpitRecognition.ControlOfPart("Yoke_Right_boot") == "Yoke_Left");
            Check(CockpitRecognition.ControlOfPart("Panel_plate") == null);
        });
        Test("dial kinds come from gauge names", () =>
        {
            Check(CockpitDialFaces.TryKind("Airspeed", out var kind) && kind == DialKind.Airspeed);
            Check(CockpitDialFaces.TryKind("VOR2", out kind) && kind == DialKind.Vor);
            Check(CockpitDialFaces.TryKind("FuelQty_Left", out kind) && kind == DialKind.Fuel);
            Check(!CockpitDialFaces.TryKind("Hobbs", out _));
            Check(CockpitDialFaces.GaugeOfNode("Airspeed_face.001", out var card) == "Airspeed" && !card);
            Check(CockpitDialFaces.GaugeOfNode("Heading_card", out card) == "Heading" && card);
            Check(CockpitDialFaces.GaugeOfNode("Airspeed_needle0", out _) == null);
        });
        Test("the airspeed face has a tick at 55 knots", () =>
        {
            var face = CockpitDialFaces.Describe(DialKind.Airspeed);
            Check(face.Ticks.Any(t => Math.Abs(t.Angle - CockpitDials.Airspeed(55)) < 1e-6));
            var fifty = face.Texts.Single(t => t.Text == "50");
            var sixty = face.Texts.Single(t => t.Text == "60");
            Check(Math.Abs(fifty.Angle - CockpitDials.Airspeed(50)) < 1e-6);
            Check(Math.Abs(sixty.Angle - CockpitDials.Airspeed(60)) < 1e-6);
            Check(face.Texts.Any(t => t.Text == "AIRSPEED") && face.Texts.Any(t => t.Text == "KNOTS"));
            Check(face.Arcs.Any(a => a.Color.G > .7 && Math.Abs(a.From - CockpitDials.Airspeed(48)) < 1e-6 && Math.Abs(a.To - CockpitDials.Airspeed(129)) < 1e-6));
            Check(face.Ticks.Any(t => t.Color.R > .8 && t.Color.G < .2 && Math.Abs(t.Angle - CockpitDials.Airspeed(163)) < 1e-6));
        });
        Test("the airspeed numerals are 40 to 100 by 10, then 120 to 200 by 20", () =>
        {
            var expected = new List<string>();
            for (int kt = 40; kt <= 100; kt += 10) expected.Add(kt.ToString());
            for (int kt = 120; kt <= 200; kt += 20) expected.Add(kt.ToString());
            var numerals = CockpitDialFaces.Describe(DialKind.Airspeed).Texts.Where(t => char.IsDigit(t.Text[0])).Select(t => t.Text).ToList();
            Check(numerals.SequenceEqual(expected), string.Join(" ", numerals));
        });
        Test("the heading card reads N 3 6 E 12 15 S 21 24 W 30 33", () =>
        {
            var texts = CockpitDialFaces.Describe(DialKind.Heading).Texts.Where(t => t.Text.Length <= 2).ToList();
            Check(string.Join(" ", texts.Select(t => t.Text)) == "N 3 6 E 12 15 S 21 24 W 30 33");
            for (int i = 0; i < texts.Count; i++) Check(Math.Abs(texts[i].Angle - i * 30) < 1e-6 && texts[i].Turned, texts[i].Text);
        });
        Test("the tachometer is green from 2100 to 2700 and red at 2700", () =>
        {
            var face = CockpitDialFaces.Describe(DialKind.Tachometer);
            Check(face.Arcs.Any(a => a.Color.G > .7 && Math.Abs(a.From - CockpitDials.Tachometer(2100)) < 1e-6 && Math.Abs(a.To - CockpitDials.Tachometer(2700)) < 1e-6));
            Check(face.Ticks.Any(t => t.Color.R > .8 && t.Color.G < .2 && Math.Abs(t.Angle - CockpitDials.Tachometer(2700)) < 1e-6));
            Check(face.Texts.Any(t => t.Text == "35" && Math.Abs(t.Angle - CockpitDials.Tachometer(3500)) < 1e-6));
        });
        Test("vertical speed reads 0 at nine o'clock and 20 at three", () =>
        {
            var face = CockpitDialFaces.Describe(DialKind.VerticalSpeed);
            Check(Math.Abs(face.Texts.Single(t => t.Text == "0").Angle - 270) < 1e-6);
            Check(Math.Abs(face.Texts.Single(t => t.Text == "20").Angle - 90) < 1e-6);
            Check(face.Texts.Count(t => t.Text == "10") == 2);
        });
        Test("upright texts on a dial clear each other", () =>
        {
            // A text box: a digit or capital is about 0.72 of the cap height wide, the text as high as its size.
            foreach (DialKind kind in Enum.GetValues(typeof(DialKind)))
            {
                var texts = CockpitDialFaces.Describe(kind).Texts.Where(t => !t.Turned).ToList();
                (double x, double y, double w, double h) Box(DialText t) =>
                    (t.Radius * Math.Sin(t.Angle * Math.PI / 180), t.Radius * Math.Cos(t.Angle * Math.PI / 180), t.Text.Length * t.Size * .72, t.Size);
                for (int i = 0; i < texts.Count; i++)
                    for (int j = i + 1; j < texts.Count; j++)
                    {
                        var a = Box(texts[i]); var b = Box(texts[j]);
                        bool apart = Math.Abs(a.x - b.x) >= (a.w + b.w) / 2 || Math.Abs(a.y - b.y) >= (a.h + b.h) / 2;
                        Check(apart, kind + ": \"" + texts[i].Text + "\" and \"" + texts[j].Text + "\" touch");
                    }
            }
        });
        Test("every dial kind has a face", () =>
        {
            foreach (DialKind kind in Enum.GetValues(typeof(DialKind)))
            {
                var face = CockpitDialFaces.Describe(kind);
                Check(face.Fills.Count > 0 && (face.Ticks.Count + face.Arcs.Count + face.Texts.Count) > 0, kind.ToString());
            }
        });
    }

    static (EquipmentSession session, CockpitPracticeGuide guide) Guided(PikoLanguage language, bool exam, int steps)
    {
        var session = Cockpit();
        var guide = new CockpitPracticeGuide(CockpitChecklist.EquipmentId, language, exam);
        foreach (var step in CockpitChecklist.Steps.Take(steps)) session.Execute(CockpitChecklist.EquipmentId, step.Action, out _);
        session.Performed += e => guide.Observe(e, 0);
        session.Rejected += guide.Reject;
        guide.Start(session.Read(CockpitChecklist.EquipmentId));
        return (session, guide);
    }
}
