using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace ZuneCommon.Util;

/// <summary>Shell helpers (open files, folders, links) and user32/dwmapi/psapi/kernel32/ntdll interop.</summary>
public static unsafe class WindowsApi {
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

    /// <summary>Whether the window in the foreground belongs to this process (the game, for a plugin).</summary>
    public static bool IsOwnProcessForeground() {
        GetWindowThreadProcessId(GetForegroundWindow(), out var pid);
        return pid == Environment.ProcessId;
    }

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

    /// <summary>The key's physical state now: bit 0x8000 set while it is down. Works for any window in the foreground.</summary>
    [DllImport("user32.dll")]
    public static extern short GetAsyncKeyState(int vKey);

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

    #region Handles

    /// <summary>Pseudo-handle for the current process, as returned by GetCurrentProcess.</summary>
    public static readonly nint CurrentProcessHandle = -1;

    /// <summary>NTSTATUS: the buffer is too small; the call reports the size it needs.</summary>
    public const uint STATUS_INFO_LENGTH_MISMATCH = 0xC0000004;

    /// <summary>PROCESSINFOCLASS ProcessHandleInformation (Windows 8+): the handles of one process only.</summary>
    public const int ProcessHandleInformation = 51;

    /// <summary>OBJECT_INFORMATION_CLASS ObjectNameInformation: the object's name.</summary>
    public const int ObjectNameInformation = 1;

    /// <summary>OBJECT_INFORMATION_CLASS ObjectTypeInformation: the object's type name ("Mutant", "File", "Event"...).</summary>
    public const int ObjectTypeInformation = 2;

    [StructLayout(LayoutKind.Sequential)]
    public struct PROCESS_HANDLE_TABLE_ENTRY_INFO {
        public nint HandleValue;
        public nuint HandleCount;
        public nuint PointerCount;
        public uint GrantedAccess;
        public uint ObjectTypeIndex;
        public uint HandleAttributes;
        public uint Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PROCESS_HANDLE_SNAPSHOT_INFORMATION {
        public nuint NumberOfHandles;
        public nuint Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct UNICODE_STRING {
        /// <summary>Length in bytes, without the terminating null.</summary>
        public ushort Length;
        public ushort MaximumLength;
        public byte* Buffer;
    }

    /// <summary>Undocumented ntdll API. Returns an NTSTATUS (negative on failure).</summary>
    [DllImport("ntdll.dll", ExactSpelling = true)]
    public static extern int NtQueryInformationProcess(nint processHandle, int processInformationClass, void* processInformation, uint processInformationLength, uint* returnLength);

    /// <summary>Partly undocumented ntdll API. Returns an NTSTATUS (negative on failure).</summary>
    [DllImport("ntdll.dll", ExactSpelling = true)]
    public static extern int NtQueryObject(nint handle, int objectInformationClass, void* objectInformation, uint objectInformationLength, uint* returnLength);

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool CloseHandle(nint handle);

    /// <summary>Lists every handle the current process holds. Empty if the query fails.</summary>
    public static List<nint> EnumCurrentProcessHandles() {
        var handles = new List<nint>();
        // 32 KB to start; on STATUS_INFO_LENGTH_MISMATCH the call reports the size it needs.
        uint bufferSize = 0x8000;

        while (true) {
            var buffer = new byte[bufferSize];
            fixed (byte* pbuf = buffer) {
                var snapshot = (PROCESS_HANDLE_SNAPSHOT_INFORMATION*)pbuf;
                uint retSize = 0;
                var status = NtQueryInformationProcess(CurrentProcessHandle, ProcessHandleInformation, pbuf, bufferSize, &retSize);

                if ((uint)status == STATUS_INFO_LENGTH_MISMATCH) {
                    bufferSize = retSize;
                    continue;
                }

                if (status >= 0) {
                    // The entries follow the snapshot header.
                    var entries = (PROCESS_HANDLE_TABLE_ENTRY_INFO*)(snapshot + 1);
                    for (nuint i = 0; i < snapshot->NumberOfHandles; ++i)
                        handles.Add(entries[i].HandleValue);
                }
                return handles;
            }
        }
    }

    /// <summary>Type name of a kernel object ("Mutant", "File", "Event"...), or an empty string.</summary>
    public static string GetObjectTypeName(nint handle) => QueryObjectString(handle, ObjectTypeInformation);

    /// <summary>Name of a kernel object, or an empty string when it has none or the query fails.</summary>
    public static string GetObjectName(nint handle) => QueryObjectString(handle, ObjectNameInformation);

    private static string QueryObjectString(nint handle, int infoClass) {
        // Both results start with a UNICODE_STRING whose buffer lies inside this block.
        const uint bufferSize = 1024;
        var buffer = new byte[bufferSize];
        fixed (byte* pbuf = buffer) {
            uint retSize = 0;
            if (NtQueryObject(handle, infoClass, pbuf, bufferSize, &retSize) >= 0) {
                var str = (UNICODE_STRING*)pbuf;
                if (str->Buffer != null)
                    return Encoding.Unicode.GetString(str->Buffer, str->Length);
            }
        }
        return string.Empty;
    }

    #endregion
}
