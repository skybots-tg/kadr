using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Interop;

namespace Kadr.Core
{
    /// <summary>
    /// Gives the keyboard back to the window the user came from. Left to itself, Windows looks for the next window
    /// starting from one of our hidden helper windows, which sit right below the user's window: it skips that one and
    /// brings up whatever happens to be second (a messenger, usually).
    /// </summary>
    public static class FocusReturn
    {
        /// <summary>
        /// Call right before closing: we may still hand the foreground over while it is ours.
        /// Does nothing when the user has already switched to another program.
        /// </summary>
        public static void Before(ICollection<IntPtr> closing, IntPtr previous = default)
        {
            if (App.Exiting || !closing.Contains(Native.GetForegroundWindow())) return;
            if (closing.Contains(previous) || !CanTakeFocus(previous)) previous = NextBelow(closing);
            if (previous != IntPtr.Zero) Native.SetForegroundWindow(previous);
        }

        /// <summary>For ordinary windows: focus goes to the one right below when this one closes.</summary>
        public static void OnClose(Window w) => w.Closing += (_, e) =>
        {
            if (!e.Cancel) Before(new[] { new WindowInteropHelper(w).Handle });
        };

        // a capture started from the tray comes "from" the taskbar, but the user's place is the window behind it
        static readonly HashSet<string> Taskbar = new() { "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "NotifyIconOverflowWindow", "TopLevelWindowForOverflowXamlIsland" };

        static bool CanTakeFocus(IntPtr h) =>
            h != IntPtr.Zero && Native.IsWindowVisible(h) && !Native.IsIconic(h) && !Native.IsCloaked(h) && !Taskbar.Contains(Native.GetClass(h));

        /// <summary>The topmost ordinary window, as the user sees them stacked; the desktop when there is none.</summary>
        public static IntPtr NextBelow(ICollection<IntPtr> closing)
        {
            const long Skip = Native.WS_EX_TOPMOST | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW | Native.WS_EX_TRANSPARENT;
            IntPtr found = IntPtr.Zero;
            Native.EnumWindows((h, _) =>
            {
                if (closing.Contains(h) || !CanTakeFocus(h)) return true;
                bool desktop = h == Native.GetShellWindow();
                if (!desktop && (Native.GetExStyle(h) & Skip) != 0) return true;
                found = h;
                return false;
            }, IntPtr.Zero);
            return found;
        }
    }
}
