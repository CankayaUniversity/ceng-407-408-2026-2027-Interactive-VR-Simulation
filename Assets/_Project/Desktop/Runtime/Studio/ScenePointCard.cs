using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace WorkplaceStudio.Desktop
{
    // The card of the selected point in Preview (spec "Nokta kartı"): an amber rule, POINT n OF m, the title, the
    // description in full and what the point carries (Details: a video, the device practice's Training,
    // a bed's controls), with ‹ n / m › and × at the foot. A device with no point of its own shows only its name and ×.
    // The card grows as far as the scene allows and its body scrolls past that. Plain dark fill: the camera
    // moves, so the home card's frosted glass would not match what is behind it.
    public sealed class ScenePointCard : PointCardFrame
    {
        public const float Width = 340, WideWidth = 460;

        public event Action Previous, Next, Closed, Listen;
        readonly Button listen;

        readonly Label kicker, title, text, count;
        readonly Button previous, next;
        readonly ScrollView body;
        readonly VisualElement details;
        string shownKey;

        // Where the point's content goes; cleared on every Show.
        public VisualElement Details => details;
        // The part of the card the body scrolls in: a video on the card is cut to it.
        public VisualElement BodyViewport => body.contentViewport;

        public ScenePointCard(VisualElement parent, Func<IEnumerable<Rect>> keepOut) : base(parent, keepOut, Width)
        {
            Card.AddToClassList("point-card--scene");
            Card.Add(Box("point-card-rule"));
            kicker = Text("point-card-kicker"); StudioTheme.ApplyMono(kicker); Card.Add(kicker);
            title = Text("point-card-title"); StudioTheme.ApplyDisplay(title); Card.Add(title);
            body = new ScrollView(ScrollViewMode.Vertical) { name = "point-card-body", horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            body.AddToClassList("point-card-body");
            text = Text("point-card-text"); body.Add(text);
            details = new VisualElement { name = "point-card-details" };
            details.AddToClassList("point-card-details"); body.Add(details);
            Card.Add(body);
            var row = Box("point-card-nav", PickingMode.Position);
            previous = NavButton("point-card-prev", "‹", () => Previous?.Invoke()); row.Add(previous);
            count = Text("point-card-count"); row.Add(count);
            next = NavButton("point-card-next", "›", () => Next?.Invoke()); row.Add(next);
            row.Add(Box("point-card-nav-gap"));
            listen = new Button(() => Listen?.Invoke()) { name = "point-card-listen" };
            listen.AddToClassList("piko-narrate");
            row.Add(listen);
            row.Add(NavButton("point-card-close", "×", () => Closed?.Invoke()));
            Card.Add(row);
            AllowMoving();
        }

        // Opens the card for point `index` of `count` (index < 0: a device with no point, so no POINT line, ‹, count
        // or ›), beside `screenPoint`, or at the top right when that is null. The same card shown again only takes the
        // new content: it does not fade in again, and the scroll stays where it was.
        public void Show(int index, int count, string heading, string description, Vector2? screenPoint)
        {
            bool numbered = index >= 0;
            int total = Mathf.Max(count, index + 1);
            string key = index + "\n" + heading;
            bool same = Shown && key == shownKey;
            shownKey = key;
            kicker.text = numbered ? "POINT " + (index + 1) + " OF " + total : "";
            this.count.text = numbered ? (index + 1) + " / " + total : "";
            // The place and ‹ › are on the bar at the bottom (SceneHap).
            Display(kicker, false); Display(previous, false); Display(this.count, false); Display(next, false);
            previous.SetEnabled(numbered && index > 0);
            next.SetEnabled(numbered && index < total - 1);
            title.text = heading ?? "";
            SetLabel(heading);
            text.text = description ?? "";
            Display(text, text.text.Length > 0);
            details.Clear();
            SetWidth(text.text.Length > 420 ? WideWidth : Width);
            if (same) return;
            body.scrollOffset = Vector2.zero;
            Open(screenPoint);
        }

        public void SetListenLabel(string label)
        {
            Display(listen, label != null);
            if (listen.text != label) listen.text = label;
        }

        // Every frame, with where the point is on the scene, or null while it is off it: during the camera's own
        // glide the card fades until the point is back; otherwise it waits at the top right with no line.
        public void Follow(Vector2? screenPoint, bool gliding) => FollowPoint(screenPoint, gliding);

        // At most this tall; the body scrolls inside.
        public void SetMaxHeight(float pixels) => SetMaxHeightLimit(pixels);

        // The label (no room beside the point) opens the card at the top right, the line still running to the point.
        protected override void LabelPressed() => Dock();

        // No room beside the point: the card itself opens at the top right, not only its name.
        protected override bool DocksWhenCrowded => true;

        static void Display(VisualElement element, bool shown)
        {
            var wanted = shown ? DisplayStyle.Flex : DisplayStyle.None;
            if (element.style.display != wanted) element.style.display = wanted;
        }

        static Button NavButton(string name, string label, Action action)
        {
            var button = new Button(action) { name = name, text = label };
            button.AddToClassList("point-card-nav-button"); button.AddToClassList(name);
            return button;
        }
    }
}
