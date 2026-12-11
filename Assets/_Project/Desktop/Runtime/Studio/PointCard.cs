using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // The card of a point on the home screen's tour (spec "Nokta kartı"): an amber rule, POINT n OF m, the title, at
    // most three lines of text and "Ask Piko about this", on smoked glass. The glass is a blurred picture of the screen,
    // the size of the window and moved back by the card's position so it lines up with what is behind the card, under a
    // dark layer; without a picture the card keeps a plain dark fill. A pin marks the point and a thin amber line ties
    // it to the card's near edge. The card goes beside the point, clear of the keep-out zones (CardPlacement); where
    // neither side has room only the title shows, in a small label above the point.
    public sealed class PointCard
    {
        public const float Width = 340, MarkerSize = 18;
        public const int TextLength = 180;
        const long HideMilliseconds = 320;

        public event Action AskPiko;

        readonly VisualElement layer, card, glass, label, leader;
        readonly Image blur;
        readonly Label kicker, title, text, labelTitle;
        readonly PinLogo marker;
        readonly Func<IEnumerable<Rect>> keepOut;
        Texture picture;
        Vector2 point;
        CardSlot slot;
        bool placed, overCard, overLabel;
        // Counts the cards shown, so a step scheduled for one card does nothing to the next.
        int showing, tracked;

        public bool Shown { get; private set; }
        public bool Hovered => Shown && (overCard || overLabel);
        public bool AsLabel => placed && slot.Kind == CardKind.LabelOnly;
        // The area the card lives in (the home screen), in UI pixels.
        public Vector2 Area => new Vector2(layer.layout.width, layer.layout.height);

        public PointCard(VisualElement parent, Func<IEnumerable<Rect>> keepOut)
        {
            this.keepOut = keepOut;
            layer = Box("point-layer", PickingMode.Ignore);
            layer.style.display = DisplayStyle.None;

            leader = Box("point-leader", PickingMode.Ignore);
            leader.generateVisualContent += DrawLeader;
            layer.Add(leader);
            marker = new PinLogo(MarkerSize); marker.AddToClassList("point-marker");
            layer.Add(marker);

            card = Box("point-card", PickingMode.Position);
            card.style.width = Width;
            glass = Box("point-card-glass", PickingMode.Ignore); card.Add(glass);
            blur = new Image { scaleMode = ScaleMode.StretchToFill, pickingMode = PickingMode.Ignore };
            blur.AddToClassList("point-card-blur"); glass.Add(blur);
            glass.Add(Box("point-card-shade", PickingMode.Ignore));
            card.Add(Box("point-card-rule", PickingMode.Ignore));
            kicker = Text("point-card-kicker"); StudioTheme.ApplyMono(kicker); card.Add(kicker);
            title = Text("point-card-title"); StudioTheme.ApplyDisplay(title); card.Add(title);
            text = Text("point-card-text"); card.Add(text);
            var actions = Box("point-card-actions", PickingMode.Ignore); card.Add(actions);
            var ask = new Button(() => { if (Shown) AskPiko?.Invoke(); }) { name = "point-card-ask", text = "Ask Piko about this" };
            ask.AddToClassList("point-card-ask"); actions.Add(ask);
            card.RegisterCallback<PointerEnterEvent>(_ => overCard = true);
            card.RegisterCallback<PointerLeaveEvent>(_ => overCard = false);
            layer.Add(card);

            label = Box("point-label", PickingMode.Position);
            label.style.width = CardPlacement.LabelWidth; label.style.height = CardPlacement.LabelHeight;
            label.style.display = DisplayStyle.None;
            labelTitle = Text("point-label-title"); label.Add(labelTitle);
            label.RegisterCallback<PointerEnterEvent>(_ => overLabel = true);
            label.RegisterCallback<PointerLeaveEvent>(_ => overLabel = false);
            layer.Add(label);

            // A new window size or a new card height moves the card.
            layer.RegisterCallback<GeometryChangedEvent>(_ => { if (Shown) Place(); });
            card.RegisterCallback<GeometryChangedEvent>(_ => { if (Shown) Place(); });
            parent.Add(layer);
        }

        // Shows the card of a point at `screenPoint` (UI pixels in Area). The card takes the picture and frees it when
        // it hides. It is placed once it has its height, a frame later, and fades in from its far side.
        public void Show(Hotspot spot, int index, int count, Vector2 screenPoint, Texture blurred)
        {
            if (spot == null) { SceneSnapshot.Release(blurred); return; }
            int mine = ++showing;
            ReleasePicture();
            picture = blurred;
            kicker.text = "POINT " + (index + 1) + " OF " + Mathf.Max(count, index + 1);
            title.text = labelTitle.text = spot.title ?? "";
            text.text = Excerpt(spot.description);
            text.style.display = text.text.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            blur.image = picture;
            card.EnableInClassList("point-card--plain", picture == null);
            point = screenPoint; placed = false; overCard = overLabel = false;
            layer.RemoveFromClassList("point-layer--shown");
            layer.style.display = DisplayStyle.Flex;
            Shown = true;
            layer.schedule.Execute(() => Reveal(mine));
        }

        // Called every frame with where the point is: when it moves (the window changed size) the pin, the line and
        // the card follow. The keep-out zones can change too (Piko's chat opening), so the place is also checked
        // again a few times a second.
        public void Track(Vector2 screenPoint)
        {
            if (!Shown) return;
            if ((screenPoint - point).sqrMagnitude < .25f && ++tracked % 15 != 0) return;
            point = screenPoint;
            Place();
        }

        // Fades out (0.3 s), then frees the picture.
        public void Hide()
        {
            if (!Shown) return;
            Shown = false; overCard = overLabel = false;
            int mine = showing;
            layer.RemoveFromClassList("point-layer--shown");
            layer.schedule.Execute(() =>
            {
                if (mine != showing || Shown) return;
                layer.style.display = DisplayStyle.None;
                ReleasePicture();
            }).ExecuteLater(HideMilliseconds);
        }

        // Placed as soon as the card has its height; it fades in a frame later, so its side (and the side it slides in
        // from) is known first.
        void Reveal(int mine)
        {
            if (mine != showing || !Shown) return;
            if (!placed) Place();
            if (!placed) { layer.schedule.Execute(() => Reveal(mine)); return; }
            layer.schedule.Execute(() => { if (mine == showing && Shown) layer.AddToClassList("point-layer--shown"); });
        }

        // At most 180 characters, cut at a word, with "…" when it was longer; runs of white space become one space.
        public static string Excerpt(string text, int length = TextLength)
        {
            if (string.IsNullOrWhiteSpace(text)) return "";
            var clean = string.Join(" ", text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
            if (clean.Length <= length) return clean;
            int cut = clean.LastIndexOf(' ', length);
            if (cut < length / 2) cut = length;
            return clean.Substring(0, cut).TrimEnd(' ', ',', ';', ':', '.', '-', '–', '—') + "…";
        }

        void Place()
        {
            float width = layer.layout.width, height = layer.layout.height, cardHeight = card.layout.height;
            if (!Measured(width) || !Measured(height) || !Measured(cardHeight)) return;
            var zones = (keepOut?.Invoke() ?? Enumerable.Empty<Rect>())
                .Where(zone => zone.width > 0 && zone.height > 0 && !float.IsNaN(zone.width))
                .Select(zone => layer.WorldToLocal(zone))
                .Select(zone => new ScreenRect(zone.x, zone.y, zone.width, zone.height)).ToList();
            slot = CardPlacement.Place(new ScreenPoint(point.x, point.y), new ScreenSize(Width, cardHeight), new ScreenRect(0, 0, width, height), zones);
            placed = true;
            bool asCard = slot.Kind == CardKind.Card;
            // The card stays laid out (hidden) behind a label, so its height is known when there is room again.
            card.style.visibility = asCard ? Visibility.Visible : Visibility.Hidden;
            label.style.display = asCard ? DisplayStyle.None : DisplayStyle.Flex;
            card.EnableInClassList("point-card--left", asCard && slot.Rect.X < point.x);
            var box = asCard ? card : label;
            box.style.left = Mathf.Round(slot.Rect.X); box.style.top = Mathf.Round(slot.Rect.Y);
            if (asCard)
            {
                blur.style.left = -Mathf.Round(slot.Rect.X); blur.style.top = -Mathf.Round(slot.Rect.Y);
                blur.style.width = width; blur.style.height = height;
            }
            marker.style.left = Mathf.Round(point.x - MarkerSize / 2); marker.style.top = Mathf.Round(point.y - MarkerSize / 2);
            leader.MarkDirtyRepaint();
        }

        // From the pin's edge to the nearest point of the card's near side (or of the label's lower edge).
        void DrawLeader(MeshGenerationContext context)
        {
            if (!placed) return;
            var rect = slot.Rect;
            Vector2 end;
            if (slot.Kind == CardKind.Card)
                end = new Vector2(point.x < rect.X ? rect.X : point.x > rect.Right ? rect.Right : point.x, Mathf.Clamp(point.y, rect.Y + 12, rect.Bottom - 12));
            else
                end = new Vector2(Mathf.Clamp(point.x, rect.X + 12, rect.Right - 12), point.y < rect.Y ? rect.Y : rect.Bottom);
            var direction = end - point;
            float length = direction.magnitude, start = MarkerSize / 2 + 3;
            if (length <= start + 2) return;
            var painter = context.painter2D;
            var colour = StudioTheme.Amber; colour.a = .9f;
            painter.strokeColor = colour; painter.lineWidth = 1; painter.lineCap = LineCap.Butt;
            painter.BeginPath(); painter.MoveTo(point + direction / length * start); painter.LineTo(end); painter.Stroke();
        }

        void ReleasePicture()
        {
            blur.image = null;
            SceneSnapshot.Release(picture);
            picture = null;
        }

        static bool Measured(float value) => !float.IsNaN(value) && value > 0;

        static VisualElement Box(string className, PickingMode picking)
        {
            var box = new VisualElement { pickingMode = picking };
            box.AddToClassList(className); return box;
        }

        static Label Text(string className)
        {
            var label = new Label { pickingMode = PickingMode.Ignore };
            label.AddToClassList(className); return label;
        }
    }
}
