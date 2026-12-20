using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // WebView2 owns an actual child window so the official YouTube player and its
    // controls are interactive without copying browser pixels into Unity.
    sealed class YoutubeVideoHost : IDisposable
    {
        readonly IntPtr parent;
        readonly Process process;
        readonly ConcurrentQueue<string> messages = new ConcurrentQueue<string>();
        string lastBounds;

        public YoutubeVideoHost(string id)
        {
            parent = GetActiveWindow();
            if (parent == IntPtr.Zero) parent = Process.GetCurrentProcess().MainWindowHandle;
            if (parent == IntPtr.Zero) throw new InvalidOperationException("The Dryrun window was not found.");
            var player = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "HotspotVideoHost", "HotspotVideoHost.exe"));
            if (!File.Exists(player)) throw new FileNotFoundException("The YouTube player is missing. Open the complete Windows build folder.");
            var start = new ProcessStartInfo(player, parent.ToInt64().ToString(CultureInfo.InvariantCulture) + " " + id + " " + Application.identifier)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true
            };
            StudioPaths.PassTo(start);
            process = new Process { StartInfo = start };
            process.OutputDataReceived += (_, evt) => { if (evt.Data != null) messages.Enqueue(evt.Data); };
            try { process.Start(); process.BeginOutputReadLine(); }
            catch { process.Dispose(); throw; }
        }

        public bool TryRead(out string message) => messages.TryDequeue(out message);

        public void Update(bool visible, Rect surface, Rect root, bool expanded)
        {
            if (process.HasExited) throw new InvalidOperationException("The YouTube player closed. Use Open on YouTube.");
            string command = "0 0 0 0 0";
            if (visible && root.width > 0 && root.height > 0 && GetClientRect(parent, out var window))
            {
                var width = (window.Right - window.Left) / root.width;
                var height = (window.Bottom - window.Top) / root.height;
                command = FormattableString.Invariant($"{Mathf.RoundToInt((surface.x - root.x) * width)} {Mathf.RoundToInt((surface.y - root.y) * height)} {Mathf.RoundToInt(surface.width * width)} {Mathf.RoundToInt(surface.height * height)} {(expanded ? 1 : 0)}");
            }
            if (command == lastBounds) return;
            process.StandardInput.WriteLine(command);
            process.StandardInput.Flush();
            lastBounds = command;
        }

        public void Dispose()
        {
            try
            {
                if (!process.HasExited) { process.StandardInput.WriteLine("close"); process.StandardInput.Close(); }
            }
            catch (IOException) { }
            catch (InvalidOperationException) { }
            finally { process.Dispose(); }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct ClientRect { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")]
        static extern IntPtr GetActiveWindow();
        [DllImport("user32.dll")]
        static extern bool GetClientRect(IntPtr window, out ClientRect rect);
    }
}
