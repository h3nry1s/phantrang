using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;

namespace PhanTrang
{
    /// <summary>
    /// One sheet of marks: the screen itself, or one page of the board. Every change made through Add, Remove or
    /// Record goes into the sheet's own history, a list of reversible edits with a cursor (edits after the cursor
    /// are the ones that can be redone). The history keeps the last <see cref="HistoryLimit"/> edits.
    /// </summary>
    public class Sheet
    {
        public const int HistoryLimit = 500;

        public readonly List<Mark> Marks = new List<Mark>();
        /// <summary>Where the next typed line goes on this sheet.</summary>
        public PointF? Caret;
        /// <summary>The board kind this page shows (each page keeps its own).</summary>
        public string Board;

        /// <summary>An edit that can be taken back and done again. Each returns false if it no longer applies.</summary>
        sealed class Edit
        {
            public Func<bool> Back, Again;
            /// <summary>The mark this step added, if it is a plain "added" step.</summary>
            public Mark Added;
        }

        readonly List<Edit> history = new List<Edit>();
        int cursor;   // history[0 .. cursor) are done; history[cursor ..) were undone

        public bool CanUndo { get { return cursor > 0; } }
        public bool CanRedo { get { return cursor < history.Count; } }

        void Push(Edit e)
        {
            if (cursor < history.Count) history.RemoveRange(cursor, history.Count - cursor);
            history.Add(e);
            if (history.Count > HistoryLimit) history.RemoveRange(0, history.Count - HistoryLimit);
            cursor = history.Count;
        }

        bool Put(IEnumerable<Mark> marks)
        {
            bool any = false;
            foreach (var m in marks) if (!Marks.Contains(m)) { Marks.Add(m); any = true; }
            return any;
        }

        bool Take(IEnumerable<Mark> marks)
        {
            bool any = false;
            foreach (var m in marks) any |= Marks.Remove(m);
            return any;
        }

        public void Add(Mark m)
        {
            Marks.Add(m);
            var one = new[] { m };
            Push(new Edit { Back = () => Take(one), Again = () => Put(one), Added = m });
        }

        /// <summary>Removes the given marks (those still on the sheet) as one undoable step.</summary>
        public void Remove(IEnumerable<Mark> marks)
        {
            var gone = marks.Where(Marks.Contains).ToArray();
            if (gone.Length == 0) return;
            Take(gone);
            Push(new Edit { Back = () => Put(gone), Again = () => Take(gone) });
        }

        /// <summary>
        /// Puts 'marks' in place of everything on the sheet as one undoable step (the ink of the zoomed screen picture
        /// coming back onto the live screen). False, and no step, if nothing changes.
        /// </summary>
        public bool Replace(IEnumerable<Mark> marks)
        {
            var before = Marks.ToArray();
            var after = marks.ToArray();
            if (before.SequenceEqual(after)) return false;
            Func<Mark[], bool> set = ms => { Marks.Clear(); Marks.AddRange(ms); return true; };
            set(after);
            Push(new Edit { Back = () => set(before), Again = () => set(after) });
            return true;
        }

        /// <summary>A change already made to a mark in place (a picture moved or turned), so it can be undone.</summary>
        public void Record(Mark m, Action undo, Action redo)
        {
            Push(new Edit
            {
                Back = () => { if (!Marks.Contains(m)) return false; undo(); return true; },
                Again = () => { if (!Marks.Contains(m)) return false; redo(); return true; },
            });
        }

        /// <summary>
        /// Takes back a mark just added as if it had never been: off the sheet, and its "added" step out of the undo
        /// history when it is the latest one (a dot left by the first finger of a pinch).
        /// </summary>
        public void Forget(Mark m)
        {
            if (!Marks.Remove(m)) return;
            if (cursor > 0 && cursor == history.Count && ReferenceEquals(history[cursor - 1].Added, m))
            {
                history.RemoveAt(cursor - 1);
                cursor--;
            }
        }

        /// <summary>Takes a mark off without a history entry (the eraser lifts marks while it is still moving).</summary>
        public void Lift(Mark m) { Marks.Remove(m); }

        /// <summary>Undoes the latest edit that still changes something. False if there was nothing to undo.</summary>
        public bool Undo()
        {
            while (cursor > 0)
                if (history[--cursor].Back()) return true;
            return false;
        }

        public bool Redo()
        {
            while (cursor < history.Count)
                if (history[cursor++].Again()) return true;
            return false;
        }

        /// <summary>
        /// Scales every mark (and the caret) by k and moves it by shift, see <see cref="Mark.Rescale"/>. The undo
        /// history is dropped: its edits hold positions in the old size and would put things back in the wrong place.
        /// </summary>
        public void Rescale(float k, PointF shift)
        {
            foreach (var m in Marks) m.Rescale(k, shift);
            if (Caret.HasValue) Caret = Geo.Map(Caret.Value, k, shift);
            history.Clear();
            cursor = 0;
        }

        /// <summary>
        /// The scale and shift that carry a page drawn on an oldW x oldH screen onto a newW x newH one: sizes follow the
        /// height and a different width is split evenly left and right.
        /// </summary>
        public static float RefitScale(int oldW, int oldH, int newW, int newH, out PointF shift)
        {
            float k = (float)newH / Math.Max(1, oldH);
            shift = new PointF((newW - oldW * k) / 2, 0);
            return k;
        }

        public void Clear()
        {
            Marks.Clear();
            history.Clear();
            cursor = 0;
            Caret = null;
        }
    }

    /// <summary>
    /// Board backgrounds: chalkboards and Vietnamese school paper, drawn to any size. A page can be drawn zoomed in
    /// (see <see cref="View"/>): the rulings move and spread with the page but stay as thin as at 100 %.
    /// </summary>
    public static class Paper
    {
        public static Bitmap Make(string kind, int w, int h, double refH)
        {
            return Make(kind, w, h, refH, 1, PointF.Empty);
        }

        /// <summary>The w x h bitmap showing a w x h page at bitmap = page × zoom + pan.</summary>
        public static Bitmap Make(string kind, int w, int h, double refH, float zoom, PointF pan)
        {
            var bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bmp)) Paint(g, kind, new Rectangle(0, 0, w, h), refH, zoom, pan);
            return bmp;
        }

        /// <summary>Paints the board into r. refH is the height the rulings are sized for (the real screen's height).</summary>
        public static void Paint(Graphics g, string kind, Rectangle r, double refH)
        {
            Paint(g, kind, r, refH, 1, PointF.Empty);
        }

        /// <summary>
        /// Paints a page the size of r, zoomed by 'zoom' and moved by 'pan' (pixels from r's corner). Lines keep their
        /// width at any zoom. Nothing is clipped here: the page beyond r is cut off by the bitmap or the caller's clip.
        /// </summary>
        public static void Paint(Graphics g, string kind, Rectangle r, double refH, float zoom, PointF pan)
        {
            var saved = g.Save();
            g.SmoothingMode = SmoothingMode.None;
            g.TranslateTransform(r.X, r.Y);
            var v = new Look(r.Width, r.Height, zoom, pan);
            switch (kind)
            {
                case "green": Chalkboard(g, v, refH); break;
                case "black": Fill(g, Color.FromArgb(28, 30, 33), v); break;
                case "oli": ExerciseBook(g, v, refH); break;
                case "grid": SquarePaper(g, v, refH); break;
                case "lines": RuledPaper(g, v, refH); break;
                default: Fill(g, Color.FromArgb(253, 253, 251), v); break;
            }
            g.Restore(saved);
        }

        /// <summary>The page size, and where a page position lands when the page is zoomed and moved.</summary>
        sealed class Look
        {
            public readonly int W, H;
            readonly float z, ox, oy;
            public Look(int w, int h, float zoom, PointF pan) { W = w; H = h; z = zoom; ox = pan.X; oy = pan.Y; }
            public float X(float x) { return x * z + ox; }
            public float Y(float y) { return y * z + oy; }
            public float Size(float d) { return d * z; }
            /// <summary>A line across the page at page height y.</summary>
            public void Row(Graphics g, Pen pen, float y) { g.DrawLine(pen, X(0), Y(y), X(W), Y(y)); }
            /// <summary>A line down the page at page position x.</summary>
            public void Column(Graphics g, Pen pen, float x) { g.DrawLine(pen, X(x), Y(0), X(x), Y(H)); }
        }

        static void Fill(Graphics g, Color c, Look v)
        {
            using (var b = new SolidBrush(c)) g.FillRectangle(b, v.X(0), v.Y(0), v.Size(v.W), v.Size(v.H));
        }

        static void Chalkboard(Graphics g, Look v, double refH)
        {
            var area = new RectangleF(v.X(0), v.Y(0), v.Size(Math.Max(1, v.W)), v.Size(Math.Max(1, v.H)));
            using (var shade = new LinearGradientBrush(area, Color.FromArgb(40, 90, 68), Color.FromArgb(30, 70, 53), 60f)) g.FillRectangle(shade, area);
            float edge = (float)Math.Max(4, refH * 0.016);
            using (var wood = new Pen(Theme.Frame, v.Size(edge))) g.DrawRectangle(wood, v.X(edge / 2), v.Y(edge / 2), v.Size(v.W - edge), v.Size(v.H - edge));
        }

        /// <summary>Lines at 'start', 'start + step', … across the whole height; every 'boldEvery'-th one stronger.</summary>
        static void Rows(Graphics g, Pen thin, Pen bold, int boldEvery, float start, float step, Look v)
        {
            int n = 0;
            for (float y = start; y <= v.H; y += step, n++) v.Row(g, n % boldEvery == 0 ? bold : thin, y);
        }

        // ---- Vở ô li geometry (page units), shared with typing on the lines (YC-052) ----

        /// <summary>One big square of «Vở ô li»: between two bold lines (4 ô li).</summary>
        public static float OliSquare(double refH) { return (float)(refH / 18); }
        /// <summary>One ô li: the gap between two ruled lines.</summary>
        public static float OliCell(double refH) { return OliSquare(refH) / 4; }
        /// <summary>Height of the first bold line; the next ones follow every <see cref="OliSquare"/>.</summary>
        public static float OliFirstBold(double refH) { return OliSquare(refH) * 0.6f; }
        /// <summary>The first bold line down the page, just right of the red margin; the next ones follow every <see cref="OliSquare"/>.</summary>
        public static float OliFirstColumn(double refH) { return OliSquare(refH) * 2.5f; }

        /// <summary>Vở ô li: tall squares, each split into 4 rows by 3 thin lines, with a red margin.</summary>
        static void ExerciseBook(Graphics g, Look v, double refH)
        {
            Fill(g, Color.FromArgb(253, 252, 247), v);
            float square = OliSquare(refH), left = OliFirstColumn(refH);
            using (var thin = new Pen(Color.FromArgb(214, 204, 236), 1))
            using (var bold = new Pen(Color.FromArgb(160, 140, 214), 1.4f))
            using (var margin = new Pen(Color.FromArgb(229, 90, 90), 1.6f))
            {
                Rows(g, thin, bold, 4, OliFirstBold(refH), OliCell(refH), v);
                for (float x = left; x < v.W; x += square) v.Column(g, bold, x);
                v.Column(g, margin, left - square * 0.12f);
            }
        }

        static void SquarePaper(Graphics g, Look v, double refH)
        {
            Fill(g, Color.FromArgb(252, 253, 255), v);
            float cell = (float)(refH / 24);
            using (var thin = new Pen(Color.FromArgb(205, 222, 242), 1))
            using (var bold = new Pen(Color.FromArgb(160, 192, 230), 1.2f))
            {
                Rows(g, thin, bold, 5, 0, cell, v);
                int n = 0;
                for (float x = 0; x < v.W; x += cell, n++) v.Column(g, n % 5 == 0 ? bold : thin, x);
            }
        }

        static void RuledPaper(Graphics g, Look v, double refH)
        {
            Fill(g, Color.FromArgb(253, 253, 250), v);
            float gap = (float)(refH / 15);
            using (var rule = new Pen(Color.FromArgb(170, 200, 235), 1.3f))
            using (var margin = new Pen(Color.FromArgb(229, 110, 110), 1.6f))
            {
                Rows(g, rule, rule, 1, gap * 1.6f, gap, v);
                v.Column(g, margin, gap * 1.8f);
            }
        }
    }
}
