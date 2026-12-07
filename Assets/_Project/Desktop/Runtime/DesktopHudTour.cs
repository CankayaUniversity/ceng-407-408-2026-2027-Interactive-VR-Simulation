using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace WorkplaceStudio.Desktop
{
    // Developer aid: "WorkplaceStudio.exe --hud-tour <folder>" walks through the main screens
    // (dashboard, nursing room, a hotspot, the pump training room, the editor) and saves a
    // screenshot of each, so interface changes can be compared without clicking by hand.
    public sealed partial class DesktopBootstrap
    {
        static string HudTourFolder()
        {
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "--hud-tour");
            return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
        }

        void StartHudTourIfRequested()
        {
            var folder = HudTourFolder();
            if (folder != null) StartCoroutine(HudTour(Path.GetFullPath(folder)));
        }

        IEnumerator HudTour(string folder)
        {
            Directory.CreateDirectory(folder);
            IEnumerator Wait(float seconds, Func<bool> until = null)
            {
                float end = Time.realtimeSinceStartup + seconds;
                while (Time.realtimeSinceStartup < end && (until == null || !until())) yield return null;
            }
            IEnumerator Shot(string name)
            {
                yield return Wait(.3f);
                ScreenCapture.CaptureScreenshot(Path.Combine(folder, name + ".png"));
                yield return null; yield return null;
                Debug.Log("HUD tour: " + name);
            }
            bool Press(string text, VisualElement scope = null)
            {
                var button = (scope ?? root).Query<Button>().ToList().FirstOrDefault(b => b.text == text && b.resolvedStyle.display != DisplayStyle.None);
                if (button == null) { Debug.LogWarning("HUD tour: no button " + text); return false; }
                button.Focus();
                using (var evt = NavigationSubmitEvent.GetPooled()) button.SendEvent(evt);
                return true;
            }

            yield return Wait(1.5f);
            yield return Shot("01-dashboard");

            var open = root.Q(className: "environment-card")?.Q<Button>();
            if (open != null)
            {
                open.Focus();
                using (var evt = NavigationSubmitEvent.GetPooled()) open.SendEvent(evt);
            }
            yield return Wait(90f, () => navigation.Ready && !busy);
            yield return Wait(1.5f);
            yield return Shot("02-environment");

            if (Press("• Infusion pump"))
            {
                yield return Wait(2.5f);
                yield return Shot("03-hotspot");
                if (Press("Training", inspector))
                {
                    yield return Wait(15f, () => equipmentPractice != null && !busy);
                    yield return Wait(1.5f);
                    yield return Shot("04-training");
                    Press("←  Back to environment");
                    yield return Wait(1f);
                }
            }
            if (Press("Editor"))
            {
                yield return Wait(1f);
                yield return Shot("05-editor");
            }
            File.WriteAllText(Path.Combine(folder, "done.txt"), DateTime.Now.ToString("s"));
        }
    }
}
