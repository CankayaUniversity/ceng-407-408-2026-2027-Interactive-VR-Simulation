using UnityEngine;
using UnityEngine.UIElements;

namespace WorkplaceStudio.Desktop
{
    // The training point marker: an accent ring with a dot in the middle.
    public sealed class PinLogo : VisualElement
    {
        bool hasCustomColour;
        Color colour;

        public PinLogo(float size)
        {
            AddToClassList("pin-logo");
            style.width = size; style.height = size; style.flexShrink = 0;
            pickingMode = PickingMode.Ignore;
            RegisterCallback<AttachToPanelEvent>(_ => { StudioTheme.Changed += OnThemeChanged; if (!hasCustomColour) MarkDirtyRepaint(); });
            RegisterCallback<DetachFromPanelEvent>(_ => StudioTheme.Changed -= OnThemeChanged);
            generateVisualContent += Draw;
        }

        public Color Colour
        {
            get => hasCustomColour ? colour : StudioTheme.Accent;
            set { colour = value; hasCustomColour = true; MarkDirtyRepaint(); }
        }

        void OnThemeChanged() { if (!hasCustomColour) MarkDirtyRepaint(); }

        void Draw(MeshGenerationContext context)
        {
            float size = Mathf.Min(contentRect.width, contentRect.height);
            if (size <= 0) return;
            var active = Colour;
            var painter = context.painter2D; var centre = contentRect.center;
            float ring = size * .14f;
            painter.strokeColor = active; painter.lineWidth = ring;
            painter.BeginPath(); painter.Arc(centre, size / 2 - ring / 2, Angle.Degrees(0), Angle.Degrees(360), ArcDirection.Clockwise); painter.Stroke();
            painter.fillColor = active;
            painter.BeginPath(); painter.Arc(centre, size * .18f, Angle.Degrees(0), Angle.Degrees(360), ArcDirection.Clockwise); painter.Fill(FillRule.NonZero);
        }
    }
}
