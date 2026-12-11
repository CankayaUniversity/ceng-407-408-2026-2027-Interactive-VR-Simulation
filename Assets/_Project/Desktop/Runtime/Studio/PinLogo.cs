using UnityEngine;
using UnityEngine.UIElements;

namespace WorkplaceStudio.Desktop
{
    // The Studio mark: an amber ring with a dot in the middle. It is also the symbol of a training point.
    public sealed class PinLogo : VisualElement
    {
        Color colour = StudioTheme.Amber;

        public PinLogo(float size)
        {
            AddToClassList("pin-logo");
            style.width = size; style.height = size; style.flexShrink = 0;
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        public Color Colour
        {
            get => colour;
            set { colour = value; MarkDirtyRepaint(); }
        }

        void Draw(MeshGenerationContext context)
        {
            float size = Mathf.Min(contentRect.width, contentRect.height);
            if (size <= 0) return;
            var painter = context.painter2D; var centre = contentRect.center;
            float ring = size * .14f;
            painter.strokeColor = colour; painter.lineWidth = ring;
            painter.BeginPath(); painter.Arc(centre, size / 2 - ring / 2, Angle.Degrees(0), Angle.Degrees(360), ArcDirection.Clockwise); painter.Stroke();
            painter.fillColor = colour;
            painter.BeginPath(); painter.Arc(centre, size * .18f, Angle.Degrees(0), Angle.Degrees(360), ArcDirection.Clockwise); painter.Fill(FillRule.NonZero);
        }
    }

    // The settings gear of the top bar: a ring with eight teeth. It turns 60° on hover (Studio.uss).
    public sealed class GearIcon : VisualElement
    {
        public GearIcon(float size)
        {
            AddToClassList("gear-icon");
            style.width = size; style.height = size; style.flexShrink = 0;
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        void Draw(MeshGenerationContext context)
        {
            float size = Mathf.Min(contentRect.width, contentRect.height);
            if (size <= 0) return;
            var painter = context.painter2D; var centre = contentRect.center; float radius = size / 2;
            var colour = resolvedStyle.color;
            painter.strokeColor = colour; painter.lineCap = LineCap.Butt;
            painter.lineWidth = size * .17f;
            for (int i = 0; i < 8; i++)
            {
                float angle = i * Mathf.PI / 4; var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                painter.BeginPath(); painter.MoveTo(centre + direction * radius * .62f); painter.LineTo(centre + direction * radius * .98f); painter.Stroke();
            }
            painter.lineWidth = size * .15f;
            painter.BeginPath(); painter.Arc(centre, radius * .55f, Angle.Degrees(0), Angle.Degrees(360), ArcDirection.Clockwise); painter.Stroke();
        }
    }
}
