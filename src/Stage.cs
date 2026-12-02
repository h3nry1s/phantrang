using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;

namespace PhanTrang
{
    /// <summary>Collects the parts of the canvas that changed since the last frame.</summary>
    sealed class DirtyArea
    {
        Rectangle area = Rectangle.Empty;

        public bool IsEmpty { get { return area.IsEmpty; } }

        public void Add(RectangleF r)
        {
            if (!(r.Width > 0 && r.Height > 0)) return;
            var whole = Rectangle.FromLTRB((int)Math.Floor(r.Left), (int)Math.Floor(r.Top), (int)Math.Ceiling(r.Right), (int)Math.Ceiling(r.Bottom));
            area = area.IsEmpty ? whole : Rectangle.Union(area, whole);
        }

        public void Add(Rectangle r) { if (!r.IsEmpty) area = area.IsEmpty ? r : Rectangle.Union(area, r); }

        public Rectangle Take() { var r = area; area = Rectangle.Empty; return r; }
    }

    /// <summary>
    /// How the teacher's pointer looks right now: which pointer, how big, whether it is pressed against the board
    /// (it sinks onto its shadow), the ring left by a tap, and the eraser circle. Sizes follow RefH, the height of
    /// the real screen, so a small preview still shows the pointer life-size.
    /// </summary>
    public sealed class PointerLook
    {
        public const double TapSeconds = 0.45;
        const double PressRelax = 0.042;          // seconds for the press to fall back by ~63 %

        public string Kind = "chalk";
        public double Size = 0.13;                // chalk length as a fraction of RefH
        public bool Shadow = true;
        public bool Hidden;
        public float EraserRadius;
        public double RefH = 1080;
        public bool Held;

        double press;                             // 1 = pushed against the board, 0 = resting
        double tapStart = -10;
        PointF tapAt;

        public void Press() { press = 1; Held = true; }
        public void Tap(PointF at) { tapStart = Clock.Now; tapAt = at; }
        public void Reset() { press = 0; Held = false; }

        public bool Moving(double now) { return press > 0.002 || now - tapStart < TapSeconds; }

        public void Advance(double dt)
        {
            if (!Held) press *= Math.Exp(-Math.Max(0, Math.Min(dt, 0.25)) / PressRelax);
            if (press < 0.001) press = 0;
        }

        int SpriteLength { get { return (int)Math.Round(Size * RefH * 0.85 / 4) * 4; } }
        float Lift { get { return Shadow ? (float)(0.03 * RefH * (1 - 0.8 * press)) : 0; } }
        /// <summary>How far the shadow lies from the pointer, in whole pixels (the sprites are copied 1:1, never scaled).</summary>
        Point ShadowShift { get { float lift = Lift; return new Point((int)Math.Round(lift * 0.5f), (int)Math.Round(lift)); } }
        /// <summary>Pressing shrinks the pointer in a few steps (pictures drawn once at each size, see <see cref="Sprite.Pressed"/>).</summary>
        int PressLevel { get { return Pointers.PressLevel(press); } }
        float LaserRadius { get { return (float)(Math.Max(7, RefH * 0.0075 * Size / 0.13) * (1 + 0.2 * press)); } }
        double TapAge(double now) { return now - tapStart; }

        /// <summary>A short description of everything that affects the picture; when it is unchanged nothing needs redrawing.</summary>
        public string State(double x, double y, double now)
        {
            if (Hidden && TapAge(now) >= TapSeconds) return "-";
            var age = TapAge(now);
            // the sprites change in whole steps (press level, shadow pixels); only the laser grows smoothly
            string pressed = Kind == "laser" ? ((int)Math.Round(press * 50)).ToString() : PressLevel + "," + ShadowShift.X + "," + ShadowShift.Y;
            return string.Concat(Kind, ":", (int)Math.Round(x), ",", (int)Math.Round(y), ":", pressed, ":",
                EraserRadius, ":", Size, Shadow ? "s" : "", Hidden ? "h" : "", age < TapSeconds ? ":" + (int)(age * 60) : "");
        }

        static Rectangle Around(float x, float y, int r) { return new Rectangle((int)x - r, (int)y - r, 2 * r, 2 * r); }

        /// <summary>Where the sprite's corner goes for the pointer at (x, y): its point on the pixel nearest (x, y).</summary>
        static Point Corner(Sprite sp, float x, float y) { return new Point((int)Math.Round(x) - (int)sp.Tip.X, (int)Math.Round(y) - (int)sp.Tip.Y); }

        /// <summary>The pixels the pointer (and a fresh tap ring) can touch when drawn at (x, y).</summary>
        public Rectangle Area(float x, float y, double now)
        {
            var dirty = new DirtyArea();
            if (!Hidden)
            {
                if (Kind == "laser") dirty.Add(Around(x, y, (int)Math.Ceiling(LaserRadius * 4.4) + 2));
                else
                {
                    var sp = Pointers.Get(Kind, SpriteLength);
                    var at = Corner(sp, x, y);
                    dirty.Add(new Rectangle(at.X, at.Y, sp.Img.Width, sp.Img.Height));
                    if (Shadow) { var d = ShadowShift; dirty.Add(new Rectangle(at.X + d.X, at.Y + d.Y, sp.Img.Width, sp.Img.Height)); }
                }
                if (EraserRadius > 0) dirty.Add(Around(x, y, (int)Math.Ceiling(EraserRadius) + 4));
            }
            if (TapAge(now) >= 0 && TapAge(now) < TapSeconds) dirty.Add(Around(tapAt.X, tapAt.Y, (int)Math.Ceiling(RefH * 0.05) + 4));
            var r = dirty.Take();
            if (!r.IsEmpty) r.Inflate(3, 3);
            return r;
        }

        public void Paint(Graphics g, float x, float y, double now)
        {
            double age = TapAge(now);
            if (age >= 0 && age < TapSeconds)
            {
                // the tap ring grows out of the tip and fades, so the class sees where the teacher tapped
                float t = (float)(age / TapSeconds), ring = (float)(RefH * (0.012 + 0.036 * t));
                using (var pen = new Pen(Color.FromArgb((int)(220 * (1 - t)), Theme.Yellow), (float)Math.Max(2, RefH * 0.004)))
                    g.DrawEllipse(pen, tapAt.X - ring, tapAt.Y - ring, 2 * ring, 2 * ring);
            }
            if (Hidden) return;
            if (EraserRadius > 0)
            {
                float r = EraserRadius;
                using (var cloth = new SolidBrush(Color.FromArgb(70, 255, 255, 255))) g.FillEllipse(cloth, x - r, y - r, 2 * r, 2 * r);
                using (var dark = new Pen(Color.FromArgb(200, 40, 40, 40), 1.6f)) g.DrawEllipse(dark, x - r, y - r, 2 * r, 2 * r);
                using (var light = new Pen(Color.FromArgb(200, 255, 255, 255), 1f)) g.DrawEllipse(light, x - r + 1.5f, y - r + 1.5f, 2 * r - 3, 2 * r - 3);
            }
            if (Kind == "laser") { Pointers.DrawLaser(g, x, y, LaserRadius, press); return; }
            var sp = Pointers.Get(Kind, SpriteLength);
            var at = Corner(sp, x, y);
            // copied pixel for pixel: drawn at a whole pixel and at its own size, GDI+ does no filtering at all
            var mode = g.InterpolationMode;
            var offset = g.PixelOffsetMode;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.None;
            if (Shadow) { var d = ShadowShift; Copy(g, sp.Shadow, at.X + d.X, at.Y + d.Y); }
            Copy(g, sp.Pressed(PressLevel), at.X, at.Y);
            g.InterpolationMode = mode;
            g.PixelOffsetMode = offset;
        }

        static void Copy(Graphics g, Bitmap b, int x, int y)
        {
            g.DrawImage(b, new Rectangle(x, y, b.Width, b.Height), 0, 0, b.Width, b.Height, GraphicsUnit.Pixel);
        }
    }

    /// <summary>
    /// The sheets Phấn Trắng writes on: one for the screen itself (ink over a slide), the numbered board pages, and
    /// while the screen is zoomed in, a still picture of it (<see cref="Frozen"/>, never one of the pages).
    /// Board is "none" while writing on the screen, otherwise the kind of board shown.
    /// </summary>
    public sealed class SheetBook
    {
        readonly Sheet screen = new Sheet();
        readonly List<Sheet> pages = new List<Sheet> { new Sheet() };
        int at;
        FrozenSheet frozen;

        public string Board = "none";

        public bool OnBoard { get { return Board != "none"; } }
        public Sheet Current { get { return frozen != null ? frozen : OnBoard ? pages[at] : screen; } }
        public Sheet Screen { get { return screen; } }
        /// <summary>The still picture of the screen being zoomed (null while the live screen or the board is shown).</summary>
        public FrozenSheet Frozen { get { return frozen; } }
        /// <summary>What is shown can be zoomed: a board page or the frozen screen.</summary>
        public bool Zoomable { get { return OnBoard || frozen != null; } }

        /// <summary>
        /// Shows 'shot' (the screen, canvas-sized) in place of the screen sheet; the ink already on the screen is
        /// carried onto it, so it looks exactly as before. The screen sheet itself is left as it is.
        /// </summary>
        public void Freeze(Bitmap shot)
        {
            Unfreeze();
            frozen = new FrozenSheet(shot);
            frozen.Marks.AddRange(screen.Marks);
            frozen.Caret = screen.Caret;
        }

        /// <summary>
        /// Back to the live screen: the picture is thrown away, but what is written on it stays, on the screen sheet,
        /// as it was seen at 100 % (the picture is the screen pixel for pixel, so the coordinates are the same), as one
        /// undoable step there. True if it was frozen.
        /// </summary>
        public bool Unfreeze()
        {
            if (frozen == null) return false;
            screen.Replace(frozen.Marks);
            screen.Caret = frozen.Caret;
            frozen.Dispose();
            frozen = null;
            return true;
        }
        public IList<Sheet> Pages { get { return pages.AsReadOnly(); } }
        public string PageBoard { get { return pages[at].Board; } }
        public string PageLabel { get { return (at + 1) + " / " + pages.Count; } }
        public bool OnFirst { get { return at == 0; } }
        public bool OnLast { get { return at == pages.Count - 1; } }

        public void Show(string board)
        {
            Unfreeze();
            Board = string.IsNullOrEmpty(board) ? "none" : board;
            if (OnBoard) pages[at].Board = Board;
        }

        void Follow() { if (OnBoard && !string.IsNullOrEmpty(pages[at].Board)) Board = pages[at].Board; }

        /// <summary>Next page; on the last one a new page is added, but only if the current one has something on it.</summary>
        public bool Next()
        {
            if (OnLast)
            {
                if (pages[at].Marks.Count == 0) return false;
                pages.Add(new Sheet { Board = OnBoard ? Board : null });
            }
            at++;
            Follow();
            return true;
        }

        /// <summary>Previous page; an empty last page is dropped on the way back.</summary>
        public bool Prev()
        {
            if (at == 0) return false;
            if (OnLast && pages[at].Marks.Count == 0) pages.RemoveAt(at);
            at--;
            Follow();
            return true;
        }

        /// <summary>Carries every board page from an oldW x oldH screen onto a newW x newH one (see <see cref="Sheet.RefitScale"/>).</summary>
        public void Refit(int oldW, int oldH, int newW, int newH)
        {
            PointF shift;
            float k = Sheet.RefitScale(oldW, oldH, newW, newH, out shift);
            foreach (var p in pages) p.Rescale(k, shift);
        }

        public void Load(IList<Sheet> sheets, string fallbackBoard)
        {
            Unfreeze();
            pages.Clear();
            pages.AddRange(sheets);
            if (pages.Count == 0) pages.Add(new Sheet());
            at = 0;
            Board = string.IsNullOrEmpty(pages[0].Board) ? fallbackBoard : pages[0].Board;
            pages[0].Board = Board;
        }
    }

    /// <summary>
    /// Pictures on a board page: one being placed (it follows the pointer, faint, until the teacher clicks),
    /// and the chosen one, which can be dragged by its body, turned by the round handle or resized by a corner.
    /// </summary>
    public sealed class PictureEditor
    {
        readonly Stage stage;
        PictureMark placing, chosen;
        string grip;                    // "move" | "rotate" | "scale" while dragging
        PointF gripStart, startCenter;
        SizeF startSize;
        float startAngle;

        public PictureEditor(Stage stage) { this.stage = stage; }

        // handle sizes on screen; divided by the zoom where they meet page points
        float Knob { get { return (float)Math.Max(9, stage.RefH * 0.011); } }
        float Stem { get { return (float)Math.Max(28, stage.RefH * 0.04); } }
        // a new picture fits the same part of the screen at any zoom
        float FitW { get { return stage.W * 0.55f * stage.NewMarkScale; } }
        float FitH { get { return stage.H * 0.6f * stage.NewMarkScale; } }

        public bool Placing { get { return placing != null; } }
        public bool Dragging { get { return grip != null; } }
        /// <summary>What the current drag does: "move", "rotate", "scale", or null.</summary>
        public string Grip { get { return grip; } }
        public PictureMark Chosen { get { return chosen != null && stage.Book.Current.Marks.Contains(chosen) ? chosen : null; } }

        RectangleF Reach(PictureMark p) { float pad = (Stem + Knob * 2 + 4) / stage.PageZoom; return RectangleF.Inflate(p.Bounds, pad, pad); }

        public void Begin(PictureMark p, PointF at)
        {
            Cancel();
            placing = p;
            p.Alpha = 0.7f;
            p.PlaceAt(at, FitW, FitH);
            stage.Touch(p.Bounds);
        }

        public void Cancel()
        {
            if (placing == null) return;
            stage.Touch(placing.Bounds);
            placing = null;
        }

        public void Follow(PointF at)
        {
            if (placing == null) return;
            var before = placing.Bounds;
            placing.PlaceAt(at, FitW, FitH);
            if (placing.Bounds != before) { stage.Touch(before); stage.Touch(placing.Bounds); }
        }

        public void Drop(PointF at)
        {
            var p = placing;
            if (p == null) return;
            placing = null;
            stage.Touch(p.Bounds);
            p.PlaceAt(at, FitW, FitH);
            p.Alpha = 1;
            p.Start = p.Done = Clock.Now;
            stage.Book.Current.Add(p);
            Choose(p);
        }

        public void Choose(PictureMark p)
        {
            if (chosen == p) return;
            if (chosen != null) stage.Touch(Reach(chosen));
            chosen = p;
            if (p != null) stage.Touch(Reach(p));
        }

        static float Distance(PointF a, PointF b) { float dx = a.X - b.X, dy = a.Y - b.Y; return (float)Math.Sqrt(dx * dx + dy * dy); }

        /// <summary>
        /// Starts a drag for a press at p (page coordinates): on a handle of the chosen picture, or on any picture
        /// (which becomes chosen). The handles are drawn at screen size, so on the page they are 1/zoom as big.
        /// </summary>
        public void Grab(PointF p)
        {
            grip = null;
            var c = Chosen;
            if (c != null)
            {
                var local = c.ToLocal(p);
                float z = stage.PageZoom;
                float hw = c.Size.Width / 2, hh = c.Size.Height / 2, near = Knob * 1.6f / z;
                if (Distance(local, new PointF(0, -hh - Stem / z)) <= near) grip = "rotate";
                else if (new[] { new PointF(-hw, -hh), new PointF(hw, -hh), new PointF(hw, hh), new PointF(-hw, hh) }.Any(k => Distance(local, k) <= near)) grip = "scale";
            }
            if (grip == null)
            {
                var hit = stage.Book.Current.Marks.OfType<PictureMark>().LastOrDefault(m => m.Hit(p, 0));
                Choose(hit);
                if (hit != null) grip = "move";
            }
            if (grip == null || Chosen == null) { grip = null; return; }
            gripStart = p;
            startCenter = chosen.Center; startSize = chosen.Size; startAngle = chosen.Angle;
        }

        public void Drag(PointF p, bool snap)
        {
            var c = Chosen;
            if (c == null || grip == null) return;
            stage.Touch(Reach(c));
            if (grip == "move") c.Center = new PointF(startCenter.X + p.X - gripStart.X, startCenter.Y + p.Y - gripStart.Y);
            else if (grip == "rotate")
            {
                double from = Math.Atan2(gripStart.Y - startCenter.Y, gripStart.X - startCenter.X);
                double to = Math.Atan2(p.Y - startCenter.Y, p.X - startCenter.X);
                double deg = startAngle + (to - from) * 180 / Math.PI;
                c.Angle = (float)(snap ? Math.Round(deg / 15) * 15 : deg);   // Shift: 15° steps
            }
            else
            {
                float k = Distance(p, startCenter) / Math.Max(1, Distance(gripStart, startCenter));
                float smallest = 40f / Math.Min(startSize.Width, startSize.Height);
                float largest = 3f * Math.Max(stage.W, stage.H) / Math.Max(startSize.Width, startSize.Height);
                k = Math.Max(smallest, Math.Min(largest, k));
                c.Size = new SizeF(startSize.Width * k, startSize.Height * k);
            }
            stage.Touch(Reach(c));
        }

        /// <summary>Ends a drag; a real change goes into the page's history as one step.</summary>
        public void Release()
        {
            var c = Chosen;
            bool had = grip != null;
            grip = null;
            if (c == null || !had) return;
            PointF c0 = startCenter, c1 = c.Center;
            SizeF s0 = startSize, s1 = c.Size;
            float a0 = startAngle, a1 = c.Angle;
            if (c0 == c1 && s0 == s1 && a0 == a1) return;
            stage.Book.Current.Record(c, () => { c.Center = c0; c.Size = s0; c.Angle = a0; }, () => { c.Center = c1; c.Size = s1; c.Angle = a1; });
        }

        public void Turn(float degrees)
        {
            var c = Chosen;
            if (c == null) return;
            stage.Touch(Reach(c));
            float before = c.Angle;
            c.Angle = before + degrees;
            float after = c.Angle;
            stage.Book.Current.Record(c, () => c.Angle = before, () => c.Angle = after);
            stage.Touch(Reach(c));
        }

        public void Delete()
        {
            var c = Chosen;
            if (c == null) return;
            stage.Touch(Reach(c));
            stage.Book.Current.Remove(new Mark[] { c });
            chosen = null;
        }

        /// <summary>The picture being placed, drawn like a mark (in page coordinates, through the stage's view).</summary>
        public void PaintPlacing(Graphics g, double now)
        {
            if (placing != null) placing.Draw(g, now);
        }

        /// <summary>
        /// The frame and handles of the chosen picture, drawn in screen coordinates: the frame follows the picture as
        /// it is shown, the handles keep their size at any zoom.
        /// </summary>
        public void PaintHandles(Graphics g)
        {
            var c = Chosen;
            if (c == null) return;
            var center = stage.ToScreen(c.Center);
            float z = stage.PageZoom;
            var saved = g.Save();
            g.TranslateTransform(center.X, center.Y);
            g.RotateTransform(c.Angle);
            float hw = c.Size.Width / 2 * z, hh = c.Size.Height / 2 * z, r = Knob, line = (float)Math.Max(2, stage.RefH * 0.0022);
            var frame = new RectangleF(-hw, -hh, 2 * hw, 2 * hh);
            using (var under = new Pen(Color.FromArgb(160, 0, 0, 0), line + 2))
            using (var dash = new Pen(Theme.Yellow, line) { DashStyle = DashStyle.Dash })
            using (var solid = new Pen(Theme.Yellow, line))
            {
                g.DrawRectangle(under, frame.X, frame.Y, frame.Width, frame.Height);
                g.DrawRectangle(dash, frame.X, frame.Y, frame.Width, frame.Height);
                g.DrawLine(under, 0, -hh, 0, -hh - Stem);
                g.DrawLine(solid, 0, -hh, 0, -hh - Stem);
            }
            using (var white = new SolidBrush(Color.White))
            using (var yellow = new SolidBrush(Theme.Yellow))
            using (var edge = new Pen(Theme.Green, line))
            using (var turn = new Pen(Theme.Green, line) { EndCap = LineCap.ArrowAnchor })
            {
                float s = r * 0.8f;
                foreach (var k in new[] { new PointF(-hw, -hh), new PointF(hw, -hh), new PointF(hw, hh), new PointF(-hw, hh) })
                {
                    g.FillRectangle(white, k.X - s, k.Y - s, 2 * s, 2 * s);
                    g.DrawRectangle(edge, k.X - s, k.Y - s, 2 * s, 2 * s);
                }
                var knob = new RectangleF(-r, -hh - Stem - r, 2 * r, 2 * r);
                g.FillEllipse(yellow, knob);
                g.DrawEllipse(edge, knob);
                g.DrawArc(turn, -r * 0.55f, -hh - Stem - r * 0.55f, r * 1.1f, r * 1.1f, 200, 250);
            }
            g.Restore(saved);
        }
    }

    /// <summary>
    /// Everything shown on one canvas (the overlay over a monitor, or the small try-it area in Settings): the pointer,
    /// the marks on the current sheet, the line being typed and pictures being arranged. The owner moves the pointer
    /// with <see cref="Frame"/>, which returns the area to repaint, and paints it with <see cref="Paint"/>.
    /// </summary>
    public sealed class Stage
    {
        public int W { get; private set; }
        public int H { get; private set; }
        double refH = 1080;
        public double RefH { get { return refH; } set { refH = value; Look.RefH = value; } }

        public readonly PointerLook Look = new PointerLook();
        public readonly SheetBook Book = new SheetBook();
        public readonly PictureEditor Pictures;

        public Color InkColor = Theme.Red;
        public double WidthFactor = 1;
        /// <summary>Seconds after which a "Vẽ tạm" line fades.</summary>
        public double VanishAfter = 2;

        readonly DirtyArea dirty = new DirtyArea();
        bool repaintAll = true;
        string lastLook = "";
        Rectangle lastLookArea = Rectangle.Empty;
        long lastBlink = -1;
        PointF pointer;

        PenMark pen;
        ShapeMark shape;
        List<Mark> wiped;
        TextMark typing;
        RectangleF typingFrame;
        float guideStep;
        /// <summary>Faint ruled lines across the sheet while typing (the teacher can switch them off).</summary>
        public bool TypeLines = true;

        /// <summary>How the board page (or the frozen screen) is looked at: zoom and pan. The live screen sheet is always shown at 100 %.</summary>
        public readonly View View = new View();
        int seenView = -1;

        public Stage() { Pictures = new PictureEditor(this); }

        // ---- page & screen coordinates ----

        /// <summary>The current sheet is shown through <see cref="View"/> (a board page, the frozen screen); otherwise page = screen.</summary>
        bool Viewed { get { return Book.Zoomable && !View.IsIdentity; } }
        /// <summary>How many screen pixels one page unit takes right now.</summary>
        public float PageZoom { get { return Viewed ? View.Zoom : 1; } }
        public PointF ToPage(PointF screen) { return Viewed ? View.ToPage(screen) : screen; }
        public PointF ToScreen(PointF page) { return Viewed ? View.ToScreen(page) : page; }
        public RectangleF ToScreen(RectangleF page) { return Viewed ? View.ToScreen(page) : page; }

        /// <summary>
        /// true: a line, shape, stamp, typed line or picture made while zoomed in has its usual size on screen, so it
        /// is 1/zoom as big on the page (zoom in to write small and fine) and grows when zoomed in further later.
        /// false: new marks have the same page size at any zoom.
        /// </summary>
        public const bool NewMarksKeepScreenSize = true;
        /// <summary>Page size of a new mark per unit of its usual (screen) size: exactly 1 at 100 %.</summary>
        public float NewMarkScale { get { return NewMarksKeepScreenSize ? 1 / PageZoom : 1; } }

        // ---- size & state ----

        /// <summary>
        /// New canvas size. The screen sheet is always wiped (the slide behind it changed). keepPages: the board pages
        /// are scaled to the new size too (the board moved to a monitor with another resolution); their undo history is dropped.
        /// </summary>
        public void Resize(int w, int h, bool keepPages = false)
        {
            w = Math.Max(1, w); h = Math.Max(1, h);
            if (w == W && h == H) return;
            Thaw();   // a picture of the old screen never goes onto another one
            if (keepPages && W > 1 && H > 1) { Settle(); Book.Refit(W, H, w, h); }
            W = w; H = h;
            View.SetSize(w, h);
            ClearScreen();
            Reset();
        }

        /// <summary>Forget animation state and repaint everything on the next frame.</summary>
        public void Reset() { Look.Reset(); Invalidate(); lastLookArea = Rectangle.Empty; }

        public void Invalidate() { repaintAll = true; lastLook = ""; }

        /// <summary>Marks a part of the current sheet (page coordinates) to be painted again.</summary>
        internal void Touch(RectangleF r) { dirty.Add(ToScreen(r)); }

        public Sheet Current { get { return Book.Current; } }
        public string Board { get { return Book.Board; } }
        public bool IsDrawing { get { return pen != null || shape != null || wiped != null; } }
        public bool HasInk { get { return Current.Marks.Count > 0; } }
        public bool CanUndo { get { return Current.CanUndo; } }
        public bool CanRedo { get { return Current.CanRedo; } }
        public float InkWidth { get { return (float)(Math.Max(3, RefH * 0.0055) * WidthFactor); } }
        /// <summary>The ink colour as it will show on the current board (dark ink turns to chalk on a dark board).</summary>
        public Color Ink { get { return Catalog.Readable(InkColor, Board); } }
        public ShapeMark CurrentShape { get { return shape; } }

        /// <summary>Something is still moving by itself (a press relaxing, a tap ring, fading or popping marks).</summary>
        public bool IsSettling
        {
            get
            {
                double now = Clock.Now;
                if (Look.Moving(now)) return true;
                return Current.Marks.Any(m => (m.Finished && m.Temporary) || m.Animating(now));
            }
        }

        // ---- boards & pages ----

        /// <summary>Puts down whatever is in the teacher's hand before switching sheet.</summary>
        void Settle() { EndAll(); Pictures.Choose(null); StopTyping(); }

        public void SetBoard(string kind) { Settle(); if (Book.Frozen != null) View.Reset(); Book.Show(kind); repaintAll = true; }
        public void NextPage() { Settle(); Book.Next(); repaintAll = true; }
        public void PrevPage() { Settle(); Book.Prev(); repaintAll = true; }

        public void LoadPages(IList<Sheet> sheets, string fallbackBoard) { Settle(); Thaw(); Book.Load(sheets, fallbackBoard); repaintAll = true; }

        // ---- the frozen screen ----

        /// <summary>
        /// Shows a still picture of the screen (taken by the caller; fitted to the canvas if its size differs) instead
        /// of the live one, at 100 %, with the screen's ink on it. Whatever is in hand is put down first.
        /// </summary>
        public void Freeze(Bitmap shot)
        {
            Settle();
            bool fits = shot.Width == W && shot.Height == H && shot.PixelFormat == System.Drawing.Imaging.PixelFormat.Format32bppPArgb;
            var fit = fits ? shot : ScreenCapture.Opaque(shot, W, H);
            if (!fits) shot.Dispose();
            Book.Freeze(fit);
            View.Reset();
            repaintAll = true;
        }

        /// <summary>Back to the live screen at 100 %; the picture goes, the marks made on it stay on the screen. True if it was frozen.</summary>
        public bool Unfreeze()
        {
            if (Book.Frozen == null) return false;
            Settle();
            return Thaw();
        }

        bool Thaw()
        {
            if (!Book.Unfreeze()) return false;
            View.Reset();
            repaintAll = true;
            return true;
        }

        /// <summary>The board pages, with any line in progress finished first (for saving).</summary>
        public IList<Sheet> BoardPages { get { EndAll(); return Book.Pages; } }

        // ---- the ink picture ----

        /// <summary>What the ink picture holds of one mark, to tell later whether the mark has changed since.</summary>
        struct Kept
        {
            public readonly Mark Mark;
            readonly int version, color;
            public readonly RectangleF Bounds;
            readonly float alpha;
            readonly object content;

            public Kept(Mark m) { Mark = m; version = m.Version; Bounds = m.Bounds; alpha = m.Alpha; color = m.Color.ToArgb(); content = m.Content; }

            public bool Same(Mark m)
            {
                return ReferenceEquals(Mark, m) && version == m.Version && Bounds == m.Bounds && alpha == m.Alpha && color == m.Color.ToArgb() && ReferenceEquals(content, m.Content);
            }
        }

        /// <summary>
        /// The ink picture (canvas-sized): the ground (board paper, the frozen screen or the given backdrop) with the
        /// settled marks already drawn on it, so a frame copies the part it repaints and draws on top only what still
        /// changes (the line being drawn, a stamp popping in, "Vẽ tạm" lines). It holds an unbroken run of marks from the
        /// bottom of the sheet, so marks overlap exactly as when every one is drawn each time. Null when there is
        /// nothing to keep (the screen with no ink on it).
        /// </summary>
        Bitmap ink;
        readonly List<Kept> kept = new List<Kept>();
        string inkKey;
        Bitmap inkGround;
        Sheet inkSheet;
        /// <summary>The view the ink picture is drawn through (zoom 1, no pan when the sheet is not zoomed).</summary>
        float inkZoom = 1, inkPanX, inkPanY;
        /// <summary>
        /// The ink picture was drawn quickly while the view was moving (the frozen screen enlarged without smoothing,
        /// or a move by a part of a pixel rounded to whole ones); it is drawn properly once the view rests for
        /// <see cref="SharpenAfter"/>.
        /// </summary>
        bool inkRough;
        double viewMovedAt = double.NegativeInfinity;
        bool viewMoving;

        /// <summary>Seconds the zoom or pan must rest before a quickly drawn picture is drawn properly again.</summary>
        public double SharpenAfter = 0.15;

        /// <summary>Bytes held by the ink picture now (for the self-tests and the memory notes).</summary>
        public long InkBytes { get { return ink == null ? 0 : 4L * ink.Width * ink.Height; } }

        /// <summary>Bytes of screen-sized pictures held now: the ink picture and a frozen screen's picture (YC-049).</summary>
        public long Bytes
        {
            get
            {
                var f = Book.Frozen;
                var still = f == null ? null : f.Backdrop;
                return InkBytes + (still == null ? 0 : 4L * still.Width * still.Height);
            }
        }

        /// <summary>True while the ink picture is the quick one drawn during a zoom or pan (it is drawn properly at rest).</summary>
        public bool InkRough { get { return ink != null && inkRough; } }

        /// <summary>Gives the ink picture's memory back (the layer is hidden); it is drawn again when it is next needed.</summary>
        public void ReleaseInk()
        {
            if (ink != null) ink.Dispose();
            ink = null;
            kept.Clear();
            inkKey = null; inkGround = null; inkSheet = null;
            inkRough = false;
        }

        /// <summary>A mark that will look the same in every frame from now on (until it is changed, moved or removed).</summary>
        static bool Settled(Mark m, double now) { return m.Finished && !m.Temporary && m.Alpha == 1 && !m.Animating(now); }

        /// <summary>
        /// Brings the ink picture up to date and returns how many marks (from the first) it holds. New settled marks on
        /// top are only added to it; a mark removed, changed or put back has just its area drawn again; another sheet,
        /// ground, view or size draws it all again.
        /// </summary>
        int UpdateInk(Bitmap backdrop, double now)
        {
            var marks = Current.Marks;
            int settled = 0;
            if (typing == null)   // the ruled lines for typing lie under every mark: then only the ground is kept
                while (settled < marks.Count && Settled(marks[settled], now)) settled++;
            var frozen = Book.Frozen;
            Bitmap still = Book.OnBoard ? null : frozen != null ? frozen.Backdrop : backdrop;
            if (settled == 0 && still == null && !Book.OnBoard) { ReleaseInk(); return 0; }

            // a pan alone is not in the key: the picture is moved instead (Scroll)
            string key = W + "|" + H + "|" + (Book.OnBoard ? Board + "|" + RefH.ToString("R") : "-")
                + (Viewed ? "|" + View.Zoom.ToString("R") : "");
            var canvas = new Rectangle(0, 0, W, H);
            bool whole = ink == null || ink.Width != W || ink.Height != H || key != inkKey || !ReferenceEquals(still, inkGround) || !ReferenceEquals(Current, inkSheet)
                || (inkRough && !viewMoving);   // at rest again: the quick picture is drawn properly
            float panX = Viewed ? View.PanX : 0, panY = Viewed ? View.PanY : 0;
            if (!whole && (panX != inkPanX || panY != inkPanY)) whole = !Scroll(panX - inkPanX, panY - inkPanY, still, now);
            var damage = Rectangle.Empty;
            int same = 0;
            if (!whole)
            {
                while (same < kept.Count && same < settled && kept[same].Same(marks[same])) same++;
                if (same < kept.Count)
                {
                    // something under the top changed: the areas of the marks gone, changed or new are drawn again
                    var spot = new DirtyArea();
                    var old = new Dictionary<Mark, int>();
                    for (int i = same; i < kept.Count && !whole; i++)
                    {
                        if (old.ContainsKey(kept[i].Mark)) whole = true;
                        else old[kept[i].Mark] = i;
                    }
                    int last = -1;
                    for (int i = same; i < settled && !whole; i++)
                    {
                        var m = marks[i];
                        int j;
                        if (!old.TryGetValue(m, out j)) { spot.Add(InkScreen(m.Bounds)); continue; }
                        if (j < last) { whole = true; break; }   // marks changed order
                        last = j;
                        old.Remove(m);
                        if (!kept[j].Same(m)) { spot.Add(InkScreen(kept[j].Bounds)); spot.Add(InkScreen(m.Bounds)); }
                    }
                    foreach (var j in old.Values) spot.Add(InkScreen(kept[j].Bounds));
                    damage = spot.Take();
                    if (!damage.IsEmpty) damage.Inflate(2, 2);
                    damage = Rectangle.Intersect(damage, canvas);
                    if ((long)damage.Width * damage.Height * 2 > (long)W * H) whole = true;
                }
            }
            if (whole)
            {
                if (ink == null || ink.Width != W || ink.Height != H)
                {
                    if (ink != null) ink.Dispose();
                    ink = new Bitmap(W, H, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                }
                damage = canvas;
                same = 0;
                inkZoom = Viewed ? View.Zoom : 1; inkPanX = panX; inkPanY = panY;
                // enlarging the whole frozen screen smoothly takes long (4K: ~0.25 s): while the zoom moves it is
                // enlarged without smoothing, and smoothly once it rests
                inkRough = viewMoving && Book.Frozen != null && Viewed;
            }
            bool onTop = !whole && same == kept.Count;   // nothing under the top changed
            if (!damage.IsEmpty)
                using (var g = Graphics.FromImage(ink))
                {
                    g.SetClip(damage);
                    g.Clear(Color.Transparent);
                    PaintGround(g, still, whole && inkRough);
                    DrawMarks(g, marks, 0, settled, damage, now);
                }
            else if (onTop && kept.Count < settled)
                using (var g = Graphics.FromImage(ink)) DrawMarks(g, marks, kept.Count, settled, canvas, now);   // only the new marks
            kept.RemoveRange(same, kept.Count - same);
            for (int i = kept.Count; i < settled; i++) kept.Add(new Kept(marks[i]));
            inkKey = key; inkGround = still; inkSheet = Current;
            return settled;
        }

        /// <summary>A page rectangle on the ink picture (drawn through its own view, which may lag the real one by part of a pixel while it moves).</summary>
        RectangleF InkScreen(RectangleF page)
        {
            return new RectangleF(page.X * inkZoom + inkPanX, page.Y * inkZoom + inkPanY, page.Width * inkZoom, page.Height * inkZoom);
        }

        bool InkViewed { get { return inkZoom != 1 || inkPanX != 0 || inkPanY != 0; } }

        /// <summary>
        /// The view moved by (dx, dy) pixels at the same zoom: the ink picture is moved by as many whole pixels, and only
        /// the strips that come into view are drawn (ground, then the marks it holds). A move by a part of a pixel is
        /// rounded, and the picture drawn properly when the view rests. False when the move is too far to be worth it.
        /// </summary>
        bool Scroll(float dx, float dy, Bitmap still, double now)
        {
            int sx = (int)Math.Round(dx), sy = (int)Math.Round(dy);
            if ((long)Math.Abs(sx) * H + (long)Math.Abs(sy) * W > (long)W * H / 2) return false;
            if (sx != 0 || sy != 0) Shift(ink, sx, sy);
            inkPanX += sx; inkPanY += sy;
            if (inkPanX != (Viewed ? View.PanX : 0) || inkPanY != (Viewed ? View.PanY : 0)) inkRough = true;
            var strips = new List<Rectangle>(2);
            if (sx > 0) strips.Add(new Rectangle(0, 0, sx, H));
            if (sx < 0) strips.Add(new Rectangle(W + sx, 0, -sx, H));
            if (sy > 0) strips.Add(new Rectangle(0, 0, W, sy));
            if (sy < 0) strips.Add(new Rectangle(0, H + sy, W, -sy));
            if (strips.Count == 0) return true;
            var held = new List<Mark>(kept.Count);
            foreach (var k in kept) held.Add(k.Mark);   // what the picture holds (anything changed since is redrawn after)
            foreach (var r in strips)
                using (var g = Graphics.FromImage(ink))   // fresh for each strip, like the one PaintGround expects
                {
                    g.SetClip(r);
                    g.Clear(Color.Transparent);
                    PaintGround(g, still, false);
                    DrawMarks(g, held, 0, held.Count, r, now);
                }
            return true;
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll", EntryPoint = "RtlMoveMemory")]
        static extern void MoveMemory(IntPtr dest, IntPtr src, UIntPtr count);

        /// <summary>Moves the pixels of 'b' by (sx, sy) in place; what comes into view keeps old pixels (drawn over by the caller).</summary>
        static void Shift(Bitmap b, int sx, int sy)
        {
            int w = b.Width, h = b.Height;
            if (Math.Abs(sx) >= w || Math.Abs(sy) >= h) return;
            var data = b.LockBits(new Rectangle(0, 0, w, h), System.Drawing.Imaging.ImageLockMode.ReadWrite, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            try
            {
                long stride = data.Stride, scan = data.Scan0.ToInt64();
                var bytes = new UIntPtr((uint)((w - Math.Abs(sx)) * 4));
                int from = Math.Max(0, -sx) * 4, to = Math.Max(0, sx) * 4;
                // rows are moved from the side they move away from, so none is overwritten before it is moved
                if (sy > 0) for (int y = h - 1; y >= sy; y--) MoveMemory(new IntPtr(scan + y * stride + to), new IntPtr(scan + (y - sy) * stride + from), bytes);
                else for (int y = 0; y < h + sy; y++) MoveMemory(new IntPtr(scan + y * stride + to), new IntPtr(scan + (y - sy) * stride + from), bytes);
            }
            finally { b.UnlockBits(data); }
        }

        /// <summary>
        /// The ground under the marks, the same pixels as before the ink picture: the board paper (zoomed: the part in
        /// view, rulings still thin), the frozen screen (zoomed: the part in view, enlarged), or the given backdrop.
        /// All through the ink picture's view. rough: the frozen screen is enlarged without smoothing (fast).
        /// 'g' is fresh: only its clip is set.
        /// </summary>
        void PaintGround(Graphics g, Bitmap still, bool rough)
        {
            var canvas = new Rectangle(0, 0, W, H);
            bool viewed = InkViewed;
            if (Book.OnBoard)
            {
                Paper.Paint(g, Board, canvas, RefH, inkZoom, viewed ? new PointF(inkPanX, inkPanY) : PointF.Empty);
                return;
            }
            if (still == null) return;
            g.CompositingMode = CompositingMode.SourceCopy;
            if (Book.Frozen != null && viewed)
            {
                var seen = new RectangleF(-inkPanX / inkZoom, -inkPanY / inkZoom, W / inkZoom, H / inkZoom);
                using (var ia = new System.Drawing.Imaging.ImageAttributes())
                {
                    ia.SetWrapMode(WrapMode.TileFlipXY);   // the edges are not blended with transparency
                    g.InterpolationMode = rough ? InterpolationMode.NearestNeighbor : InterpolationMode.Bilinear;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.DrawImage(still, canvas, seen.X, seen.Y, seen.Width, seen.Height, GraphicsUnit.Pixel, ia);
                }
            }
            else
            {
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.None;
                g.DrawImage(still, canvas, canvas, GraphicsUnit.Pixel);
            }
            g.CompositingMode = CompositingMode.SourceOver;
        }

        /// <summary>Draws marks[from .. to) that reach into 'area' (canvas pixels), through the ink picture's view.</summary>
        void DrawMarks(Graphics g, List<Mark> marks, int from, int to, Rectangle area, double now)
        {
            g.CompositingMode = CompositingMode.SourceOver;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.InterpolationMode = InterpolationMode.Bilinear;
            var saved = g.Save();
            RectangleF seen = area;
            if (InkViewed)
            {
                seen = new RectangleF((area.X - inkPanX) / inkZoom, (area.Y - inkPanY) / inkZoom, area.Width / inkZoom, area.Height / inkZoom);
                g.TranslateTransform(inkPanX, inkPanY);
                g.ScaleTransform(inkZoom, inkZoom);
            }
            TextMark.Halo = !PlainRulings;   // «Vở ô li»: no white edge cutting the rulings by the letters (YC-057)
            try { for (int i = from; i < to; i++) if (marks[i].Bounds.IntersectsWith(seen)) marks[i].Draw(g, now); }
            finally { TextMark.Halo = true; }
            g.Restore(saved);
        }

        // ---- ink ----

        public void BeginStroke(PointF p, bool highlighter, bool temporary = false)
        {
            EndAll();
            var c = Ink;
            if (highlighter && (Catalog.IsDarkBoard(Board) || c.GetBrightness() > 0.85f)) c = Theme.Yellow;   // a pale highlighter would not show
            pen = new PenMark { Color = c, Width = InkWidth * NewMarkScale, Highlighter = highlighter, Start = Clock.Now, Temporary = temporary };
            pen.Add(p);
            if (temporary) Current.Marks.Add(pen); else Current.Add(pen);
            Touch(pen.Bounds);
        }

        public void ExtendStroke(PointF p)
        {
            if (pen == null) return;
            var last = pen.Pts[pen.Pts.Count - 1];
            if (Math.Abs(p.X - last.X) + Math.Abs(p.Y - last.Y) < 1.5f) return;   // ignore jitter
            // only the end of the line changes: the old last piece with its round end, then the new pieces
            Touch(pen.TailBounds(2));
            pen.Add(p);
            Touch(pen.TailBounds(3));
        }

        public void BeginShape(string kind, PointF from, PointF to)
        {
            EndAll();
            shape = new ShapeMark { Kind = kind, P0 = from, Color = Ink, Width = InkWidth * NewMarkScale, Start = Clock.Now };
            shape.SetEnd(to);
            Current.Add(shape);
            Touch(shape.Bounds);
        }

        public void UpdateShape(PointF to)
        {
            if (shape == null) return;
            Touch(shape.Bounds);
            shape.SetEnd(to);
            Touch(shape.Bounds);
        }

        public void AddStamp(string kind, PointF center)
        {
            double now = Clock.Now;
            var s = new StampMark { Kind = kind, Center = center, Size = (float)(RefH * 0.085) * NewMarkScale, Start = now, Done = now };
            s.Layout();
            Current.Add(s);
            Touch(s.Bounds);
        }

        /// <summary>
        /// The eraser (at page point p) lifts every mark it passes over; the whole wipe becomes one undo step when it
        /// ends. Its circle keeps its size on screen, so on the page its radius is 1/zoom as big.
        /// </summary>
        public void EraseAt(PointF p)
        {
            if (wiped == null) wiped = new List<Mark>();
            float r = (Look.EraserRadius > 0 ? Look.EraserRadius : InkWidth * 3) / PageZoom;
            var reach = new RectangleF(p.X - r, p.Y - r, 2 * r, 2 * r);
            foreach (var m in Current.Marks.Where(m => m.Bounds.IntersectsWith(reach) && m.Hit(p, r)).ToList())
            {
                wiped.Add(m);
                Current.Lift(m);
                Touch(m.Bounds);
            }
        }

        /// <summary>Finishes the line, shape, wipe or picture drag in progress.</summary>
        public void EndAll()
        {
            double now = Clock.Now;
            Pictures.Release();
            if (pen != null) { pen.Done = now; pen = null; }
            if (shape != null) { shape.Done = now; shape = null; }
            if (wiped != null)
            {
                var gone = wiped;
                wiped = null;
                Current.Marks.AddRange(gone);   // put back for a moment so the removal is recorded as one step
                Current.Remove(gone);
            }
        }

        /// <summary>
        /// A second finger landed: the line in progress was only the first finger touching down if it is very new and
        /// very short (<see cref="TouchRules.DropFresh"/>). Such a line is taken back entirely (not left as a dot, not
        /// in undo); anything else is just ended. True when a line was dropped.
        /// </summary>
        public bool DropFreshStroke(double now)
        {
            var p = pen;
            if (p == null) return false;
            float length = 0;
            for (int i = 1; i < p.Pts.Count; i++)
            {
                float dx = p.Pts[i].X - p.Pts[i - 1].X, dy = p.Pts[i].Y - p.Pts[i - 1].Y;
                length += (float)Math.Sqrt(dx * dx + dy * dy);
            }
            if (!TouchRules.DropFresh(now - p.Start, length * PageZoom)) return false;
            Touch(p.Bounds);
            pen = null;
            Current.Forget(p);
            return true;
        }

        // undo may move a picture away from its old place: repaint everything (rare, so cheap enough)
        public void Undo() { EndAll(); Current.Undo(); repaintAll = true; }
        public void Redo() { EndAll(); Current.Redo(); repaintAll = true; }

        public void ClearInk()
        {
            EndAll();
            var all = Current.Marks.ToList();
            foreach (var m in all) Touch(m.Bounds);
            Current.Remove(all);
            Current.Caret = null;
        }

        /// <summary>Wipes the screen sheet completely (history too): used when Phấn Trắng is switched off.</summary>
        public void ClearScreen()
        {
            pen = null; shape = null; wiped = null;
            Thaw();
            foreach (var m in Book.Screen.Marks) Touch(m.Bounds);
            Book.Screen.Clear();
            StopTyping();
        }

        // ---- typing ----

        /// <summary>Where the next typed line starts on the current sheet.</summary>
        public PointF Caret
        {
            get { return Current.Caret ?? new PointF(W * 0.07f, H * 0.08f); }
            set { Current.Caret = value; }
        }

        public bool Typing { get { return typing != null; } }
        /// <summary>The line being typed, or null.</summary>
        public TextMark TypingLine { get { return typing; } }
        /// <summary>The dashed box around the line being typed (page coordinates), empty when not typing.</summary>
        public RectangleF TypingFrame { get { return typingFrame; } }

        // ---- typing on «Vở ô li» (YC-052, YC-057): letters stand on the bold lines, the small letters ½–4 ô li tall ----

        float typingRows;                  // the ô li size asked for with the line being typed (0: none)
        float placedBaseline = float.NaN;  // the bold line the caret was put on …
        PointF placedCaret;                // … while the caret is still this point
        PointF typingAnchor;               // the line's place before its first letter is lined up (YC-056): the caret

        /// <summary>Typing follows the lines of the page: the board is «Vở ô li» and «Kẻ dòng khi gõ chữ» is on.</summary>
        public bool OliTyping { get { return TypeLines && Book.OnBoard && Board == "oli"; } }

        /// <summary>The page shown is «Vở ô li»: typed letters get no white edge there (YC-057), so the rulings stay whole.</summary>
        public bool PlainRulings { get { return Book.OnBoard && Board == "oli"; } }

        static float OliRowsOrOne(float rows) { return rows > 0 ? rows : 1; }

        /// <summary>
        /// The font size (page units, any zoom) whose small letters are 'rows' ô li tall, counted from the top of the bold line
        /// they stand on (YC-057): from the lowest ink of a c e i m n o u x up to the top of x, measured on the font itself.
        /// </summary>
        public float OliPx(string fontId, float rows)
        {
            var ink = TextRuns.OliInk(fontId);
            return OliRowsOrOne(rows) * Paper.OliCell(RefH) / Math.Max(0.2f, ink[0] + ink[1]);
        }

        /// <summary>How far Enter moves on «Vở ô li»: four times the small letters, at least one big square (½ and 1 ô li: 4 ô li; 2: 8; 4: 16), so every line stands on a bold line.</summary>
        public float OliLineStep(float rows) { return 4 * Math.Max(1, OliRowsOrOne(rows)) * Paper.OliCell(RefH); }

        /// <summary>How far (screen px) above the top of the bold line, as drawn, the ink of the small letters ends: they stand on it, none of the ink on the line.</summary>
        public const float OliInkGap = 0.3f;

        /// <summary>
        /// Where the baseline of a line in 'fontId' at 'px' goes so that its small letters stand on the bold line at 'rule'
        /// (YC-057): their lowest ink ends right on top of the line as it is drawn now (the line is one screen pixel high, the
        /// pixel row its middle rounds to), <see cref="OliInkGap"/> pixel above it, and none of the ink below it.
        /// </summary>
        public float OliStand(float rule, string fontId, float px)
        {
            float zoom = View.Zoom > 0 ? View.Zoom : 1, pan = View.PanY;
            double row = Math.Ceiling(rule * zoom + pan - 0.5);   // the pixel row the paper draws the bold line on
            float inkBottom = (float)((row - OliInkGap - pan) / zoom);
            return inkBottom - TextRuns.OliInk(fontId)[0] * px;
        }

        /// <summary>The bold line nearest to y (YC-056; on the line: that line), moved down while there is no room above it for capitals and tall letters (2.5 × the small letters).</summary>
        public float OliBaseline(float y, float rows)
        {
            float square = Paper.OliSquare(RefH), first = Paper.OliFirstBold(RefH), need = 2.5f * OliRowsOrOne(rows) * Paper.OliCell(RefH);
            int n = (int)Math.Max(0, Math.Floor((y - first) / square + 0.5));
            while (first + n * square - need < -0.01f) n++;
            return first + n * square;
        }

        /// <summary>The bold line down the page nearest to x (YC-056), never left of the first one (by the red margin).</summary>
        public float OliColumn(float x)
        {
            float square = Paper.OliSquare(RefH), first = Paper.OliFirstColumn(RefH);
            return x <= first ? first : first + (float)Math.Floor((x - first) / square + 0.5) * square;
        }

        /// <summary>
        /// How far a line on «Vở ô li» is moved from its place so that the ink of its first letter starts right on the bold line
        /// down the page (YC-056): letters have a little room on their left (B: 0.04–0.08 em), joined ones a lead-in stroke
        /// reaching left of it (Playwrite VN b, h, l: −0.1 em). A line starting with a space keeps its place.
        /// </summary>
        public static float OliInkShift(string text, string fontId, float px)
        {
            float left = TextRuns.InkLeft(text, fontId, px);
            return float.IsNaN(left) ? 0 : -left;
        }

        /// <summary>
        /// Where a click at 'at' puts the next line (its top left). On «Vở ô li»: on the bold line nearest the click, at the
        /// bold line down the page nearest it. Otherwise as before: the ruled line under the click (or just above it, lines off).
        /// </summary>
        public PointF SnapCaret(PointF at, string fontId, float px, float oliRows)
        {
            if (oliRows > 0 && OliTyping)
            {
                float size = OliPx(fontId, oliRows), baseLine = OliBaseline(at.Y, oliRows);
                var p = new PointF(OliColumn(at.X), OliStand(baseLine, fontId, size) - TextRuns.Baseline(fontId, size));   // standing on it (YC-057)
                placedBaseline = baseLine;
                placedCaret = p;
                return p;
            }
            return new PointF(at.X, TypeLines ? SnapToLine(at.Y, px) : at.Y - px * 0.6f);
        }

        /// <summary>
        /// Shows the line being typed, with a blinking caret, at the sheet's caret. oliRows &gt; 0: on «Vở ô li» the
        /// line takes that ô li size (px is not used) and keeps to the lines of the page.
        /// </summary>
        public void ShowTyping(string text, string fontId, float px, float oliRows = 0)
        {
            if (typing == null) typing = new TextMark { ShowCaret = true, Start = Clock.Now };
            else Touch(typing.Bounds);
            typingRows = oliRows;
            bool oli = oliRows > 0 && OliTyping;
            var at = Caret;
            if (oli)
            {
                px = OliPx(fontId, oliRows);
                // the line it was put on (another font or size keeps it), else the line under the caret's letters
                float wanted = !float.IsNaN(placedBaseline) && at == placedCaret ? placedBaseline : at.Y + TextRuns.Baseline(fontId, px);
                float baseLine = OliBaseline(wanted, oliRows);
                at = new PointF(OliColumn(at.X), OliStand(baseLine, fontId, px) - TextRuns.Baseline(fontId, px));
                Caret = at;
                placedBaseline = baseLine;
                placedCaret = at;
            }
            typingAnchor = at;
            if (oli) at = new PointF(at.X + OliInkShift(text, fontId, px), at.Y);   // the first letter's ink on the bold line down the page
            typing.Text = text ?? "";
            typing.FontId = fontId;
            typing.Px = px;
            typing.LineStep = oli ? OliLineStep(oliRows) : 0;
            typing.Color = Ink;
            typing.Pos = at;
            typing.Layout();
            Touch(typing.Bounds);
            Touch(typingFrame);
            typingFrame = LineFrame(typing);
            Touch(typingFrame);
            float step = TypeLines && !oli ? typing.LineHeight : 0;   // the page's own lines need no more
            if (step != guideStep) { guideStep = step; repaintAll = true; }
        }

        public void StopTyping()
        {
            if (typing == null) return;
            Touch(typing.Bounds);
            Touch(typingFrame);
            typingFrame = RectangleF.Empty;
            if (guideStep > 0) { guideStep = 0; repaintAll = true; }
            typing = null;
        }

        /// <summary>Where the ruled lines start: the first line sits where typing starts on an empty sheet.</summary>
        float GuideTop { get { return H * 0.08f; } }

        /// <summary>The top of the ruled line a click at height y falls on (lines are one text line apart).</summary>
        public float SnapToLine(float y, float px)
        {
            float step = Math.Max(1, px * 1.3f), top = GuideTop;
            float row = (float)Math.Floor((y - top) / step);
            float at = top + row * step;
            while (at < 0) at += step;
            return at;
        }

        /// <summary>A dashed box around the line being typed, like a text box in PowerPoint: it shows where the words go.</summary>
        RectangleF LineFrame(TextMark t)
        {
            float pad = t.Px * 0.25f;
            float right = Math.Max(t.Bounds.Right - 12, t.Pos.X + W * 0.3f);
            right = Math.Min(right, W - 6);
            // down to just under the letters' baseline, wherever the font puts it (Playwrite VN: 1.74 em down)
            float bottom = Math.Max(t.Pos.Y + t.LineHeight + t.Px * 0.05f, t.Pos.Y + t.Baseline + t.Px * 0.3f);
            return RectangleF.FromLTRB(Math.Max(2, t.Pos.X - pad), Math.Max(2, t.Pos.Y - t.Px * 0.12f), Math.Max(t.Pos.X + pad, right), Math.Min(H - 2, bottom));
        }

        /// <summary>The heights of the faint ruled lines drawn while typing (none on «Vở ô li»): on the baseline of the letters.</summary>
        public List<float> GuideLines()
        {
            var list = new List<float>();
            if (typing == null || guideStep <= 0) return list;
            float y = GuideTop + typing.Baseline;
            y -= guideStep * (float)Math.Floor(y / guideStep);
            for (; y < H; y += guideStep) list.Add(y);
            return list;
        }

        void PaintGuides(Graphics g, RectangleF area)
        {
            if (typing == null) return;
            float width = Math.Max(1f, H / 900f);
            if (guideStep > 0)
                using (var line = new Pen(Color.FromArgb(60, typing.Color), width) { DashPattern = new[] { 6f, 5f } })
                    foreach (float y in GuideLines())
                        if (y >= area.Top - 2 && y <= area.Bottom + 2) g.DrawLine(line, 0, y, W, y);
            if (typingFrame.Width > 0)
                using (var box = new Pen(Color.FromArgb(170, Theme.Yellow), Math.Max(1.5f, width * 1.5f)) { DashPattern = new[] { 4f, 3f } })
                    g.DrawRectangle(box, typingFrame.X, typingFrame.Y, typingFrame.Width, typingFrame.Height);
        }

        /// <summary>Puts the typed line on the sheet (undoable) and moves the caret one line down.</summary>
        public void CommitTyping()
        {
            if (typing == null) return;
            var t = typing;
            if (t.Text.Trim().Length > 0)
            {
                double now = Clock.Now;
                var line = new TextMark { Text = t.Text.TrimEnd(), FontId = t.FontId, Px = t.Px, Pos = t.Pos, Color = t.Color, Start = now, Done = now, LineStep = t.OwnLineStep };
                line.Layout();
                Current.Add(line);
                Touch(line.Bounds);
            }
            var anchor = typingAnchor;   // the line's place before its first letter was lined up (YC-056)
            Caret = new PointF(anchor.X, anchor.Y + t.LineStep);
            if (!float.IsNaN(placedBaseline) && anchor == placedCaret) { placedBaseline += t.LineStep; placedCaret = Caret; }
            ShowTyping("", t.FontId, t.Px, typingRows);
        }

        /// <summary>Takes back the last typed line on this sheet ("Xoá dòng cuối") and puts the caret where it was.</summary>
        public void RemoveLastLine()
        {
            var last = Current.Marks.OfType<TextMark>().LastOrDefault();
            if (last == null) return;
            Current.Remove(new Mark[] { last });
            Touch(last.Bounds);
            var at = last.OwnLineStep > 0 ? new PointF(last.Pos.X - OliInkShift(last.Text, last.FontId, last.Px), last.Pos.Y) : last.Pos;   // ô li: before its first letter was lined up
            Caret = at;
            placedCaret = at;
            placedBaseline = at.Y + last.Baseline;   // its line, whatever font the next one is in
            if (typing != null) ShowTyping(typing.Text, typing.FontId, typing.Px, typingRows);
        }

        // ---- frames ----

        /// <summary>Fades "Vẽ tạm" lines, removing them once gone; keeps popping stamps and the caret moving.</summary>
        void Age(double now)
        {
            const double FadeLength = 0.6;
            var marks = Current.Marks;
            for (int i = marks.Count - 1; i >= 0; i--)
            {
                var m = marks[i];
                if (m.Animating(now)) Touch(m.Bounds);
                if (!m.Finished || !m.Temporary)
                {
                    if (m.Alpha != 1) { m.Alpha = 1; Touch(m.Bounds); }
                    continue;
                }
                double t = now - m.Done - VanishAfter;
                if (t <= 0) continue;
                Touch(m.Bounds);
                if (t >= FadeLength) { marks.RemoveAt(i); continue; }
                double k = t / FadeLength;
                m.Alpha = (float)(1 - k * k);
            }
            long blink = (long)(now * 2);
            if (typing != null && blink != lastBlink) Touch(typing.Bounds);
            lastBlink = blink;
        }

        /// <summary>Moves the pointer to (x, y) and advances animations by dt seconds. Returns the area to repaint.</summary>
        public Rectangle Frame(double x, double y, double dt, double now)
        {
            if (W <= 1 || H <= 1) return Rectangle.Empty;
            pointer = new PointF((float)x, (float)y);
            Look.Advance(dt);
            if (View.Version != seenView) { seenView = View.Version; viewMovedAt = now; Invalidate(); }
            viewMoving = now - viewMovedAt < SharpenAfter;
            if (inkRough && !viewMoving && ink != null) Invalidate();   // the view rests: draw the quick picture properly
            Age(now);
            Pictures.Follow(ToPage(pointer));

            string state = Look.State(x, y, now);
            if (state != lastLook || repaintAll)
            {
                var area = Look.Area(pointer.X, pointer.Y, now);
                dirty.Add(lastLookArea);
                dirty.Add(area);
                lastLookArea = area;
                lastLook = state;
            }
            var r = dirty.Take();
            if (repaintAll) { r = new Rectangle(0, 0, W, H); repaintAll = false; }
            if (r.IsEmpty) return r;
            r.Inflate(2, 2);
            return Rectangle.Intersect(r, new Rectangle(0, 0, W, H));
        }
        /// <summary>
        /// Repaints 'area': the board (or the given backdrop, or transparency) with the settled marks, copied from the
        /// ink picture, then the marks still changing, typing, pictures and the pointer.
        /// </summary>
        public void Paint(Graphics g, Rectangle area, Bitmap backdrop = null)
        {
            double now = Clock.Now;
            int settled = UpdateInk(backdrop, now);
            g.SetClip(area);
            g.CompositingMode = CompositingMode.SourceCopy;
            if (ink != null)
            {
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.None;
                g.DrawImage(ink, area, area, GraphicsUnit.Pixel);
            }
            else g.Clear(Color.Transparent);
            g.CompositingMode = CompositingMode.SourceOver;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.InterpolationMode = InterpolationMode.Bilinear;

            // the sheet itself through the view (page coordinates); at 100 % nothing is transformed
            bool viewed = Viewed;
            var saved = g.Save();
            RectangleF seen = area;
            if (viewed)
            {
                seen = View.ToPage(area);
                g.TranslateTransform(View.PanX, View.PanY);
                g.ScaleTransform(View.Zoom, View.Zoom);
            }
            PaintGuides(g, seen);
            var marks = Current.Marks;
            TextMark.Halo = !PlainRulings;
            try
            {
                for (int i = settled; i < marks.Count; i++) if (marks[i].Bounds.IntersectsWith(seen)) marks[i].Draw(g, now);
                if (typing != null) typing.Draw(g, now);
            }
            finally { TextMark.Halo = true; }
            Pictures.PaintPlacing(g, now);
            g.Restore(saved);
            // then what belongs to the screen, the same size at any zoom
            Pictures.PaintHandles(g);
            Look.Paint(g, pointer.X, pointer.Y, now);
            g.ResetClip();
        }
    }

    /// <summary>The see-through window covering the monitor Phấn Trắng is working on, showing a <see cref="Stage"/>.</summary>
    public sealed class ScreenLayer
    {
        readonly GlassWindow glass = new GlassWindow(true);
        public readonly Stage Stage = new Stage();
        PixelBuffer buffer;              // only while shown (YC-049)
        RECT monitor;
        bool covered;                    // a monitor was given (Cover)
        bool sendAll = true;

        public bool Visible { get; private set; }
        public RECT Monitor { get { return monitor; } }

        /// <summary>A zoom or two-finger move on the layer (only while it <see cref="TakesTouch"/>), on the UI thread.</summary>
        public event Action<TouchGesture> Gesture;
        /// <summary>True while the layer catches touches (and so two-finger gestures) instead of letting them through.</summary>
        public bool TakesTouch { get; private set; }

        public ScreenLayer() { glass.Handles = OnMessage; }

        /// <summary>The window's extended style now (for the self-tests).</summary>
        public int ExStyle { get { return Win32.GetWindowLong(glass.Handle, Win32.GwlExStyle); } }

        /// <summary>
        /// Lets touches and clicks fall through to the window below (the usual see-through layer) or catches them, so
        /// Windows sends the layer the two-finger zoom and move. Only for a page that hides what is below: see
        /// <see cref="TouchRules.TakesTouch"/>. One finger still becomes the mouse, which the click gate handles as before.
        /// </summary>
        public void TakeTouch(bool want)
        {
            if (want == TakesTouch) return;
            TakesTouch = want;
            int ex = Win32.GetWindowLong(glass.Handle, Win32.GwlExStyle);
            Win32.SetWindowLong(glass.Handle, Win32.GwlExStyle, TouchRules.ClickThrough(ex, !want));
            if (want) ConfigureGestures();
        }

        void ConfigureGestures()
        {
            try
            {
                var config = TouchRules.Config();
                Win32.SetGestureConfig(glass.Handle, 0, (uint)config.Length, config, (uint)System.Runtime.InteropServices.Marshal.SizeOf(typeof(GESTURECONFIG)));
            }
            catch (EntryPointNotFoundException) { }   // no touch gestures in this Windows: nothing to set
        }

        bool OnMessage(System.Windows.Forms.Message m)
        {
            if (m.Msg == Win32.Wm.GestureNotify)
            {
                // Windows asks which gestures we want just before one starts
                ConfigureGestures();
                return false;
            }
            if (m.Msg != Win32.Wm.Gesture) return false;
            var info = new GESTUREINFO { cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf(typeof(GESTUREINFO)) };
            if (!Win32.GetGestureInfo(m.LParam, ref info)) return false;
            var g = TouchGesture.From(info);
            var report = Gesture;
            if (report != null && TakesTouch)
                try { report(g); }
                catch (Exception e) { Log.Write("cử chỉ chạm: " + e.Message); }
            // the zoom and the move are ours (and their handle is closed here); begin, end and the rest go on to DefWindowProc
            if (g.Kind != TouchKind.Zoom && g.Kind != TouchKind.Pan) return false;
            Win32.CloseGestureInfoHandle(m.LParam);
            return true;
        }

        public void Show()
        {
            if (Visible) return;
            Visible = true;
            Allocate();
            Stage.Reset();
            sendAll = true;
            glass.Show();
        }

        public void Hide()
        {
            if (!Visible) return;
            Visible = false;
            glass.Hide();
            Stage.Reset();
            Stage.ReleaseInk();   // a hidden layer keeps no picture of its ink; it is drawn again when shown
            // nor the screen-sized buffer (YC-049): switched off in the tray, or a monitor unplugged, it holds no memory;
            // the marks and pages stay on the Stage, and the next Show draws them all again
            if (buffer != null) { buffer.Dispose(); buffer = null; }
            sendAll = true;
        }

        /// <summary>Bytes of pictures the layer holds now: its buffer, the ink picture and a frozen screen (YC-049).</summary>
        public long Bytes { get { return (buffer == null ? 0 : 4L * buffer.W * buffer.H) + Stage.Bytes; } }

        /// <summary>The buffer for the monitor covered, made when the layer is to be seen.</summary>
        void Allocate() { if (buffer == null && covered) buffer = new PixelBuffer(monitor.Width, monitor.Height); }

        public void Raise() { glass.Raise(); }

        /// <summary>Moves the layer to another monitor (or adapts to a resolution change).</summary>
        public void Cover(RECT m)
        {
            if (covered && m.SameAs(monitor)) return;
            covered = true;
            monitor = m;
            if (buffer != null && (buffer.W != Math.Max(1, m.Width) || buffer.H != Math.Max(1, m.Height))) { buffer.Dispose(); buffer = null; }
            if (Visible) Allocate();   // a hidden layer gets its buffer when shown
            Stage.RefH = m.Height;
            Stage.Resize(m.Width, m.Height, true);
            Stage.Reset();
            sendAll = true;
        }

        public void Frame(double x, double y, double dt, double now)
        {
            if (buffer == null || !Visible) return;
            var area = Stage.Frame(x, y, dt, now);
            if (sendAll) area = new Rectangle(0, 0, buffer.W, buffer.H);
            if (area.IsEmpty) return;
            Stage.Paint(buffer.G, area);
            buffer.Show(glass.Handle, monitor.Left, monitor.Top, sendAll ? (Rectangle?)null : area);
            sendAll = false;
        }
    }
}
