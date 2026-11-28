using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace PhanTrang
{
    /// <summary>
    /// One group of choices drawn as tiles (with a picture), a segmented strip, or colour dots.
    /// Mouse or keyboard: Tab into the group, arrows move, Space or Enter picks.
    /// </summary>
    class ChoiceGrid : Control
    {
        public enum Look { Tiles, Strip, Dots }

        readonly Look look;
        readonly string[][] options;               // [id, label, (colour hex for dots)]
        readonly Func<string, bool> chosen;
        readonly Action<string> choose;
        readonly Action<Graphics, Rectangle, string> picture;
        readonly float k;
        readonly int perRow, cellH;
        bool several;                              // tiles that toggle independently (a tick marks the chosen ones)
        int hot = -1, cursor = -1;

        public ChoiceGrid(Look look, string[][] options, Func<string, bool> chosen, Action<string> choose, float k, int width,
                          int perRow = 0, int cellHeight = 0, Action<Graphics, Rectangle, string> picture = null)
        {
            this.look = look; this.options = options; this.chosen = chosen; this.choose = choose; this.k = k; this.picture = picture;
            this.perRow = look == Look.Strip ? options.Length : perRow > 0 ? perRow : options.Length;
            cellH = cellHeight > 0 ? cellHeight : look == Look.Strip ? 44 : look == Look.Dots ? 46 : 96;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Selectable, true);
            TabStop = true;
            BackColor = Theme.Cream;
            Cursor = Cursors.Hand;
            Width = width;
            int rows = (options.Length + this.perRow - 1) / this.perRow;
            switch (look)
            {
                case Look.Strip: Height = Px(cellH + 8); break;
                case Look.Dots: using (var nf = NoteFont()) Height = Px(cellH) + Px(4) + Ui.LineHeight(nf) + Px(4); break;   // «Đang chọn: …» with room under its marks
                default: Height = rows * Px(cellH) + (rows - 1) * Px(10); break;
            }
            Margin = new Padding(0, Px(2), 0, Px(6));
        }

        /// <summary>Lets several tiles be on at once.</summary>
        public ChoiceGrid Several() { several = true; return this; }

        int Px(double v) { return (int)Math.Round(v * k); }
        Font NoteFont() { return Fonts.Get("ui", Px(12.5f)); }

        Rectangle Cell(int i)
        {
            switch (look)
            {
                case Look.Strip:
                    int w = (Width - Px(8)) / options.Length;
                    return new Rectangle(Px(4) + i * w, Px(4), w, Px(cellH));
                case Look.Dots:
                    return new Rectangle(i * Px(cellH + 6), 0, Px(cellH), Px(cellH));
                default:
                    int gap = Px(10), tileW = (Width - gap * (perRow - 1)) / perRow;
                    return new Rectangle(i % perRow * (tileW + gap), i / perRow * (Px(cellH) + gap), tileW, Px(cellH));
            }
        }

        const TextFormatFlags Centred = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine;

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (look == Look.Strip)
                using (var track = Draw.Round(new RectangleF(0, 0, Width - 1, Px(cellH + 8)), Px(12)))
                using (var fill = new SolidBrush(Theme.Tray)) g.FillPath(fill, track);
            using (var font = Fonts.Get("uiSemi", Px(13)))
                for (int i = 0; i < options.Length; i++)
                {
                    bool on = chosen(options[i][0]);
                    if (look == Look.Strip) PaintSegment(g, i, on, font);
                    else if (look == Look.Dots) PaintDot(g, i, on);
                    else PaintTile(g, i, on, font);
                }
            PaintFocus(g);
            if (look == Look.Dots)
            {
                var current = options.FirstOrDefault(o => chosen(o[0]));
                if (current != null)
                    using (var f = NoteFont())
                        Ui.Text(g, "Đang chọn: " + current[1], f, Theme.Dim, new Rectangle(0, Px(cellH) + Px(4), Width, Ui.LineHeight(f)), TextFormatFlags.Left);
            }
        }

        void PaintSegment(Graphics g, int i, bool on, Font font)
        {
            var r = Cell(i);
            if (on || hot == i)
                using (var pill = Draw.Round(r, Px(9))) using (var b = new SolidBrush(on ? Color.White : Theme.Hover)) g.FillPath(b, pill);
            Ui.Text(g, options[i][1], font, on ? Theme.Green : Theme.Text, r, Centred);
        }

        void PaintDot(Graphics g, int i, bool on)
        {
            var r = Cell(i);
            using (var ink = new SolidBrush(Catalog.Hex(options[i][2]))) g.FillEllipse(ink, Rectangle.Inflate(r, -Px(5), -Px(5)));
            float ring = on ? Px(1.5) : Px(5);
            using (var edge = new Pen(on ? Theme.Green : Theme.LineStrong, on ? Px(3) : 1)) g.DrawEllipse(edge, RectangleF.Inflate(r, -ring, -ring));
        }

        void PaintTile(Graphics g, int i, bool on, Font font)
        {
            var r = Cell(i);
            using (var shape = Ui.Box(r, Px(14), true))
            {
                using (var fill = new SolidBrush(on ? Theme.GreenSoft : hot == i ? Theme.Paper : Color.White)) g.FillPath(fill, shape);
                using (var edge = new Pen(on ? Theme.Green : hot == i ? Theme.LineStrong : Theme.Line, on ? Px(2) : 1)) g.DrawPath(edge, shape);
            }
            var art = new Rectangle(r.X + Px(8), r.Y + Px(8), r.Width - Px(16), r.Height - Px(36));
            if (picture != null) picture(g, art, options[i][0]);
            if (several)
            {
                if (on) PaintTick(g, r);
                else using (var veil = new SolidBrush(Color.FromArgb(150, 255, 255, 255))) g.FillRectangle(veil, art);
            }
            Ui.Text(g, options[i][1], font, on ? Theme.Green : Theme.Text, new Rectangle(r.X + 2, r.Bottom - Px(27), r.Width - 4, Px(20)), Centred);
        }

        void PaintTick(Graphics g, Rectangle tile)
        {
            var badge = new RectangleF(tile.Right - Px(28), tile.Y + Px(8), Px(20), Px(20));
            using (var green = new SolidBrush(Theme.Green)) g.FillEllipse(green, badge);
            using (var pen = Geo.RoundPen(Color.White, Px(2)))
                g.DrawLines(pen, new[] { new PointF(badge.X + Px(5), badge.Y + Px(10.5)), new PointF(badge.X + Px(8.5), badge.Y + Px(14)), new PointF(badge.X + Px(15), badge.Y + Px(6.5)) });
        }

        void PaintFocus(Graphics g)
        {
            if (!Focused || cursor < 0 || !ShowFocusCues) return;
            var r = Rectangle.Inflate(Cell(cursor), -1, -1);
            float radius = look == Look.Dots ? r.Width / 2f : Px(look == Look.Strip ? 9 : 14);
            using (var ring = Ui.Box(r, radius, true)) using (var pen = new Pen(Theme.Yellow, Px(2.5))) g.DrawPath(pen, ring);
        }

        int At(Point p)
        {
            for (int i = 0; i < options.Length; i++) if (Cell(i).Contains(p)) return i;
            return -1;
        }

        void Pick(int i) { choose(options[i][0]); Invalidate(); }

        protected override void OnMouseMove(MouseEventArgs e) { int i = At(e.Location); if (i != hot) { hot = i; Invalidate(); } }
        protected override void OnMouseLeave(EventArgs e) { hot = -1; Invalidate(); }
        protected override void OnMouseClick(MouseEventArgs e) { int i = At(e.Location); if (i < 0) return; cursor = i; Focus(); Pick(i); }

        protected override bool IsInputKey(Keys key) { return key == Keys.Left || key == Keys.Right || key == Keys.Up || key == Keys.Down || base.IsInputKey(key); }

        protected override void OnGotFocus(EventArgs e)
        {
            if (cursor < 0) cursor = Math.Max(0, Array.FindIndex(options, o => chosen(o[0])));
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            int rowStep = look == Look.Tiles ? perRow : 1;
            int move = e.KeyCode == Keys.Left ? -1 : e.KeyCode == Keys.Right ? 1 : e.KeyCode == Keys.Up ? -rowStep : e.KeyCode == Keys.Down ? rowStep : 0;
            if (move != 0)
            {
                cursor = Math.Max(0, Math.Min(options.Length - 1, cursor + move));
                if (!several) Pick(cursor);   // a single choice follows the arrows, like radio buttons
                else Invalidate();
                e.Handled = true;
            }
            else if ((e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) && cursor >= 0) { Pick(cursor); e.Handled = true; }
            base.OnKeyDown(e);
        }
    }

    /// <summary>An on/off switch in the style of a phone toggle.</summary>
    class ToggleSwitch : Control
    {
        bool on;
        readonly float k;
        public event Action<bool> Toggled;

        public ToggleSwitch(bool value, float k)
        {
            on = value;
            this.k = k;
            Size = new Size((int)(54 * k), (int)(34 * k));
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Selectable, true);
            Cursor = Cursors.Hand;
            BackColor = Color.White;
            TabStop = true;
            AccessibleRole = AccessibleRole.CheckButton;
        }

        public bool Checked { get { return on; } set { on = value; Invalidate(); } }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            if (Focused && ShowFocusCues)
                using (var ring = Draw.Round(new RectangleF(1, 1, Width - 2, Height - 2), (Height - 2) / 2f)) using (var pen = new Pen(Theme.Yellow, 2 * k)) g.DrawPath(pen, ring);
            float m = 3 * k;
            var track = new RectangleF(m, m, Width - 2 * m, Height - 2 * m);
            using (var shape = Draw.Round(track, track.Height / 2f))
            using (var fill = new SolidBrush(on ? Theme.Green : Color.FromArgb(201, 193, 174))) g.FillPath(fill, shape);
            float knob = track.Height - 8 * k, x = on ? track.Right - knob - 4 * k : track.Left + 4 * k;
            using (var white = new SolidBrush(Color.White)) g.FillEllipse(white, x, track.Top + 4 * k, knob, knob);
        }

        void Flip()
        {
            on = !on;
            AccessibleDescription = on ? "Đang bật" : "Đang tắt";
            Invalidate();
            if (Toggled != null) Toggled(on);
        }

        protected override void OnClick(EventArgs e) { Focus(); Flip(); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { Flip(); e.Handled = true; }
            base.OnKeyDown(e);
        }
    }

    /// <summary>A box that records a new global shortcut. The app's shortcuts are paused while it has focus, so the old one can be typed.</summary>
    class ShortcutBox : TextBox
    {
        KeyCombo combo;
        readonly TeacherApp app;
        public event Action<KeyCombo> Changed;

        public ShortcutBox(KeyCombo initial, TeacherApp app)
        {
            this.app = app;
            combo = initial;
            ReadOnly = true;
            BackColor = Color.White;
            TextAlign = HorizontalAlignment.Center;
            Cursor = Cursors.Hand;
            ShortcutsEnabled = false;
            Text = combo.Display;
        }

        protected override void OnEnter(EventArgs e) { base.OnEnter(e); app.PauseShortcuts(true); Text = "Nhấn phím…"; }
        protected override void OnLeave(EventArgs e) { base.OnLeave(e); Text = combo.Display; app.PauseShortcuts(false); }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if ((keyData & Keys.KeyCode) == Keys.Tab) return base.ProcessCmdKey(ref msg, keyData);
            Take(keyData);
            return true;
        }

        protected override void OnKeyDown(KeyEventArgs e) { e.SuppressKeyPress = true; e.Handled = true; Take(e.KeyData); }

        static readonly Keys[] ModifierKeys_ = { Keys.ControlKey, Keys.Menu, Keys.ShiftKey, Keys.LWin, Keys.RWin };

        void Take(Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            if (ModifierKeys_.Contains(key)) return;   // wait for the real key
            uint mods = ((keyData & Keys.Control) != 0 ? Win32.Mod.Ctrl : 0)
                      | ((keyData & Keys.Alt) != 0 ? Win32.Mod.Alt : 0)
                      | ((keyData & Keys.Shift) != 0 ? Win32.Mod.Shift : 0)
                      | (Win32.KeyDown((int)Keys.LWin) || Win32.KeyDown((int)Keys.RWin) ? Win32.Mod.Win : 0);
            if (mods == 0)
            {
                if (key == Keys.Back || key == Keys.Delete) Accept(new KeyCombo(0, Keys.None));   // no shortcut at all
                else if (key == Keys.Escape) { Text = combo.Display; LetGo(); }
                else Text = "Cần kèm Ctrl, Alt, Shift hoặc Win";
                return;
            }
            Accept(new KeyCombo(mods, key));
        }

        void LetGo() { var form = FindForm(); if (form != null) form.ActiveControl = null; }

        void Accept(KeyCombo c)
        {
            combo = c;
            Text = c.Display;
            if (Changed != null) Changed(c);
            LetGo();
        }
    }
    /// <summary>The top of a settings page: the title and one short line on what it is for.</summary>
    class PageHeader : Control
    {
        readonly string title, sub;
        readonly float k;

        public PageHeader(string title, string sub, int width, float k)
        {
            this.title = title; this.sub = sub; this.k = k;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            BackColor = Theme.Cream;
            Width = width;
            using (var tf = TitleFont()) using (var sf = Ui.Caption(k)) Height = Ui.LineHeight(tf) + Px(12) + (sub == null ? 0 : Px(4) + Ui.LineHeight(sf));
            AccessibleName = title;
            AccessibleRole = AccessibleRole.Grouping;
        }

        int Px(double v) { return (int)Math.Round(v * k); }
        Font TitleFont() { return Fonts.Get("uiBold", 22 * k); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            using (var tf = TitleFont()) using (var sf = Ui.Caption(k))
            {
                int th = Ui.LineHeight(tf);
                Ui.Text(g, title, tf, Theme.Ink, new Rectangle(0, 0, Width, th), TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
                if (sub != null) Ui.Text(g, sub, sf, Theme.Dim, new Rectangle(0, th + Px(4), Width, Ui.LineHeight(sf)), TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            }
        }
    }

    /// <summary>
    /// Setting rows as on the approved design (27/11): a thin rule above each row, the title and at most one line of help on the left,
    /// a small control on the right. The help may end in a link («Xem chính sách»).
    /// </summary>
    class SettingsCard : Control
    {
        sealed class Line { public string Title, Desc, Link; public Action Open; public Control Control; public int Top, Height; }

        readonly List<Line> lines = new List<Line>();
        readonly float k;
        int hot = -1;
        bool overLink;

        public SettingsCard(int width, float k)
        {
            this.k = k;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            BackColor = Theme.Cream;
            Width = width;
            Height = 1;
        }

        int Px(double v) { return (int)Math.Round(v * k); }
        int TextWidth(Control c) { return Width - c.Width - Px(24); }

        public void AddRow(string title, string desc, Control control, string link = null, Action open = null)
        {
            if (desc == "") desc = null;
            var line = new Line { Title = title, Desc = desc, Link = link, Open = open, Control = control, Top = lines.Count == 0 ? 0 : lines[lines.Count - 1].Top + lines[lines.Count - 1].Height };
            using (var tf = Ui.ItemTitle(k)) using (var df = Ui.Caption(k))
            {
                int textH = Ui.LineHeight(tf) + (desc == null && link == null ? 0 : Px(3) + Ui.LineHeight(df));
                line.Height = Math.Max(textH + Px(24), control.Height + Px(16));   // ≥ 12 px clear above and below the text (YC-036)
            }
            lines.Add(line);
            control.BackColor = Theme.Cream;
            control.Location = new Point(Width - control.Width, line.Top + (line.Height - control.Height) / 2);
            if (control.AccessibleName == null) control.AccessibleName = title;
            control.MouseEnter += (s, e) => Hot(lines.IndexOf(line));
            Controls.Add(control);
            Height = line.Top + line.Height;
            Invalidate();
        }

        /// <summary>Changes the help line of the row holding <paramref name="control"/> (e.g. «4 dấu» after choosing stamps).</summary>
        public void SetDesc(Control control, string desc)
        {
            var l = lines.FirstOrDefault(x => x.Control == control);
            if (l != null) { l.Desc = desc; Invalidate(); }
        }

        /// <summary>Titles and help lines that do not fit on one line beside their control (the tests want none).</summary>
        public List<string> Overflowing()
        {
            var bad = new List<string>();
            using (var tf = Ui.ItemTitle(k)) using (var df = Ui.Caption(k))
                foreach (var l in lines)
                {
                    int w = TextWidth(l.Control);
                    if (Ui.Measure(l.Title, tf).Width > w) bad.Add(l.Title);
                    if (DescWidth(l, df) > w) bad.Add(l.Desc + (l.Link == null ? "" : " " + l.Link));
                }
            return bad;
        }

        /// <summary>
        /// Titles and help lines whose drawn rectangle is shorter than the text's own GDI height (bottom of g, y, ạ, ợ cut off);
        /// the rows draw in <see cref="Ui.LineHeight"/>, so the tests want none.
        /// </summary>
        public List<string> Clipped()
        {
            var bad = new List<string>();
            using (var tf = Ui.ItemTitle(k)) using (var df = Ui.Caption(k))
                foreach (var l in lines)
                {
                    if (Ui.LineHeight(tf) < Ui.Measure(l.Title, tf).Height) bad.Add(l.Title);
                    foreach (var s in new[] { l.Desc, l.Link }) if (s != null && Ui.LineHeight(df) < Ui.Measure(s, df).Height) bad.Add(s);
                    int textH = Ui.LineHeight(tf) + (l.Desc == null && l.Link == null ? 0 : Px(3) + Ui.LineHeight(df));
                    if (l.Height < textH) bad.Add(l.Title + " (hàng thấp hơn chữ)");
                }
            return bad;
        }

        /// <summary>
        /// Where each title and help line is drawn, for the pixel tests: { text, true = title, its rectangle, the row's
        /// top, the row's height, the text's width }.
        /// </summary>
        public List<object[]> TextBoxes()
        {
            var boxes = new List<object[]>();
            using (var tf = Ui.ItemTitle(k)) using (var df = Ui.Caption(k))
                foreach (var l in lines)
                {
                    int w = TextWidth(l.Control);
                    bool help = l.Desc != null || l.Link != null;
                    int y = l.Top + (l.Height - (Ui.LineHeight(tf) + (help ? Px(3) + Ui.LineHeight(df) : 0))) / 2;
                    boxes.Add(new object[] { l.Title, true, new Rectangle(0, y, w, Ui.LineHeight(tf)), l.Top, l.Height, w });
                    if (l.Desc != null) boxes.Add(new object[] { l.Desc, false, new Rectangle(0, y + Ui.LineHeight(tf) + Px(3), w, Ui.LineHeight(df)), l.Top, l.Height, w });
                }
            return boxes;
        }

        /// <summary>Every row as "title | help" (for the tests).</summary>
        public List<string> Rows() { return lines.Select(l => l.Title + " | " + (l.Desc ?? "") + (l.Link == null ? "" : " " + l.Link)).ToList(); }

        int DescWidth(Line l, Font df)
        {
            int w = l.Desc == null ? 0 : Ui.Measure(l.Desc, df).Width;
            if (l.Link != null) w += (w > 0 ? Px(5) : 0) + Ui.Measure(l.Link, df).Width;
            return w;
        }

        Rectangle LinkRect(Line l)
        {
            using (var tf = Ui.ItemTitle(k)) using (var df = Ui.Caption(k))
            {
                int y = l.Top + (l.Height - (Ui.LineHeight(tf) + Px(3) + Ui.LineHeight(df))) / 2 + Ui.LineHeight(tf) + Px(3);
                int x = l.Desc == null ? 0 : Ui.Measure(l.Desc, df).Width + Px(5);
                return new Rectangle(x, y, Ui.Measure(l.Link, df).Width, Ui.LineHeight(df));
            }
        }

        void Hot(int i) { if (i != hot) { hot = i; Invalidate(); } }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = lines.FindIndex(l => e.Y >= l.Top && e.Y < l.Top + l.Height);
            Hot(i);
            bool link = i >= 0 && lines[i].Link != null && LinkRect(lines[i]).Contains(e.Location);
            if (link != overLink) { overLink = link; Cursor = link ? Cursors.Hand : Cursors.Default; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            var l = lines.FirstOrDefault(x => x.Link != null && LinkRect(x).Contains(e.Location));
            if (l != null && l.Open != null) l.Open();
            base.OnMouseClick(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (!ClientRectangle.Contains(PointToClient(Cursor.Position))) Hot(-1);
            if (overLink) { overLink = false; Cursor = Cursors.Default; Invalidate(); }
            base.OnMouseLeave(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            if (hot >= 0) using (var tint = new SolidBrush(Theme.Paper)) g.FillRectangle(tint, 0, lines[hot].Top + 1, Width, lines[hot].Height - 1);
            var one = TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
            using (var tf = Ui.ItemTitle(k)) using (var df = Ui.Caption(k)) using (var rule = new Pen(Theme.Line, 1))
                foreach (var l in lines)
                {
                    int w = TextWidth(l.Control);
                    bool help = l.Desc != null || l.Link != null;
                    int y = l.Top + (l.Height - (Ui.LineHeight(tf) + (help ? Px(3) + Ui.LineHeight(df) : 0))) / 2;
                    g.DrawLine(rule, 0, l.Top, Width, l.Top);
                    Ui.Text(g, l.Title, tf, Theme.Ink, new Rectangle(0, y, w, Ui.LineHeight(tf)), one);
                    if (l.Desc != null) Ui.Text(g, l.Desc, df, Theme.Dim, new Rectangle(0, y + Ui.LineHeight(tf) + Px(3), w, Ui.LineHeight(df)), one);
                    if (l.Link != null)
                    {
                        var r = LinkRect(l);
                        using (var lf = new Font(df, overLink ? FontStyle.Underline : FontStyle.Regular))
                            Ui.Text(g, l.Link, lf, Theme.Green, r, TextFormatFlags.SingleLine);
                    }
                }
        }
    }

    /// <summary>A row of short choices side by side; the chosen one is filled green. Arrows move, a click picks.</summary>
    class SegmentedPick : Control
    {
        readonly string[] labels;
        readonly Action<int> set;
        readonly float k;
        readonly int[] widths;
        int sel, hot = -1;

        public SegmentedPick(string[] labels, int selected, Action<int> set, float k)
        {
            this.labels = labels; this.set = set; this.k = k;
            sel = Math.Max(0, Math.Min(labels.Length - 1, selected));
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Selectable, true);
            Font = Fonts.Get("ui", 13.5f * k);
            widths = labels.Select(l => Ui.Measure(l, Font).Width + Px(22)).ToArray();
            Size = new Size(widths.Sum() + 2, Px(32));
            Cursor = Cursors.Hand;
            TabStop = true;
            AccessibleRole = AccessibleRole.ComboBox;
            AccessibleDescription = labels[sel];
        }

        public int Selected { get { return sel; } }

        int Px(double v) { return (int)Math.Round(v * k); }

        Rectangle Cell(int i) { int x = 1 + widths.Take(i).Sum(); return new Rectangle(x, 1, widths[i], Height - 2); }

        void Pick(int i)
        {
            i = Math.Max(0, Math.Min(labels.Length - 1, i));
            if (i == sel) return;
            sel = i;
            AccessibleDescription = labels[sel];
            Invalidate();
            set(sel);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = -1;
            for (int j = 0; j < labels.Length; j++) if (Cell(j).Contains(e.Location)) i = j;
            if (i != hot) { hot = i; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { hot = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            Focus();
            for (int i = 0; i < labels.Length; i++) if (Cell(i).Contains(e.Location)) Pick(i);
            base.OnMouseClick(e);
        }

        protected override bool IsInputKey(Keys keyData) { return keyData == Keys.Left || keyData == Keys.Right || base.IsInputKey(keyData); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Left) { Pick(sel - 1); e.Handled = true; }
            else if (e.KeyCode == Keys.Right) { Pick(sel + 1); e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            bool ring = Focused && ShowFocusCues;
            using (var shape = Draw.Round(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), 8 * k))
            {
                using (var white = new SolidBrush(Color.White)) g.FillPath(white, shape);
                var saved = g.Save();
                g.SetClip(shape);
                for (int i = 0; i < labels.Length; i++)
                {
                    var r = Cell(i);
                    if (i == sel) using (var green = new SolidBrush(Theme.Board)) g.FillRectangle(green, r.X - 1, 0, r.Width + 1, Height);
                    else if (i == hot) using (var tint = new SolidBrush(Theme.Paper)) g.FillRectangle(tint, r);
                    if (i > 0 && i != sel && i - 1 != sel) using (var sep = new Pen(Theme.Line)) g.DrawLine(sep, r.X, Px(6), r.X, Height - Px(6));
                }
                g.Restore(saved);
                using (var edge = new Pen(ring ? Theme.Yellow : Theme.LineStrong, ring ? 2 * k : 1)) g.DrawPath(edge, shape);
            }
            for (int i = 0; i < labels.Length; i++)
                Ui.Text(g, labels[i], Font, i == sel ? Theme.Chalk : Theme.Ink, Cell(i), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
    }

    /// <summary>A small bordered button for a row («Chọn…», «Đặt lại», «Mở»).</summary>
    class ChipButton : Control
    {
        readonly float k;
        bool hover;

        public ChipButton(string text, float k)
        {
            this.k = k;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Selectable, true);
            Font = Fonts.Get("ui", 13.5f * k);
            Text = text;
            Size = new Size(Ui.Measure(text, Font).Width + (int)Math.Round(24 * k), (int)Math.Round(32 * k));
            Cursor = Cursors.Hand;
            TabStop = true;
            AccessibleRole = AccessibleRole.PushButton;
            AccessibleName = text;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnMouseDown(MouseEventArgs e) { Focus(); base.OnMouseDown(e); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { OnClick(EventArgs.Empty); e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            bool ring = Focused && ShowFocusCues;
            using (var shape = Draw.Round(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), 7 * k))
            using (var fill = new SolidBrush(hover ? Theme.Paper : Color.White))
            using (var edge = new Pen(ring ? Theme.Yellow : Theme.LineStrong, ring ? 2 * k : 1))
            {
                g.FillPath(fill, shape);
                g.DrawPath(edge, shape);
            }
            Ui.Text(g, Text, Font, Theme.Ink, ClientRectangle, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
    }

    /// <summary>One page in the left rail; the open page is filled green with chalk text.</summary>
    class RailItem : Control
    {
        readonly float k;
        bool selected, hover;

        public RailItem(string text, float k)
        {
            this.k = k;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Selectable, true);
            Text = text;
            Height = (int)Math.Round(44 * k);
            Cursor = Cursors.Hand;
            TabStop = true;
            AccessibleRole = AccessibleRole.PageTab;
            AccessibleName = text;
        }

        public bool Selected { get { return selected; } set { if (value != selected) { selected = value; Invalidate(); } } }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { OnClick(EventArgs.Empty); e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            if (selected || hover)
                using (var shape = Draw.Round(new RectangleF(0, 0, Width - 1, Height - 1), 9 * k)) using (var fill = new SolidBrush(selected ? Theme.Board : Theme.Hover)) g.FillPath(fill, shape);
            if (Focused && ShowFocusCues)
                using (var shape = Draw.Round(new RectangleF(1, 1, Width - 3, Height - 3), 9 * k)) using (var pen = new Pen(Theme.Yellow, 2 * k)) g.DrawPath(pen, shape);
            using (var f = Fonts.Get("uiBold", 17 * k))
                Ui.Text(g, Text, f, selected ? Theme.Chalk : Theme.Ink, new Rectangle((int)Math.Round(12 * k), 0, Width - (int)Math.Round(16 * k), Height),
                    TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
    }
}
