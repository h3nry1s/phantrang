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
        /// <summary>A bigger icon (the class activities).</summary>
        public bool Big;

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
        int btnH, spacing, inset, trayH, rowGap, noticeH, gripW;   // widths: WidthAt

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

        /// <summary>The saved place if it was saved on this monitor (or before monitors were remembered), else the usual place.</summary>
        void LoadShift()
        {
            bool mine = BarPlace.SavedOn(Settings.ToolbarScreen, monitor.Bounds);
            shiftX = mine ? (int)Math.Round(Settings.ToolbarShiftX * work.Width) : 0;
            shiftY = mine ? (int)Math.Round(Settings.ToolbarShiftY * work.Height) : 0;
            shiftLoaded = true;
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
            var under = Win32.ScreenAt(p.X, p.Y).Work;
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
            var target = Win32.ScreenAt(p.X, p.Y);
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
            Settings.ToolbarScreen = BarPlace.Key(monitor.Bounds);
            Settings.ToolbarShiftX = BarPlace.Ratio(shiftX, work.Width);
            Settings.ToolbarShiftY = Math.Min(0, BarPlace.Ratio(shiftY, work.Height));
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
            if (dragging) return;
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
            spacing = Px(2);
            inset = Px(8);
            rowGap = Px(10);
            noticeH = Px(34);
            gripW = Px(16);
            trayH = btnH + 2 * inset;
        }

        Font LabelFont() { return Fonts.Get("uiSemi", (float)Math.Max(11, Math.Round(12 * k))); }
        Font InlineFont() { return Fonts.Get("uiSemi", (float)Math.Round(14 * k)); }
        Font NoticeFont(bool bold) { return Fonts.Get(bold ? "uiSemi" : "ui", (float)Math.Round(13 * k)); }

        /// <summary>The ⌄ part; on the board chip it is wider, so it reads as its own button.</summary>
        int ChevronW(ToolButton b) { return ChevronAt(b, k); }
        static int ChevronAt(ToolButton b, double k) { return Scale(b.Group == "board" ? 34 : 18, k); }

        static int Scale(double v, double k) { return (int)Math.Round(v * k); }

        int WidthOf(ToolButton b, Graphics measure, Font inline) { return WidthAt(b, k, Labels, measure, inline); }

        /// <summary>A button's width at scale k (the sizes of <see cref="Measure"/>).</summary>
        static int WidthAt(ToolButton b, double k, bool labels, Graphics measure, Font inline)
        {
            if (b.Divider) return Scale(13, k);
            if (b.Width > 0) return Scale(b.Width, k);
            int extra = b.Split ? ChevronAt(b, k) : 0;
            if (b.Inline)
            {
                float text = measure.MeasureString(b.Label ?? "", inline, PointF.Empty, StringFormat.GenericTypographic).Width;
                return (int)Math.Ceiling(Scale(12, k) + Scale(22, k) + Scale(8, k) + text + Scale(14, k)) + extra;
            }
            return b.IconOnly ? Scale(44, k) : Scale(labels ? 64 : 46, k) + extra;
        }

        List<int> Widths(Row row, Graphics measure, Font inline) { return row.Buttons.Select(b => WidthOf(b, measure, inline)).ToList(); }

        int RowWidth(List<int> widths, bool grip = false) { return RowWidthAt(widths, k, grip); }

        static int RowWidthAt(List<int> widths, double k, bool grip)
        {
            return widths.Count == 0 ? 0 : 2 * Scale(8, k) + widths.Sum() + Scale(2, k) * (widths.Count - 1) + (grip ? Scale(16, k) : 0);
        }

        /// <summary>Width in pixels of the bar (with its grip) holding 'buttons' at 100 % scale, before any shrinking to fit the screen.</summary>
        public static int NaturalWidth(List<ToolButton> buttons, bool labels)
        {
            using (var scratch = new Bitmap(1, 1))
            using (var g = Graphics.FromImage(scratch))
            using (var inline = Fonts.Get("uiSemi", 14))
                return RowWidthAt(buttons.Select(b => WidthAt(b, 1, labels, g, inline)).ToList(), 1, true);
        }

        /// <summary>Lays the buttons of 'row' left to right inside a tray at (x, y).</summary>
        void Lay(Row row, List<int> widths, int x, int y, bool grip = false)
        {
            row.Tray = new Rectangle(x, y, RowWidth(widths, grip), trayH);
            row.Boxes.Clear();
            int at = x + inset + (grip ? gripW : 0);
            foreach (int w in widths) { row.Boxes.Add(new Rectangle(at, y + inset, w, btnH)); at += w + spacing; }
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
                    int room = Math.Max(200, work.Width - (int)(24 * dpiScale)), need = RowWidth(mainW, true);
                    if (need <= room || attempt == 1) break;
                    k = k * room / need;   // one more pass at the scale that fits
                }
                if (coachText != null) noticeW = (int)Math.Ceiling(CoachWidth(g));
            }

            int W = Math.Max(Math.Max(RowWidth(mainW, true), RowWidth(choiceW)), noticeW) + 8;
            int H = 2 * trayH + 2 * rowGap + noticeH + 8;
            if (buf == null || buf.W != W || buf.H != H)
            {
                if (buf != null) buf.Dispose();
                buf = new PixelBuffer(W, H);
            }

            Lay(main, mainW, (W - RowWidth(mainW, true)) / 2, H - trayH - 4, true);
            choices.Boxes.Clear();
            choices.Tray = Rectangle.Empty;
            if (choices.Buttons.Count > 0)
            {
                // the choices open above the button they belong to (or the one it sits under: the lesson menu, the board chip)
                string owner = Owner(openChoices);
                int i = main.Buttons.FindIndex(b => b.Id == owner);
                int centre = i >= 0 ? main.Boxes[i].Left + main.Boxes[i].Width / 2 : W / 2;
                int width = RowWidth(choiceW);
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
                    using (var shape = Rounded(Rectangle.FromLTRB(row.Boxes[i].Left - Px(4), row.Boxes[i].Top, row.Boxes[last].Right + Px(4), row.Boxes[last].Bottom), Px(Ui.RadiusMedium)))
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

        void PaintFace(Graphics g, ToolButton b, Rectangle r, bool hot, bool hotChevron, bool open, Font small, Font inline)
        {
            bool chip = b.Group == "board";
            var chevron = b.Split ? new Rectangle(r.Right - ChevronW(b), r.Y, ChevronW(b), r.Height) : Rectangle.Empty;
            var face = b.Split ? new Rectangle(r.X, r.Y, r.Width - chevron.Width, r.Height) : r;

            // background: mode tab = green pill; board chip = white wash per part; tool = soft green tint and a bar underneath
            if (b.Accent)
            {
                Fill(g, r, Px(Ui.RadiusSmall), hot || hotChevron || open || b.On ? AccentHot : AccentSoft);
                using (var shape = Rounded(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), Px(Ui.RadiusSmall)))
                using (var edge = new Pen(Theme.Yellow, Math.Max(1, Px(1.2)))) g.DrawPath(edge, shape);
            }
            else if (chip)
            {
                if (hot) Fill(g, Rectangle.Inflate(face, 0, -Px(6)), Px(8), Color.FromArgb(34, 255, 255, 255));
                if (b.Split && (hotChevron || open)) Fill(g, Rectangle.Inflate(chevron, -Px(2), -Px(6)), Px(8), Color.FromArgb(open ? 52 : 34, 255, 255, 255));
            }
            else if (b.Inline)
            {
                if (b.On || hot) Fill(g, Rectangle.Inflate(r, 0, -Px(6)), Px(Ui.RadiusSmall), b.On ? Theme.Green : Theme.Hover);
            }
            else
            {
                if (b.On || hot || hotChevron || open) Fill(g, r, Px(Ui.RadiusSmall), b.On ? Theme.GreenSoft : Theme.Hover);
                if (b.On) Fill(g, new RectangleF(face.X + Px(14), r.Bottom - Px(4), face.Width - Px(28), Px(3)), Px(1.5), Theme.Green);
            }

            Color ink = b.Accent ? Theme.Ink : chip || (b.Inline && b.On) ? Theme.Chalk : b.On ? Theme.Green : Theme.Text;
            if (b.Off) ink = chip ? Color.FromArgb(110, Theme.Chalk) : Color.FromArgb(172, 165, 150);

            if (b.Split)
            {
                if (hotChevron && !chip && !b.On && !b.Accent) Fill(g, chevron, Px(8), Color.FromArgb(40, Theme.Green));
                if ((!b.Inline || chip) && !b.OpensMenu)
                    using (var line = new Pen(chip ? Color.FromArgb(90, 255, 255, 255) : b.On ? Color.FromArgb(70, Theme.Green) : Theme.Line, 1))
                    {
                        float x = (float)Math.Floor((double)chevron.Left) + 0.5f;
                        g.DrawLine(line, x, r.Top + Px(14), x, r.Bottom - Px(14));
                    }
                PaintChevron(g, chevron, ink, open);
            }

            if (b.Inline)
            {
                int size = Px(22);
                var icon = new Rectangle(r.X + Px(12), r.Y + (r.Height - size) / 2, size, size);
                ToolIcons.Draw(g, b.Icon ?? b.Id, icon, ink, chip || b.On);
                using (var text = new SolidBrush(ink))
                using (var fmt = new StringFormat { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                    g.DrawString(b.Label, inline, text, new RectangleF(icon.Right + Px(8), r.Y, face.Right - icon.Right - Px(8), r.Height), fmt);
                return;
            }

            using (var centred = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            using (var text = new SolidBrush(ink))
            {
                if (b.Icon == "page" || b.TextOnly)   // the page counter and the zoom % are text only
                {
                    using (var f = Fonts.Get("uiBold", (float)Math.Round(15 * k))) g.DrawString(b.Label, f, text, r, centred);
                    return;
                }
                bool swatch = (b.Icon ?? "").StartsWith("swatch:");
                int box = 2 * (int)Math.Round((b.IconOnly ? 12 : swatch ? 16 : b.Big ? 15 : 13) * k);   // even size: crisp strokes
                bool label = Labels && b.Label != null && !b.IconOnly;
                int top = label ? r.Y + Px(swatch || b.Big ? 3 : 7) : r.Y + (r.Height - box) / 2;
                ToolIcons.Draw(g, b.Icon ?? b.Id, new Rectangle(face.X + (face.Width - box) / 2, top, box, box), ink, chip);
                if (label) g.DrawString(b.Label, small, text, new RectangleF(face.X - Px(2), r.Bottom - Px(22), face.Width + Px(4), Px(16)), centred);
            }
        }

        void PaintChevron(Graphics g, Rectangle r, Color c, bool up)
        {
            float x = r.X + r.Width / 2f, y = r.Y + r.Height / 2f, s = Px(3.5), d = up ? -1 : 1;
            using (var pen = Geo.RoundPen(c, Math.Max(1.6f, (float)(1.8 * k))))
                g.DrawLines(pen, new[] { new PointF(x - s, y - d * s / 2), new PointF(x, y + d * s / 2), new PointF(x + s, y - d * s / 2) });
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
                    g.DrawString(text, f, white, bubble.X + Px(11), (float)Math.Round(bubble.Y + (h - size.Height) / 2f), Typo);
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
