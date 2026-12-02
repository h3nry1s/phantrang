using System;
using System.Runtime.InteropServices;
using System.Text;

namespace PhanTrang
{
    // Plain Windows data types, laid out exactly as user32/gdi32 expect them.

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT
    {
        public int X, Y;
        public POINT(int x, int y) { X = x; Y = y; }
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct SIZE
    {
        public int CX, CY;
        public SIZE(int cx, int cy) { CX = cx; CY = cy; }
    }

    /// <summary>A screen rectangle in physical pixels (right/bottom exclusive).</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left, Top, Right, Bottom;
        public RECT(int left, int top, int right, int bottom) { Left = left; Top = top; Right = right; Bottom = bottom; }
        public int Width { get { return Right - Left; } }
        public int Height { get { return Bottom - Top; } }
        public bool Contains(int x, int y) { return Left <= x && x < Right && Top <= y && y < Bottom; }
        public bool SameAs(RECT o) { return o.Left == Left && o.Top == Top && o.Right == Right && o.Bottom == Bottom; }
    }

    /// <summary>The monitor under a point: its full area, the part not covered by the taskbar, and its DPI scale.</summary>
    public struct ScreenInfo
    {
        public RECT Bounds, Work;
        public double Scale;
        /// <summary>The display's name (such as DISPLAY2):the same monitor after Win+P or a new resolution, though its area changed. Null when not known.</summary>
        public string Device;
    }

    public delegate IntPtr LowLevelProc(int code, IntPtr wParam, IntPtr lParam);
    public delegate bool WindowVisitor(IntPtr hwnd, IntPtr data);

    /// <summary>Win32 calls used by Phấn Trắng, with their constants grouped by topic.</summary>
    public static class Win32
    {
        public static class Wm
        {
            public const int Activate = 0x21 /* WM_MOUSEACTIVATE */, SetCursor = 0x20, Quit = 0x12, HotKey = 0x312;
            public const int MouseMove = 0x200, LButtonDown = 0x201, LButtonUp = 0x202, RButtonDown = 0x204, RButtonUp = 0x205;
            public const int Gesture = 0x119, GestureNotify = 0x11A;
        }

        /// <summary>WM_GESTURE: which gesture (GID_*), its phase (GF_*), and the SetGestureConfig switches (GC_*).</summary>
        public static class Gid
        {
            public const int Begin = 1, End = 2, Zoom = 3, Pan = 4, Rotate = 5, TwoFingerTap = 6, PressAndTap = 7;
            public const int FlagBegin = 1, FlagInertia = 2, FlagEnd = 4;
            public const int Want = 1;
            public const int PanSingleFingerVertically = 2, PanSingleFingerHorizontally = 4, PanWithGutter = 8, PanWithInertia = 0x10;
        }

        public static class Mod
        {
            public const uint Alt = 0x1, Ctrl = 0x2, Shift = 0x4, Win = 0x8, NoRepeat = 0x4000;
        }

        public static class Vk
        {
            public const int Shift = 0x10, Ctrl = 0x11, Alt = 0x12, Escape = 0x1B;
        }

        public static class Swp
        {
            public const uint NoSize = 0x1, NoMove = 0x2, NoActivate = 0x10, ShowWindow = 0x40;
            public const uint KeepPlace = NoSize | NoMove | NoActivate;
        }

        public static class Ws
        {
            public const int Popup = unchecked((int)0x80000000);
            public const int ExTransparent = 0x20, ExToolWindow = 0x80, ExTopmost = 0x8, ExLayered = 0x80000, ExNoActivate = 0x8000000;
        }

        public const int GwlExStyle = -20;
        public const int SmDigitizer = 94;
        public const int MouseActivateNo = 3;         // MA_NOACTIVATE
        public const int ShowHide = 0, ShowNoActivate = 4;
        public const uint LayeredAlpha = 2;            // ULW_ALPHA
        public const uint SrcCopy = 0x00CC0020;
        public static readonly IntPtr Topmost = new IntPtr(-1), NotTopmost = new IntPtr(-2);

        // ---- windows ----
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hwnd, int how);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out RECT r);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool EnumWindows(WindowVisitor visit, IntPtr data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr hwnd, StringBuilder name, int capacity);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] public static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] public static extern int SetWindowLong(IntPtr hwnd, int index, int value);
        [DllImport("user32.dll")] public static extern int GetSystemMetrics(int index);
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);

        // ---- layered drawing ----
        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr screenDc, ref POINT dst, ref SIZE size,
            IntPtr srcDc, ref POINT src, uint colorKey, ref BLENDFUNCTION blend, uint flags);
        [DllImport("user32.dll", SetLastError = true)]
        public static extern unsafe bool UpdateLayeredWindowIndirect(IntPtr hwnd, UPDATELAYEREDWINDOWINFO* info);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] public static extern bool GdiFlush();
        [DllImport("gdi32.dll")] public static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFOHEADER header, uint usage, out IntPtr bits, IntPtr section, uint offset);
        [DllImport("gdi32.dll")] public static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, uint op);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);

        // ---- input ----
        [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr SetWindowsHookEx(int kind, LowLevelProc proc, IntPtr module, uint thread);
        [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] public static extern int GetMessage(out MSG msg, IntPtr hwnd, uint first, uint last);
        [DllImport("user32.dll")] public static extern bool PostThreadMessage(uint thread, uint msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr hwnd, int id, uint mods, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hwnd, int id);
        [DllImport("kernel32.dll")] public static extern IntPtr GetModuleHandle(string name);
        [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();

        // ---- touch gestures ----
        [DllImport("user32.dll", SetLastError = true)] public static extern bool GetGestureInfo(IntPtr gestureInfo, ref GESTUREINFO info);
        [DllImport("user32.dll")] public static extern bool CloseGestureInfoHandle(IntPtr gestureInfo);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool SetGestureConfig(IntPtr hwnd, uint reserved, uint count, GESTURECONFIG[] configs, uint size);

        public static bool KeyDown(int vk) { return vk != 0 && (GetAsyncKeyState(vk) & 0x8000) != 0; }
        public static POINT CursorPos() { POINT p; GetCursorPos(out p); return p; }

        // ---- cursors ----
        [DllImport("user32.dll")] public static extern IntPtr CreateCursor(IntPtr instance, int hotX, int hotY, int w, int h, byte[] andMask, byte[] xorMask);
        [DllImport("user32.dll")] public static extern IntPtr CopyIcon(IntPtr icon);
        [DllImport("user32.dll")] public static extern bool SetSystemCursor(IntPtr cursor, uint id);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr icon);
        [DllImport("user32.dll")] public static extern IntPtr LoadCursor(IntPtr instance, IntPtr id);
        [DllImport("user32.dll")] public static extern IntPtr SetCursor(IntPtr cursor);
        public const int IdcArrow = 32512, HitClient = 1;
        [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] public static extern bool SystemParametersInfo(uint action, uint param, IntPtr data, uint flags);

        // ---- timing & DPI ----
        [DllImport("winmm.dll")] public static extern uint timeBeginPeriod(uint ms);
        [DllImport("winmm.dll")] public static extern uint timeEndPeriod(uint ms);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr context);

        // ---- monitors ----
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(POINT p, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetMonitorInfoW")] static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFOEX info);
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr monitor, int kind, out uint x, out uint y);

        /// <summary>The monitor at (x, y), or the nearest one.</summary>
        /// <summary>Whether a desktop point lies on some monitor (the mouse hook may see points past the desktop's edge).</summary>
        public static bool OnAnyScreen(int x, int y) { return MonitorFromPoint(new POINT(x, y), 0 /* null */) != IntPtr.Zero; }

        public static ScreenInfo ScreenAt(int x, int y)
        {
            return Describe(MonitorFromPoint(new POINT(x, y), 2 /* nearest */));
        }

        static ScreenInfo Describe(IntPtr handle)
        {
            var mi = new MONITORINFOEX { cbSize = Marshal.SizeOf(typeof(MONITORINFOEX)) };
            GetMonitorInfo(handle, ref mi);
            var s = new ScreenInfo { Bounds = mi.rcMonitor, Work = mi.rcWork, Scale = 1, Device = string.IsNullOrEmpty(mi.szDevice) ? null : mi.szDevice };
            try
            {
                uint dx, dy;
                if (GetDpiForMonitor(handle, 0, out dx, out dy) == 0 && dx > 0) s.Scale = dx / 96.0;
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
            return s;
        }

        delegate bool MonitorVisitor(IntPtr monitor, IntPtr hdc, IntPtr rect, IntPtr data);
        [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorVisitor visit, IntPtr data);

        /// <summary>
        /// Every monitor Windows shows the desktop on now (EnumDisplayMonitors), in the order of
        /// <see cref="BoardSet.Order"/> (the main one first). Never empty: without an answer, the monitor at (0, 0).
        /// </summary>
        public static System.Collections.Generic.List<ScreenInfo> Screens()
        {
            var list = ScreensFound();
            if (list.Count == 0) list.Add(ScreenAt(0, 0));
            return list;
        }

        /// <summary>
        /// Like <see cref="Screens"/>, but empty when Windows names no monitor of a real size (a moment while Win+P
        /// switches): the periodic look of YC-043 then changes nothing.
        /// </summary>
        public static System.Collections.Generic.List<ScreenInfo> ScreensFound()
        {
            var handles = new System.Collections.Generic.List<IntPtr>();
            MonitorVisitor visit = (m, hdc, r, d) => { handles.Add(m); return true; };
            try { EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, visit, IntPtr.Zero); }
            catch (EntryPointNotFoundException) { }
            GC.KeepAlive(visit);
            var list = new System.Collections.Generic.List<ScreenInfo>();
            foreach (var h in handles)
            {
                var s = Describe(h);
                if (s.Bounds.Width > 0 && s.Bounds.Height > 0) list.Add(s);
            }
            return BoardSet.Order(list);
        }

        /// <summary>The monitor the mouse is on.</summary>
        public static ScreenInfo ScreenAtCursor() { var p = CursorPos(); return ScreenAt(p.X, p.Y); }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }

    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct UPDATELAYEREDWINDOWINFO
    {
        public int cbSize;
        public IntPtr hdcDst;
        public POINT* pptDst;
        public SIZE* psize;
        public IntPtr hdcSrc;
        public POINT* pptSrc;
        public uint crKey;
        public BLENDFUNCTION* pblend;
        public uint dwFlags;
        public RECT* prcDirty;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct BITMAPINFOHEADER
    {
        public int biSize, biWidth, biHeight;
        public short biPlanes, biBitCount;
        public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MSLLHOOKSTRUCT { public POINT pt; public uint mouseData, flags, time; public IntPtr dwExtraInfo; }

    /// <summary>MONITORINFOEX: a monitor's area, work area and display name.</summary>
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct MONITORINFOEX
    {
        public int cbSize;
        public RECT rcMonitor, rcWork;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
    }

    /// <summary>POINTS: a point packed in two shorts (desktop pixels; negative on a monitor left of or above the main one).</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct POINTS { public short X, Y; }

    /// <summary>One WM_GESTURE message, as GetGestureInfo fills it (56 bytes in a 64-bit process, 48 in a 32-bit one).</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct GESTUREINFO
    {
        public uint cbSize, dwFlags, dwID;
        public IntPtr hwndTarget;
        public POINTS ptsLocation;
        public uint dwInstanceID, dwSequenceID;
        public ulong ullArguments;
        public uint cbExtraArgs;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct GESTURECONFIG { public uint dwID, dwWant, dwBlock; }

    [StructLayout(LayoutKind.Sequential)]
    public struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public POINT pt; }
}
