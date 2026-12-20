using System;
using System.Runtime.InteropServices;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    public static class WindowsFileDialog
    {
        public static string Open(bool project = false) => project
            ? SelectFile("Open training project", "Training project\0project.json\0\0")
            : SelectFile("Open local GLB model", "GLB 2.0 model\0*.glb\0\0");

        public static string OpenPhoto() => SelectFile("Choose a workplace photo", "Photos\0*.jpg;*.jpeg;*.png;*.webp\0\0");

        public static string OpenSceneEngine() => SelectFile(@"Locate the scene engine (ai-scene-generator\web\engine.py)", "Scene engine\0engine.py\0\0");

        public static string OpenVideo() => SelectFile("Choose a hotspot video", "Video files\0" + HotspotVideo.FileFilter + "\0\0");

        public static string OpenRoomVideo() => SelectFile("Choose a video of one room", "Videos\0*.mp4;*.mov\0\0");

        static string SelectFile(string title, string filter)
        {
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
            const int capacity = 32768;
            var fileBuffer = Marshal.AllocHGlobal(capacity * sizeof(char));
            IntPtr filterBuffer = IntPtr.Zero;
            try
            {
                Marshal.WriteInt16(fileBuffer, 0);
                filterBuffer = Marshal.StringToHGlobalUni(filter);
                var dialog = new OpenFileName
                {
                    size = Marshal.SizeOf<OpenFileName>(), owner = GetActiveWindow(),
                    filter = filterBuffer, file = fileBuffer, maxFile = capacity,
                    title = title,
                    flags = 0x00080000 | 0x00001000 | 0x00000800 | 0x00000008 | 0x02000000
                };
                if (GetOpenFileName(ref dialog)) return Marshal.PtrToStringUni(fileBuffer);
                uint error = CommDlgExtendedError();
                if (error != 0) throw new InvalidOperationException($"Windows could not open the file picker (0x{error:X4}).");
                return null;
            }
            finally
            {
                Marshal.FreeHGlobal(filterBuffer);
                Marshal.FreeHGlobal(fileBuffer);
            }
#else
            throw new PlatformNotSupportedException("This release supports Windows.");
#endif
        }
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct OpenFileName
        {
            public int size; public IntPtr owner, instance, filter, customFilter; public int maxCustomFilter, filterIndex;
            public IntPtr file; public int maxFile; public IntPtr fileTitle; public int maxFileTitle;
            public string initialDirectory, title; public int flags; public short fileOffset, fileExtension;
            public string defaultExtension; public IntPtr customData, hook; public string templateName;
            public IntPtr reserved; public int reservedCount, flagsEx;
        }
        [DllImport("comdlg32.dll", EntryPoint = "GetOpenFileNameW", CharSet = CharSet.Unicode, ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool GetOpenFileName(ref OpenFileName value);
        [DllImport("comdlg32.dll")] static extern uint CommDlgExtendedError();
        [DllImport("user32.dll")] static extern IntPtr GetActiveWindow();
#endif
    }
}
