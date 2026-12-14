using System;

namespace WorkplaceStudio.Core
{
    public readonly struct TakeoffSample
    {
        public double Knots { get; }
        public double AltitudeFeet { get; }
        public double VerticalSpeedFpm { get; }
        public double PitchDegrees { get; }
        public double BankDegrees { get; }
        public double HeadingDegrees { get; }
        public double TurnRate { get; }
        public double AlongMetres { get; }
        public double RightMetres { get; }
        public double HeightMetres { get; }
        public bool Airborne { get; }
        public double FlightSeconds { get; }

        public TakeoffSample(double knots, double altitudeFeet, double verticalSpeedFpm, double pitchDegrees,
            double bankDegrees, double headingDegrees, double turnRate, double alongMetres, double rightMetres,
            double heightMetres, bool airborne, double flightSeconds)
        {
            Knots = knots; AltitudeFeet = altitudeFeet; VerticalSpeedFpm = verticalSpeedFpm;
            PitchDegrees = pitchDegrees; BankDegrees = bankDegrees; HeadingDegrees = headingDegrees;
            TurnRate = turnRate; AlongMetres = alongMetres; RightMetres = rightMetres; HeightMetres = heightMetres;
            Airborne = airborne; FlightSeconds = flightSeconds;
        }
    }

    // The takeoff run and the flight after it as a pure function of time (no physics).
    public static class TakeoffRoute
    {
        public const double Acceleration = 5.5, RunwayHeading = 270, ClimbFpm = 700, TurnBank = 15,
            FlightLength = 60, RotationSeconds = 2, ClimbPitch = 8, MaxKnots = 70;
        const double MetresPerKnotSecond = 0.514444, MetresPerFoot = 0.3048, Step = 0.05;
        const double TurnStart = 20, TurnLength = 25, LiftBlend = 3;

        // sinceRelease: seconds since the brake was released; pullAt: seconds after release when the yoke was pulled.
        // A negative sinceRelease counts as 0; a pullAt later than sinceRelease means "not pulled yet".
        public static TakeoffSample At(double sinceRelease, double? pullAt)
        {
            var t = Math.Max(0, sinceRelease);
            if (!pullAt.HasValue || t < pullAt.Value)
                return Ground(t, 0);
            var p = pullAt.Value;
            var r = t - p;
            if (r < RotationSeconds)
                return Ground(t, ClimbPitch * Smooth(r / RotationSeconds));
            return Flight(p, t - p - RotationSeconds);
        }

        public static bool Finished(double sinceRelease, double? pullAt) =>
            pullAt.HasValue && At(sinceRelease, pullAt).FlightSeconds >= FlightLength;

        static TakeoffSample Ground(double t, double pitch) =>
            new TakeoffSample(RollKnots(t), 0, 0, pitch, 0, RunwayHeading, 0, RollAlong(t), 0, 0, false, -1);

        static TakeoffSample Flight(double pull, double tau)
        {
            var liftTime = pull + RotationSeconds;
            var vLo = RollKnots(liftTime);
            var u = Math.Min(1, tau / LiftBlend);
            var s = Smooth(u);
            var knots = vLo + (MaxKnots - vLo) * s;
            var vs = ClimbFpm * s;
            var feet = tau < LiftBlend
                ? ClimbFpm / 60 * LiftBlend * (u * u * u - u * u * u * u / 2)
                : ClimbFpm / 60 * (tau - 1.5);
            var turn = Turn(tau);
            var along = RollAlong(liftTime);
            var right = 0.0;
            for (var x = 0.0; x < tau;)
            {
                var dt = Math.Min(Step, tau - x);
                var offset = (Heading(x) - RunwayHeading) * Math.PI / 180;
                var speed = FlightKnots(vLo, x) * MetresPerKnotSecond * dt;
                along += speed * Math.Cos(offset);
                right += speed * Math.Sin(offset);
                x += dt;
            }
            return new TakeoffSample(knots, feet, vs, ClimbPitch, -TurnBank * turn.rate / 1.5, Heading(tau),
                -90 * turn.rate / TurnLength, along, right, feet * MetresPerFoot, true, tau);
        }

        static double FlightKnots(double vLo, double tau) => vLo + (MaxKnots - vLo) * Smooth(Math.Min(1, tau / LiftBlend));
        static double Heading(double tau) => RunwayHeading - 90 * Smooth(Turn(tau).w);
        static (double w, double rate) Turn(double tau)
        {
            var w = Math.Max(0, Math.Min(1, (tau - TurnStart) / TurnLength));
            return (w, Slope(w));
        }

        static double RollKnots(double t) => Math.Min(MaxKnots, Acceleration * t);
        static double RollAlong(double t)
        {
            var full = MaxKnots / Acceleration;
            var body = Math.Min(t, full);
            var metres = Acceleration / 2 * body * body;
            if (t > full) metres += MaxKnots * (t - full);
            return metres * MetresPerKnotSecond;
        }

        static double Smooth(double x) => x <= 0 ? 0 : x >= 1 ? 1 : 3 * x * x - 2 * x * x * x;
        static double Slope(double x) => x <= 0 || x >= 1 ? 0 : 6 * x * (1 - x);
    }
}
