using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace PhanTrang
{
    /// <summary>
    /// The tools of one board (one monitor): what is in hand, the pen colour and width, the shape, the stamp and the
    /// pointer's look. A new board starts from the choices saved last time (<see cref="FromSettings"/>); whatever is
    /// changed on a board is saved as the choice for next time (<see cref="SaveAsDefault"/>).
    /// </summary>
    public sealed class ToolState
    {
        /// <summary>mouse | pointer | type | shape | stamp | draw | vanish | hl | eraser | image | pan</summary>
        public string Tool = "pointer";
        /// <summary>The last tool of the «Viết» mode, picked up again when that mode is chosen.</summary>
        public string WriteTool = "type";
        public string Ink = "red", PenWidth = "medium", ShapeKind = "arrow", StampKind = "diem10", Pointer = "chalk";
        /// <summary>What the hand («Kéo trang») gives back. Not saved.</summary>
        public string ToolBeforePan;
        /// <summary>The pen the «Vẽ tay» button shows when none is in hand: the last one used on this board in this run (null: none yet). Not saved.</summary>
        public string PenKind;

        public bool MouseMode { get { return Tool == "mouse"; } }
        public Color InkColor { get { return Catalog.InkColorOf(Ink); } }
        public double WidthFactor { get { return Catalog.WidthFactorOf(PenWidth); } }

        public static ToolState FromSettings()
        {
            return new ToolState
            {
                Tool = Settings.Tool, WriteTool = Settings.WriteTool, Ink = Settings.InkChoice, PenWidth = Settings.PenWidth,
                ShapeKind = Settings.ShapeKind, StampKind = Settings.StampKind, Pointer = Settings.Pointer,
            };
        }

        public ToolState Copy() { return (ToolState)MemberwiseClone(); }

        /// <summary>Saves these choices for next time (and for a board that starts later). The tool goes last, so whoever listens sees the rest already.</summary>
        public void SaveAsDefault()
        {
            Settings.WriteTool = WriteTool;
            Settings.InkChoice = Ink;
            Settings.PenWidth = PenWidth;
            Settings.ShapeKind = ShapeKind;
            Settings.StampKind = StampKind;
            Settings.Pointer = Pointer;
            Settings.Tool = Tool;
        }

        /// <summary>
        /// Copies into 'into' every saved choice that differs between 'before' and 'now' (a choice changed from outside
        /// a board, e.g. in Cài đặt or the typing panel). True when anything was copied.
        /// </summary>
        public static bool Carry(ToolState before, ToolState now, ToolState into)
        {
            bool any = false;
            if (before.Tool != now.Tool) { into.Tool = now.Tool; any = true; }
            if (before.WriteTool != now.WriteTool) { into.WriteTool = now.WriteTool; any = true; }
            if (before.Ink != now.Ink) { into.Ink = now.Ink; any = true; }
            if (before.PenWidth != now.PenWidth) { into.PenWidth = now.PenWidth; any = true; }
            if (before.ShapeKind != now.ShapeKind) { into.ShapeKind = now.ShapeKind; any = true; }
            if (before.StampKind != now.StampKind) { into.StampKind = now.StampKind; any = true; }
            if (before.Pointer != now.Pointer) { into.Pointer = now.Pointer; any = true; }
            return any;
        }
    }

    /// <summary>
    /// One monitor's board: the see-through layer over it with its <see cref="Stage"/> (pages, ink, zoom), its own
    /// tools, and the state of a press on it. Without a layer (the self-tests) it keeps a bare Stage.
    /// </summary>
    public sealed class MonitorBoard
    {
        readonly Stage bare;
        RECT monitor;

        /// <summary>The see-through window; null for a board made by <see cref="Bare"/>.</summary>
        public readonly ScreenLayer Layer;
        public readonly ToolState Tools;
        /// <summary>This board's zoom (Ctrl + wheel, − · % · +, two fingers).</summary>
        public readonly ZoomControl Zoom;
        public readonly PinchTracker Pinch = new PinchTracker();

        /// <summary>The left button went down on this board and is still held.</summary>
        public bool LeftHeld;
        /// <summary>Two fingers came down during this press: nothing more is drawn until it is let go.</summary>
        public bool PinchHold;
        /// <summary>Where the press began, and where the hand last held the page (layer coordinates).</summary>
        public PointF PressedAt, PanAt;

        /// <summary>This monitor's toolbar (YC-040: every board has its own); null for a board made by <see cref="Bare"/> until one is given.</summary>
        public Toolbar Bar;
        /// <summary>Its toolbar is folded (Thu gọn): only the modes and the switch.</summary>
        public bool Collapsed;
        /// <summary>Its toolbar stays fully shown until this time (just switched on, the screen just frozen…).</summary>
        public double ShowBarUntil;

        /// <summary>The monitor it covers now: its area, work area and DPI scale.</summary>
        public ScreenInfo Screen { get; private set; }

        /// <summary>A touch gesture on this board's layer (the layer itself does not say which board it is).</summary>
        public event Action<MonitorBoard, TouchGesture> Gesture;

        public MonitorBoard(ScreenLayer layer, ToolState tools) : this(layer, null, tools) { }

        MonitorBoard(ScreenLayer layer, Stage stage, ToolState tools)
        {
            Layer = layer;
            bare = stage;
            Tools = tools ?? ToolState.FromSettings();
            Zoom = new ZoomControl(() => Stage.View) { Busy = () => LeftHeld && Tools.Tool != "pan", BeforeChange = () => Stage.EndAll() };
            if (layer != null) layer.Gesture += g => { var h = Gesture; if (h != null) h(this, g); };
        }

        /// <summary>A board without a window, for the self-tests.</summary>
        public static MonitorBoard Bare(ToolState tools) { return new MonitorBoard(null, new Stage(), tools); }

        public Stage Stage { get { return Layer != null ? Layer.Stage : bare; } }
        /// <summary>The desktop area the board covers (empty until it covers a monitor).</summary>
        public RECT Monitor { get { return Layer != null ? Layer.Monitor : monitor; } }
        public string Key { get { return BarPlace.Key(Monitor); } }
        public bool Visible { get { return Layer != null ? Layer.Visible : shownBare; } }
        bool shownBare;

        /// <summary>Puts the board on a monitor (or follows its new resolution); the board pages are kept.</summary>
        public void Cover(ScreenInfo s)
        {
            Screen = s;
            if (Layer != null) { Layer.Cover(s.Bounds); return; }
            if (s.Bounds.SameAs(monitor) && bare.W > 1) return;
            monitor = s.Bounds;
            bare.RefH = s.Bounds.Height;
            bare.Resize(s.Bounds.Width, s.Bounds.Height, true);
            bare.Reset();
        }

        /// <summary>The same monitor with another work area or DPI scale (nothing to repaint).</summary>
        public void Describe(ScreenInfo s) { Screen = s; }

        public void Show() { if (Layer != null) Layer.Show(); else shownBare = true; }
        public void Hide() { if (Layer != null) Layer.Hide(); else shownBare = false; }

        /// <summary>Whether a desktop point is on this board's monitor (an empty area = the whole desktop).</summary>
        public bool Owns(int x, int y) { return BoardScreen.Owns(Monitor, x, y); }
        /// <summary>A desktop point on this board's layer (where the pointer and the rulers are drawn).</summary>
        public PointF ToLayer(POINT p) { var m = Monitor; return new PointF(p.X - m.Left, p.Y - m.Top); }
        /// <summary>A desktop point on the page being written on (through the zoom).</summary>
        public PointF OnPage(PointF desktop) { var m = Monitor; return Stage.ToPage(new PointF(desktop.X - m.Left, desktop.Y - m.Top)); }

        /// <summary>
        /// Clicks on this monitor are Phấn Trắng's: every mode but Chuột, and in Chuột too while a picture is being
        /// put down or the screen is frozen (a still picture hides what is below).
        /// </summary>
        public bool Captures { get { return !Tools.MouseMode || Stage.Pictures.Placing || Stage.Book.Frozen != null; } }

        /// <summary>Typed text size on this monitor's screen: a share of its height (a 4K monitor writes twice as tall in pixels as a 1080p one).</summary>
        public float TypingScreenPx { get { var m = Monitor; return (float)(Catalog.TextSizeFraction * (m.Height > 0 ? m.Height : 1080)); } }

        /// <summary>
        /// What Esc does with the mouse on this board, one level back at a time: "cancel" (a picture being put down),
        /// "unchoose" (a chosen picture), "choices" (an open row of choices on a bar), "unfreeze" (the frozen screen),
        /// then "off": with nothing left to step back, the whole of Phấn Trắng switches off (owner 02/12).
        /// </summary>
        public string EscapeStep(bool choicesOpen)
        {
            var st = Stage;
            if (st.Pictures.Placing) return "cancel";
            if (st.Pictures.Chosen != null) return "unchoose";
            if (choicesOpen) return "choices";
            if (st.Book.Frozen != null) return "unfreeze";
            return "off";
        }

        /// <summary>
        /// Takes a still picture of this monitor only (<see cref="ScreenCapture.Grab"/>) and shows it in place of the
        /// live screen. The caller hides its own windows on this monitor first. True when the screen is frozen now.
        /// </summary>
        public bool TakeStill()
        {
            var s = Stage;
            if (s.Book.Frozen != null) return true;
            if (s.Book.OnBoard || LeftHeld) return false;
            s.EndAll();
            Bitmap shot = null;
            try
            {
                shot = ScreenCapture.Grab(Monitor);
                if (shot != null) s.Freeze(shot);
            }
            catch (Exception e)
            {
                Log.Write("chụp màn hình để phóng không được: " + e.Message);
                if (shot != null && s.Book.Frozen == null) shot.Dispose();
            }
            return s.Book.Frozen != null;
        }

        /// <summary>Pushes this board's colour, width and pointer look into its Stage.</summary>
        public void ApplyTools()
        {
            Stage.InkColor = Tools.InkColor;
            Stage.WidthFactor = Tools.WidthFactor;
            Stage.Look.Kind = Tools.Pointer;
            Stage.Look.EraserRadius = Tools.Tool == "eraser" ? Stage.InkWidth * 3.5f : 0;
        }

        // ---- a press of the left button on this board ----

        /// <summary>The left button went down at 'screen' (layer coordinates).</summary>
        public void BeginPress(PointF screen) { LeftHeld = true; PressedAt = screen; }

        /// <summary>
        /// What the tool in hand does at once where the left button went down (stamp, eraser, picture, hand); the
        /// pens and shapes wait for the mouse to move. Returns the tool.
        /// </summary>
        public string PressTool(PointF screen)
        {
            var at = Stage.ToPage(screen);
            switch (Tools.Tool)
            {
                case "stamp": Stage.AddStamp(Tools.StampKind, at); break;
                case "eraser": Stage.EraseAt(at); break;
                case "image": Stage.Pictures.Grab(at); break;
                case "pan": PanAt = screen; break;   // the hand holds the page: nothing is drawn
            }
            return Tools.Tool;
        }

        /// <summary>
        /// The left button is held and the mouse moved to 'screen' (layer coordinates): continues whatever the tool
        /// does, on the page. 'snap' may move the point along a ruler (layer coordinates, from where the press began).
        /// True when the hand moved the page.
        /// </summary>
        public bool DragTo(PointF screen, bool shift, Func<PointF, PointF, PointF> snap)
        {
            float dx = screen.X - PressedAt.X, dy = screen.Y - PressedAt.Y;
            bool started = dx * dx + dy * dy >= 16;   // a few screen pixels, so a plain click draws nothing
            string tool = Tools.Tool;
            var from = Stage.ToPage(PressedAt);
            switch (tool)
            {
                case "draw":
                case "hl":
                case "vanish":
                    if (snap != null) screen = snap(PressedAt, screen);   // a line started beside a ruler runs along its edge
                    if (!Stage.IsDrawing && started) Stage.BeginStroke(from, tool == "hl", tool == "vanish");
                    if (Stage.IsDrawing) Stage.ExtendStroke(Stage.ToPage(screen));
                    break;
                case "shape":
                    string kind = Tools.ShapeKind;
                    var at = Stage.ToPage(screen);
                    var end = shift ? ShapeMark.Constrain(kind, from, at) : at;
                    if (Stage.CurrentShape != null) Stage.UpdateShape(end);
                    else if (started) Stage.BeginShape(kind, from, end);
                    break;
                case "eraser": Stage.EraseAt(Stage.ToPage(screen)); break;
                case "image": if (Stage.Pictures.Dragging) Stage.Pictures.Drag(Stage.ToPage(screen), shift); break;
                case "pan":
                    // the page follows the hand (as far as it still covers the screen)
                    bool moved = Stage.Book.Zoomable && Zoom.Pan(screen.X - PanAt.X, screen.Y - PanAt.Y);
                    PanAt = screen;
                    return moved;
            }
            return false;
        }

        /// <summary>The press ends: whatever was being drawn is finished. False when no press was held here.</summary>
        public bool EndPress()
        {
            if (!LeftHeld) return false;
            LeftHeld = false;
            Stage.EndAll();
            return true;
        }
    }

    /// <summary>
    /// The boards over the monitors: one per monitor («Mỗi màn hình một thanh», each), or a single one on the
    /// toolbar's monitor that moves with it (one, as before). Finds the board under a point and follows a press of
    /// the left button: a line belongs to the board it began on and ends where the mouse leaves that monitor.
    /// A board taken off a monitor is kept until the app quits, so it comes back with its pages when that monitor does
    /// (<see cref="Match"/>).
    /// </summary>
    public sealed class BoardSet
    {
        readonly Func<MonitorBoard> make;
        readonly MonitorBoard first;
        /// <summary>Every board made in this run, shown or not: a board whose monitor went away waits here for it (YC-043).</summary>
        readonly List<MonitorBoard> made = new List<MonitorBoard>();
        List<MonitorBoard> shown = new List<MonitorBoard>();

        /// <summary>What <see cref="Arrange"/> changed: boards now shown that were not before, and boards no longer shown.</summary>
        public sealed class Changes
        {
            public readonly List<MonitorBoard> Added = new List<MonitorBoard>(), Gone = new List<MonitorBoard>(), Moved = new List<MonitorBoard>();
        }

        public BoardSet(Func<MonitorBoard> make)
        {
            this.make = make;
            first = make();
            made.Add(first);
            shown.Add(first);
            Main = first;
        }

        /// <summary>The boards in use, the toolbar's first when it has one.</summary>
        public IList<MonitorBoard> All { get { return shown.AsReadOnly(); } }
        /// <summary>The board on the toolbar's monitor (the only one in the «one» mode). Never null.</summary>
        public MonitorBoard Main { get; private set; }
        /// <summary>The board where the left button went down and is still held, or null.</summary>
        public MonitorBoard Held { get; private set; }
        public bool Each { get; private set; }
        /// <summary>The board of the «one» mode (the first made): the single bar is its bar.</summary>
        public MonitorBoard First { get { return first; } }
        /// <summary>Every board made in this run, also those put away (a monitor unplugged, or the «one» mode).</summary>
        public IList<MonitorBoard> Made { get { return made.AsReadOnly(); } }

        /// <summary>The one-time tip on a second monitor's bar (YC-041): bold yellow lead, then plain words, as every bar tip.</summary>
        public static readonly string[][] ScreensTip = { new[] { "Mỗi màn hình", "có thanh riêng" }, new[] { "Cài đặt › Nâng cao", "để đổi" } };

        /// <summary>
        /// The bar that shows the one-time tip «Mỗi màn hình có thanh riêng» (YC-041), or null: only in the «each» mode,
        /// with two monitors or more, never shown before ('seen' = Settings.HintSeen("screens")), and on a monitor
        /// other than the main one (the bar a teacher coming from 1.4.0 has not seen before).
        /// </summary>
        public static MonitorBoard ScreensHintBoard(IList<MonitorBoard> shown, MonitorBoard main, bool each, int seen)
        {
            if (!each || seen > 0 || shown == null || shown.Count < 2) return null;
            return shown.FirstOrDefault(b => b != main);
        }

        /// <summary>Monitors in a steady order: the main one (holding (0, 0)) first, then left to right, top to bottom.</summary>
        public static List<ScreenInfo> Order(IEnumerable<ScreenInfo> screens)
        {
            return screens.OrderBy(s => s.Bounds.Contains(0, 0) ? 0 : 1).ThenBy(s => s.Bounds.Left).ThenBy(s => s.Bounds.Top).ToList();
        }

        /// <summary>
        /// The monitors that get a board. each: every monitor of a real size, once (main first); one: the toolbar's
        /// monitor only (when it has none yet, the main one).
        /// </summary>
        public static List<ScreenInfo> Plan(IList<ScreenInfo> screens, bool each, ScreenInfo bar)
        {
            var real = Order((screens ?? new ScreenInfo[0]).Where(s => s.Bounds.Width > 0 && s.Bounds.Height > 0));
            if (each)
            {
                var list = new List<ScreenInfo>();
                foreach (var s in real) if (!list.Any(o => o.Bounds.SameAs(s.Bounds))) list.Add(s);
                if (list.Count == 0 && bar.Bounds.Width > 0 && bar.Bounds.Height > 0) list.Add(bar);
                return list;
            }
            if (bar.Bounds.Width > 0 && bar.Bounds.Height > 0) return new List<ScreenInfo> { bar };
            return real.Take(1).ToList();
        }

        /// <summary>The monitor of the plan holding (x, y) (the right and bottom edges belong to the next one), or -1.</summary>
        public static int IndexAt(IList<ScreenInfo> plan, int x, int y)
        {
            for (int i = 0; i < plan.Count; i++) if (plan[i].Bounds.Contains(x, y)) return i;
            return -1;
        }

        /// <summary>
        /// Puts the boards on the planned monitors (<see cref="Plan"/>). 'leaving' is told first about every board that
        /// moves to another monitor or stops being shown (to end a press, leave a frozen screen); boards no longer
        /// planned are hidden but kept. Boards newly planned are returned in <see cref="Changes.Added"/>, still hidden.
        /// </summary>
        public Changes Arrange(IList<ScreenInfo> screens, bool each, ScreenInfo bar, Action<MonitorBoard> leaving = null)
        {
            Each = each;
            var plan = Plan(screens, each, bar);
            var next = new List<MonitorBoard>();
            var places = new List<ScreenInfo>();
            if (!each)
            {
                if (plan.Count > 0) { next.Add(first); places.Add(plan[0]); }
            }
            else
            {
                int barAt = IndexAt(plan, bar.Bounds.Left + bar.Bounds.Width / 2, bar.Bounds.Top + bar.Bounds.Height / 2);
                var slots = Match(plan, barAt);
                for (int i = 0; i < plan.Count; i++)
                {
                    var b = slots[i];
                    if (b == null) { b = make(); made.Add(b); }
                    next.Add(b);
                    places.Add(plan[i]);
                }
            }
            if (next.Count == 0) { next.Add(Main); places.Add(Main.Screen); }   // no monitor at all for a moment: keep what is there

            var ch = new Changes();
            foreach (var b in shown)
                if (!next.Contains(b))
                {
                    if (leaving != null) leaving(b);
                    if (Held == b) Held = null;
                    b.EndPress();
                    b.Hide();
                    ch.Gone.Add(b);
                }
            for (int i = 0; i < next.Count; i++)
            {
                var b = next[i];
                if (!shown.Contains(b)) ch.Added.Add(b);
                if (!b.Monitor.SameAs(places[i].Bounds) || b.Monitor.Width <= 0)
                {
                    if (b.Monitor.Width > 0 && leaving != null) leaving(b);
                    if (Held == b) Held = null;
                    b.EndPress();
                    b.Cover(places[i]);
                    ch.Moved.Add(b);
                }
                else b.Describe(places[i]);
            }
            shown = next;
            int main = each ? IndexAt(places, bar.Bounds.Left + bar.Bounds.Width / 2, bar.Bounds.Top + bar.Bounds.Height / 2) : 0;
            Main = next[main >= 0 ? main : 0];
            return ch;
        }

        /// <summary>
        /// Which board each planned monitor gets back (null: a new one). The board used so far, not yet on any monitor,
        /// goes on the toolbar's monitor. Then, in this order of trust, a board takes the monitor it was last on: the
        /// same area on the same display; the same display at another area or resolution (Win+P, display settings,
        /// rotation: <see cref="MonitorBoard.Cover"/> keeps its pages); the same area on another display (a projector
        /// plugged where the last one was); without display names, a board in use whose monitor kept its top-left
        /// corner but changed size. Boards in use are tried before those put away.
        /// </summary>
        MonitorBoard[] Match(IList<ScreenInfo> plan, int barAt)
        {
            var slots = new MonitorBoard[plan.Count];
            var used = new HashSet<MonitorBoard>();
            if (plan.Count > 0 && first.Monitor.Width <= 0) { slots[barAt >= 0 ? barAt : 0] = first; used.Add(first); }
            var pool = shown.Concat(made.Where(b => !shown.Contains(b))).ToList();
            var rules = new Func<ScreenInfo, MonitorBoard, bool>[]
            {
                (s, b) => b.Screen.Bounds.SameAs(s.Bounds) && !DifferentDisplay(s, b.Screen),
                (s, b) => Named(s) && s.Device == b.Screen.Device,
                (s, b) => b.Screen.Bounds.SameAs(s.Bounds),
                (s, b) => !Named(s) && !Named(b.Screen) && shown.Contains(b) && b.Screen.Bounds.Left == s.Bounds.Left && b.Screen.Bounds.Top == s.Bounds.Top,
            };
            foreach (var rule in rules)
                for (int i = 0; i < plan.Count; i++)
                {
                    if (slots[i] != null) continue;
                    var s = plan[i];
                    var r = rule;
                    var b = pool.FirstOrDefault(o => !used.Contains(o) && o.Monitor.Width > 0 && r(s, o));
                    if (b != null) { slots[i] = b; used.Add(b); }
                }
            return slots;
        }

        static bool Named(ScreenInfo s) { return !string.IsNullOrEmpty(s.Device); }
        static bool DifferentDisplay(ScreenInfo a, ScreenInfo b) { return Named(a) && Named(b) && a.Device != b.Device; }

        /// <summary>
        /// Whether the monitors found now ('now', from <see cref="Win32.ScreensFound"/>) call for the boards to be
        /// arranged again: false when they are those of 'before' (area, work area, DPI, display), and false when none
        /// of a real size is found (a moment of Win+P switching: nothing changes until the next look).
        /// </summary>
        public static bool ScreensChanged(IList<ScreenInfo> before, IList<ScreenInfo> now)
        {
            var real = (now ?? new ScreenInfo[0]).Where(s => s.Bounds.Width > 0 && s.Bounds.Height > 0).ToList();
            if (real.Count == 0) return false;
            var old = (before ?? new ScreenInfo[0]).ToList();
            if (old.Count != real.Count) return true;
            for (int i = 0; i < real.Count; i++)
                if (!BarPlace.Same(old[i], real[i]) || (old[i].Device ?? "") != (real[i].Device ?? "")) return true;
            return false;
        }

        /// <summary>The board in use on exactly the monitor area 'monitor', or null.</summary>
        public MonitorBoard On(RECT monitor)
        {
            foreach (var b in shown) if (b.Monitor.SameAs(monitor)) return b;
            return null;
        }

        /// <summary>
        /// The board whose bar the one «Lớp học» panel keeps clear of: the board on the monitor the panel was dragged to
        /// ('panelScreen', a <see cref="BarPlace.Key"/>; 'at' as <see cref="Win32.ScreenAt"/>). Null when the panel
        /// has no monitor of its own or that monitor has no board: it then goes with the main board's bar.
        /// </summary>
        public MonitorBoard PanelBoard(string panelScreen, Func<int, int, ScreenInfo> at)
        {
            RECT saved;
            if (at == null || !BarPlace.TryParse(panelScreen, out saved)) return null;
            int cx = saved.Left + saved.Width / 2, cy = saved.Top + saved.Height / 2;
            var s = at(cx, cy);
            return s.Bounds.Contains(cx, cy) ? On(s.Bounds) : null;
        }

        /// <summary>The board on the monitor under (x, y), or null (another monitor, without a board).</summary>
        public MonitorBoard At(int x, int y)
        {
            foreach (var b in shown) if (b.Monitor.Width > 0 && b.Monitor.Contains(x, y)) return b;
            return shown.Count == 1 && shown[0].Owns(x, y) ? shown[0] : null;   // a board not yet on a monitor stands for the whole desktop
        }

        /// <summary>The left button went down on 'b' at 'screen' (its layer coordinates): the press now belongs to it.</summary>
        public void BeginPress(MonitorBoard b, PointF screen)
        {
            if (Held != null && Held != b) Held.EndPress();
            Held = b;
            b.BeginPress(screen);
        }

        /// <summary>
        /// The mouse is at (x, y) while the left button is held: on the board where the press began the tool goes on
        /// (see <see cref="MonitorBoard.DragTo"/>); once it leaves that monitor the line ends there and the press is
        /// over. Returns the board whose press just ended, or null.
        /// </summary>
        public MonitorBoard LeftOff(int x, int y)
        {
            var h = Held;
            if (h == null || h.Owns(x, y)) return null;
            Held = null;
            h.EndPress();
            return h;
        }

        /// <summary>
        /// The mouse points since the last frame while the left button is held (YC-046), oldest first: each goes to the
        /// board where the press began (<paramref name="drag"/>, with whether it is the newest), until one leaves that
        /// monitor (the line ends there, as with <see cref="LeftOff"/>). The mouse hook sees points before Windows keeps
        /// the pointer on the desktop: a point on no monitor at all ('onDesktop' false) is brought back to the edge of the
        /// board's own monitor, so a line drawn along the screen's edge goes on. Returns the board whose press just ended, or null.
        /// </summary>
        public MonitorBoard FollowMoves(POINT[] pts, int count, Func<int, int, bool> onDesktop, Action<MonitorBoard, POINT, bool> drag)
        {
            for (int i = 0; i < count; i++)
            {
                var h = Held;
                if (h == null) return null;
                var q = pts[i];
                var m = h.Monitor;
                if (m.Width > 0 && !m.Contains(q.X, q.Y) && onDesktop != null && !onDesktop(q.X, q.Y))
                    q = new POINT(Math.Max(m.Left, Math.Min(m.Right - 1, q.X)), Math.Max(m.Top, Math.Min(m.Bottom - 1, q.Y)));
                var ended = LeftOff(q.X, q.Y);
                if (ended != null) return ended;
                drag(h, q, i == count - 1);
            }
            return null;
        }

        /// <summary>The left button went up: the press ends on its board. Returns that board (null when none was held).</summary>
        public MonitorBoard Release()
        {
            var h = Held;
            Held = null;
            return h != null && h.EndPress() ? h : null;
        }

        /// <summary>
        /// The monitors where the click gate keeps presses: those of the boards that capture clicks
        /// (<see cref="MonitorBoard.Captures"/>), each with what the wheel may do there. Monitors in Chuột mode are
        /// left out, so there the mouse is the ordinary Windows mouse while another monitor is written on.
        /// </summary>
        public static GateArea[] CapturePlan(IEnumerable<MonitorBoard> boards)
        {
            return boards.Where(b => b.Captures)
                .Select(b => new GateArea(b.Monitor, true, b.Stage.Book.Zoomable && b.Zoom.Zoomed, b.Stage.Book.Frozen != null))
                .ToArray();
        }
    }
}
