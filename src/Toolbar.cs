using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;

namespace PhanTrang
{
    /// <summary>One button on the toolbar or in the row of choices above it.</summary>
    public sealed class ToolButton
    {
        /// <summary>Reported when clicked ("more:" + Id for the ⌄ part of a split button or a menu button).</summary>
        public string Id;
        /// <summary>A <see cref="ToolIcons"/> name; Label is the text under (or beside) it.</summary>
        public string Icon, Label;
        /// <summary>A short line shown above the button while the mouse rests on it.</summary>
        public string Tip;
        public bool On, Off;
        /// <summary>A thin vertical line between groups of buttons.</summary>
        public bool Divider;
        /// <summary>Has a separate ⌄ part on the right that opens more choices.</summary>
        public bool Split;
        /// <summary>The whole button opens the choices.</summary>
        public bool OpensMenu;
        /// <summary>Icon and text side by side (mode tabs, the board chip) instead of text under the icon.</summary>
        public bool Inline;
        public bool IconOnly;
        /// <summary>Just its label in bold, like the page counter, but it can be pressed (the zoom's "150%").</summary>
        public bool TextOnly;
        /// <summary>Neighbouring buttons with the same group share a background: "board" (green chip), any other (tinted).</summary>
        public string Group;
        /// <summary>Width at 100 % scale when not the standard one.</summary>
        public int Width;
        /// <summary>Chalk-yellow, so it stands out (the «Lớp học» button).</summary>
        public bool Accent;
        /// <summary>A small pill in its top right corner ("04:59", the countdown), or null.</summary>
        public string Badge;

        public static ToolButton Line() { return new ToolButton { Divider = true }; }
    }

    /// <summary>
    /// The cream bar at the bottom of the screen, with an optional row of choices above it and a faint notice
    /// above that. Drawn into its own layered window; clicks land on it directly (it is not see-through).
    /// </summary>
    public sealed class Toolbar
    {
        public Func<List<ToolButton>> MainButtons;
        public Func<string, List<ToolButton>> ChoiceButtons;
        /// <summary>For a row of choices with no button of its own on the bar: the button it opens above (the lesson menu: the board chip).</summary>
        public Func<string, string> ChoiceParent = BarLayout.ParentOf;
        public Action<string> Pressed;

        /// <summary>A laid-out row: its buttons, where each one is, and the tray around them.</summary>
        sealed class Row
        {
            public List<ToolButton> Buttons = new List<ToolButton>();
            public readonly List<Rectangle> Boxes = new List<Rectangle>();
            public Rectangle Tray;
            public bool IsChoices;
        }

        /// <summary>A place on the toolbar: a button of a row, optionally its ⌄ part.</summary>
        sealed class Spot
        {
            public Row Row;
            public int Index;
            public bool Chevron;
            public ToolButton Button { get { return Row.Buttons[Index]; } }
            public Rectangle Box { get { return Row.Boxes[Index]; } }
            public bool Same(Spot o) { return o != null && o.Row == Row && o.Index == Index && o.Chevron == Chevron; }
        }

        /// <summary>A notice that fades in after 'wait', stays, and fades out.</summary>
        sealed class Notice
        {
            readonly double wait, fadeIn, hold, fadeOut;
            double age = -1;
            public float Alpha;
            public Notice(double wait, double fadeIn, double hold, double fadeOut) { this.wait = wait; this.fadeIn = fadeIn; this.hold = hold; this.fadeOut = fadeOut; }
            public bool Running { get { return age >= 0; } }
            public void Start() { age = 0; Alpha = 0; }
            public void Stop() { age = -1; Alpha = 0; }

            /// <summary>Advances; true if the alpha changed enough to redraw.</summary>
            public bool Advance(double dt)
            {
                if (age < 0) return false;
                age += dt;
                double t = age - wait;
                float a = t <= 0 ? 0 : t < fadeIn ? (float)(t / fadeIn) : t < fadeIn + hold ? 1 : (float)Math.Max(0, 1 - (t - fadeIn - hold) / fadeOut);
                if (t > fadeIn + hold + fadeOut) { age = -1; a = 0; }
                bool changed = Math.Abs(a - Alpha) > 0.004f || (a == 0 && Alpha != 0);
                Alpha = a;
                return changed;
            }
        }

        static readonly Color ModeTint = Color.FromArgb(239, 233, 218);
        static readonly StringFormat Typo = TypoFormat();
        static StringFormat TypoFormat() { var f = (StringFormat)StringFormat.GenericTypographic.Clone(); f.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces; return f; }

        readonly GlassWindow glass = new GlassWindow(false);
        PixelBuffer buf;
        RECT work;
        ScreenInfo monitor;                      // the bar's own monitor: chosen by the bar (where it was dropped), not by the mouse
        bool hasMonitor;
        double dpiScale = 1, k = 1;              // k = dpiScale, shrunk if the bar would not fit the screen
        readonly Row main = new Row(), choices = new Row { IsChoices = true };
        string openChoices;
        Spot hover;
        Spot tipFor;
        readonly Notice tip = new Notice(0.35, 0.15, 1.1, 0.45);
        readonly Notice coach = new Notice(0, 0.2, 2.6, 0.6);
        string[][] coachText;
        bool active, onScreen;
        double opacity, wantOpacity;

        // sizes in pixels at the current scale
        int btnH, inset, trayH, rowGap, noticeH, gripW;   // widths: WidthAt; places: Places

        // dragging the bar by its grip (or any empty part of the tray)
        bool dragging, dragMoved;
        POINT dragFrom;
        int dragBaseX, dragBaseY;    // where the bar was on screen when the drag began
        int dragX, dragY;            // where it is now while it follows the mouse, maybe onto another monitor
        int shiftX, shiftY;          // pixels from the usual place, from the settings
        bool shiftLoaded;

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SetCapture(IntPtr hwnd);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ReleaseCapture();
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int GetSystemMetrics(int index);

        /// <summary>Whether the left button (as the app sees it) is physically down. Presses on the bar are not hidden from Windows, so this is reliable here.</summary>
        static bool LeftButtonDown { get { return Win32.KeyDown(GetSystemMetrics(23 /* SM_SWAPBUTTON */) != 0 ? 0x02 : 0x01); } }

        public Toolbar()
        {
            glass.Received += m =>
            {
                long lp = m.LParam.ToInt64();
                int x = (short)(lp & 0xFFFF), y = (short)((lp >> 16) & 0xFFFF);
                if (m.Msg == Win32.Wm.LButtonDown) StartDrag(x, y);
                else if (m.Msg == Win32.Wm.LButtonUp)
                {
                    bool wasDrag = dragging, moved = dragMoved;
                    EndDrag();
                    if (!wasDrag) Click(x, y);
                    else if (!moved) GripClick(x, y);
                }
            };
        }

        int Px(double v) { return (int)Math.Round(v * k); }
        bool Labels { get { return Settings.ToolbarLabels; } }
        int HomeLeft { get { return work.Left + (work.Width - buf.W) / 2; } }
        int HomeTop { get { return work.Bottom - buf.H - (int)(10 * k); } }

        /// <summary>The trays that are showing: the bar, plus the choices row when it is open.</summary>
        Rectangle Visible
        {
            get
            {
                var r = main.Tray;
                if (openChoices != null && !choices.Tray.IsEmpty) r = Rectangle.Union(r, choices.Tray);
                return r;
            }
        }

        /// <summary>The usual place moved by the teacher's shift, kept inside the work area.</summary>
        int Left
        {
            get
            {
                if (dragging && dragMoved) return dragX;
                var v = Visible;
                return BarPlace.Clamp(HomeLeft + shiftX, work.Left, work.Right, v.Left, v.Right);
            }
        }

        int Top
        {
            get
            {
                if (dragging && dragMoved) return dragY;
                var v = Visible;
                return BarPlace.Clamp(HomeTop + shiftY, work.Top, work.Bottom, v.Top, v.Bottom);
            }
        }

        public bool ChoicesOpen { get { return openChoices != null; } }
        public string OpenChoices { get { return openChoices; } }
        /// <summary>Fully shown (not hidden and not dimmed while drawing): only then do its buttons take clicks.</summary>
        public bool Revealed { get { return wantOpacity >= 0.99; } }
        public bool Dragging { get { return dragging; } }
        /// <summary>The bar's own monitor (valid once <see cref="HasMonitor"/>): the board stays on it.</summary>
        public ScreenInfo Monitor { get { return monitor; } }
        public bool HasMonitor { get { return hasMonitor; } }

        /// <summary>
        /// The saved place. Pinned (one bar per monitor): this monitor's own place. Otherwise (the single bar): the
        /// place if it was saved on this monitor (or before monitors were remembered), else the usual place.
        /// </summary>
        void LoadShift()
        {
            double fx, fy;
            if (pinned) Settings.BarShiftOn(BarPlace.Key(monitor.Bounds), out fx, out fy);
            else
            {
                bool mine = BarPlace.SavedOn(Settings.ToolbarScreen, monitor.Bounds);
                fx = mine ? Settings.ToolbarShiftX : 0;
                fy = mine ? Settings.ToolbarShiftY : 0;
            }
            shiftX = (int)Math.Round(fx * work.Width);
            shiftY = (int)Math.Round(fy * work.Height);
            shiftLoaded = true;
        }

        bool pinned;

        /// <summary>Kept on one monitor by the app (<see cref="Pin"/>): one bar per monitor, each held inside its own.</summary>
        public bool Pinned { get { return pinned; } }

        /// <summary>
        /// «Mỗi màn hình một thanh»: the bar belongs to monitor 's' (its board's) and stays inside it; dragging moves it
        /// only within that monitor, and its place is remembered for that monitor. Called every frame; only a change of
        /// the monitor (area, work area or DPI) lays it out again.
        /// </summary>
        public void Pin(ScreenInfo s)
        {
            if (dragging) return;
            bool was = pinned;
            pinned = true;
            if (was && buf != null && shiftLoaded && hasMonitor && BarPlace.Same(s, monitor)) return;
            Use(s);
            LoadShift();
            Rebuild();
        }

        /// <summary>Back to the single bar that goes wherever it is dropped (<see cref="Follow"/>).</summary>
        public void Unpin()
        {
            if (!pinned) return;
            pinned = false;
            shiftLoaded = false;
        }

        /// <summary>A press on the grip or on an empty part of the bar starts moving it.</summary>
        void StartDrag(int x, int y)
        {
            if (buf == null || !active) return;
            if (!main.Tray.Contains(x, y) || Find(x, y) != null) return;
            dragging = true;
            dragMoved = false;
            dragFrom = Win32.CursorPos();
            dragBaseX = Left;   // start from where it really is (it may be held in by the screen edge)
            dragBaseY = Top;
            SetCapture(glass.Handle);   // the release comes back here even if the mouse has left the bar by then
        }

        /// <summary>Follows the mouse while dragging (called every frame).</summary>
        public void Drag()
        {
            if (!dragging || buf == null) return;
            if (!LeftButtonDown) { EndDrag(); return; }   // the release went somewhere else: stop following the mouse
            var p = Win32.CursorPos();
            int dx = p.X - dragFrom.X, dy = p.Y - dragFrom.Y;
            if (!dragMoved && dx * dx + dy * dy < 9) return;
            // held inside the monitor under the mouse, so the bar crosses to the next monitor together with the mouse
            // (a pinned bar stays inside its own monitor)
            var under = BarPlace.DragArea(pinned, monitor, pinned ? monitor : Win32.ScreenAt(p.X, p.Y));
            var v = Visible;
            dragX = BarPlace.Clamp(dragBaseX + dx, under.Left, under.Right, v.Left, v.Right);
            dragY = BarPlace.Clamp(dragBaseY + dy, under.Top, under.Bottom, v.Top, v.Bottom);
            dragMoved = true;
            if (onScreen) Present();
        }

        /// <summary>Lets go of the bar and remembers where it is.</summary>
        public void EndDrag()
        {
            if (!dragging) return;
            dragging = false;
            ReleaseCapture();
            if (!dragMoved || buf == null) return;
            // dropped: the bar now belongs to the monitor under the mouse (redrawn for its DPI if that differs)
            var p = Win32.CursorPos();
            var target = pinned ? monitor : Win32.ScreenAt(p.X, p.Y);   // a pinned bar never changes monitor
            int x = dragX, y = dragY;
            if (!BarPlace.Same(target, monitor))
            {
                double oldK = k;
                Use(target);
                Rebuild();
                x = BarPlace.Regrip(p.X, dragX, oldK, k);   // the grip stays under the mouse when the bar changes size
                y = BarPlace.Regrip(p.Y, dragY, oldK, k);
            }
            shiftX = x - HomeLeft;
            shiftY = y - HomeTop;
            shiftX = Left - HomeLeft;   // held in by the edges of the work area
            shiftY = Top - HomeTop;
            double fx = BarPlace.Ratio(shiftX, work.Width), fy = Math.Min(0, BarPlace.Ratio(shiftY, work.Height));
            if (pinned) Settings.SetBarShiftOn(BarPlace.Key(monitor.Bounds), fx, fy);
            else
            {
                Settings.ToolbarScreen = BarPlace.Key(monitor.Bounds);
                Settings.ToolbarShiftX = fx;
                Settings.ToolbarShiftY = fy;
            }
            if (onScreen) Present();
        }

        RECT OnScreen(Rectangle r) { return new RECT(Left + r.Left, Top + r.Top, Left + r.Right, Top + r.Bottom); }

        /// <summary>The parts of the screen that belong to the toolbar (clicks there are not captured).</summary>
        public List<RECT> ScreenRects
        {
            get
            {
                var list = new List<RECT>();
                if (buf == null || !active || opacity < 0.05) return list;
                list.Add(OnScreen(main.Tray));
                if (openChoices != null) list.Add(OnScreen(choices.Tray));
                return list;
            }
        }

        /// <summary>The highest point of the toolbar on screen, for placing a window just above it.</summary>
        public int ScreenTop { get { return buf == null ? work.Bottom : Top + (openChoices != null ? choices.Tray.Top : main.Tray.Top); } }
        public int ScreenBottom { get { return buf == null ? work.Bottom : Top + main.Tray.Bottom; } }

        /// <summary>The bar itself on the screen, shown or not (empty before it is laid out): the «Lớp học» panel keeps clear of it.</summary>
        public Rectangle ScreenTray { get { return buf == null ? Rectangle.Empty : new Rectangle(Left + main.Tray.X, Top + main.Tray.Y, main.Tray.Width, main.Tray.Height); } }

        /// <summary>Whether the mouse is close enough that a hidden toolbar should come back.</summary>
        public bool Near(int x, int y)
        {
            if (buf == null) return false;
            var top = openChoices != null ? choices.Tray.Top : main.Tray.Top;
            // below the bar: down to the screen edge when it sits low, else a margin like the one above it
            int bottom = Top + main.Tray.Bottom + Px(90);
            if (bottom >= work.Bottom - Px(120)) bottom = work.Bottom + 4;
            return x >= Left + main.Tray.Left - Px(80) && x < Left + main.Tray.Right + Px(80)
                && y >= Top + top - Px(90) && y < bottom;
        }

        /// <summary>Takes the place from the settings again (after "Đặt lại vị trí").</summary>
        public void ReloadPlace()
        {
            if (dragging || work.Width <= 0) return;
            LoadShift();
            if (onScreen) Present();
        }

        public void CloseChoices() { if (openChoices != null) { openChoices = null; Rebuild(); } }
        public void ToggleChoices(string id) { openChoices = openChoices == id ? null : id; Rebuild(); }

        /// <summary>A one-line tip after switching tools: pairs of (bold, plain) text.</summary>
        public void Coach(string[][] parts) { coachText = parts; coach.Start(); Rebuild(); }

        /// <summary>
        /// Keeps the bar on its own monitor whatever the mouse does (called every frame): the one it was dropped on
        /// (remembered across restarts), the mouse's one at first if none was saved yet; back to the main monitor,
        /// bottom centre, when that monitor is unplugged. Follows resolution, taskbar and DPI changes of that monitor.
        /// </summary>
        public void Follow(ScreenInfo mouseScreen)
        {
            if (dragging || pinned) return;   // a pinned bar stays where the app put it
            RECT saved;
            ScreenInfo s;
            if (hasMonitor) s = BarPlace.Find(monitor.Bounds, Win32.ScreenAt);
            else if (BarPlace.TryParse(Settings.ToolbarScreen, out saved)) s = BarPlace.Find(saved, Win32.ScreenAt);
            else s = mouseScreen;   // settings from before monitors were remembered
            if (buf != null && shiftLoaded && hasMonitor && BarPlace.Same(s, monitor)) return;
            Use(s);
            LoadShift();
            Rebuild();
        }

        void Use(ScreenInfo s)
        {
            if (!hasMonitor || !s.Bounds.SameAs(monitor.Bounds) || Math.Abs(s.Scale - monitor.Scale) > 0.01)
                Log.Write("thanh công cụ: màn hình " + BarPlace.Key(s.Bounds) + ", vùng làm việc " + BarPlace.Key(s.Work)
                    + ", tỉ lệ " + s.Scale.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
            monitor = s;
            hasMonitor = true;
            work = s.Work;
            dpiScale = s.Scale;
        }

        // ---- layout ----

        void Measure()
        {
            btnH = Px(Labels ? 56 : 46);
            inset = Px(8);
            rowGap = Px(10);
            noticeH = Px(34);
            gripW = Px(16);
            trayH = btnH + 2 * inset;
        }

        static float LabelPx(double k) { return (float)Math.Max(11, Math.Round(12 * k)); }
        Font LabelFont() { return Fonts.Get("uiSemi", LabelPx(k)); }
        Font InlineFont() { return Fonts.Get("uiSemi", (float)Math.Round(14 * k)); }
        Font NoticeFont(bool bold) { return Fonts.Get(bold ? "uiSemi" : "ui", (float)Math.Round(13 * k)); }

        /// <summary>
        /// Every button with a ⌄ under an icon is split like «Bảng» (YC-028 «Lớp học», YC-030 all of them): icon and label
        /// in one column on the left, a thin line, the ⌄ in its own part, in the middle of the button's whole height and
        /// clear of the edge of its tint. (The inline buttons, «Bảng» itself, already have their ⌄ part.)
        /// </summary>
        public static bool InSection(ToolButton b) { return b.Split && !b.Inline; }

        /// <summary>The ⌄ part's width at the bar's scale.</summary>
        int ChevronW(ToolButton b) { return ChevronAt(b, k); }
        /// <summary>
        /// The ⌄ part's width: wide enough that the mark keeps <see cref="ChevronGap"/> clear on both sides (from the
        /// divider and from the label); one width for every ⌄ part, the board chip's, so each reads as its own button.
        /// </summary>
        public static int ChevronAt(ToolButton b, double k) { return Math.Max(Scale(26, k), 2 * (ChevronReach(k) + ChevronGap(k))); }

        /// <summary>Clear room around the ⌄ mark: 4 px at 100 % and never less.</summary>
        public static int ChevronGap(double k) { return Math.Max(4, Scale(4, k)); }

        /// <summary>The ⌄ mark's stroke: 2 px at 100 %, in half pixels above that.</summary>
        public static float ChevronStroke(double k) { return Math.Max(2f, (float)Math.Round(2 * k * 2) / 2f); }

        /// <summary>How far the drawn mark reaches sideways from its middle, round caps included.</summary>
        public static int ChevronReach(double k) { return ChevronHalf(k) + (int)Math.Ceiling(ChevronStroke(k) / 2); }

        static int Scale(double v, double k) { return (int)Math.Round(v * k); }

        int WidthOf(ToolButton b, Graphics measure, Font inline) { return WidthAt(b, k, Labels, measure, inline); }

        /// <summary>A button's width at scale k (the sizes of <see cref="Measure"/>): wider than usual only when its label would not fit under the icon.</summary>
        public static int WidthAt(ToolButton b, double k, bool labels, Graphics measure, Font inline)
        {
            if (b.Divider) return Scale(13, k);
            int extra = b.Split ? ChevronAt(b, k) : 0;
            if (b.Inline && b.Width <= 0)
            {
                float text = measure.MeasureString(b.Label ?? "", inline, PointF.Empty, StringFormat.GenericTypographic).Width;
                return (int)Math.Ceiling(Scale(12, k) + Scale(22, k) + Scale(8, k) + text + Scale(14, k)) + extra;
            }
            // a split button keeps its usual width (the ⌄ part takes its wider room from the face) unless the icon would crowd the ⌄
            int w = b.Width > 0 ? Scale(b.Width, k) : b.IconOnly ? Scale(44, k) : Scale(labels ? 64 : 46, k) + (b.Split ? Scale(14, k) : 0);
            if (b.Split) w = Math.Max(w, extra + IconBox(b, k) + 2 * ChevronGap(k));   // the icon keeps clear of the ⌄
            if (labels && !b.Inline && !b.IconOnly && !b.TextOnly && b.Icon != "page" && !string.IsNullOrEmpty(b.Label))
                using (var small = Fonts.Get("uiSemi", LabelPx(k)))
                {
                    int text = (int)Math.Ceiling(measure.MeasureString(b.Label, small, PointF.Empty, Typo).Width), pad = Math.Max(2, Scale(3, k));
                    w = Math.Max(w, text + 2 * pad);
                    // «Lớp học»: the label stays in its column left of the ⌄ part, clear of the line, inside the yellow tint
                    if (InSection(b)) w = Math.Max(w, text + 2 * ChevronGap(k) + extra + (b.Group == null ? 2 * FillInset(k) : 0));   // ≥ 4 px each side of the label
                }
            return w;
        }

        List<int> Widths(Row row, Graphics measure, Font inline) { return row.Buttons.Select(b => WidthOf(b, measure, inline)).ToList(); }

        int RowWidth(Row row, List<int> widths, bool grip = false) { return RowWidthAt(row.Buttons, widths, k, grip); }

        static int RowWidthAt(IList<ToolButton> buttons, List<int> widths, double k, bool grip)
        {
            if (widths.Count == 0) return 0;
            var x = Places(buttons, widths, k);
            return 2 * Scale(8, k) + x[x.Count - 1] + widths[widths.Count - 1] + (grip ? Scale(16, k) : 0);
        }

        /// <summary>The empty room kept between two filled backgrounds (group pills, Báº£ng, Lá»›p há»c, a lit or hovered button): 6 px at 100 %.</summary>
        public static int PillGap(double k) { return Math.Max(4, Scale(6, k)); }

        /// <summary>How far a group's pill reaches out past its first and last button.</summary>
        public static int GroupPad(double k) { return Scale(4, k); }

        /// <summary>How far the tint of a lone button (lit, hovered, the yellow Â«Lá»›p há»cÂ») stays inside its box on the left and right.</summary>
        public static int FillInset(double k) { return Math.Max(1, Scale(2, k)); }

        /// <summary>
        /// Where each button of a row starts, from the first one, in whole pixels: 2 px apart at 100 %, more where two
        /// filled backgrounds would otherwise come closer than <see cref="PillGap"/> (a group pill reaches out
        /// <see cref="GroupPad"/>, a lone button's tint stays <see cref="FillInset"/> inside its box). Buttons of one
        /// group share their pill; a divider has no background, so the room it takes counts as gap.
        /// </summary>
        public static List<int> Places(IList<ToolButton> buttons, List<int> widths, double k)
        {
            var xs = new List<int>(widths.Count);
            int spacing = Scale(2, k), gap = PillGap(k), at = 0;
            int? lastRight = null;   // where the last filled background ends
            for (int i = 0; i < widths.Count; i++)
            {
                var b = i < buttons.Count ? buttons[i] : null;
                bool divider = b == null || b.Divider;
                string group = divider ? null : b.Group;
                bool groupStart = group != null && (i == 0 || buttons[i - 1].Group != group);
                bool groupEnd = group != null && (i + 1 >= buttons.Count || buttons[i + 1].Group != group);
                if (!divider && (group == null || groupStart) && lastRight.HasValue)
                {
                    int left = group != null ? -GroupPad(k) : FillInset(k);
                    at = Math.Max(at, lastRight.Value + gap - left);
                }
                xs.Add(at);
                if (!divider && (group == null || groupEnd)) lastRight = at + widths[i] + (group != null ? GroupPad(k) : -FillInset(k));
                at += widths[i] + spacing;
            }
            return xs;
        }

        /// <summary>Width in pixels of the bar (with its grip) holding 'buttons' at 100 % scale, before any shrinking to fit the screen.</summary>
        public static int NaturalWidth(List<ToolButton> buttons, bool labels)
        {
            using (var scratch = new Bitmap(1, 1))
            using (var g = Graphics.FromImage(scratch))
            using (var inline = Fonts.Get("uiSemi", 14))
                return RowWidthAt(buttons, buttons.Select(b => WidthAt(b, 1, labels, g, inline)).ToList(), 1, true);
        }

        /// <summary>Lays the buttons of 'row' left to right inside a tray at (x, y).</summary>
        void Lay(Row row, List<int> widths, int x, int y, bool grip = false)
        {
            row.Tray = new Rectangle(x, y, RowWidth(row, widths, grip), trayH);
            row.Boxes.Clear();
            int at = x + inset + (grip ? gripW : 0);
            var places = Places(row.Buttons, widths, k);
            for (int i = 0; i < widths.Count; i++) row.Boxes.Add(new Rectangle(at + places[i], y + inset, widths[i], btnH));
        }

        /// <summary>Asks for the buttons again and lays everything out (smaller if the screen is narrow).</summary>
        public void Rebuild()
        {
            if (MainButtons == null) return;
            main.Buttons = MainButtons();
            // a row whose button left the bar closes; one whose tool now has its own button moves above it
            if (openChoices != null && Owner(openChoices) == null) openChoices = null;
            choices.Buttons = openChoices != null && ChoiceButtons != null ? ChoiceButtons(openChoices) : new List<ToolButton>();
            if (choices.Buttons.Count == 0) openChoices = null;

            List<int> mainW, choiceW;
            int noticeW = 0;
            using (var scratch = new Bitmap(1, 1))
            using (var g = Graphics.FromImage(scratch))
            {
                k = dpiScale * Settings.ToolbarSizeFactor;
                for (int attempt = 0; ; attempt++)
                {
                    Measure();
                    using (var f = InlineFont()) { mainW = Widths(main, g, f); choiceW = Widths(choices, g, f); }
                    int room = Math.Max(200, work.Width - (int)(24 * dpiScale)), need = RowWidth(main, mainW, true);
                    if (need <= room || attempt == 1) break;
                    k = k * room / need;   // one more pass at the scale that fits
                }
                if (coachText != null) noticeW = (int)Math.Ceiling(CoachWidth(g));
            }

            int W = Math.Max(Math.Max(RowWidth(main, mainW, true), RowWidth(choices, choiceW)), noticeW) + 8;
            int H = 2 * trayH + 2 * rowGap + noticeH + 8;
            if (buf == null || buf.W != W || buf.H != H)
            {
                if (buf != null) buf.Dispose();
                buf = new PixelBuffer(W, H);
            }

            Lay(main, mainW, (W - RowWidth(main, mainW, true)) / 2, H - trayH - 4, true);
            choices.Boxes.Clear();
            choices.Tray = Rectangle.Empty;
            if (choices.Buttons.Count > 0)
            {
                // the choices open above the button they belong to (or the one it sits under: the lesson menu, the board chip)
                string owner = Owner(openChoices);
                int i = main.Buttons.FindIndex(b => b.Id == owner);
                int centre = i >= 0 ? main.Boxes[i].Left + main.Boxes[i].Width / 2 : W / 2;
                int width = RowWidth(choices, choiceW);
                Lay(choices, choiceW, Math.Max(4, Math.Min(W - width - 4, centre - width / 2)), main.Tray.Top - rowGap - trayH);
            }
            if (hover != null && (hover.Index >= hover.Row.Buttons.Count)) hover = null;
            Repaint();
        }

        // ---- painting ----

        static GraphicsPath Rounded(RectangleF r, float radius) { return Draw.Round(r, radius); }

        void PaintTray(Graphics g, Rectangle r)
        {
            float radius = Px(Ui.RadiusLarge);
            // three soft layers of shadow under the tray
            for (int layer = 1; layer <= 3; layer++)
                using (var shade = Rounded(new RectangleF(r.X - layer + 1, r.Y + layer * 1.6f * (float)k, r.Width + 2 * layer - 2, r.Height + layer - 1), radius + layer))
                using (var b = new SolidBrush(Color.FromArgb(32 - 6 * layer, 20, 30, 25))) g.FillPath(b, shade);
            using (var shape = Rounded(r, radius))
            using (var paper = new SolidBrush(Theme.Paper)) g.FillPath(paper, shape);
            using (var outline = Ui.Box(r, radius, true))
            using (var edge = new Pen(Theme.Line, 1f)) g.DrawPath(edge, outline);
        }

        void Repaint()
        {
            if (buf == null) return;
            var g = buf.G;
            g.ResetClip();
            g.CompositingMode = CompositingMode.SourceCopy;
            g.Clear(Color.Transparent);
            g.CompositingMode = CompositingMode.SourceOver;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;   // text sits on the opaque cream tray

            PaintTray(g, main.Tray);
            PaintGrip(g, main.Tray);
            PaintRow(g, main);
            bool tipShown = false;
            if (choices.Buttons.Count > 0)
            {
                PaintTray(g, choices.Tray);
                PaintRow(g, choices);
            }
            tipShown = PaintTip(g);
            if (!tipShown && choices.Buttons.Count == 0 && coachText != null) PaintCoach(g);
            if (active && onScreen) Present();
        }

        /// <summary>Six dots at the left end of the bar: hold and drag to move the bar.</summary>
        void PaintGrip(Graphics g, Rectangle tray)
        {
            float cx = tray.Left + inset + gripW / 2f - Px(1), cy = tray.Top + tray.Height / 2f, d = Math.Max(2.5f, (float)(3.2 * k)), gap = (float)(6 * k);
            using (var b = new SolidBrush(Theme.LineStrong))
                for (int col = 0; col < 2; col++)
                    for (int row = -1; row <= 1; row++)
                        g.FillEllipse(b, cx + (col - 0.5f) * gap - d / 2, cy + row * gap - d / 2, d, d);
        }

        /// <summary>The tinted tray behind the mode tabs and the green chip behind the board buttons.</summary>
        void PaintGroups(Graphics g, Row row)
        {
            for (int i = 0; i < row.Buttons.Count; )
            {
                string group = row.Buttons[i].Group;
                int last = i;
                while (group != null && last + 1 < row.Buttons.Count && row.Buttons[last + 1].Group == group) last++;
                if (group != null)
                    using (var shape = Rounded(Rectangle.FromLTRB(row.Boxes[i].Left - GroupPad(k), row.Boxes[i].Top, row.Boxes[last].Right + GroupPad(k), row.Boxes[last].Bottom), Px(Ui.RadiusMedium)))
                    using (var fill = new SolidBrush(group == "board" ? Theme.Green : ModeTint)) g.FillPath(fill, shape);
                i = last + 1;
            }
        }

        bool Hovering(Row row, int i, bool chevron) { return hover != null && hover.Row == row && hover.Index == i && hover.Chevron == chevron; }

        /// <summary>The bar button a row of choices belongs to: its own, else the nearest parent that is on the bar.</summary>
        string Owner(string choices) { return OwnerIn(choices, main.Buttons, ChoiceParent); }

        /// <summary>
        /// The button of 'bar' a row of choices opens above: its own, else the nearest parent on the bar; null when
        /// neither is there (the bar changed under the open row, e.g. «Thêm» open and the bar switched to Đầy đủ).
        /// </summary>
        public static string OwnerIn(string choices, IList<ToolButton> bar, Func<string, string> parent)
        {
            for (string id = choices; id != null; id = parent == null ? null : parent(id))
                if (bar.Any(b => b.Id == id)) return id;
            return null;
        }

        void PaintRow(Graphics g, Row row)
        {
            PaintGroups(g, row);
            string open = row.IsChoices ? null : Owner(openChoices);
            using (var small = LabelFont())
            using (var inline = InlineFont())
                for (int i = 0; i < row.Buttons.Count; i++)
                {
                    var b = row.Buttons[i];
                    if (b.Divider) PaintDivider(g, row.Boxes[i]);
                    else PaintButton(g, b, row.Boxes[i], Hovering(row, i, false) && !b.Off, Hovering(row, i, true) && !b.Off,
                        !row.IsChoices && openChoices != null && b.Id == open, small, inline);
                }
        }

        void PaintDivider(Graphics g, Rectangle r)
        {
            float x = (float)Math.Floor(r.Left + r.Width / 2f) + 0.5f;
            using (var line = new Pen(Theme.Line, Math.Max(1, Px(1)))) g.DrawLine(line, x, r.Top + Px(12), x, r.Bottom - Px(12));
        }

        void Fill(Graphics g, RectangleF r, float radius, Color c)
        {
            using (var shape = Rounded(r, radius)) using (var b = new SolidBrush(c)) g.FillPath(b, shape);
        }

        /// <summary>The chalk-yellow of an accent button, at rest and under the mouse (or open).</summary>
        static readonly Color AccentSoft = Color.FromArgb(253, 239, 190), AccentHot = Color.FromArgb(250, 226, 142);

        void PaintButton(Graphics g, ToolButton b, Rectangle r, bool hot, bool hotChevron, bool open, Font small, Font inline)
        {
            PaintFace(g, b, r, hot, hotChevron, open, small, inline);
            if (b.Badge != null) PaintBadge(g, b.Badge, r);
        }

        /// <summary>A small green pill with chalk text over the top right corner of a button (the countdown on the class button).</summary>
        void PaintBadge(Graphics g, string text, Rectangle r)
        {
            using (var f = Fonts.Get("uiBold", (float)Math.Max(9, Math.Round(10.5 * k))))
            {
                var size = g.MeasureString(text, f, PointF.Empty, Typo);
                float w = (float)Math.Ceiling(size.Width) + Px(10), h = Px(17);
                var pill = new RectangleF(r.Right - w + Px(4), r.Top - Px(6), w, h);
                Fill(g, pill, h / 2f, Theme.Green);
                using (var chalk = new SolidBrush(Theme.Chalk))
                    g.DrawString(text, f, chalk, pill.X + Px(5), (float)Math.Round(pill.Y + (h - size.Height) / 2f), Typo);
            }
        }

        /// <summary>Where the parts of one button go, in whole pixels (see <see cref="Arrange"/>).</summary>
        public struct FaceParts
        {
            /// <summary>The icon's square (empty for the text-only buttons).</summary>
            public Rectangle Icon;
            /// <summary>The label's box: its measured width and one line high; empty when no label shows.</summary>
            public Rectangle Label;
            /// <summary>The ⌄ part (empty when not split) and the middle of the ⌄ mark, level with the icon's middle.</summary>
            public Rectangle Chevron;
            public Point ChevronMid;
            /// <summary>The label is wider than the button: drawn into the whole Label box, shortened with "…".</summary>
            public bool LabelCut;
        }

        /// <summary>The icon square of a button under (or without) a label at scale k: an even size, so 2 px strokes stay crisp.</summary>
        public static int IconBox(ToolButton b, double k)
        {
            if (b.Inline) return Scale(22, k);
            bool swatch = (b.Icon ?? "").StartsWith("swatch:");
            return 2 * (int)Math.Round((b.IconOnly ? 12 : swatch ? 15 : 13) * k);
        }

        /// <summary>The ⌄ mark's half width: 12 px wide and 6 px high at 100 %.</summary>
        public static int ChevronHalf(double k) { return Math.Max(5, Scale(6, k)); }

        /// <summary>
        /// Lays out one button in 'r' as in the approved design: icon over label in one centred column, every label of
        /// a row on the same line (the usual icon and label together sit in the middle; a bigger icon grows upwards from
        /// the same gap), the ⌄ level with the middle of the icon, and the label inside the button with some room on
        /// both sides. Inline buttons (mode tabs, board chip): icon then label, both in the middle. All in whole pixels.
        /// 'labelW' and 'lineH' are the measured label width and the label font's line height, in pixels.
        /// </summary>
        public static FaceParts Arrange(ToolButton b, Rectangle r, double k, bool labels, int labelW, int lineH)
        {
            var p = new FaceParts();
            int chevW = b.Split ? ChevronAt(b, k) : 0;
            // «Lớp học»: both parts inside the yellow tint, which stays FillInset clear of the box on each side
            int edge = InSection(b) && b.Group == null ? FillInset(k) : 0;
            p.Chevron = b.Split ? new Rectangle(r.Right - edge - chevW, r.Y, chevW, r.Height) : Rectangle.Empty;
            var face = new Rectangle(r.X + edge, r.Y, r.Width - chevW - 2 * edge, r.Height);
            int pad = Math.Max(2, Scale(3, k));

            if (b.Inline)
            {
                int size = IconBox(b, k);
                p.Icon = new Rectangle(r.X + Scale(12, k), r.Y + (r.Height - size) / 2, size, size);
                int x = p.Icon.Right + Scale(8, k);
                p.Label = new Rectangle(x, r.Y + (r.Height - lineH) / 2, Math.Max(0, Math.Min(labelW, face.Right - x)), lineH);
                p.LabelCut = labelW > face.Right - x;
            }
            else if (b.Icon == "page" || b.TextOnly)
            {
                int w = Math.Min(labelW, r.Width - 2 * pad);
                p.Label = new Rectangle(r.X + (r.Width - w) / 2, r.Y + (r.Height - lineH) / 2, w, lineH);
                p.LabelCut = labelW > r.Width - 2 * pad;
            }
            else
            {
                int box = IconBox(b, k);
                bool label = labels && b.Label != null && !b.IconOnly;
                int column = face.X + face.Width / 2;
                if (label && b.Split && !InSection(b) && (column - labelW / 2 < r.X + pad || column - labelW / 2 + labelW > r.Right - pad))
                {
                    // a label too wide to sit under an icon left of the ⌄ (Lớp học, Dạ quang): the column moves to the middle
                    // of the whole button when the icon still clears the ⌄ mark, so the label keeps equal room on both sides
                    int whole = r.X + r.Width / 2, mark = p.Chevron.X + p.Chevron.Width / 2 - ChevronReach(k);
                    if (whole + box / 2 + ChevronGap(k) <= mark) column = whole;
                }
                int left = column - box / 2;
                if (!label) p.Icon = new Rectangle(left, r.Y + (r.Height - box) / 2, box, box);
                else
                {
                    int usual = IconBox(new ToolButton(), k), gap = Scale(2, k);
                    int labelTop = r.Y + (r.Height - (usual + gap + lineH)) / 2 + usual + gap;
                    p.Icon = new Rectangle(left, Math.Max(r.Y, labelTop - gap - box), box, box);
                    int x = column - labelW / 2, spill = Scale(2, k);   // spill: the gap to the next button, for the smallest bar size
                    if (labelW > r.Width + 2 * spill) { p.Label = new Rectangle(r.X - spill, labelTop, r.Width + 2 * spill, lineH); p.LabelCut = true; }
                    else
                    {
                        // under the icon; when that would leave the button, in the middle of it (equal room on both sides)
                        if (x < r.X + pad || x + labelW > r.Right - pad) x = r.X + (r.Width - labelW) / 2;
                        p.Label = new Rectangle(x, labelTop, labelW, lineH);
                    }
                }
            }
            if (b.Split)
            {
                // every ⌄ in the middle of the button's whole height, like «Bảng» (YC-030)
                int mid = r.Y + r.Height / 2;
                p.ChevronMid = new Point(p.Chevron.X + p.Chevron.Width / 2, mid);
            }
            return p;
        }

        /// <summary>One line of the label font in whole pixels (Be Vietnam Pro: 1.265 em).</summary>
        public static int LineHeight(Font f)
        {
            var fam = f.FontFamily;
            return (int)Math.Ceiling(f.Size * fam.GetLineSpacing(f.Style) / (double)fam.GetEmHeight(f.Style) - 0.01);
        }

        static int TextWidth(Graphics g, string s, Font f) { return string.IsNullOrEmpty(s) ? 0 : (int)Math.Ceiling(g.MeasureString(s, f, PointF.Empty, Typo).Width); }

        /// <summary>The label at the whole-pixel spot from <see cref="Arrange"/>, shortened with "…" only when it cannot fit.</summary>
        static void DrawLabel(Graphics g, string s, Font f, Color ink, FaceParts p)
        {
            if (string.IsNullOrEmpty(s) || p.Label.IsEmpty) return;
            using (var text = new SolidBrush(ink))
            {
                if (!p.LabelCut) { g.DrawString(s, f, text, p.Label.X, p.Label.Y, Typo); return; }
                using (var cut = new StringFormat(Typo) { Alignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
                {
                    cut.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip;   // never cut the marks under ụ ạ ợ (YC-036)
                    g.DrawString(s, f, text, new RectangleF(p.Label.X, p.Label.Y, p.Label.Width, p.Label.Height + 2), cut);
                }
            }
        }

        void PaintFace(Graphics g, ToolButton b, Rectangle r, bool hot, bool hotChevron, bool open, Font small, Font inline)
        {
            bool chip = b.Group == "board";
            bool textOnly = b.Icon == "page" || b.TextOnly;
            Font font = b.Inline ? inline : small;
            Font bold = textOnly ? Fonts.Get("uiBold", (float)Math.Round(15 * k)) : null;
            try
            {
                if (bold != null) font = bold;
                bool label = b.Inline || textOnly || (Labels && b.Label != null && !b.IconOnly);
                var p = Arrange(b, r, k, Labels, label ? TextWidth(g, b.Label, font) : 0, LineHeight(font));
                var chevron = p.Chevron;
                var face = b.Split ? new Rectangle(r.X, r.Y, r.Width - chevron.Width, r.Height) : r;
                // the ⌄ part as its own target: a pill level with the icon (true split buttons only; a menu button is one target)
                // a lone button's tint keeps clear of its neighbours (see Places); inside a group the pill already sets it apart
                var tint = b.Group == null ? Rectangle.Inflate(r, -FillInset(k), 0) : r;
                var chevronPill = b.Split ? new Rectangle(chevron.X + Px(1), p.ChevronMid.Y - Px(14), chevron.Width - Px(2), Px(28)) : Rectangle.Empty;

                // background: mode tab = green pill; board chip = white wash per part; tool = soft green tint and a bar underneath
                if (b.Accent)
                {
                    Fill(g, tint, Px(Ui.RadiusSmall), hot || hotChevron || open || b.On ? AccentHot : AccentSoft);
                    using (var shape = Rounded(new RectangleF(tint.X + 0.5f, tint.Y + 0.5f, tint.Width - 1, tint.Height - 1), Px(Ui.RadiusSmall)))
                    using (var edge = new Pen(Theme.Yellow, Math.Max(1, Px(1.2)))) g.DrawPath(edge, shape);
                }
                else if (chip)
                {
                    if (hot) Fill(g, Rectangle.Inflate(face, 0, -Px(6)), Px(8), Color.FromArgb(34, 255, 255, 255));
                    if (b.Split && (hotChevron || open)) Fill(g, Rectangle.Inflate(chevron, -Px(2), -Px(6)), Px(8), Color.FromArgb(open ? 60 : 44, 255, 255, 255));
                }
                else if (b.Inline)
                {
                    if (b.On || hot) Fill(g, Rectangle.Inflate(r, 0, -Px(6)), Px(Ui.RadiusSmall), b.On ? Theme.Green : Theme.Hover);
                    if (b.Split && !b.OpensMenu && hotChevron) Fill(g, chevronPill, Px(6), Color.FromArgb(b.On ? 60 : 40, b.On ? Color.White : Theme.Green));
                }
                else
                {
                    if (b.On || hot || hotChevron || open) Fill(g, b.Group == null ? tint : r, Px(Ui.RadiusSmall), b.On ? Theme.GreenSoft : Theme.Hover);
                    if (b.On)
                    {
                        // the bar under a lit tool, in the middle of its face; at least as wide as the icon's middle on the narrow
                        // icon-only buttons («Kéo trang»), where the usual 14 px margins left a dot
                        int bar = Math.Max(face.Width - Px(28), Math.Min(face.Width - Px(8), Px(14)));
                        Fill(g, new RectangleF(face.X + (face.Width - bar) / 2, r.Bottom - Px(4), bar, Px(3)), Px(1.5), Theme.Green);
                    }
                    if (b.Split && !b.OpensMenu && hotChevron) Fill(g, chevronPill, Px(6), Color.FromArgb(46, Theme.Green));
                }

                Color ink = b.Accent ? Theme.Ink : chip || (b.Inline && b.On) ? Theme.Chalk : b.On ? Theme.Green : Theme.Text;
                if (b.Off) ink = chip ? Color.FromArgb(110, Theme.Chalk) : Color.FromArgb(172, 165, 150);

                if (b.Split)
                {
                    if ((!b.Inline || chip) && (!b.OpensMenu || InSection(b)))
                        using (var line = new Pen(chip ? Color.FromArgb(90, 255, 255, 255) : b.Accent ? Theme.Yellow : b.On ? Color.FromArgb(110, Theme.Green) : Color.FromArgb(80, Theme.Text), 1))
                        {
                            float x = chevron.Left + 0.5f - (g.PixelOffsetMode == PixelOffsetMode.Half ? 0 : 0.5f);
                            int reach = chip || InSection(b) ? Px(14) : Px(10);
                            g.DrawLine(line, x, p.ChevronMid.Y - reach, x, p.ChevronMid.Y + reach);
                        }
                    PaintChevron(g, p.ChevronMid, ink, open);
                }

                if (!p.Icon.IsEmpty && !textOnly) ToolIcons.Draw(g, b.Icon ?? b.Id, p.Icon, ink, chip || (b.Inline && b.On));
                if (label) DrawLabel(g, b.Label, font, ink, p);
            }
            finally { if (bold != null) bold.Dispose(); }
        }

        /// <summary>The ⌄ mark (^ while its row is open): full ink, 10 px wide and 2 px thick at 100 %, its middle at 'mid'.</summary>
        void PaintChevron(Graphics g, Point mid, Color c, bool up)
        {
            float s = ChevronHalf(k), h = s / 2f, d = up ? -1 : 1;
            float x = mid.X, y = mid.Y;
            using (var pen = Geo.RoundPen(c, ChevronStroke(k)))
                g.DrawLines(pen, new[] { new PointF(x - s, y - d * h), new PointF(x, y + d * h), new PointF(x + s, y - d * h) });
        }

        // ---- notices: a button's name while hovering, a tip after switching tools; both fade by themselves ----

        string TipText(Spot s)
        {
            if (s == null || s.Row.IsChoices != (openChoices != null)) return null;   // bar names only while no choices are open
            var b = s.Button;
            if (s.Chevron && b.Split && !b.OpensMenu) return "Thêm lựa chọn";
            string text = b.Tip ?? (b.IconOnly || !Labels ? b.Label : null);   // without labels every button names itself
            return string.IsNullOrEmpty(text) ? null : text;
        }

        static float Width(Graphics g, string s, Font f) { return g.MeasureString(s, f, PointF.Empty, Typo).Width; }

        bool PaintTip(Graphics g)
        {
            if (tipFor == null || !tipFor.Same(hover) || tip.Alpha <= 0.01f) return false;
            string text = TipText(tipFor);
            if (text == null) return false;
            var keep = g.TextRenderingHint;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;   // no ClearType fringes on a see-through bubble
            using (var f = NoticeFont(true))
            {
                var size = g.MeasureString(text, f, PointF.Empty, Typo);
                int w = (int)Math.Ceiling(size.Width) + Px(22), h = Px(30);
                var anchor = tipFor.Box;
                int x = Math.Max(2, Math.Min(buf.W - w - 2, anchor.Left + anchor.Width / 2 - w / 2));
                var bubble = new Rectangle(x, Math.Max(0, tipFor.Row.Tray.Top - Px(8) - h), w, h);
                Fill(g, bubble, h / 2f, Color.FromArgb((int)(200 * tip.Alpha), Theme.Ink));
                using (var white = new SolidBrush(Color.FromArgb((int)(255 * tip.Alpha), Color.White)))
                {
                    g.PixelOffsetMode = PixelOffsetMode.None;   // grey anti-aliased text on whole pixels: with Half it lands between two rows
                    g.DrawString(text, f, white, bubble.X + Px(11), (float)Math.Round(bubble.Y + (h - size.Height) / 2f), Typo);
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                }
            }
            g.TextRenderingHint = keep;
            return true;
        }

        float CoachWidth(Graphics g)
        {
            using (var bold = NoticeFont(true))
            using (var plain = NoticeFont(false))
                return coachText.Sum(p => Width(g, p[0] + " ", bold) + Width(g, p[1], plain)) + Px(26) * (coachText.Length - 1) + Px(36);
        }

        void PaintCoach(Graphics g)
        {
            if (coach.Alpha <= 0.01f) return;
            var keep = g.TextRenderingHint;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            int a = (int)(255 * coach.Alpha), h = Px(32);
            using (var bold = NoticeFont(true))
            using (var plain = NoticeFont(false))
            using (var yellow = new SolidBrush(Color.FromArgb(a, Theme.Yellow)))
            using (var white = new SolidBrush(Color.FromArgb(a, Color.White)))
            using (var dot = new SolidBrush(Color.FromArgb(a / 2, Color.White)))
            {
                float w = CoachWidth(g);
                var pill = new Rectangle((int)Math.Round((buf.W - w) / 2f), main.Tray.Top - Px(8) - h, (int)Math.Ceiling(w), h);
                Fill(g, pill, h / 2f, Color.FromArgb((int)(190 * coach.Alpha), Theme.Ink));
                g.PixelOffsetMode = PixelOffsetMode.None;   // grey anti-aliased text on whole pixels: with Half it lands between two rows
                float x = pill.Left + Px(18), y = (float)Math.Round(pill.Top + (h - bold.GetHeight(g)) / 2f);
                for (int i = 0; i < coachText.Length; i++)
                {
                    if (i > 0) { g.DrawString("·", plain, dot, x + Px(10), y, Typo); x += Px(26); }
                    string lead = coachText[i][0] + " ";
                    g.DrawString(lead, bold, yellow, x, y, Typo); x += Width(g, lead, bold);
                    g.DrawString(coachText[i][1], plain, white, x, y, Typo); x += Width(g, coachText[i][1], plain);
                }
            }
            g.TextRenderingHint = keep;
            g.PixelOffsetMode = PixelOffsetMode.Half;
        }

        // ---- input ----

        Spot Find(int x, int y)
        {
            foreach (var row in new[] { choices, main })
                for (int i = 0; i < row.Boxes.Count; i++)
                {
                    var r = row.Boxes[i];
                    if (row.Buttons[i].Divider || !r.Contains(x, y)) continue;
                    var b = row.Buttons[i];
                    return new Spot { Row = row, Index = i, Chevron = b.Split && x >= r.Right - ChevronW(b) };
                }
            return null;
        }

        int lastGripTick;
        Point lastGrip;
        bool gripPending;

        /// <summary>A click (no drag) on the grip: the second one in a double-click time collapses or expands the bar.</summary>
        void GripClick(int x, int y)
        {
            if (!BarPlace.OnGrip(main.Tray, inset + gripW + Px(4), x, y)) { gripPending = false; return; }
            int now = Environment.TickCount;
            var here = new Point(x, y);
            if (gripPending && BarPlace.DoubleClick(lastGripTick, lastGrip, now, here, System.Windows.Forms.SystemInformation.DoubleClickTime, System.Windows.Forms.SystemInformation.DoubleClickSize))
            {
                gripPending = false;
                if (Pressed != null) Pressed(BarLayout.GripPress(main.Buttons));
                Rebuild();
                return;
            }
            gripPending = true;
            lastGripTick = now;
            lastGrip = here;
        }

        /// <summary>Where a button of the bar or of the open row is on the screen (empty if it is not showing).</summary>
        public Rectangle ScreenBoxOf(string id)
        {
            if (buf == null) return Rectangle.Empty;
            foreach (var row in new[] { choices, main })
                for (int i = 0; i < row.Buttons.Count && i < row.Boxes.Count; i++)
                    if (row.Buttons[i].Id == id) { var r = row.Boxes[i]; return new Rectangle(Left + r.X, Top + r.Y, r.Width, r.Height); }
            return Rectangle.Empty;
        }

        void Click(int x, int y)
        {
            gripPending = false;
            var s = Find(x, y);
            if (s == null) return;
            var b = s.Button;
            if (b.Off || b.Icon == "page") return;
            if (s.Row.IsChoices) openChoices = null;   // picking a choice closes the row
            if (Pressed != null) Pressed(s.Chevron || b.OpensMenu ? "more:" + b.Id : b.Id);
            Rebuild();
        }

        /// <summary>Follows the mouse (screen coordinates) for hover highlights and name tips.</summary>
        public void Hover(int screenX, int screenY)
        {
            if (buf == null) return;
            var s = active && Revealed ? Find(screenX - Left, screenY - Top) : null;
            if (s == null ? hover == null : s.Same(hover)) return;
            hover = s;
            // a button newly under the mouse shows its name once; resting there does not repeat it
            if (TipText(s) != null) { tipFor = s; tip.Start(); }
            else { tipFor = null; tip.Stop(); }
            Repaint();
        }

        // ---- showing and fading ----

        /// <summary>Shows the bar fully, or (not shown) fades it to dimTo: 0 hides it, a little keeps it faintly in view while drawing.</summary>
        public void Reveal(bool show, double dimTo = 0)
        {
            wantOpacity = show ? 1 : Math.Max(0, Math.Min(0.8, dimTo));
            if (!show && openChoices != null) { openChoices = null; Rebuild(); }
        }

        public void Show() { active = true; opacity = 0; wantOpacity = 1; Rebuild(); }

        public void Hide()
        {
            active = false;
            dragging = false;
            openChoices = null;
            opacity = wantOpacity = 0;
            glass.Hide();
            onScreen = false;
        }

        /// <summary>Advances the fade and the notices; true while something is still changing.</summary>
        public bool Animate(double dt)
        {
            if (!active || buf == null) return false;
            double was = opacity, step = dt / 0.16;
            opacity = opacity < wantOpacity ? Math.Min(wantOpacity, opacity + step) : Math.Max(wantOpacity, opacity - step);
            if (opacity <= 0.001)
            {
                if (onScreen) { glass.Hide(); onScreen = false; }
                return false;
            }
            if (!onScreen) { Present(); glass.Show(); onScreen = true; }
            bool notices = false;
            if (tip.Running) { if (tip.Advance(dt)) Repaint(); notices |= tip.Running; }
            if (coach.Running)
            {
                if (coach.Advance(dt)) Repaint();
                if (!coach.Running) { coachText = null; Rebuild(); }
                notices |= coach.Running;
            }
            if (opacity != was) Present();
            return opacity != wantOpacity || notices;
        }

        /// <summary>Sends the picture to the window; the fade uses the layered window's overall opacity, so nothing is redrawn.</summary>
        void Present()
        {
            if (buf == null || !active) return;
            buf.G.Flush(FlushIntention.Sync);
            Win32.GdiFlush();
            var at = new POINT(Left, Top);
            var size = new SIZE(buf.W, buf.H);
            var origin = new POINT(0, 0);
            var blend = new BLENDFUNCTION { SourceConstantAlpha = (byte)Math.Round(opacity * 255), AlphaFormat = 1 };
            Win32.UpdateLayeredWindow(glass.Handle, IntPtr.Zero, ref at, ref size, buf.Hdc, ref origin, 0, ref blend, Win32.LayeredAlpha);
        }

        public void Raise() { if (onScreen) glass.Raise(); }

        /// <summary>
        /// Self-test: the bar (and the row 'open', or none) drawn at 'scale' for a monitor of 1920 × 1080 points,
        /// straight from the buffer into a new bitmap. Nothing is put on the screen and the desktop is not captured.
        /// </summary>
        public Bitmap Picture(double scale, string open, string hoverId = null, bool hoverChevron = false)
        {
            int w = (int)Math.Round(1920 * scale), h = (int)Math.Round(1080 * scale);
            Use(new ScreenInfo { Bounds = new RECT(0, 0, w, h), Work = new RECT(0, 0, w, h - (int)Math.Round(48 * scale)), Scale = scale });
            hover = null;
            tipFor = null;
            openChoices = open;
            Rebuild();
            if (hoverId != null)   // the mouse resting on a button (or its ⌄ part), without its name tip
                foreach (var row in new[] { choices, main })
                {
                    int i = row.Buttons.FindIndex(b => b.Id == hoverId);
                    if (i >= 0) { hover = new Spot { Row = row, Index = i, Chevron = hoverChevron }; Repaint(); break; }
                }
            var all = Visible;
            var crop = Rectangle.Intersect(Rectangle.Inflate(all, Px(8), Px(8)), new Rectangle(0, 0, buf.W, buf.H));
            var bmp = new Bitmap(crop.Width, crop.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.FromArgb(58, 64, 72));   // a plain dark desktop behind the see-through edges
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;   // copied pixel for pixel
                g.DrawImage(buf.Bmp, new Rectangle(0, 0, crop.Width, crop.Height), crop, GraphicsUnit.Pixel);
            }
            return bmp;
        }
    }

    /// <summary>
    /// Which monitor the toolbar sits on and where, as plain arithmetic (testable without windows). Monitors are known
    /// by their area in desktop pixels; a monitor left of or above the main one has negative coordinates.
    /// </summary>
    public static class BarPlace
    {
        static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;

        /// <summary>A monitor's area as text for the settings: "left,top,right,bottom".</summary>
        public static string Key(RECT r) { return string.Format(Inv, "{0},{1},{2},{3}", r.Left, r.Top, r.Right, r.Bottom); }

        public static bool TryParse(string key, out RECT r)
        {
            r = new RECT();
            if (string.IsNullOrEmpty(key)) return false;
            var parts = key.Split(',');
            if (parts.Length != 4) return false;
            var n = new int[4];
            for (int i = 0; i < 4; i++)
                if (!int.TryParse(parts[i].Trim(), System.Globalization.NumberStyles.Integer, Inv, out n[i])) return false;
            if (n[2] <= n[0] || n[3] <= n[1]) return false;
            r = new RECT(n[0], n[1], n[2], n[3]);
            return true;
        }

        static int CenterX(RECT r) { return r.Left + r.Width / 2; }
        static int CenterY(RECT r) { return r.Top + r.Height / 2; }

        /// <summary>
        /// The monitor now covering the middle of a remembered monitor area (the same monitor, maybe at another
        /// resolution); when none does (unplugged), the main monitor, the one at (0, 0).
        /// 'at' answers like MonitorFromPoint with "nearest" (<see cref="Win32.ScreenAt"/>).
        /// </summary>
        public static ScreenInfo Find(RECT remembered, Func<int, int, ScreenInfo> at)
        {
            int x = CenterX(remembered), y = CenterY(remembered);
            var s = at(x, y);
            return s.Bounds.Contains(x, y) ? s : at(0, 0);
        }

        /// <summary>Whether a place saved with this monitor key belongs on this monitor. No key (older settings): yes.</summary>
        public static bool SavedOn(string key, RECT bounds)
        {
            RECT saved;
            if (!TryParse(key, out saved)) return true;
            return bounds.Contains(CenterX(saved), CenterY(saved));
        }

        public static bool Same(ScreenInfo a, ScreenInfo b)
        {
            return a.Bounds.SameAs(b.Bounds) && a.Work.SameAs(b.Work) && Math.Abs(a.Scale - b.Scale) < 0.01;
        }

        /// <summary>
        /// Where a dragged bar is held: a pinned bar (one per monitor) inside the work area of its own monitor, the
        /// single bar inside the monitor under the mouse (so it can cross to another monitor with the mouse).
        /// </summary>
        public static RECT DragArea(bool pinned, ScreenInfo own, ScreenInfo underMouse) { return pinned ? own.Work : underMouse.Work; }

        /// <summary>
        /// Where the typing panel of 'size' goes inside the work area 'work' of the monitor typed on: at the place kept
        /// as fractions of it (fx, fy ≥ 0), else beside the bar of that monitor ('gap' away), on the other half when it
        /// would cover the line being written ('edge' from the screen edge). Always wholly inside 'work'.
        /// </summary>
        public static Point TypingPanel(RECT work, Size size, double fx, double fy, int toolbarTop, int toolbarBottom, int caretTop, int caretBottom, int gap, int edge)
        {
            int x, y, w = size.Width, h = size.Height;
            if (fx >= 0 && fy >= 0)
            {
                x = work.Left + (int)Math.Round(fx * work.Width);
                y = work.Top + (int)Math.Round(fy * work.Height);
            }
            else
            {
                int middle = work.Top + work.Height / 2;
                x = work.Left + Math.Max(0, (work.Width - w) / 2);
                y = toolbarTop > middle ? toolbarTop - h - gap : toolbarBottom + gap;
                if (caretBottom > y && caretTop < y + h)
                    y = y + h / 2 > middle ? work.Top + edge : work.Bottom - h - edge;
            }
            x = Math.Max(work.Left, Math.Min(x, work.Right - w));
            y = Math.Max(work.Top, Math.Min(y, work.Bottom - h));
            return new Point(x, y);
        }

        /// <summary>
        /// The typing panel's top after its height changes (the «Ký hiệu toán» row shown or hidden, YC-055): a panel
        /// just above the toolbar band [barTop, barBottom), or one that would grow onto it, keeps its bottom ('gap' clear
        /// of the bar), growing upwards; any other keeps its top. Always inside the work area when one is given (workBottom > workTop).
        /// </summary>
        public static int Regrow(int oldTop, int oldBottom, int height, int workTop, int workBottom, int barTop, int barBottom, int gap)
        {
            int top = oldTop;
            bool above = barBottom > barTop && oldTop < barTop;
            bool snug = oldBottom <= barTop + gap && oldBottom >= barTop - gap - 2;   // it sits just above the bar
            bool runsOn = oldTop + height > barTop - gap;                              // growing down would reach the bar
            if (above && (snug || runsOn)) top = Math.Min(oldBottom, barTop - gap) - height;
            if (workBottom > workTop) top = Math.Max(workTop, Math.Min(top, workBottom - height));
            return top;
        }

        /// <summary>A position that keeps the part [partLo, partHi) of the bar 4 px inside [lo, hi).</summary>
        public static int Clamp(int pos, int lo, int hi, int partLo, int partHi)
        {
            pos = Math.Min(pos, hi - partHi - 4);
            return Math.Max(pos, lo - partLo + 4);
        }

        /// <summary>The bar's edge after it is redrawn at another size (k) under the mouse, so the grip stays under the mouse.</summary>
        public static int Regrip(int mouse, int edge, double oldK, double newK)
        {
            if (oldK <= 0) return edge;
            return mouse - (int)Math.Round((mouse - edge) * newK / oldK);
        }

        /// <summary>Whether (x, y) is on the grip: the left end of the bar's tray, 'width' pixels wide.</summary>
        public static bool OnGrip(Rectangle tray, int width, int x, int y)
        {
            return tray.Contains(x, y) && x < tray.Left + width;
        }

        /// <summary>Two clicks make a double-click: the second within 'time' ms of the first and inside the 'size' box around it.</summary>
        public static bool DoubleClick(int firstTick, Point first, int secondTick, Point second, int time, Size size)
        {
            int dt = unchecked(secondTick - firstTick);   // TickCount wraps after 49 days
            return dt >= 0 && dt <= time && Math.Abs(second.X - first.X) <= size.Width / 2 && Math.Abs(second.Y - first.Y) <= size.Height / 2;
        }

        /// <summary>A shift in pixels as a fraction of the work area (what the settings keep).</summary>
        public static double Ratio(int shift, int size) { return size > 0 ? Math.Max(-1, Math.Min(1, shift / (double)size)) : 0; }

        /// <summary>
        /// What MonitorFromPoint(nearest) gives for a list of monitors: the one containing the point, else the closest.
        /// Used by the tests in place of Windows.
        /// </summary>
        public static ScreenInfo Nearest(IList<ScreenInfo> screens, int x, int y)
        {
            ScreenInfo best = screens[0];
            long bestD = long.MaxValue;
            foreach (var s in screens)
            {
                long dx = x < s.Bounds.Left ? s.Bounds.Left - x : x >= s.Bounds.Right ? x - s.Bounds.Right + 1 : 0;
                long dy = y < s.Bounds.Top ? s.Bounds.Top - y : y >= s.Bounds.Bottom ? y - s.Bounds.Bottom + 1 : 0;
                long d = dx * dx + dy * dy;
                if (d < bestD) { bestD = d; best = s; }
            }
            return best;
        }
    }
}
