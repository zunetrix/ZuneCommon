using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace ZuneCommon.Util;

/// <summary>Shell helpers (open files, folders, links) and user32/dwmapi/psapi interop.</summary>
public static class WindowsApi {
    public const int WM_CLOSE = 0x10;
    public const uint MAPVK_VK_TO_VSC = 0;
    public const uint WM_KEYDOWN = 0x0100;
    public const uint WM_KEYUP = 0x0101;
    public const int SM_CXSCREEN = 0;
    public const int SM_CYSCREEN = 1;
    /// <summary>Work area of the primary monitor (screen minus task bar).</summary>
    public const uint SPI_GETWORKAREA = 0x0030;
    /// <summary>Windows 10+: window bounds without the drop shadow.</summary>
    public const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
    public const uint MONITORINFOF_PRIMARY = 0x00000001;

    /// <summary>Values of the nCmdShow parameter of <see cref="ShowWindow(IntPtr, ShowWindowCommand)"/>.</summary>
    public enum ShowWindowCommand {
        /// <summary>Hides the window and activates another window.</summary>
        SW_HIDE = 0,
        /// <summary>Activates and displays the window, restoring it from minimized or maximized.</summary>
        SW_SHOWNORMAL = 1,
        /// <summary>Activates the window and displays it minimized.</summary>
        SW_SHOWMINIMIZED = 2,
        /// <summary>Activates the window and displays it maximized.</summary>
        SW_SHOWMAXIMIZED = 3,
        /// <summary>Displays the window in its most recent size and position, without activating it.</summary>
        SW_SHOWNOACTIVATE = 4,
        /// <summary>Activates the window and displays it in its current size and position.</summary>
        SW_SHOW = 5,
        /// <summary>Minimizes the window and activates the next top-level window in the Z order.</summary>
        SW_MINIMIZE = 6,
        /// <summary>Displays the window minimized, without activating it.</summary>
        SW_SHOWMINNOACTIVE = 7,
        /// <summary>Displays the window in its current size and position, without activating it.</summary>
        SW_SHOWNA = 8,
        /// <summary>Activates and displays the window, restoring it from minimized or maximized.</summary>
        SW_RESTORE = 9,
        /// <summary>Uses the show state of the STARTUPINFO given to CreateProcess.</summary>
        SW_SHOWDEFAULT = 10,
        /// <summary>Minimizes the window even if its thread is not responding.</summary>
        SW_FORCEMINIMIZE = 11,
    }

    #region Shell

    public static void ExecuteCmd(string fileName, string? args = null) {
        var processStartInfo = args is null
            ? new ProcessStartInfo(fileName)
            : new ProcessStartInfo(fileName, args);
        processStartInfo.UseShellExecute = true;

        Process.Start(processStartInfo);
    }

    public static void OpenFolder(string folderPath) {
        try {
            if (!Directory.Exists(folderPath)) return;

            ExecuteCmd(folderPath);
        } catch (Exception e) {
            ZuneCommonServices.Log.Error(e, $"Failed to open folder {folderPath}");
        }
    }

    public static void OpenFile(string filePath) {
        try {
            if (!File.Exists(filePath)) return;

            ExecuteCmd(filePath);
        } catch (Exception e) {
            ZuneCommonServices.Log.Error(e, $"Failed to open file {filePath}");
        }
    }

    /// <summary>Opens Explorer with the file selected.</summary>
    public static void OpenFileLocation(string filePath) {
        try {
            if (!File.Exists(filePath)) return;

            ExecuteCmd("explorer.exe", $"/select,\"{filePath}\"");
        } catch (Exception e) {
            ZuneCommonServices.Log.Error(e, $"Failed to open file location {filePath}");
        }
    }

    public static void OpenUrl(string url) {
        try {
            ExecuteCmd(url);
        } catch (Exception e) {
            ZuneCommonServices.Log.Error(e, $"Failed to open url {url}");
        }
    }

    #endregion

    #region Windows

    [DllImport("user32.dll")] public static extern int SetWindowText(IntPtr hWnd, string text);

    [DllImport("user32.dll")] public static extern int SendMessage(IntPtr hWnd, int wMsg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool PostMessage(nint hWnd, uint Msg, nint wParam, nint lParam);

    public delegate bool EnumWindowsProc(nint hwnd, nint lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, nint lParam);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern int GetWindowThreadProcessId(nint hWnd, out int lpdwProcessId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern int GetClassName(nint hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    public static extern nint GetForegroundWindow();

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool MoveWindow(IntPtr hWnd, int X, int Y, int nWidth, int nHeight, bool bRepaint);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT {
        public int Left, Top, Right, Bottom;
        public int Width => Right - Left;
        public int Height => Bottom - Top;
    }

    [DllImport("dwmapi.dll")]
    public static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out RECT pvAttribute, int cbAttribute);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool ShowWindow(IntPtr hWnd, ShowWindowCommand nCmdShow);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool ShowWindowAsync(IntPtr hWnd, ShowWindowCommand nCmdShow);

    /// <summary>True when the window is minimized.</summary>
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool IsIconic(IntPtr hWnd);

    /// <summary>True when the window is maximized.</summary>
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool IsZoomed(IntPtr hWnd);

    #endregion

    #region Keyboard

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetKeyboardState(byte[] lpKeyState);

    [DllImport("user32.dll")]
    public static extern uint MapVirtualKey(uint uCode, uint uMapType);

    #endregion

    #region Monitors

    [DllImport("user32.dll")]
    public static extern int GetSystemMetrics(int nIndex);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SystemParametersInfo(uint uiAction, uint uiParam, out RECT pvParam, uint fWinIni);

    public delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdcMonitor, ref RECT lprcMonitor, IntPtr dwData);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip, MonitorEnumProc lpfnEnum, IntPtr dwData);

    [StructLayout(LayoutKind.Sequential)]
    public struct MONITORINFO {
        public uint cbSize;
        /// <summary>Full monitor bounds.</summary>
        public RECT rcMonitor;
        /// <summary>Work area (excludes the task bar).</summary>
        public RECT rcWork;
        public uint dwFlags;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    /// <summary>Returns all monitors, primary first, then left to right.</summary>
    public static List<MONITORINFO> EnumerateMonitors() {
        var list = new List<MONITORINFO>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (hMonitor, hdc, ref rect, data) => {
            var info = new MONITORINFO { cbSize = (uint)Marshal.SizeOf<MONITORINFO>() };
            if (GetMonitorInfo(hMonitor, ref info))
                list.Add(info);
            return true;
        }, IntPtr.Zero);
        list.Sort((a, b) => {
            bool ap = (a.dwFlags & MONITORINFOF_PRIMARY) != 0;
            bool bp = (b.dwFlags & MONITORINFOF_PRIMARY) != 0;
            if (ap != bp) return ap ? -1 : 1;
            return a.rcMonitor.Left.CompareTo(b.rcMonitor.Left);
        });
        return list;
    }

    #endregion

    #region Memory

    [DllImport("psapi.dll")]
    private static extern bool EmptyWorkingSet(IntPtr hProcess);

    /// <summary>Trims the working set of every running process with this name (e.g. "ffxiv_dx11" for the game clients).</summary>
    /// <param name="processName">Process name without the ".exe" extension.</param>
    public static void FreeProcessWorkingMemory(string processName) {
        foreach (var process in Process.GetProcessesByName(processName)) {
            try {
                var before = process.WorkingSet64 / 1024 / 1024;
                if (EmptyWorkingSet(process.Handle)) {
                    process.Refresh();
                    ZuneCommonServices.Log.Information($"Process ({process.Id}): {before} MB -> {process.WorkingSet64 / 1024 / 1024} MB");
                }
            } catch (Exception ex) {
                ZuneCommonServices.Log.Error(ex, $"Could not trim the working set of process {process.Id}");
            } finally {
                process.Dispose();
            }
        }
    }

    #endregion
}
