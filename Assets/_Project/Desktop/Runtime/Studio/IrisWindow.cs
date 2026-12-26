using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace WorkplaceStudio.Desktop
{
    // A full-window Studio window that opens as a circle from the point it was opened from (spec "Iris pencere"): the
    // circle grows from nothing until it covers the window, top bar included, in 0.7 s and shrinks back to the same
    // point when it closes. It is a round mask (overflow hidden, border radius = radius) over a surface that stays put on
    // the screen; the radius moves frame by frame (ease-in-out-cubic). The content, on plain ground under a 64 px title,
    // appears 0.3 s after the circle starts. ✕ and Esc close it; it gives the keyboard to its first control and back to
    // whatever had it before. With reduce motion it only fades (0.3 s).
    public abstract class IrisWindow : VisualElement
    {
        public const string OpenClass = "iris--open";
        // Added a frame after the window shows, so the content's fade starts from hidden.
        const string ShownClass = "iris--shown";
        const float FadeSeconds = .3f;

        readonly IStudioHost host;
        readonly VisualElement surface, content, titleActions, picture, pictureScrim, pictureMeta, pictureExtra, picturePlaceholder, footer;
        readonly Image pictureImage;
        readonly Label heading, pictureCaption, pictureSub, picturePlaceholderText;
        readonly Button close;
        readonly ScrollView scroll;
        readonly Func<bool> escape;
        readonly IVisualElementScheduledItem tick;
        Focusable opener;
        Vector2 origin;
        float radius, fromRadius, toRadius, startedAt;
        bool built, still, moving;

        public bool IsOpen => ClassListContains(OpenClass);
        // The circle is still growing or shrinking.
        public bool Moving => moving;

        protected IrisWindow(IStudioHost host, string className, string title)
        {
            this.host = host ?? throw new ArgumentNullException(nameof(host));
            AddToClassList("iris"); AddToClassList(className);
            style.display = DisplayStyle.None;
            surface = new VisualElement(); surface.AddToClassList("iris-surface"); Add(surface);
            float share = PictureShare;
            if (share > 0f)
            {
                picture = Box("iris-picture"); picture.pickingMode = PickingMode.Ignore;
                picture.style.width = Length.Percent(share * 100f);
                surface.Add(picture);
                pictureImage = new Image { scaleMode = ScaleMode.ScaleAndCrop, pickingMode = PickingMode.Ignore };
                pictureImage.AddToClassList("iris-picture-image"); picture.Add(pictureImage);
                pictureScrim = Box("iris-picture-scrim"); pictureScrim.pickingMode = PickingMode.Ignore;
                pictureScrim.style.backgroundImage = ScrimTexture();
                picture.Add(pictureScrim);
                picturePlaceholder = Box("iris-picture-placeholder"); picturePlaceholder.pickingMode = PickingMode.Ignore;
                picturePlaceholder.style.display = DisplayStyle.None;
                picturePlaceholder.Add(new BrandMark(64));
                picturePlaceholderText = Text("", "iris-picture-placeholder-text");
                picturePlaceholder.Add(picturePlaceholderText);
                picture.Add(picturePlaceholder);
                var brand = Box("iris-picture-brand"); brand.pickingMode = PickingMode.Ignore;
                brand.Add(new BrandMark(22));
                var wordmark = Text("Dryrun", "iris-picture-wordmark"); StudioTheme.ApplyWordmark(wordmark); brand.Add(wordmark);
                picture.Add(brand);
                pictureMeta = Box("iris-picture-meta"); pictureMeta.pickingMode = PickingMode.Ignore;
                pictureCaption = Text("", "iris-picture-caption"); pictureMeta.Add(pictureCaption);
                pictureSub = Text("", "iris-picture-sub"); pictureMeta.Add(pictureSub);
                pictureExtra = Box("iris-picture-extra"); pictureExtra.pickingMode = PickingMode.Ignore; pictureMeta.Add(pictureExtra);
                picture.Add(pictureMeta);
            }
            var main = Box("iris-main"); surface.Add(main);
            scroll = new ScrollView(ScrollViewMode.Vertical); scroll.AddToClassList("iris-scroll"); main.Add(scroll);
            content = new VisualElement(); content.AddToClassList("iris-content"); scroll.Add(content);
            footer = Box("iris-foot"); footer.style.display = DisplayStyle.None; main.Add(footer);
            var titleRow = Box("iris-title-row"); content.Add(titleRow);
            heading = new Label(title) { pickingMode = PickingMode.Ignore };
            heading.AddToClassList("iris-title"); StudioTheme.ApplyDisplay(heading); titleRow.Add(heading);
            titleActions = Box("iris-title-actions"); titleRow.Add(titleActions);
            var esc = new Label("Esc") { pickingMode = PickingMode.Ignore };
            esc.AddToClassList("iris-keycap"); titleActions.Add(esc);
            close = StudioButtons.Icon(StudioIconKind.Close, "Close", Close, className + "-close");
            close.AddToClassList("iris-close");
            titleActions.Add(close);
            escape = () => { if (!IsOpen) return false; Close(); return true; };
            tick = schedule.Execute(Animate).Every(0);
            tick.Pause();
            RegisterCallback<GeometryChangedEvent>(_ => { if (!moving && IsOpen) Fill(); });
        }

        // Opens from `origin` (panel coordinates), for example the centre of the button that opened it.
        public void Open(Vector2 origin, bool covered = false)
        {
            if (IsOpen) return;
            if (!built) { built = true; Build(content); TightenUnderHeadings(content); }
            this.origin = parent != null ? parent.WorldToLocal(origin) : origin;
            opener = panel?.focusController?.focusedElement ?? host.Root.panel?.focusController?.focusedElement;
            still = host.Settings?.reduceMotion == true;
            EnableInClassList("iris--still", still);
            style.display = DisplayStyle.Flex;
            BringToFront();
            AddToClassList(OpenClass);
            scroll.scrollOffset = Vector2.zero;
            host.Shell.SetWindowOpen(this, true);
            host.Shell.PushEscape(escape);
            OnOpened();
            // A scene transition already covers the window. Reveal the finished layout beneath its fade.
            if (covered)
            {
                tick.Pause(); moving = false;
                Fill(); style.opacity = 1;
                AddToClassList(ShownClass);
            }
            else if (still) { Fill(); style.opacity = 0; schedule.Execute(() => style.opacity = 1).ExecuteLater(20); }
            else { style.opacity = 1; Move(Mathf.Min(radius, Cover()), Cover()); }
            schedule.Execute(() => { if (IsOpen) AddToClassList(ShownClass); }).ExecuteLater(20);
            schedule.Execute(() => { if (IsOpen) FirstControl(content)?.Focus(); }).ExecuteLater(30);
        }

        // Back to the point it opened from; `immediately` skips the animation (another screen takes over at once).
        public void Close() => Close(false);

        public void Close(bool immediately)
        {
            if (!IsOpen) return;
            RemoveFromClassList(OpenClass); RemoveFromClassList(ShownClass);
            host.Shell.PopEscape(escape);
            OnClosed();
            var back = opener; opener = null;
            if (back is VisualElement element && element.panel != null && element.resolvedStyle.display != DisplayStyle.None && element.enabledInHierarchy)
                back.Focus();
            else if (panel?.focusController?.focusedElement is VisualElement focused && focused.FindCommonAncestor(this) == this)
                focused.Blur();
            if (immediately) { Hidden(); return; }
            if (still)
            {
                style.opacity = 0;
                schedule.Execute(() => { if (!IsOpen) Hidden(); }).ExecuteLater((long)(FadeSeconds * 1000) + 20);
                return;
            }
            Mask(radius >= Cover() - .5f ? Cover() : radius);
            Move(radius, 0);
        }

        protected virtual float PictureShare => 0f;
        protected VisualElement PictureExtra => pictureExtra;
        protected VisualElement Footer => footer;
        protected ScrollView Scroll => scroll;

        protected void SetTitle(string title) { if (heading != null) heading.text = title ?? ""; }

        protected void ShowPicture(Texture image, string caption, string sub, string placeholder = null)
        {
            if (pictureImage == null) return;
            bool empty = image == null && string.IsNullOrEmpty(caption) && string.IsNullOrEmpty(sub);
            pictureImage.image = image;
            pictureImage.style.display = image != null ? DisplayStyle.Flex : DisplayStyle.None;
            pictureScrim.style.display = empty ? DisplayStyle.None : DisplayStyle.Flex;
            picture.EnableInClassList("iris-picture--empty", empty);
            pictureCaption.text = caption ?? "";
            pictureCaption.style.display = string.IsNullOrEmpty(caption) ? DisplayStyle.None : DisplayStyle.Flex;
            pictureSub.text = sub ?? "";
            pictureSub.style.display = string.IsNullOrEmpty(sub) ? DisplayStyle.None : DisplayStyle.Flex;
            bool showMeta = !empty && (!string.IsNullOrEmpty(caption) || !string.IsNullOrEmpty(sub) || (pictureExtra != null && pictureExtra.childCount > 0));
            pictureMeta.style.display = showMeta ? DisplayStyle.Flex : DisplayStyle.None;
            if (picturePlaceholder != null)
            {
                bool showPlaceholder = image == null && !string.IsNullOrEmpty(placeholder);
                picturePlaceholderText.text = placeholder ?? "";
                picturePlaceholder.style.display = showPlaceholder ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        // Fills the content under the title once, on the first opening.
        protected abstract void Build(VisualElement content);
        protected virtual void OnOpened() { }
        protected virtual void OnClosed() { }

        void Move(float from, float to)
        {
            fromRadius = from; toRadius = to; startedAt = Time.unscaledTime;
            moving = true; Mask(from);
            tick.Resume();
        }

        void Animate()
        {
            float t = Mathf.Clamp01((Time.unscaledTime - startedAt) / StudioTheme.IrisSeconds);
            float eased = t < .5f ? 4 * t * t * t : 1 - Mathf.Pow(-2 * t + 2, 3) / 2;
            // While it opens the window may change size: the circle still ends covering it.
            float target = IsOpen ? Cover() : toRadius;
            Mask(Mathf.Lerp(fromRadius, target, eased));
            if (t < 1) return;
            tick.Pause(); moving = false;
            if (IsOpen) Fill(); else Hidden();
        }

        // The circle around `origin`; the surface moves the other way so its content stays put on the screen.
        void Mask(float value)
        {
            radius = Mathf.Max(0, value);
            float side = radius * 2;
            style.left = origin.x - radius; style.top = origin.y - radius;
            style.width = side; style.height = side;
            var corner = new Length(radius);
            style.borderTopLeftRadius = corner; style.borderTopRightRadius = corner;
            style.borderBottomLeftRadius = corner; style.borderBottomRightRadius = corner;
            var size = Window();
            surface.style.left = radius - origin.x; surface.style.top = radius - origin.y;
            surface.style.width = size.x; surface.style.height = size.y;
        }

        // Open: the plain window rectangle, no mask while it is used.
        void Fill()
        {
            radius = Cover();
            style.left = 0; style.top = 0;
            style.width = new Length(100, LengthUnit.Percent); style.height = new Length(100, LengthUnit.Percent);
            var none = new Length(0);
            style.borderTopLeftRadius = none; style.borderTopRightRadius = none;
            style.borderBottomLeftRadius = none; style.borderBottomRightRadius = none;
            surface.style.left = 0; surface.style.top = 0;
            surface.style.width = new Length(100, LengthUnit.Percent); surface.style.height = new Length(100, LengthUnit.Percent);
        }

        void Hidden()
        {
            tick.Pause(); moving = false;
            style.display = DisplayStyle.None; style.opacity = 1;
            radius = 0;
            host.Shell.SetWindowOpen(this, false);
        }

        Vector2 Window()
        {
            var bounds = parent?.layout ?? host.Root.layout;
            float width = float.IsNaN(bounds.width) || bounds.width <= 0 ? Screen.width : bounds.width;
            float height = float.IsNaN(bounds.height) || bounds.height <= 0 ? Screen.height : bounds.height;
            return new Vector2(width, height);
        }

        // The radius that covers the window from `origin`: the distance to its farthest corner.
        float Cover()
        {
            var size = Window();
            float x = Mathf.Max(origin.x, size.x - origin.x), y = Mathf.Max(origin.y, size.y - origin.y);
            return Mathf.Sqrt(x * x + y * y) + 1;
        }

        // A label right under a heading starts where the heading's own space ends, like every other section's first row.
        // USS cannot see what comes before an element, so the label gets a class (create-label--first): without it the
        // two margins add up (Settings: "Piko language" sat 40 px under its heading, the other first rows 12 px).
        static void TightenUnderHeadings(VisualElement content)
        {
            VisualElement previous = null;
            foreach (var child in content.Children())
            {
                if (previous != null && previous.ClassListContains("iris-kicker") && child.ClassListContains("create-label"))
                    child.AddToClassList("create-label--first");
                previous = child;
            }
        }

        // The pieces both windows are made of.
        protected void AddHeaderButton(VisualElement button)
        {
            if (button == null) return;
            button.style.marginRight = 12;
            titleActions.Insert(0, button);
        }

        protected static Label Kicker(string text) => Text(text, "iris-kicker");

        protected static Button Plain(string text, string className, Action click)
        {
            var button = new Button(click) { text = text };
            button.AddToClassList(className);
            return button;
        }

        // Two or more choices side by side; the chosen one is highlighted (iris-segment--on).
        protected static Button[] Segments(VisualElement parent, Action<int> chosen, params string[] choices)
        {
            var row = Box("iris-segments"); parent.Add(row);
            var buttons = new Button[choices.Length];
            for (int i = 0; i < choices.Length; i++)
            {
                int index = i;
                buttons[i] = Plain(choices[i], "iris-segment", () => chosen(index));
                row.Add(buttons[i]);
            }
            return buttons;
        }

        protected static void Select(Button[] segments, int index)
        {
            for (int i = 0; i < segments.Length; i++) segments[i].EnableInClassList("iris-segment--on", i == index);
        }

        protected static VisualElement Box(string className)
        {
            var box = new VisualElement(); box.AddToClassList(className); return box;
        }

        protected static Label Text(string text, string className)
        {
            var label = new Label(text) { pickingMode = PickingMode.Ignore };
            label.AddToClassList(className); return label;
        }

        const int ScrimWidth = 2, ScrimHeight = 64;
        static Texture2D scrim;

        // Frees the shared scrim texture when the app closes.
        public static void Release()
        {
            if (scrim == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(scrim);
            else UnityEngine.Object.DestroyImmediate(scrim);
            scrim = null;
        }

        internal static Texture2D ScrimTexture()
        {
            if (scrim != null) return scrim;
            bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
            var pixels = new Color32[ScrimWidth * ScrimHeight];
            for (int row = 0; row < ScrimHeight; row++)
            {
                // Texture rows start at the bottom; t goes from 0 at the top edge to 1 at the bottom edge.
                float t = 1f - (row + .5f) / ScrimHeight;
                float alpha = t * t * (3f - 2f * t) * .82f;
                if (linear) alpha = 1f - Mathf.Pow(1f - alpha, 2.2f);
                var pixel = new Color32(7, 8, 13, (byte)Mathf.RoundToInt(Mathf.Clamp01(alpha) * 255));
                for (int col = 0; col < ScrimWidth; col++) pixels[row * ScrimWidth + col] = pixel;
            }
            scrim = new Texture2D(ScrimWidth, ScrimHeight, TextureFormat.RGBA32, false)
            {
                name = "Iris picture scrim", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };
            scrim.SetPixels32(pixels);
            scrim.Apply(false, true);
            return scrim;
        }

        static Focusable FirstControl(VisualElement scope)
        {
            foreach (var child in scope.Children())
            {
                if (child.resolvedStyle.display == DisplayStyle.None || !child.enabledInHierarchy) continue;
                if (child.focusable && child.canGrabFocus && (child is Button || child is TextField || child is Toggle)) return child;
                var inner = FirstControl(child);
                if (inner != null) return inner;
            }
            return null;
        }
    }
}
