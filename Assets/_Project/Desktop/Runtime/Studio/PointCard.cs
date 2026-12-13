using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // The card of a point on the home screen's tour (spec "Nokta kartı"): an amber rule, POINT n OF m, the title, at
    // most three lines of text and "Ask Piko about this", on smoked glass. The glass is a blurred picture of the screen,
    // the size of the window and moved back by the card's position so it lines up with what is behind the card, under a
    // dark layer; without a picture the card keeps a plain dark fill. The pin, the line and the placement beside the
    // point (or the small label where neither side has room) come from PointCardFrame.
    public sealed class PointCard : PointCardFrame
    {
        public const float Width = 340;
        public const int TextLength = 180;

        public event Action AskPiko;

        readonly Image blur;
        readonly Label kicker, title, text;
        Texture picture;

        public PointCard(VisualElement parent, Func<IEnumerable<Rect>> keepOut) : base(parent, keepOut, Width)
        {
            var glass = Box("point-card-glass"); Card.Add(glass);
            blur = new Image { scaleMode = ScaleMode.StretchToFill, pickingMode = PickingMode.Ignore };
            blur.AddToClassList("point-card-blur"); glass.Add(blur);
            glass.Add(Box("point-card-shade"));
            Card.Add(Box("point-card-rule"));
            kicker = Text("point-card-kicker"); StudioTheme.ApplyMono(kicker); Card.Add(kicker);
            title = Text("point-card-title"); StudioTheme.ApplyDisplay(title); Card.Add(title);
            text = Text("point-card-text"); Card.Add(text);
            var actions = Box("point-card-actions"); Card.Add(actions);
            var ask = new Button(() => { if (Shown) AskPiko?.Invoke(); }) { name = "point-card-ask", text = "Ask Piko about this" };
            ask.AddToClassList("point-card-ask"); actions.Add(ask);
        }

        // Shows the card of a point at `screenPoint` (UI pixels in Area). The card takes the picture and frees it when
        // it hides. It is placed once it has its height, a frame later, and fades in from its far side.
        public void Show(Hotspot spot, int index, int count, Vector2 screenPoint, Texture blurred)
        {
            if (spot == null) { SceneSnapshot.Release(blurred); return; }
            ReleasePicture();
            picture = blurred;
            kicker.text = "POINT " + (index + 1) + " OF " + Mathf.Max(count, index + 1);
            title.text = spot.title ?? "";
            SetLabel(spot.title);
            text.text = Excerpt(spot.description);
            text.style.display = text.text.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            blur.image = picture;
            Card.EnableInClassList("point-card--plain", picture == null);
            Open(screenPoint);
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

        // The glass is the whole screen's picture, moved back by the card's position.
        protected override void Placed(CardSlot where)
        {
            if (where.Kind != CardKind.Card) return;
            var area = Area;
            blur.style.left = -Mathf.Round(where.Rect.X); blur.style.top = -Mathf.Round(where.Rect.Y);
            blur.style.width = area.x; blur.style.height = area.y;
        }

        protected override void Released() => ReleasePicture();

        void ReleasePicture()
        {
            blur.image = null;
            SceneSnapshot.Release(picture);
            picture = null;
        }
    }
}
