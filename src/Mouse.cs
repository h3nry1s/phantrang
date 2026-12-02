using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace PhanTrang
{
    public enum GateKind { Move, Down, Up, BypassDown, BypassUp, Wheel }

    /// <summary>One mouse event as seen by the gate. Button: 0 = left, 1 = right.</summary>
    public struct GateEvent
    {
        public GateKind Kind;
        public int Button;
        public POINT At;
        /// <summary>Wheel only: the turn (120 = one notch; positive = away from the teacher, or tilted right), whether it
        /// was the sideways wheel, and whether Ctrl / Shift were held.</summary>
        public int Delta;
        public bool Sideways, Ctrl, Shift;
        /// <summary>The number of the left press this event belongs to (its points in <see cref="ClickGate.Moves"/> carry it).</summary>
        public int Press;
    }

    /// <summary>
    /// Every mouse point while a press of the left button is held (YC-046): the gate's thread puts each one in, the UI
    /// thread takes them all at the next frame, so a quick «e» or «o» keeps its curve however slow the frame was
    /// (before, only one point per frame was drawn). A fixed ring: no lock, nothing allocated per point; when it is
    /// full the oldest points give way to the newest. Each point carries the number of its press, so points left from an
    /// earlier press are never drawn into the next line. One writer (the gate's thread), one reader (the UI thread).
    /// </summary>
    public sealed class MoveQueue
    {
        public const int Size = 256;
        const int Mask = Size - 1;
        readonly long[] slots = new long[Size];
        readonly long[] seen = new long[Size];   // the reader's copy (nothing allocated while taking)
        long written;                            // moved on by the gate's thread only
        long read;                               // the UI thread's only
        /// <summary>Points that gave way because the ring was full (for the self-tests).</summary>
        public long Dropped { get; private set; }

        static long Pack(int press, int x, int y)
        {
            x = Math.Max(short.MinValue, Math.Min(short.MaxValue, x));
            y = Math.Max(short.MinValue, Math.Min(short.MaxValue, y));
            return ((long)(uint)press << 32) | ((long)(ushort)(short)x << 16) | (long)(ushort)(short)y;
        }

        /// <summary>The gate's thread: one more point of press 'press'.</summary>
        public void Put(int press, POINT p)
        {
            long w = Interlocked.Read(ref written);
            Interlocked.Exchange(ref slots[w & Mask], Pack(press, p.X, p.Y));
            Interlocked.Exchange(ref written, w + 1);
        }

        /// <summary>
        /// The UI thread: takes every point put in since the last time into 'into' (at least <see cref="Size"/> long),
        /// oldest first, keeping only those of press 'press'. Returns how many.
        /// </summary>
        public int Take(int press, POINT[] into)
        {
            long w = Interlocked.Read(ref written);
            long from = Math.Max(read, w - Size);
            if (from > read) Dropped += from - read;
            int n = 0;
            for (long i = from; i < w; i++) seen[n++] = Interlocked.Read(ref slots[i & Mask]);
            // a slot the writer reached again while it was being read may hold a newer point: those few are left out
            long safe = Math.Max(from, Interlocked.Read(ref written) - Size);
            if (safe > from) Dropped += safe - from;
            read = w;
            int kept = 0;
            for (int i = (int)(safe - from); i < n; i++)
            {
                long v = seen[i];
                if ((int)(v >> 32) != press) continue;
                into[kept++] = new POINT((short)(ushort)(v >> 16), (short)(ushort)v);
            }
            return kept;
        }

        /// <summary>The UI thread: forgets whatever is waiting (no press is held).</summary>
        public void Skip() { read = Interlocked.Read(ref written); }
    }

    /// <summary>
    /// One monitor where the <see cref="ClickGate"/> keeps presses: its area (empty = the whole desktop), whether
    /// Ctrl + wheel zooms there and the plain wheel moves the page there, and whether the bypass key is off there
    /// (a frozen screen hides what is below).
    /// </summary>
    public struct GateArea
    {
        public RECT Bounds;
        public bool Zooms, Pans, NoBypass;
        public GateArea(RECT bounds, bool zooms, bool pans, bool noBypass = false) { Bounds = bounds; Zooms = zooms; Pans = pans; NoBypass = noBypass; }
    }

    /// <summary>
    /// Decides, for every mouse click on the whole desktop, whether it belongs to Phấn Trắng (kept, and reported as
    /// Down/Up) or to the program underneath (let through). Clicks are let through over "holes" (our own windows,
    /// the taskbar) and while the bypass key is held. Runs a WH_MOUSE_LL hook on a dedicated thread so a busy UI
    /// never makes Windows drop the hook; <see cref="Report"/> is called on that thread and must only queue work.
    /// </summary>
    public sealed class ClickGate
    {
        const int WH_MOUSE_LL = 14;
        const uint LLMHF_INJECTED = 1;
        public const int WmMouseWheel = 0x020A, WmMouseHWheel = 0x020E;

        public volatile bool Capturing;
        public volatile RECT[] Holes = new RECT[0];
        /// <summary>More holes of any shape (the geometry instruments). Called on the hook thread: must be quick and thread-safe.</summary>
        public volatile Func<int, int, bool> HoleTest;
        public volatile int BypassKey = Win32.Vk.Alt;
        /// <summary>A board page is showing: Ctrl + wheel on the board's monitor zooms it instead of reaching the program underneath.</summary>
        public volatile bool WheelZooms;
        /// <summary>The page is zoomed in: the plain wheel (also Shift + wheel and the sideways wheel) moves it instead.</summary>
        public volatile bool WheelPans;
        /// <summary>The screen is frozen (a still picture covers it): the bypass key no longer lets presses or the wheel through to what is hidden below.</summary>
        public volatile bool NoBypass;
        public Action<GateEvent> Report;
        /// <summary>
        /// While on: every move is reported, also off the capture areas (a monitor in Chuột mode, a menu open), so the
        /// app wakes for it at once instead of polling the mouse (YC-050). Presses there still go through as before.
        /// </summary>
        public volatile bool ReportAllMoves;
        /// <summary>The points of the held left press, between two frames (YC-046).</summary>
        public readonly MoveQueue Moves = new MoveQueue();
        int press;                       // the number of the last left press kept (the gate's thread only)
        volatile GateArea[] areas = { new GateArea(new RECT(), true, true) };   // replaced whole, so the hook thread always reads a complete list

        /// <summary>
        /// The monitor the board is on, in desktop pixels. Outside it the mouse is the ordinary Windows mouse:
        /// presses go through and moves are not reported. An empty area means the whole desktop.
        /// Setting it makes it the only capture area, with the wheel allowed as <see cref="WheelZooms"/> and <see cref="WheelPans"/> say.
        /// </summary>
        public RECT CaptureArea
        {
            get { var a = areas; return a.Length > 0 ? a[0].Bounds : new RECT(); }
            set { areas = new[] { new GateArea(value, true, true) }; }
        }

        /// <summary>
        /// The monitors where presses are kept (one per board not in Chuột mode, see <see cref="BoardSet.CapturePlan"/>),
        /// each with what the wheel may do there. No area, or one empty area, means the whole desktop.
        /// </summary>
        public GateArea[] CaptureAreas
        {
            get { return (GateArea[])areas.Clone(); }
            set { areas = value == null ? new GateArea[0] : (GateArea[])value.Clone(); }
        }

        /// <summary>The capture area holding (x, y); false when the point is outside every one.</summary>
        bool AreaAt(int x, int y, out GateArea found)
        {
            var list = areas;
            if (list.Length == 0) { found = new GateArea(new RECT(), true, true); return true; }
            foreach (var a in list)
                if (BoardScreen.Owns(a.Bounds, x, y)) { found = a; return true; }
            found = new GateArea();
            return false;
        }

        bool Owns(int x, int y) { GateArea a; return AreaAt(x, y, out a); }

        readonly LowLevelProc callback;    // kept in a field: the delegate must outlive the hook
        Thread worker;
        uint workerId;
        IntPtr handle;
        long lastCallTicks;
        // per button: 1 = we kept the press (so we keep its release), 2 = it went through while bypassing
        readonly int[] owner = new int[2];

        public ClickGate() { callback = OnHook; }

        public bool Running { get { return handle != IntPtr.Zero; } }
        /// <summary>For the self-tests: replaces the real keyboard when asking whether the bypass key is held.</summary>
        public Func<bool> BypassProbe;
        public bool BypassHeld { get { var probe = BypassProbe; return probe != null ? probe() : Win32.KeyDown(BypassKey); } }
        /// <summary>For the self-tests: replaces the real keyboard when asking whether Ctrl or Shift (a Win32.Vk code) is held.</summary>
        public Func<int, bool> KeyProbe;
        bool Held(int vk) { var probe = KeyProbe; return probe != null ? probe(vk) : Win32.KeyDown(vk); }

        /// <summary>Seconds since Windows last called the hook (mouse moves call it constantly).</summary>
        public double SilentFor { get { return (DateTime.UtcNow.Ticks - Interlocked.Read(ref lastCallTicks)) / (double)TimeSpan.TicksPerSecond; } }

        public bool Start()
        {
            if (worker != null) return Running;
            Interlocked.Exchange(ref lastCallTicks, DateTime.UtcNow.Ticks);
            using (var started = new ManualResetEvent(false))
            {
                worker = new Thread(() => Loop(started)) { IsBackground = true, Priority = ThreadPriority.Highest, Name = "PhanTrang click gate" };
                worker.Start();
                started.WaitOne(3000);
            }
            return Running;
        }

        void Loop(ManualResetEvent started)
        {
            workerId = Win32.GetCurrentThreadId();
            handle = Win32.SetWindowsHookEx(WH_MOUSE_LL, callback, Win32.GetModuleHandle(null), 0);
            try { started.Set(); } catch (ObjectDisposedException) { }
            MSG m;
            while (Win32.GetMessage(out m, IntPtr.Zero, 0, 0) > 0) { }
            if (handle != IntPtr.Zero) Win32.UnhookWindowsHookEx(handle);
            handle = IntPtr.Zero;
        }

        public void Stop()
        {
            var t = worker;
            if (t != null)
            {
                worker = null;
                Win32.PostThreadMessage(workerId, Win32.Wm.Quit, IntPtr.Zero, IntPtr.Zero);
                t.Join(1500);
            }
            LetGo();
        }

        /// <summary>
        /// A press we kept whose release we will now never see (the hook is going away): report the release
        /// ourselves, so the app never keeps drawing after the button is up.
        /// </summary>
        void LetGo()
        {
            for (int b = 0; b < 2; b++)
            {
                int was = owner[b];
                owner[b] = 0;
                if (was == 1) Send(GateKind.Up, b, Win32.CursorPos());
                else if (was == 2) Send(GateKind.BypassUp, b, Win32.CursorPos());
            }
        }

        /// <summary>Windows silently removes a low-level hook that answered too slowly once; this puts it back.</summary>
        public bool Restart() { Stop(); return Start(); }

        bool InHole(POINT p)
        {
            foreach (var r in Holes) if (r.Contains(p.X, p.Y)) return true;
            var test = HoleTest;
            if (test != null && test(p.X, p.Y)) return true;
            return false;
        }

        void Send(GateKind kind, int button, POINT at)
        {
            var r = Report;
            if (r == null) return;
            try { r(new GateEvent { Kind = kind, Button = button, At = at, Press = press }); }
            catch (Exception) { }   // the UI may be shutting down; never let that take the hook thread with it
        }

        IntPtr OnHook(int code, IntPtr wParam, IntPtr lParam)
        {
            if (code >= 0)
            {
                Interlocked.Exchange(ref lastCallTicks, DateTime.UtcNow.Ticks);
                var data = (MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(MSLLHOOKSTRUCT));
                if (Decide(wParam.ToInt32(), (data.flags & LLMHF_INJECTED) != 0, data.pt, data.mouseData)) return new IntPtr(1);
            }
            return Win32.CallNextHookEx(handle, code, wParam, lParam);
        }

        /// <summary>
        /// What to do with one mouse message (msg = WM_xxx): reports it if it is ours, and returns true when it must
        /// not reach the program underneath. A press we keep always has its release kept and reported too, wherever
        /// the mouse is by then. Public for the self-tests.
        /// </summary>
        public bool Decide(int msg, bool injected, POINT pt) { return Decide(msg, injected, pt, 0); }

        /// <summary>As above; mouseData carries the wheel's turn in its high word.</summary>
        public bool Decide(int msg, bool injected, POINT pt, uint mouseData)
        {
            if (msg == WmMouseWheel || msg == WmMouseHWheel) return Wheel(msg == WmMouseHWheel, (short)(mouseData >> 16), pt);
            int button = msg == Win32.Wm.LButtonDown || msg == Win32.Wm.LButtonUp ? 0
                       : msg == Win32.Wm.RButtonDown || msg == Win32.Wm.RButtonUp ? 1 : -1;
            bool down = msg == Win32.Wm.LButtonDown || msg == Win32.Wm.RButtonDown;

            if (msg == Win32.Wm.MouseMove)
            {
                // a press we kept keeps its moves, even off the board, so the app can end that line at once;
                // every point of a held left press waits for the next frame, not only the last one (YC-046)
                if (owner[0] == 1) Moves.Put(press, pt);
                if (ReportAllMoves || (Capturing && (Owns(pt.X, pt.Y) || owner[0] == 1 || owner[1] == 1))) Send(GateKind.Move, -1, pt);
            }
            else if (button >= 0 && down)
            {
                // off the board's monitor the mouse is the ordinary Windows mouse
                GateArea here;
                if (Capturing && !injected && AreaAt(pt.X, pt.Y, out here))
                {
                    bool bypass = !NoBypass && !here.NoBypass && BypassHeld;
                    if (!bypass && !InHole(pt))
                    {
                        owner[button] = 1;
                        if (button == 0) press++;
                        Send(GateKind.Down, button, pt);
                        return true;
                    }
                    owner[button] = 2;
                    if (bypass) Send(GateKind.BypassDown, button, pt);
                }
            }
            else if (button >= 0)
            {
                int was = owner[button];
                owner[button] = 0;
                if (was == 1) { Send(GateKind.Up, button, pt); return true; }
                if (was == 2) Send(GateKind.BypassUp, button, pt);
            }
            return false;
        }

        /// <summary>
        /// The wheel: kept (and reported) only on the board's monitor, away from the holes and without the bypass key:
        /// Ctrl + wheel while a page can be zoomed, the plain or Shift wheel while it is zoomed in. Anything else, and
        /// every wheel turn on another monitor, reaches the program underneath as before. A wheel that a touchpad
        /// driver injects is taken like a real one.
        /// </summary>
        bool Wheel(bool sideways, int delta, POINT pt)
        {
            GateArea here;
            if (!Capturing || delta == 0 || !AreaAt(pt.X, pt.Y, out here) || InHole(pt) || (!NoBypass && !here.NoBypass && BypassHeld)) return false;
            bool ctrl = Held(Win32.Vk.Ctrl), shift = Held(Win32.Vk.Shift);
            // what the wheel may do is decided by the monitor under the mouse (each board has its own zoom)
            if (!(ctrl ? WheelZooms && here.Zooms && !sideways : WheelPans && here.Pans)) return false;
            var r = Report;
            if (r != null)
                try { r(new GateEvent { Kind = GateKind.Wheel, Button = -1, At = pt, Delta = delta, Sideways = sideways, Ctrl = ctrl, Shift = shift }); }
                catch (Exception) { }
            return true;
        }
    }

    /// <summary>
    /// What the zoom controls do to a <see cref="View"/>: Ctrl + wheel (added up until a whole notch, so a touchpad that
    /// sends small turns zooms as much as a mouse), − / + around a point, the % button back to 100 %, and moving the
    /// page (the plain wheel, the hand tool). Not tied to the board: whatever view <see cref="Target"/> gives is
    /// steered. Nothing changes in the middle of a line being drawn (<see cref="Busy"/>), and whatever is still being
    /// drawn is ended first (<see cref="BeforeChange"/>), so a stroke never jumps.
    /// </summary>
    public sealed class ZoomControl
    {
        /// <summary>One notch of the wheel, one press of − / +.</summary>
        public const float Step = 1.25f;
        public const int Notch = 120;
        /// <summary>One notch of the plain wheel moves the page this share of the screen's height.</summary>
        public const float PanPerNotch = 0.125f;

        int rest;          // wheel turn not yet worth a whole notch
        object shown;      // the page the zoom belongs to

        public Func<View> Target;
        /// <summary>True while the mouse is held down drawing: the view stays as it is.</summary>
        public Func<bool> Busy;
        public Action BeforeChange;

        public ZoomControl(Func<View> target) { Target = target; }

        View V { get { return Target == null ? null : Target(); } }
        public float Zoom { get { var v = V; return v == null ? 1 : v.Zoom; } }
        public bool Zoomed { get { return Zoom > View.MinZoom + 1e-4f; } }
        public bool CanZoomIn { get { return Zoom < View.MaxZoom - 1e-4f; } }
        public bool CanZoomOut { get { return Zoomed; } }
        /// <summary>The zoom as the % button shows it ("150%").</summary>
        public string Label { get { return Percent(Zoom); } }

        public static string Percent(float zoom) { return ((int)Math.Round(zoom * 100)).ToString(System.Globalization.CultureInfo.InvariantCulture) + "%"; }

        /// <summary>The zoom after 'notches' wheel notches (or presses of + / −) from 'zoom', kept within 100–400 %.</summary>
        public static float After(float zoom, int notches)
        {
            double z = zoom * Math.Pow(Step, notches);
            if (Math.Abs(z - Math.Round(z)) < 1e-4) z = Math.Round(z);   // 1.25 × 0.8 is 1, not 0.99999
            return (float)Math.Max(View.MinZoom, Math.Min(View.MaxZoom, z));
        }

        bool Change(Action a)
        {
            var v = V;
            if (v == null || (Busy != null && Busy())) return false;
            int before = v.Version;
            if (BeforeChange != null) BeforeChange();
            a();
            return v.Version != before;
        }

        /// <summary>
        /// Adds a wheel turn to what is left over and returns the whole notches it now makes (0 while drawing: the
        /// turn is dropped). <see cref="Wheel"/> uses it; the screen asks first, so it is frozen only on a whole notch.
        /// </summary>
        public int Gather(int delta)
        {
            if (Busy != null && Busy()) { rest = 0; return 0; }
            rest += delta;
            int notches = rest / Notch;
            rest -= notches * Notch;
            return notches;
        }

        /// <summary>Zooms by whole notches (presses of + / −) around 'at', a screen point. True when the view changed.</summary>
        public bool ZoomBy(int notches, PointF at)
        {
            if (notches == 0) return false;
            var v = V;
            if (v == null) return false;
            float want = After(v.Zoom, notches);
            if (want == v.Zoom) return false;
            return Change(() => v.ZoomAt(at, want / v.Zoom));
        }

        /// <summary>Ctrl + wheel at 'at' (a screen point): zooms by whole notches, the point under the mouse stays put. True when the view changed.</summary>
        public bool Wheel(int delta, PointF at)
        {
            return ZoomBy(Gather(delta), at);

        }

        public bool In(PointF centre) { return ZoomBy(1, centre); }
        public bool Out(PointF centre) { return ZoomBy(-1, centre); }
        /// <summary>Back to 100 %.</summary>
        public bool Reset() { var v = V; return v != null && !v.IsIdentity && Change(v.Reset); }

        /// <summary>Moves the page by (dx, dy) screen pixels (the hand tool), as far as it still covers the screen.</summary>
        public bool Pan(float dx, float dy) { var v = V; return v != null && Change(() => v.PanBy(dx, dy)); }

        /// <summary>
        /// The plain wheel while zoomed in: turning it away moves the page down (to see what is above), Shift or the
        /// sideways wheel moves it sideways. A small turn moves a little, so a touchpad scrolls smoothly.
        /// </summary>
        public bool WheelPan(int delta, bool sideways, bool shift)
        {
            var v = V;
            if (v == null || !Zoomed) return false;
            float px = delta / (float)Notch * PanPerNotch * v.H;
            if (sideways) return Pan(-px, 0);   // tilted right: see more on the right
            return shift ? Pan(px, 0) : Pan(0, px);
        }

        /// <summary>
        /// Two fingers on a touch screen: the page zooms by 'factor' (continuously, not by notches) and moves by
        /// (dx, dy) screen pixels, so the page point that was between the fingers is now under 'at', where they are. Kept within 100–400 %. Unlike the wheel it is not held back by <see cref="Busy"/>: the first
        /// finger is still "pressed" while the two fingers zoom. True when the view changed.
        /// </summary>
        public bool Pinch(float factor, PointF at, float dx = 0, float dy = 0)
        {
            var v = V;
            if (v == null) return false;
            if (!(factor > 0) || float.IsInfinity(factor)) factor = 1;
            if (float.IsNaN(dx) || float.IsInfinity(dx)) dx = 0;
            if (float.IsNaN(dy) || float.IsInfinity(dy)) dy = 0;
            float want = Math.Max(View.MinZoom, Math.Min(View.MaxZoom, v.Zoom * factor));
            bool zooms = Math.Abs(want - v.Zoom) > 1e-5f;
            if (!zooms && dx == 0 && dy == 0) return false;
            int before = v.Version;
            if (BeforeChange != null) BeforeChange();
            // zoom around where the fingers were, then follow them to where they are (so a pinch from 100 % can move too)
            if (zooms) v.ZoomAt(new PointF(at.X - dx, at.Y - dy), want / v.Zoom);
            if (dx != 0 || dy != 0) v.PanBy(dx, dy);
            return v.Version != before;
        }

        /// <summary>
        /// Called with the page being shown (null when none can be zoomed). Another page, the board
        /// switched off: back to 100 % (the zoom belongs to this look at this page and is never saved). True when it reset.
        /// </summary>
        public bool Follow(object page)
        {
            if (ReferenceEquals(page, shown)) return false;
            shown = page;
            rest = 0;
            var v = V;
            if (v == null || v.IsIdentity) return false;
            if (BeforeChange != null) BeforeChange();
            v.Reset();
            return true;
        }
    }

    public enum TouchKind { Other, Begin, Zoom, Pan, End }

    /// <summary>One WM_GESTURE message, decoded: the gesture, whether it starts (First) or ends (Last) a zoom or a
    /// two-finger move, the distance between the fingers and the point between them (desktop pixels).</summary>
    public struct TouchGesture
    {
        public TouchKind Kind;
        public bool First, Last;
        public int Distance;
        public POINT At;

        /// <summary>Reads what GetGestureInfo filled in (kept apart from the call, so the self-tests can feed made-up ones).</summary>
        public static TouchGesture From(GESTUREINFO gi)
        {
            var kind = gi.dwID == Win32.Gid.Begin ? TouchKind.Begin : gi.dwID == Win32.Gid.End ? TouchKind.End
                     : gi.dwID == Win32.Gid.Zoom ? TouchKind.Zoom : gi.dwID == Win32.Gid.Pan ? TouchKind.Pan : TouchKind.Other;
            return new TouchGesture
            {
                Kind = kind,
                First = (gi.dwFlags & Win32.Gid.FlagBegin) != 0,
                Last = (gi.dwFlags & Win32.Gid.FlagEnd) != 0,
                Distance = (int)Math.Min(int.MaxValue, gi.ullArguments & 0xFFFFFFFFUL),
                At = new POINT(gi.ptsLocation.X, gi.ptsLocation.Y),
            };
        }
    }

    /// <summary>What a run of two-finger gestures asks of the page: zoom by Scale and move by (Dx, Dy) screen pixels, the fingers now at At.</summary>
    public struct PinchStep
    {
        public bool Began, Ended, Changed;
        public float Scale, Dx, Dy;
        public POINT At;
    }

    /// <summary>
    /// Turns the stream of WM_GESTURE messages into zoom and move steps, as plain arithmetic (no window), so it can be
    /// tested without a touch screen. A pinch starts with the first zoom or two-finger move and lasts until the
    /// fingers are lifted (GID_END). Each zoom or move starts from its own first message, so nothing adds up across
    /// them. A small dead zone keeps a shaking hand from zooming or moving the page.
    /// </summary>
    public sealed class PinchTracker
    {
        /// <summary>The fingers must spread or close by this many pixels, and this share of their distance, before the page zooms.</summary>
        public const float DeadPx = 6, DeadShare = 0.03f;
        /// <summary>The point between the fingers must move this far before the page moves.</summary>
        public const float DeadMovePx = 6;

        bool active, has, zoomLive, moveLive;
        float startDist, refDist;
        PointF startAt, refAt;

        /// <summary>True from the first zoom or two-finger move until the fingers are lifted.</summary>
        public bool Active { get { return active; } }

        public void Reset() { active = has = zoomLive = moveLive = false; }

        public PinchStep Feed(TouchGesture g)
        {
            var s = new PinchStep { Scale = 1, At = g.At };
            if (g.Kind == TouchKind.End)
            {
                s.Ended = active;
                Reset();
                return s;
            }
            if (g.Kind != TouchKind.Zoom && g.Kind != TouchKind.Pan) return s;
            if (!active) { active = true; s.Began = true; }
            var at = new PointF(g.At.X, g.At.Y);
            if (g.First || !has)
            {
                // the first message of a zoom or a move (or the first one seen at all) only sets where it starts from
                has = true;
                zoomLive = moveLive = false;
                startDist = refDist = g.Distance;
                startAt = refAt = at;
                if (g.Last) has = false;
                return s;
            }
            float dist = g.Distance;
            if (g.Kind == TouchKind.Zoom && !zoomLive && startDist > 0 && Math.Abs(dist - startDist) > Math.Max(DeadPx, DeadShare * startDist)) zoomLive = true;
            if (!moveLive && Hypot(at.X - startAt.X, at.Y - startAt.Y) > DeadMovePx) moveLive = true;
            if (g.Kind == TouchKind.Zoom && zoomLive && refDist > 0 && dist > 0)
            {
                s.Scale = dist / refDist;
                refDist = dist;
            }
            if (moveLive)
            {
                s.Dx = at.X - refAt.X;
                s.Dy = at.Y - refAt.Y;
                refAt = at;
            }
            s.Changed = s.Scale != 1 || s.Dx != 0 || s.Dy != 0;
            if (g.Last) has = false;   // the next zoom or move starts afresh
            return s;
        }

        static float Hypot(float x, float y) { return (float)Math.Sqrt(x * x + y * y); }
    }

    /// <summary>The rules for touch, as plain functions for the self-tests.</summary>
    public static class TouchRules
    {
        /// <summary>A line begun this recently, and this short on screen, when a second finger lands was only the first finger touching down.</summary>
        public const double FreshSeconds = 0.3;
        public const float FreshLengthPx = 24;

        /// <summary>
        /// Whether the ink layer takes touch (and so two-finger gestures) instead of letting it through: only on a screen with multi-touch (mouse-only machines keep the click-through layer as before), only while the
        /// page hides what is below (a board page, the frozen screen), not in Chuột mode, not while the bypass key is
        /// held, and not while the pointer is over a hole (the taskbar, our own windows) that must keep its clicks.
        /// </summary>
        public static bool TakesTouch(bool multiTouch, bool on, bool opaquePage, bool mouseMode, bool bypass, bool overHole)
        {
            return multiTouch && on && opaquePage && !mouseMode && !bypass && !overHole;
        }

        /// <summary>When a second finger lands: whether the line in progress is dropped (not kept, not in undo) rather than ended.</summary>
        public static bool DropFresh(double ageSeconds, float screenLength)
        {
            return ageSeconds >= 0 && ageSeconds < FreshSeconds && screenLength < FreshLengthPx;
        }

        /// <summary>GetSystemMetrics(SM_DIGITIZER): a ready multi-touch screen (NID_MULTI_INPUT | NID_READY).</summary>
        public static bool MultiTouch(int digitizer) { return (digitizer & 0xC0) == 0xC0; }

        /// <summary>The window's extended style with or without WS_EX_TRANSPARENT (touches and clicks fall through).</summary>
        public static int ClickThrough(int exStyle, bool through)
        {
            return through ? exStyle | Win32.Ws.ExTransparent : exStyle & ~Win32.Ws.ExTransparent;
        }

        /// <summary>
        /// SetGestureConfig for the ink layer: zoom and the two-finger move only. One-finger panning (which would take
        /// the finger away from drawing), inertia, rotation, two-finger tap and press-and-tap are off.
        /// </summary>
        public static GESTURECONFIG[] Config()
        {
            const uint want = Win32.Gid.Want;
            return new[]
            {
                new GESTURECONFIG { dwID = Win32.Gid.Zoom, dwWant = want, dwBlock = 0 },
                new GESTURECONFIG
                {
                    dwID = Win32.Gid.Pan, dwWant = want,
                    dwBlock = Win32.Gid.PanSingleFingerVertically | Win32.Gid.PanSingleFingerHorizontally | Win32.Gid.PanWithGutter | Win32.Gid.PanWithInertia,
                },
                new GESTURECONFIG { dwID = Win32.Gid.Rotate, dwWant = 0, dwBlock = want },
                new GESTURECONFIG { dwID = Win32.Gid.TwoFingerTap, dwWant = 0, dwBlock = want },
                new GESTURECONFIG { dwID = Win32.Gid.PressAndTap, dwWant = 0, dwBlock = want },
            };
        }
    }

    /// <summary>
    /// Which monitor the board (the drawing layer) is on, as plain arithmetic for the self-tests: the toolbar's
    /// monitor, whatever the mouse does. The other monitors keep the ordinary Windows mouse.
    /// </summary>
    public static class BoardScreen
    {
        /// <summary>Whether a point belongs to the board: inside its monitor (an empty area = the whole desktop).</summary>
        public static bool Owns(RECT board, int x, int y)
        {
            return board.Width <= 0 || board.Height <= 0 || board.Contains(x, y);
        }

        /// <summary>The monitor for the board: the toolbar's once it has one, else the mouse's.</summary>
        public static ScreenInfo Choose(bool barHasMonitor, ScreenInfo bar, ScreenInfo mouse)
        {
            return barHasMonitor && bar.Bounds.Width > 0 && bar.Bounds.Height > 0 ? bar : mouse;
        }
    }

    /// <summary>
    /// A safety net for "the button is up but Phấn Trắng still thinks it is held". Windows may skip a low-level
    /// hook once (it answered too slowly) or remove it; the release is then lost and the line would follow the
    /// mouse. Raw input reports the buttons independently of hooks: once it says the button went up after this
    /// press began, and the gate still has not reported it a moment later, the press is ended.
    /// Times are in seconds (<see cref="Clock.Now"/>); button 0 = left, 1 = right.
    /// </summary>
    public sealed class HoldGuard
    {
        /// <summary>How long the gate gets to report the release itself before the guard steps in.</summary>
        public const double Grace = 0.25;
        /// <summary>A raw press this much before the gate's press still counts as the same press.</summary>
        const double Slack = 0.5;

        readonly double[] pressed = { -1, -1 }, rawDown = { -1, -1 }, rawUp = { -1, -1 };

        public void Pressed(int b, double t) { if (b == 0 || b == 1) pressed[b] = t; }
        public void Released(int b) { if (b == 0 || b == 1) pressed[b] = -1; }
        public void RawDown(int b, double t) { if (b == 0 || b == 1) rawDown[b] = t; }
        public void RawUp(int b, double t) { if (b == 0 || b == 1) rawUp[b] = t; }

        /// <summary>True when button b is still held for the app but the mouse let go of it a while ago.</summary>
        public bool Stuck(int b, double now)
        {
            if (b < 0 || b > 1 || pressed[b] < 0) return false;
            if (rawDown[b] < 0 || rawDown[b] < pressed[b] - Slack) return false;   // raw input never saw this press (pen, touch): no opinion
            if (rawUp[b] < rawDown[b]) return false;                               // still down
            return now - rawUp[b] >= Grace;
        }
    }

    /// <summary>Listens to raw mouse input (even while other programs are in front) and reports button presses and releases.</summary>
    public sealed class RawMouse : NativeWindow
    {
        [StructLayout(LayoutKind.Sequential)]
        struct RAWINPUTDEVICE { public ushort UsagePage, Usage; public uint Flags; public IntPtr Target; }

        [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] devices, uint count, uint size);
        [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr raw, uint command, IntPtr data, ref uint size, uint headerSize);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);

        const int WmInput = 0x00FF;
        const uint RidInput = 0x10000003, RideInputSink = 0x100, RimTypeMouse = 0;
        const ushort LeftDown = 0x1, LeftUp = 0x2, RightDown = 0x4, RightUp = 0x8;

        /// <summary>(button, down): button 0 = left, 1 = right, as the app sees them (swapped buttons taken into account).</summary>
        public event Action<int, bool> Button;
        public bool Working { get; private set; }

        public RawMouse() { CreateHandle(new CreateParams()); }

        /// <summary>Starts listening (only while Phấn Trắng is on: every mouse move sends a message).</summary>
        public void Start()
        {
            if (Working) return;
            var device = new[] { new RAWINPUTDEVICE { UsagePage = 1, Usage = 2, Flags = RideInputSink, Target = Handle } };
            Working = RegisterRawInputDevices(device, 1, (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICE)));
            if (!Working) Log.Write("không đăng ký được raw input cho chuột: " + Marshal.GetLastWin32Error());
        }

        public void Stop()
        {
            if (!Working) return;
            var device = new[] { new RAWINPUTDEVICE { UsagePage = 1, Usage = 2, Flags = 0x1 /* RIDEV_REMOVE */, Target = IntPtr.Zero } };
            RegisterRawInputDevices(device, 1, (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICE)));
            Working = false;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WmInput) Read(m.LParam);
            base.WndProc(ref m);   // DefWindowProc frees the raw input
        }

        void Read(IntPtr raw)
        {
            uint headerSize = (uint)(8 + 2 * IntPtr.Size), size = 0;
            GetRawInputData(raw, RidInput, IntPtr.Zero, ref size, headerSize);
            if (size == 0 || size > 1024) return;
            IntPtr buffer = Marshal.AllocHGlobal((int)size);
            try
            {
                if (GetRawInputData(raw, RidInput, buffer, ref size, headerSize) != size) return;
                if ((uint)Marshal.ReadInt32(buffer) != RimTypeMouse) return;
                // RAWMOUSE: usFlags (2 bytes), then, aligned to 4, usButtonFlags
                ushort flags = (ushort)Marshal.ReadInt16(buffer, (int)headerSize + 4);
                bool swapped = GetSystemMetrics(23 /* SM_SWAPBUTTON */) != 0;
                int left = swapped ? 1 : 0, right = 1 - left;
                var report = Button;
                if (report == null) return;
                if ((flags & LeftDown) != 0) report(left, true);
                if ((flags & LeftUp) != 0) report(left, false);
                if ((flags & RightDown) != 0) report(right, true);
                if ((flags & RightUp) != 0) report(right, false);
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }
    }

    /// <summary>
    /// While Phấn Trắng draws its own pointer, every system cursor shape is swapped for an empty one.
    /// Reloading the user's cursor scheme (SPI_SETCURSORS) is always safe, so it is also done at start-up
    /// in case an earlier run was killed with the cursor still blank.
    /// </summary>
    public static class BlankCursor
    {
        static readonly uint[] Shapes =
        {
            32512, 32513, 32514, 32515, 32516, 32642, 32643, 32644,
            32645, 32646, 32648, 32649, 32650, 32651, 32671, 32672,
        };
        static IntPtr empty;

        public static bool On { get; private set; }

        public static void Apply()
        {
            if (On) return;
            if (empty == IntPtr.Zero)
            {
                var andMask = new byte[128];
                for (int i = 0; i < andMask.Length; i++) andMask[i] = 0xFF;   // AND all-ones + XOR zero = see-through
                empty = Win32.CreateCursor(IntPtr.Zero, 0, 0, 32, 32, andMask, new byte[128]);
            }
            for (int i = 0; i < Shapes.Length; i++) Win32.SetSystemCursor(Win32.CopyIcon(empty), Shapes[i]);   // the copy is owned by Windows
            On = true;
        }

        public static void Lift() { if (On) Reset(); }

        public static void Reset()
        {
            Win32.SystemParametersInfo(0x57 /* SPI_SETCURSORS */, 0, IntPtr.Zero, 0);
            On = false;
        }
    }

    /// <summary>System-wide shortcuts (RegisterHotKey), delivered to a hidden message-only window.</summary>
    public sealed class HotKeyWindow : NativeWindow
    {
        public event Action<int> Fired;

        public HotKeyWindow() { CreateHandle(new CreateParams()); }

        public bool Bind(int id, uint mods, Keys key)
        {
            Win32.UnregisterHotKey(Handle, id);
            return Win32.RegisterHotKey(Handle, id, mods | Win32.Mod.NoRepeat, (uint)key);
        }

        public void Unbind(int id) { Win32.UnregisterHotKey(Handle, id); }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Win32.Wm.HotKey)
            {
                var f = Fired;
                if (f != null) f(m.WParam.ToInt32());
            }
            base.WndProc(ref m);
        }
    }
}
