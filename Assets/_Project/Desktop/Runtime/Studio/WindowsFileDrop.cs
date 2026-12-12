using System;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;

namespace WorkplaceStudio.Desktop
{
    // Files dropped onto the Studio window from Explorer (spec "Create penceresi": a photo can be dragged in). Only in
    // the Windows player: the window accepts files (DragAcceptFiles) and its window procedure is wrapped
    // (SetWindowLongPtr GWLP_WNDPROC) to catch WM_DROPFILES; every other message goes on to Unity's own procedure
    // untouched. The files are queued and handed out on the main thread by Poll, which Studio calls every frame.
    public static class WindowsFileDrop
    {
        static readonly ConcurrentQueue<string[]> dropped = new ConcurrentQueue<string[]>();

        public static event Action<string[]> Dropped;
        public static bool Enabled { get; private set; }

        public static void Poll()
        {
            while (dropped.TryDequeue(out var files)) Dropped?.Invoke(files);
        }

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        const int GWLP_WNDPROC = -4;
        const uint WM_DROPFILES = 0x0233;
        delegate IntPtr WindowProcedure(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
        delegate bool WindowVisitor(IntPtr window, IntPtr data);
        // Kept in a field: the procedure must outlive every message Windows sends while it is installed.
        static WindowProcedure procedure;
        static IntPtr window, previous;

        public static void Enable()
        {
            if (Enabled) return;
            try
            {
                window = MainWindow();
                if (window == IntPtr.Zero) { Debug.LogWarning("Dropping files onto the window is off: the window was not found."); return; }
                procedure = Procedure;
                previous = SetWindowLongPtr(window, GWLP_WNDPROC, Marshal.GetFunctionPointerForDelegate(procedure));
                if (previous == IntPtr.Zero) { procedure = null; Debug.LogWarning("Dropping files onto the window is off: Windows refused the hook."); return; }
                DragAcceptFiles(window, true);
                Enabled = true;
            }
            catch (Exception error) { Debug.LogWarning("Dropping files onto the window is off: " + error.Message); }
        }

        public static void Disable()
        {
            if (!Enabled) return;
            Enabled = false;
            try
            {
                DragAcceptFiles(window, false);
                SetWindowLongPtr(window, GWLP_WNDPROC, previous);
            }
            catch (Exception error) { Debug.LogWarning("Could not unhook the window: " + error.Message); }
        }

        [AOT.MonoPInvokeCallback(typeof(WindowProcedure))]
        static IntPtr Procedure(IntPtr hWnd, uint message, IntPtr wParam, IntPtr lParam)
        {
            if (message != WM_DROPFILES) return CallWindowProc(previous, hWnd, message, wParam, lParam);
            try { dropped.Enqueue(Files(wParam)); }
            catch (Exception) { }
            finally { DragFinish(wParam); }
            return IntPtr.Zero;
        }

        static string[] Files(IntPtr drop)
        {
            uint count = DragQueryFile(drop, 0xFFFFFFFF, null, 0);
            var files = new string[count];
            for (uint i = 0; i < count; i++)
            {
                var name = new StringBuilder((int)DragQueryFile(drop, i, null, 0) + 1);
                DragQueryFile(drop, i, name, (uint)name.Capacity);
                files[i] = name.ToString();
            }
            return files;
        }

        // The visible Unity window of this process. The search is a static method so it also runs under IL2CPP.
        static uint searchProcess;
        static IntPtr searchFound;

        static IntPtr MainWindow()
        {
            searchProcess = (uint)System.Diagnostics.Process.GetCurrentProcess().Id; searchFound = IntPtr.Zero;
            EnumWindows(Visit, IntPtr.Zero);
            return searchFound;
        }

        [AOT.MonoPInvokeCallback(typeof(WindowVisitor))]
        static bool Visit(IntPtr candidate, IntPtr data)
        {
            GetWindowThreadProcessId(candidate, out uint owner);
            if (owner != searchProcess || !IsWindowVisible(candidate)) return true;
            var name = new StringBuilder(64);
            GetClassName(candidate, name, name.Capacity);
            if (name.ToString() != "UnityWndClass") return true;
            searchFound = candidate;
            return false;
        }

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetWindowLongPtr(IntPtr window, int index, IntPtr value);
        [DllImport("user32.dll", EntryPoint = "CallWindowProcW")] static extern IntPtr CallWindowProc(IntPtr previous, IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] static extern bool EnumWindows(WindowVisitor visit, IntPtr data);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetClassNameW")] static extern int GetClassName(IntPtr window, StringBuilder name, int capacity);
        [DllImport("shell32.dll")] static extern void DragAcceptFiles(IntPtr window, bool accept);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "DragQueryFileW")] static extern uint DragQueryFile(IntPtr drop, uint index, StringBuilder file, uint capacity);
        [DllImport("shell32.dll")] static extern void DragFinish(IntPtr drop);
#else
        // The editor has its own window procedure and its own drag and drop: nothing to do there.
        public static void Enable() { }
        public static void Disable() { }
#endif
    }
}
