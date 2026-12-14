using System;

namespace WorkplaceStudio.Core
{
    public readonly struct CockpitReadings
    {
        public double Knots { get; }
        public double AltitudeFeet { get; }
        public double VerticalSpeedFpm { get; }
        public double HeadingDegrees { get; }
        public double BankDegrees { get; }
        public double TurnRate { get; }
        public double Rpm { get; }

        public CockpitReadings(double knots, double altitudeFeet, double verticalSpeedFpm, double headingDegrees,
            double bankDegrees, double turnRate, double rpm)
        {
            Knots = knots; AltitudeFeet = altitudeFeet; VerticalSpeedFpm = verticalSpeedFpm;
            HeadingDegrees = headingDegrees; BankDegrees = bankDegrees; TurnRate = turnRate; Rpm = rpm;
        }
    }

    // Needle and card angles in degrees clockwise as the pilot sees them.
    public static class CockpitDials
    {
        const int EngineStep = 6, ThrottleStep = 10;

        public static CockpitReadings Read(int completedSteps, TakeoffSample? sample)
        {
            var rpm = completedSteps >= ThrottleStep ? 2300 : completedSteps >= EngineStep ? 1000 : 0;
            if (!sample.HasValue) return new CockpitReadings(0, 0, 0, TakeoffRoute.RunwayHeading, 0, 0, rpm);
            var s = sample.Value;
            return new CockpitReadings(s.Knots, s.AltitudeFeet, s.VerticalSpeedFpm, s.HeadingDegrees, s.BankDegrees, s.TurnRate, rpm);
        }

        public static double Airspeed(double knots) => 30 + 1.5 * Math.Max(0, Math.Min(200, knots));
        public static double AltimeterLong(double feet) => Wrap(feet * 36 / 100);
        public static double AltimeterShort(double feet) => Wrap(feet * 36 / 1000);
        public static double VerticalSpeed(double fpm) => Wrap(270 + Math.Max(-1900, Math.Min(1900, fpm)) * 9 / 100);
        public static double Tachometer(double rpm) => Wrap(215 + 8.3 * rpm / 100);
        public static double HeadingCard(double heading) => -heading;
        public static double AttitudeCard(double bank) => -bank;
        public static double TurnSymbol(double turnRate) => Math.Max(-25, Math.Min(25, turnRate * 20 / 3));

        static double Wrap(double degrees) => ((degrees % 360) + 360) % 360;
    }
}
