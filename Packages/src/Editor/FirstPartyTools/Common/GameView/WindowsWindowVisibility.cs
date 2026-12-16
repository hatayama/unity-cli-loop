using System;
using System.Runtime.InteropServices;

using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Hides top-level windows of the current process through the Win32 API. Windows only.
    /// </summary>
    // Why Win32: Unity has no API that hides an Editor window while keeping it alive; closing it is the only
    // managed option, and a closed window no longer serves as a render host.
    internal static class WindowsWindowVisibility
    {
        private const int SW_HIDE = 0;

        /// <summary>
        /// Hides every top-level window of the current process whose title is exactly windowTitle.
        /// </summary>
        /// <returns>The number of matching windows, whether or not they were visible before the call</returns>
        internal static int HideCurrentProcessWindows(string windowTitle)
        {
            Debug.Assert(!string.IsNullOrEmpty(windowTitle), "windowTitle must not be empty");

            uint currentProcessId = GetCurrentProcessId();
            int matchCount = 0;
            IntPtr window = FindWindowExW(IntPtr.Zero, IntPtr.Zero, null, windowTitle);
            while (window != IntPtr.Zero)
            {
                // Why check the process: the title search covers every process on the desktop, and another
                // Editor may own a window with the same title.
                GetWindowThreadProcessId(window, out uint ownerProcessId);
                if (ownerProcessId == currentProcessId)
                {
                    matchCount++;
                    HideIfVisible(window);
                }

                window = FindWindowExW(IntPtr.Zero, window, null, windowTitle);
            }

            return matchCount;
        }

        private static void HideIfVisible(IntPtr window)
        {
            if (!IsWindowVisible(window))
            {
                return;
            }

            ShowWindow(window, SW_HIDE);
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindowExW(IntPtr parentWindow, IntPtr childAfter, string className, string windowName);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsWindowVisible(IntPtr window);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ShowWindow(IntPtr window, int showCommand);

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentProcessId();
    }
}
