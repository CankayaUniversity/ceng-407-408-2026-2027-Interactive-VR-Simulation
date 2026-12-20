using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace WorkplaceStudio.Desktop
{
    // Small popover under the top bar's "?" button showing the shared keyboard shortcut list.
    public sealed class HelpPopover
    {
        const float Gap = 8f, PopoverWidth = 320f;

        readonly VisualElement overlay;
        readonly Action<Func<bool>> pushEscape, popEscape;
        readonly Func<bool> closeHandler;
        VisualElement catcher, popover;
        Button anchor;
        Focusable opener;

        public bool IsOpen => catcher != null;

        public HelpPopover(VisualElement overlay, Action<Func<bool>> pushEscape, Action<Func<bool>> popEscape)
        {
            this.overlay = overlay ?? throw new ArgumentNullException(nameof(overlay));
            this.pushEscape = pushEscape ?? throw new ArgumentNullException(nameof(pushEscape));
            this.popEscape = popEscape ?? throw new ArgumentNullException(nameof(popEscape));
            closeHandler = () => { if (!IsOpen) return false; Close(); return true; };
        }

        public void Toggle(Button anchor)
        {
            if (IsOpen) Close();
            else Open(anchor);
        }

        public void Close()
        {
            if (!IsOpen) return;
            popEscape(closeHandler);
            var panel = popover?.panel ?? overlay.panel;
            var back = opener;
            opener = null;
            if (back is VisualElement element && element.panel != null && element.resolvedStyle.display != DisplayStyle.None && element.enabledInHierarchy)
                back.Focus();
            else if (panel?.focusController?.focusedElement is VisualElement focused && focused.FindCommonAncestor(popover) == popover)
                focused.Blur();
            catcher.RemoveFromHierarchy();
            catcher = null;
            popover = null;
            anchor = null;
        }

        void Open(Button anchor)
        {
            if (anchor == null || IsOpen) return;
            this.anchor = anchor;
            opener = anchor.panel?.focusController?.focusedElement ?? overlay.panel?.focusController?.focusedElement;

            catcher = new VisualElement { name = "help-catcher", pickingMode = PickingMode.Position };
            catcher.AddToClassList("help-catcher");
            catcher.RegisterCallback<PointerDownEvent>(e => { Close(); e.StopPropagation(); });

            popover = new VisualElement { name = "help-popover", focusable = true, tabIndex = 0 };
            popover.AddToClassList("help-popover");
            popover.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());

            var title = new Label("Help") { pickingMode = PickingMode.Ignore };
            title.AddToClassList("help-title");
            popover.Add(title);

            var lead = new Label("Shortcuts work in every scene.") { pickingMode = PickingMode.Ignore };
            lead.AddToClassList("help-lead");
            popover.Add(lead);

            popover.Add(StudioShortcuts.Build());

            catcher.Add(popover);
            overlay.Add(catcher);
            Place();
            catcher.RegisterCallback<GeometryChangedEvent>(_ => Place());
            pushEscape(closeHandler);
            popover.Focus();
        }

        void Place()
        {
            if (popover == null || anchor?.panel == null) return;
            var corner = overlay.WorldToLocal(new Vector2(anchor.worldBound.xMax, anchor.worldBound.yMax));
            float width = overlay.layout.width;
            if (float.IsNaN(width) || width <= 0) width = overlay.worldBound.width;
            float right = Mathf.Max(8f, Mathf.Round(width - corner.x));
            if (!float.IsNaN(width) && width > PopoverWidth + 16f && width - right < PopoverWidth + 8f)
                right = Mathf.Max(8f, Mathf.Round(width - PopoverWidth - 8f));
            popover.style.top = Mathf.Round(corner.y + Gap);
            popover.style.right = right;
        }
    }
}
