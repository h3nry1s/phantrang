using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PhanTrang
{
    /// <summary>"Gõ lên bảng": type with the keyboard, the line appears on the board in a handwriting font.
    /// Enter = next line. Maths signs come from the symbol row or from short cuts (^2 → ², >= → ≥, sqrt → √).
    /// Floats above the toolbar while the Gõ chữ tool is on.</summary>
    class TypePanel : Form
    {
        public const int PanelW = 1060;
        readonly TextBox box = new TextBox();
        RoundButton newLine, removeLast, close;
        readonly TypeBar bar;
        readonly SymbolRow symbols;
        readonly float k;
        bool replacing;
        public event Action<string> TextTyped;
        public event Action Commit, RemoveLast, CloseRequested, LookChanged;
        /// <summary>The teacher finished dragging the panel somewhere else.</summary>
        public event Action Moved;
        /// <summary>The teacher finished resizing it by the corner: the new width as a share of the usual one.</summary>
        public event Action<double> Resized;
        /// <summary>The size setting this panel was built with.</summary>
        public readonly double SizeSetting;
        Size builtSize;
        /// <summary>Height at 100 %: 132 with the «Ký hiệu toán» row hidden (the default), 180 with it (YC-053).</summary>
        public const int HeightOff = 132, HeightOn = 180;
        public static int PanelH(bool symbols) { return symbols ? HeightOn : HeightOff; }
        /// <summary>Height per width now (resizing by the corner keeps it).</summary>
        double Aspect { get { return PanelH(bar != null && bar.SymbolsOn) / (double)PanelW; } }
        RECT work;   // the work area given to Open: the panel stays inside it when it grows
        int barTop, barBottom;   // the toolbar band given to Open: a panel above the bar grows upwards, never under it (YC-055)

        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, IntPtr pid);
        [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool attach);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string l);

        int S(double v) { return (int)Math.Round(v * k); }

        public TypePanel(double scale, double sizeSetting = 1)
        {
            k = (float)scale;
            SizeSetting = sizeSetting;
            // a borderless floating strip that stays above the slide and the board, not in the taskbar
            SuspendLayout();
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            DoubleBuffered = true;
            BackColor = Theme.Paper;
            Font = Ui.Body(k);
            bool symbolsOn = Settings.TypeSymbols;
            ClientSize = new Size(S(PanelW), S(PanelH(symbolsOn)));

            // the buttons sit at the right end of the first row; the text field fills the space before them
            int buttonsLeft = PanelW - 14 - 124 - 10 - 116 - 10 - 68;
            var host = new InputHost(k) { Location = new Point(S(176), S(14)), Size = new Size(S(buttonsLeft - 12 - 176), S(44)) };
            box.BorderStyle = BorderStyle.None;
            box.BackColor = Color.White;
            box.Font = Fonts.Get("ui", 18 * k);
            box.AutoSize = false;   // the automatic height cut off the tails of g, p, q, y
            box.SetBounds(S(14), (host.Height - S(30)) / 2, host.Width - S(28), S(30));
            int btnX = buttonsLeft;
            box.KeyDown += (s, e) =>
            {
                // Alt+↓ opens the font list, like a box in Word; while a list is open ↑ ↓ Enter Esc go to it
                if (e.Alt && e.KeyCode == Keys.Down) { e.SuppressKeyPress = true; bar.OpenList("font"); return; }
                if (bar.ListKey(e.KeyCode)) { e.SuppressKeyPress = true; return; }
                Action raise = e.KeyCode == Keys.Enter ? Commit : e.KeyCode == Keys.Escape ? CloseRequested : null;
                if (e.KeyCode != Keys.Enter && e.KeyCode != Keys.Escape) return;
                e.SuppressKeyPress = true;
                if (raise != null) raise();
            };
            box.TextChanged += (s, e) =>
            {
                if (!replacing) AutoReplace();
                if (TextTyped != null) TextTyped(box.Text);
            };
            box.HandleCreated += (s, e) => SendMessage(box.Handle, 0x1501 /* EM_SETCUEBANNER */, (IntPtr)1, "Gõ chữ rồi nhấn Enter.  Gõ tắt: ^2 thành ²,  >= thành ≥,  sqrt thành √");
            host.Controls.Add(box);
            host.Click += (s, e) => box.Focus();
            Controls.Add(host);

            newLine = Place(new RoundButton("Xuống dòng ↵", RoundButton.Kind.Primary, k), S(btnX), S(124));
            removeLast = Place(new RoundButton("Xoá dòng cuối", RoundButton.Kind.Secondary, k), S(btnX + 134), S(116));
            close = Place(new RoundButton("Đóng", RoundButton.Kind.Secondary, k), S(btnX + 260), S(68));
            newLine.Click += (s, e) => { if (Commit != null) Commit(); box.Focus(); };
            removeLast.Click += (s, e) => { if (RemoveLast != null) RemoveLast(); box.Focus(); };
            close.Click += (s, e) => { if (CloseRequested != null) CloseRequested(); };

            bar = new TypeBar(k) { Location = new Point(S(14), S(68)), Size = new Size(S(PanelW - 28), S(TypeBar.BarH)), SymbolsOn = symbolsOn };
            bar.Changed += () => { if (LookChanged != null) LookChanged(); box.Focus(); };
            bar.ListClosed += () => box.Focus();
            bar.SymbolsToggled += () => SetSymbols(!bar.SymbolsOn);
            Controls.Add(bar);

            symbols = new SymbolRow(k) { Location = new Point(S(14), S(128)), Size = new Size(S(PanelW - 28), S(38)), Visible = symbolsOn };
            symbols.Picked += sym => { box.SelectedText = sym; box.Focus(); };
            Controls.Add(symbols);

            HandleCreated += (s, e) => Ui.RoundWindow(Handle);
            Paint += (s, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var pen = new Pen(Theme.Line, 1)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
                ToolIcons.Draw(g, "type", new Rectangle(S(16), S(18), S(24), S(24)), Theme.Green, false);
                // the corner grip for resizing
                using (var pen = new Pen(Theme.LineStrong, Math.Max(1, k * 1.5f)))
                    for (int i = 1; i <= 3; i++) g.DrawLine(pen, Width - S(4) - S(4 * i), Height - S(4), Width - S(4), Height - S(4) - S(4 * i));
                using (var f = Ui.ItemTitle(k)) Ui.Text(g, "Gõ lên bảng", f, Theme.Green, new Rectangle(S(48), S(13), S(128), S(22)), TextFormatFlags.Left);
                using (var f = Ui.Caption(k)) Ui.Text(g, "Enter: xuống dòng", f, Theme.Dim, new Rectangle(S(48), S(35), S(128), S(20)), TextFormatFlags.Left);
            };
            ResumeLayout(false);
            builtSize = Size;
            ResizeEnd += (s, e) =>
            {
                if (Size != builtSize) { if (Resized != null) Resized(Width / (double)builtSize.Width); }
                else if (Moved != null) Moved();
            };
        }

        const int WmNcHitTest = 0x84, WmSizing = 0x214, HtClient = 1, HtCaption = 2, HtBottomRight = 17;

        /// <summary>
        /// Any empty part of the panel (its title, the gaps between rows) moves it, like a title bar; the bottom right
        /// corner resizes it. While resizing the height follows the width, so the panel keeps its shape.
        /// </summary>
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WmNcHitTest)
            {
                base.WndProc(ref m);
                if (m.Result.ToInt64() != HtClient) return;
                long lp = m.LParam.ToInt64();
                var p = PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
                m.Result = (IntPtr)(p.X >= Width - S(22) && p.Y >= Height - S(22) ? HtBottomRight : HtCaption);
                return;
            }
            if (m.Msg == WmSizing)
            {
                var r = (RECT)Marshal.PtrToStructure(m.LParam, typeof(RECT));
                int w = Math.Max((int)(builtSize.Width * 0.5), r.Right - r.Left);
                r.Right = r.Left + w;
                r.Bottom = r.Top + (int)Math.Round(w * Aspect);
                Marshal.StructureToPtr(r, m.LParam, false);
                m.Result = (IntPtr)1;
                return;
            }
            base.WndProc(ref m);
        }

        void AutoReplace()
        {
            string text; int caret;
            if (!MathInput.Apply(box.Text, box.SelectionStart, out text, out caret)) return;
            replacing = true;
            box.Text = text;
            box.SelectionStart = caret;
            replacing = false;
        }

        RoundButton Place(RoundButton b, int x, int w)
        {
            b.Location = new Point(x, S(14));
            b.Size = new Size(w, Math.Max(box.Height, S(44)));
            b.BackColor = Theme.Paper;
            Controls.Add(b);
            return b;
        }

        public string Typed { get { return box.Text; } }
        public void ClearText() { box.Text = ""; }

        public void SetText(string text) { box.Text = text ?? ""; box.Select(box.TextLength, 0); }

        /// <summary>
        /// Shows the panel and takes the keyboard from the presentation app. It goes where the teacher last dragged
        /// it; otherwise next to the toolbar, moving to the other half of the screen when it would cover the line
        /// being written (caretTop..caretBottom, screen pixels).
        /// </summary>
        public void Open(RECT work, int toolbarTop, int toolbarBottom, int caretTop, int caretBottom)
        {
            this.work = work;
            barTop = toolbarTop; barBottom = toolbarBottom;
            Fonts.PrepareInstalled();   // the «Phông trên máy» list, built in the background before the font list opens (YC-054)
            Location = BarPlace.TypingPanel(work, Size, Settings.TypePanelX, Settings.TypePanelY, toolbarTop, toolbarBottom, caretTop, caretBottom, S(10), S(8));
            if (!Visible) Show();
            TakeFocus();
        }

        /// <summary>
        /// Windows only lets the program the user is working in (the slide show) give the keyboard away. Joining its
        /// input queue for a moment makes this panel count as part of it, so it may come to the front.
        /// </summary>
        public void TakeFocus()
        {
            uint mine = Win32.GetCurrentThreadId();
            IntPtr front = GetForegroundWindow();
            uint theirs = front == IntPtr.Zero ? 0 : GetWindowThreadProcessId(front, IntPtr.Zero);
            bool joined = theirs != 0 && theirs != mine && AttachThreadInput(mine, theirs, true);
            try
            {
                SetForegroundWindow(Handle);
                BringWindowToTop(Handle);
            }
            finally
            {
                if (joined) AttachThreadInput(mine, theirs, false);
            }
            Activate();
            box.Focus();
            box.Select(box.TextLength, 0);
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override void OnVisibleChanged(EventArgs e)
        {
            if (!Visible) bar.CloseList();   // a list never stays open without its panel
            base.OnVisibleChanged(e);
        }
        public void Refresh2() { bar.Invalidate(); }

        /// <summary>The board typed on is «Vở ô li» with lines on: the sizes read in ô li (YC-052).</summary>
        public void SetOli(bool on) { if (bar.Oli != on) { bar.Oli = on; bar.Invalidate(); } }

        public bool SymbolsShown { get { return bar.SymbolsOn; } }

        /// <summary>
        /// Shows or hides the «Ký hiệu toán» row (remembered). The panel grows or shrinks from its top left corner;
        /// a panel above the toolbar keeps its bottom instead, so the new row never goes under the bar (YC-055).
        /// It stays inside the work area; what is typed stays.
        /// </summary>
        public void SetSymbols(bool on)
        {
            Settings.TypeSymbols = on;
            bar.SymbolsOn = on;
            symbols.Visible = on;
            int oldTop = Top, oldBottom = Bottom;
            ClientSize = new Size(ClientSize.Width, (int)Math.Round(ClientSize.Width * Aspect));
            builtSize = Size;
            Top = BarPlace.Regrow(oldTop, oldBottom, Height, work.Top, work.Bottom, barTop, barBottom, S(10));
            bar.Invalidate();
            Invalidate();
            if (Visible) box.Focus();
        }
    }

    /// <summary>White rounded field around the text box (the box itself has no border).</summary>
    class InputHost : Panel
    {
        readonly float k;
        public InputHost(float k) { this.k = k; DoubleBuffered = true; BackColor = Theme.Paper; Cursor = Cursors.IBeam; }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float line = Math.Max(1, (int)Math.Round(2 * k));
            using (var field = Ui.Box(new RectangleF(0, 0, Width, Height), Ui.RadiusSmall * k, true))
            using (var white = new SolidBrush(Color.White))
            using (var green = new Pen(Theme.Green, line))
            {
                e.Graphics.FillPath(white, field);
                e.Graphics.DrawPath(green, field);
            }
        }
    }

    /// <summary>One click puts a maths sign at the caret. Hover shows its name and the typed short cut.</summary>
    class SymbolRow : Control
    {
        static readonly string[][] Signs =
        {
            new[] { "²", "bình phương (gõ ^2)" }, new[] { "³", "lập phương (gõ ^3)" }, new[] { "√", "căn bậc hai (gõ sqrt)" },
            new[] { "π", "số pi" }, new[] { "±", "cộng trừ (gõ +-)" }, new[] { "×", "nhân (gõ *)" }, new[] { "÷", "chia" },
            new[] { "≠", "khác (gõ !=)" }, new[] { "≈", "xấp xỉ (gõ ~~)" }, new[] { "≤", "bé hơn hoặc bằng (gõ <=)" },
            new[] { "≥", "lớn hơn hoặc bằng (gõ >=)" }, new[] { "∞", "vô cực" }, new[] { "°", "độ (gõ ^o)" }, new[] { "∠", "góc" },
            new[] { "△", "tam giác" }, new[] { "⊥", "vuông góc" }, new[] { "∥", "song song" }, new[] { "∈", "thuộc" },
            new[] { "⊂", "tập con" }, new[] { "∪", "hợp" }, new[] { "∩", "giao" }, new[] { "→", "mũi tên (gõ ->)" },
            new[] { "⇒", "suy ra (gõ =>)" }, new[] { "α", "an-pha" }, new[] { "Δ", "đen-ta" }, new[] { "½", "một phần hai" },
        };

        readonly float k;
        readonly ToolTip tip = new ToolTip { InitialDelay = 300, ReshowDelay = 100 };
        int hover = -1;
        public event Action<string> Picked;

        public SymbolRow(float k)
        {
            this.k = k;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            BackColor = Theme.Paper;
            Cursor = Cursors.Hand;
        }

        int S(double v) { return (int)Math.Round(v * k); }
        int Lead { get { return 0; } }   // no heading: the «Ký hiệu toán» switch above names the row (YC-053)
        int KeyW { get { return Math.Max(S(28), (Width - Lead) / Signs.Length - S(3)); } }

        Rectangle KeyRect(int i) { return new Rectangle(Lead + i * (KeyW + S(3)), 0, KeyW, Height - 1); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var sym = new Font("Segoe UI Symbol", S(17), FontStyle.Regular, GraphicsUnit.Pixel))
                for (int i = 0; i < Signs.Length; i++)
                {
                    var r = KeyRect(i);
                    using (var p = Ui.Box(r, S(8), true))
                    {
                        using (var b = new SolidBrush(hover == i ? Theme.GreenSoft : Color.White)) g.FillPath(b, p);
                        using (var pen = new Pen(hover == i ? Theme.Green : Theme.Line, 1)) g.DrawPath(pen, p);
                    }
                    Ui.Text(g, Signs[i][0], sym, hover == i ? Theme.Green : Theme.Ink, r, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                }
        }

        int Hit(Point p) { for (int i = 0; i < Signs.Length; i++) if (KeyRect(i).Contains(p)) return i; return -1; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = Hit(e.Location);
            if (h == hover) return;
            hover = h;
            tip.SetToolTip(this, h >= 0 ? Signs[h][0] + "  " + Signs[h][1] : null);
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); }
        protected override void OnMouseClick(MouseEventArgs e) { int h = Hit(e.Location); if (h >= 0 && Picked != null) Picked(Signs[h][0]); }
        protected override void Dispose(bool disposing) { if (disposing) tip.Dispose(); base.Dispose(disposing); }
    }

    /// <summary>
    /// The second row of «Gõ lên bảng», like the font bar of Word (YC-053, canvas approved 02/12): the font box (each
    /// name in its own font), the size box, A▲ A▼, the chalk colours and the «Ký hiệu toán» switch. Owner-drawn; the
    /// two boxes open a <see cref="ChoiceDrop"/>, a drop-down of ours like the toolbar menus (YC-035), not a ComboBox.
    /// </summary>
    class TypeBar : Control
    {
        readonly float k;
        readonly ToolTip tip = new ToolTip { InitialDelay = 400, ReshowDelay = 100 };
        string hover;
        ChoiceDrop drop;
        string dropFor;
        /// <summary>Sizes named in ô li («2 ô li»): typing on «Vở ô li» (YC-052).</summary>
        public bool Oli;
        /// <summary>The «Ký hiệu toán» row is shown.</summary>
        public bool SymbolsOn;
        /// <summary>Font, size or colour changed.</summary>
        public event Action Changed;
        /// <summary>The «Ký hiệu toán» switch was pressed.</summary>
        public event Action SymbolsToggled;
        /// <summary>A list closed (chosen or not): the text field takes the keyboard back.</summary>
        public event Action ListClosed;

        public TypeBar(float scale)
        {
            k = scale;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            BackColor = Theme.Paper;
            Cursor = Cursors.Hand;
        }

        int S(double v) { return (int)Math.Round(v * k); }

        static readonly string[] ChalkColors = { "white", "yellow", "pink", "blue", "red", "purple" };

        // ---- layout at 100 % (the canvas): x from the bar's left, controls 44 tall ----
        public const int BarH = 50, BoxH = 44, FontBoxW = 260, SizeBoxW = 130, StepW = 44, ArrowW = 36, DotStep = 34, DotSize = 26, SymbolsW = 176;
        public const string SymbolsLabel = "Ký hiệu toán";

        /// <summary>Every part of the bar at scale k for a bar 'width' wide: "font", "size", "up", "down", "ink:&lt;id&gt;", "symbols".</summary>
        public static List<KeyValuePair<string, Rectangle>> Parts(float k, int width)
        {
            Func<double, int> s = v => (int)Math.Round(v * k);
            int top = s((BarH - BoxH) / 2.0), h = s(BoxH);
            var list = new List<KeyValuePair<string, Rectangle>>();
            int x = 0;
            list.Add(new KeyValuePair<string, Rectangle>("font", new Rectangle(x, top, s(FontBoxW), h))); x += s(FontBoxW) + s(10);
            list.Add(new KeyValuePair<string, Rectangle>("size", new Rectangle(x, top, s(SizeBoxW), h))); x += s(SizeBoxW) + s(10);
            list.Add(new KeyValuePair<string, Rectangle>("up", new Rectangle(x, top, s(StepW), h))); x += s(StepW) + s(8);
            list.Add(new KeyValuePair<string, Rectangle>("down", new Rectangle(x, top, s(StepW), h))); x += s(StepW) + s(18);
            foreach (var c in ChalkColors)
            {
                list.Add(new KeyValuePair<string, Rectangle>("ink:" + c, new Rectangle(x, top + (h - s(DotStep)) / 2, s(DotStep), s(DotStep))));
                x += s(DotStep);
            }
            list.Add(new KeyValuePair<string, Rectangle>("symbols", new Rectangle(width - s(SymbolsW), top, s(SymbolsW), h)));
            return list;
        }

        /// <summary>
        /// The size one step bigger (dir 1) or smaller (-1); the same one at the ends. An ô li size steps through the ô li sizes
        /// (½ · 1 · 2 · 4, YC-057), any other through Nhỏ … Rất to.
        /// </summary>
        public static string StepSize(string size, int dir)
        {
            var list = Catalog.IsOliSize(size) ? Catalog.OliSizes : Catalog.TextSizes;
            int i = Array.FindIndex(list, r => r[0] == size);
            if (i < 0) i = 1;
            return list[Math.Max(0, Math.Min(list.Length - 1, i + dir))][0];
        }

        /// <summary>The size chosen for the board typed on: its own on «Vở ô li» (YC-057), the usual one elsewhere.</summary>
        public static string ChosenSize(bool oli) { return oli ? Settings.OliSize : Settings.TextSize; }

        /// <summary>The size's name in the size box: «Vừa», or «2 ô li» on «Vở ô li».</summary>
        public static string SizeName(string size, bool oli) { return oli ? Catalog.OliSizeLabel(size, false) : Catalog.Label(Catalog.TextSizes, size); }

        static Rectangle PartOf(List<KeyValuePair<string, Rectangle>> parts, string id) { foreach (var p in parts) if (p.Key == id) return p.Value; return Rectangle.Empty; }

        /// <summary>Size of the font name in the font box at 100 %.</summary>
        public const float FaceNamePx = 17;

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var parts = Parts(k, Width);
            string font = Settings.TextFont, size = ChosenSize(Oli);

            // the font box: the name in its own font
            var fr = PartOf(parts, "font");
            DropBox(g, fr, dropFor == "font", hover == "font");
            using (var face = Fonts.Get(font, FitFace(font, fr)))
                Ui.Text(g, Catalog.FontName(font), face, Theme.Ink, new Rectangle(fr.X + S(14), fr.Y, fr.Width - S(ArrowW) - S(18), fr.Height), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

            var sr = PartOf(parts, "size");
            DropBox(g, sr, dropFor == "size", hover == "size");
            using (var f = Fonts.Get("ui", 15 * k))
                Ui.Text(g, SizeName(size, Oli), f, Theme.Ink, new Rectangle(sr.X + S(14), sr.Y, sr.Width - S(ArrowW) - S(16), sr.Height), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

            bool canUp = StepSize(size, 1) != size, canDown = StepSize(size, -1) != size;
            Step(g, PartOf(parts, "up"), "▲", 17, canUp, hover == "up");
            Step(g, PartOf(parts, "down"), "▼", 14, canDown, hover == "down");

            foreach (var c in ChalkColors)
            {
                var r = PartOf(parts, "ink:" + c);
                var dot = new Rectangle(r.X + (r.Width - S(DotSize)) / 2, r.Y + (r.Height - S(DotSize)) / 2, S(DotSize), S(DotSize));
                bool on = Settings.InkChoice == c;
                using (var b = new SolidBrush(Catalog.InkColorOf(c))) g.FillEllipse(b, dot);
                using (var p = new Pen(on ? Theme.Green : hover == "ink:" + c ? Theme.Green : Theme.LineStrong, on ? Math.Max(2, 2 * k) : 1)) g.DrawEllipse(p, dot);
            }

            // «√ Ký hiệu toán ⌄»: pale green and ⌃ while the row is shown
            var yr = PartOf(parts, "symbols");
            Tile(g, yr, SymbolsOn, hover == "symbols");
            using (var sym = new Font("Segoe UI Symbol", 18 * k, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var f = Fonts.Get("uiSemi", 14 * k))
            {
                int textW = Ui.Measure(SymbolsLabel, f).Width, symW = S(16), gap = S(8), chev = S(14);
                int x = yr.X + (yr.Width - (symW + gap + textW + gap + chev)) / 2;
                Ui.Text(g, "√", sym, Theme.Green, new Rectangle(x, yr.Y, symW + S(4), yr.Height), TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                x += symW + gap;
                Ui.Text(g, SymbolsLabel, f, Theme.Green, new Rectangle(x, yr.Y, textW + S(2), yr.Height), TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                x += textW + gap;
                Chevron(g, new Point(x + chev / 2, yr.Y + yr.Height / 2), SymbolsOn);
            }
        }

        /// <summary>The name of 'font' at <see cref="FaceNamePx"/>, smaller when it would not fit the box (tall or wide faces).</summary>
        float FitFace(string font, Rectangle box)
        {
            float px = FaceNamePx * k;
            int room = box.Width - S(ArrowW) - S(18);
            using (var f = Fonts.Get(font, px))
            {
                int w = Ui.Measure(Catalog.FontName(font), f).Width;
                if (w > room) px = Math.Max(10 * k, px * room / (float)w);
            }
            return px;
        }

        void DropBox(Graphics g, Rectangle r, bool open, bool hov)
        {
            using (var p = Ui.Box(r, S(10), true))
            {
                using (var b = new SolidBrush(hov && !open ? Theme.Hover : Color.White)) g.FillPath(b, p);
                using (var pen = new Pen(open ? Theme.Green : Theme.LineStrong, open ? Math.Max(1.5f, 1.5f * k) : 1)) g.DrawPath(pen, p);
            }
            var arrow = new Rectangle(r.Right - S(ArrowW), r.Y + 1, S(ArrowW) - 1, r.Height - 2);
            if (open)
                using (var b = new SolidBrush(Theme.GreenSoft))
                using (var p = Ui.Box(arrow, S(9), true)) g.FillPath(b, p);
            using (var pen = new Pen(Theme.Line, 1)) g.DrawLine(pen, arrow.X, arrow.Y + S(1), arrow.X, arrow.Bottom - S(1));
            Chevron(g, new Point(arrow.X + arrow.Width / 2, arrow.Y + arrow.Height / 2), open);
        }

        void Chevron(Graphics g, Point c, bool up)
        {
            float d = 4 * k, h = up ? -2 * k : 2 * k;
            using (var pen = new Pen(Theme.Green, Math.Max(1.5f, 2 * k)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(pen, new[] { new PointF(c.X - d, c.Y - h), new PointF(c.X, c.Y + h), new PointF(c.X + d, c.Y - h) });
        }

        void Tile(Graphics g, Rectangle r, bool on, bool hov)
        {
            using (var p = Ui.Box(r, S(10), true))
            {
                using (var b = new SolidBrush(on ? Theme.GreenSoft : hov ? Theme.Hover : Color.White)) g.FillPath(b, p);
                using (var pen = new Pen(on ? Theme.Green : Theme.LineStrong, on ? Math.Max(1.5f, 1.5f * k) : 1)) g.DrawPath(pen, p);
            }
        }

        void Step(Graphics g, Rectangle r, string arrow, float letterPx, bool enabled, bool hov)
        {
            Tile(g, r, false, hov && enabled);
            var c = enabled ? Theme.Green : Theme.LineStrong;   // dim at the first and last size
            using (var a = Fonts.Get("uiSemi", letterPx * k))
            using (var m = Fonts.Get("uiSemi", 9 * k))
            {
                int aw = Ui.Measure("A", a).Width, mw = Ui.Measure(arrow, m).Width, x = r.X + (r.Width - aw - mw) / 2;
                Ui.Text(g, "A", a, c, new Rectangle(x, r.Y, aw + S(2), r.Height), TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                Ui.Text(g, arrow, m, c, new Rectangle(x + aw, r.Y + S(4), mw + S(2), r.Height - S(4)), TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            }
        }

        string HitTest(Point p) { foreach (var part in Parts(k, Width)) if (part.Value.Contains(p)) return part.Key; return null; }

        static string TipFor(string id)
        {
            switch (id)
            {
                case "font": return "Phông chữ";
                case "size": return "Cỡ chữ";
                case "up": return "Chữ to hơn";
                case "down": return "Chữ nhỏ hơn";
                case "symbols": return "Hiện/ẩn hàng ký hiệu toán. Gõ tắt vẫn dùng được: ^2 thành ², >= thành ≥";
                default: return null;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            string h = HitTest(e.Location);
            if (h == hover) return;
            hover = h;
            tip.SetToolTip(this, TipFor(h));
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e) { hover = null; Invalidate(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            string h = HitTest(e.Location);
            if (h == null) return;
            if (h == "font" || h == "size") { if (dropFor == h) CloseList(); else OpenList(h); return; }
            if (h == "up" || h == "down") Pick("size", StepSize(ChosenSize(Oli), h == "up" ? 1 : -1));
            else if (h.StartsWith("ink:")) Pick("ink", h.Substring(4));
            else if (h == "symbols" && SymbolsToggled != null) SymbolsToggled();
        }

        void Pick(string what, string id)
        {
            if (what == "font") { if (Settings.TextFont == id) { Invalidate(); return; } Settings.TextFont = id; }
            else if (what == "size" && Catalog.IsOliSize(id)) { if (Settings.OliSize == id) { Invalidate(); return; } Settings.OliSize = id; }
            else if (what == "size") { if (Settings.TextSize == id) { Invalidate(); return; } Settings.TextSize = id; }
            else Settings.InkChoice = id;
            Invalidate();
            if (Changed != null) Changed();
        }

        /// <summary>The rows of the font list: groups «CHỮ TIỂU HỌC», «CHỮ KHÁC», «PHÔNG TRÊN MÁY» (YC-054).</summary>
        public static List<ChoiceList.Item> FontItems(IList<string> installed)
        {
            var items = new List<ChoiceList.Item>();
            string group = null;
            foreach (var f in Catalog.TextFonts)
            {
                string g = f.Length > 2 ? f[2] : "khac";
                if (g != group)
                {
                    if (group != null) items.Add(ChoiceList.Item.Separator());
                    items.Add(ChoiceList.Item.Header(g == "tieuhoc" ? "CHỮ TIỂU HỌC" : "CHỮ KHÁC"));
                    group = g;
                }
                items.Add(new ChoiceList.Item { Id = f[0], Text = f[1], FontId = f[0] });
            }
            if (installed != null && installed.Count > 0)
            {
                items.Add(ChoiceList.Item.Separator());
                items.Add(ChoiceList.Item.Header("PHÔNG TRÊN MÁY"));
                foreach (var name in installed) items.Add(new ChoiceList.Item { Id = Fonts.InstalledId(name), Text = name, FontId = Fonts.InstalledId(name) });
                items.Add(ChoiceList.Item.Note("Phông thầy cô đã cài trên máy này"));
            }
            return items;
        }

        /// <summary>The rows of the size list: «Nhỏ» … «Rất to», or «½ ô li», «1 ô li · cỡ nhỏ» … «4 ô li» on «Vở ô li».</summary>
        public static List<ChoiceList.Item> SizeItems(bool oli)
        {
            var items = new List<ChoiceList.Item>();
            foreach (var s in oli ? Catalog.OliSizes : Catalog.TextSizes) items.Add(new ChoiceList.Item { Id = s[0], Text = s[1] });
            return items;
        }

        public bool ListOpen { get { return drop != null && drop.Visible; } }

        /// <summary>Opens the font list ("font") or the size list ("size") under its box.</summary>
        public void OpenList(string which)
        {
            CloseList();
            var parts = Parts(k, Width);
            var box = PartOf(parts, which);
            bool fonts = which == "font";
            var items = fonts ? FontItems(Fonts.Installed()) : SizeItems(Oli);
            var list = new ChoiceList(k, items, fonts ? Settings.TextFont : ChosenSize(Oli), fonts);
            var screen = Screen.FromControl(this).WorkingArea;
            var under = PointToScreen(new Point(box.X, box.Bottom + S(4)));
            int room = Math.Max(S(160), Math.Max(screen.Bottom - under.Y, PointToScreen(new Point(0, box.Y)).Y - screen.Top) - S(12));
            list.Size = new Size(Math.Max(box.Width, S(fonts ? 300 : 220)), Math.Min(list.ContentHeight, Math.Min(room, S(fonts ? 600 : 400))));
            drop = new ChoiceDrop(list);
            dropFor = which;
            list.Chosen += id => { CloseList(); Pick(fonts ? "font" : "size", id); };
            drop.Closed += (s, e) => { dropFor = null; Invalidate(); if (ListClosed != null) ListClosed(); };
            // below the box, or above it when the screen ends first
            var at = under;
            if (under.Y + list.Height > screen.Bottom) at = PointToScreen(new Point(box.X, box.Y - S(4) - list.Height));
            drop.Show(at);
            Invalidate();
        }

        public void CloseList()
        {
            var d = drop;
            drop = null;
            if (d != null) { d.Close(); d.Dispose(); }
            dropFor = null;
        }

        /// <summary>Keys from the text field while a list is open (↑ ↓ Enter Esc); true when used.</summary>
        public bool ListKey(Keys key) { return drop != null && drop.Visible && drop.List.Key(key); }

        protected override void Dispose(bool disposing) { if (disposing) { CloseList(); tip.Dispose(); } base.Dispose(disposing); }
    }

    /// <summary>A drop-down of ours holding a <see cref="ChoiceList"/>: closes when clicked outside, raised with the toolbar menus.</summary>
    class ChoiceDrop : ToolStripDropDown
    {
        public readonly ChoiceList List;
        public ChoiceDrop(ChoiceList list)
        {
            List = list;
            AutoSize = false;
            Padding = Padding.Empty;
            Margin = Padding.Empty;
            DropShadowEnabled = true;
            BackColor = Color.White;
            var host = new ToolStripControlHost(list) { AutoSize = false, Margin = Padding.Empty, Padding = Padding.Empty, Size = list.Size };
            Items.Add(host);
            Size = list.Size;
        }

        protected override bool ProcessDialogKey(Keys keyData)
        {
            if (List.Key(keyData & Keys.KeyCode)) return true;
            return base.ProcessDialogKey(keyData);
        }
    }

    /// <summary>
    /// An owner-drawn list with group headings, a ✓ on the current entry, keyboard (↑ ↓ Enter Esc), the mouse wheel,
    /// and touch (drag to scroll, tap to choose). Font names are drawn in their own font.
    /// </summary>
    class ChoiceList : Control
    {
        public sealed class Item
        {
            public string Id, Text, FontId;
            public int Kind;   // 0 entry, 1 heading, 2 line, 3 note
            public static Item Header(string text) { return new Item { Text = text, Kind = 1 }; }
            public static Item Separator() { return new Item { Kind = 2 }; }
            public static Item Note(string text) { return new Item { Text = text, Kind = 3 }; }
            public bool Choosable { get { return Kind == 0; } }
        }

        readonly float k;
        public readonly List<Item> Items;
        readonly bool faces;
        public string Current;
        public int Focus = -1;
        int scroll, downY = -1, downScroll;
        bool dragged;
        public event Action<string> Chosen;
        public event Action Cancelled;

        public ChoiceList(float scale, List<Item> items, string current, bool faces)
        {
            k = scale;
            Items = items;
            Current = current;
            this.faces = faces;
            Focus = items.FindIndex(i => i.Choosable && i.Id == current);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Selectable, true);
            BackColor = Color.White;
            Cursor = Cursors.Hand;
        }

        int S(double v) { return (int)Math.Round(v * k); }

        public int RowHeight(Item it)
        {
            switch (it.Kind)
            {
                case 1: return S(26);
                case 2: return S(13);
                case 3: return S(30);
                default: return S(faces ? 44 : 40);
            }
        }

        public int ContentHeight { get { int h = S(16); foreach (var it in Items) h += RowHeight(it); return h; } }
        int MaxScroll { get { return Math.Max(0, ContentHeight - Height); } }

        /// <summary>Row i's rectangle in the control (scrolled).</summary>
        public Rectangle RowRect(int i)
        {
            int y = S(8) - scroll;
            for (int j = 0; j < i; j++) y += RowHeight(Items[j]);
            return new Rectangle(0, y, Width, RowHeight(Items[i]));
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); ShowRow(Focus); }

        void ShowRow(int i)
        {
            if (i < 0) return;
            var r = RowRect(i);
            if (r.Top < 0) scroll += r.Top - S(8);
            else if (r.Bottom > Height) scroll += r.Bottom - Height + S(8);
            scroll = Math.Max(0, Math.Min(MaxScroll, scroll));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.White);
            using (var head = Fonts.Get("uiBold", 11 * k))
            using (var plain = Fonts.Get("ui", 15 * k))
            using (var note = Fonts.Get("ui", 12.5f * k))
                for (int i = 0; i < Items.Count; i++)
                {
                    var it = Items[i];
                    var r = RowRect(i);
                    if (r.Bottom < 0 || r.Top > Height) continue;
                    if (it.Kind == 1) { Ui.Text(g, it.Text, head, Theme.Green, new Rectangle(S(16), r.Y + S(6), r.Width - S(32), r.Height - S(6)), TextFormatFlags.Left | TextFormatFlags.VerticalCenter); continue; }
                    if (it.Kind == 2) { using (var p = new Pen(Theme.Line, 1)) g.DrawLine(p, 0, r.Y + r.Height / 2, Width, r.Y + r.Height / 2); continue; }
                    if (it.Kind == 3) { Ui.Text(g, it.Text, note, Theme.Dim, new Rectangle(S(42), r.Y, r.Width - S(52), r.Height), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis); continue; }
                    bool on = it.Id == Current;
                    if (on || i == Focus) using (var b = new SolidBrush(on ? Theme.GreenSoft : Theme.Hover)) g.FillRectangle(b, r);
                    if (on)
                        using (var pen = new Pen(Theme.Green, Math.Max(1.5f, 2 * k)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                        {
                            float cx = S(16), cy = r.Y + r.Height / 2f;
                            g.DrawLines(pen, new[] { new PointF(cx + 1 * k, cy + 0.5f * k), new PointF(cx + 4.2f * k, cy + 3.5f * k), new PointF(cx + 11 * k, cy - 3.5f * k) });
                        }
                    var text = new Rectangle(S(42), r.Y, r.Width - S(52), r.Height);
                    if (faces)
                        using (var f = Fonts.Get(it.FontId, FacePx(it)))
                            Ui.Text(g, it.Text, f, Theme.Ink, text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                    else Ui.Text(g, it.Text, plain, Theme.Ink, text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                }
            if (MaxScroll > 0)
            {
                // a thin bar: where in the list this is
                float h = Height * Height / (float)ContentHeight, y = (Height - h) * scroll / MaxScroll;
                using (var b = new SolidBrush(Theme.LineStrong)) g.FillRectangle(b, Width - S(5), y + S(2), S(3), h - S(4));
            }
            using (var p = new Pen(Theme.LineStrong, 1)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        }

        /// <summary>A font name about 20 px tall whatever the face (Playwrite VN is tall, Dancing Script small).</summary>
        float FacePx(Item it)
        {
            float x = Fonts.XHeight(Fonts.Family(it.FontId));
            return Math.Max(14, Math.Min(24, 10.5f / Math.Max(0.3f, x))) * k;
        }

        int Hit(Point p)
        {
            for (int i = 0; i < Items.Count; i++) if (Items[i].Choosable && RowRect(i).Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseDown(MouseEventArgs e) { downY = e.Y; downScroll = scroll; dragged = false; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (downY >= 0 && (e.Button & MouseButtons.Left) != 0)
            {
                if (Math.Abs(e.Y - downY) > S(8)) dragged = true;   // a finger dragging the list scrolls it
                if (dragged) { scroll = Math.Max(0, Math.Min(MaxScroll, downScroll - (e.Y - downY))); Invalidate(); return; }
            }
            int h = Hit(e.Location);
            if (h != Focus && h >= 0) { Focus = h; Invalidate(); }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            bool tap = downY >= 0 && !dragged;
            downY = -1;
            if (!tap || e.Button != MouseButtons.Left) return;
            int h = Hit(e.Location);
            if (h >= 0) Choose(h);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            scroll = Math.Max(0, Math.Min(MaxScroll, scroll - e.Delta / 120 * S(44) * 2));
            Invalidate();
        }

        void Choose(int i) { if (Chosen != null) Chosen(Items[i].Id); }

        /// <summary>↑ ↓ move between entries (headings skipped), Enter chooses, Esc closes. True when the key was used.</summary>
        public bool Key(Keys key)
        {
            if (key == Keys.Up || key == Keys.Down)
            {
                int dir = key == Keys.Up ? -1 : 1, i = Focus;
                do i += dir; while (i >= 0 && i < Items.Count && !Items[i].Choosable);
                if (i >= 0 && i < Items.Count) { Focus = i; ShowRow(i); Invalidate(); }
                return true;
            }
            if (key == Keys.Enter || key == Keys.Return) { if (Focus >= 0) Choose(Focus); return true; }
            if (key == Keys.Escape) { if (Cancelled != null) Cancelled(); var d = Parent as ToolStripDropDown; if (d != null) d.Close(); return true; }
            return false;
        }
    }

    /// <summary>Maths short cuts typed on the keyboard (^2 → ², >= → ≥, sqrt → √ …), applied at the caret after each keystroke.</summary>
    public static class MathInput
    {        /// <summary>Typed short cuts, checked at the caret after every keystroke.</summary>
        public static readonly string[][] Rules = BuildRules();

        static string[][] BuildRules()
        {
            var list = new List<string[]>
            {
                new[] { "≤>", "⇔" }, new[] { ">=", "≥" }, new[] { "<=", "≤" }, new[] { "!=", "≠" }, new[] { "+-", "±" },
                new[] { "~~", "≈" }, new[] { "->", "→" }, new[] { "=>", "⇒" }, new[] { "sqrt", "√" }, new[] { "*", "×" },
                new[] { "^+", "⁺" }, new[] { "^-", "⁻" }, new[] { "^n", "ⁿ" }, new[] { "^o", "°" },
            };
            const string sup = "⁰¹²³⁴⁵⁶⁷⁸⁹", sub = "₀₁₂₃₄₅₆₇₈₉";
            for (int d = 0; d < 10; d++)
            {
                list.Add(new[] { "^" + d, sup[d].ToString() });
                list.Add(new[] { "_" + d, sub[d].ToString() });
            }
            return list.ToArray();
        }

        /// <summary>If the text just before the caret ends with a short cut, returns the text with it replaced and the new caret.</summary>
        public static bool Apply(string text, int caret, out string result, out int newCaret)
        {
            result = text; newCaret = caret;
            if (string.IsNullOrEmpty(text) || caret <= 0 || caret > text.Length) return false;
            string before = text.Substring(0, caret);
            foreach (var r in Rules)
            {
                if (!before.EndsWith(r[0], StringComparison.Ordinal)) continue;
                result = before.Substring(0, before.Length - r[0].Length) + r[1] + text.Substring(caret);
                newCaret = caret - r[0].Length + r[1].Length;
                return true;
            }
            return false;
        }
    }}
