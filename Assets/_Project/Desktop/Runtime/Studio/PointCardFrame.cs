using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // What the home screen's point card and the scene's point card share (spec "Nokta kartı"): a layer over the screen
    // with a pin on the point, a thin accent line from the pin to the card's near edge, and the card beside the point,
    // clear of the keep-out zones (CardPlacement). Where neither side has room only the title shows, in a small label
    // above the point. A card can also dock at the top right: with a line from its point when the label was pressed,
    // with no pin or line when the point is off the screen. The card fades in from its far side and fades out; the
    // subclass fills it.
    public abstract class PointCardFrame
    {
        public const float MarkerSize = 18;
        const long HideMilliseconds = 320;

        readonly VisualElement layer, card, label, leader;
        readonly Label labelTitle;
        readonly PinLogo marker;
        readonly Func<IEnumerable<Rect>> keepOut;
        float width;
        Vector2? userPlace;
        Vector2? point;
        CardSlot slot;
        float maxHeight = float.NaN;
        // The full height of a card that had no room beside its point: it stays docked while that would not fit, although
        // docking makes it shorter (else it would jump between the two places).
        float crowdedHeight;
        bool placed, docked, faded, overCard, overLabel;
        // Counts the cards shown, so a step scheduled for one card does nothing to the next.
        int showing, tracked;

        public bool Shown { get; private set; }
        public bool Hovered => Shown && (overCard || overLabel);
        public bool AsLabel => placed && slot.Kind == CardKind.LabelOnly;
        // The area the card lives in (the home screen or the scene), in UI pixels.
        public Vector2 Area => new Vector2(layer.layout.width, layer.layout.height);

        protected VisualElement Card => card;
        // The user dragged the card somewhere; it stays there, for the next points too, until a double click on it.
        public bool Moved => userPlace.HasValue;
        protected virtual bool DocksWhenCrowded => false;

        protected void SetWidth(float pixels)
        {
            if (width == pixels) return;
            width = pixels; card.style.width = pixels;
        }

        // Back to the automatic place, for a new scene.
        public void ForgetPlace() => userPlace = null;

        protected void AllowMoving() => WindowDrag.Attach(card, at => { userPlace = at; if (Shown) Place(); }, () => { userPlace = null; if (Shown) Place(); });

        protected PointCardFrame(VisualElement parent, Func<IEnumerable<Rect>> keepOut, float width)
        {
            this.keepOut = keepOut;
            this.width = width;
            layer = Box("point-layer", PickingMode.Ignore);
            layer.style.display = DisplayStyle.None;

            leader = Box("point-leader", PickingMode.Ignore);
            leader.generateVisualContent += DrawLeader;
            layer.Add(leader);
            marker = new PinLogo(MarkerSize); marker.AddToClassList("point-marker");
            layer.Add(marker);

            card = Box("point-card", PickingMode.Position);
            card.style.width = width;
            card.RegisterCallback<PointerEnterEvent>(_ => overCard = true);
            card.RegisterCallback<PointerLeaveEvent>(_ => overCard = false);
            layer.Add(card);

            label = Box("point-label", PickingMode.Position);
            label.style.width = CardPlacement.LabelWidth; label.style.height = CardPlacement.LabelHeight;
            label.style.display = DisplayStyle.None;
            labelTitle = Text("point-label-title"); label.Add(labelTitle);
            label.RegisterCallback<PointerEnterEvent>(_ => overLabel = true);
            label.RegisterCallback<PointerLeaveEvent>(_ => overLabel = false);
            label.RegisterCallback<ClickEvent>(_ => { if (Shown) LabelPressed(); });
            layer.Add(label);

            // A new window size or a new card height moves the card.
            layer.RegisterCallback<GeometryChangedEvent>(_ => { if (Shown) Place(); });
            card.RegisterCallback<GeometryChangedEvent>(_ => { if (Shown) Place(); });
            layer.RegisterCallback<AttachToPanelEvent>(_ => { StudioTheme.Changed += RepaintLeader; RepaintLeader(); });
            layer.RegisterCallback<DetachFromPanelEvent>(_ => StudioTheme.Changed -= RepaintLeader);
            parent.Add(layer);
        }

        protected void SetLabel(string title) => labelTitle.text = title ?? "";

        // Shows the card for a point at `screenPoint` (UI pixels in Area), or docked at the top right with no pin or
        // line when there is none. It is placed once it has its height, a frame later, and fades in from its far side.
        protected void Open(Vector2? screenPoint)
        {
            int mine = ++showing;
            point = screenPoint; placed = docked = faded = false; crowdedHeight = 0; overCard = overLabel = false;
            layer.RemoveFromClassList("point-layer--shown");
            layer.style.display = DisplayStyle.Flex;
            Shown = true;
            layer.schedule.Execute(() => Reveal(mine));
        }

        // Moves the open card to the top right, clear of what is below it there; the line still runs from its point.
        protected void Dock()
        {
            if (!Shown) return;
            docked = true;
            Place();
        }

        // The tallest the card may grow (NaN: no limit). A docked card also stops above what it must not cover.
        protected void SetMaxHeightLimit(float pixels)
        {
            maxHeight = pixels;
            if (Shown) Place(); else ApplyMaxHeight(float.NaN);
        }

        // Called every frame with where the point is: when it moves (the window changed size) the pin, the line and
        // the card follow. The keep-out zones can change too (Piko's chat opening), so the place is also checked
        // again a few times a second.
        public void Track(Vector2 screenPoint)
        {
            if (!Shown) return;
            if (point.HasValue && (screenPoint - point.Value).sqrMagnitude < .25f && ++tracked % 15 != 0) return;
            point = screenPoint;
            Place();
        }

        // Like Track, for a point that can leave the screen (null). With `fade` the card fades out and comes back
        // with its point; without it the card docks at the top right with no pin or line.
        protected void FollowPoint(Vector2? screenPoint, bool fade)
        {
            if (!Shown) return;
            if (screenPoint.HasValue) { SetFaded(false); Track(screenPoint.Value); return; }
            if (fade) { SetFaded(true); return; }
            SetFaded(false);
            if (point.HasValue || ++tracked % 15 == 0) { point = null; Place(); }
        }

        // Fades out (0.3 s), then frees what the card holds.
        public void Hide()
        {
            if (!Shown) return;
            Shown = false; faded = false; overCard = overLabel = false;
            int mine = showing;
            layer.RemoveFromClassList("point-layer--shown");
            layer.schedule.Execute(() =>
            {
                if (mine != showing || Shown) return;
                layer.style.display = DisplayStyle.None;
                Released();
            }).ExecuteLater(HideMilliseconds);
        }

        // After each placement, with where the card (or its label) went.
        protected virtual void Placed(CardSlot where) { }
        // When the card has faded out.
        protected virtual void Released() { }
        protected virtual void LabelPressed() { }

        // Placed as soon as the card has its height; it fades in a frame later, so its side (and the side it slides in
        // from) is known first.
        void Reveal(int mine)
        {
            if (mine != showing || !Shown) return;
            if (!placed) Place();
            if (!placed) { layer.schedule.Execute(() => Reveal(mine)); return; }
            layer.schedule.Execute(() => { if (mine == showing && Shown && !faded) layer.AddToClassList("point-layer--shown"); });
        }

        void SetFaded(bool value)
        {
            if (faded == value) return;
            faded = value;
            if (placed) layer.EnableInClassList("point-layer--shown", !faded);
        }

        void Place()
        {
            float areaWidth = layer.layout.width, areaHeight = layer.layout.height, cardHeight = card.layout.height;
            if (!Measured(areaWidth) || !Measured(areaHeight) || !Measured(cardHeight)) return;
            var zones = (keepOut?.Invoke() ?? Enumerable.Empty<Rect>())
                .Where(zone => zone.width > 0 && zone.height > 0 && !float.IsNaN(zone.width))
                .Select(zone => layer.WorldToLocal(zone))
                .Select(zone => new ScreenRect(zone.x, zone.y, zone.width, zone.height)).ToList();
            var screen = new ScreenRect(0, 0, areaWidth, areaHeight);
            if (userPlace is Vector2 wanted)
            {
                ApplyMaxHeight(areaHeight - 16);
                var at = WindowDrag.Inside(wanted, new Vector2(width, cardHeight), new Vector2(areaWidth, areaHeight));
                slot = new CardSlot(CardKind.Card, new ScreenRect(at.x, at.y, width, cardHeight));
            }
            else if (docked || !point.HasValue)
            {
                // The height free at the top right, so a tall card scrolls instead of covering the bar or Piko.
                var room = DockRoom(screen, zones);
                ApplyMaxHeight(room.Height);
                slot = new CardSlot(CardKind.Card, new ScreenRect(room.X, room.Y, width, Mathf.Min(cardHeight, room.Height)));
            }
            else
            {
                float full = Mathf.Max(cardHeight, crowdedHeight);
                slot = CardPlacement.Place(new ScreenPoint(point.Value.x, point.Value.y), new ScreenSize(width, full), screen, zones);
                if (slot.Kind == CardKind.Card || !DocksWhenCrowded) { crowdedHeight = 0; ApplyMaxHeight(float.NaN); }
                else
                {
                    crowdedHeight = full;
                    var room = DockRoom(screen, zones);
                    ApplyMaxHeight(room.Height);
                    slot = new CardSlot(CardKind.Card, new ScreenRect(room.X, room.Y, width, Mathf.Min(cardHeight, room.Height)));
                }
            }
            placed = true;
            bool asCard = slot.Kind == CardKind.Card;
            // The card stays laid out (hidden) behind a label, so its height is known when there is room again.
            card.style.visibility = asCard ? Visibility.Visible : Visibility.Hidden;
            label.style.display = asCard ? DisplayStyle.None : DisplayStyle.Flex;
            card.EnableInClassList("point-card--left", asCard && point.HasValue && !docked && slot.Rect.X < point.Value.x);
            var box = asCard ? card : label;
            box.style.left = Mathf.Round(slot.Rect.X); box.style.top = Mathf.Round(slot.Rect.Y);
            marker.style.display = point.HasValue ? DisplayStyle.Flex : DisplayStyle.None;
            if (point.HasValue)
            {
                marker.style.left = Mathf.Round(point.Value.x - MarkerSize / 2);
                marker.style.top = Mathf.Round(point.Value.y - MarkerSize / 2);
            }
            Placed(slot);
            leader.MarkDirtyRepaint();
        }

        // The free height at the top right: below what stands at the top there (the scene's own buttons), above the rest.
        ScreenRect DockRoom(ScreenRect screen, List<ScreenRect> zones)
        {
            float left = screen.Right - 24 - width, top = 0;
            var above = zones.Where(zone => zone.X < left + width && zone.Right > left && zone.Bottom < screen.Height * .25f).ToList();
            foreach (var zone in above) top = Mathf.Max(top, zone.Bottom - 12);
            var below = new ScreenRect(screen.X, screen.Y + top, screen.Width, screen.Height - top);
            return CardPlacement.Dock(new ScreenSize(width, float.MaxValue), below, zones.Where(zone => !above.Contains(zone)).ToList());
        }

        // The subclass's limit and, when docked, the room left above what the card must not cover.
        void ApplyMaxHeight(float room)
        {
            float limit = float.IsNaN(maxHeight) ? room : float.IsNaN(room) ? maxHeight : Mathf.Min(maxHeight, room);
            var wanted = float.IsNaN(limit) ? new StyleLength(StyleKeyword.Null) : new StyleLength(Mathf.Max(0, limit));
            if (card.style.maxHeight != wanted) card.style.maxHeight = wanted;
        }

        // From the pin's edge to the nearest point of the card's near side (or of the label's lower edge).
        void DrawLeader(MeshGenerationContext context)
        {
            if (!placed || !point.HasValue) return;
            var at = point.Value;
            var rect = slot.Rect;
            Vector2 end;
            if (slot.Kind == CardKind.Card)
                end = new Vector2(at.x < rect.X ? rect.X : at.x > rect.Right ? rect.Right : at.x, Mathf.Clamp(at.y, rect.Y + 12, rect.Bottom - 12));
            else
                end = new Vector2(Mathf.Clamp(at.x, rect.X + 12, rect.Right - 12), at.y < rect.Y ? rect.Y : rect.Bottom);
            var direction = end - at;
            float length = direction.magnitude, start = MarkerSize / 2 + 3;
            if (length <= start + 2) return;
            var painter = context.painter2D;
            var colour = StudioTheme.Accent; colour.a = .9f;
            painter.strokeColor = colour; painter.lineWidth = 1; painter.lineCap = LineCap.Butt;
            painter.BeginPath(); painter.MoveTo(at + direction / length * start); painter.LineTo(end); painter.Stroke();
        }

        void RepaintLeader() => leader.MarkDirtyRepaint();

        static bool Measured(float value) => !float.IsNaN(value) && value > 0;

        protected static VisualElement Box(string className, PickingMode picking = PickingMode.Ignore)
        {
            var box = new VisualElement { pickingMode = picking };
            box.AddToClassList(className); return box;
        }

        protected static Label Text(string className)
        {
            var text = new Label { pickingMode = PickingMode.Ignore };
            text.AddToClassList(className); return text;
        }
    }
}
