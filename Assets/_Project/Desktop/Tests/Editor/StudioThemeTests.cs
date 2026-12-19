#if UNITY_EDITOR
using System;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WorkplaceStudio.Desktop;

namespace WorkplaceStudio.Tests
{
    public sealed class StudioThemeTests
    {
        [TearDown] public void RestoreDarkTheme() => StudioTheme.Apply(new VisualElement(), true);

        [Test] public void ApplyTogglesClassesDarkPropertyAndChangedEvent()
        {
            var root = new VisualElement();
            StudioTheme.Apply(root, true);
            int changes = 0;
            Action count = () => changes++;
            StudioTheme.Changed += count;
            try
            {
                StudioTheme.Apply(root, false);
                Assert.That(StudioTheme.Dark, Is.False);
                Assert.That(root.ClassListContains("theme-light"), Is.True);
                Assert.That(root.ClassListContains("theme-dark"), Is.False);
                Assert.That(changes, Is.EqualTo(1));

                StudioTheme.Apply(root, false);
                Assert.That(changes, Is.EqualTo(1));

                StudioTheme.Toggle();
                Assert.That(StudioTheme.Dark, Is.True);
                Assert.That(root.ClassListContains("theme-dark"), Is.True);
                Assert.That(root.ClassListContains("theme-light"), Is.False);
                Assert.That(changes, Is.EqualTo(2));
            }
            finally { StudioTheme.Changed -= count; }
        }

        [Test] public void ThemePaletteHasWcagContrastAndDistinctPages()
        {
            var root = new VisualElement();
            StudioTheme.Apply(root, false);
            var lightPage = StudioTheme.Page;
            AssertContrast(StudioTheme.Text, StudioTheme.Page, "light Text/Page");
            AssertContrast(StudioTheme.Text2, StudioTheme.Page, "light Text2/Page");
            AssertContrast(StudioTheme.Text3, StudioTheme.Page, "light Text3/Page");
            AssertContrast(StudioTheme.OnAccent, StudioTheme.Accent, "light OnAccent/Accent");

            StudioTheme.Apply(root, true);
            var darkPage = StudioTheme.Page;
            AssertContrast(StudioTheme.Text, StudioTheme.Page, "dark Text/Page");
            AssertContrast(StudioTheme.Text2, StudioTheme.Page, "dark Text2/Page");
            AssertContrast(StudioTheme.Text3, StudioTheme.Page, "dark Text3/Page");
            AssertContrast(StudioTheme.OnAccent, StudioTheme.Accent, "dark OnAccent/Accent");

            Assert.That(lightPage, Is.Not.EqualTo(darkPage));
        }

        [Test] public void AllIconsAndThresholdMarkConstructCleanly()
        {
            var kinds = (StudioIconKind[])Enum.GetValues(typeof(StudioIconKind));
            Assert.That(StudioIcon.DefinitionCount, Is.EqualTo(kinds.Length));
            foreach (var kind in kinds)
            {
                var icon = new StudioIcon(kind);
                Assert.That(icon.Kind, Is.EqualTo(kind));
                Assert.That(icon.ClassListContains("studio-icon"), Is.True);
            }
            var mark = new ThresholdMark(22);
            Assert.That(mark.ClassListContains("threshold-mark"), Is.True);
        }

        [Test] public void TextButtonsPaintIconsWithoutChildElements()
        {
            var withIcon = StudioButtons.Make("Create scene", "primary", null, StudioIconKind.Create);
            Assert.That(withIcon.childCount, Is.EqualTo(0));
            Assert.That(withIcon.ClassListContains("btn--with-icon"), Is.True);
            Assert.That(StudioButtons.CurrentIcon(withIcon), Is.EqualTo(StudioIconKind.Create));
            StudioButtons.Lock(withIcon, true);
            Assert.That(withIcon.childCount, Is.EqualTo(0));
            Assert.That(withIcon.enabledSelf, Is.False);
            Assert.That(StudioButtons.CurrentIcon(withIcon), Is.EqualTo(StudioIconKind.Lock));
            StudioButtons.Lock(withIcon, false);
            Assert.That(withIcon.childCount, Is.EqualTo(0));
            Assert.That(withIcon.enabledSelf, Is.True);
            Assert.That(StudioButtons.CurrentIcon(withIcon), Is.EqualTo(StudioIconKind.Create));

            var plainPrimary = StudioButtons.Make("Save key", "primary", null);
            Assert.That(plainPrimary.childCount, Is.EqualTo(0));
            Assert.That(plainPrimary.ClassListContains("btn--with-icon"), Is.False);
            Assert.That(StudioButtons.CurrentIcon(plainPrimary), Is.Null);
            StudioButtons.Lock(plainPrimary, true);
            Assert.That(plainPrimary.childCount, Is.EqualTo(0));
            Assert.That(plainPrimary.ClassListContains("btn--with-icon"), Is.True);
            Assert.That(StudioButtons.CurrentIcon(plainPrimary), Is.EqualTo(StudioIconKind.Lock));
            StudioButtons.Lock(plainPrimary, false);
            Assert.That(plainPrimary.childCount, Is.EqualTo(0));
            Assert.That(plainPrimary.ClassListContains("btn--with-icon"), Is.False);
            Assert.That(StudioButtons.CurrentIcon(plainPrimary), Is.Null);

            var iconOnly = StudioButtons.Icon(StudioIconKind.Sun, "Switch theme", null);
            Assert.That(iconOnly.Q<StudioIcon>()?.Kind, Is.EqualTo(StudioIconKind.Sun));
            Assert.That(StudioButtons.CurrentIcon(iconOnly), Is.EqualTo(StudioIconKind.Sun));
        }

        static void AssertContrast(Color foreground, Color background, string label)
        {
            double l1 = Luminance(foreground), l2 = Luminance(background);
            double ratio = (Math.Max(l1, l2) + 0.05) / (Math.Min(l1, l2) + 0.05);
            Assert.That(ratio, Is.GreaterThanOrEqualTo(4.5), label);
        }

        static double Luminance(Color c)
        {
            double Channel(float v) => v <= 0.04045f ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
            return 0.2126 * Channel(c.r) + 0.7152 * Channel(c.g) + 0.0722 * Channel(c.b);
        }
    }
}
#endif
