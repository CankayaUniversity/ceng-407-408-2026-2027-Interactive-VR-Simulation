using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace WorkplaceStudio.Desktop
{
    // The scene screen's controls, the same in every scene. Each corner has one job: top left Home and the scene's name,
    // top centre the modes, top right help and full screen, bottom left getting around, bottom centre the points (the
    // hap). Bottom right belongs to Piko's window. While the mouse looks around, a small chip that says how to free it
    // stands in their place; while the Training list is open the points go.
    public sealed class SceneHap
    {
        public enum Place { Home, Modes, View, Around, Points }

        readonly VisualElement parent, row;
        readonly VisualElement[] pills = new VisualElement[5];
        readonly Label chip, sceneName, pointTitle, pointCount;
        readonly VisualElement segments;
        readonly Dictionary<string, Button> buttons = new Dictionary<string, Button>();
        bool pointsShown, othersShown, chipShown;
        int segmentCount = -1, segmentsLit = -1;

        public SceneHap(VisualElement parent)
        {
            this.parent = parent;
            Pill(Place.Home, "scene-pill--home"); Pill(Place.Modes, "scene-pill--modes");
            Pill(Place.View, "scene-pill--view"); Pill(Place.Around, "scene-pill--around");
            // The rows span the scene and centre their pill; they let clicks through to the scene.
            var modes = new VisualElement { pickingMode = PickingMode.Ignore }; modes.AddToClassList("scene-modes-row");
            modes.Add(pills[(int)Place.Modes]);
            row = new VisualElement { pickingMode = PickingMode.Ignore }; row.AddToClassList("scene-hap-row");
            var points = Pill(Place.Points, "scene-hap"); row.Add(points);
            chip = new Label("Right-click or Esc: free the mouse to use the windows") { pickingMode = PickingMode.Ignore }; chip.AddToClassList("scene-cursor-chip"); row.Add(chip);
            sceneName = new Label { pickingMode = PickingMode.Ignore }; sceneName.AddToClassList("scene-screen-title"); StudioTheme.ApplyDisplay(sceneName);
            pointTitle = new Label { name = "hap-point-title", pickingMode = PickingMode.Ignore }; pointTitle.AddToClassList("hap-point-title");
            pointCount = new Label { name = "hap-point-count", pickingMode = PickingMode.Ignore }; pointCount.AddToClassList("hap-point-count");
            segments = new VisualElement { pickingMode = PickingMode.Ignore }; segments.AddToClassList("hap-segments");
            foreach (var pill in pills) Display(pill, false);
            Display(chip, false);
            parent.Add(pills[(int)Place.Home]); parent.Add(modes); parent.Add(pills[(int)Place.View]); parent.Add(pills[(int)Place.Around]); parent.Add(row);
        }

        VisualElement Pill(Place place, string className)
        {
            var pill = new VisualElement(); pill.AddToClassList("scene-pill"); pill.AddToClassList(className);
            pill.RegisterCallback<PointerDownEvent>(evt => evt.StopPropagation());
            return pills[(int)place] = pill;
        }

        // What the controls cover now, in world coordinates.
        public IEnumerable<Rect> Covered
        {
            get
            {
                for (int i = 0; i < pills.Length; i++)
                    if (i == (int)Place.Points ? pointsShown : othersShown) yield return pills[i].worldBound;
                if (chipShown) yield return chip.worldBound;
            }
        }

        public Button AddButton(Place place, string name, string text, Action click, string tooltip = null, StudioIconKind? icon = null)
        {
            var button = new Button(click) { name = name, text = text ?? "" };
            button.AddToClassList("hap-button");
            if (icon.HasValue) { button.AddToClassList("hap-button--icon"); button.Add(new StudioIcon(icon.Value, 18) { pickingMode = PickingMode.Ignore }); }
            if (tooltip != null) button.tooltip = tooltip;
            pills[(int)place].Add(button);
            buttons[name] = button;
            return button;
        }

        public void AddSceneName() => pills[(int)Place.Home].Add(sceneName);

        // The chosen point's title, "2 of 7" and one mark for each point.
        public void AddPointTitle()
        {
            var box = new VisualElement { pickingMode = PickingMode.Ignore }; box.AddToClassList("hap-point");
            var line = new VisualElement { pickingMode = PickingMode.Ignore }; line.AddToClassList("hap-point-line");
            line.Add(pointTitle); line.Add(pointCount); box.Add(line); box.Add(segments);
            pills[(int)Place.Points].Add(box);
        }

        public void SetSceneName(string text) { if (sceneName.text != (text ?? "")) sceneName.text = text ?? ""; }

        public void SetPoint(string title, string count, int index, int total)
        {
            pointTitle.text = title; pointCount.text = count;
            if (segmentCount != total)
            {
                segmentCount = total; segmentsLit = -1; segments.Clear();
                for (int i = 0; i < total; i++) { var mark = new VisualElement { pickingMode = PickingMode.Ignore }; mark.AddToClassList("hap-segment"); segments.Add(mark); }
            }
            if (segmentsLit == index + 1) return;
            segmentsLit = index + 1;
            for (int i = 0; i < segments.childCount; i++) segments[i].EnableInClassList("hap-segment--on", i <= index);
        }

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

        public void SetEnabled(string name, bool enabled)
        {
            if (buttons.TryGetValue(name, out var button) && button.enabledSelf != enabled) button.SetEnabled(enabled);
        }

        // Called every frame. `visible`: the scene screen shows its controls now. `captured`: the mouse looks around, so
        // only the chip shows. `points`: the points and their bar show. Styles are written only when a value changes.
        public void Update(bool visible, bool captured, bool points)
        {
            bool others = visible && !captured;
            if (othersShown != others)
            {
                othersShown = others;
                for (int i = 0; i < pills.Length; i++) if (i != (int)Place.Points) Display(pills[i], others);
            }
            if (pointsShown != (others && points)) { pointsShown = others && points; Display(pills[(int)Place.Points], pointsShown); }
            if (chipShown != (visible && captured)) { chipShown = visible && captured; Display(chip, chipShown); }
        }

        // Piko's window can be dragged anywhere: the controls stay above it, so they always take their clicks.
        public void KeepAbove(VisualElement other)
        {
            if (other == null || other.parent != parent || parent.IndexOf(row) > parent.IndexOf(other)) return;
            foreach (var pill in new[] { pills[(int)Place.Home], pills[(int)Place.Modes].parent, pills[(int)Place.View], pills[(int)Place.Around], row }) pill.PlaceInFront(other);
        }

        static void Display(VisualElement element, bool shown)
        {
            var wanted = shown ? DisplayStyle.Flex : DisplayStyle.None;
            if (element.style.display.keyword != StyleKeyword.Undefined || element.style.display.value != wanted) element.style.display = wanted;
        }
    }
}
