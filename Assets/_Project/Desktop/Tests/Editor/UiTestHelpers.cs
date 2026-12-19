#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

namespace WorkplaceStudio.Tests
{
    // Small UI helpers the play mode tests share.
    public static class UiTestHelpers
    {
        // True when the element and every ancestor take part in layout. An inline display set this frame counts
        // before the next style pass resolves it; without one the resolved display (USS rules) decides.
        public static bool IsShown(VisualElement element)
        {
            if (element == null || element.panel == null) return false;
            for (var e = element; e != null; e = e.parent)
            {
                var inline = e.style.display;
                var display = inline.keyword == StyleKeyword.Undefined ? inline.value : e.resolvedStyle.display;
                if (display == DisplayStyle.None) return false;
            }
            return true;
        }

        // Picks a row of the open ItemPicker or GenericDropdownMenu with the keyboard, as a person would.
        public static IEnumerator ChooseMenuRow(VisualElement ui, string text, string after = null)
        {
            var picker = ui.Q(className: "item-picker");
            if (picker != null)
            {
                var row = picker.Query<Button>().ToList().FirstOrDefault(b => b.text.Trim() == text && IsShown(b));
                Assert.That(row, Is.Not.Null, "The open picker has no row " + text + ": " +
                    string.Join(", ", picker.Query<Button>().ToList().Select(b => b.text)));
                row.Focus();
                using (var submit = NavigationSubmitEvent.GetPooled()) row.SendEvent(submit);
                yield return null;
                yield break;
            }
            var labels = ui.panel.visualTree.Query<Label>(className: GenericDropdownMenu.labelUssClassName).ToList();
            int start = 0;
            if (after != null)
            {
                start = labels.FindIndex(l => l.text.Trim() == after) + 1;
                Assert.That(start, Is.Positive, "The open menu has no heading " + after + ": " + string.Join(", ", labels.Select(l => l.text)));
            }
            int index = labels.FindIndex(start, l => l.text.Trim() == text);
            Assert.That(index, Is.Not.Negative, "The open menu has no row " + text + ": " + string.Join(", ", labels.Select(l => l.text)));
            var menu = labels[index].GetFirstAncestorOfType<ScrollView>().contentContainer;
            var rows = menu.Query<Label>(className: GenericDropdownMenu.labelUssClassName).ToList();
            int moves = rows.Take(rows.IndexOf(labels[index]) + 1).Count(l => l.enabledInHierarchy);
            menu.Focus();
            for (int i = 0; i < moves; i++)
                using (var evt = NavigationMoveEvent.GetPooled(Vector2.down)) menu.SendEvent(evt);
            using (var submit = NavigationSubmitEvent.GetPooled()) menu.SendEvent(submit);
            yield return null;
        }
    }
}
#endif
