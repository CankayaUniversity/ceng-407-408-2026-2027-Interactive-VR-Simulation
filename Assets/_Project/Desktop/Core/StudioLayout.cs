using System.Collections.Generic;
using System.Linq;

namespace WorkplaceStudio.Core
{
    // Screen geometry in UI pixels: (0,0) is the top left.
    public readonly struct ScreenPoint
    {
        public readonly float X, Y;
        public ScreenPoint(float x, float y) { X = x; Y = y; }
    }

    public readonly struct ScreenSize
    {
        public readonly float Width, Height;
        public ScreenSize(float width, float height) { Width = width; Height = height; }
    }

    public readonly struct ScreenRect
    {
        public readonly float X, Y, Width, Height;
        public ScreenRect(float x, float y, float width, float height) { X = x; Y = y; Width = width; Height = height; }
        public float Right => X + Width;
        public float Bottom => Y + Height;
        public bool Intersects(ScreenRect other) => X < other.Right && other.X < Right && Y < other.Bottom && other.Y < Bottom;
        public bool Contains(ScreenRect other) => other.X >= X && other.Y >= Y && other.Right <= Right && other.Bottom <= Bottom;
    }

    public enum CardKind { Card, LabelOnly }

    public readonly struct CardSlot
    {
        public readonly CardKind Kind;
        public readonly ScreenRect Rect;
        public CardSlot(CardKind kind, ScreenRect rect) { Kind = kind; Rect = rect; }
    }

    // Where a point card goes: beside the point (right first, then left), vertically centred on it and shifted
    // only to stay on screen. If neither side fits without entering a keep-out zone, only a title label shows.
    public static class CardPlacement
    {
        public const float LabelWidth = 260, LabelHeight = 36;

        public static CardSlot Place(ScreenPoint point, ScreenSize card, ScreenRect screen, IReadOnlyList<ScreenRect> keepOut, float gap = 28)
        {
            var zones = keepOut ?? new ScreenRect[0];
            var y = Clamp(point.Y - card.Height / 2, screen.Y, screen.Bottom - card.Height);
            foreach (var x in new[] { point.X + gap, point.X - gap - card.Width })
            {
                var rect = new ScreenRect(x, y, card.Width, card.Height);
                if (screen.Contains(rect) && !zones.Any(zone => zone.Intersects(rect))) return new CardSlot(CardKind.Card, rect);
            }
            var label = new ScreenRect(Clamp(point.X - LabelWidth / 2, screen.X, screen.Right - LabelWidth),
                Clamp(point.Y - LabelHeight - 22, screen.Y, screen.Bottom - LabelHeight), LabelWidth, LabelHeight);
            return new CardSlot(CardKind.LabelOnly, label);
        }

        // A card whose point has no room beside it (or is off screen) docks at the top right. It ends `inset`
        // pixels above the first keep-out zone below it in its column (the control bar, Piko) and never grows
        // past its own height.
        public static ScreenRect Dock(ScreenSize card, ScreenRect screen, IReadOnlyList<ScreenRect> keepOut, float inset = 24)
        {
            float x = System.Math.Max(screen.X, screen.Right - inset - card.Width), y = screen.Y + inset;
            float bottom = screen.Bottom - inset;
            foreach (var zone in keepOut ?? new ScreenRect[0])
                if (zone.X < x + card.Width && zone.Right > x && zone.Y > y) bottom = System.Math.Min(bottom, zone.Y - inset);
            return new ScreenRect(x, y, card.Width, System.Math.Max(0, System.Math.Min(card.Height, bottom - y)));
        }

        static float Clamp(float value, float min, float max) => max < min ? min : value < min ? min : value > max ? max : value;
    }

    // The curtain between the live scene and the home text (spec: legibility rule A). x from the left, y from the top.
    public static class CurtainShade
    {
        static readonly float[][] Left = { new[] { 0f, .93f }, new[] { .34f, .80f }, new[] { .56f, .25f }, new[] { .70f, 0f } };
        static readonly float[][] Bottom = { new[] { 0f, .98f }, new[] { .26f, .82f }, new[] { .50f, 0f } };
        static readonly float[][] Top = { new[] { 0f, .70f }, new[] { .14f, 0f } };

        public static float Alpha(float x, float y)
        {
            var left = Curve(Left, x); var bottom = Curve(Bottom, 1 - y); var top = Curve(Top, y);
            return 1 - (1 - left) * (1 - bottom) * (1 - top);
        }

        static float Curve(float[][] points, float at)
        {
            if (at <= points[0][0]) return points[0][1];
            for (int i = 1; i < points.Length; i++)
                if (at <= points[i][0])
                {
                    var t = (at - points[i - 1][0]) / (points[i][0] - points[i - 1][0]);
                    return points[i - 1][1] + (points[i][1] - points[i - 1][1]) * t;
                }
            return points[points.Length - 1][1];
        }
    }
}
