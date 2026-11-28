using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace PhanTrang
{
    /// <summary>
    /// A floating card above the slide and the board ("Đếm ngược", "Gọi tên", "Chia nhóm", "Thi đua"): a title strip
    /// to drag it by, a close button, owner-drawn buttons, and a corner to resize it (up to the whole screen, so the
    /// back row can read it). The picture inside is drawn by <see cref="ClassArt"/>.
    /// </summary>
    abstract class ClassCard : Form
    {
        protected sealed class Hit
        {
            public string Id, Label, Icon;
            public RectangleF Rect;
            public bool Primary, Off, Toggle;
        }

        protected readonly float k;
        protected readonly List<Hit> Hits = new List<Hit>();
        readonly Timer ticker = new Timer { Interval = 33 };
        readonly string icon, title;
        Hit hover, pressed;
        Rectangle normalBounds;
        public bool Big { get; private set; }

        public event Action<ClassCard> Closing2;

        protected int S(double v) { return (int)Math.Round(v * k); }
        protected int TitleH { get { return S(46); } }
        protected int Pad { get { return S(14); } }
        protected static double Now { get { return Clock.Now; } }

        protected ClassCard(string icon, string title, double scale, Size size)
        {
            this.icon = icon;
            this.title = title;
            k = (float)scale;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            DoubleBuffered = true;
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
            BackColor = Theme.Paper;
            Text = title;
            MinimumSize = new Size(S(280), S(220));
            ClientSize = new Size(S(size.Width), S(size.Height));
            ticker.Tick += (s, e) => { if (!Tick()) ticker.Stop(); Invalidate(); };
            HandleCreated += (s, e) => Ui.RoundWindow(Handle);
            Resize += (s, e) => { if (IsHandleCreated) Ui.RoundWindow(Handle); };
        }

        // ---- the class being taught (Gọi tên, Chia nhóm, Thi đua) ----

        /// <summary>Set by a card that works on the class list: the title strip then shows the class, and a click on it switches class.</summary>
        protected Func<bool> EditList;
        bool watching;

        /// <summary>Starts following the class being taught (call at the end of the subclass constructor).</summary>
        protected void FollowClass(Func<bool> editList)
        {
            EditList = editList;
            if (!watching) { watching = true; ClassBook.Changed += ClassChanged; }
        }

        void ClassChanged() { if (!IsDisposed) { OnClassChanged(); Invalidate(); } }

        /// <summary>Another class, a renamed class or a new list: the card takes the class's data again.</summary>
        protected virtual void OnClassChanged() { }

        string ChipText { get { return EditList == null ? null : ClassBook.CurrentName ?? "Chưa có lớp"; } }

        RectangleF ChipRect
        {
            get
            {
                if (EditList == null) return RectangleF.Empty;
                float w;
                using (var f = Fonts.Get("uiSemi", 13 * k)) w = Ui.Measure(ChipText, f).Width + S(36);
                w = Math.Min(w, Math.Max(S(70), ClientSize.Width * 0.4f));
                return new RectangleF(BigRect.X - S(8) - w, S(8), w, S(30));
            }
        }

        /// <summary>The class chip: its name and a small arrow, on the green strip.</summary>
        void PaintChip(Graphics g, bool hot)
        {
            var r = ChipRect;
            using (var p = Draw.Round(r, r.Height / 2))
            using (var b = new SolidBrush(Color.FromArgb(hot ? 70 : 40, 255, 255, 255)))
                g.FillPath(b, p);
            using (var f = Fonts.Get("uiSemi", 13 * k))
                Ui.Text(g, ChipText, f, Theme.Chalk, Rectangle.Round(new RectangleF(r.X + S(12), r.Y, r.Width - S(32), r.Height)), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            float cx = r.Right - S(15), cy = r.Y + r.Height / 2, a = S(4);
            using (var pen = new Pen(Theme.Chalk, Math.Max(1.4f, 1.6f * k)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(pen, new[] { new PointF(cx - a, cy - a / 2), new PointF(cx, cy + a / 2), new PointF(cx + a, cy - a / 2) });
        }

        void ShowClassMenu()
        {
            var r = ChipRect;
            ClassSwitcher.Show(this, new Point((int)r.Left, (int)r.Bottom + S(2)), k, EditList);
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        /// <summary>Keeps redrawing about 30 times a second while <see cref="Tick"/> returns true.</summary>
        protected void Animate() { if (!ticker.Enabled) ticker.Start(); }
        /// <summary>Called on every animation frame; false = nothing moves any more.</summary>
        protected virtual bool Tick() { return false; }

        protected Rectangle Body { get { return Rectangle.FromLTRB(Pad, TitleH + S(4), ClientSize.Width - Pad, ClientSize.Height - Pad); } }
        RectangleF CloseRect { get { return new RectangleF(ClientSize.Width - S(44), S(7), S(34), S(32)); } }
        RectangleF BigRect { get { return new RectangleF(ClientSize.Width - S(82), S(7), S(34), S(32)); } }

        /// <summary>The subclass lays out its buttons (into <see cref="Hits"/>) and paints its picture.</summary>
        protected abstract void LayoutHits(Rectangle body);
        protected abstract void PaintBody(Graphics g, Rectangle body);
        protected abstract void Pressed(string id);

        protected Hit Add(string id, string label, RectangleF r, bool primary = false, bool off = false)
        {
            var h = new Hit { Id = id, Label = label, Rect = r, Primary = primary, Off = off };
            Hits.Add(h);
            return h;
        }

        /// <summary>A row of buttons left to right in r, widths in proportion to the given weights; returns their rects.</summary>
        protected List<RectangleF> Row(RectangleF r, params float[] weights)
        {
            float gap = S(6), total = weights.Sum(), x = r.X, room = r.Width - gap * (weights.Length - 1);
            var list = new List<RectangleF>();
            foreach (var w in weights) { float bw = room * w / total; list.Add(new RectangleF(x, r.Y, bw, r.Height)); x += bw + gap; }
            return list;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(Theme.Paper);
            using (var pen = new Pen(Theme.Line, 1)) g.DrawRectangle(pen, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);

            // title strip
            using (var b = new SolidBrush(Theme.Green)) g.FillRectangle(b, 0, 0, ClientSize.Width, TitleH);
            int iconSize = S(26);
            if (!ClassArt.Icon(g, icon, new Rectangle(S(12), (TitleH - iconSize) / 2, iconSize, iconSize), Theme.Chalk, true))
                ToolIcons.Draw(g, icon, new Rectangle(S(12), (TitleH - iconSize) / 2, iconSize, iconSize), Theme.Chalk, true);
            using (var f = Fonts.Get("uiBold", 16 * k))
                Ui.Text(g, title, f, Theme.Chalk, new Rectangle(S(46), 0, (EditList != null ? (int)ChipRect.X : ClientSize.Width - S(94)) - S(46) - S(6), TitleH), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            if (EditList != null) PaintChip(g, hover != null && hover.Id == "#class");
            PaintTitleButton(g, BigRect, Big ? "shrink" : "grow", hover != null && hover.Id == "#big");
            PaintTitleButton(g, CloseRect, "close", hover != null && hover.Id == "#close");

            var body = Body;
            Hits.Clear();
            LayoutHits(body);
            PaintBody(g, body);
            foreach (var h in Hits) if (h.Label != null) PaintButton(g, h);

            // the corner to resize by
            using (var pen = new Pen(Theme.LineStrong, Math.Max(1, k * 1.5f)))
                for (int i = 1; i <= 3; i++) g.DrawLine(pen, ClientSize.Width - S(4) - S(4 * i), ClientSize.Height - S(4), ClientSize.Width - S(4), ClientSize.Height - S(4) - S(4 * i));
        }

        /// <summary>Close (✕), and grow / shrink: four corner marks pointing out or in.</summary>
        void PaintTitleButton(Graphics g, RectangleF r, string kind, bool hot)
        {
            if (hot) using (var p = Draw.Round(r, S(8))) using (var b = new SolidBrush(Color.FromArgb(50, 255, 255, 255))) g.FillPath(b, p);
            float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, s = S(7);
            using (var pen = new Pen(Theme.Chalk, Math.Max(1.6f, 1.8f * k)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                if (kind == "close") { g.DrawLine(pen, cx - s * 0.8f, cy - s * 0.8f, cx + s * 0.8f, cy + s * 0.8f); g.DrawLine(pen, cx + s * 0.8f, cy - s * 0.8f, cx - s * 0.8f, cy + s * 0.8f); return; }
                float a = kind == "grow" ? s : s * 0.35f;                               // how far the corner sits from the middle
                float arm = s * 0.55f * (kind == "grow" ? -1 : 1);                      // arms point back in (grow) or out (shrink)
                foreach (var d in new[] { new PointF(-1, -1), new PointF(1, -1), new PointF(1, 1), new PointF(-1, 1) })
                {
                    var tip = new PointF(cx + d.X * a, cy + d.Y * a);
                    g.DrawLines(pen, new[] { new PointF(tip.X + d.X * arm, tip.Y), tip, new PointF(tip.X, tip.Y + d.Y * arm) });
                }
            }
        }

        protected void PaintButton(Graphics g, Hit h)
        {
            bool hot = hover == h && !h.Off, down = pressed == h && hot;
            Color fill = h.Off ? Theme.Tray : h.Primary || h.Toggle ? (hot ? Color.FromArgb(44, 98, 78) : Theme.Green) : hot ? Theme.Hover : Color.White;
            Color ink = h.Off ? Theme.Dim : h.Primary || h.Toggle ? Theme.Chalk : Theme.Text;
            var r = down ? RectangleF.Inflate(h.Rect, -1, -1) : h.Rect;
            using (var p = Draw.Round(r, Math.Min(S(10), r.Height / 2)))
            {
                using (var b = new SolidBrush(fill)) g.FillPath(b, p);
                if (!h.Primary && !h.Toggle) using (var pen = new Pen(Theme.Line, 1)) g.DrawPath(pen, p);
            }
            float px = Math.Max(11 * k, Math.Min(r.Height * 0.42f, 20 * k));
            using (var f = Fonts.Get(h.Primary ? "uiBold" : "uiSemi", px))
                Ui.Text(g, h.Label, f, ink, Rectangle.Round(r), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }

        Hit HitAt(Point p)
        {
            if (CloseRect.Contains(p)) return new Hit { Id = "#close" };
            if (BigRect.Contains(p)) return new Hit { Id = "#big" };
            if (EditList != null && ChipRect.Contains(p)) return new Hit { Id = "#class" };
            for (int i = Hits.Count - 1; i >= 0; i--) if (Hits[i].Rect.Contains(p)) return Hits[i];
            return null;
        }

        static bool Same(Hit a, Hit b) { return a == b || (a != null && b != null && a.Id == b.Id && a.Rect == b.Rect); }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            var h = HitAt(e.Location);
            if (Same(h, hover)) return;
            hover = h;
            Cursor = h != null && !h.Off ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e) { hover = null; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { pressed = HitAt(e.Location); Invalidate(); } }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            var h = HitAt(e.Location);
            bool same = Same(h, pressed);
            pressed = null;
            Invalidate();
            if (e.Button != MouseButtons.Left || h == null || !same || h.Off) return;
            if (h.Id == "#close") { Close(); return; }
            if (h.Id == "#big") { ToggleBig(); return; }
            if (h.Id == "#class") { ShowClassMenu(); return; }
            Pressed(h.Id);
        }

        /// <summary>Whole work area (for the back row) and back.</summary>
        public void ToggleBig()
        {
            if (!Big)
            {
                normalBounds = Bounds;
                Bounds = Screen.FromControl(this).WorkingArea;
            }
            else Bounds = normalBounds;
            Big = !Big;
            Invalidate();
        }

        const int WmNcHitTest = 0x84, HtClient = 1, HtCaption = 2, HtBottomRight = 17;

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WmNcHitTest)
            {
                base.WndProc(ref m);
                if (m.Result.ToInt64() != HtClient) return;
                long lp = m.LParam.ToInt64();
                var p = PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
                if (p.X >= ClientSize.Width - S(22) && p.Y >= ClientSize.Height - S(22)) m.Result = (IntPtr)HtBottomRight;
                else if (p.Y < TitleH && !CloseRect.Contains(p) && !BigRect.Contains(p) && !(EditList != null && ChipRect.Contains(p))) m.Result = (IntPtr)HtCaption;
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            ticker.Stop();
            if (watching) { watching = false; ClassBook.Changed -= ClassChanged; }
            if (Closing2 != null) Closing2(this);
            base.OnFormClosed(e);
        }

        protected override void Dispose(bool disposing) { if (disposing) ticker.Dispose(); base.Dispose(disposing); }

        /// <summary>Text drawn centred in r (for small notes inside a card).</summary>
        protected void Note(Graphics g, string text, RectangleF r, float px, Color c)
        {
            using (var f = Fonts.Get("uiSemi", px))
                Ui.Text(g, text, f, c, Rectangle.Round(r), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }
    }

    // ---------------- Đếm ngược ----------------

    sealed class TimerCard : ClassCard
    {
        readonly Countdown clock = new Countdown(Settings.TimerSeconds);
        readonly Sounds sounds;
        bool rang;
        static readonly int[] Presets = { 30, 60, 120, 180, 300, 600, 900 };

        public TimerCard(double scale, Sounds sounds) : base("timer", "Đếm ngược", scale, new Size(420, 430)) { this.sounds = sounds; }

        /// <summary>Seconds left while the countdown runs, else -1 (for the badge on the bar's «Lớp học» button).</summary>
        public double SecondsLeft { get { return clock.Running ? clock.Remaining(Now) : -1; } }

        protected override void LayoutHits(Rectangle body)
        {
            float h = S(40), y2 = body.Bottom - h, y1 = y2 - h - S(8), y0 = y1 - h - S(8);
            var presets = Row(new RectangleF(body.X, y0, body.Width, h), 1, 1, 1, 1, 1, 1, 1);
            for (int i = 0; i < Presets.Length; i++)
            {
                int s = Presets[i];
                var b = Add("set:" + s, s < 60 ? s + "s" : s / 60 + "′", presets[i]);
                b.Toggle = Math.Abs(clock.Total - s) < 0.5 && !clock.Running;
            }
            var adjust = Row(new RectangleF(body.X, y1, body.Width, h), 1, 1, 1, 1);
            Add("add:-60", "− 1 phút", adjust[0]);
            Add("add:-10", "− 10s", adjust[1]);
            Add("add:10", "+ 10s", adjust[2]);
            Add("add:60", "+ 1 phút", adjust[3]);
            var main = Row(new RectangleF(body.X, y2, body.Width, h), 2, 1);
            bool ended = clock.Ended(Now);
            Add(clock.Running ? "pause" : "start", clock.Running ? "Tạm dừng" : ended ? "Đếm lại" : "Bắt đầu", main[0], true);
            Add("reset", "Đặt lại", main[1]);
        }

        protected override void PaintBody(Graphics g, Rectangle body)
        {
            float bottom = Hits.Count > 0 ? Hits.Min(h => h.Rect.Top) - S(10) : body.Bottom;
            var face = RectangleF.FromLTRB(body.X, body.Y + S(4), body.Right, bottom);
            double now = Now, left = clock.Remaining(now);
            ClassArt.PaintTimer(g, face, left, clock.Total, clock.Running, left <= 0, now);
        }

        protected override bool Tick()
        {
            double now = Now;
            if (clock.Running && clock.Ended(now))
            {
                clock.Pause(now);
                if (!rang) { rang = true; sounds.Bell(); }
                endedAt = now;
            }
            return clock.Running || now - endedAt < 6;   // a few seconds of the "Hết giờ!" animation
        }

        double endedAt = -100;

        protected override void Pressed(string id)
        {
            double now = Now;
            int colon = id.IndexOf(':');
            string kind = colon < 0 ? id : id.Substring(0, colon);
            int arg = colon < 0 ? 0 : int.Parse(id.Substring(colon + 1));
            switch (kind)
            {
                case "set": clock.Set(arg); Settings.TimerSeconds = arg; rang = false; break;
                case "add": clock.AddTime(arg, now); if (clock.Remaining(now) > 0) rang = false; break;
                case "start":
                    if (clock.Ended(now)) clock.Reset();
                    rang = false;
                    clock.Start(now);
                    break;
                case "pause": clock.Pause(now); break;
                case "reset": clock.Reset(); rang = false; break;
            }
            Animate();
            Invalidate();
        }
    }

    // ---------------- Gọi tên ----------------

    sealed class PickerCard : ClassCard
    {
        NamePicker picker;
        readonly Sounds sounds;
        readonly Func<bool> editList;
        string name;
        List<string> reel = new List<string>();
        double spinStart = -1;
        const double SpinTime = 2.2;

        public PickerCard(double scale, Sounds sounds, Func<bool> editList) : base("picker", "Gọi tên", scale, new Size(460, 400))
        {
            this.sounds = sounds;
            this.editList = editList;
            Reload();
            FollowClass(editList);
        }

        /// <summary>
        /// Takes the picker of the class being taught (after a switch or an edit). Each class keeps who has been
        /// called while the app runs; a changed list starts afresh.
        /// </summary>
        public void Reload()
        {
            var next = ClassBook.Picker();
            // each class keeps who was called last: back from 6C, the card shows it again (YC-029)
            if (next != picker) { picker = next; name = picker.Called.LastOrDefault(); reel.Clear(); spinStart = -1; }
            Invalidate();
        }

        protected override void OnClassChanged() { Reload(); }

        double Spin { get { return spinStart < 0 ? 1 : Math.Min(1, (Now - spinStart) / SpinTime); } }

        protected override void LayoutHits(Rectangle body)
        {
            float h = S(42), y = body.Bottom - h;
            var row = Row(new RectangleF(body.X, y, body.Width, h), 2, 1.4f, 1.2f);
            bool empty = picker.Count == 0;
            Add("spin", empty ? "Nhập danh sách" : "Quay", row[0], true, Spin < 1);
            Add("list", "Danh sách…", row[1]);
            Add("again", "Gọi lại", row[2], false, empty || picker.Called.Count == 0);
        }

        protected override void PaintBody(Graphics g, Rectangle body)
        {
            float bottom = Hits.Min(x => x.Rect.Top) - S(8), noteH = S(24);
            var card = RectangleF.FromLTRB(body.X, body.Y + S(4), body.Right, bottom - noteH);
            ClassArt.PaintNameCard(g, card, picker.Count == 0 ? null : name, Spin, reel, Now);
            string note = picker.Count == 0 ? "Chưa có danh sách lớp" : "Còn " + picker.Left + " / " + picker.Count + " bạn chưa được gọi";
            Note(g, note, new RectangleF(body.X, bottom - noteH, body.Width, noteH), 13 * k, Theme.Dim);
        }

        protected override bool Tick()
        {
            if (spinStart < 0) return false;
            if (Now - spinStart >= SpinTime) { spinStart = -1; sounds.Ting(); return true; }
            return true;
        }

        protected override void Pressed(string id)
        {
            switch (id)
            {
                case "spin":
                    if (picker.Count == 0) { if (editList()) Reload(); return; }
                    name = picker.Spin(18, out reel);   // the reel ends on the called name
                    spinStart = Now;
                    Animate();
                    break;
                case "list": if (editList()) Reload(); break;
                case "again": picker.Reset(); name = null; break;
            }
            Invalidate();
        }
    }

    // ---------------- Chia nhóm ----------------

    sealed class GroupsCard : ClassCard
    {
        readonly Func<bool> editList;
        readonly Action<IList<string>> toContest;
        readonly Random rng = Fair.NewRandom();
        List<List<string>> groups = new List<List<string>>();
        int count = Math.Max(2, Math.Min(12, Settings.GroupCount));
        double shuffledAt = -10;

        public GroupsCard(double scale, Func<bool> editList, Action<IList<string>> toContest) : base("groups", "Chia nhóm", scale, new Size(720, 520))
        {
            this.editList = editList;
            this.toContest = toContest;
            LoadGroups();
            FollowClass(editList);
        }

        /// <summary>The groups the class had last time (kept until «Chia lại» or a new list).</summary>
        void LoadGroups()
        {
            groups = ClassBook.Groups();
            if (groups.Count >= 2) count = Math.Min(12, groups.Count);
        }

        protected override void OnClassChanged() { LoadGroups(); }

        protected override void LayoutHits(Rectangle body)
        {
            float h = S(42), y = body.Bottom - h;
            var row = Row(new RectangleF(body.X, y, body.Width, h), 0.7f, 1.1f, 0.7f, 1.8f, 1.3f, 1.4f);
            Add("less", "−", row[0], false, count <= 2);
            Add(null, count + " nhóm", row[1]).Off = true;
            Add("more", "+", row[2], false, count >= 12);
            Add("split", groups.Count == 0 ? "Chia nhóm" : "Chia lại", row[3], true);
            Add("list", "Danh sách…", row[4]);
            Add("contest", "→ Thi đua", row[5], false, groups.Count == 0);
        }

        protected override void PaintBody(Graphics g, Rectangle body)
        {
            float bottom = Hits.Min(x => x.Rect.Top) - S(10);
            var area = RectangleF.FromLTRB(body.X, body.Y + S(4), body.Right, bottom);
            if (groups.Count == 0)
            {
                int n = ClassRoster.Load().Count;
                Note(g, n == 0 ? "Bấm “Danh sách…” để nhập tên học sinh" : n + " học sinh · chọn số nhóm rồi bấm Chia nhóm", area, 15 * k, Theme.Dim);
                return;
            }
            // the grid that gives each card the most room (cards a little wider than tall read best)
            int cols = 1;
            float best = -1;
            for (int c = 1; c <= groups.Count; c++)
            {
                int rws = (int)Math.Ceiling(groups.Count / (double)c);
                float cw = (area.Width - S(10) * (c - 1)) / c, chh = (area.Height - S(10) * (rws - 1)) / rws;
                float score = Math.Min(cw, chh * 1.4f);
                if (score > best) { best = score; cols = c; }
            }
            int rows = (int)Math.Ceiling(groups.Count / (double)cols);
            float gap = S(10), w = (area.Width - gap * (cols - 1)) / cols, ch = (area.Height - gap * (rows - 1)) / rows;
            double t = Now - shuffledAt;
            for (int i = 0; i < groups.Count; i++)
            {
                var r = new RectangleF(area.X + (i % cols) * (w + gap), area.Y + (i / cols) * (ch + gap), w, ch);
                // cards drop in one after another
                double appear = Math.Max(0, Math.Min(1, (t - i * 0.07) / 0.25));
                if (appear <= 0) continue;
                var st = g.Save();
                float lift = (float)((1 - appear) * S(24));
                g.TranslateTransform(0, -lift);
                ClassArt.PaintGroupCard(g, r, i, "Nhóm " + (i + 1), groups[i]);
                g.Restore(st);
            }
        }

        protected override bool Tick() { return Now - shuffledAt < groups.Count * 0.07 + 0.3; }

        protected override void Pressed(string id)
        {
            switch (id)
            {
                case "less": count = Math.Max(2, count - 1); Settings.GroupCount = count; break;
                case "more": count = Math.Min(12, count + 1); Settings.GroupCount = count; break;
                case "split":
                    var names = ClassRoster.Load();
                    if (names.Count == 0) { if (!editList()) return; names = ClassRoster.Load(); if (names.Count == 0) return; }
                    groups = Grouping.IntoGroups(names, count, rng);
                    try { ClassBook.SaveGroups(groups); } catch (Exception ex) { Log.Write("lưu nhóm: " + ex.Message); }
                    shuffledAt = Now;
                    Animate();
                    break;
                case "list": editList(); break;   // a new list drops the old groups (the class file says so)
                case "contest": toContest(Enumerable.Range(1, groups.Count).Select(i => "Nhóm " + i).ToList()); break;
            }
            Invalidate();
        }
    }

    // ---------------- Thi đua ----------------

    sealed class ContestCard : ClassCard
    {
        Contest contest;
        readonly Sounds sounds;
        int highlight = -1;
        double changedAt = -10;

        public ContestCard(double scale, Sounds sounds, IList<string> teams, Func<bool> editList) : base("contest", "Thi đua", scale, new Size(720, 460))
        {
            this.sounds = sounds;
            if (teams != null && teams.Count >= 2) UseTeams(teams);
            else LoadBoard();
            FollowClass(editList);
        }

        string classId;

        /// <summary>The board the class being taught had (its points stay until «Làm mới»), or numbered "Tổ" teams.</summary>
        void LoadBoard()
        {
            classId = ClassBook.CurrentId;
            contest = ClassBook.LoadContest() ?? Contest.Numbered(Settings.TeamCount, "Tổ");
            highlight = -1;
        }

        protected override void OnClassChanged() { if (ClassBook.CurrentId != classId) LoadBoard(); }

        void Keep()
        {
            try { ClassBook.SaveContest(contest); }
            catch (Exception ex) { Log.Write("lưu thi đua: " + ex.Message); }
        }

        public void UseTeams(IList<string> teams) { classId = ClassBook.CurrentId; contest = new Contest(teams); highlight = -1; Keep(); Invalidate(); }

        RectangleF Board(Rectangle body)
        {
            float bottom = body.Bottom - S(42) - S(10);
            return RectangleF.FromLTRB(body.X, body.Y + S(4), body.Right, bottom);
        }

        protected override void LayoutHits(Rectangle body)
        {
            var board = Board(body);
            int n = contest.Teams.Count;
            for (int i = 0; i < n; i++)
            {
                Add("plus:" + i, null, ClassArt.ScorePlusRect(board, n, i));
                Add("minus:" + i, null, ClassArt.ScoreMinusRect(board, n, i));
            }
            float h = S(42);
            var row = Row(new RectangleF(body.X, body.Bottom - h, body.Width, h), 0.7f, 1.1f, 0.7f, 1.3f, 1.3f);
            Add("less", "−", row[0], false, n <= 2);
            Add(null, n + " đội", row[1]).Off = true;
            Add("more", "+", row[2], false, n >= Contest.MaxTeams);
            Add("undo", "Hoàn tác", row[3], false, !contest.CanUndo);
            Add("zero", "Làm mới", row[4], false, contest.Scores.All(s => s == 0));
        }

        protected override void PaintBody(Graphics g, Rectangle body)
        {
            ClassArt.PaintScoreboard(g, Board(body), contest.Teams, contest.Scores, highlight, changedAt, Now);
        }

        protected override bool Tick() { return Now - changedAt < 1.2; }

        protected override void Pressed(string id)
        {
            int colon = id.IndexOf(':');
            string kind = colon < 0 ? id : id.Substring(0, colon);
            int arg = colon < 0 ? -1 : int.Parse(id.Substring(colon + 1));
            switch (kind)
            {
                case "plus": contest.Add(arg, 1); Mark(arg); sounds.Point(); break;
                case "minus": contest.Add(arg, -1); Mark(arg); break;
                case "undo": Mark(contest.Undo()); break;
                case "zero": contest.ResetScores(); highlight = -1; break;
                case "less":
                case "more":
                    int n = contest.Teams.Count + (kind == "more" ? 1 : -1);
                    Settings.TeamCount = n;
                    contest = Contest.Numbered(n, "Tổ");
                    highlight = -1;
                    break;
            }
            Keep();   // the class keeps its points until «Làm mới»
            Invalidate();
        }

        void Mark(int team) { highlight = team; changedAt = Now; Animate(); }
    }

    // ---------------- the class list ----------------

    /// <summary>
    /// The teacher's classes, one per name list: pick the class, type or paste its names (one per line), or read
    /// them from a .txt, .csv or Excel file. «Lưu» keeps the names and makes that class the one being taught.
    /// </summary>
    sealed class RosterWindow : Form
    {
        readonly TextBox box = new TextBox();
        readonly Label count = new Label();
        readonly ComboBox classes = new ComboBox();
        readonly RoundButton rename, remove;
        readonly float k;
        List<ClassInfo> list = new List<ClassInfo>();
        string classId;          // the class whose names are in the box (null: no class yet)
        bool dirty, filling;

        public RosterWindow(float k)
        {
            this.k = k;
            Text = "Danh sách lớp";
            AutoScaleMode = AutoScaleMode.None;
            Font = Ui.Body(k);
            BackColor = Theme.Cream;
            FormBorderStyle = FormBorderStyle.Sizable;
            MinimizeBox = MaximizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size((int)(520 * k), (int)(600 * k));
            int pad = (int)(14 * k), bh = (int)(40 * k);

            // the class: pick, add, rename, delete
            var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = (int)(56 * k), Padding = new Padding(pad, (int)(10 * k), pad, 0), FlowDirection = FlowDirection.LeftToRight, WrapContents = false, BackColor = Theme.Cream };
            var label = new Label { Text = "Lớp", AutoSize = false, Size = new Size((int)(36 * k), bh), TextAlign = ContentAlignment.MiddleLeft, ForeColor = Theme.Text };
            classes.DropDownStyle = ComboBoxStyle.DropDownList;
            classes.Font = Fonts.Get("uiSemi", 15 * k);
            classes.Width = (int)(150 * k);
            classes.Margin = new Padding(0, (int)(6 * k), (int)(6 * k), 0);
            classes.SelectedIndexChanged += (s, e) => Picked();
            var add = new RoundButton("+ Lớp mới", RoundButton.Kind.Secondary, k) { Height = bh, BackColor = Theme.Cream };
            rename = new RoundButton("Đổi tên", RoundButton.Kind.Secondary, k) { Height = bh, BackColor = Theme.Cream };
            remove = new RoundButton("Xoá lớp", RoundButton.Kind.Secondary, k) { Height = bh, BackColor = Theme.Cream };
            add.Click += (s, e) => AddClass();
            rename.Click += (s, e) => RenameClass();
            remove.Click += (s, e) => DeleteClass();
            top.Controls.AddRange(new Control[] { label, classes, add, rename, remove });

            var help = new Label { Text = "Mỗi dòng một tên. Dán từ Excel, Word hay Zalo đều được; số thứ tự tự bỏ đi.\nDanh sách chỉ lưu trên máy này.", AutoSize = false, Dock = DockStyle.Top, Height = (int)(52 * k), Padding = new Padding(pad, (int)(8 * k), pad, 0), ForeColor = Theme.Text };
            box.Multiline = true;
            box.ScrollBars = ScrollBars.Vertical;
            box.AcceptsReturn = true;
            box.WordWrap = false;
            box.Font = Fonts.Get("ui", 16 * k);
            box.Dock = DockStyle.Fill;
            box.TextChanged += (s, e) => { if (!filling) dirty = true; Count(); };

            var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = (int)(58 * k), Padding = new Padding(pad, (int)(10 * k), pad, 0), FlowDirection = FlowDirection.LeftToRight, BackColor = Theme.Cream };
            var open = new RoundButton("Mở tệp txt / Excel…", RoundButton.Kind.Secondary, k) { Size = new Size((int)(170 * k), bh), BackColor = Theme.Cream };
            var save = new RoundButton("Lưu", RoundButton.Kind.Primary, k) { Size = new Size((int)(90 * k), bh), BackColor = Theme.Cream };
            var cancel = new RoundButton("Đóng", RoundButton.Kind.Secondary, k) { Size = new Size((int)(80 * k), bh), BackColor = Theme.Cream };
            count.AutoSize = false; count.Size = new Size((int)(90 * k), bh); count.TextAlign = ContentAlignment.MiddleLeft; count.ForeColor = Theme.Dim;
            open.Click += (s, e) => OpenFile();
            save.Click += (s, e) => { if (SaveNames()) { DialogResult = DialogResult.OK; Close(); } };
            cancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            bar.Controls.AddRange(new Control[] { open, count, save, cancel });

            var host = new Panel { Dock = DockStyle.Fill, Padding = new Padding(pad, (int)(4 * k), pad, 0), BackColor = Theme.Cream };
            host.Controls.Add(box);
            Controls.Add(host);
            Controls.Add(bar);
            Controls.Add(help);
            Controls.Add(top);
            FillClasses(ClassBook.CurrentId);
        }

        /// <summary>Lists the classes and shows the names of 'select'.</summary>
        void FillClasses(string select)
        {
            filling = true;
            list = ClassBook.List();
            classes.Items.Clear();
            foreach (var c in list) classes.Items.Add(c.Name);
            if (list.Count == 0) classes.Items.Add(ClassBook.FirstName);   // made when the first names are saved
            int at = Math.Max(0, list.FindIndex(c => c.Id == select));
            classes.SelectedIndex = at;
            classId = list.Count == 0 ? null : list[at].Id;
            box.Text = string.Join("\r\n", ClassBook.Names(classId ?? "-"));
            rename.Enabled = remove.Enabled = classId != null;
            dirty = false;
            filling = false;
            Count();
        }

        /// <summary>Another class in the list: offer to keep the names typed for the one before.</summary>
        void Picked()
        {
            if (filling) return;
            int at = classes.SelectedIndex;
            if (at < 0 || at >= list.Count || list[at].Id == classId) return;
            string next = list[at].Id;
            if (!AskKeep()) { filling = true; classes.SelectedIndex = Math.Max(0, list.FindIndex(c => c.Id == classId)); filling = false; return; }
            FillClasses(next);
        }

        /// <summary>True to go on (the names were kept or the teacher let them go).</summary>
        bool AskKeep()
        {
            if (!dirty) return true;
            var answer = MessageBox.Show(this, "Lưu danh sách vừa sửa của lớp " + classes.Text + "?", Text, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (answer == DialogResult.Cancel) return false;
            return answer == DialogResult.No || SaveNames();
        }

        List<string> Names() { return ClassRoster.Clean(box.Lines); }
        void Count() { count.Text = Names().Count + " tên"; }

        bool SaveNames()
        {
            try
            {
                ClassBook.SaveNames(Names(), classId);
                if (classId != null) ClassBook.Switch(classId);
                else classId = ClassBook.CurrentId;
                dirty = false;
                return true;
            }
            catch (Exception ex)
            {
                Log.Write("lưu danh sách: " + ex.Message);
                MessageBox.Show(this, ex is System.IO.InvalidDataException ? ex.Message : "Không lưu được danh sách.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
        }

        void AddClass()
        {
            if (!AskKeep()) return;
            var made = ClassSwitcher.NewClass(this, k);
            if (made != null) FillClasses(made.Id);
            else FillClasses(classId);
        }

        void RenameClass()
        {
            if (classId == null) return;
            string name = NameDialog.Ask(this, k, "Đổi tên lớp", classes.Text);
            if (name == null) return;
            try { ClassBook.Rename(classId, name); Usage.Count("class.rename"); }
            catch (Exception ex) { ClassSwitcher.Problem(this, ex); return; }
            bool keep = dirty; string typed = box.Text;
            FillClasses(classId);
            if (keep) { box.Text = typed; dirty = true; }
        }

        void DeleteClass()
        {
            if (classId == null) return;
            var answer = MessageBox.Show(this, "Xoá lớp " + classes.Text + " và danh sách tên của lớp?\nKhông lấy lại được.", "Xoá lớp", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (answer != DialogResult.Yes) return;
            try { ClassBook.Delete(classId); Usage.Count("class.delete"); }
            catch (Exception ex) { ClassSwitcher.Problem(this, ex); return; }
            FillClasses(ClassBook.CurrentId);
        }

        void OpenFile()
        {
            using (var d = new OpenFileDialog { Filter = "Danh sách lớp (*.txt; *.csv; *.xlsx)|*.txt;*.csv;*.xlsx;*.xlsm|Tất cả tệp (*.*)|*.*", Title = "Mở danh sách lớp" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    var names = ClassRoster.FromFile(d.FileName);
                    box.Text = string.Join("\r\n", names);
                    Usage.Count("class.import");
                }
                catch (Exception ex)
                {
                    Log.Write("mở danh sách: " + ex.Message);
                    string why = ex is System.IO.InvalidDataException ? ex.Message : ex is System.IO.IOException ? "Tệp đang mở ở chương trình khác. Thầy cô đóng tệp rồi thử lại." : "Không đọc được tệp này.";
                    MessageBox.Show(this, why, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (DialogResult != DialogResult.OK && dirty && !AskKeep()) { e.Cancel = true; DialogResult = DialogResult.None; return; }
            base.OnFormClosing(e);
        }
    }

    /// <summary>Asks for a class name (new class or rename). Null if the teacher cancels.</summary>
    sealed class NameDialog : Form
    {
        readonly TextBox box = new TextBox();

        NameDialog(float k, string title, string name)
        {
            Text = title;
            AutoScaleMode = AutoScaleMode.None;
            Font = Ui.Body(k);
            BackColor = Theme.Cream;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = MaximizeBox = false;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size((int)(340 * k), (int)(150 * k));
            int pad = (int)(14 * k), bh = (int)(40 * k);
            var help = new Label { Text = "Tên lớp, ví dụ 6A", AutoSize = false, Location = new Point(pad, pad), Size = new Size(ClientSize.Width - 2 * pad, (int)(24 * k)), ForeColor = Theme.Text };
            box.Font = Fonts.Get("ui", 16 * k);
            box.MaxLength = ClassBook.MaxNameLength;
            box.Text = name ?? "";
            box.Location = new Point(pad, pad + (int)(28 * k));
            box.Width = ClientSize.Width - 2 * pad;
            box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Done(); }
                else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; DialogResult = DialogResult.Cancel; Close(); }
            };
            var ok = new RoundButton("Lưu", RoundButton.Kind.Primary, k) { Size = new Size((int)(90 * k), bh), BackColor = Theme.Cream };
            var cancel = new RoundButton("Huỷ", RoundButton.Kind.Secondary, k) { Size = new Size((int)(80 * k), bh), BackColor = Theme.Cream };
            cancel.Location = new Point(ClientSize.Width - pad - cancel.Width, ClientSize.Height - pad - bh);
            ok.Location = new Point(cancel.Left - (int)(8 * k) - ok.Width, cancel.Top);
            ok.Click += (s, e) => Done();
            cancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            Controls.AddRange(new Control[] { help, box, ok, cancel });
            Shown += (s, e) => { box.Focus(); box.SelectAll(); };
        }

        void Done()
        {
            if (ClassBook.CleanName(box.Text).Length == 0) { box.Focus(); return; }
            DialogResult = DialogResult.OK;
            Close();
        }

        public static string Ask(IWin32Window owner, float k, string title, string name)
        {
            using (var d = new NameDialog(k, title, name))
                return d.ShowDialog(owner) == DialogResult.OK ? ClassBook.CleanName(d.box.Text) : null;
        }
    }

    /// <summary>
    /// Switching the class being taught: the menu under the class name on a card (and, later, on the bar).
    /// Lists the classes (the one being taught is ticked), then «Lớp mới…» and «Sửa danh sách…».
    /// </summary>
    static class ClassSwitcher
    {
        /// <summary>
        /// Set by the app: shows a dialog over the board (the board pauses, stays below it, Esc is the dialog's). «Lớp mới…»
        /// of this menu goes through it; before, its name box opened under a live board that took the clicks and Esc (YC-029).
        /// The list editor does not use it: it already runs over the board.
        /// </summary>
        public static Func<Func<IWin32Window, ClassInfo>, ClassInfo> OverBoard;

        public static void Show(Control owner, Point at, float k, Func<bool> editList)
        {
            var menu = Menu(owner, k, editList);
            menu.Closed += (s, e) => { if (owner.IsHandleCreated) owner.BeginInvoke(new Action(menu.Dispose)); };
            menu.Show(owner, at);
        }

        public static ContextMenuStrip Menu(IWin32Window owner, float k, Func<bool> editList)
        {
            var menu = new ContextMenuStrip { Renderer = new PaperMenuRenderer(), Font = Fonts.Get("ui", 14 * k), ShowCheckMargin = true, ShowImageMargin = false };
            string current = ClassBook.CurrentId;
            foreach (var c in ClassBook.List())
            {
                string id = c.Id;
                var item = new ToolStripMenuItem(c.Name + "  ·  " + c.Count + " tên") { Checked = id == current };
                item.Click += (s, e) => { if (ClassBook.Switch(id)) Usage.Count("class.switch"); };
                menu.Items.Add(item);
            }
            if (menu.Items.Count > 0) menu.Items.Add(new ToolStripSeparator());
            var add = new ToolStripMenuItem("Lớp mới…");
            add.Click += (s, e) =>
            {
                var guard = OverBoard;   // the board steps back while the name is typed (YC-029)
                var made = guard != null ? guard(o => NewClass(o, k)) : NewClass(owner, k);
                if (made != null && editList != null) editList();
            };
            menu.Items.Add(add);
            var edit = new ToolStripMenuItem("Sửa danh sách…");
            edit.Click += (s, e) => { if (editList != null) editList(); };
            menu.Items.Add(edit);
            int v = (int)(5 * k);
            foreach (ToolStripItem i in menu.Items) if (i is ToolStripMenuItem) i.Padding = new Padding(0, v, 0, v);
            return menu;
        }

        /// <summary>Asks for a name and makes the class (it becomes the class being taught). Null if cancelled.</summary>
        public static ClassInfo NewClass(IWin32Window owner, float k)
        {
            string name = "";
            while (true)
            {
                name = NameDialog.Ask(owner, k, "Lớp mới", name);
                if (name == null) return null;
                try { var made = ClassBook.Create(name); Usage.Count("class.add"); return made; }
                catch (Exception ex) { if (!Problem(owner, ex)) return null; }
            }
        }

        /// <summary>Tells the teacher what went wrong. True if it is worth trying again (a name problem).</summary>
        public static bool Problem(IWin32Window owner, Exception ex)
        {
            bool named = ex is System.IO.InvalidDataException;
            if (!named) Log.Write("lớp: " + ex.Message);
            MessageBox.Show(owner, named ? ex.Message : "Không lưu được. Thầy cô thử lại.", "Lớp học", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return named && !ex.Message.StartsWith("Đã đủ");
        }
    }
}
