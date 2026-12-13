using UnityEngine;

namespace WorkplaceStudio.Desktop
{
    // F11 and ⋯ → Full screen: which mode the next press sets. A maximized window is still a window (Windows reports
    // it as MaximizedWindow): F11 takes it to the whole display, and the next F11 brings it back maximized.
    public static class FullScreenToggle
    {
        public static bool IsFullScreen(FullScreenMode mode) =>
            mode == FullScreenMode.FullScreenWindow || mode == FullScreenMode.ExclusiveFullScreen;

        // The mode F11 sets: the whole display from a window, the window it came from out of full screen.
        public static FullScreenMode Next(FullScreenMode now, FullScreenMode window) =>
            IsFullScreen(now) ? window : FullScreenMode.FullScreenWindow;
    }
}
