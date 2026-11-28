using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;

namespace PhanTrang
{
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
    }

    /// <summary>
    /// The «Lớp học» panel on the screen: a layered window like the toolbar (never takes focus, the Windows arrow over
    /// it, above the board), on the toolbar's monitor, sized like the toolbar (DPI × Cài đặt › cỡ thanh).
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
        ScreenInfo monitor;
        bool hasMonitor, active, onScreen;
        Rectangle bar;
        string hover, down;

        static readonly StringFormat Typo = TypoFormat();
        static StringFormat TypoFormat() { var f = (StringFormat)StringFormat.GenericTypographic.Clone(); f.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap; return f; }

        public ClassPanel()
        {
            glass.Received += m =>
            {
                long lp = m.LParam.ToInt64();
                int x = (short)(lp & 0xFFFF), y = (short)((lp >> 16) & 0xFFFF);
                if (m.Msg == Win32.Wm.LButtonDown) down = IdAt(x, y);
                else if (m.Msg == Win32.Wm.LButtonUp)
                {
                    string id = IdAt(x, y);
                    bool same = id != null && id == down;
                    down = null;
                    if (same && Pressed != null) Pressed(id);
                }
            };
        }

        public bool Active { get { return active; } }
        public double Scale { get { return k; } }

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

        /// <summary>
        /// Keeps the panel on the toolbar's monitor, clear of the bar (called every frame; only a change of monitor,
        /// scale or the bar's place lays it out again).
        /// </summary>
        public void Follow(ScreenInfo screen, Rectangle barOnScreen)
        {
            if (hasMonitor && screen.Bounds.SameAs(monitor.Bounds) && screen.Work.SameAs(monitor.Work) && Math.Abs(screen.Scale - monitor.Scale) < 0.01 && barOnScreen == bar) return;
            monitor = screen;
            hasMonitor = true;
            bar = barOnScreen;
            if (!active) return;
            if (last == null) { Rebuild(); return; }
            Layout();   // only the place or the scale changed: the classes are not read again (the bar may be moving)
            Repaint();
        }

        /// <summary>Reads the app again (classes, what is out, open or folded) and lays everything out.</summary>
        public void Rebuild()
        {
            if (State == null || !hasMonitor) return;
            last = State();
            Layout();
            Repaint();
        }

        void Layout()
        {
            double want = monitor.Scale * Settings.ToolbarSizeFactor;
            k = want;
            items = PanelLayout.Arrange(last, k, out size);
            int room = PanelLayout.Room(monitor.Work, size.Width, last.Right, last.Open, bar, k);
            double fit = PanelLayout.Fit(k, size.Height, room);
            if (fit < k) { k = fit; items = PanelLayout.Arrange(last, k, out size); }
            at = PanelLayout.Place(monitor.Work, size, last.Right, last.Open, bar, k);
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
            active = false;
            hover = down = null;
            if (onScreen) { glass.Hide(); onScreen = false; }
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
                    case "section": Text(g, it.Label, Fonts.Get("uiBold", (float)Math.Max(9, Math.Round(11 * k))), Theme.Dim, it.Box, false); break;
                    case "empty": Text(g, it.Label, Fonts.Get("ui", (float)Math.Round(14 * k)), Theme.Dim, Rectangle.FromLTRB(it.Box.Left + Px(10), it.Box.Top, it.Box.Right, it.Box.Bottom), false); break;
                    case "class": PaintClass(g, it, hot); break;
                    case "link": PaintLink(g, it, hot); break;
                    case "activity": PaintActivity(g, it, hot); break;
                    case "instrument": PaintInstrument(g, it, hot); if (hot) caption = it.Label; break;
                    case "divider": using (var b = new SolidBrush(Theme.Line)) g.FillRectangle(b, it.Box); break;
                    case "caption":
                        if (caption != null) Text(g, caption, Fonts.Get("uiSemi", (float)Math.Max(10, Math.Round(12 * k))), Theme.Text, it.Box, true);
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
                g.DrawString(s, f, b, new RectangleF(r.X, r.Y + (r.Height - lineH) / 2, r.Width, lineH + 2), fmt);
                g.PixelOffsetMode = keep;
            }
        }

        void PaintTitle(Graphics g, PanelItem it)
        {
            int icon = Px(24) / 2 * 2, x = Px(16);
            ToolIcons.Draw(g, "class", new Rectangle(x, (it.Box.Height - icon) / 2, icon, icon), Theme.Ink, false);
            var f = Fonts.Get("uiBold", (float)Math.Round(17 * k));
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
            var noteFont = Fonts.Get("ui", (float)Math.Max(10, Math.Round(11.5 * k)));
            int noteW = (int)Math.Ceiling(g.MeasureString(it.Note ?? "", noteFont, PointF.Empty, Typo).Width);
            var nameFont = Fonts.Get(it.On ? "uiBold" : "uiSemi", (float)Math.Round(15 * k));
            Text(g, it.Label, nameFont, it.On ? Theme.Green : Theme.Ink, Rectangle.FromLTRB(cx + Px(14), it.Box.Top, it.Box.Right - noteW - Px(18), it.Box.Bottom), false);
            Text(g, it.Note, noteFont, Theme.Dim, Rectangle.FromLTRB(it.Box.Right - noteW - Px(10), it.Box.Top, it.Box.Right - Px(10) + 1, it.Box.Bottom), false);
        }

        void PaintLink(Graphics g, PanelItem it, bool hot)
        {
            if (hot) Fill(g, it.Box, Px(8), Theme.Hover);
            var f = Fonts.Get("uiSemi", (float)Math.Round(13 * k));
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
            var f = Fonts.Get("uiSemi", (float)Math.Max(11, Math.Round(13 * k)));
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
                var f = Fonts.Get("uiBold", (float)Math.Max(8, Math.Round(9 * k)));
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
        /// (nothing is put on the screen, the desktop is not captured), with 'state' instead of the app's.
        /// </summary>
        public Bitmap Picture(double scale, PanelState state, string hoverId = null)
        {
            int w = (int)Math.Round(1920 * scale), h = (int)Math.Round(1080 * scale);
            monitor = new ScreenInfo { Bounds = new RECT(0, 0, w, h), Work = new RECT(0, 0, w, h - (int)Math.Round(48 * scale)), Scale = scale };
            hasMonitor = true;
            bar = Rectangle.Empty;
            var keep = State;
            State = () => state;
            try { last = State(); Layout(); }
            finally { State = keep; }
            hover = hoverId;
            Paint(buf.G);
            buf.G.Flush(FlushIntention.Sync);
            int m = Px(16);
            var bmp = new Bitmap(size.Width + 2 * m, size.Height + 2 * m, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Theme.Board);
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(buf.Bmp, new Rectangle(state.Open ? m : 0, m, size.Width, size.Height), new Rectangle(Point.Empty, size), GraphicsUnit.Pixel);
            }
            return bmp;
        }
    }
}
