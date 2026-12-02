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
    /// The running app: it waits in the tray, and while switched on it covers the monitors with see-through layers,
    /// shows the toolbars, hides the Windows pointer behind its own, and turns clicks into chalk, ink, stamps and text.
    /// «Mỗi màn hình một thanh» (toolbarScreens=each, the default since YC-040): every monitor (also one plugged in while on)
    /// has its own board and its own toolbar (<see cref="BoardSet"/>, <see cref="MonitorBoard.Bar"/>); a press goes to
    /// the board under it, a press on a bar to that bar's board. «Chỉ một màn hình» (one): a single bar, and the board on
    /// its monitor, as in 1.4.0. This part holds the on/off switch, the frame loop and the mouse handling; the toolbars,
    /// typing, pictures and tray live in the other TeacherApp files.
    /// </summary>
    sealed partial class TeacherApp : ApplicationContext
    {
        enum Shortcut { Toggle = 1, Clear = 2, Escape = 3, Undo = 4, Redo = 5, Board = 6 }

        readonly Control ui = new Control();          // a handle on the UI thread to post work to
        readonly BoardSet boards;
        readonly ClassPanel panel = new ClassPanel();  // «Lớp học» at the screen side (YC-031)
        readonly ClickGate gate = new ClickGate();
        readonly HotKeyWindow hotKeys = new HotKeyWindow();
        readonly QuickButton quick = new QuickButton();
        readonly HoldGuard holdGuard = new HoldGuard();
        readonly RawMouse rawMouse = new RawMouse();
        readonly GeoTools geo = new GeoTools();
        readonly List<ClassCard> cards = new List<ClassCard>();
        readonly FrameTimer frames = new FrameTimer();       // re-armed after every frame (YC-050)
        readonly FramePacer pacer = new FramePacer();       // at most 60 frames a second, few wake-ups when idle
        readonly FineTimer fine = new FineTimer();          // the 1 ms Windows timer, only while busy
        public readonly Sounds Sounds = new Sounds();

        bool on;                                       // switched on
        bool shortcutsPaused, escBound, editBound;
        bool menuOpen, dialogOpen, windowsPointer;
        bool rightHeld;
        bool pinchCoached;                             // the two-finger hint was considered this run
        List<ScreenInfo> screensNow;                   // the monitors now, in the «each» mode (read when switched on, then looked at again: YC-043)
        double lastScreenLook;                         // when the monitors were last looked at (once a second while on)
        bool placing;                                  // the boards are being put on their monitors (Place is not entered again)
        ToolState savedTools;                          // the tool choices as last saved (to see what Cài đặt changed)
        MonitorBoard savingFrom;                       // the board whose tools are being saved right now
        MonitorBoard geoBoard;                         // the board a line along a ruler is drawn on
        int settingsApplied;
        readonly Dictionary<string, double> lastCounted = new Dictionary<string, double>();
        double lastFrame, lastMoved, lastZoneScan = -1, lastRaise, quietUntil, lastGateCheck;
        int lastX = int.MinValue, lastY;
        int movePosted, gateRestarts;
        int heldPress;                                 // the number of the left press held now (its points in gate.Moves)
        readonly POINT[] moved = new POINT[MoveQueue.Size];
        double lastGateLog = -1000;
        RECT[] shellZones = new RECT[0], ownZones = new RECT[0];
        RECT work;
        double screenScale = 1;

        public event Action ActiveChanged;
        public bool IsActive { get { return on; } }
        /// <summary>
        /// The main board: the only one in the «one» mode (on the bar's monitor); in the «each» mode the one on the main
        /// monitor. The tray menu, the dialogs and the «Lớp học» panel go with it.
        /// </summary>
        MonitorBoard Main { get { return boards.Main; } }
        /// <summary>The main board's Stage.</summary>
        Stage Stage { get { return Main.Stage; } }
        /// <summary>The board under the mouse, or else the main one: where the global shortcuts act.</summary>
        MonitorBoard UnderMouse { get { var p = Win32.CursorPos(); return boards.At(p.X, p.Y) ?? Main; } }
        static double Now { get { return Clock.Now; } }
        /// <summary>Typed text size on the screen of the board being typed on.</summary>
        float TypingScreenPx { get { return TypeBoard.TypingScreenPx; } }
        /// <summary>Typed text size on the page: the usual screen size, so smaller on the page while zoomed in.</summary>
        float TypingPx { get { return TypingScreenPx * TypeBoard.Stage.NewMarkScale; } }

        public TeacherApp(string[] args)
        {
            ui.CreateControl();
            savedTools = ToolState.FromSettings();
            boards = new BoardSet(NewBoard);
            gate.Report = OnGate;
            rawMouse.Button += (b, down) => { if (down) holdGuard.RawDown(b, Now); else holdGuard.RawUp(b, Now); };
            gate.HoleTest = geo.Hit;
            geo.ShiftHeld = () => ShiftDown;
            // a line along a ruler goes onto the board under the ruler's edge
            geo.StrokeBegin = p => { if (!on) return; var b = geoBoard = boards.At((int)p.X, (int)p.Y) ?? Main; var at = b.OnPage(p); b.Stage.EndAll(); b.Stage.BeginStroke(at, false); };
            geo.StrokeTo = p => { var b = geoBoard; if (on && b != null && b.Stage.IsDrawing) b.Stage.ExtendStroke(b.OnPage(p)); };
            geo.StrokeEnd = () => { var b = geoBoard; geoBoard = null; if (!on || b == null) return; b.Stage.EndAll(); Refresh(); };
            geo.Changed += () => { RefreshClassUi(); if (on) Frame(); };

            panel.State = PanelNow;
            panel.Pressed = OnPanel;
            ClassSwitcher.OverBoard = show => OverBoard(show);   // «Lớp mới…» of the class menus, over a paused board (YC-029)

            hotKeys.Fired += id => OnShortcut((Shortcut)id);
            ApplyShortcuts();

            frames.Tick += Frame;

            SetUpTray();
            SystemEvents.SessionEnding += (s, e) => BlankCursor.Reset();
            // a monitor plugged in or out, Win+P, a new resolution: may come on another thread, so only queued here (YC-043)
            SystemEvents.DisplaySettingsChanged += (s, e) => Post(LookAtScreens);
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

        /// <summary>A new board: its own layer and its own toolbar, starting from the tools saved last time.</summary>
        MonitorBoard NewBoard()
        {
            var b = new MonitorBoard(new ScreenLayer(), ToolState.FromSettings());
            GiveBar(b);
            b.Gesture += OnTouch;
            ApplyBoard(b);
            return b;
        }

        void ApplySettings()
        {
            settingsApplied++;
            // a tool choice changed from outside a board (Cài đặt, the typing panel, the toolbar) goes to the board it was made for
            var now = ToolState.FromSettings();
            ToolState.Carry(savedTools, now, (savingFrom ?? Main).Tools);
            savedTools = now;
            foreach (var b in boards.All) ApplyBoard(b);
            var ts = TypeBoard.Stage;
            if (ts.Typing && typePanel != null) ts.ShowTyping(typePanel.Typed, Settings.TextFont, TypingPx);
            if (typePanel != null) typePanel.Refresh2();
            if (typePanel != null && !typePanel.IsDisposed && Math.Abs(typePanel.SizeSetting - Settings.TypePanelSize) > 0.001) Post(RebuildTypePanel);
            foreach (var b in boards.All) { b.Bar.Rebuild(); b.Bar.ReloadPlace(); }
            if (panel.Active) panel.Rebuild();   // its size follows the toolbar's
            gate.BypassKey = Settings.InteractVk;
            UpdateQuickButton();
            if (on) { UpdateInput(); Frame(); }
            // «Thanh công cụ» changed in Cài đặt › Nâng cao (or Đặt lại toàn bộ) while on: arranged at once, after this call
            if (on && Settings.EachScreen != (screensNow != null)) Post(ScreensModeChanged);
        }

        /// <summary>One board's settings: what all boards share, and its own colour, width and pointer.</summary>
        static void ApplyBoard(MonitorBoard b)
        {
            var look = b.Stage.Look;
            look.Size = Settings.PointerSize;
            look.Shadow = Settings.Shadow;
            b.ApplyTools();
            b.Stage.VanishAfter = Settings.VanishSeconds;
            b.Stage.TypeLines = Settings.TypeLines;
            b.Stage.Invalidate();
        }

        /// <summary>
        /// Changes a board's tools and saves them as the choice for next time (and for boards that start later).
        /// When nothing new was saved (another board had saved the same), the board is still brought up to date.
        /// In the «each» mode the tool is also remembered for that monitor (owner 02/12: each monitor keeps its mode).
        /// </summary>
        void Keep(MonitorBoard b, Action<ToolState> change)
        {
            change(b.Tools);
            if (boards.Each && b.Monitor.Width > 0) Settings.SetScreenTool(b.Key, b.Tools.Tool == "pan" ? b.Tools.ToolBeforePan : b.Tools.Tool);
            int before = settingsApplied;
            var was = savingFrom;
            savingFrom = b;
            try { b.Tools.SaveAsDefault(); }
            finally { savingFrom = was; }
            if (settingsApplied == before) { ApplyBoard(b); b.Bar.Rebuild(); }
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
            // the shortcuts act on the board under the mouse (the toolbar's one when the mouse is on no board)
            var b = UnderMouse;
            var st = b.Stage;
            switch (s)
            {
                case Shortcut.Toggle: Toggle(); break;
                case Shortcut.Clear: ClearInk(b); break;
                case Shortcut.Board: ToggleBoard(b); break;
                case Shortcut.Undo: st.Undo(); Refresh(); break;
                case Shortcut.Redo: st.Redo(); Refresh(); break;
                case Shortcut.Escape:
                    // Esc steps back one level on the board under the mouse: placing a picture, a chosen picture, a
                    // row of choices open on any bar, the frozen screen; then the whole app switches off
                    switch (b.EscapeStep(boards.All.Any(x => x.Bar.ChoicesOpen)))
                    {
                        case "cancel": st.Pictures.Cancel(); UpdateInput(); Frame(); break;
                        case "unchoose": st.Pictures.Choose(null); Refresh(); break;
                        case "choices": CloseChoices(); break;
                        case "unfreeze": ExitFreeze(b); break;
                        default: TurnOff(); break;
                    }
                    break;
            }
        }

        /// <summary>
        /// Who gets the mouse and keys right now. Clicks are captured on every board's monitor while on, unless that
        /// board is in Chuột mode (except to put down a picture, and on the frozen screen, which hides what is below),
        /// and nowhere while a menu or dialog is open (<see cref="BoardSet.CapturePlan"/>).
        /// Esc and Ctrl+Z/Y are ours only while clicks are (Ctrl+Z/Y: on the board under the mouse).
        /// </summary>
        void UpdateInput()
        {
            var areas = BoardSet.CapturePlan(boards.All);
            bool capture = on && !menuOpen && !dialogOpen && areas.Length > 0;
            gate.CaptureAreas = areas;
            gate.Capturing = capture;
            gate.NoBypass = false;   // per monitor: a frozen screen's area has its own NoBypass
            // Ctrl + wheel zooms the board page, or freezes the screen and zooms it; the plain wheel only moves what is
            // zoomed in (each area says which, for its own board)
            gate.WheelZooms = capture;
            gate.WheelPans = capture;
            bool typingFocused = typePanel != null && typePanel.Visible;
            BindEscape(capture && !typingFocused);
            BindEdit(capture && !UnderMouse.Tools.MouseMode && !(typingFocused && typePanel.ContainsFocus));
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

        public void ClearInk() { ClearInk(Main); }

        void ClearInk(MonitorBoard b)
        {
            b.Stage.ClearInk();
            if (typePanel != null && typePanel.Visible && b == TypeBoard) b.Stage.ShowTyping(typePanel.Typed, Settings.TextFont, TypingPx);
            Refresh();
        }

        void Refresh()
        {
            FollowPage();
            RebuildBars();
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
            // the monitors now, for the «each» mode (looked at again while on: LookAtScreens)
            screensNow = Settings.EachScreen ? Win32.Screens() : null;
            windowsPointer = false;
            if (screensNow != null)
            {
                // every monitor has its own bar and board; each bar's place and each monitor's mode were kept for that monitor
                Settings.MoveOldBarPlace(BarPlace.Key(screensNow[0].Bounds));
                Place(screensNow[0]);
                foreach (var b in boards.All) KeptMode(b);
            }
            else
            {
                // the board goes on the toolbar's monitor (the one it was last dropped on), not wherever the mouse is
                var mouseScreen = Win32.ScreenAtCursor();
                Main.Bar.Unpin();
                Main.Bar.Follow(mouseScreen);
                Place(BoardScreen.Choose(Main.Bar.HasMonitor, Main.Bar.Monitor, mouseScreen));
            }
            // switching on means: show the chalk (and the page starts at 100 %); a monitor left in Chuột stays so,
            // unless every one is (then the main one shows the chalk, as with one monitor)
            foreach (var b in boards.All) if (b.Tools.Tool == "pan") Keep(b, t => t.Tool = "pointer");
            if (boards.All.All(b => b.Tools.MouseMode)) Keep(Main, t => t.Tool = "pointer");
            foreach (var b in boards.All) b.Stage.Look.Hidden = false;
            ApplySettings();
            foreach (var b in boards.All)
            {
                b.Show();
                b.Bar.Show();
                b.ShowBarUntil = Now + 3;
            }
            // once ever, with two monitors or more: a light tip on a second monitor's bar, where to go back to one bar (YC-041)
            var tipBoard = BoardSet.ScreensHintBoard(boards.All, Main, boards.Each, Settings.HintSeen("screens"));
            if (tipBoard != null) { Settings.MarkHint("screens"); tipBoard.Bar.Coach(BoardSet.ScreensTip); }
            BlankCursor.Apply();
            UpdateInput();
            gate.ReportAllMoves = true;   // every move wakes a frame (YC-050), the timer only ticks for what moves by itself
            rawMouse.Start();
            lastFrame = lastMoved = lastGateCheck = lastScreenLook = Now;
            pacer.LastBusy = Now;
            frames.Start(FramePacer.BusyMs);
            SetTrayIcon(true);
            quick.Hide();
            if (Main.Tools.Tool == "type") OpenTyping(Main);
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
            fine.Want(false);
            gate.ReportAllMoves = false;
            gate.Capturing = false;
            gate.Stop();
            BindEscape(false);
            rawMouse.Stop();
            BindEdit(false);
            rightHeld = false;
            boards.Release();
            foreach (var b in boards.All)
            {
                b.LeftHeld = false;
                b.Layer.TakeTouch(false);
                b.Pinch.Reset();
                b.PinchHold = false;
                b.Stage.EndAll();
                b.Stage.Unfreeze();
                b.Stage.ClearScreen();
                b.Stage.SetBoard("none");
                b.Hide();
                b.Bar.Hide();
            }
            // boards put away (a monitor unplugged, or the other «Thanh công cụ» mode): their slide ink goes too, so it
            // does not come back on the next switch-on; their board pages stay, as on the boards in use
            foreach (var b in boards.Made)
                if (!boards.All.Contains(b)) { b.Stage.EndAll(); b.Stage.ClearScreen(); b.Stage.SetBoard("none"); }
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
                        Post(() => { Interlocked.Exchange(ref movePosted, 0); MoveFrame(); });
                    break;
                case GateKind.Down: Post(() => { if (e.Button == 0) heldPress = e.Press; Pressed(e.Button, e.At); }); break;
                case GateKind.Up: Post(() => Released(e.Button)); break;
                case GateKind.BypassDown: Post(() => BypassPressed(e.At)); break;
                case GateKind.BypassUp: Post(() => { foreach (var b in boards.All) b.Stage.Look.Held = false; quietUntil = Now + 1; }); break;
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

        /// <summary>Another page, the board switched off: back to 100 % (on every board).</summary>
        void FollowPage()
        {
            foreach (var b in boards.All) FollowPage(b);
        }

        void FollowPage(MonitorBoard b)
        {
            var s = b.Stage;
            if (b.Zoom.Follow(on && s.Book.Zoomable ? s.Current : null)) Zoomed(b);
        }

        /// <summary>
        /// Takes a still picture of the board's monitor and shows it in place of the live screen (the zoom then works
        /// on it like on a board page). Only that monitor is taken: its layer and its bar (and the «Lớp học» panel when it
        /// is there) are hidden for the moment of the picture. True when frozen.
        /// </summary>
        bool FreezeScreen(MonitorBoard b)
        {
            var s = b.Stage;
            if (s.Book.Frozen != null) return true;
            if (!on || s.Book.OnBoard || b.LeftHeld) return false;
            s.EndAll();
            var m = b.Monitor;
            b.Hide();
            b.Bar.Hide();
            var pb = panel.ScreenBox;
            bool panelHere = panel.Active && !pb.IsEmpty && pb.IntersectsWith(new Rectangle(m.Left, m.Top, m.Width, m.Height));
            if (panelHere) panel.Hide();   // not in the picture
            try
            {
                ScreenCapture.Settle();
                b.TakeStill();
            }
            finally
            {
                b.Show();
                b.Bar.Show();
                if (panelHere) panel.Show();
                b.ShowBarUntil = Math.Max(b.ShowBarUntil, Now + 1.5);
            }
            if (s.Book.Frozen == null) return false;
            Usage.Count("zoom.screen");
            FollowPage(b);
            if (b.Tools.MouseMode) SetTool(b, "pan");   // nothing to click through to on a picture: the mouse moves it instead
            RefreshTyping();
            UpdateInput();
            b.Bar.Coach(new[] { new[] { "Màn hình", "đang đứng hình" }, new[] { "Esc", "để quay lại" } });
            return true;
        }

        /// <summary>The frozen screen goes and the live screen is back, at 100 %, with what was drawn on the picture.</summary>
        void ExitFreeze(MonitorBoard b, bool repaint = true)
        {
            if (!b.Stage.Unfreeze()) return;
            FollowPage(b);
            if (b.Tools.Tool == "pan") SetTool(b, b.Tools.ToolBeforePan ?? "pointer");
            RefreshTyping();
            UpdateInput();
            lastMoved = Now;
            if (repaint) Refresh(); else b.Bar.Rebuild();
        }

        /// <summary>After any change of zoom: the hand goes away at 100 %, a half-typed line takes its new size, the bar its new %.</summary>
        void Zoomed(MonitorBoard b)
        {
            // the frozen screen lasts only while zoomed in: back at 100 % (−, %, the wheel) the live screen returns
            if (b.Stage.Book.Frozen != null && !b.Zoom.Zoomed) { ExitFreeze(b); return; }
            if (b.Tools.Tool == "pan" && !b.Zoom.Zoomed) SetTool(b, b.Tools.ToolBeforePan ?? "pointer");
            RefreshTyping();
            b.Bar.Rebuild();
            lastMoved = Now;
        }

        /// <summary>The first three times the page is zoomed in: how to zoom with the wheel and how to come back.</summary>
        void ZoomCoach(MonitorBoard b)
        {
            if (!b.Zoom.Zoomed || b.Stage.Book.Frozen != null || Settings.HintSeen("zoom") >= 3) return;
            Settings.MarkHint("zoom");
            b.Bar.Coach(new[] { new[] { "Giữ Ctrl rồi lăn chuột", "để phóng to, thu nhỏ" }, new[] { "Bấm số %", "để về 100%" } });
        }

        /// <summary>Ctrl + wheel zooms around the mouse; the plain wheel (Shift: sideways) moves a zoomed-in page. On the board under the mouse.</summary>
        void Wheeled(GateEvent e)
        {
            if (!on) return;
            var b = boards.At(e.At.X, e.At.Y);
            if (b == null) return;
            var z = b.Zoom;
            if (!b.Stage.Book.Zoomable)
            {
                // the live screen: a whole notch of Ctrl + wheel up freezes it, then zooms the picture around the mouse
                if (!e.Ctrl || e.Sideways) return;
                int notches = z.Gather(e.Delta);
                if (notches <= 0 || !FreezeScreen(b)) return;
                if (!z.ZoomBy(notches, b.ToLayer(e.At))) { ExitFreeze(b); return; }
                CountGesture("zoom.wheel");
                Zoomed(b);
                Refresh();
                return;
            }
            FollowPage(b);
            if (e.Ctrl && !e.Sideways)
            {
                if (!z.Wheel(e.Delta, b.ToLayer(e.At))) return;
                CountGesture("zoom.wheel");
                ZoomCoach(b);
            }
            else
            {
                if (!z.WheelPan(e.Delta, e.Sideways, e.Shift)) return;
                CountGesture("zoom.pan");
            }
            Zoomed(b);
            Frame();
        }

        /// <summary>
        /// − · % · + on a bar: around the middle of its screen; the % goes back to 100 %. On the live screen + freezes
        /// it first; «Thoát phóng» goes back to the live screen. On that bar's board.
        /// </summary>
        void ZoomButton(MonitorBoard b, string arg)
        {
            if (!on) return;
            if (arg == "exit") { ExitFreeze(b); return; }
            var s = b.Stage;
            var z = b.Zoom;
            if (!s.Book.Zoomable && !(arg == "in" && FreezeScreen(b))) return;
            FollowPage(b);
            var middle = new PointF(s.View.W / 2f, s.View.H / 2f);
            bool changed = arg == "in" ? z.In(middle) : arg == "out" ? z.Out(middle) : arg == "reset" && z.Reset();
            if (!changed)
            {
                if (s.Book.Frozen != null && !z.Zoomed) ExitFreeze(b);   // never left frozen at 100 %
                return;
            }
            CountGesture("zoom.button");
            if (arg == "in") ZoomCoach(b);
            Zoomed(b);
            Refresh();
        }

        // ---- two fingers (touch screens) ----

        /// <summary>
        /// A layer catches touches (so Windows sends it the two-finger zoom and move) only on a page that hides what
        /// is below; see <see cref="TouchRules.TakesTouch"/>. It never changes in the middle of a press or a pinch.
        /// Each board decides for itself; 'overHole' is about the mouse, so only for the board under it.
        /// </summary>
        void UpdateTouch(bool bypass, bool overHole, MonitorBoard under)
        {
            bool multi = TouchRules.MultiTouch(Win32.GetSystemMetrics(Win32.SmDigitizer));
            foreach (var b in boards.All)
            {
                bool want = TouchRules.TakesTouch(multi, on, b.Stage.Book.Zoomable, b.Tools.MouseMode, bypass, overHole && b == under);
                if (want == b.Layer.TakesTouch || b.LeftHeld || b.Pinch.Active) continue;
                b.Layer.TakeTouch(want);
                if (!want || pinchCoached || !b.Stage.Book.OnBoard) continue;
                // the first three times on a touch screen: how to zoom with two fingers (never promised on a screen without touch)
                pinchCoached = true;
                if (Settings.HintSeen("pinch") >= 3 || !multi) continue;
                Settings.MarkHint("pinch");
                b.Bar.Coach(new[] { new[] { "Chụm hai ngón", "để phóng to, thu nhỏ" }, new[] { "Hai ngón kéo", "để dời trang" } });
            }
        }

        /// <summary>
        /// A two-finger zoom or move on the layer of a board. When the second finger lands, the line the first one began is
        /// ended (or dropped, if it was only that finger touching down), and that press draws nothing more.
        /// </summary>
        void OnTouch(MonitorBoard b, TouchGesture g)
        {
            if (!on) { b.Pinch.Reset(); return; }
            var st = b.Stage;
            var s = b.Pinch.Feed(g);
            if (s.Began && b.LeftHeld)
            {
                b.PinchHold = true;
                st.DropFreshStroke(Now);
                st.EndAll();
                b.Bar.Rebuild();
            }
            if (s.Changed && st.Book.Zoomable)
            {
                FollowPage(b);
                if (b.Zoom.Pinch(s.Scale, b.ToLayer(s.At), s.Dx, s.Dy))
                {
                    CountGesture("zoom.pinch");
                    // a frozen screen pinched back to 100 % stays until the fingers lift, so the pinch is not cut off
                    if (st.Book.Frozen != null && !b.Zoom.Zoomed) { RefreshTyping(); b.Bar.Rebuild(); lastMoved = Now; }
                    else Zoomed(b);
                }
            }
            if (s.Ended && st.Book.Frozen != null && !b.Zoom.Zoomed) ExitFreeze(b);
            else if (s.Changed || s.Began || s.Ended) Frame();
        }

        static bool ShiftDown { get { return Win32.KeyDown(Win32.Vk.Shift); } }

        /// <summary>A press kept by the gate: it goes to the board under it, with that board's tools.</summary>
        void Pressed(int button, POINT p)
        {
            if (!on) return;
            CloseChoices();
            var b = boards.At(p.X, p.Y) ?? Main;
            var st = b.Stage;
            st.Look.Press();
            var screen = b.ToLayer(p);
            var at = st.ToPage(screen);
            lastMoved = Now;

            if (st.Pictures.Placing)
            {
                // a left click puts the picture down; a right click changes the teacher's mind
                if (button == 0)
                {
                    st.Pictures.Drop(at);
                    Sounds.StampSound();
                    if (b.Tools.Tool != "image") SetTool(b, "image");   // the new picture is chosen: arrange it straight away
                }
                else st.Pictures.Cancel();
                UpdateInput();
                Refresh();
                return;
            }

            string tool = b.Tools.Tool;
            if (button == 1 || tool == "pointer") st.Look.Tap(screen);   // only the ring: a plain tap makes no sound
            if (button == 1) { rightHeld = true; holdGuard.Pressed(1, Now); Frame(); return; }

            boards.BeginPress(b, screen);
            holdGuard.Pressed(0, Now);
            if (b.Pinch.Active) { b.PinchHold = true; Frame(); return; }   // a finger of a pinch in progress: it draws nothing
            if (tool == "type")
            {
                // the click chooses where the next line goes; a half-typed line is kept where it was
                var was = TypeBoard;
                if (typePanel != null && typePanel.Typed.Trim().Length > 0) { was.Stage.CommitTyping(); typePanel.ClearText(); }
                if (was != b) was.Stage.StopTyping();
                typeBoard = b;
                st.Caret = new PointF(at.X, Settings.TypeLines ? st.SnapToLine(at.Y, TypingPx) : at.Y - TypingPx * 0.6f);
                OpenTyping(b);
            }
            else
            {
                b.PressTool(screen);
                if (tool == "stamp") Sounds.StampSound();
                if (tool == "stamp" || tool == "image") b.Bar.Rebuild();
            }
            Frame();
        }

        void Released(int button)
        {
            if (button == 0 && on) FollowMoves();   // the last points before the release still belong to the line
            holdGuard.Released(button);
            if (button == 0) foreach (var b in boards.All) { b.Bar.EndDrag(); b.PinchHold = false; }
            if (button == 0) { var ended = boards.Release(); if (ended != null) ended.Bar.Rebuild(); }
            else if (button == 1) rightHeld = false;
            if (boards.Held == null && !rightHeld) foreach (var b in boards.All) b.Stage.Look.Held = false;
            if (on) Frame();
        }

        void BypassPressed(POINT p)
        {
            if (!on) return;
            (boards.At(p.X, p.Y) ?? Main).Stage.Look.Press();
            if (Settings.InteractKey == "alt")
            {
                // a lone Alt press and release would open the slide program's menu bar: send an unused key in between
                Win32.keybd_event(0xE8, 0, 0, UIntPtr.Zero);
                Win32.keybd_event(0xE8, 0, 2 /* KEYUP */, UIntPtr.Zero);
            }
            lastMoved = Now;
        }

        /// <summary>
        /// The left button is held on board 'b' and the mouse moved to 'p' (desktop): the tool goes on, on that
        /// board's page (<see cref="MonitorBoard.DragTo"/>). A line started beside a ruler runs along its edge.
        /// </summary>
        void Dragged(MonitorBoard b, POINT p)
        {
            Func<PointF, PointF, PointF> snap = null;
            if (geo.Any)
            {
                // the rulers stay on the screen: they work in desktop pixels
                var m = b.Monitor;
                snap = (from, to) =>
                {
                    var q = new PointF(to.X + m.Left, to.Y + m.Top);
                    return geo.Snap(new PointF(from.X + m.Left, from.Y + m.Top), ref q) ? new PointF(q.X - m.Left, q.Y - m.Top) : to;
                };
            }
            if (b.DragTo(b.ToLayer(p), ShiftDown, snap)) CountGesture("zoom.pan");
        }

        /// <summary>
        /// Every mouse point since the last frame while the left button is held (YC-046), each on the board where the
        /// press began, so a quick curve keeps its shape however long the frame took. The pens and the eraser take every
        /// point; the other tools (shapes, the hand, a picture) only need the newest. A line leaving its monitor ends
        /// there. Returns how many points were taken (0: the frame uses the pointer's place, as before) and the board
        /// whose press ended, if any.
        /// </summary>
        int FollowMoves(out MonitorBoard ended)
        {
            ended = null;
            if (boards.Held == null) { gate.Moves.Skip(); return 0; }
            int n = gate.Moves.Take(heldPress, moved);
            if (n == 0) return 0;
            ended = boards.FollowMoves(moved, n, Win32.OnAnyScreen, (b, q, newest) =>
            {
                if (b.PinchHold) return;
                string tool = b.Tools.Tool;
                if (newest || tool == "draw" || tool == "hl" || tool == "vanish" || tool == "eraser") Dragged(b, q);
            });
            if (ended != null) { ended.Stage.Look.Held = false; ended.Bar.Rebuild(); }
            return n;
        }

        void FollowMoves() { MonitorBoard ended; FollowMoves(out ended); }

        // ---- frames ----

        /// <summary>
        /// Shell surfaces (taskbar, menus, flyouts) and our own windows: there the Windows pointer comes back and clicks
        /// go through. On the frozen screen the shell is hidden under the picture: only our own windows count.
        /// </summary>
        RECT[] Zones(double now, bool frozen)
        {
            if (now - lastZoneScan > pacer.ScanEvery(now))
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
            return frozen ? ownZones : shellZones;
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
                bool held = b == 0 ? boards.Held != null : rightHeld;
                if (!held || !holdGuard.Stuck(b, now)) continue;
                holdGuard.Released(b);
                Log.Write("nút chuột đã nhả nhưng không được báo, tự kết thúc (nút " + b + ")");
                int button = b;
                Post(() => Released(button));
            }
        }

        /// <summary>
        /// Puts the boards on their monitors: in the «one» mode the single board on the toolbar's monitor (it moves
        /// only when the bar is dropped on another one, or its monitor was unplugged and the bar went back to the
        /// main one); in the «each» mode one board per monitor now ('bar' is then the main
        /// monitor), each with its bar pinned inside its monitor. A board that moves first ends its press and leaves
        /// its frozen screen (the picture belongs to the old monitor).
        /// </summary>
        BoardSet.Changes Place(ScreenInfo bar)
        {
            // leaving a frozen screen may repaint, and a repaint places the boards: not again from inside
            if (placing) return new BoardSet.Changes();
            placing = true;
            try
            {
                bool each = screensNow != null;
                var ch = boards.Arrange(each ? (IList<ScreenInfo>)screensNow : new[] { bar }, each, bar, LeaveMonitor);
                foreach (var b in ch.Gone) b.Bar.Hide();
                if (each) foreach (var b in boards.All) b.Bar.Pin(b.Screen);   // the bar follows its board's monitor (its area, work area, DPI)
                foreach (var b in ch.Added)
                {
                    ApplyBoard(b);
                    if (on) { b.Show(); b.Bar.Show(); b.ShowBarUntil = Now + 3; }
                }
                foreach (var b in ch.Moved) b.ApplyTools();   // the eraser's circle follows the new monitor's height
                work = Main.Screen.Work; screenScale = Main.Screen.Scale;
                return ch;
            }
            finally { placing = false; }
        }

        void LeaveMonitor(MonitorBoard b)
        {
            if (b.LeftHeld) b.Stage.Look.Held = false;
            if (geoBoard == b) { b.Stage.EndAll(); geoBoard = null; }   // a line along a ruler ends there too
            ExitFreeze(b, false);
        }

        /// <summary>
        /// The mode a board starts in, in the «each» mode: the one kept for its monitor (owner 02/12: each monitor keeps
        /// its mode). With nothing kept, the tools saved last time stay.
        /// </summary>
        void KeptMode(MonitorBoard b)
        {
            var t = Settings.ScreenTool(b.Key);
            if (t != null && t != b.Tools.Tool) { b.Tools.Tool = t; if (BarPress.WritingTools.Contains(t)) b.Tools.WriteTool = t; }
        }

        /// <summary>
        /// Looks at the monitors again («each» mode, while on): on DisplaySettingsChanged and once a second from
        /// <see cref="Frame"/> (the event comes late or not at all with some docks). A monitor plugged in gets its bar and
        /// board (its own board back if it was there before in this run); a monitor taken away hides its bar and board
        /// but keeps the board (<see cref="BoardSet.Arrange"/>); a new resolution of the same monitor keeps the pages.
        /// A moment with no monitor (Win+P switching) changes nothing.
        /// </summary>
        void LookAtScreens()
        {
            if (!on || screensNow == null) return;
            lastScreenLook = Now;
            var found = Win32.ScreensFound();
            if (!BoardSet.ScreensChanged(screensNow, found)) return;
            screensNow = found;
            Log.Write("màn hình thay đổi: " + found.Count + " màn");
            var typing = typePanel != null && !typePanel.IsDisposed && typePanel.Visible ? TypeBoard : null;
            var ch = Place(found[0]);
            ScreensRearranged(ch, typing);
        }

        /// <summary>
        /// After the monitors changed while on: the typing panel of a monitor gone puts its line down on that board and
        /// closes; a board back (or new) starts in the mode kept for its monitor, never with the hand at 100 %; the
        /// typing panel follows its monitor's new work area. The «Lớp học» panel finds its own way back to the main
        /// monitor (<see cref="PanelLayout.Resolve"/>). 'typing' is the board typed on before, or null.
        /// </summary>
        void ScreensRearranged(BoardSet.Changes ch, MonitorBoard typing)
        {
            foreach (var b in ch.Gone)
            {
                if (b == typing) { CloseTyping(b); typing = null; }
                if (typeBoard == b) typeBoard = null;
                b.Stage.Look.Held = false;
            }
            foreach (var b in ch.Added)
            {
                KeptMode(b);
                if (b.Tools.Tool == "pan" && !b.Zoom.Zoomed) b.Tools.Tool = b.Tools.ToolBeforePan ?? "pointer";
                b.ApplyTools();
            }
            if (typing != null && ch.Moved.Contains(typing)) OpenTyping(typing);
            else if (ch.Moved.Count > 0) RefreshTyping();
            foreach (var b in ch.Moved) b.ShowBarUntil = Math.Max(b.ShowBarUntil, Now + 1.5);
            UpdateInput();
            Restack();
            Refresh();
        }

        /// <summary>
        /// Cài đặt › Nâng cao › Nhiều màn hình changed while on (YC-041): the bars and boards are arranged for the new mode
        /// at once, as when the monitors change (<see cref="ScreensRearranged"/>). To «Chỉ một màn hình»: the first board
        /// stays where its bar is and becomes the single one, the others are put away with their pages; to «Mỗi màn hình
        /// một thanh»: every monitor gets its bar and board (its own board back if it had one in this run).
        /// </summary>
        void ScreensModeChanged()
        {
            if (!on || Settings.EachScreen == (screensNow != null)) return;
            var typing = typePanel != null && !typePanel.IsDisposed && typePanel.Visible ? TypeBoard : null;
            BoardSet.Changes ch;
            if (Settings.EachScreen)
            {
                screensNow = Win32.Screens();
                Settings.MoveOldBarPlace(BarPlace.Key(screensNow[0].Bounds));
                ch = Place(screensNow[0]);
            }
            else
            {
                screensNow = null;
                var single = boards.First;
                var mouseScreen = Win32.ScreenAtCursor();
                single.Bar.Unpin();
                single.Bar.Follow(mouseScreen);
                ch = Place(BoardScreen.Choose(single.Bar.HasMonitor, single.Bar.Monitor, mouseScreen));
            }
            Log.Write("đổi chế độ thanh công cụ khi đang bật: " + Settings.ToolbarScreens + ", " + boards.All.Count + " bảng");
            ScreensRearranged(ch, typing);
        }

        void Frame()
        {
            if (!on) return;
            double now = Now, dt = now - lastFrame;
            lastFrame = now;
            var p = Win32.CursorPos();
            if (p.X != lastX || p.Y != lastY)
            {
                lastX = p.X; lastY = p.Y; lastMoved = now;
                if (pacer.Idle(now)) lastZoneScan = -1;   // waking up: the menus opened meanwhile are looked for at once
            }
            WatchGate(now);
            CheckStuckButtons(now);
            if (!on) return;
            // once a second, a look at the monitors (no timer of its own: the frames run anyway while on)
            if (screensNow != null && now - lastScreenLook >= 1) { lastScreenLook = now; Post(LookAtScreens); }
            FollowPage();

            // «one»: the board stays on the toolbar's monitor: it moves only when the bar is dropped on another one
            // (or its monitor was unplugged and the bar went back to the main one); «each»: every monitor now (looked at
            // again once a second), each bar on its own
            BoardSet.Changes placed;
            if (screensNow != null) placed = Place(screensNow[0]);
            else
            {
                var mouseScreen = Win32.ScreenAt(p.X, p.Y);
                Main.Bar.Unpin();
                Main.Bar.Follow(mouseScreen);
                placed = Place(BoardScreen.Choose(Main.Bar.HasMonitor, Main.Bar.Monitor, mouseScreen));
            }
            if (placed.Moved.Count > 0) RefreshTyping();
            foreach (var b in placed.Moved) b.ShowBarUntil = Math.Max(b.ShowBarUntil, now + 1.5);

            // off every board the mouse is the ordinary Windows mouse; a line held across its monitor's edge ends there
            var under = boards.At(p.X, p.Y);
            bool offBoard = under == null;
            MonitorBoard ended;
            int followed = FollowMoves(out ended);   // every point since the last frame (YC-046)
            if (ended == null)
            {
                ended = boards.LeftOff(p.X, p.Y);
                if (ended != null) { ended.Stage.Look.Held = false; ended.Bar.Rebuild(); }
            }
            var cur = under ?? Main;   // whose tools decide the pointer

            FollowPanel(p);
            var zones = Zones(now, cur.Stage.Book.Frozen != null);
            bool overZone = zones.Any(z => z.Contains(p.X, p.Y));
            if (!overZone && geo.Hit(p.X, p.Y)) overZone = true;   // on a ruler or a protractor: the Windows pointer, to grab it
            // over a toolbar the Windows pointer comes back, so the chalk never hides the buttons
            if (boards.All.Any(b => b.Bar.Revealed && b.Bar.ScreenRects.Any(r => r.Contains(p.X, p.Y)))) overZone = true;
            if (panel.ScreenBox.Contains(p.X, p.Y)) overZone = true;   // and over the «Lớp học» panel

            bool drawing = boards.All.Any(b => b.Stage.IsDrawing);
            bool bypass = gate.BypassHeld && cur.Stage.Book.Frozen == null;

            string tool = cur.Tools.Tool;
            bool wantWindowsPointer = !drawing && ((bypass && !Settings.InteractKeepsPointer) || overZone || offBoard || menuOpen || dialogOpen || tool == "mouse" || tool == "image" || tool == "pan");
            if (wantWindowsPointer != windowsPointer)
            {
                windowsPointer = wantWindowsPointer;
                if (wantWindowsPointer) BlankCursor.Lift(); else BlankCursor.Apply();
            }
            // the chalk shows only on the board under the mouse
            foreach (var b in boards.All) b.Stage.Look.Hidden = b != cur || wantWindowsPointer;

            // while a line is being drawn on a monitor its bar steps back: faint (or gone, if the teacher chose so) and
            // not in the way of the chalk; the bars of the other monitors stay as they are
            bool barMoving = false;
            var holes = new List<RECT>(zones);
            foreach (var b in boards.All)
            {
                var bar = b.Bar;
                bar.Drag();
                bool barWanted = Settings.ToolbarAlways || bar.Dragging || bar.Near(p.X, p.Y) || now < b.ShowBarUntil;
                bar.Reveal(barWanted && !b.Stage.IsDrawing, barWanted ? Settings.ToolbarDim : 0);
                barMoving |= bar.Animate(dt);
                bar.Hover(p.X, p.Y);
                if (bar.Revealed) holes.AddRange(bar.ScreenRects);
            }
            var pb = panel.ScreenBox;
            if (!pb.IsEmpty) holes.Add(new RECT(pb.Left, pb.Top, pb.Right, pb.Bottom));   // its clicks are its own
            gate.Holes = holes.ToArray();
            UpdateInput();
            UpdateTouch(bypass, overZone, cur);

            var held = boards.Held;
            if (held != null && !held.PinchHold && followed == 0) Dragged(held, p);   // no point waiting: where the pointer is
            foreach (var b in boards.All)
            {
                var at = b.ToLayer(p);
                b.Layer.Frame(at.X, at.Y, dt, now);
            }

            if (now - lastRaise > 1) { lastRaise = now; Restack(); }

            // fast frames while something moves, slower ones while it settles, few when idle (YC-050); the timer is set
            // again from this frame, so its next tick never comes sooner than a frame's gap
            bool busy = now - lastMoved < 0.5 || boards.All.Any(b => b.Stage.IsSettling || b.Stage.Look.Held || b.LeftHeld) || barMoving || now < quietUntil;
            pacer.Drawn(now, busy);
            fine.Want(pacer.WantsFineTimer(now));
            bool caret = boards.All.Any(b => b.Stage.Typing);   // the caret blinks on time
            double due = double.PositiveInfinity;               // a bar to hide after its moment
            foreach (var b in boards.All) if (b.ShowBarUntil > now && b.ShowBarUntil < due) due = b.ShowBarUntil;
            frames.Start(pacer.Interval(now, caret, due));
        }

        /// <summary>A mouse move: a frame at once, or at the end of the frame gap (≤ 60 a second, YC-050).</summary>
        void MoveFrame()
        {
            if (!on) return;
            double now = Now;
            if (pacer.MoveDue(now)) Frame();
            else
            {
                int wait = pacer.WaitMs(now);
                if (frames.Interval == 0 || wait < frames.Interval) frames.Start(wait);
            }
        }

        /// <summary>
        /// The one «Lớp học» panel follows the main bar's monitor (or the monitor it was dragged to) and keeps clear of
        /// the bar of the monitor it is on; it shows while the main bar is not folded (Thu gọn), as its tab when the
        /// teacher folded the panel. The bars of the other monitors do not move it.
        /// </summary>
        void FollowPanel(POINT p)
        {
            panel.Drag();   // dragged by its title or tab (YC-034)
            var home = Main.Bar;
            if (home.HasMonitor)
            {
                var near = boards.PanelBoard(Settings.ClassPanelScreen, Win32.ScreenAt) ?? Main;
                panel.Follow(near.Bar.Monitor, near.Bar.ScreenTray);
            }
            bool wanted = on && !Main.Collapsed;
            if (wanted != panel.Active) { if (wanted) panel.Show(); else panel.Hide(); }
            panel.Hover(p.X, p.Y);
        }

        /// <summary>Keeps the layering right: the ink layers, then our windows above them, then the toolbar on top.</summary>
        void Restack()
        {
            if (dialogOpen) return;   // the open/save dialog stays above the board
            foreach (var b in boards.All) b.Layer.Raise();
            panel.Raise();   // above the board, below the cards, the instruments and the bar
            foreach (var f in Floating)
                if (f != null && !f.IsDisposed && f.Visible && f.WindowState != FormWindowState.Minimized)
                    Win32.SetWindowPos(f.Handle, Win32.Topmost, 0, 0, 0, 0, Win32.Swp.KeepPlace);
            geo.Raise();
            foreach (var b in boards.All) b.Bar.Raise();
            ShellZones.RaiseOurMenus();   // an open menu stays above the board, the panel and the bar (YC-035)
        }
    }
}
