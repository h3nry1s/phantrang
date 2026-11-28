using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace PhanTrang
{
    /// <summary>Line icons for the toolbar, drawn in code so they stay crisp at any size.</summary>
    public static class ToolIcons
    {
        public static void Draw(Graphics g, string icon, Rectangle r, Color col, bool onDark)
        {
            if (ClassArt.Icon(g, icon, r, col, onDark)) return;   // the classroom tools have their own, more playful icons
            float u = r.Width / 24f, cx = r.Left + r.Width / 2f, cy = r.Top + r.Height / 2f;
            var st = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            string kind = icon, arg = "";
            int colon = icon.IndexOf(':');
            if (colon >= 0) { kind = icon.Substring(0, colon); arg = icon.Substring(colon + 1); }
            // whole-pixel stroke on whole-pixel points: no grey half-pixel edges
            using (var pen = new Pen(col, Math.Max(2f, (float)Math.Round(1.9f * u))) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            using (var brush = new SolidBrush(col))
            {
                Func<float, float, PointF> P = (x, y) => new PointF((float)Math.Round(r.Left + x * u), (float)Math.Round(r.Top + y * u));
                switch (kind)
                {
                    case "pointer":
                        Pointers.DrawIcon(g, arg, new RectangleF(r.X - 2 * u, r.Y - 2 * u, r.Width + 4 * u, r.Height + 4 * u));
                        break;
                    case "type":
                        g.DrawRectangle(pen, r.Left + 2 * u, r.Top + 6 * u, 20 * u, 12 * u);
                        foreach (var x in new[] { 6f, 10f, 14f, 18f }) g.FillEllipse(brush, r.Left + x * u - 0.9f * u, r.Top + 9.2f * u, 1.8f * u, 1.8f * u);
                        g.DrawLine(pen, P(7, 14.5f), P(17, 14.5f));
                        break;
                    case "shape":
                        if (arg == "line") g.DrawLine(pen, P(4, 20), P(20, 4));
                        else if (arg == "rect") g.DrawRectangle(pen, r.Left + 3 * u, r.Top + 6 * u, 18 * u, 12 * u);
                        else if (arg == "ellipse") g.DrawEllipse(pen, r.Left + 3 * u, r.Top + 4 * u, 18 * u, 16 * u);
                        else { g.DrawLine(pen, P(4, 20), P(19, 5)); g.DrawLines(pen, new[] { P(11, 5), P(19, 5), P(19, 13) }); }
                        break;
                    case "stamp":
                        g.Restore(st);
                        StampMark.DrawAt(g, arg, new PointF(cx, cy), arg == "totlam" ? r.Width * 0.66f : r.Width * 1.05f, 1);
                        return;
                    case "draw":
                        g.DrawPolygon(pen, new[] { P(4, 20), P(5, 15.5f), P(16, 4.5f), P(19.5f, 8), P(8.5f, 19) });
                        g.DrawLine(pen, P(14, 6.5f), P(17.5f, 10));
                        break;
                    case "hl":
                        using (var hb = new Pen(Color.FromArgb(220, 242, 194, 48), 4.5f * u)) g.DrawLine(hb, P(3, 21), P(21, 21));
                        g.DrawPolygon(pen, new[] { P(9, 15), P(6, 18), P(11, 18) });
                        g.DrawPolygon(pen, new[] { P(9, 15), P(17, 7), P(20, 10), P(12, 18) });
                        break;
                    case "vanish":
                        g.DrawPolygon(pen, new[] { P(10, 18), P(11, 14), P(19, 6), P(22, 9), P(14, 17) });
                        for (int d = 0; d < 3; d++)
                            using (var dot = new SolidBrush(Color.FromArgb(220 - d * 70, col)))
                                g.FillEllipse(dot, P(6.5f - d * 2.2f, 19 + d * 0.6f).X - 1.6f * u, P(6.5f - d * 2.2f, 19 + d * 0.6f).Y - 1.6f * u, 3.2f * u, 3.2f * u);
                        break;
                    case "power":
                        using (var red = new Pen(onDark ? col : Theme.Red, Math.Max(2f, (float)Math.Round(2.1f * u))) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        {
                            var pr = new RectangleF(P(5, 6).X, P(5, 6).Y, 14 * u, 14 * u);
                            g.DrawArc(red, pr, -55, 290);
                            g.DrawLine(red, P(12, 3), P(12, 12));
                        }
                        break;
                    case "eraser":
                        g.DrawPolygon(pen, new[] { P(5, 15), P(13, 7), P(18, 12), P(13, 17), P(8, 17) });
                        g.DrawLine(pen, P(8, 20), P(20, 20));
                        break;
                    case "color":
                        var c = Catalog.Hex(arg);
                        var cr = new RectangleF(r.Left + 3 * u, r.Top + 3 * u, 18 * u, 18 * u);
                        using (var b = new SolidBrush(c)) g.FillEllipse(b, cr);
                        using (var ring = new Pen(onDark ? Theme.Chalk : Theme.Line, 1.5f * u)) g.DrawEllipse(ring, cr);
                        break;
                    case "width":
                        float w = arg == "thin" ? 1.4f : arg == "thick" ? 5.5f : 3f;
                        using (var wp = new Pen(col, w * u) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                            g.DrawBezier(wp, P(3, 15), P(9, 4), P(14, 20), P(21, 9));
                        break;
                    case "undo":
                        g.DrawLines(pen, new[] { P(9, 14), P(4, 9), P(9, 4) });
                        g.DrawBezier(pen, P(4, 9), P(14, 9), P(20, 9), P(20, 14.5f));
                        g.DrawBezier(pen, P(20, 14.5f), P(20, 18), P(17, 20), P(13, 20));
                        break;
                    case "redo":
                        g.DrawLines(pen, new[] { P(15, 14), P(20, 9), P(15, 4) });
                        g.DrawBezier(pen, P(20, 9), P(10, 9), P(4, 9), P(4, 14.5f));
                        g.DrawBezier(pen, P(4, 14.5f), P(4, 18), P(7, 20), P(11, 20));
                        break;
                    case "clear":
                        g.DrawLine(pen, P(3, 6), P(21, 6));
                        g.DrawLines(pen, new[] { P(8, 6), P(8, 4), P(16, 4), P(16, 6) });
                        g.DrawLines(pen, new[] { P(6, 6), P(7, 20), P(17, 20), P(18, 6) });
                        break;
                    case "board":
                        var br = new RectangleF(r.Left + 2 * u, r.Top + 3 * u, 20 * u, 14 * u);
                        if (arg == "" || arg == "none")
                        {
                            g.DrawRectangle(pen, br.X, br.Y, br.Width, br.Height);
                            g.DrawLine(pen, P(8, 21), P(16, 21));
                            g.DrawLine(pen, P(12, 17), P(12, 21));
                            break;
                        }
                        Paper.Paint(g, arg, Rectangle.Round(br), 120);
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        using (var edge = new Pen(onDark ? Theme.Chalk : Theme.Text, 1.3f * u)) g.DrawRectangle(edge, br.X, br.Y, br.Width, br.Height);
                        g.DrawLine(pen, P(8, 21), P(16, 21));
                        g.DrawLine(pen, P(12, 17), P(12, 21));
                        break;
                    case "swatch":
                        var sw = new Rectangle((int)(r.Left + 1 * u), (int)(r.Top + 4 * u), (int)(22 * u), (int)(16 * u));
                        if (arg == "none")
                        {
                            using (var dash = new Pen(col, Math.Max(1.5f, 1.5f * u)) { DashStyle = DashStyle.Dash }) g.DrawRectangle(dash, sw);
                            g.DrawLine(pen, P(5, 17), P(19, 7));
                            break;
                        }
                        using (var clip = PhanTrang.Draw.Round(sw, 3 * u))
                        {
                            var cs = g.Save();
                            g.SetClip(clip);
                            Paper.Paint(g, arg, sw, 70);
                            g.Restore(cs);
                            g.SmoothingMode = SmoothingMode.AntiAlias;
                            using (var edge = new Pen(onDark ? Theme.Chalk : Theme.LineStrong, 1)) g.DrawPath(edge, clip);
                        }
                        break;
                    case "mode":
                        if (arg == "mouse")
                            g.DrawPolygon(pen, new[] { P(6, 3), P(6, 19), P(10, 15), P(13, 21), P(15.5f, 20), P(12.5f, 14), P(18, 14) });
                        else if (arg == "point")
                        {
                            // a stick of chalk touching the board, with a little tap mark
                            g.DrawPolygon(pen, new[] { P(9, 21), P(5.5f, 17.5f), P(15.5f, 7.5f), P(19, 11) });
                            g.DrawLine(pen, P(12.5f, 10.5f), P(16, 14));
                            g.DrawLine(pen, P(19.5f, 3), P(19.5f, 5));
                            g.DrawLine(pen, P(21.5f, 6), P(23, 5));
                            g.DrawLine(pen, P(16.5f, 4), P(15.5f, 2.5f));
                        }
                        else if (arg == "write")
                        {
                            g.DrawPolygon(pen, new[] { P(4, 20), P(5, 15.5f), P(16, 4.5f), P(19.5f, 8), P(8.5f, 19) });
                            g.DrawLine(pen, P(14, 6.5f), P(17.5f, 10));
                        }
                        else
                        {
                            g.DrawEllipse(pen, r.Left + 5.5f * u, r.Top + 3 * u, 13 * u, 13 * u);
                            g.DrawLines(pen, new[] { P(9.3f, 9.6f), P(11.3f, 11.6f), P(14.8f, 7.6f) });
                            g.DrawLines(pen, new[] { P(8, 15), P(6.5f, 21), P(12, 19), P(17.5f, 21), P(16, 15) });
                        }
                        break;
                    case "open":
                        g.DrawLines(pen, new[] { P(3, 19), P(3, 5), P(9, 5), P(11, 7.5f), P(19, 7.5f), P(19, 10) });
                        g.DrawPolygon(pen, new[] { P(3, 19), P(6.5f, 11), P(22, 11), P(18.5f, 19) });
                        break;
                    case "pdf":
                        // a sheet with a folded corner and a red "PDF" band across it
                        g.DrawLines(pen, new[] { P(14, 3), P(5, 3), P(5, 21), P(19, 21), P(19, 8), P(14, 3), P(14, 8), P(19, 8) });
                        using (var band = new SolidBrush(onDark ? col : Theme.Red)) g.FillRectangle(band, r.Left + 2 * u, r.Top + 11.5f * u, 15 * u, 6.5f * u);
                        using (var f = Fonts.Get("uiBold", 5.2f * u)) using (var white = new SolidBrush(onDark ? Theme.Green : Color.White))
                        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                            g.DrawString("PDF", f, white, new RectangleF(r.Left + 2 * u, r.Top + 11.5f * u, 15 * u, 6.8f * u), sf);
                        break;
                    case "save":
                        g.DrawPolygon(pen, new[] { P(4, 4), P(16.5f, 4), P(20, 7.5f), P(20, 20), P(4, 20) });
                        g.DrawLines(pen, new[] { P(8, 4), P(8, 9), P(15, 9), P(15, 4) });
                        g.DrawRectangle(pen, r.Left + 8 * u, r.Top + 13 * u, 8 * u, 7 * u);
                        break;
                    case "image":
                        g.DrawRectangle(pen, r.Left + 3 * u, r.Top + 4 * u, 18 * u, 16 * u);
                        g.DrawLines(pen, new[] { P(3.5f, 17), P(9, 11.5f), P(13, 15.5f), P(15.5f, 13), P(20.5f, 18) });
                        g.FillEllipse(brush, r.Left + 14 * u, r.Top + 7 * u, 3.4f * u, 3.4f * u);
                        break;
                    case "rotl":
                    case "rotr":
                        {
                            bool right = kind == "rotr";
                            var ar = new RectangleF(r.Left + 4 * u, r.Top + 5 * u, 16 * u, 16 * u);
                            g.DrawArc(pen, ar, right ? 200 : -20, right ? 250 : -250);
                            var tip = right ? P(19.5f, 8) : P(4.5f, 8);
                            g.DrawLines(pen, right ? new[] { P(19.5f, 3.5f), tip, P(15, 8.5f) } : new[] { P(4.5f, 3.5f), tip, P(9, 8.5f) });
                            break;
                        }
                    case "addimage":
                        g.DrawLines(pen, new[] { P(13, 4), P(3, 4), P(3, 20), P(19, 20), P(19, 12) });
                        g.DrawLines(pen, new[] { P(3.5f, 17), P(8.5f, 12), P(12, 15.5f), P(14, 13.5f), P(18.5f, 18) });
                        g.DrawLine(pen, P(19, 2.5f), P(19, 9.5f));
                        g.DrawLine(pen, P(15.5f, 6), P(22.5f, 6));
                        break;
                    case "newlesson":
                        g.DrawLines(pen, new[] { P(13, 3), P(6, 3), P(6, 21), P(18, 21), P(18, 8), P(13, 3), P(13, 8), P(18, 8) });
                        g.DrawLine(pen, P(12, 11.5f), P(12, 17.5f));
                        g.DrawLine(pen, P(9, 14.5f), P(15, 14.5f));
                        break;
                    case "gear":
                        g.DrawEllipse(pen, r.Left + 8.5f * u, r.Top + 8.5f * u, 7 * u, 7 * u);
                        for (int a = 0; a < 8; a++)
                        {
                            double t = a * Math.PI / 4;
                            g.DrawLine(pen, cx + (float)Math.Cos(t) * 6.5f * u, cy + (float)Math.Sin(t) * 6.5f * u, cx + (float)Math.Cos(t) * 9.5f * u, cy + (float)Math.Sin(t) * 9.5f * u);
                        }
                        break;
                    case "keyboard":
                        g.DrawRectangle(pen, r.Left + 2.5f * u, r.Top + 6 * u, 19 * u, 12 * u);
                        foreach (var x in new[] { 6.5f, 10f, 13.5f, 17f }) g.FillEllipse(brush, r.Left + x * u - u, r.Top + 9 * u, 2 * u, 2 * u);
                        g.DrawLine(pen, P(8, 14.5f), P(16, 14.5f));
                        break;
                    case "info":
                        g.DrawEllipse(pen, r.Left + 3 * u, r.Top + 3 * u, 18 * u, 18 * u);
                        g.DrawLine(pen, P(12, 11), P(12, 16.5f));
                        g.FillEllipse(brush, cx - 1.3f * u, r.Top + 6.6f * u, 2.6f * u, 2.6f * u);
                        break;
                    case "prev": g.DrawLines(pen, new[] { P(15.5f, 5), P(8.5f, 12), P(15.5f, 19) }); break;   // centred: 8.5–15.5 around 12
                    case "next": g.DrawLines(pen, new[] { P(8.5f, 5), P(15.5f, 12), P(8.5f, 19) }); break;
                    case "plus": g.DrawLine(pen, P(12, 5), P(12, 19)); g.DrawLine(pen, P(5, 12), P(19, 12)); break;
                    case "more":
                        // «Thêm»: three dots in a rounded box
                        using (var box = PhanTrang.Draw.Round(new RectangleF(r.Left + 3 * u, r.Top + 5 * u, 18 * u, 14 * u), 3.5f * u)) g.DrawPath(pen, box);
                        foreach (var x in new[] { 8f, 12f, 16f }) g.FillEllipse(brush, r.Left + x * u - 1.4f * u, cy - 1.4f * u, 2.8f * u, 2.8f * u);
                        break;
                    case "update":
                        // «Cập nhật»: an arrow down into a tray
                        g.DrawLine(pen, P(12, 4), P(12, 15));
                        g.DrawLines(pen, new[] { P(7, 10), P(12, 15), P(17, 10) });
                        g.DrawLines(pen, new[] { P(5, 16), P(5, 20), P(19, 20), P(19, 16) });
                        break;
                    case "zoomin":
                    case "zoomout":
                    case "zoomexit":
                        // a magnifying glass with + or − (× for «Thoát phóng») in the lens. The lens centre is a whole
                        // pixel and the marks are measured from it, so + and − sit in the very middle of the lens at
                        // every size (rounding each end on its own put them half a pixel off, one way or the other);
                        // lens and handle together are centred in the box.
                        {
                            int lr = (int)Math.Round(7 * u), he = (int)Math.Round(11 * u), arm = (int)Math.Round(3 * u);
                            int lc = (int)Math.Round((r.Width - he + lr) / 2.0);   // lens rim to handle end in the middle of the box
                            var lens = new Point(r.Left + lc, r.Top + lc);
                            g.DrawEllipse(pen, lens.X - lr, lens.Y - lr, 2 * lr, 2 * lr);
                            int hs = (int)Math.Round(lr * 0.72f);   // the handle: from the rim out to the corner
                            g.DrawLine(pen, lens.X + hs, lens.Y + hs, lens.X + he, lens.Y + he);
                            if (kind == "zoomexit")
                            {
                                int x = (int)Math.Round(2.5f * u);
                                g.DrawLine(pen, lens.X - x, lens.Y - x, lens.X + x, lens.Y + x);
                                g.DrawLine(pen, lens.X + x, lens.Y - x, lens.X - x, lens.Y + x);
                                break;
                            }
                            g.DrawLine(pen, lens.X - arm, lens.Y, lens.X + arm, lens.Y);
                            if (kind == "zoomin") g.DrawLine(pen, lens.X, lens.Y - arm, lens.X, lens.Y + arm);
                        }
                        break;

                    case "hand":
                        // «Kéo trang»: an open hand (palm to the viewer), four rounded fingers, the thumb out to the left
                        using (var hand = Hand(r, u)) g.DrawPath(pen, hand);
                        break;
                    case "collapse": g.DrawLines(pen, new[] { P(6, 9), P(12, 15), P(18, 9) }); break;
                    case "expand": g.DrawLines(pen, new[] { P(6, 15), P(12, 9), P(18, 15) }); break;
                    case "exit":
                        using (var red = new Pen(onDark ? col : Theme.Red, 2.1f * u) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        {
                            g.DrawLine(red, P(6, 6), P(18, 18));
                            g.DrawLine(red, P(18, 6), P(6, 18));
                        }
                        break;
                }
            }
            g.Restore(st);
        }

        /// <summary>
        /// The open hand of «Kéo trang» on the 24-unit grid, like the usual grab cursor: four fingers as tubes with round
        /// tips (index, middle, ring, little) whose sides stop at the knuckles, the thumb a tube out to the upper left,
        /// the palm closing below; the middle finger longest, the little finger shortest. The finger sides sit on whole
        /// pixels so the 2 px strokes stay crisp, and the outline is centred in 'r'.
        /// </summary>
        public static GraphicsPath Hand(Rectangle r, float u)
        {
            Func<float, float> X = x => (float)Math.Round(r.Left + x * u), Y = y => r.Top + y * u;
            Func<float, float, PointF> Q = (x, y) => new PointF(r.Left + x * u, r.Top + y * u);
            float[] edge = { 5.5f, 9.5f, 13.5f, 17.5f, 21f };    // finger sides: index | middle | ring | little
            float[] tip = { 6.4f, 3.6f, 4.6f, 8.4f };              // middle of each round fingertip
            float knuckle = 14f;
            var path = new GraphicsPath();
            // the outline: the little finger's outer side, the palm, the thumb, up the index finger
            float lx = X(edge[4]);
            path.StartFigure();
            path.AddLine(lx, Y(tip[3]), lx, Y(16f));
            var bottom = Q(13.5f, 22);
            path.AddBezier(new PointF(lx, Y(16f)), new PointF(lx, Y(19.6f)), Q(17.9f, 22), bottom);
            // the thumb: a tube out to the upper left, its round tip at T, leaving the palm at B
            PointF T = Q(3.2f, 12.4f), B = Q(8.6f, 18.2f);
            float len = (float)Math.Sqrt((T.X - B.X) * (T.X - B.X) + (T.Y - B.Y) * (T.Y - B.Y));
            float dx = (T.X - B.X) / len, dy = (T.Y - B.Y) / len, h = 1.8f * u;
            float ox = dy, oy = -dx;                                  // the outer side (lower left); the inner side is −o
            if (ox > 0) { ox = -ox; oy = -oy; }
            var outerB = new PointF(B.X + ox * h, B.Y + oy * h);
            path.AddBezier(bottom, Q(10.6f, 22), new PointF(outerB.X + 1.2f * u, outerB.Y + 1.6f * u), outerB);
            path.AddLine(outerB, new PointF(T.X + ox * h, T.Y + oy * h));
            float start = (float)(Math.Atan2(oy, ox) * 180 / Math.PI);
            path.AddArc(T.X - h, T.Y - h, 2 * h, 2 * h, start, 180);
            float ix = X(edge[0]);
            var inner = new PointF(T.X - ox * h, T.Y - oy * h);
            float t = (ix - inner.X) / -dx;                           // along the inner side back to the index finger
            float joinY = inner.Y - dy * t;
            path.AddLine(inner, new PointF(ix, joinY));
            for (int f = 0; f < 4; f++)
            {
                float a = X(edge[f]), b = X(edge[f + 1]), w = b - a, top = Y(tip[f]);
                if (f > 0) { path.StartFigure(); path.AddLine(a, Y(Math.Min(knuckle, tip[f - 1] + 0.5f)), a, top); }
                else path.AddLine(ix, joinY, a, top);
                path.AddArc(a, top - w / 2, w, w, 180, 180);
                if (f < 3) path.AddLine(b, top, b, Y(knuckle));
            }
            // centred on its own outline, moved by whole pixels so the finger sides stay crisp
            RectangleF bounds;
            using (var flat = (GraphicsPath)path.Clone()) { flat.Flatten(null, 0.05f); bounds = flat.GetBounds(); }   // the curves themselves, not their control points
            using (var m = new Matrix())
            {
                m.Translate((float)Math.Round(r.Left + r.Width / 2f - (bounds.X + bounds.Width / 2f)), (float)Math.Round(r.Top + r.Height / 2f - (bounds.Y + bounds.Height / 2f)));
                path.Transform(m);
            }
            return path;
        }
    }
}
