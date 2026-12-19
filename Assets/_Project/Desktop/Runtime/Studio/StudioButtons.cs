using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace WorkplaceStudio.Desktop
{
    // Shared Studio buttons: four text variants (primary, secondary, tertiary, danger), icon-only buttons, and lock state.
    public static class StudioButtons
    {
        sealed class IconState
        {
            public StudioIconKind? Original;
            public StudioIconKind? Current;
            public bool Locked;
            public bool Registered;
        }

        public static Button Make(string text, string variant, Action click, StudioIconKind? icon = null, string name = null)
        {
            if (variant != "primary" && variant != "secondary" && variant != "tertiary" && variant != "danger")
                throw new ArgumentException("Unknown button variant: " + variant, nameof(variant));
            var button = new Button(click) { text = text ?? "" };
            if (!string.IsNullOrEmpty(name)) button.name = name;
            button.AddToClassList("btn");
            button.AddToClassList("btn--" + variant);
            // Leading icons are painted directly on the button: child elements disable UI Toolkit's text measurement.
            if (icon is StudioIconKind kind)
            {
                var state = new IconState { Original = kind, Current = kind };
                button.userData = state;
                button.AddToClassList("btn--with-icon");
                HookPaint(button, state);
            }
            return button;
        }

        public static Button Icon(StudioIconKind icon, string tooltip, Action click, string name = null)
        {
            var button = new Button(click);
            if (tooltip != null) button.tooltip = tooltip;
            if (!string.IsNullOrEmpty(name)) button.name = name;
            button.AddToClassList("btn");
            button.AddToClassList("btn--icon");
            var glyph = new StudioIcon(icon, 18) { pickingMode = PickingMode.Ignore };
            glyph.AddToClassList("btn__icon");
            button.Add(glyph);
            return button;
        }

        // Disables the button and, on primary buttons, swaps the painted icon to Lock while locked.
        public static void Lock(Button button, bool locked)
        {
            if (button == null) return;
            button.SetEnabled(!locked);
            if (!button.ClassListContains("btn--primary")) return;
            if (!(button.userData is IconState state))
            {
                if (!locked) return;
                state = new IconState();
                button.userData = state;
            }
            HookPaint(button, state);
            if (locked == state.Locked) return;
            state.Locked = locked;
            if (locked)
            {
                state.Current = StudioIconKind.Lock;
                button.AddToClassList("btn--with-icon");
            }
            else
            {
                state.Current = state.Original;
                button.EnableInClassList("btn--with-icon", state.Original.HasValue);
            }
            button.MarkDirtyRepaint();
        }

        internal static StudioIconKind? CurrentIcon(Button button) =>
            button?.userData is IconState state ? state.Current : button?.Q<StudioIcon>()?.Kind;

        static void HookPaint(Button button, IconState state)
        {
            if (state.Registered) return;
            state.Registered = true;
            button.RegisterCallback<CustomStyleResolvedEvent>(_ => button.MarkDirtyRepaint());
            button.generateVisualContent += ctx =>
            {
                if (!(state.Current is StudioIconKind kind)) return;
                float height = button.resolvedStyle.height;
                if (!(height > 0)) return;
                float left = button.ClassListContains("btn--home") ? 20f
                    : button.ClassListContains("btn--nav") ? (button.ClassListContains("is-current") ? 24f : 12f)
                    : 16f;
                StudioIcon.Paint(ctx.painter2D, kind, new Vector2(left, (height - 18f) * .5f), 18f, button.resolvedStyle.color);
            };
        }
    }
}
