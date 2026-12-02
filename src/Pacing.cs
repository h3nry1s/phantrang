using System;

namespace PhanTrang
{
    /// <summary>
    /// When the frames run while Phấn Trắng is on (YC-050). A projector or a TV shows 60 pictures a second, so the
    /// frames never come closer than <see cref="Gap"/>: a mouse move inside the gap waits for the frame at its end.
    /// While something moves the frame timer ticks every <see cref="BusyMs"/>; for <see cref="QuietAfter"/> seconds
    /// after that every <see cref="SettleMs"/> (a zoomed picture is sharpened 0.15 s after it rests, YC-048); then,
    /// with nothing moving, only every <see cref="IdleMs"/> (the hook check, the stuck buttons and the look at the
    /// monitors need no more). The 1 ms Windows timer is only asked for while busy (<see cref="FineTimer"/>).
    /// Pure: the clock is given, for the self-tests.
    /// </summary>
    public sealed class FramePacer
    {
        /// <summary>The shortest time between two frames: 60 a second (a hair less, so a 60 Hz mouse is never halved).</summary>
        public const double Gap = 1 / 60.0 - 0.0005;
        public const int BusyMs = 17, SettleMs = 50, IdleMs = 200;   // BusyMs ≥ Gap: a tick never comes inside the gap
        /// <summary>Seconds of calm after which the app counts as idle.</summary>
        public const double QuietAfter = 2;
        /// <summary>The shell windows (menus, taskbar) are looked for this often: busy, then idle.</summary>
        public const double ScanBusy = 0.1, ScanIdle = 0.5;

        public double LastFrame = double.NegativeInfinity;
        /// <summary>The last frame in which something moved.</summary>
        public double LastBusy = double.NegativeInfinity;

        /// <summary>A mouse move at 'now': draw a frame at once (false: the next tick draws it).</summary>
        public bool MoveDue(double now) { return now - LastFrame >= Gap; }

        /// <summary>Milliseconds until a move that came too soon may be drawn (at least 1).</summary>
        public int WaitMs(double now) { return Math.Max(1, (int)Math.Ceiling((Gap - (now - LastFrame)) * 1000)); }

        /// <summary>A frame was drawn at 'now'; 'busy' = something moves (the mouse, a press, a fade, a bar sliding).</summary>
        public void Drawn(double now, bool busy)
        {
            LastFrame = now;
            if (busy) LastBusy = now;
        }

        /// <summary>Nothing has moved for <see cref="QuietAfter"/> seconds.</summary>
        public bool Idle(double now) { return now - LastBusy >= QuietAfter; }

        /// <summary>
        /// The frame timer's interval after a frame at 'now': short while busy, longer while settling, long when idle.
        /// 'awake' keeps it at the settling pace (a caret blinking); 'until' is a moment something is due (a bar to hide),
        /// so the idle tick does not come late for it.
        /// </summary>
        public int Interval(double now, bool awake, double until)
        {
            double calm = now - LastBusy;
            int ms = calm <= 0 ? BusyMs : calm < QuietAfter || awake ? SettleMs : IdleMs;
            if (until > now && until - now < 60) ms = Math.Min(ms, Math.Max(BusyMs, (int)Math.Ceiling((until - now) * 1000)));
            return ms;
        }

        /// <summary>How long the shell windows found stay good: a fresh look 10 times a second while busy, twice when idle.</summary>
        public double ScanEvery(double now) { return Idle(now) ? ScanIdle : ScanBusy; }

        /// <summary>The 1 ms Windows timer is wanted (until <see cref="QuietAfter"/> seconds of calm).</summary>
        public bool WantsFineTimer(double now) { return !Idle(now); }
    }

    /// <summary>
    /// The frame timer: a message-only window with one Windows timer that every <see cref="Start"/> sets again from
    /// now (SetTimer with the same id replaces it), so the next tick always comes a whole interval after the last
    /// frame, whoever drew it. Ticks on the UI thread.
    /// </summary>
    public sealed class FrameTimer : System.Windows.Forms.NativeWindow, IDisposable
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern UIntPtr SetTimer(IntPtr hwnd, UIntPtr id, uint ms, IntPtr proc);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool KillTimer(IntPtr hwnd, UIntPtr id);
        const int WmTimer = 0x0113;
        static readonly UIntPtr Id = new UIntPtr(1);

        public event Action Tick;
        /// <summary>The interval now, in ms (0 = stopped).</summary>
        public int Interval { get; private set; }

        public FrameTimer() { CreateHandle(new System.Windows.Forms.CreateParams { Parent = new IntPtr(-3) /* HWND_MESSAGE */ }); }

        public void Start(int ms)
        {
            Interval = Math.Max(1, ms);
            SetTimer(Handle, Id, (uint)Interval, IntPtr.Zero);
        }

        public void Stop()
        {
            if (Interval == 0) return;
            Interval = 0;
            KillTimer(Handle, Id);
        }

        protected override void WndProc(ref System.Windows.Forms.Message m)
        {
            if (m.Msg == WmTimer && Interval > 0)
            {
                var t = Tick;
                if (t != null) t();
                return;
            }
            base.WndProc(ref m);
        }

        public void Dispose() { Stop(); DestroyHandle(); }
    }

    /// <summary>
    /// timeBeginPeriod(1) held at most once and always given back with timeEndPeriod(1) (YC-050): Windows keeps its
    /// whole clock at 1 ms while any program asks, which costs a laptop's battery.
    /// </summary>
    public sealed class FineTimer
    {
        public Func<uint, uint> Begin = Win32.timeBeginPeriod, End = Win32.timeEndPeriod;
        public bool Held { get; private set; }
        /// <summary>Calls made (for the self-tests).</summary>
        public int Begins, Ends;

        public void Want(bool want)
        {
            if (want == Held) return;
            Held = want;
            if (want) { Begins++; Begin(1); }
            else { Ends++; End(1); }
        }
    }
}
