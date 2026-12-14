using System;
using System.Collections.Generic;
using System.Globalization;

namespace WorkplaceStudio.Core
{
    public enum DialKind { Airspeed, Altimeter, VerticalSpeed, Tachometer, Heading, Attitude, TurnCoordinator, Vor, Adf, Clock, Suction, Ammeter, Fuel }

    // Red, green and blue from 0 to 1.
    public readonly struct DialColor
    {
        public double R { get; }
        public double G { get; }
        public double B { get; }
        public DialColor(double r, double g, double b) { R = r; G = g; B = b; }
        public DialColor Scaled(double factor) => new DialColor(R * factor, G * factor, B * factor);

        public static readonly DialColor White = new DialColor(.93, .93, .90);
        public static readonly DialColor Green = new DialColor(.10, .75, .20);
        public static readonly DialColor Yellow = new DialColor(.95, .80, .10);
        public static readonly DialColor Red = new DialColor(.90, .10, .08);
        public static readonly DialColor Sky = new DialColor(.22, .52, .88);
        public static readonly DialColor Ground = new DialColor(.50, .30, .12);
        public static readonly DialColor Face = new DialColor(.035, .035, .035);
        public static readonly DialColor Outside = new DialColor(.02, .02, .02);
        public static readonly DialColor Ink = new DialColor(.08, .10, .08);
    }

    // A mark across the dial: Angle in degrees clockwise from 12 o'clock, Inner and Outer radii and Width as shares of the
    // face radius.
    public sealed class DialTick
    {
        public double Angle { get; }
        public double Inner { get; }
        public double Outer { get; }
        public double Width { get; }
        public DialColor Color { get; }
        public DialTick(double angle, double inner, double outer, double width, DialColor color)
        { Angle = angle; Inner = inner; Outer = outer; Width = width; Color = color; }
    }

    // A band of the ring between two radii, clockwise from From to To (degrees).
    public sealed class DialArc
    {
        public double From { get; }
        public double To { get; }
        public double Inner { get; }
        public double Outer { get; }
        public DialColor Color { get; }
        public DialArc(double from, double to, double inner, double outer, DialColor color)
        { From = from; To = to; Inner = inner; Outer = outer; Color = color; }
    }

    // Text centred at a point given by angle and radius; Size is the height of a capital as a share of the face radius.
    // Turned: the top of the text points outward (the heading card); otherwise it stands upright.
    public sealed class DialText
    {
        public string Text { get; }
        public double Angle { get; }
        public double Radius { get; }
        public double Size { get; }
        public bool Turned { get; }
        public DialColor Color { get; }
        public DialText(string text, double angle, double radius, double size, bool turned, DialColor? color = null)
        { Text = text; Angle = angle; Radius = radius; Size = size; Turned = turned; Color = color ?? DialColor.White; }
    }

    public enum DialFillShape
    {
        // (X, Y) the centre, A the radius.
        Disc,
        // The part of the disc on or above the line y = Y.
        DiscAbove,
        // The part of the disc below the line y = Y.
        DiscBelow,
        // (X, Y) the centre, A and B the half width and half height.
        Box,
    }

    // A flat shape in face coordinates: the centre is (0, 0), the edge of the face 1, y up.
    public sealed class DialFill
    {
        public DialFillShape Shape { get; }
        public double X { get; }
        public double Y { get; }
        public double A { get; }
        public double B { get; }
        public DialColor Color { get; }
        // Painted after the marks (a ball over its arc) instead of before them.
        public bool OnTop { get; }
        public DialFill(DialFillShape shape, double x, double y, double a, double b, DialColor color, bool onTop = false)
        { Shape = shape; X = x; Y = y; A = a; B = b; Color = color; OnTop = onTop; }
    }

    // The recipe of one dial face. Angles are the needle formulas of CockpitDials, so a needle stands on its own mark.
    public sealed class DialFace
    {
        public List<DialTick> TickList { get; } = new List<DialTick>();
        public List<DialArc> ArcList { get; } = new List<DialArc>();
        public List<DialText> TextList { get; } = new List<DialText>();
        public List<DialFill> FillList { get; } = new List<DialFill>();
        public IReadOnlyList<DialTick> Ticks => TickList;
        public IReadOnlyList<DialArc> Arcs => ArcList;
        public IReadOnlyList<DialText> Texts => TextList;
        public IReadOnlyList<DialFill> Fills => FillList;
    }

    public static class CockpitDialFaces
    {
        // The dial kind of a gauge name; false for a gauge Studio does not draw.
        public static bool TryKind(string gauge, out DialKind kind)
        {
            switch (gauge)
            {
                case "Airspeed": kind = DialKind.Airspeed; return true;
                case "Altimeter": kind = DialKind.Altimeter; return true;
                case "VerticalSpeed": kind = DialKind.VerticalSpeed; return true;
                case "Tachometer": kind = DialKind.Tachometer; return true;
                case "Heading": kind = DialKind.Heading; return true;
                case "Attitude": kind = DialKind.Attitude; return true;
                case "TurnCoordinator": kind = DialKind.TurnCoordinator; return true;
                case "VOR1": case "VOR2": kind = DialKind.Vor; return true;
                case "ADF": kind = DialKind.Adf; return true;
                case "Clock": kind = DialKind.Clock; return true;
                case "Suction": kind = DialKind.Suction; return true;
                case "Ammeter": kind = DialKind.Ammeter; return true;
                case "FuelQty_Left": case "FuelQty_Right": kind = DialKind.Fuel; return true;
                default: kind = default; return false;
            }
        }

        // The gauge a face or card node belongs to: "Airspeed_face.001" is "Airspeed" (a Blender suffix ".001" does not
        // count), "Heading_card" is "Heading"; null for any other name.
        public static string GaugeOfNode(string node, out bool card)
        {
            card = false;
            if (string.IsNullOrEmpty(node)) return null;
            var name = node;
            int dot = name.LastIndexOf('.');
            if (dot > 0 && dot < name.Length - 1)
            {
                bool digits = true;
                for (int i = dot + 1; i < name.Length; i++) if (name[i] < '0' || name[i] > '9') digits = false;
                if (digits) name = name.Substring(0, dot);
            }
            if (name.EndsWith("_face", StringComparison.Ordinal)) return name.Substring(0, name.Length - 5);
            if (name.EndsWith("_card", StringComparison.Ordinal)) { card = true; return name.Substring(0, name.Length - 5); }
            return null;
        }

        public static DialFace Describe(DialKind kind)
        {
            var face = new DialFace();
            // The outside of the circle, then the face itself.
            face.FillList.Add(new DialFill(DialFillShape.Box, 0, 0, 1, 1, DialColor.Outside));
            if (kind != DialKind.Attitude && kind != DialKind.Fuel)
                face.FillList.Add(new DialFill(DialFillShape.Disc, 0, 0, .995, 0, DialColor.Face));
            switch (kind)
            {
                case DialKind.Airspeed: Airspeed(face); break;
                case DialKind.Altimeter: Altimeter(face); break;
                case DialKind.VerticalSpeed: VerticalSpeed(face); break;
                case DialKind.Tachometer: Tachometer(face); break;
                case DialKind.Heading: Rose(face, .93, true); break;
                case DialKind.Attitude: Attitude(face); break;
                case DialKind.TurnCoordinator: TurnCoordinator(face); break;
                case DialKind.Vor: Vor(face); break;
                case DialKind.Adf: Adf(face); break;
                case DialKind.Clock: Clock(face); break;
                case DialKind.Suction: Small(face, "SUCTION"); break;
                case DialKind.Ammeter: Small(face, "AMPS"); break;
                case DialKind.Fuel: Fuel(face); break;
            }
            return face;
        }

        static string Number(double value) => value.ToString("0", CultureInfo.InvariantCulture);

        static void Tick(DialFace face, double angle, double inner, double outer, double width, DialColor? color = null) =>
            face.TickList.Add(new DialTick(angle, inner, outer, width, color ?? DialColor.White));

        static void Text(DialFace face, string text, double angle, double radius, double size, bool turned = false, DialColor? color = null) =>
            face.TextList.Add(new DialText(text, angle, radius, size, turned, color));

        static void Airspeed(DialFace face)
        {
            face.ArcList.Add(new DialArc(CockpitDials.Airspeed(40), CockpitDials.Airspeed(85), .62, .72, DialColor.White));
            face.ArcList.Add(new DialArc(CockpitDials.Airspeed(48), CockpitDials.Airspeed(129), .72, .82, DialColor.Green));
            face.ArcList.Add(new DialArc(CockpitDials.Airspeed(129), CockpitDials.Airspeed(163), .72, .82, DialColor.Yellow));
            Tick(face, CockpitDials.Airspeed(163), .62, .93, .026, DialColor.Red);
            for (int kt = 40; kt <= 200; kt += 5)
            {
                if (kt % 10 == 0) Tick(face, CockpitDials.Airspeed(kt), .80, .93, .022);
                else Tick(face, CockpitDials.Airspeed(kt), .86, .93, .014);
            }
            for (int kt = 40; kt <= 100; kt += 10) Text(face, Number(kt), CockpitDials.Airspeed(kt), .54, .082);
            for (int kt = 120; kt <= 200; kt += 20) Text(face, Number(kt), CockpitDials.Airspeed(kt), .54, .082);
            Text(face, "AIRSPEED", 0, .32, .055);
            Text(face, "KNOTS", 0, .22, .055);
        }

        static void Altimeter(DialFace face)
        {
            for (int i = 0; i < 50; i++)
            {
                if (i % 5 == 0) Tick(face, i * 7.2, .78, .93, .026);
                else Tick(face, i * 7.2, .86, .93, .014);
            }
            for (int k = 0; k < 10; k++) Text(face, Number(k), k * 36, .62, .14);
            face.FillList.Add(new DialFill(DialFillShape.Box, .54, 0, .12, .08, new DialColor(.75, .75, .75)));
            Text(face, "ALT", 0, .30, .07);
            Text(face, "100 FEET", 180, .30, .07);
        }

        static double VsAngle(int hundreds) => Math.Abs(hundreds) >= 20 ? 90 : CockpitDials.VerticalSpeed(hundreds * 100);

        static void VerticalSpeed(DialFace face)
        {
            for (int n = -19; n <= 20; n++)
            {
                if (n % 5 == 0) Tick(face, VsAngle(n), .80, .93, .024);
                else Tick(face, VsAngle(n), .87, .93, .012);
            }
            Text(face, "0", CockpitDials.VerticalSpeed(0), .62, .12);
            foreach (var n in new[] { 5, 10, 15 })
            {
                Text(face, Number(n), CockpitDials.VerticalSpeed(n * 100), .62, .12);
                Text(face, Number(n), CockpitDials.VerticalSpeed(-n * 100), .62, .12);
            }
            Text(face, "20", 90, .62, .12);
            Text(face, "VERTICAL SPEED", 76, .27, .046);
            Text(face, "100 FT/MIN", 104, .27, .046);
        }

        static void Tachometer(DialFace face)
        {
            face.ArcList.Add(new DialArc(CockpitDials.Tachometer(2100), CockpitDials.Tachometer(2700), .74, .84, DialColor.Green));
            Tick(face, CockpitDials.Tachometer(2700), .66, .93, .026, DialColor.Red);
            for (int rpm = 0; rpm <= 3500; rpm += 100)
            {
                if (rpm % 500 == 0) Tick(face, CockpitDials.Tachometer(rpm), .80, .93, .022);
                else Tick(face, CockpitDials.Tachometer(rpm), .87, .93, .012);
            }
            for (int v = 0; v <= 35; v += 5) Text(face, Number(v), CockpitDials.Tachometer(v * 100), .58, .12);
            Text(face, "RPM", 0, .30, .07);
            Text(face, "x100", 180, .30, .07);
        }

        // The compass rose of the heading card, the VOR and the ADF.
        static void Rose(DialFace face, double outer, bool lettered)
        {
            for (int a = 0; a < 360; a += 5)
            {
                if (a % 10 == 0) Tick(face, a, outer - .15, outer, .028);
                else Tick(face, a, outer - .08, outer, .016);
            }
            if (!lettered) return;
            var marks = new[] { "N", "3", "6", "E", "12", "15", "S", "21", "24", "W", "30", "33" };
            for (int i = 0; i < marks.Length; i++) Text(face, marks[i], i * 30, .62, .15, turned: true);
        }

        static void Pointer(DialFace face) =>
            face.FillList.Add(new DialFill(DialFillShape.Box, 0, .635, .05, .085, DialColor.White));

        static void Adf(DialFace face)
        {
            Rose(face, .93, false);
            for (int a = 0; a < 360; a += 30) face.FillList.Add(new DialFill(DialFillShape.Disc, .66 * Math.Sin(a * Math.PI / 180), .66 * Math.Cos(a * Math.PI / 180), .04, 0, DialColor.White));
            Pointer(face);
            Text(face, "ADF", 180, .35, .08);
        }

        static void Vor(DialFace face)
        {
            Rose(face, .95, false);
            for (int a = 0; a < 360; a += 30) face.FillList.Add(new DialFill(DialFillShape.Disc, .68 * Math.Sin(a * Math.PI / 180), .68 * Math.Cos(a * Math.PI / 180), .04, 0, DialColor.White));
            foreach (var x in new[] { -.3, -.15, .15, .3 }) face.FillList.Add(new DialFill(DialFillShape.Disc, x, 0, .03, 0, DialColor.White));
            face.FillList.Add(new DialFill(DialFillShape.Box, 0, -.36, .1, .06, new DialColor(.6, .6, .6)));
            Pointer(face);
            Text(face, "VOR", 180, .55, .08);
        }

        static void Attitude(DialFace face)
        {
            face.FillList.Add(new DialFill(DialFillShape.DiscAbove, 0, 0, 1, 0, DialColor.Sky.Scaled(.8)));
            face.FillList.Add(new DialFill(DialFillShape.DiscBelow, 0, 0, 1, 0, DialColor.Ground.Scaled(.6)));
            face.FillList.Add(new DialFill(DialFillShape.DiscAbove, 0, 0, .72, 0, DialColor.Sky));
            face.FillList.Add(new DialFill(DialFillShape.DiscBelow, 0, 0, .72, 0, DialColor.Ground));
            face.FillList.Add(new DialFill(DialFillShape.Box, 0, 0, .72, .018, DialColor.White));
            foreach (var (k, half) in new[] { (1, .12), (2, .22), (-1, .12), (-2, .22) })
                face.FillList.Add(new DialFill(DialFillShape.Box, 0, k * .15, half, .012, DialColor.White));
            foreach (var a in new[] { 10, 20, 30, 330, 340, 350 }) Tick(face, a, .78, .90, .03);
            foreach (var a in new[] { 60, 300, 45, 315 }) Tick(face, a, .74, .95, .04);
            face.FillList.Add(new DialFill(DialFillShape.Box, 0, .855, .05, .095, DialColor.White));
        }

        static void TurnCoordinator(DialFace face)
        {
            foreach (var a in new[] { 90, 270, 110, 250 }) Tick(face, a, .70, .92, .05);
            face.ArcList.Add(new DialArc(140, 220, .50, .63, new DialColor(.78, .78, .74)));
            face.FillList.Add(new DialFill(DialFillShape.Box, 0, -.565, .012, .085, new DialColor(.1, .1, .1), onTop: true));
            face.FillList.Add(new DialFill(DialFillShape.Disc, 0, -.565, .06, 0, new DialColor(.02, .02, .02), onTop: true));
            face.FillList.Add(new DialFill(DialFillShape.Box, 0, -.3, .3, .04, DialColor.White.Scaled(.6)));
            Text(face, "L", 270, .55, .1);
            Text(face, "R", 90, .55, .1);
            Text(face, "2 MIN", 0, .42, .07);
        }

        static void Clock(DialFace face)
        {
            // Above the middle, where the hub of the model does not cover it.
            face.FillList.Add(new DialFill(DialFillShape.Box, 0, .36, .6, .21, new DialColor(.55, .60, .50)));
            Text(face, "12:34", 0, .36, .24, false, DialColor.Ink);
            for (int a = 0; a < 360; a += 30) Tick(face, a, .84, .95, .04);
        }

        static void Small(DialFace face, string label)
        {
            face.ArcList.Add(new DialArc(300, 60, .70, .86, DialColor.Green));
            face.ArcList.Add(new DialArc(225, 240, .70, .86, DialColor.Red));
            face.ArcList.Add(new DialArc(120, 135, .70, .86, DialColor.Red));
            for (int a = 225; a <= 135 + 360; a += 45) Tick(face, a % 360, .70, .93, .05);
            face.FillList.Add(new DialFill(DialFillShape.Box, 0, -.45, .3, .05, DialColor.White.Scaled(.7)));
            Text(face, label, 180, .26, .075);
        }

        static void Fuel(DialFace face)
        {
            face.FillList.Add(new DialFill(DialFillShape.Disc, 0, 0, .995, 0, new DialColor(.06, .06, .06)));
            face.ArcList.Add(new DialArc(0, 360, .93, 1.0, DialColor.White.Scaled(.6)));
            face.FillList.Add(new DialFill(DialFillShape.Box, 0, .78, .22, .08, DialColor.White));
            face.FillList.Add(new DialFill(DialFillShape.Box, 0, -.73, .15, .07, DialColor.Red));
            Text(face, "1/2", 0, .45, .1);
            Text(face, "E", 270, .62, .12);
            Text(face, "F", 90, .62, .12);
            Text(face, "FUEL", 180, .28, .08);
        }
    }
}
