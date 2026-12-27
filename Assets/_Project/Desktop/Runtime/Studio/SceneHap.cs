using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace WorkplaceStudio.Desktop
{
    // The scene screen's control bar (spec "Hap"): one row of buttons at the bottom centre of the scene. While the
    // mouse looks around, a small "Esc · release cursor" chip stands in its place. When Piko's chat would cover it,
    // it slides left to where it is clear, and back to the centre when the chat closes.
    public sealed class SceneHap
    {
        const float Margin = 16, Edge = 24;
        readonly VisualElement row, bar;
        readonly Label chip;
        readonly Dictionary<string, Button> buttons = new Dictionary<string, Button>();
        bool barShown, chipShown;
        float shift;

        public SceneHap(VisualElement parent)
        {
            // The row spans the scene and centres the bar; it lets clicks through to the scene.
            row = new VisualElement(); row.AddToClassList("scene-hap-row"); row.pickingMode = PickingMode.Ignore;
            bar = new VisualElement(); bar.AddToClassList("scene-hap"); row.Add(bar);
            chip = new Label("Esc · release cursor"); chip.AddToClassList("scene-cursor-chip"); chip.pickingMode = PickingMode.Ignore; row.Add(chip);
            bar.style.display = DisplayStyle.None; chip.style.display = DisplayStyle.None;
            parent.Add(row);
        }

        // The shown bar or the cursor chip, in world coordinates; Rect.zero when neither shows.
        public Rect Bounds => barShown ? bar.worldBound : chipShown ? chip.worldBound : Rect.zero;

        public Button AddButton(string name, string text, Action click, string tooltip = null, int index = -1)
        {
            var button = new Button(click) { name = name, text = text };
            button.AddToClassList("hap-button");
            if (tooltip != null) button.tooltip = tooltip;
            if (index < 0 || index >= bar.childCount) bar.Add(button); else bar.Insert(index, button);
            buttons[name] = button;
            return button;
        }

        // An "on" button (Points while points show) has amber text.
        public void SetOn(string name, bool on)
        {
            if (buttons.TryGetValue(name, out var button) && button.ClassListContains("hap-button--on") != on)
                button.EnableInClassList("hap-button--on", on);
        }

        // The label shown while the mouse looks around; lit when a mode is on.
        public void SetChip(string text, bool lit)
        {
            if (chip.text != text) chip.text = text;
            chip.EnableInClassList("scene-cursor-chip--lit", lit);
        }

        public void SetShown(string name, bool shown)
        {
            if (buttons.TryGetValue(name, out var button)) Display(button, shown);
        }

        // Called every frame. `visible`: the scene screen shows its controls now. `captured`: the mouse looks around,
        // so only the chip shows. `avoid`: what the bar must not cover (Piko's open chat), in world coordinates;
        // an empty rect when nothing is open. Styles are written only when a value changes.
        public void Update(bool visible, bool captured, Rect avoid)
        {
            if (barShown != (visible && !captured)) { barShown = visible && !captured; Display(bar, barShown); }
            if (chipShown != (visible && captured)) { chipShown = visible && captured; Display(chip, chipShown); }
            if (!barShown) return;
            float wanted = 0, width = bar.layout.width;
            var area = row.worldBound;
            if (avoid.width > 0 && width > 0 && area.width > 0 && !float.IsNaN(width + area.width + bar.worldBound.y))
            {
                // The centred bar with a margin around it; if that meets the chat, the bar ends a margin left of it.
                float centred = area.x + (area.width - width) / 2;
                var around = new Rect(centred - Margin, bar.worldBound.y - Margin, width + 2 * Margin, bar.layout.height + 2 * Margin);
                if (around.Overlaps(avoid)) wanted = Mathf.Max(area.x + Edge, avoid.xMin - Margin - width) - centred;
            }
            if (!Mathf.Approximately(wanted, shift)) { shift = wanted; bar.style.translate = new Translate(shift, 0); }
        }

        static void Display(VisualElement element, bool shown)
        {
            var wanted = shown ? DisplayStyle.Flex : DisplayStyle.None;
            if (element.style.display.keyword != StyleKeyword.Undefined || element.style.display.value != wanted) element.style.display = wanted;
        }
    }
}
