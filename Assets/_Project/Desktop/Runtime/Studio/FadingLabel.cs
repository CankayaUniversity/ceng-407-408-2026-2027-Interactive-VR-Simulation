using UnityEngine.UIElements;

namespace WorkplaceStudio.Desktop
{
    // A label over the scene that shows for a few seconds and then fades (the scene's name, the controls hint).
    // USS: fading-label, and fading-label--shown while it shows; the fade is a transition on opacity.
    public sealed class FadingLabel
    {
        IVisualElementScheduledItem fade;

        public Label Element { get; }
        public bool Shown => Element.ClassListContains("fading-label--shown");

        public FadingLabel(VisualElement parent, string className)
        {
            Element = new Label();
            Element.AddToClassList("fading-label");
            Element.AddToClassList(className);
            Element.pickingMode = PickingMode.Ignore;
            parent.Add(Element);
        }

        public void Show(string text, float seconds = 4)
        {
            SetText(text);
            Element.AddToClassList("fading-label--shown");
            fade?.Pause();
            fade = Element.schedule.Execute(() => Element.RemoveFromClassList("fading-label--shown"));
            fade.ExecuteLater((long)(seconds * 1000));
        }

        public void SetText(string text)
        {
            text ??= "";
            if (Element.text != text) Element.text = text;
        }

        public void Hide()
        {
            fade?.Pause(); fade = null;
            Element.RemoveFromClassList("fading-label--shown");
        }
    }
}
