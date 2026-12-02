using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PhanTrang
{
    /// <summary>
    /// The running app: it waits in the tray, and while switched on it covers the toolbar's monitor with the
    /// see-through layer (other monitors keep the ordinary mouse), shows the toolbar, hides the Windows pointer behind its own, and turns clicks into chalk,
    /// ink, stamps and text. This part holds the on/off switch, the frame loop and the mouse handling; the toolbar,
    /// typing, pictures and tray live in the other TeacherApp files.
    /// </summary>
    sealed partial class TeacherApp : ApplicationContext
    {
        enum Shortcut { Toggle = 1, Clear = 2, Escape = 3, Undo = 4, Redo = 5, Board = 6 }

        readonly Control ui = new Control();          // a handle on the UI thread to post work to
        readonly ScreenLayer layer = new ScreenLayer();
        readonly Toolbar toolbar = new Toolbar();
        readonly ClassPanel panel = new ClassPanel();  // «Lớp học» at the screen side (YC-031)
        readonly ClickGate gate = new ClickGate();
        readonly HotKeyWindow hotKeys = new HotKeyWindow();
        readonly QuickButton quick = new QuickButton();
        readonly HoldGuard holdGuard = new HoldGuard();
        readonly RawMouse rawMouse = new RawMouse();
        readonly GeoTools geo = new GeoTools();
        readonly List<ClassCard> cards = new List<ClassCard>();
        readonly System.Windows.Forms.Timer frames = new System.Windows.Forms.Timer();
        public readonly Sounds Sounds = new Sounds();

        bool on;                                       // switched on
        bool shortcutsPaused, escBound, editBound;
        bool menuOpen, dialogOpen, collapsed, windowsPointer;
        bool leftHeld, rightHeld;
        PointF pressedAt, panAt;
        readonly ZoomControl zoom;
        string toolBeforePan;                          // what the hand («Kéo trang») gives back
        readonly PinchTracker pinch = new PinchTracker();
        bool pinchHold;                                // two fingers came down during this press: nothing more is drawn until it is let go
        bool pinchCoached;                             // the two-finger hint was considered this run
        readonly Dictionary<string, double> lastCounted = new Dictionary<string, double>();
        double lastFrame, lastMoved, showBarUntil, lastZoneScan = -1, lastRaise, quietUntil, lastGateCheck;
        int lastX = int.MinValue, lastY;
        int movePosted, gateRestarts;
        double lastGateLog = -1000;
        RECT[] shellZones = new RECT[0], ownZones = new RECT[0];
        RECT work;
        double screenScale = 1;

        public event Action ActiveChanged;
        public bool IsActive { get { return on; } }
        Stage Stage { get { return layer.Stage; } }
        static double Now { get { return Clock.Now; } }
        bool MouseMode { get { return Settings.Tool == "mouse"; } }
        /// <summary>Typed text size on screen.</summary>
        float TypingScreenPx { get { return (float)(Catalog.TextSizeFraction * (layer.Monitor.Height > 0 ? layer.Monitor.Height : 1080)); } }
        /// <summary>Typed text size on the page: the usual screen size, so smaller on the page while zoomed in.</summary>
        float TypingPx { get { return TypingScreenPx * Stage.NewMarkScale; } }

        public TeacherApp(string[] args)
        {
            ui.CreateControl();
            // the zoom never changes in the middle of a line; whatever is half drawn is ended before it does
            zoom = new ZoomControl(() => Stage.View) { Busy = () => leftHeld && Settings.Tool != "pan", BeforeChange = () => Stage.EndAll() };
            gate.Report = OnGate;
            layer.Gesture += OnTouch;
            rawMouse.Button += (b, down) => { if (down) holdGuard.RawDown(b, Now); else holdGuard.RawUp(b, Now); };
            gate.HoleTest = geo.Hit;
            geo.ShiftHeld = () => ShiftDown;
            geo.StrokeBegin = p => { if (!on) return; var at = OnPage(p); Stage.EndAll(); Stage.BeginStroke(at, false); };
            geo.StrokeTo = p => { if (on && Stage.IsDrawing) Stage.ExtendStroke(OnPage(p)); };
            geo.StrokeEnd = () => { if (!on) return; Stage.EndAll(); Refresh(); };
            geo.Changed += () => { RefreshClassUi(); if (on) Frame(); };

            toolbar.MainButtons = MainButtons;
            toolbar.ChoiceButtons = ChoiceButtons;
            toolbar.Pressed = OnToolbar;
            panel.State = PanelNow;
            panel.Pressed = OnPanel;
            ClassSwitcher.OverBoard = show => OverBoard(show);   // «Lớp mới…» of the class menus, over a paused board (YC-029)

            hotKeys.Fired += id => OnShortcut((Shortcut)id);
            ApplyShortcuts();

            frames.Interval = 10;
            frames.Tick += (s, e) => Frame();

            SetUpTray();
            SystemEvents.SessionEnding += (s, e) => BlankCursor.Reset();
            Settings.Changed += ApplySettings;
            ApplySettings();
            quick.Clicked += () => Post(TurnOn);
            Startup(args);
            Usage.Start();
            StartAutoUpdate();   // «Tự cập nhật» (YC-036): only a Store copy, only when the setting is on
        }

        /// <summary>Runs 'a' on the UI thread after 'ms' milliseconds.</summary>
        static void After(int ms, Action a)
        {
            var t = new System.Windows.Forms.Timer { Interval = Math.Max(1, ms) };
            t.Tick += (s, e) => { t.Dispose(); a(); };
            t.Start();
        }

        /// <summary>Queues 'a' for the UI thread (safe from any thread, and harmless while shutting down).</summary>
        void Post(Action a)
        {
            try { if (ui.IsHandleCreated && !ui.IsDisposed) ui.BeginInvoke(a); }
            catch (InvalidOperationException) { }
        }

        // ---- settings & shortcuts ----

        void ApplySettings()
        {
            var look = Stage.Look;
            look.Kind = Settings.Pointer;
            look.Size = Settings.PointerSize;
            look.Shadow = Settings.Shadow;
            look.EraserRadius = Settings.Tool == "eraser" ? Stage.InkWidth * 3.5f : 0;
            Stage.InkColor = Catalog.InkColor;
            Stage.WidthFactor = Catalog.WidthFactor;
            Stage.VanishAfter = Settings.VanishSeconds;
            Stage.TypeLines = Settings.TypeLines;
            Stage.Invalidate();
            if (Stage.Typing && typePanel != null) Stage.ShowTyping(typePanel.Typed, Settings.TextFont, TypingPx);
            if (typePanel != null) typePanel.Refresh2();
            if (typePanel != null && !typePanel.IsDisposed && Math.Abs(typePanel.SizeSetting - Settings.TypePanelSize) > 0.001) Post(RebuildTypePanel);
            toolbar.Rebuild();
            if (panel.Active) panel.Rebuild();   // its size follows the toolbar's
            toolbar.ReloadPlace();
            gate.BypassKey = Settings.InteractVk;
            UpdateQuickButton();
            if (on) { UpdateInput(); Frame(); }
        }

        void UpdateQuickButton() { if (!on && Settings.QuickButton) quick.Show(); else quick.Hide(); }

        /// <summary>(Re)binds the user's three global shortcuts, unless a shortcut box in Settings is listening.</summary>
        public void ApplyShortcuts()
        {
            foreach (var s in new[] { Shortcut.Toggle, Shortcut.Clear, Shortcut.Board }) hotKeys.Unbind((int)s);
            if (shortcutsPaused) return;
            Bind(Shortcut.Toggle, Settings.ToggleKey);
            Bind(Shortcut.Clear, Settings.ClearKey);
            Bind(Shortcut.Board, Settings.BoardKey);
        }

        void Bind(Shortcut id, KeyCombo combo)
        {
            if (!combo.IsNone && !hotKeys.Bind((int)id, combo.Mods, combo.Key)) Log.Write("phím tắt " + combo.Display + " đã bị ứng dụng khác dùng");
        }

        /// <summary>While a shortcut box in Settings has focus, pressing the current shortcut must reach it.</summary>
        public void PauseShortcuts(bool pause) { shortcutsPaused = pause; ApplyShortcuts(); }

        void OnShortcut(Shortcut s)
        {
            switch (s)
            {
                case Shortcut.Toggle: Toggle(); break;
                case Shortcut.Clear: ClearInk(); break;
                case Shortcut.Board: ToggleBoard(); break;
                case Shortcut.Undo: Stage.Undo(); Refresh(); break;
                case Shortcut.Redo: Stage.Redo(); Refresh(); break;
                case Shortcut.Escape:
                    // Esc steps back one level: placing a picture, a chosen picture, open choices, then off
                    if (Stage.Pictures.Placing) { Stage.Pictures.Cancel(); UpdateInput(); Frame(); }
                    else if (Stage.Pictures.Chosen != null) { Stage.Pictures.Choose(null); Refresh(); }
                    else if (toolbar.ChoicesOpen) toolbar.CloseChoices();
                    else if (Stage.Book.Frozen != null) ExitFreeze();   // a frozen screen first goes back to the live one
                    else TurnOff();
                    break;
            }
        }

        /// <summary>
        /// Who gets the mouse and keys right now. Clicks are captured while on, unless in Chuột mode (except to put
        /// down a picture, and on the frozen screen, which hides what is below) or while a menu or dialog is open.
        /// Esc and Ctrl+Z/Y are ours only while clicks are.
        /// </summary>
        void UpdateInput()
        {
            bool frozen = Stage.Book.Frozen != null;
            bool capture = on && !menuOpen && !dialogOpen && (!MouseMode || Stage.Pictures.Placing || frozen);
            gate.Capturing = capture;
            gate.NoBypass = frozen;
            // Ctrl + wheel zooms the board page, or freezes the screen and zooms it; the plain wheel only moves what is zoomed in
            gate.WheelZooms = capture;
            gate.WheelPans = capture && Stage.Book.Zoomable && zoom.Zoomed;
            bool typingFocused = typePanel != null && typePanel.Visible;
            BindEscape(capture && !typingFocused);
            BindEdit(capture && !MouseMode && !(typingFocused && typePanel.ContainsFocus));
        }

        void BindEscape(bool want)
        {
            if (want == escBound) return;
            escBound = want;
            if (want) hotKeys.Bind((int)Shortcut.Escape, 0, Keys.Escape); else hotKeys.Unbind((int)Shortcut.Escape);
        }

        void BindEdit(bool want)
        {
            if (want == editBound) return;
            editBound = want;
            if (want)
            {
                hotKeys.Bind((int)Shortcut.Undo, Win32.Mod.Ctrl, Keys.Z);
                hotKeys.Bind((int)Shortcut.Redo, Win32.Mod.Ctrl, Keys.Y);
            }
            else
            {
                hotKeys.Unbind((int)Shortcut.Undo);
                hotKeys.Unbind((int)Shortcut.Redo);
            }
        }

        public void ToggleFromSettings() { Toggle(); }

        public void ClearInk()
        {
            Stage.ClearInk();
            if (typePanel != null && typePanel.Visible) Stage.ShowTyping(typePanel.Typed, Settings.TextFont, TypingPx);
            Refresh();
        }

        void Refresh()
        {
            FollowPage();
            toolbar.Rebuild();
            if (on) Frame();
        }

        // ---- on / off ----

        void Toggle() { if (on) TurnOff(); else TurnOn(); }

        void TurnOn()
        {
            if (on) return;
            if (!gate.Start())
            {
                // without the mouse gate every click would go to the slide underneath while we draw: stay off
                Log.Write("không cài được bộ bắt chuột (WH_MOUSE_LL)");
                gate.Stop();
                MessageBox.Show("Phấn Trắng chưa bật được vì Windows không cho theo dõi chuột lúc này.\n\nThầy cô thử lại sau ít giây, hoặc khởi động lại máy.",
                    "Phấn Trắng", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            Usage.Count("on");
            on = true;
            if (MouseMode || Settings.Tool == "pan") Settings.Tool = "pointer";   // switching on means: show the chalk (and the page starts at 100 %)
            windowsPointer = false;
            Stage.Look.Hidden = false;
            // the board goes on the toolbar's monitor (the one it was last dropped on), not wherever the mouse is
            var mouseScreen = Win32.ScreenAtCursor();
            toolbar.Follow(mouseScreen);
            var screen = BoardScreen.Choose(toolbar.HasMonitor, toolbar.Monitor, mouseScreen);
            work = screen.Work; screenScale = screen.Scale;
            layer.Cover(screen.Bounds);
            gate.CaptureArea = screen.Bounds;
            ApplySettings();
            layer.Show();
            toolbar.Show();
            showBarUntil = Now + 3;
            BlankCursor.Apply();
            UpdateInput();
            Win32.timeBeginPeriod(1);
            rawMouse.Start();
            lastFrame = lastMoved = lastGateCheck = Now;
            frames.Start();
            SetTrayIcon(true);
            quick.Hide();
            if (Settings.Tool == "type") OpenTyping();
            Frame();
            After(60, () => { if (on) Restack(); });
            if (ActiveChanged != null) ActiveChanged();
        }

        void TurnOff()
        {
            if (!on) return;
            CloseTyping();
            on = false;
            frames.Stop();
            Win32.timeEndPeriod(1);
            gate.Capturing = false;
            gate.Stop();
            BindEscape(false);
            rawMouse.Stop();
            BindEdit(false);
            leftHeld = rightHeld = false;
            layer.TakeTouch(false);
            pinch.Reset();
            pinchHold = false;
            Stage.EndAll();
            Stage.Unfreeze();
            Stage.ClearScreen();
            Stage.SetBoard("none");
            layer.Hide();
            toolbar.Hide();
            panel.Hide();
            geo.HideAll();
            BlankCursor.Lift();
            SetTrayIcon(false);
            UpdateQuickButton();
            var sw = settingsWin;
            if (sw != null && !sw.IsDisposed) Win32.SetWindowPos(sw.Handle, Win32.NotTopmost, 0, 0, 0, 0, Win32.Swp.KeepPlace);
            if (ActiveChanged != null) ActiveChanged();
        }

        /// <summary>Switch off after an unexpected error; whatever happens, the Windows pointer comes back.</summary>
        public void TurnOffSafely()
        {
            try { TurnOff(); }
            catch (Exception e) { Log.Write("tắt sau lỗi: " + e.Message); BlankCursor.Reset(); }
        }

        // ---- mouse ----

        /// <summary>Called on the gate's thread: only hands the event to the UI thread.</summary>
        void OnGate(GateEvent e)
        {
            switch (e.Kind)
            {
                case GateKind.Move:
                    // many moves arrive between frames; keep at most one waiting
                    if (Interlocked.Exchange(ref movePosted, 1) == 0)
                        Post(() => { Interlocked.Exchange(ref movePosted, 0); if (on && Now - lastFrame >= 1 / 144.0) Frame(); });
                    break;
                case GateKind.Down: Post(() => Pressed(e.Button, e.At)); break;
                case GateKind.Up: Post(() => Released(e.Button)); break;
                case GateKind.BypassDown: Post(BypassPressed); break;
                case GateKind.BypassUp: Post(() => { Stage.Look.Held = false; quietUntil = Now + 1; }); break;
                case GateKind.Wheel: Post(() => Wheeled(e)); break;
            }
        }

        // ---- zoom (board pages) ----

        /// <summary>Counts a zoom gesture once, not every wheel notch or every move of the hand.</summary>
        void CountGesture(string key)
        {
            double last;
            if (!lastCounted.TryGetValue(key, out last) || Now - last > 2) Usage.Count(key);
            lastCounted[key] = Now;
        }

        /// <summary>Another page, the board switched off: back to 100 %.</summary>
        void FollowPage()
        {
            if (zoom.Follow(on && Stage.Book.Zoomable ? Stage.Current : null)) Zoomed();
        }

        /// <summary>
        /// Takes a still picture of the board's monitor and shows it in place of the live screen (the zoom then works
        /// on it like on a board page). Our own windows are hidden for the moment of the picture. True when frozen.
        /// </summary>
        bool FreezeScreen()
        {
            if (Stage.Book.Frozen != null) return true;
            if (!on || Stage.Book.OnBoard || leftHeld) return false;
            Stage.EndAll();
            var m = layer.Monitor;
            Bitmap shot = null;
            layer.Hide();
            toolbar.Hide();
            bool panelShown = panel.Active;
            panel.Hide();   // not in the picture
            try
            {
                ScreenCapture.Settle();
                shot = ScreenCapture.Grab(m);
                if (shot != null) Stage.Freeze(shot);
            }
            catch (Exception e)
            {
                Log.Write("chụp màn hình để phóng không được: " + e.Message);
                if (shot != null && Stage.Book.Frozen == null) shot.Dispose();
            }
            finally
            {
                layer.Show();
                toolbar.Show();
                if (panelShown) panel.Show();
                showBarUntil = Math.Max(showBarUntil, Now + 1.5);
            }
            if (Stage.Book.Frozen == null) return false;
            Usage.Count("zoom.screen");
            FollowPage();
            if (MouseMode) SetTool("pan");   // nothing to click through to on a picture: the mouse moves it instead
            RefreshTyping();
            UpdateInput();
            toolbar.Coach(new[] { new[] { "Màn hình", "đang đứng hình" }, new[] { "Esc", "để quay lại" } });
            return true;
        }

        /// <summary>The frozen screen goes and the live screen is back, at 100 %, with what was drawn on the picture.</summary>
        void ExitFreeze(bool repaint = true)
        {
            if (!Stage.Unfreeze()) return;
            FollowPage();
            if (Settings.Tool == "pan") SetTool(toolBeforePan ?? "pointer");
            RefreshTyping();
            UpdateInput();
            lastMoved = Now;
            if (repaint) Refresh(); else toolbar.Rebuild();
        }

        /// <summary>After any change of zoom: the hand goes away at 100 %, a half-typed line takes its new size, the bar its new %.</summary>
        void Zoomed()
        {
            // the frozen screen lasts only while zoomed in: back at 100 % (−, %, the wheel) the live screen returns
            if (Stage.Book.Frozen != null && !zoom.Zoomed) { ExitFreeze(); return; }
            if (Settings.Tool == "pan" && !zoom.Zoomed) SetTool(toolBeforePan ?? "pointer");
            RefreshTyping();
            toolbar.Rebuild();
            lastMoved = Now;
        }

        /// <summary>The first three times the page is zoomed in: how to zoom with the wheel and how to come back.</summary>
        void ZoomCoach()
        {
            if (!zoom.Zoomed || Stage.Book.Frozen != null || Settings.HintSeen("zoom") >= 3) return;
            Settings.MarkHint("zoom");
            toolbar.Coach(new[] { new[] { "Giữ Ctrl rồi lăn chuột", "để phóng to, thu nhỏ" }, new[] { "Bấm số %", "để về 100%" } });
        }

        /// <summary>Ctrl + wheel zooms around the mouse; the plain wheel (Shift: sideways) moves a zoomed-in page.</summary>
        void Wheeled(GateEvent e)
        {
            if (!on) return;
            if (!Stage.Book.Zoomable)
            {
                // the live screen: a whole notch of Ctrl + wheel up freezes it, then zooms the picture around the mouse
                if (!e.Ctrl || e.Sideways) return;
                int notches = zoom.Gather(e.Delta);
                if (notches <= 0 || !FreezeScreen()) return;
                if (!zoom.ZoomBy(notches, ToLayer(e.At))) { ExitFreeze(); return; }
                CountGesture("zoom.wheel");
                Zoomed();
                Refresh();
                return;
            }
            FollowPage();
            if (e.Ctrl && !e.Sideways)
            {
                if (!zoom.Wheel(e.Delta, ToLayer(e.At))) return;
                CountGesture("zoom.wheel");
                ZoomCoach();
            }
            else
            {
                if (!zoom.WheelPan(e.Delta, e.Sideways, e.Shift)) return;
                CountGesture("zoom.pan");
            }
            Zoomed();
            Frame();
        }

        /// <summary>
        /// − · % · + on the bar: around the middle of the screen; the % goes back to 100 %. On the live screen + freezes
        /// it first; «Thoát phóng» goes back to the live screen.
        /// </summary>
        void ZoomButton(string arg)
        {
            if (!on) return;
            if (arg == "exit") { ExitFreeze(); return; }
            if (!Stage.Book.Zoomable && !(arg == "in" && FreezeScreen())) return;
            FollowPage();
            var middle = new PointF(Stage.View.W / 2f, Stage.View.H / 2f);
            bool changed = arg == "in" ? zoom.In(middle) : arg == "out" ? zoom.Out(middle) : arg == "reset" && zoom.Reset();
            if (!changed)
            {
                if (Stage.Book.Frozen != null && !zoom.Zoomed) ExitFreeze();   // never left frozen at 100 %
                return;
            }
            CountGesture("zoom.button");
            if (arg == "in") ZoomCoach();
            Zoomed();
            Refresh();
        }

        // ---- two fingers (touch screens) ----

        /// <summary>
        /// The layer catches touches (so Windows sends it the two-finger zoom and move) only on a page that hides what
        /// is below; see <see cref="TouchRules.TakesTouch"/>. It never changes in the middle of a press or a pinch.
        /// </summary>
        void UpdateTouch(bool bypass, bool overHole)
        {
            bool want = TouchRules.TakesTouch(TouchRules.MultiTouch(Win32.GetSystemMetrics(Win32.SmDigitizer)), on, Stage.Book.Zoomable, MouseMode, bypass, overHole);
            if (want == layer.TakesTouch || leftHeld || pinch.Active) return;
            layer.TakeTouch(want);
            if (!want || pinchCoached || !Stage.Book.OnBoard) return;
            // the first three times on a touch screen: how to zoom with two fingers (never promised on a screen without touch)
            pinchCoached = true;
            if (Settings.HintSeen("pinch") >= 3 || !TouchRules.MultiTouch(Win32.GetSystemMetrics(Win32.SmDigitizer))) return;
            Settings.MarkHint("pinch");
            toolbar.Coach(new[] { new[] { "Chụm hai ngón", "để phóng to, thu nhỏ" }, new[] { "Hai ngón kéo", "để dời trang" } });
        }

        /// <summary>
        /// A two-finger zoom or move on the layer. When the second finger lands, the line the first one began is ended
        /// (or dropped, if it was only that finger touching down), and that press draws nothing more.
        /// </summary>
        void OnTouch(TouchGesture g)
        {
            if (!on) { pinch.Reset(); return; }
            var s = pinch.Feed(g);
            if (s.Began && leftHeld)
            {
                pinchHold = true;
                Stage.DropFreshStroke(Now);
                Stage.EndAll();
                toolbar.Rebuild();
            }
            if (s.Changed && Stage.Book.Zoomable)
            {
                FollowPage();
                if (zoom.Pinch(s.Scale, ToLayer(s.At), s.Dx, s.Dy))
                {
                    CountGesture("zoom.pinch");
                    // a frozen screen pinched back to 100 % stays until the fingers lift, so the pinch is not cut off
                    if (Stage.Book.Frozen != null && !zoom.Zoomed) { RefreshTyping(); toolbar.Rebuild(); lastMoved = Now; }
                    else Zoomed();
                }
            }
            if (s.Ended && Stage.Book.Frozen != null && !zoom.Zoomed) ExitFreeze();
            else if (s.Changed || s.Began || s.Ended) Frame();
        }

        /// <summary>A desktop point on the layer's screen (where the pointer and the rulers are drawn).</summary>
        PointF ToLayer(POINT p) { var m = layer.Monitor; return new PointF(p.X - m.Left, p.Y - m.Top); }
        /// <summary>A desktop point on the page being written on (through the zoom): every tool works with these.</summary>
        PointF OnPage(PointF desktop) { var m = layer.Monitor; return Stage.ToPage(new PointF(desktop.X - m.Left, desktop.Y - m.Top)); }
        static bool ShiftDown { get { return Win32.KeyDown(Win32.Vk.Shift); } }

        void Pressed(int button, POINT p)
        {
            if (!on) return;
            toolbar.CloseChoices();
            Stage.Look.Press();
            var screen = ToLayer(p);
            var at = Stage.ToPage(screen);
            lastMoved = Now;

            if (Stage.Pictures.Placing)
            {
                // a left click puts the picture down; a right click changes the teacher's mind
                if (button == 0)
                {
                    Stage.Pictures.Drop(at);
                    Sounds.StampSound();
                    if (Settings.Tool != "image") SetTool("image");   // the new picture is chosen: arrange it straight away
                }
                else Stage.Pictures.Cancel();
                UpdateInput();
                Refresh();
                return;
            }

            string tool = Settings.Tool;
            if (button == 1 || tool == "pointer") Stage.Look.Tap(screen);   // only the ring: a plain tap makes no sound
            if (button == 1) { rightHeld = true; holdGuard.Pressed(1, Now); Frame(); return; }

            leftHeld = true;
            holdGuard.Pressed(0, Now);
            pressedAt = screen;
            if (pinch.Active) { pinchHold = true; Frame(); return; }   // a finger of a pinch in progress: it draws nothing
            switch (tool)
            {
                case "stamp": Stage.AddStamp(Settings.StampKind, at); Sounds.StampSound(); toolbar.Rebuild(); break;
                case "eraser": Stage.EraseAt(at); break;
                case "image": Stage.Pictures.Grab(at); toolbar.Rebuild(); break;
                case "pan": panAt = screen; break;   // the hand holds the page: nothing is drawn
                case "type":
                    // the click chooses where the next line goes; a half-typed line is kept where it was
                    if (typePanel != null && typePanel.Typed.Trim().Length > 0) { Stage.CommitTyping(); typePanel.ClearText(); }
                    Stage.Caret = new PointF(at.X, Settings.TypeLines ? Stage.SnapToLine(at.Y, TypingPx) : at.Y - TypingPx * 0.6f);
                    OpenTyping();
                    break;
            }
            Frame();
        }

        void Released(int button)
        {
            holdGuard.Released(button);
            if (button == 0) { toolbar.EndDrag(); pinchHold = false; }
            if (button == 0 && leftHeld) { leftHeld = false; Stage.EndAll(); toolbar.Rebuild(); }
            else if (button == 1) rightHeld = false;
            if (!leftHeld && !rightHeld) Stage.Look.Held = false;
            if (on) Frame();
        }

        void BypassPressed()
        {
            if (!on) return;
            Stage.Look.Press();
            if (Settings.InteractKey == "alt")
            {
                // a lone Alt press and release would open the slide program's menu bar: send an unused key in between
                Win32.keybd_event(0xE8, 0, 0, UIntPtr.Zero);
                Win32.keybd_event(0xE8, 0, 2 /* KEYUP */, UIntPtr.Zero);
            }
            lastMoved = Now;
        }

        /// <summary>
        /// The left button is held and the mouse moved to 'screen' (layer coordinates, like pressedAt): continue
        /// whatever the tool does, on the page.
        /// </summary>
        void Dragged(PointF screen)
        {
            float dx = screen.X - pressedAt.X, dy = screen.Y - pressedAt.Y;
            bool started = dx * dx + dy * dy >= 16;   // a few screen pixels, so a plain click draws nothing
            string tool = Settings.Tool;
            var from = Stage.ToPage(pressedAt);
            switch (tool)
            {
                case "draw":
                case "hl":
                case "vanish":
                    if (geo.Any)
                    {
                        // a line started beside a ruler or a set square runs along its edge (the rulers stay on the screen)
                        var m = layer.Monitor;
                        var q = new PointF(screen.X + m.Left, screen.Y + m.Top);
                        if (geo.Snap(new PointF(pressedAt.X + m.Left, pressedAt.Y + m.Top), ref q)) screen = new PointF(q.X - m.Left, q.Y - m.Top);
                    }
                    if (!Stage.IsDrawing && started) Stage.BeginStroke(from, tool == "hl", tool == "vanish");
                    if (Stage.IsDrawing) Stage.ExtendStroke(Stage.ToPage(screen));
                    break;
                case "shape":
                    string kind = Settings.ShapeKind;
                    var at = Stage.ToPage(screen);
                    var end = ShiftDown ? ShapeMark.Constrain(kind, from, at) : at;
                    if (Stage.CurrentShape != null) Stage.UpdateShape(end);
                    else if (started) Stage.BeginShape(kind, from, end);
                    break;
                case "eraser": Stage.EraseAt(Stage.ToPage(screen)); break;
                case "image": if (Stage.Pictures.Dragging) Stage.Pictures.Drag(Stage.ToPage(screen), ShiftDown); break;
                case "pan":
                    // the page follows the hand (as far as it still covers the screen)
                    if (Stage.Book.Zoomable && zoom.Pan(screen.X - panAt.X, screen.Y - panAt.Y)) CountGesture("zoom.pan");
                    panAt = screen;
                    break;
            }
        }

        // ---- frames ----

        /// <summary>
        /// Shell surfaces (taskbar, menus, flyouts) and our own windows: there the Windows pointer comes back and clicks
        /// go through. On the frozen screen the shell is hidden under the picture: only our own windows count.
        /// </summary>
        RECT[] Zones(double now)
        {
            if (now - lastZoneScan > 0.1)
            {
                lastZoneScan = now;
                var own = new List<RECT>();
                foreach (var f in Floating)
                {
                    RECT r;
                    if (f != null && !f.IsDisposed && f.Visible && f.WindowState != FormWindowState.Minimized && Win32.GetWindowRect(f.Handle, out r)) own.Add(r);
                }
                ownZones = own.ToArray();
                shellZones = ShellZones.Scan().Concat(own).ToArray();
            }
            return Stage.Book.Frozen != null ? ownZones : shellZones;
        }

        /// <summary>
        /// Windows quietly removes a low-level mouse hook that once answered too slowly. If the mouse keeps moving
        /// but the gate hears nothing, it is put back, so clicks never start going to the slide while drawing.
        /// </summary>
        void WatchGate(double now)
        {
            if (now - lastGateCheck < 1) return;
            lastGateCheck = now;
            if (gate.SilentFor < 0.5) { gateRestarts = 0; return; }   // it hears the mouse: all well
            // Some devices move the pointer without passing through low-level hooks; after a few tries that
            // changed nothing, stop retrying rather than restarting the hook every second.
            if (now - lastMoved >= 0.5 || gate.SilentFor <= 1.5 || gateRestarts >= 3) return;
            gateRestarts++;
            if (now - lastGateLog > 600) { lastGateLog = now; Log.Write("bộ bắt chuột không nhận được chuột, cài lại (lần " + gateRestarts + ")"); }
            if (!gate.Restart()) { Log.Write("cài lại bộ bắt chuột không được"); TurnOff(); }
            else UpdateInput();
        }

        /// <summary>
        /// Ends a press whose release Windows never passed to the gate (see <see cref="HoldGuard"/>), so a line
        /// never keeps following the mouse after the button is up.
        /// </summary>
        void CheckStuckButtons(double now)
        {
            for (int b = 0; b < 2; b++)
            {
                bool held = b == 0 ? leftHeld : rightHeld;
                if (!held || !holdGuard.Stuck(b, now)) continue;
                holdGuard.Released(b);
                Log.Write("nút chuột đã nhả nhưng không được báo, tự kết thúc (nút " + b + ")");
                int button = b;
                Post(() => Released(button));
            }
        }

        void Frame()
        {
            if (!on) return;
            double now = Now, dt = now - lastFrame;
            lastFrame = now;
            var p = Win32.CursorPos();
            if (p.X != lastX || p.Y != lastY) { lastX = p.X; lastY = p.Y; lastMoved = now; }
            WatchGate(now);
            CheckStuckButtons(now);
            if (!on) return;
            FollowPage();

            // the board stays on the toolbar's monitor: it moves only when the bar is dropped on another one
            // (or its monitor was unplugged and the bar went back to the main one)
            var mouseScreen = Win32.ScreenAt(p.X, p.Y);
            toolbar.Follow(mouseScreen);
            var screen = BoardScreen.Choose(toolbar.HasMonitor, toolbar.Monitor, mouseScreen);
            work = screen.Work; screenScale = screen.Scale;
            if (!screen.Bounds.SameAs(layer.Monitor))
            {
                if (leftHeld) { leftHeld = false; Stage.EndAll(); Stage.Look.Held = false; }
                ExitFreeze(false);   // the picture belongs to the old monitor

                layer.Cover(screen.Bounds);
                gate.CaptureArea = screen.Bounds;
                Stage.Look.EraserRadius = Settings.Tool == "eraser" ? Stage.InkWidth * 3.5f : 0;
                RefreshTyping();
                showBarUntil = Math.Max(showBarUntil, now + 1.5);
            }

            // off the board's monitor the mouse is the ordinary Windows mouse; a line held across the edge ends there
            bool offBoard = !BoardScreen.Owns(layer.Monitor, p.X, p.Y);
            if (offBoard && leftHeld) { leftHeld = false; Stage.EndAll(); Stage.Look.Held = false; toolbar.Rebuild(); }

            FollowPanel(p);
            var zones = Zones(now);
            bool overZone = zones.Any(z => z.Contains(p.X, p.Y));
            if (!overZone && geo.Hit(p.X, p.Y)) overZone = true;   // on a ruler or a protractor: the Windows pointer, to grab it
            // over the toolbar the Windows pointer comes back, so the chalk never hides the buttons
            if (toolbar.Revealed && toolbar.ScreenRects.Any(r => r.Contains(p.X, p.Y))) overZone = true;
            if (panel.ScreenBox.Contains(p.X, p.Y)) overZone = true;   // and over the «Lớp học» panel

            bool drawing = Stage.IsDrawing;
            bool bypass = gate.BypassHeld && Stage.Book.Frozen == null;

            bool wantWindowsPointer = !drawing && ((bypass && !Settings.InteractKeepsPointer) || overZone || offBoard || menuOpen || dialogOpen || MouseMode || Settings.Tool == "image" || Settings.Tool == "pan");
            if (wantWindowsPointer != windowsPointer)
            {
                windowsPointer = wantWindowsPointer;
                Stage.Look.Hidden = wantWindowsPointer;
                if (wantWindowsPointer) BlankCursor.Lift(); else BlankCursor.Apply();
            }

            // while a line is being drawn the bar steps back: faint (or gone, if the teacher chose so) and not in the way of the chalk
            toolbar.Drag();
            bool barWanted = Settings.ToolbarAlways || toolbar.Dragging || toolbar.Near(p.X, p.Y) || now < showBarUntil;
            toolbar.Reveal(barWanted && !drawing, barWanted ? Settings.ToolbarDim : 0);
            bool barMoving = toolbar.Animate(dt);
            toolbar.Hover(p.X, p.Y);

            var holes = new List<RECT>(zones);
            if (toolbar.Revealed) holes.AddRange(toolbar.ScreenRects);
            var pb = panel.ScreenBox;
            if (!pb.IsEmpty) holes.Add(new RECT(pb.Left, pb.Top, pb.Right, pb.Bottom));   // its clicks are its own
            gate.Holes = holes.ToArray();
            UpdateInput();
            UpdateTouch(bypass, overZone);

            var at = ToLayer(p);
            if (leftHeld && !pinchHold) Dragged(at);
            layer.Frame(at.X, at.Y, dt, now);

            if (now - lastRaise > 1) { lastRaise = now; Restack(); }

            // fast frames while something moves, slow ones while idle
            bool busy = now - lastMoved < 0.5 || Stage.IsSettling || Stage.Look.Held || leftHeld || barMoving || now < quietUntil;
            int interval = busy ? 10 : 50;
            if (frames.Interval != interval) frames.Interval = interval;
        }

        /// <summary>
        /// The «Lớp học» panel follows the toolbar's monitor and keeps clear of the bar; it shows while the bar is not
        /// folded (Thu gọn), as its tab when the teacher folded the panel.
        /// </summary>
        void FollowPanel(POINT p)
        {
            panel.Drag();   // dragged by its title or tab (YC-034)
            if (toolbar.HasMonitor) panel.Follow(toolbar.Monitor, toolbar.ScreenTray);
            bool wanted = on && !collapsed;
            if (wanted != panel.Active) { if (wanted) panel.Show(); else panel.Hide(); }
            panel.Hover(p.X, p.Y);
        }

        /// <summary>Keeps the layering right: the ink layer, then our windows above it, then the toolbar on top.</summary>
        void Restack()
        {
            if (dialogOpen) return;   // the open/save dialog stays above the board
            layer.Raise();
            panel.Raise();   // above the board, below the cards, the instruments and the bar
            foreach (var f in Floating)
                if (f != null && !f.IsDisposed && f.Visible && f.WindowState != FormWindowState.Minimized)
                    Win32.SetWindowPos(f.Handle, Win32.Topmost, 0, 0, 0, 0, Win32.Swp.KeepPlace);
            geo.Raise();
            toolbar.Raise();
            ShellZones.RaiseOurMenus();   // an open menu stays above the board, the panel and the bar (YC-035)
        }
    }
}
