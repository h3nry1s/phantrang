using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;

namespace PhanTrang
{
    /// <summary>
    /// Fonts kept by name and pixel size, made once and reused by every repaint (YC-049: the «Lớp học» panel made eight
    /// new GDI+ fonts each time it was drawn and left them for the collector). <see cref="Clear"/> gives them all back,
    /// when the size changes; never while painting.
    /// </summary>
    public sealed class FontCache : IDisposable
    {
        readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();
        /// <summary>Fonts made so far (for the self-tests).</summary>
        public int Made { get; private set; }
        public int Count { get { return fonts.Count; } }

        public Font Get(string id, float px)
        {
            string key = id + "|" + px.ToString(System.Globalization.CultureInfo.InvariantCulture);
            Font f;
            if (!fonts.TryGetValue(key, out f)) { f = Fonts.Get(id, px); fonts[key] = f; Made++; }
            return f;
        }

        public void Clear()
        {
            foreach (var f in fonts.Values) f.Dispose();
            fonts.Clear();
        }

        public void Dispose() { Clear(); }
    }

    /// <summary>What the «Lớp học» panel shows, read from the app at one moment (so the layout can be tested without a screen).</summary>
    public sealed class PanelState
    {
        /// <summary>The teacher's classes in natural order.</summary>
        public IList<ClassInfo> Classes = new ClassInfo[0];
        /// <summary>The class being taught (marked in the list).</summary>
        public string CurrentId;
        /// <summary>Which activities and instruments are out (an open card, an instrument on the screen), by id ("picker", "ruler").</summary>
        public Func<string, bool> Lit;
        /// <summary>The whole panel; false: only the slim tab at the screen side.</summary>
        public bool Open;
        /// <summary>Docked at the right side of the screen (left by default).</summary>
        public bool Right;
    }

    /// <summary>One part of the panel: the title, a class, a link, an activity or instrument tile, a section label…</summary>
    public sealed class PanelItem
    {
        /// <summary>What a press does (null: nothing, e.g. a section label).</summary>
        public string Id;
        /// <summary>title · collapse · tab · section · class · empty · link · activity · instrument · divider · caption</summary>
        public string Kind;
        public string Label, Note, Icon, Tip;
        public Rectangle Box;
        /// <summary>The class being taught, or an activity/instrument that is out.</summary>
        public bool On;
    }

    /// <summary>
    /// The «Lớp học» panel docked at a side of the screen (YC-031), laid out as plain arithmetic: the title with «« to
    /// fold it into a slim tab, ĐANG DẠY (the classes, «+ Lớp mới», «Sửa danh sách»), HOẠT ĐỘNG (Gọi tên, Chia nhóm,
    /// Thi đua, Đếm ngược) and DỤNG CỤ (the five instruments). Every size is a whole number of pixels at scale k.
    /// </summary>
    public static class PanelLayout
    {
        public const string Collapse = "panel:collapse", Expand = "panel:open", NewClass = "panel:new", EditList = "panel:edit",
            AllClasses = "panel:all", ClassPrefix = "panel:class:";
        /// <summary>The bar's «Lớp học» button (its ⌄ part too): opens or folds the panel.</summary>
        public const string Chip = "class";
        /// <summary>At most this many classes are listed; with more, «Tất cả n lớp…» opens the full class menu.</summary>
        public const int MaxRows = 6;

        /// <summary>The activities in the panel's order (as in the approved design): id, label, tip.</summary>
        public static readonly string[][] Activities =
        {
            BarLayout.ClassTools.First(t => t[0] == "picker"),
            BarLayout.ClassTools.First(t => t[0] == "groups"),
            BarLayout.ClassTools.First(t => t[0] == "contest"),
            BarLayout.ClassTools.First(t => t[0] == "timer"),
        };

        static int Px(double v, double k) { return (int)Math.Round(v * k); }

        /// <summary>
        /// Whether the panel is open after a press: «« folds it, the tab and the bar's button toggle it; everything else
        /// (an activity, an instrument, another class, «Lớp mới», «Sửa danh sách») leaves it as it is, open until the
        /// teacher folds it (owner, YC-031 b).
        /// </summary>
        public static bool OpenAfter(bool open, string pressed)
        {
            if (pressed == Collapse) return false;
            if (pressed == Expand) return true;
            if (pressed == Chip || pressed == "more:" + Chip) return !open;
            return open;
        }

        /// <summary>The classes listed: all of them up to <see cref="MaxRows"/>; with more, the first ones and always the one being taught.</summary>
        public static List<ClassInfo> Shown(IList<ClassInfo> all, string current, out bool more)
        {
            var list = all == null ? new List<ClassInfo>() : all.Where(c => c != null).ToList();
            more = list.Count > MaxRows;
            if (!more) return list;
            var shown = list.Take(MaxRows - 1).ToList();
            var now = list.FirstOrDefault(c => c.Id == current);
            if (now != null && !shown.Contains(now)) shown[shown.Count - 1] = now;
            return shown;
        }

        /// <summary>The slim tab of a folded panel.</summary>
        public static Size TabSize(double k) { return new Size(Px(40, k), Px(104, k)); }

        /// <summary>The panel's width: five instrument tiles with their gaps, plus the side margins.</summary>
        public static int Width(double k) { return 5 * Px(40, k) + 4 * Px(5, k) + 2 * Px(12, k); }

        /// <summary>Every part of the panel (or the tab when folded), in the panel's own pixels; 'size' is the whole panel.</summary>
        public static List<PanelItem> Arrange(PanelState s, double k, out Size size)
        {
            var items = new List<PanelItem>();
            if (!s.Open)
            {
                size = TabSize(k);
                items.Add(new PanelItem { Id = Expand, Kind = "tab", Icon = "class", Tip = "Mở khung Lớp học", Box = new Rectangle(Point.Empty, size) });
                return items;
            }
            Func<string, bool> lit = s.Lit ?? (id => false);
            int pad = Px(12, k), tile = Px(40, k), tg = Px(5, k), inner = 5 * tile + 4 * tg, W = inner + 2 * pad;
            int headH = Px(52, k), sectionH = Px(24, k), rowH = Px(38, k), rowGap = Px(2, k), linkH = Px(30, k);

            items.Add(new PanelItem { Kind = "title", Icon = "class", Label = "Lớp học", Box = new Rectangle(0, 0, W, headH) });
            int cb = Px(32, k);
            items.Add(new PanelItem { Id = Collapse, Kind = "collapse", Tip = "Thu khung", Box = new Rectangle(W - pad - cb, (headH - cb) / 2, cb, cb) });
            int y = headH + Px(8, k);

            items.Add(new PanelItem { Kind = "section", Label = "ĐANG DẠY", Box = new Rectangle(pad, y, inner, sectionH) });
            y += sectionH;
            bool more;
            var shown = Shown(s.Classes, s.CurrentId, out more);
            if (shown.Count == 0)
            {
                items.Add(new PanelItem { Kind = "empty", Label = "Chưa có lớp", Box = new Rectangle(pad, y, inner, rowH) });
                y += rowH + rowGap;
            }
            foreach (var c in shown)
            {
                items.Add(new PanelItem
                {
                    Id = ClassPrefix + c.Id, Kind = "class", Label = c.Name, Note = c.Count + " tên", On = c.Id == s.CurrentId,
                    Box = new Rectangle(pad, y, inner, rowH),
                });
                y += rowH + rowGap;
            }
            if (more)
            {
                items.Add(new PanelItem { Id = AllClasses, Kind = "link", Label = "Tất cả " + s.Classes.Count + " lớp…", Box = new Rectangle(pad, y, inner, linkH) });
                y += linkH;
            }
            int first = Px(88, k), second = inner - first - Px(4, k);   // «Sửa danh sách» is the longer one
            items.Add(new PanelItem { Id = NewClass, Kind = "link", Icon = "plus", Label = "Lớp mới", Tip = "Thêm lớp mới", Box = new Rectangle(pad, y, first, linkH) });
            items.Add(new PanelItem { Id = EditList, Kind = "link", Icon = "edit", Label = "Sửa danh sách", Tip = "Sửa danh sách tên của lớp", Box = new Rectangle(pad + inner - second, y, second, linkH) });
            y += linkH;

            y = Divider(items, y, pad, inner, k);
            items.Add(new PanelItem { Kind = "section", Label = "HOẠT ĐỘNG", Box = new Rectangle(pad, y, inner, sectionH) });
            y += sectionH;
            int aw = (inner - Px(8, k)) / 2, ag = inner - 2 * aw, ah = Px(80, k);
            for (int i = 0; i < Activities.Length; i++)
            {
                var t = Activities[i];
                items.Add(new PanelItem
                {
                    Id = "class:" + t[0], Kind = "activity", Icon = t[0], Label = t[1], Tip = t[2], On = lit(t[0]),
                    Box = new Rectangle(pad + (i % 2) * (aw + ag), y + (i / 2) * (ah + ag), aw, ah),
                });
            }
            y += 2 * ah + ag;

            y = Divider(items, y, pad, inner, k);
            items.Add(new PanelItem { Kind = "section", Label = "DỤNG CỤ", Box = new Rectangle(pad, y, inner, sectionH) });
            y += sectionH;
            int th = Px(44, k);
            for (int i = 0; i < BarLayout.Instruments.Length; i++)
            {
                var t = BarLayout.Instruments[i];
                items.Add(new PanelItem
                {
                    Id = "class:" + t[0], Kind = "instrument", Icon = t[1], Label = t[2], Tip = t[2],
                    Note = t[0] == "set45" ? "45°" : t[0] == "set30" ? "30°" : null, On = lit(t[0]),
                    Box = new Rectangle(pad + i * (tile + tg), y, tile, th),
                });
            }
            y += th;
            int capH = Px(26, k);
            items.Add(new PanelItem { Kind = "caption", Box = new Rectangle(pad, y, inner, capH) });
            y += capH + Px(6, k);
            size = new Size(W, y);
            return items;
        }

        static int Divider(List<PanelItem> items, int y, int pad, int inner, double k)
        {
            int gap = Px(14, k);
            items.Add(new PanelItem { Kind = "divider", Box = new Rectangle(pad, y + gap / 2, inner, 1) });
            return y + gap;
        }

        /// <summary>The space between the panel and the screen side (none for the tab, which sits on the edge) and the bar.</summary>
        public static int Margin(bool open, double k) { return open ? Px(14, k) : 0; }

        /// <summary>Whether the bar sits in the panel's column (they would overlap without moving the panel up or down).</summary>
        static bool InColumn(RECT work, int width, bool right, bool open, Rectangle bar, double k)
        {
            if (bar.IsEmpty) return false;
            int m = Margin(open, k), left = right ? work.Right - m - width : work.Left + m, gap = Px(10, k);
            return bar.Left < left + width + gap && bar.Right > left - gap;
        }

        /// <summary>The height the panel may take: the work area, or the part above (or below) the bar when the bar is in its column.</summary>
        public static int Room(RECT work, int width, bool right, bool open, Rectangle bar, double k)
        {
            int m = Margin(true, k), gap = Px(10, k);
            if (!InColumn(work, width, right, open, bar, k)) return work.Height - 2 * m;
            int above = bar.Top - gap - work.Top - m, below = work.Bottom - m - bar.Bottom - gap;
            return Math.Max(above, below);
        }

        /// <summary>
        /// Where the panel goes on the screen: at the chosen side of the work area, centred in height; moved above (or
        /// below) the bar when the bar is in its column, and kept inside the work area.
        /// </summary>
        public static Point Place(RECT work, Size size, bool right, bool open, Rectangle bar, double k)
        {
            int m = Margin(open, k), gap = Px(10, k), top = Margin(true, k);
            int x = right ? work.Right - m - size.Width : work.Left + m;
            int y = work.Top + (work.Height - size.Height) / 2;
            if (InColumn(work, size.Width, right, open, bar, k))
            {
                int above = bar.Top - gap - work.Top - top, below = work.Bottom - top - bar.Bottom - gap;
                if (above >= below) y = Math.Min(y, bar.Top - gap - size.Height);
                else y = Math.Max(y, bar.Bottom + gap);
            }
            y = Math.Max(work.Top + (open ? top : 0), Math.Min(work.Bottom - size.Height, y));
            return new Point(x, y);
        }

        /// <summary>The scale that lets the panel fit 'room' pixels of height: k itself when it fits, never below half of it.</summary>
        public static double Fit(double k, int need, int room)
        {
            if (need <= room || need <= 0 || room <= 0) return k;
            return Math.Max(k / 2, k * room / need);
        }

        // ---- moving the panel (YC-034): docked at an edge, or floating where the teacher dropped it ----

        static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;

        /// <summary>A drop this close to the left or right edge of the work area docks the panel there.</summary>
        public const int SnapPx = 24;

        /// <summary>The panel's whole box kept inside the work area (the work area wins when the panel is bigger).</summary>
        public static Point ClampInto(RECT work, Point p, Size s)
        {
            int x = Math.Max(work.Left, Math.Min(work.Right - s.Width, p.X));
            int y = Math.Max(work.Top, Math.Min(work.Bottom - s.Height, p.Y));
            return new Point(x, y);
        }

        /// <summary>"left" or "right" when a box dropped there is within <see cref="SnapPx"/> (× k) of that edge, else null (it floats).</summary>
        public static string Snap(RECT work, Rectangle dropped, double k)
        {
            int snap = Px(SnapPx, k);
            bool left = dropped.Left - work.Left <= snap, right = work.Right - dropped.Right <= snap;
            if (left && right) return NearestSide(work, dropped);
            return left ? "left" : right ? "right" : null;
        }

        /// <summary>The edge nearer to the box's middle: the side its tab goes to when it is folded.</summary>
        public static string NearestSide(RECT work, Rectangle r)
        {
            return r.Left + r.Width / 2 >= work.Left + work.Width / 2 ? "right" : "left";
        }

        /// <summary>A floating place for the settings: the top left corner as fractions of the work area, "0.25,0.4".</summary>
        public static string PlaceKey(RECT work, Point p)
        {
            double fx = work.Width > 0 ? (p.X - work.Left) / (double)work.Width : 0, fy = work.Height > 0 ? (p.Y - work.Top) / (double)work.Height : 0;
            return Math.Max(0, Math.Min(1, fx)).ToString("0.####", Inv) + "," + Math.Max(0, Math.Min(1, fy)).ToString("0.####", Inv);
        }

        /// <summary>Reads a floating place; false for "" (docked) or anything unreadable.</summary>
        public static bool TryPlace(string key, out double fx, out double fy)
        {
            fx = fy = 0;
            if (string.IsNullOrEmpty(key)) return false;
            var parts = key.Split(',');
            if (parts.Length != 2) return false;
            if (!double.TryParse(parts[0], System.Globalization.NumberStyles.Float, Inv, out fx) || !double.TryParse(parts[1], System.Globalization.NumberStyles.Float, Inv, out fy)) return false;
            if (double.IsNaN(fx) || double.IsNaN(fy) || fx < 0 || fx > 1 || fy < 0 || fy > 1) { fx = fy = 0; return false; }
            return true;
        }

        /// <summary>
        /// Where the panel belongs, from the settings: on its remembered monitor (the toolbar's when none is remembered),
        /// docked at a side or floating at a place. A remembered monitor that is gone (unplugged) gives the safe default:
        /// docked left on the toolbar's monitor. The same monitor at another resolution keeps the place (as fractions).
        /// </summary>
        public static PanelSpot Resolve(string screenKey, string place, string side, ScreenInfo barScreen, Func<int, int, ScreenInfo> at)
        {
            var spot = new PanelSpot { Screen = barScreen, Right = side == "right" };
            RECT saved;
            if (BarPlace.TryParse(screenKey, out saved) && at != null)
            {
                int cx = saved.Left + saved.Width / 2, cy = saved.Top + saved.Height / 2;
                var s = at(cx, cy);
                if (!s.Bounds.Contains(cx, cy)) return new PanelSpot { Screen = barScreen, Fallback = true };   // its monitor is gone
                spot.Screen = s;
            }
            double fx, fy;
            if (TryPlace(place, out fx, out fy)) { spot.Floating = true; spot.Fx = fx; spot.Fy = fy; }
            return spot;
        }

        /// <summary>
        /// Where the panel (or its tab) goes for a spot: docked as <see cref="Place"/>; floating at its fractions, out
        /// of the bar's way (above it, or below when there is more room there), inside the work area. The tab of a
        /// floating panel sits on its nearest edge at the panel's height.
        /// </summary>
        public static Point Locate(PanelSpot spot, Size size, bool open, Rectangle bar, double k)
        {
            var work = spot.Screen.Work;
            if (!spot.Floating) return Place(work, size, spot.Right, open, bar, k);
            int x = work.Left + (int)Math.Round(spot.Fx * work.Width), y = work.Top + (int)Math.Round(spot.Fy * work.Height);
            if (!open) x = spot.Right ? work.Right - size.Width : work.Left;
            var p = ClampInto(work, new Point(x, y), size);
            var box = new Rectangle(p, size);
            int gap = Px(10, k);
            if (!bar.IsEmpty && box.IntersectsWith(Rectangle.Inflate(bar, gap, gap)))
            {
                int above = bar.Top - gap - work.Top, below = work.Bottom - bar.Bottom - gap;
                p.Y = above >= size.Height || above >= below ? bar.Top - gap - size.Height : bar.Bottom + gap;
                p = ClampInto(work, p, size);
            }
            return p;
        }

        /// <summary>The height a floating panel may take: the work area less the margins.</summary>
        public static int FloatRoom(RECT work, double k) { return work.Height - 2 * Margin(true, k); }

        /// <summary>
        /// The settings after a drop at 'dropped' on 'work': near an edge the panel docks there (place ""), elsewhere it
        /// floats at the drop (place = fractions) and its side becomes the nearer edge, where «« folds it. A dropped tab
        /// (folded) only changes the side, and the height of a floating panel.
        /// </summary>
        public static void Drop(RECT work, Rectangle dropped, bool open, string placeBefore, double k, out string side, out string place)
        {
            if (!open)
            {
                side = NearestSide(work, dropped);
                double fx, fy;
                place = TryPlace(placeBefore, out fx, out fy)
                    ? fx.ToString("0.####", Inv) + "," + PlaceKey(work, dropped.Location).Split(',')[1]
                    : "";
                return;
            }
            string snap = Snap(work, dropped, k);
            side = snap ?? NearestSide(work, dropped);
            place = snap != null ? "" : PlaceKey(work, dropped.Location);
        }
    }

    /// <summary>Where the panel is: its monitor, docked at a side or floating at fractions of the work area.</summary>
    public sealed class PanelSpot
    {
        public ScreenInfo Screen;
        public bool Right, Floating;
        public double Fx, Fy;
        /// <summary>The remembered monitor was gone: docked left on the toolbar's monitor.</summary>
        public bool Fallback;

        public bool SameAs(PanelSpot o)
        {
            return o != null && BarPlace.Same(Screen, o.Screen) && Right == o.Right && Floating == o.Floating && Fx == o.Fx && Fy == o.Fy;
        }
    }

    /// <summary>
    /// The «Lớp học» panel on the screen: a layered window like the toolbar (never takes focus, the Windows arrow over
    /// it, above the board), sized like the toolbar (DPI × Cài đặt › cỡ thanh). Docked at an edge of the toolbar's
    /// monitor by default; the teacher drags it by its title (or its tab) anywhere, onto another monitor too (YC-034).
    /// </summary>
    public sealed class ClassPanel
    {
        public Func<PanelState> State;
        /// <summary>A press: a PanelLayout id ("panel:collapse", "panel:class:6a"…) or a class tool ("class:picker").</summary>
        public Action<string> Pressed;

        readonly GlassWindow glass = new GlassWindow(false);
        PixelBuffer buf;
        List<PanelItem> items = new List<PanelItem>();
        PanelState last;
        Size size;
        Point at;
        double k = 1;
        readonly FontCache fonts = new FontCache();   // made once per size, not at every repaint (YC-049)
        double fontsK = -1;
        /// <summary>Fonts made since the panel was created (for the self-tests).</summary>
        public int FontsMade { get { return fonts.Made; } }
        PanelSpot spot;                          // its monitor, docked or floating (from the settings)
        ScreenInfo barScreen;                    // the toolbar's monitor and the bar on it
        bool hasBar, active, onScreen;
        Rectangle bar;
        string hover, down;

        // dragging by the title or the tab
        bool dragging, dragMoved;
        POINT dragFrom;
        Point dragBase;

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SetCapture(IntPtr hwnd);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ReleaseCapture();
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
        static bool LeftButtonDown { get { return Win32.KeyDown(GetSystemMetrics(23 /* SM_SWAPBUTTON */) != 0 ? 0x02 : 0x01); } }
        const int IdcSizeAll = 32646;

        static readonly StringFormat Typo = TypoFormat();
        static StringFormat TypoFormat() { var f = (StringFormat)StringFormat.GenericTypographic.Clone(); f.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap; return f; }

        public ClassPanel()
        {
            glass.Received += m =>
            {
                long lp = m.LParam.ToInt64();
                int x = (short)(lp & 0xFFFF), y = (short)((lp >> 16) & 0xFFFF);
                if (m.Msg == Win32.Wm.LButtonDown)
                {
                    down = IdAt(x, y);
                    if (OnGrip(x, y)) StartDrag();
                }
                else if (m.Msg == Win32.Wm.LButtonUp)
                {
                    string id = IdAt(x, y), was = down;
                    down = null;
                    if (dragging)
                    {
                        bool moved = dragMoved;
                        EndDrag();
                        if (moved) return;   // a move, not a press (the tab opens only on a click)
                    }
                    if (id != null && id == was && Pressed != null) Pressed(id);
                }
            };
            // the four-way arrow over the title and the tab, where the panel is grabbed; the usual arrow elsewhere
            glass.Handles = m =>
            {
                if (m.Msg != Win32.Wm.SetCursor || ((int)(long)m.LParam & 0xFFFF) != Win32.HitClient) return false;
                var p = Win32.CursorPos();
                if (!dragging && !OnGrip(p.X - at.X, p.Y - at.Y)) return false;
                Win32.SetCursor(Win32.LoadCursor(IntPtr.Zero, new IntPtr(IdcSizeAll)));
                return true;
            };
        }

        public bool Active { get { return active; } }
        public double Scale { get { return k; } }
        public bool Dragging { get { return dragging; } }

        /// <summary>The panel on the screen (empty while hidden).</summary>
        public Rectangle ScreenBox { get { return active && onScreen ? new Rectangle(at, size) : Rectangle.Empty; } }

        /// <summary>Where a part of the panel is on the screen (empty if it is not showing).</summary>
        public Rectangle ScreenBoxOf(string id)
        {
            var it = items.FirstOrDefault(i => i.Id == id);
            return it == null ? Rectangle.Empty : new Rectangle(at.X + it.Box.X, at.Y + it.Box.Y, it.Box.Width, it.Box.Height);
        }

        string IdAt(int x, int y)
        {
            var it = items.FirstOrDefault(i => i.Id != null && i.Box.Contains(x, y));
            return it == null ? null : it.Id;
        }

        /// <summary>Where the panel is grabbed to move it: its title (not ««), or the whole tab when folded.</summary>
        bool OnGrip(int x, int y)
        {
            if (last == null) return false;
            if (!last.Open) return new Rectangle(Point.Empty, size).Contains(x, y);
            var title = items.FirstOrDefault(i => i.Kind == "title");
            return title != null && title.Box.Contains(x, y) && IdAt(x, y) == null;
        }

        /// <summary>
        /// Keeps the panel where the settings put it (its monitor, docked or floating), clear of the bar when they share a
        /// monitor (called every frame; only a change lays it out again).
        /// </summary>
        public void Follow(ScreenInfo toolbarScreen, Rectangle barOnScreen)
        {
            if (dragging) return;
            var now = PanelLayout.Resolve(Settings.ClassPanelScreen, Settings.ClassPanelPlace, Settings.ClassPanelSide, toolbarScreen, Win32.ScreenAt);
            if (now.SameAs(spot) && hasBar && BarPlace.Same(toolbarScreen, barScreen) && barOnScreen == bar) return;
            spot = now;
            barScreen = toolbarScreen;
            bar = barOnScreen;
            hasBar = true;
            if (!active) return;
            if (last == null) { Rebuild(); return; }
            Layout();   // only the place or the scale changed: the classes are not read again (the bar may be moving)
            Repaint();
        }

        /// <summary>Reads the app again (classes, what is out, open or folded) and lays everything out.</summary>
        public void Rebuild()
        {
            if (State == null || spot == null) return;
            last = State();
            Layout();
            Repaint();
        }

        void Layout()
        {
            last.Right = spot.Right;   // the side it docks or folds to (left when its monitor is gone)
            var work = spot.Screen.Work;
            // the bar matters only on the panel's own monitor
            var near = hasBar && spot.Screen.Bounds.SameAs(barScreen.Bounds) ? bar : Rectangle.Empty;
            k = spot.Screen.Scale * Settings.ToolbarSizeFactor;
            items = PanelLayout.Arrange(last, k, out size);
            int room = spot.Floating ? PanelLayout.FloatRoom(work, k) : PanelLayout.Room(work, size.Width, spot.Right, last.Open, near, k);
            double fit = PanelLayout.Fit(k, size.Height, room);
            if (fit < k) { k = fit; items = PanelLayout.Arrange(last, k, out size); }
            if (k != fontsK) { fonts.Clear(); fontsK = k; }   // another size: the old fonts go
            at = PanelLayout.Locate(spot, size, last.Open, near, k);
            if (hover != null && !items.Any(i => i.Id == hover)) hover = null;
            if (buf == null || buf.W != size.Width || buf.H != size.Height)
            {
                if (buf != null) buf.Dispose();
                buf = new PixelBuffer(size.Width, size.Height);
            }
        }

        public void Show()
        {
            active = true;
            Rebuild();
            if (buf == null) return;
            Present();
            if (!onScreen) { glass.Show(); onScreen = true; }
        }

        public void Hide()
        {
            if (dragging) { dragging = false; ReleaseCapture(); }
            active = false;
            hover = down = null;
            if (onScreen) { glass.Hide(); onScreen = false; }
        }

        // ---- moving (YC-034): like the toolbar's grip ----

        void StartDrag()
        {
            if (!active || buf == null) return;
            dragging = true;
            dragMoved = false;
            dragFrom = Win32.CursorPos();
            dragBase = at;
            SetCapture(glass.Handle);   // the release comes back here even if the mouse is off the panel by then
        }

        /// <summary>Follows the mouse while dragging (called every frame): held inside the monitor under the mouse.</summary>
        public void Drag()
        {
            if (!dragging || buf == null) return;
            if (!LeftButtonDown) { EndDrag(); return; }   // the release went somewhere else
            var p = Win32.CursorPos();
            int dx = p.X - dragFrom.X, dy = p.Y - dragFrom.Y;
            if (!dragMoved && dx * dx + dy * dy < 9) return;
            dragMoved = true;
            var under = Win32.ScreenAt(p.X, p.Y).Work;
            var to = PanelLayout.ClampInto(under, new Point(dragBase.X + dx, dragBase.Y + dy), size);
            if (to == at) return;
            at = to;
            Present();
        }

        /// <summary>
        /// Lets go: near the left or right edge the panel docks there, elsewhere it floats where dropped (a tab goes to the
        /// nearer edge); the monitor under the mouse becomes its own, redrawn at that monitor's scale. All remembered.
        /// </summary>
        public void EndDrag()
        {
            if (!dragging) return;
            dragging = false;
            ReleaseCapture();
            if (!dragMoved) return;
            var p = Win32.CursorPos();
            var target = Win32.ScreenAt(p.X, p.Y);
            var dropped = new Rectangle(at, size);
            double newK = target.Scale * Settings.ToolbarSizeFactor;
            if (!BarPlace.Same(target, spot.Screen) && k > 0 && Math.Abs(newK - k) > 0.001)
            {
                // drawn again at the new monitor's size, the grabbed point staying under the mouse
                var grown = new Size((int)Math.Round(size.Width * newK / k), (int)Math.Round(size.Height * newK / k));
                var corner = new Point(BarPlace.Regrip(p.X, at.X, k, newK), BarPlace.Regrip(p.Y, at.Y, k, newK));
                dropped = new Rectangle(PanelLayout.ClampInto(target.Work, corner, grown), grown);
            }
            string side, place;
            PanelLayout.Drop(target.Work, dropped, last != null && last.Open, Settings.ClassPanelPlace, newK, out side, out place);
            Settings.ClassPanelScreen = BarPlace.Key(target.Bounds);
            Settings.ClassPanelSide = side;
            Settings.ClassPanelPlace = place;
            spot = PanelLayout.Resolve(Settings.ClassPanelScreen, place, side, barScreen, Win32.ScreenAt);
            if (active && last != null) { Layout(); Repaint(); }
        }

        public void Raise() { if (onScreen) glass.Raise(); }

        /// <summary>Follows the mouse (screen coordinates) for the hover highlight and the instrument's name.</summary>
        public void Hover(int screenX, int screenY)
        {
            if (!active || buf == null) return;
            string id = IdAt(screenX - at.X, screenY - at.Y);
            if (id == hover) return;
            hover = id;
            Repaint();
        }

        void Present()
        {
            if (buf == null || !active) return;
            buf.Show(glass.Handle, at.X, at.Y);
        }

        int Px(double v) { return (int)Math.Round(v * k); }

        void Repaint()
        {
            if (buf == null) return;
            Paint(buf.G);
            Present();
        }

        void Fill(Graphics g, RectangleF r, float radius, Color c)
        {
            using (var shape = Draw.Round(r, radius)) using (var b = new SolidBrush(c)) g.FillPath(b, shape);
        }

        void Outline(Graphics g, RectangleF r, float radius, Color c, float width)
        {
            float h = width / 2f;
            using (var shape = Draw.Round(new RectangleF(r.X + h, r.Y + h, r.Width - width, r.Height - width), radius))
            using (var pen = new Pen(c, width)) g.DrawPath(pen, shape);
        }

        void Paint(Graphics g)
        {
            g.ResetClip();
            g.CompositingMode = CompositingMode.SourceCopy;
            g.Clear(Color.Transparent);
            g.CompositingMode = CompositingMode.SourceOver;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;   // text sits on the opaque cream paper

            var whole = new Rectangle(Point.Empty, size);
            float radius = Px(Ui.RadiusLarge);
            if (!last.Open)
            {
                PaintTab(g, whole);
                return;
            }
            using (var shape = Draw.Round(whole, radius))
            using (var paper = new SolidBrush(Theme.Paper)) g.FillPath(paper, shape);
            var head = items.First(i => i.Kind == "title").Box;
            using (var top = Draw.Round(head, radius))
            {
                g.SetClip(top);
                g.SetClip(new Rectangle(0, 0, size.Width, head.Height), CombineMode.Intersect);
                using (var b = new SolidBrush(Theme.Cream)) g.FillRectangle(b, head);
                g.ResetClip();
            }
            using (var line = new Pen(Theme.Line, 1)) g.DrawLine(line, 0, head.Bottom - 0.5f, size.Width, head.Bottom - 0.5f);
            using (var edge = Ui.Box(whole, radius, true))
            using (var pen = new Pen(Theme.LineStrong, 1f)) g.DrawPath(pen, edge);

            string caption = null;
            foreach (var it in items)
            {
                bool hot = it.Id != null && it.Id == hover;
                switch (it.Kind)
                {
                    case "title": PaintTitle(g, it); break;
                    case "collapse": PaintCollapse(g, it, hot); break;
                    case "section": Text(g, it.Label, fonts.Get("uiBold", (float)Math.Max(9, Math.Round(11 * k))), Theme.Dim, it.Box, false); break;
                    case "empty": Text(g, it.Label, fonts.Get("ui", (float)Math.Round(14 * k)), Theme.Dim, Rectangle.FromLTRB(it.Box.Left + Px(10), it.Box.Top, it.Box.Right, it.Box.Bottom), false); break;
                    case "class": PaintClass(g, it, hot); break;
                    case "link": PaintLink(g, it, hot); break;
                    case "activity": PaintActivity(g, it, hot); break;
                    case "instrument": PaintInstrument(g, it, hot); if (hot) caption = it.Label; break;
                    case "divider": using (var b = new SolidBrush(Theme.Line)) g.FillRectangle(b, it.Box); break;
                    case "caption":
                        if (caption != null) Text(g, caption, fonts.Get("uiSemi", (float)Math.Max(10, Math.Round(12 * k))), Theme.Text, it.Box, true);
                        break;
                }
            }
        }

        /// <summary>One line of text, vertically centred on whole pixels in 'r' (left or centred), cut with … when too long.</summary>
        void Text(Graphics g, string s, Font f, Color c, Rectangle r, bool centre)
        {
            if (string.IsNullOrEmpty(s)) return;
            int lineH = Toolbar.LineHeight(f);
            using (var fmt = new StringFormat(Typo) { Trimming = StringTrimming.EllipsisCharacter, Alignment = centre ? StringAlignment.Center : StringAlignment.Near })
            using (var b = new SolidBrush(c))
            {
                var keep = g.PixelOffsetMode;
                g.PixelOffsetMode = PixelOffsetMode.None;
                fmt.FormatFlags |= StringFormatFlags.NoClip;   // the box only places the line; marks under ụ ạ ợ are never cut (YC-036)
                g.DrawString(s, f, b, new RectangleF(r.X, r.Y + (r.Height - lineH) / 2, r.Width, lineH + 2), fmt);
                g.PixelOffsetMode = keep;
            }
        }

        void PaintTitle(Graphics g, PanelItem it)
        {
            int icon = Px(24) / 2 * 2, x = Px(16);
            ToolIcons.Draw(g, "class", new Rectangle(x, (it.Box.Height - icon) / 2, icon, icon), Theme.Ink, false);
            var f = fonts.Get("uiBold", (float)Math.Round(17 * k));
            Text(g, it.Label, f, Theme.Green, Rectangle.FromLTRB(x + icon + Px(10), 0, it.Box.Right - Px(52), it.Box.Height), false);
        }

        /// <summary>«« (or »» when docked at the right): fold the panel into its tab.</summary>
        void PaintCollapse(Graphics g, PanelItem it, bool hot)
        {
            if (hot) Fill(g, it.Box, Px(8), Theme.Hover);
            float cx = it.Box.Left + it.Box.Width / 2f, cy = it.Box.Top + it.Box.Height / 2f, h = Px(5), w = Px(4);
            float d = last.Right ? -1 : 1;
            using (var pen = Geo.RoundPen(Theme.Text, Toolbar.ChevronStroke(k)))
                for (int i = 0; i < 2; i++)
                {
                    float x = (float)Math.Round(cx + (i == 0 ? -Px(3) : Px(3)) * d);
                    g.DrawLines(pen, new[] { new PointF(x + d * w / 2, cy - h), new PointF(x - d * w / 2, cy), new PointF(x + d * w / 2, cy + h) });
                }
        }

        void PaintClass(Graphics g, PanelItem it, bool hot)
        {
            if (it.On) Fill(g, it.Box, Px(Ui.RadiusSmall), Theme.GreenSoft);
            else if (hot) Fill(g, it.Box, Px(Ui.RadiusSmall), Theme.Hover);
            int dot = Math.Max(8, Px(10)) / 2 * 2, cx = it.Box.Left + Px(14), cy = it.Box.Top + it.Box.Height / 2;
            var ring = new RectangleF(cx - dot / 2f, cy - dot / 2f, dot, dot);
            if (it.On) using (var b = new SolidBrush(Theme.Green)) g.FillEllipse(b, ring);
            else using (var pen = new Pen(Theme.LineStrong, Math.Max(1, Px(1.5)))) g.DrawEllipse(pen, ring);
            var noteFont = fonts.Get("ui", (float)Math.Max(10, Math.Round(11.5 * k)));
            int noteW = (int)Math.Ceiling(g.MeasureString(it.Note ?? "", noteFont, PointF.Empty, Typo).Width);
            var nameFont = fonts.Get(it.On ? "uiBold" : "uiSemi", (float)Math.Round(15 * k));
            Text(g, it.Label, nameFont, it.On ? Theme.Green : Theme.Ink, Rectangle.FromLTRB(cx + Px(14), it.Box.Top, it.Box.Right - noteW - Px(18), it.Box.Bottom), false);
            Text(g, it.Note, noteFont, Theme.Dim, Rectangle.FromLTRB(it.Box.Right - noteW - Px(10), it.Box.Top, it.Box.Right - Px(10) + 1, it.Box.Bottom), false);
        }

        void PaintLink(Graphics g, PanelItem it, bool hot)
        {
            if (hot) Fill(g, it.Box, Px(8), Theme.Hover);
            var f = fonts.Get("uiSemi", (float)Math.Round(13 * k));
            int x = it.Box.Left + Px(6);
            if (it.Icon != null)
            {
                int s = Px(14) / 2 * 2, cy = it.Box.Top + it.Box.Height / 2;
                var r = new Rectangle(x, cy - s / 2, s, s);
                using (var pen = Geo.RoundPen(Theme.Green, Math.Max(1.5f, (float)Math.Round(1.6 * k * 2) / 2f)))
                {
                    if (it.Icon == "plus") { g.DrawLine(pen, r.Left + s / 2f, r.Top + 1, r.Left + s / 2f, r.Bottom - 1); g.DrawLine(pen, r.Left + 1, r.Top + s / 2f, r.Right - 1, r.Top + s / 2f); }
                    else { g.DrawLine(pen, r.Left + 2, r.Bottom - 2, r.Right - 2, r.Top + 2); g.DrawLine(pen, r.Left + 1, r.Bottom - 1, r.Left + 4, r.Bottom - 1); }
                }
                x += s + Px(6);
            }
            Text(g, it.Label, f, Theme.Green, Rectangle.FromLTRB(x, it.Box.Top, it.Box.Right - Px(4), it.Box.Bottom), false);
        }

        void Tile(Graphics g, PanelItem it, bool hot)
        {
            float r = Px(Ui.RadiusSmall);
            Fill(g, it.Box, r, it.On ? Theme.GreenSoft : hot ? Theme.Hover : Color.White);
            Outline(g, it.Box, r, it.On ? Theme.Green : Theme.Line, it.On ? Math.Max(2, Px(2)) : 1);
        }

        void PaintActivity(Graphics g, PanelItem it, bool hot)
        {
            Tile(g, it, hot);
            var f = fonts.Get("uiSemi", (float)Math.Max(11, Math.Round(13 * k)));
            int lineH = Toolbar.LineHeight(f), icon = Px(34) / 2 * 2, gap = Px(8);
            int top = it.Box.Top + (it.Box.Height - icon - gap - lineH) / 2;
            ToolIcons.Draw(g, it.Icon, new Rectangle(it.Box.Left + (it.Box.Width - icon) / 2, top, icon, icon), it.On ? Theme.Green : Theme.Ink, false);
            Text(g, it.Label, f, it.On ? Theme.Green : Theme.Ink, new Rectangle(it.Box.Left + Px(4), top + icon + gap, it.Box.Width - Px(8), lineH), true);
        }

        void PaintInstrument(Graphics g, PanelItem it, bool hot)
        {
            Tile(g, it, hot);
            int icon = Px(26) / 2 * 2;
            ToolIcons.Draw(g, it.Icon, new Rectangle(it.Box.Left + (it.Box.Width - icon) / 2, it.Box.Top + (it.Box.Height - icon) / 2, icon, icon), it.On ? Theme.Green : Theme.Ink, false);
            if (it.Note != null)   // the two set squares look alike: their angle in the corner
            {
                var f = fonts.Get("uiBold", (float)Math.Max(8, Math.Round(9 * k)));
                int w = (int)Math.Ceiling(g.MeasureString(it.Note, f, PointF.Empty, Typo).Width), h = Toolbar.LineHeight(f);
                var keep = g.PixelOffsetMode;
                g.PixelOffsetMode = PixelOffsetMode.None;
                using (var b = new SolidBrush(it.On ? Theme.Green : Theme.Dim)) g.DrawString(it.Note, f, b, it.Box.Right - w - Px(3), it.Box.Bottom - h - Px(1), Typo);
                g.PixelOffsetMode = keep;
            }
        }

        /// <summary>The slim tab of the folded panel: the class drum and »» (««  at the right side), the edge side square.</summary>
        void PaintTab(Graphics g, Rectangle whole)
        {
            float radius = Px(Ui.RadiusMedium);
            bool hot = hover == PanelLayout.Expand;
            // rounded on the side facing the screen; the edge side runs off the screen
            var r = last.Right ? new Rectangle(0, 0, whole.Width + Px(20), whole.Height) : new Rectangle(-Px(20), 0, whole.Width + Px(20), whole.Height);
            using (var shape = Draw.Round(r, radius))
            using (var paper = new SolidBrush(hot ? Theme.Cream : Theme.Paper)) g.FillPath(paper, shape);
            using (var shape = Draw.Round(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), radius))
            using (var pen = new Pen(Theme.LineStrong, 1f)) g.DrawPath(pen, shape);
            int icon = Px(24) / 2 * 2, cx = whole.Width / 2;
            ToolIcons.Draw(g, "class", new Rectangle(cx - icon / 2, Px(22), icon, icon), Theme.Ink, false);
            float cy = Px(72), h = Px(5), w = Px(4), d = last.Right ? 1 : -1;   // »» points into the screen
            using (var pen = Geo.RoundPen(Theme.Text, Toolbar.ChevronStroke(k)))
                for (int i = 0; i < 2; i++)
                {
                    float x = cx + (i == 0 ? -Px(3) : Px(3));
                    g.DrawLines(pen, new[] { new PointF(x + d * w / 2, cy - h), new PointF(x - d * w / 2, cy), new PointF(x + d * w / 2, cy + h) });
                }
        }

        /// <summary>
        /// Self-test: the panel drawn at 'scale' on a board-green monitor of 1920 × 1080 points, straight from its buffer
        /// (nothing is put on the screen, the desktop is not captured), with 'state' instead of the app's. With 'where'
        /// (docked or floating; its monitor is replaced by that one) the whole screen is drawn, the panel at its place.
        /// </summary>
        public Bitmap Picture(double scale, PanelState state, string hoverId = null, PanelSpot where = null)
        {
            int w = (int)Math.Round(1920 * scale), h = (int)Math.Round(1080 * scale);
            var screen = new ScreenInfo { Bounds = new RECT(0, 0, w, h), Work = new RECT(0, 0, w, h - (int)Math.Round(48 * scale)), Scale = scale };
            spot = where ?? new PanelSpot { Right = state.Right };
            spot.Screen = screen;
            hasBar = false;
            bar = Rectangle.Empty;
            last = state;
            Layout();
            hover = hoverId;
            Paint(buf.G);
            buf.G.Flush(FlushIntention.Sync);
            int m = Px(16);
            bool whole = where != null;
            var bmp = whole ? new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb)
                : new Bitmap(size.Width + 2 * m, size.Height + 2 * m, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Theme.Board);
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                var to = whole ? at : new Point(state.Open ? m : state.Right ? 2 * m : 0, m);
                g.DrawImage(buf.Bmp, new Rectangle(to, size), new Rectangle(Point.Empty, size), GraphicsUnit.Pixel);
            }
            return bmp;
        }
    }
}
