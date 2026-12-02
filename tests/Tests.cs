// Phấn Trắng self-tests: a small runner (no test framework needed, built with Windows' csc like the app).
// Run: powershell -File tests\run-tests.ps1
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using PhanTrang;

static class T
{
    static int pass, fail;
    static readonly List<string> failures = new List<string>();

    static void Check(bool ok, string what) { if (!ok) throw new Exception("kiểm tra sai: " + what); }
    static void Eq<V>(V want, V got, string what) { if (!Equals(want, got)) throw new Exception(what + ": cần " + want + ", được " + got); }
    static bool Dark(Color c) { return c.R + c.G + c.B < 3 * 160; }
    static void Near(double want, double got, double tol, string what) { if (Math.Abs(want - got) > tol) throw new Exception(what + ": cần " + want + ", được " + got); }
    static void Throws<E>(Action a, string what) where E : Exception
    {
        try { a(); } catch (E) { return; } catch (Exception e) { throw new Exception(what + ": ném " + e.GetType().Name + " thay vì " + typeof(E).Name); }
        throw new Exception(what + ": không ném " + typeof(E).Name);
    }

    static void Run(string name, Action test)
    {
        try { test(); pass++; Console.WriteLine("  ĐẠT   " + name); }
        catch (Exception e) { fail++; failures.Add(name + " — " + e.Message); Console.WriteLine("  LỖI   " + name + "\n         " + e.Message); }
    }

    static string Tmp;

    /// <summary>A minimal .xlsx: shared strings and one sheet with the given &lt;row&gt; elements.</summary>
    static void WriteXlsx(string path, string[] shared, string rows)
    {
        if (File.Exists(path)) File.Delete(path);
        using (var zip = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Create))
        {
            Action<string, string> put = (name, text) => { using (var w = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false))) w.Write(text); };
            const string M = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            put("[Content_Types].xml", "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"/>");
            put("xl/workbook.xml", "<workbook xmlns=\"" + M + "\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets><sheet name=\"Lớp\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");
            put("xl/_rels/workbook.xml.rels", "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"x\" Target=\"worksheets/lop.xml\"/></Relationships>");
            put("xl/sharedStrings.xml", "<sst xmlns=\"" + M + "\">" + string.Concat(shared.Select(s => "<si><t>" + System.Security.SecurityElement.Escape(s) + "</t></si>")) + "</sst>");
            put("xl/worksheets/lop.xml", "<worksheet xmlns=\"" + M + "\"><sheetData>" + rows + "</sheetData></worksheet>");
        }
    }


    // ---------------- helpers ----------------

    /// <summary>«Vở ô li»: the bold line nearest to page height y.</summary>
    static float OliRule(double refH, float y)
    {
        float first = Paper.OliFirstBold(refH), square = Paper.OliSquare(refH);
        return first + (float)Math.Round((y - first) / square) * square;
    }

    /// <summary>The top of the pixel row the bold line at 'rule' is drawn on (page units, through the stage's view).</summary>
    static float OliLineTop(Stage sc, float rule)
    {
        return (float)((Math.Ceiling(rule * sc.View.Zoom + sc.View.PanY - 0.5) - sc.View.PanY) / sc.View.Zoom);
    }

    /// <summary>The lowest ink of a c e i m n o u x in this line's font and size (page units).</summary>
    static float OliInkBottom(TextMark t) { return t.Pos.Y + t.Baseline + TextRuns.OliInk(t.FontId)[0] * t.Px; }

    /// <summary>How far (screen px) the ink of the line's small letters ends above the top of the bold line it stands on: 0 … 1 wanted (YC-057).</summary>
    static float OliGap(Stage sc, TextMark t)
    {
        float bottom = OliInkBottom(t);
        return (OliLineTop(sc, OliRule(sc.RefH, bottom)) - bottom) * sc.View.Zoom;
    }

    static TextMark Text(string s, float x, float y, float px = 52)
    {
        var t = new TextMark { Text = s, FontId = "mali", Px = px, Pos = new PointF(x, y), Color = Color.White };
        t.Layout();
        return t;
    }

    static PenMark Stroke(int n, float x0, float y0)
    {
        var s = new PenMark { Width = 6, Color = Color.Yellow };
        s.AddRange(Enumerable.Range(0, n).Select(i => new PointF(x0 + i * 5, y0 + (float)Math.Sin(i / 3.0) * 20)));
        return s;
    }

    static byte[] Png(int w, int h)
    {
        using (var b = new Bitmap(w, h))
        using (var g = Graphics.FromImage(b))
        using (var ms = new MemoryStream())
        {
            g.Clear(Color.SkyBlue);
            g.FillEllipse(Brushes.Red, w / 4, h / 4, w / 2, h / 2);
            b.Save(ms, ImageFormat.Png);
            return ms.ToArray();
        }
    }

    static byte[] Jpg(int w, int h)
    {
        using (var b = new Bitmap(w, h))
        using (var g = Graphics.FromImage(b))
        using (var ms = new MemoryStream())
        {
            g.Clear(Color.Beige);
            b.Save(ms, ImageFormat.Jpeg);
            return ms.ToArray();
        }
    }

    static List<Sheet> Sample()
    {
        var p1 = new Sheet { Board = "green" };
        p1.Marks.Add(Text("Bài 5: √16 = 4, x² ≥ 0", 130, 86));
        p1.Marks.Add(Stroke(40, 300, 400));
        var p2 = new Sheet { Board = "oli" };
        var sh = new ShapeMark { Kind = "arrow", Width = 6, Color = Color.Red, P0 = new PointF(200, 200) };
        sh.SetEnd(new PointF(600, 300));
        p2.Marks.Add(sh);
        var st = new StampMark { Kind = "diem10", Size = 92, Center = new PointF(900, 500) };
        st.Layout();
        p2.Marks.Add(st);
        var gone = Stroke(5, 10, 10); gone.Temporary = true;
        p2.Marks.Add(gone);
        return new List<Sheet> { p1, p2 };
    }


    // ---------------- tests ----------------

    static int Main()
    {
        Console.OutputEncoding = Encoding.UTF8;
        Tmp = Path.Combine(Path.GetTempPath(), "phantrang-tests-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        Directory.CreateDirectory(Tmp);
        Fonts.Load();
        Console.WriteLine("Phấn Trắng – kiểm thử tự động\n");

        Console.WriteLine("Gõ tắt ký hiệu toán");
        Run("^2 thành ²", () => { string r; int c; Check(MathInput.Apply("x^2", 3, out r, out c), "đổi"); Eq("x²", r, "chữ"); Eq(2, c, "con trỏ"); });
        Run(">= và <= thành ≥ ≤", () => { string r; int c; MathInput.Apply("a>=", 3, out r, out c); Eq("a≥", r, ">="); MathInput.Apply("b<=", 3, out r, out c); Eq("b≤", r, "<="); });
        Run("≤ rồi > thành ⇔", () => { string r; int c; MathInput.Apply("≤>", 2, out r, out c); Eq("⇔", r, "chữ"); });
        Run("sqrt thành √, _1 thành ₁, * thành ×", () =>
        {
            string r; int c;
            MathInput.Apply("sqrt", 4, out r, out c); Eq("√", r, "sqrt");
            MathInput.Apply("x_1", 3, out r, out c); Eq("x₁", r, "_1");
            MathInput.Apply("2*", 2, out r, out c); Eq("2×", r, "*");
        });
        Run("đổi ở giữa dòng, giữ phần sau con trỏ", () => { string r; int c; MathInput.Apply("x^2 + y", 3, out r, out c); Eq("x² + y", r, "chữ"); Eq(2, c, "con trỏ"); });
        Run("không có gì để đổi / con trỏ sai thì để nguyên", () =>
        {
            string r; int c;
            Check(!MathInput.Apply("bình thường", 11, out r, out c), "chữ thường");
            Check(!MathInput.Apply("", 0, out r, out c), "rỗng");
            Check(!MathInput.Apply("x^2", 99, out r, out c), "con trỏ ngoài chuỗi");
            Check(!MathInput.Apply("x^2", 0, out r, out c), "con trỏ ở đầu");
        });

        Console.WriteLine("\nẢnh trên bảng");
        Run("ảnh to được thu về 1600px, giữ tỉ lệ", () =>
        {
            var im = PictureMark.FromBytes(Png(3200, 1600));
            Eq(1600, im.Img.Width, "rộng"); Eq(800, im.Img.Height, "cao");
        });
        Run("ảnh nhỏ (JPEG, PNG) giữ nguyên cỡ", () =>
        {
            var j = PictureMark.FromBytes(Jpg(300, 200));
            Eq(300, j.Img.Width, "rộng");
            var p = PictureMark.FromBytes(Png(64, 64));
            Eq(64, p.Img.Width, "PNG rộng");
        });
        Run("tệp không phải ảnh (đổi đuôi .png) bị từ chối", () =>
        {
            Throws<InvalidDataException>(() => PictureMark.FromBytes(Encoding.UTF8.GetBytes("MZ fake exe renamed to picture.png")), "tệp chữ");
            Throws<InvalidDataException>(() => PictureMark.FromBytes(new byte[0]), "rỗng");
            Throws<InvalidDataException>(() => PictureMark.FromBytes(null), "null");
            var broken = Png(50, 50); Array.Resize(ref broken, 40);
            Throws<InvalidDataException>(() => PictureMark.FromBytes(broken), "PNG cụt");
        });
        Run("đặt ảnh: vừa khung, bấm là đặt, Hoàn tác lấy ra được", () =>
        {
            var sc = new Stage(); sc.Resize(1920, 1080); sc.RefH = 1080;
            var im = PictureMark.FromBytes(Png(1600, 400));
            sc.Pictures.Begin(im, PointF.Empty);
            Check(sc.Pictures.Placing, "đang đặt");
            sc.Pictures.Drop(new PointF(960, 540));
            Check(!sc.Pictures.Placing, "đã đặt");
            Eq(1, sc.Current.Marks.Count, "có trên trang");
            Check(im.Rect.Width <= 1920 * 0.55f + 0.5f, "không rộng quá khung");
            sc.Undo();
            Eq(0, sc.Current.Marks.Count, "Hoàn tác");
        });

        Run("kéo thân ảnh để di chuyển, Hoàn tác trả về chỗ cũ", () =>
        {
            var sc = new Stage(); sc.Resize(1920, 1080); sc.RefH = 1080; sc.SetBoard("white");
            var im = PictureMark.FromBytes(Png(400, 300));
            sc.Pictures.Begin(im, PointF.Empty); sc.Pictures.Drop(new PointF(500, 500));
            sc.Pictures.Grab(new PointF(510, 505)); Eq("move", sc.Pictures.Grip, "bấm vào thân ảnh");
            sc.Pictures.Drag(new PointF(810, 405), false);
            sc.EndAll();
            Near(800, im.Center.X, 0.5, "x mới"); Near(400, im.Center.Y, 0.5, "y mới");
            sc.Undo(); Near(500, im.Center.X, 0.5, "x sau hoàn tác");
            sc.Redo(); Near(800, im.Center.X, 0.5, "x sau làm lại");
        });
        Run("kéo nút tròn để xoay (Shift: nấc 15°), kéo góc để phóng to", () =>
        {
            var sc = new Stage(); sc.Resize(1920, 1080); sc.RefH = 1080; sc.SetBoard("white");
            var im = PictureMark.FromBytes(Png(400, 200));
            sc.Pictures.Begin(im, PointF.Empty); sc.Pictures.Drop(new PointF(960, 540));
            float hh = im.Size.Height / 2;
            var handle = new PointF(960, 540 - hh - (float)Math.Max(28, 1080 * 0.04));
            sc.Pictures.Grab(handle); Eq("rotate", sc.Pictures.Grip, "nút xoay");
            sc.Pictures.Drag(new PointF(960 + 300, 540 - 290), true);   // ≈ 46° → 45° with Shift
            sc.EndAll();
            Near(45, im.Angle, 0.01, "góc");
            sc.Undo(); Near(0, im.Angle, 0.01, "góc sau hoàn tác");
            var corner = new PointF(960 + im.Size.Width / 2, 540 + hh);
            sc.Pictures.Grab(corner); Eq("scale", sc.Pictures.Grip, "góc ảnh");
            float w0 = im.Size.Width;
            sc.Pictures.Drag(new PointF(960 + (corner.X - 960) * 2, 540 + (corner.Y - 540) * 2), false);
            sc.EndAll();
            Near(w0 * 2, im.Size.Width, 1, "rộng gấp đôi");
            Near(im.Size.Width / im.Size.Height, 2, 0.01, "giữ tỉ lệ");
        });
        Run("ảnh đã xoay: bấm trúng theo hình xoay, không theo khung cũ", () =>
        {
            var im = PictureMark.FromBytes(Png(400, 40));
            im.Rect = new RectangleF(300, 480, 400, 40);   // centre 500,500
            im.Angle = 90;                                  // now tall and thin
            Check(im.Hit(new PointF(500, 680), 0), "trong ảnh sau khi xoay");
            Check(!im.Hit(new PointF(680, 500), 0), "chỗ cũ không còn là ảnh");
        });
        Run("xoay 90° và xoá ảnh đang chọn, đều hoàn tác được", () =>
        {
            var sc = new Stage(); sc.Resize(1920, 1080); sc.RefH = 1080; sc.SetBoard("white");
            var im = PictureMark.FromBytes(Png(200, 100));
            sc.Pictures.Begin(im, PointF.Empty); sc.Pictures.Drop(new PointF(400, 400));
            sc.Pictures.Turn(-90); Near(270, im.Angle, 0.01, "xoay trái");
            sc.Pictures.Delete(); Eq(0, sc.Current.Marks.Count, "đã xoá");
            Check(sc.Pictures.Chosen == null, "bỏ chọn");
            sc.Undo(); Eq(1, sc.Current.Marks.Count, "hoàn tác xoá");
            sc.Undo(); Near(0, im.Angle, 0.01, "hoàn tác xoay");
        });

        Console.WriteLine("\nTrang, hoàn tác, chữ");
        Run("hoàn tác / làm lại", () =>
        {
            var p = new Sheet();
            var a = Text("a", 0, 0); var b = Text("b", 0, 60);
            p.Add(a); p.Add(b);
            p.Undo(); Eq(1, p.Marks.Count, "sau hoàn tác"); Check(p.CanRedo, "làm lại được");
            p.Redo(); Eq(2, p.Marks.Count, "sau làm lại");
            p.Remove(new List<Mark> { a, b }); Eq(0, p.Marks.Count, "xoá hết");
            p.Undo(); Eq(2, p.Marks.Count, "hoàn tác xoá hết");
        });
        Run("trang mới chỉ thêm khi trang đang viết có nội dung; quay lại bỏ trang trống cuối", () =>
        {
            var sc = new Stage(); sc.Resize(1280, 720); sc.RefH = 720;
            sc.SetBoard("green");
            sc.NextPage(); Eq("1 / 1", sc.Book.PageLabel, "trang trống");
            sc.AddStamp("sao", new PointF(100, 100));
            sc.NextPage(); Eq("2 / 2", sc.Book.PageLabel, "thêm trang");
            sc.PrevPage(); Eq("1 / 1", sc.Book.PageLabel, "bỏ trang trống cuối");
        });
        Run("mở bài: bảng theo trang đầu, đổi trang thì đổi bảng", () =>
        {
            var sc = new Stage(); sc.Resize(1280, 720); sc.RefH = 720;
            sc.SetBoard("green");
            sc.LoadPages(Sample(), "black");
            Eq("green", sc.Board, "trang 1");
            sc.NextPage(); Eq("oli", sc.Board, "trang 2");
        });

        Console.WriteLine("\nĐổi màn hình khác độ phân giải: trang bảng co dãn theo");
        Func<Sheet> mixed = () =>
        {
            var s = new Sheet { Board = "green" };
            s.Add(Text("Bài 5: x² ≥ 0", 130, 86));
            s.Add(Stroke(40, 300, 400));
            var sh = new ShapeMark { Kind = "rect", Width = 6, Color = Color.Red, P0 = new PointF(200, 200) };
            sh.SetEnd(new PointF(600, 300));
            s.Add(sh);
            var st = new StampMark { Kind = "diem10", Size = 92, Center = new PointF(900, 500) };
            st.Layout();
            s.Add(st);
            var im = PictureMark.FromBytes(Png(40, 30));
            im.Rect = new RectangleF(1000, 600, 400, 300); im.Angle = 30;
            s.Add(im);
            s.Caret = new PointF(130, 160);
            return s;
        };
        Run("co dãn 1.5 quanh gốc: điểm, bề rộng, khung ảnh, Bounds", () =>
        {
            var s = mixed();
            var pen = (PenMark)s.Marks[1]; var p5 = pen.Pts[5];
            var b0 = s.Marks.Select(m => m.Bounds).ToArray();
            s.Rescale(1.5f, PointF.Empty);
            var t = (TextMark)s.Marks[0];
            Near(195, t.Pos.X, 1e-3, "chữ x"); Near(129, t.Pos.Y, 1e-3, "chữ y"); Near(78, t.Px, 1e-3, "cỡ chữ");
            Near(p5.X * 1.5, pen.Pts[5].X, 1e-3, "nét x"); Near(p5.Y * 1.5, pen.Pts[5].Y, 1e-3, "nét y"); Near(9, pen.Width, 1e-4, "bề rộng bút");
            var sh = (ShapeMark)s.Marks[2];
            Near(300, sh.P0.X, 1e-3, "hình P0"); Near(450, sh.P1.Y, 1e-3, "hình P1"); Near(9, sh.Width, 1e-4, "bề rộng hình");
            var st = (StampMark)s.Marks[3];
            Near(1350, st.Center.X, 1e-3, "dấu x"); Near(138, st.Size, 1e-3, "cỡ dấu");
            var im = (PictureMark)s.Marks[4];
            Near(1500, im.Rect.X, 1e-2, "ảnh x"); Near(900, im.Rect.Y, 1e-2, "ảnh y"); Near(600, im.Rect.Width, 1e-2, "ảnh rộng"); Near(30, im.Angle, 1e-3, "góc giữ nguyên");
            Near(195, s.Caret.Value.X, 1e-3, "con trỏ gõ");
            // Bounds follow: pen, shape, stamp and picture boxes grow about 1.5x (text box near it: glyphs scale)
            for (int i = 1; i < 5; i++)
            {
                Near(b0[i].Width * 1.5, s.Marks[i].Bounds.Width, b0[i].Width * 0.1 + 12, "Bounds rộng #" + i);
                Check(s.Marks[i].Bounds.Contains(new PointF(b0[i].X * 1.5f + b0[i].Width * 0.75f, b0[i].Y * 1.5f + b0[i].Height * 0.75f)), "Bounds chứa tâm #" + i);
            }
            Check(t.Bounds.Width > b0[0].Width * 1.3, "Bounds chữ lớn theo");
        });
        Run("co dãn 1.5 rồi 1/1.5: về như cũ", () =>
        {
            var s = mixed(); var r = mixed();
            s.Rescale(1.5f, new PointF(-37, 0));
            s.Rescale(1 / 1.5f, new PointF(37 / 1.5f, 0));
            var a = (PenMark)s.Marks[1]; var b = (PenMark)r.Marks[1];
            for (int i = 0; i < a.Pts.Count; i++) { Near(b.Pts[i].X, a.Pts[i].X, 1e-2, "nét x"); Near(b.Pts[i].Y, a.Pts[i].Y, 1e-2, "nét y"); }
            Near(6, a.Width, 1e-4, "bề rộng");
            Near(((PictureMark)r.Marks[4]).Rect.X, ((PictureMark)s.Marks[4]).Rect.X, 1e-2, "ảnh");
            Near(((TextMark)r.Marks[0]).Px, ((TextMark)s.Marks[0]).Px, 1e-3, "cỡ chữ");
        });
        Run("đổi màn hình 1080p → 1440p → 1080p: nét về chỗ cũ (≤ 1 px), lớp màn hình bị xoá", () =>
        {
            var sc = new Stage(); sc.RefH = 1080; sc.Resize(1920, 1080);
            sc.SetBoard("green");
            sc.LoadPages(new List<Sheet> { mixed() }, "green");
            var before = (PenMark)sc.Book.Pages[0].Marks[1];
            var start = before.Pts.ToArray();
            sc.RefH = 1440; sc.Resize(2560, 1440, true);
            Near(start[7].X * 4 / 3.0, before.Pts[7].X, 1e-2, "trên 1440p: x nhân 4/3");
            Near(8, before.Width, 1e-3, "bề rộng bút theo màn hình");
            Check(!sc.CanUndo, "lịch sử hoàn tác được xoá (vị trí cũ không còn đúng)");
            sc.RefH = 1080; sc.Resize(1920, 1080, true);
            for (int i = 0; i < start.Length; i++) { Near(start[i].X, before.Pts[i].X, 1, "x #" + i); Near(start[i].Y, before.Pts[i].Y, 1, "y #" + i); }
            Near(6, before.Width, 1e-3, "bề rộng về cũ");
            // the screen sheet (ink over a slide) is wiped: the slide behind it changed
            sc.SetBoard("none");
            sc.AddStamp("sao", new PointF(100, 100));
            Eq(1, sc.Book.Screen.Marks.Count, "có nét trên màn hình");
            sc.Resize(2560, 1440, true);
            Eq(0, sc.Book.Screen.Marks.Count, "lớp màn hình bị xoá");
            Eq(5, sc.Book.Pages[0].Marks.Count, "trang bảng còn nguyên");
        });
        Run("màn hình khác tỉ lệ: co theo chiều cao, phần rộng dư chia đều hai bên", () =>
        {
            var sc = new Stage(); sc.RefH = 1080; sc.Resize(1920, 1080);
            sc.LoadPages(new List<Sheet> { mixed() }, "green");
            sc.RefH = 768; sc.Resize(1024, 768, true);
            var live = sc.Book.Pages[0].Marks;
            double k = 768 / 1080.0, off = (1024 - 1920 * k) / 2;
            Near(130 * k + off, ((TextMark)live[0]).Pos.X, 1, "chữ x");
            Near(900 * k + off, ((StampMark)live[3]).Center.X, 0.5, "dấu x");
            Near(600 * k, ((PictureMark)live[4]).Rect.Y, 0.5, "ảnh y");
        });
        Run("đổi cỡ thường (khung Thử): không co dãn trang", () =>
        {
            var sc = new Stage(); sc.Resize(800, 450); sc.SetBoard("green");
            sc.AddStamp("sao", new PointF(100, 100));
            sc.Resize(400, 225);
            Near(100, ((StampMark)sc.Current.Marks[0]).Center.X, 1e-3, "giữ nguyên");
        });

        Run("YC-051 phông tiểu học: Playwrite VN và Andika nạp được, đứng đầu danh sách, mặc định vẫn Tròn tiểu học", () =>
        {
            Eq("Playwrite VN", Fonts.Family("tieuhoc").Name, "họ Chữ tiểu học");
            Eq("Andika", Fonts.Family("andika").Name, "họ Chữ in cho bé");
            Eq("tieuhoc,andika,mali,chalk,slant,brush,print", string.Join(",", Catalog.TextFonts.Select(f => f[0])), "thứ tự");
            Eq("Chữ tiểu học", Catalog.Label(Catalog.TextFonts, "tieuhoc"), "tên");
            Eq("Chữ in cho bé", Catalog.Label(Catalog.TextFonts, "andika"), "tên");
            Eq("tieuhoc,tieuhoc,tieuhoc,khac,khac,khac,khac", string.Join(",", Catalog.TextFonts.Select(f => f[2])), "nhóm");
            var ini = Path.Combine(Tmp, "yc051-ini");
            Directory.CreateDirectory(ini);
            Settings.Dir = ini; Settings.Load();
            try { Eq("mali", Settings.TextFont, "mặc định"); }
            finally { Settings.Dir = null; Settings.Load(); }
            float w;
            using (var p = TextRuns.Build("Tiếng Việt", "tieuhoc", 60, PointF.Empty, out w)) { Check(p.PointCount > 100, "có nét chữ"); Check(w > 100, "có bề rộng"); }
            using (var p = TextRuns.Build("Tiếng Việt", "andika", 60, PointF.Empty, out w)) Check(p.PointCount > 100, "Andika có nét chữ");
        });
        Run("YC-051 mọi phông gõ chữ có đủ 134 chữ cái tiếng Việt có dấu", () =>
        {
            const string lower = "àáảãạăằắẳẵặâầấẩẫậđèéẻẽẹêềếểễệìíỉĩịòóỏõọôồốổỗộơờớởỡợùúủũụưừứửữựỳýỷỹỵ";
            string all = lower + lower.ToUpperInvariant();
            Eq(134, all.Length, "số chữ");
            foreach (var f in Catalog.TextFonts)
            {
                var fam = Fonts.Family(f[0]);
                Check(fam.Name != "Segoe UI" && fam.Name != "Segoe Script", f[1] + ": không rơi về phông Windows");
                var missing = all.Where(c => !Fonts.Covers(fam, c)).ToArray();
                Eq("", new string(missing), f[1] + " thiếu");
            }
        });
        Run("YC-051 tỉ lệ Playwrite VN theo mẫu chữ: chữ cao ≈ 2,5 × thân chữ, g xuống ≈ 1,5 × thân chữ", () =>
        {
            var fam = Fonts.Family("tieuhoc");
            Func<string, RectangleF> ink = s => { using (var p = new System.Drawing.Drawing2D.GraphicsPath()) { p.AddString(s, fam, (int)FontStyle.Regular, 1000, PointF.Empty, StringFormat.GenericTypographic); return p.GetBounds(); } };
            float baseLine = 1000f * fam.GetCellAscent(FontStyle.Regular) / fam.GetEmHeight(FontStyle.Regular);
            // the pen runs along the guide lines: the ink of a stroke is half a pen wide on each side of them
            var x = ink("x"); float pen = x.Bottom - baseLine, xh = baseLine - x.Top - pen;
            float tall = baseLine - ink("l").Top - pen, cap = baseLine - ink("H").Top - pen, down = ink("g").Bottom - pen - baseLine;
            Console.WriteLine("         Playwrite VN (em 1000): chân chữ {0:F0}, nửa nét {1:F0}, thân x {2:F0}, l {3:F0} ({4:F2}×), H {5:F0} ({6:F2}×), g xuống {7:F0} ({8:F2}×)", baseLine, pen, xh, tall, tall / xh, cap, cap / xh, down, down / xh);
            Near(500, xh, 15, "thân chữ = 0,5 em");
            Near(2.5, tall / xh, 0.1, "l");
            Near(2.5, cap / xh, 0.1, "H");
            Near(1.5, down / xh, 0.1, "g");
        });
        Run("YC-053 khung gõ kiểu Word: cao 132 khi ẩn ký hiệu, 180 khi hiện; không phần nào tràn (tỉ lệ 0,6 · 1024 px · 1 · 1,5)", () =>
        {
            var asm = typeof(ClassBook).Assembly;
            var panelT = asm.GetType("PhanTrang.TypePanel", true);
            var barT = asm.GetType("PhanTrang.TypeBar", true);
            const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
            var dir = Path.Combine(Tmp, "yc053");
            Directory.CreateDirectory(dir);
            Settings.Dir = dir; Settings.Load();
            try
            {
                Check(!Settings.TypeSymbols, "mặc định ẩn hàng ký hiệu");
                float k1024 = (1024 - 16) / 1060f;
                foreach (var k in new[] { 0.6f, k1024, 1f, 1.5f })
                    foreach (var on in new[] { false, true })
                    {
                        Settings.TypeSymbols = on;
                        string at = "tỉ lệ " + k + (on ? " (hiện ký hiệu)" : " (ẩn)") + ": ";
                        using (var panel = (System.Windows.Forms.Form)Activator.CreateInstance(panelT, new object[] { (double)k, 1.0 }))
                        {
                            Eq((int)Math.Round((on ? 180 : 132) * k), panel.ClientSize.Height, at + "chiều cao");
                            var inside = panel.ClientRectangle;
                            foreach (System.Windows.Forms.Control c in panel.Controls)
                                if (c.Visible || c.GetType().Name != "SymbolRow")
                                {
                                    if (c.GetType().Name == "SymbolRow" && !on) continue;
                                    Check(inside.Contains(c.Bounds), at + c.GetType().Name + " " + c.Bounds + " nằm trong " + inside);
                                }
                            var tbar = panel.Controls.Cast<System.Windows.Forms.Control>().Single(c => c.GetType() == barT);
                            var parts = (List<KeyValuePair<string, Rectangle>>)barT.GetMethod("Parts", all).Invoke(null, new object[] { k, tbar.Width });
                            Eq(11, parts.Count, at + "11 phần: phông, cỡ, A▲, A▼, 6 màu, ký hiệu");
                            for (int i = 0; i < parts.Count; i++)
                            {
                                Check(tbar.ClientRectangle.Contains(parts[i].Value), at + parts[i].Key + " trong hàng");
                                for (int j = i + 1; j < parts.Count; j++) Check(!parts[i].Value.IntersectsWith(parts[j].Value), at + parts[i].Key + " chồng " + parts[j].Key);
                            }
                            Near(260 * k, parts[0].Value.Width, 1, at + "ô phông 260");
                            Near(130 * k, parts[1].Value.Width, 1, at + "ô cỡ 130");
                            using (var f = Fonts.Get("uiSemi", 14 * k))
                                Check(Ui.Measure("Ký hiệu toán", f).Width + 16 * k + 8 * k * 2 + 14 * k <= parts[10].Value.Width, at + "nút Ký hiệu toán đủ chữ");
                        }
                    }
                Settings.TypeSymbols = false;
                using (var panel = (System.Windows.Forms.Form)Activator.CreateInstance(panelT, new object[] { 1.0, 1.0 }))
                {
                    panel.Location = new Point(300, 200);
                    var set = panelT.GetMethod("SetSymbols", all);
                    set.Invoke(panel, new object[] { true });
                    // 180 at the design width; a screen narrower than the panel (CI: 1024) shrinks it, keeping the ratio
                    Near(panel.ClientSize.Width * 180.0 / 1060, panel.ClientSize.Height, 1, "bật: cao 180 theo tỉ lệ");
                    Check(Settings.TypeSymbols, "nhớ bật");
                    Eq(new Point(300, 200), panel.Location, "giữ góc trên trái");
                    set.Invoke(panel, new object[] { false });
                    Near(panel.ClientSize.Width * 132.0 / 1060, panel.ClientSize.Height, 1, "tắt: cao 132 theo tỉ lệ");
                    Check(!Settings.TypeSymbols, "nhớ tắt");
                }
            }
            finally { Settings.Dir = null; Settings.Load(); }
        });
        Run("YC-055 bật Ký hiệu toán: khung ở trên thanh công cụ cao lên trên, không chui xuống dưới thanh", () =>
        {
            // 1080p work area, bar band 980..1030, panel 132 tall placed 10 px above the bar (as Open does)
            int top = BarPlace.Regrow(838, 970, 180, 0, 1040, 980, 1030, 10);
            Eq(790, top, "trên thanh: giữ mép dưới");
            Check(top + 180 <= 980 - 10, "không chạm thanh");
            Eq(838, BarPlace.Regrow(790, 970, 132, 0, 1040, 980, 1030, 10), "tắt lại: về chỗ cũ");
            Eq(60, BarPlace.Regrow(60, 192, 180, 0, 1040, 10, 50, 10), "dưới thanh (thanh ở trên): giữ mép trên");
            Eq(300, BarPlace.Regrow(300, 432, 180, 0, 1040, 980, 1030, 10), "xa thanh: giữ mép trên");
            Eq(860, BarPlace.Regrow(900, 1032, 180, 0, 1040, 0, 0, 10), "không biết thanh: vẫn trong vùng làm việc");
            Eq(0, BarPlace.Regrow(40, 172, 180, 0, 1040, 100, 150, 10), "sát mép trên: không ra ngoài");
            // and BarPlace.TypingPanel's place above the bar + Regrow never overlaps the bar at any scale
            foreach (double k in new[] { 0.6, 1.0, 1.5 })
            {
                var work = new RECT(0, 0, 1920, 1040);
                int small = (int)Math.Round(132 * k), big = (int)Math.Round(180 * k), g = (int)Math.Round(10 * k);
                var at = BarPlace.TypingPanel(work, new Size((int)(1060 * k), small), -1, -1, 980, 1030, -1, -1, g, 8);
                int t = BarPlace.Regrow(at.Y, at.Y + small, big, 0, 1040, 980, 1030, g);
                Check(t + big <= 980, "tỉ lệ " + k + ": hàng ký hiệu không dưới thanh");
            }
        });
        Run("YC-053 A▲ A▼ qua 4 nấc, đứng yên ở hai đầu; tên cỡ trên Vở ô li", () =>
        {
            var barT = typeof(ClassBook).Assembly.GetType("PhanTrang.TypeBar", true);
            const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
            Func<string, int, string> step = (s, d) => (string)barT.GetMethod("StepSize", all).Invoke(null, new object[] { s, d });
            Eq("xl", step("xl", 1), "A▲ ở Rất to"); Eq("s", step("s", -1), "A▼ ở Nhỏ");
            Eq("l", step("m", 1), "Vừa → To"); Eq("s", step("m", -1), "Vừa → Nhỏ");
            Func<string, bool, string> name = (s, o) => (string)barT.GetMethod("SizeName", all).Invoke(null, new object[] { s, o });
            Eq("Vừa", name("m", false), "bảng xanh"); Eq("2 ô li", name("2", true), "ô li");
        });
        Run("YC-057 cỡ trên Vở ô li: ½ · 1 · 2 · 4 ô li (bỏ 3), mặc định 2, A▲ A▼ qua 4 nấc; cỡ cũ «To» (3 ô li) thành 2; bảng xanh giữ Nhỏ … Rất to", () =>
        {
            var asm = typeof(ClassBook).Assembly;
            var barT = asm.GetType("PhanTrang.TypeBar", true);
            var itemT = asm.GetType("PhanTrang.ChoiceList+Item", true);
            const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
            Func<string, int, string> step = (s, d) => (string)barT.GetMethod("StepSize", all).Invoke(null, new object[] { s, d });
            Func<string, bool, string> name = (s, o) => (string)barT.GetMethod("SizeName", all).Invoke(null, new object[] { s, o });
            Func<bool, string> list = o => string.Join(",", ((System.Collections.IList)barT.GetMethod("SizeItems", all).Invoke(null, new object[] { o })).Cast<object>().Select(it => (string)itemT.GetField("Text").GetValue(it)));
            Eq("½ ô li,1 ô li · cỡ nhỏ,2 ô li · cỡ vừa,4 ô li", list(true), "danh sách cỡ ô li");
            Eq("Nhỏ,Vừa,To,Rất to", list(false), "danh sách cỡ bảng xanh");
            Eq("½ ô li,1 ô li,2 ô li,4 ô li", string.Join(",", Catalog.OliSizes.Select(s => name(s[0], true))), "tên trong ô cỡ");
            Eq("1", step("0.5", 1), "½ → 1"); Eq("2", step("1", 1), "1 → 2"); Eq("4", step("2", 1), "2 → 4"); Eq("4", step("4", 1), "A▲ ở 4");
            Eq("2", step("4", -1), "4 → 2"); Eq("0.5", step("1", -1), "1 → ½"); Eq("0.5", step("0.5", -1), "A▼ ở ½");
            Eq("l", step("m", 1), "bảng xanh: Vừa → To");
            Near(0.5, Catalog.OliRowsOf("0.5"), 1e-6, "½"); Near(4, Catalog.OliRowsOf("4"), 1e-6, "4"); Near(2, Catalog.OliRowsOf("3"), 1e-6, "3 không còn: 2");
            Eq("1", Catalog.OliSizeFrom("s"), "Nhỏ → 1"); Eq("2", Catalog.OliSizeFrom("m"), "Vừa → 2"); Eq("2", Catalog.OliSizeFrom("l"), "To (3 ô li cũ) → 2"); Eq("4", Catalog.OliSizeFrom("xl"), "Rất to → 4");
            string folder = Path.Combine(Tmp, "caidat-o-li");
            Directory.CreateDirectory(folder);
            File.WriteAllLines(Path.Combine(folder, "caidat.ini"), new[] { "textSize=l" }, Encoding.UTF8);
            Settings.Dir = folder;
            try
            {
                Settings.Load();
                Eq("2", Settings.OliSize, "đã lưu «To» (3 ô li): giờ 2 ô li");
                Eq("l", Settings.TextSize, "bảng xanh vẫn To");
                Settings.OliSize = "0.5";
                Eq("0.5", Settings.OliSize, "chọn ½"); Eq("l", Settings.TextSize, "chọn cỡ ô li không đổi cỡ bảng xanh");
                Near(0.5, Catalog.OliRows, 1e-6, "cỡ đang dùng");
                File.WriteAllLines(Path.Combine(folder, "caidat.ini"), new string[0], Encoding.UTF8);
                Settings.Load();
                Eq("2", Settings.OliSize, "chưa chọn gì: 2 ô li");
            }
            finally { Settings.Dir = null; Settings.Load(); }
            // Enter: every line on a bold line (½ and 1 ô li: 4 ô li, 2: 8, 4: 16); room for capitals as before
            var sc = new Stage(); sc.Resize(1920, 1080); sc.RefH = 1080; sc.SetBoard("oli");
            float u = Paper.OliCell(1080);
            foreach (var w in new[] { new[] { 0.5f, 4 }, new[] { 1f, 4 }, new[] { 2f, 8 }, new[] { 4f, 16 } })
                Near(w[1] * u, sc.OliLineStep(w[0]), 1e-3, "bước dòng cỡ " + w[0]);
            Near(Paper.OliFirstBold(1080), sc.OliBaseline(Paper.OliFirstBold(1080), 0.5f), 1e-3, "½ ô li: dòng đậm đầu đủ chỗ chữ hoa");
            Near(Paper.OliFirstBold(1080) + 2 * Paper.OliSquare(1080), sc.OliBaseline(Paper.OliFirstBold(1080), 4), 1e-3, "4 ô li: dời xuống dòng có đủ 10 ô li phía trên");
        });
        Run("YC-053/054 danh sách phông: nhóm CHỮ TIỂU HỌC, CHỮ KHÁC, PHÔNG TRÊN MÁY; đầu nhóm không chọn được; phím ↑ ↓ Enter", () =>
        {
            var asm = typeof(ClassBook).Assembly;
            var barT = asm.GetType("PhanTrang.TypeBar", true);
            var listT = asm.GetType("PhanTrang.ChoiceList", true);
            var itemT = asm.GetType("PhanTrang.ChoiceList+Item", true);
            const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
            var items = (System.Collections.IList)barT.GetMethod("FontItems", all).Invoke(null, new object[] { new List<string> { "Arial", "Times New Roman" } });
            Func<object, string> text = it => (string)itemT.GetField("Text").GetValue(it);
            Func<object, string> id = it => (string)itemT.GetField("Id").GetValue(it);
            Func<object, int> kind = it => (int)itemT.GetField("Kind").GetValue(it);
            var heads = items.Cast<object>().Where(it => kind(it) == 1).Select(text).ToArray();
            Eq("CHỮ TIỂU HỌC|CHỮ KHÁC|PHÔNG TRÊN MÁY", string.Join("|", heads), "nhóm");
            var ids = items.Cast<object>().Where(it => kind(it) == 0).Select(id).ToArray();
            Eq("tieuhoc,andika,mali,chalk,slant,brush,print,sys:Arial,sys:Times New Roman", string.Join(",", ids), "thứ tự");
            Eq("Phông thầy cô đã cài trên máy này", text(items[items.Count - 1]), "gợi ý cuối nhóm");
            var noInstalled = (System.Collections.IList)barT.GetMethod("FontItems", all).Invoke(null, new object[] { new List<string>() });
            Check(!noInstalled.Cast<object>().Any(it => text(it) == "PHÔNG TRÊN MÁY"), "không có phông trên máy: không có nhóm");

            using (var list = (System.Windows.Forms.Control)Activator.CreateInstance(listT, new object[] { 1f, items, "andika", true }))
            {
                list.Size = new Size(300, 300);
                string chosen = null;
                var ev = listT.GetEvent("Chosen");
                ev.AddEventHandler(list, new Action<string>(s => chosen = s));
                var key = listT.GetMethod("Key", all);
                Func<System.Windows.Forms.Keys, bool> press = kk => (bool)key.Invoke(list, new object[] { kk });
                Eq(2, (int)listT.GetField("Focus").GetValue(list), "bắt đầu ở phông đang dùng");
                Check(press(System.Windows.Forms.Keys.Down), "↓"); Check(press(System.Windows.Forms.Keys.Down), "↓");   // mali → chalk: the heading is skipped
                Check(press(System.Windows.Forms.Keys.Enter), "Enter");
                Eq("chalk", chosen, "↓↓ Enter: Chữ phấn (bỏ qua đầu nhóm CHỮ KHÁC)");
                for (int i = 0; i < 20; i++) press(System.Windows.Forms.Keys.Up);
                press(System.Windows.Forms.Keys.Enter);
                Eq("tieuhoc", chosen, "↑ mãi: dừng ở mục đầu, không vào đầu nhóm");
                Check(!press(System.Windows.Forms.Keys.A), "phím khác không dùng");
                int content = (int)listT.GetProperty("ContentHeight").GetValue(list);
                Check(content > 300, "danh sách dài hơn khung: cuộn được (" + content + ")");
            }
        });
        Run("chữ có ký hiệu toán được vẽ (phông dự phòng), không bỏ trống", () =>
        {
            float w1, w2;
            using (var p1 = TextRuns.Build("√16 ≥ 0 ∠ABC", "chalk", 48, PointF.Empty, out w1))
            using (var p2 = TextRuns.Build("√16 ≥ 0 ∠ABC △", "chalk", 48, PointF.Empty, out w2))
            {
                Check(p1.PointCount > 50, "có nét chữ");
                Check(w2 > w1 + 10, "thêm ký hiệu thì dài thêm");
            }
            Check(Fonts.Fallbacks.Length > 0, "có phông ký hiệu của Windows");
        });
        Run("phím tắt: đọc đúng, giá trị hỏng thì dùng mặc định", () =>
        {
            var def = new KeyCombo(3, System.Windows.Forms.Keys.P);
            Eq("2,66", KeyCombo.FromStored("2,66", def).Stored, "hợp lệ");
            Eq(def.Stored, KeyCombo.FromStored("abc", def).Stored, "chữ");
            Eq(def.Stored, KeyCombo.FromStored(null, def).Stored, "null");
            Eq("Ctrl + Alt + P", def.Display, "hiển thị");
            Eq("Không có", new KeyCombo(0, System.Windows.Forms.Keys.None).Display, "không có phím tắt");
        });
        Run("lịch sử hoàn tác chỉ giữ " + Sheet.HistoryLimit + " bước gần nhất", () =>
        {
            var p = new Sheet();
            for (int i = 0; i < Sheet.HistoryLimit + 100; i++) p.Add(Stroke(2, i, 0));
            int undone = 0;
            while (p.Undo()) undone++;
            Eq(Sheet.HistoryLimit, undone, "số bước hoàn tác");
            Eq(100, p.Marks.Count, "nét cũ hơn vẫn còn trên trang");
        });
        Run("khăn lau: cả lần lau là một bước hoàn tác", () =>
        {
            var sc = new Stage(); sc.Resize(1280, 720); sc.RefH = 720; sc.SetBoard("white");
            sc.AddStamp("sao", new PointF(100, 100));
            sc.AddStamp("sao", new PointF(300, 100));
            sc.EraseAt(new PointF(100, 100));
            sc.EraseAt(new PointF(300, 100));
            sc.EndAll();
            Eq(0, sc.Current.Marks.Count, "đã lau");
            sc.Undo();
            Eq(2, sc.Current.Marks.Count, "một lần hoàn tác lấy lại cả hai");
        });
        Run("dòng kẻ khi gõ: bấm đâu cũng rơi đúng đầu một dòng", () =>
        {
            var sc = new Stage();
            sc.Resize(1920, 1080);
            float px = 54, step = px * 1.3f, top = 1080 * 0.08f;
            Near(top, sc.SnapToLine(top + 5, px), 0.01, "dòng đầu");
            Near(top + 3 * step, sc.SnapToLine(top + 3 * step + step * 0.9f, px), 0.01, "dòng 4");
            Check(sc.SnapToLine(3, px) >= 0, "không lên khỏi mép trên");
        });
        Run("YC-052 hằng số ô li: dòng đậm, dòng mảnh, đường dọc của nền Vở ô li nằm đúng chỗ các hằng số nói", () =>
        {
            const double refH = 1080;
            Near(15, Paper.OliCell(refH), 1e-4, "1 ô li = 15 px ở 1080");
            Near(36, Paper.OliFirstBold(refH), 1e-3, "dòng đậm đầu");
            Near(150, Paper.OliFirstColumn(refH), 1e-3, "đường dọc đầu");
            using (var bmp = Paper.Make("oli", 1920, 1080, refH))
            {
                Func<int, int, bool> bold = (x, y) => { var c = bmp.GetPixel(x, y); return c.R < 200 && c.B > 180; };
                for (int n = 0; n < 17; n++)
                {
                    int y = (int)Math.Round(Paper.OliFirstBold(refH) + n * Paper.OliSquare(refH));
                    Check(bold(700, y) || bold(700, y - 1) || bold(700, y + 1), "dòng đậm #" + n + " ở " + y);
                }
                Check(!bold(700, (int)Math.Round(Paper.OliFirstBold(refH) + 2 * Paper.OliCell(refH))), "giữa ô to là dòng mảnh");
                for (int n = 0; n < 5; n++)
                {
                    int x = (int)Math.Round(Paper.OliFirstColumn(refH) + n * Paper.OliSquare(refH));
                    Check(bold(x, 500) || bold(x - 1, 500) || bold(x + 1, 500), "đường dọc #" + n);
                }
            }
        });
        Run("YC-052 gõ trên Vở ô li: chữ đứng trên dòng đậm, thân chữ đúng ½–4 ô li, Enter bước 4 lần (ít nhất 1 ô to), đầu dòng ở đường dọc (2 phông × 2 màn × 2 zoom)", () =>
        {
            foreach (var font in new[] { "tieuhoc", "mali" })
                foreach (var refH in new[] { 1080, 768 })
                    foreach (var zoom in new[] { 1f, 2f })
                        foreach (var rows in new[] { 0.5f, 1f, 2f, 4f })
                        {
                            string at = font + " " + refH + " zoom " + zoom + " cỡ " + rows + ": ";
                            var sc = new Stage();
                            sc.Resize(refH * 16 / 9, refH); sc.RefH = refH; sc.SetBoard("oli");
                            if (zoom != 1) sc.View.ZoomAt(new PointF(100, 100), zoom);
                            Check(sc.OliTyping, at + "bật theo ô li");
                            float u = Paper.OliCell(refH), square = Paper.OliSquare(refH);
                            float screenPx = 52 / zoom;   // what the app passes: ignored on ô li
                            sc.Caret = sc.SnapCaret(new PointF(refH * 0.4f + 7, refH * 0.47f), font, screenPx, rows);
                            sc.ShowTyping("Bà em đi chợ", font, screenPx, rows);
                            var t = sc.TypingLine;
                            float gap = OliGap(sc, t), r0 = OliRule(refH, OliInkBottom(t));
                            Check(gap >= 0 && gap <= 1, at + "mực chữ thường cách mép trên dòng đậm " + gap + " px");
                            Check(Math.Abs(r0 - refH * 0.47f) <= square / 2 + 0.5f, at + "dòng đậm gần chỗ bấm nhất (YC-056)");
                            var ink = TextRuns.OliInk(font);
                            Near(rows * u, (ink[0] + ink[1]) * t.Px, 0.01, at + "thân chữ (mực x, từ mép trên dòng đậm)");
                            double col = (sc.Caret.X - Paper.OliFirstColumn(refH)) / square;
                            Near(Math.Round(col), col, 0.5 / square, at + "đầu dòng ở đường dọc");
                            Check(Math.Abs(sc.Caret.X - (refH * 0.4f + 7)) <= square / 2 + 0.5f, at + "đường dọc gần chỗ bấm nhất (YC-056)");
                            float step = 4 * Math.Max(1, rows) * u;
                            for (int i = 1; i <= 5; i++)
                            {
                                sc.ShowTyping("dòng " + i, font, screenPx, rows);
                                sc.CommitTyping();
                                t = sc.TypingLine;
                                Near(r0 + i * step, OliRule(refH, OliInkBottom(t)), 0.01, at + "dòng " + i + " bước " + step / u + " ô li");
                                gap = OliGap(sc, t);
                                Check(gap >= 0 && gap <= 1, at + "dòng " + i + " đứng trên dòng đậm: cách " + gap + " px");
                            }
                            var lines = sc.Current.Marks.OfType<TextMark>().ToList();
                            Eq(5, lines.Count, at + "5 dòng đã đặt");
                            Near(step, lines[0].LineStep, 0.01, at + "dòng đã đặt giữ bước ô li");
                            Eq(0, sc.GuideLines().Count, at + "không kẻ thêm đường mờ trên vở");
                        }
        });
        Run("YC-052 bấm sát mép trên với cỡ 4 ô li: chữ dời xuống dòng đậm có đủ chỗ cho chữ hoa", () =>
        {
            var sc = new Stage(); sc.Resize(1920, 1080); sc.RefH = 1080; sc.SetBoard("oli");
            float u = Paper.OliCell(1080);
            sc.Caret = sc.SnapCaret(new PointF(400, Paper.OliFirstBold(1080) + 3), "tieuhoc", 52, 4);
            sc.ShowTyping("Ấy", "tieuhoc", 52, 4);
            float r = OliRule(1080, OliInkBottom(sc.TypingLine));
            Check(r - 2.5f * 4 * u >= 0, "chữ hoa không ra khỏi trang: dòng đậm ở " + r);
            Near(Paper.OliFirstBold(1080) + 2 * Paper.OliSquare(1080), r, 0.01, "dòng đậm thứ ba");
            Check(sc.SnapCaret(new PointF(400, 3), "tieuhoc", 52, 4).Y + sc.TypingLine.Baseline >= 0, "4 ô li: không âm");
        });
        Run("YC-052 đổi cỡ, đổi phông, xoá dòng cuối trên Vở ô li: vẫn ở dòng đậm đã chọn", () =>
        {
            var sc = new Stage(); sc.Resize(1920, 1080); sc.RefH = 1080; sc.SetBoard("oli");
            sc.Caret = sc.SnapCaret(new PointF(400, 500), "mali", 52, 2);
            sc.ShowTyping("Bà", "mali", 52, 2);
            float b = OliRule(1080, OliInkBottom(sc.TypingLine));
            sc.ShowTyping("Bà", "tieuhoc", 52, 2);
            Near(b, OliRule(1080, OliInkBottom(sc.TypingLine)), 0.01, "đổi phông giữ dòng");
            sc.ShowTyping("Bà", "tieuhoc", 52, 4);
            Near(b, OliRule(1080, OliInkBottom(sc.TypingLine)), 0.01, "đổi cỡ giữ dòng");
            sc.CommitTyping();
            sc.ShowTyping("Em", "mali", 52, 1);
            sc.RemoveLastLine();
            Near(b, OliRule(1080, OliInkBottom(sc.TypingLine)), 0.01, "xoá dòng cuối: về dòng cũ");
            float gap = OliGap(sc, sc.TypingLine);
            Check(gap >= 0 && gap <= 1, "xoá dòng cuối: vẫn đứng trên dòng đậm (" + gap + " px)");
        });
        Run("YC-056 Vở ô li khít mép: nét đầu của chữ đầu dòng nằm đúng đường dọc (≤ 1 px), chữ đứng trên dòng đậm (0 … 1 px, YC-057); 3 phông × 2 màn × 2 zoom × 4 cỡ", () =>
        {
            foreach (var font in new[] { "tieuhoc", "andika", "mali" })
                foreach (var refH in new[] { 1080, 768 })
                    foreach (var zoom in new[] { 1f, 2f })
                        foreach (var rows in new[] { 0.5f, 1f, 2f, 4f })
                        {
                            var sc = new Stage();
                            sc.Resize(refH * 16 / 9, refH); sc.RefH = refH; sc.SetBoard("oli");
                            if (zoom != 1) sc.View.ZoomAt(new PointF(100, 100), zoom);
                            float square = Paper.OliSquare(refH), first = Paper.OliFirstBold(refH);
                            sc.Caret = sc.SnapCaret(new PointF(refH * 0.6f, refH * 0.5f), font, 52 / zoom, rows);
                            float column = sc.Caret.X;
                            foreach (var text in new[] { "Bà em đi chợ.", "bé", "em", "Hoa", "lá", "Ấy" })
                            {
                                string at = font + " " + refH + " zoom " + zoom + " cỡ " + rows + " «" + text + "»: ";
                                sc.ShowTyping(text, font, 52 / zoom, rows);
                                var t = sc.TypingLine;
                                float ink = t.Pos.X + TextRuns.InkLeft(text, font, t.Px);
                                Check(Math.Abs(ink - column) * zoom <= 1, at + "nét đầu cách đường dọc " + (ink - column) * zoom + " px");
                                Near(column, sc.Caret.X, 0.01, at + "con trỏ vẫn ở đường dọc");
                                float gap = OliGap(sc, t);
                                Check(gap >= 0 && gap <= 1, at + "mực chữ thường cách mép trên dòng đậm " + gap + " px");
                            }
                        }
            // on screen (1080, Playwrite VN, 2 ô li): the first coloured pixel of "B" is the bold line's own column
            {
                var sc = new Stage(); sc.Resize(1920, 1080); sc.RefH = 1080; sc.SetBoard("oli");
                sc.Caret = sc.SnapCaret(new PointF(1000, 640), "tieuhoc", 52, 2);
                sc.ShowTyping("Bà em đi chợ.", "tieuhoc", 52, 2);
                var t = sc.TypingLine;
                t.ShowCaret = false;
                int line = (int)Math.Round(sc.Caret.X), top = (int)(t.Pos.Y + t.Baseline - 75), bottom = (int)(t.Pos.Y + t.Baseline);
                using (var bmp = new Bitmap(1920, 1080, PixelFormat.Format32bppPArgb))
                {
                    using (var g = Graphics.FromImage(bmp)) sc.Paint(g, new Rectangle(0, 0, 1920, 1080));
                    int left = int.MaxValue;
                    for (int y = top; y < bottom; y++)
                        for (int x = line - 20; x < line + 20; x++) { var c = bmp.GetPixel(x, y); if (c.R > 150 && c.G < 150 && c.B < 150) { left = Math.Min(left, x); break; } }
                    Check(Math.Abs(left - line) <= 1, "ảnh: mực chữ B bắt đầu ở cột " + left + ", đường dọc ở cột " + line);
                }
            }
        });
        Run("YC-056 bấm trên Vở ô li: về dòng đậm và đường dọc GẦN NHẤT (bấm trên dòng → dòng đó); đổi phông/cỡ, Enter, xoá dòng cuối giữ đường dọc", () =>
        {
            var sc = new Stage(); sc.Resize(1920, 1080); sc.RefH = 1080; sc.SetBoard("oli");
            float square = Paper.OliSquare(1080), line = Paper.OliFirstBold(1080) + 8 * square, col = Paper.OliFirstColumn(1080) + 10 * square;
            Func<PointF, PointF> placed = click =>
            {
                sc.Caret = sc.SnapCaret(click, "tieuhoc", 52, 2);
                sc.ShowTyping("", "tieuhoc", 52, 2);
                return new PointF(sc.Caret.X, OliRule(1080, OliInkBottom(sc.TypingLine)));
            };
            foreach (var dy in new[] { 0f, -3f, 3f, -(square / 2 - 1), square / 2 - 1 })
                Near(line, placed(new PointF(col, line + dy)).Y, 0.01, "bấm cách dòng đậm " + dy + " px");
            Near(line + square, placed(new PointF(col, line + square / 2 + 1)).Y, 0.01, "quá nửa ô: dòng dưới");
            Near(line - square, placed(new PointF(col, line - square / 2 - 1)).Y, 0.01, "quá nửa ô: dòng trên");
            foreach (var dx in new[] { 0f, -3f, 3f, -(square / 2 - 1), square / 2 - 1 })
                Near(col, placed(new PointF(col + dx, line)).X, 0.01, "bấm cách đường dọc " + dx + " px");
            Near(col + square, placed(new PointF(col + square / 2 + 1, line)).X, 0.01, "quá nửa ô: đường bên phải");
            Near(Paper.OliFirstColumn(1080), placed(new PointF(20, line)).X, 0.01, "bấm ngoài lề đỏ: đường dọc đầu");
            // a lead-in stroke (b, h, l) or room on the left (B) never moves the caret off its column, whatever is changed
            sc.Caret = sc.SnapCaret(new PointF(col + 2, line - 2), "tieuhoc", 52, 2);
            sc.ShowTyping("bé", "tieuhoc", 52, 2);
            sc.ShowTyping("Bé", "andika", 52, 3);
            sc.ShowTyping("lá", "tieuhoc", 52, 1);
            Near(col, sc.Caret.X, 0.01, "đổi phông, cỡ, chữ đầu: vẫn đường dọc");
            Near(col, sc.TypingLine.Pos.X + TextRuns.InkLeft("lá", "tieuhoc", sc.TypingLine.Px), 0.01, "nét lượn đầu chữ l chạm đường dọc");
            sc.CommitTyping();
            Near(col, sc.Caret.X, 0.01, "Enter: dòng sau cùng đường dọc");
            sc.ShowTyping("hoa", "tieuhoc", 52, 1);
            Near(col, sc.TypingLine.Pos.X + TextRuns.InkLeft("hoa", "tieuhoc", sc.TypingLine.Px), 0.01, "dòng sau: chữ h chạm đường dọc");
            sc.RemoveLastLine();
            Near(col, sc.Caret.X, 0.01, "xoá dòng cuối: về đường dọc cũ");
            Near(line, OliRule(1080, OliInkBottom(sc.TypingLine)), 0.01, "xoá dòng cuối: về dòng đậm cũ");
            sc.ShowTyping(" lề", "tieuhoc", 52, 1);
            Near(col, sc.TypingLine.Pos.X, 0.01, "dòng bắt đầu bằng dấu cách: giữ chỗ, không dời");
            Check(float.IsNaN(TextRuns.InkLeft("", "tieuhoc", 60)), "dòng trống");
            // off «Vở ô li» nothing is lined up
            sc.SetBoard("green");
            sc.Caret = new PointF(300, 300);
            sc.ShowTyping("Bé", "tieuhoc", 52, 2);
            Eq(new PointF(300, 300), sc.TypingLine.Pos, "bảng xanh: chữ ở đúng chỗ con trỏ như cũ");
        });
        Run("YC-057 Vở ô li: chữ đứng TRÊN dòng đậm — ảnh: mực a c e i m n o u x dừng ngay trên mép trên dòng đậm (khe 0 … 1 px), dòng đậm không bị mực che; 8 phông × 2 màn × 2 zoom × 4 cỡ", () =>
        {
            var fonts = Catalog.TextFonts.Select(f => f[0]).Concat(new[] { "sys:Arial" }).ToList();
            Eq(8, fonts.Count, "7 phông kèm + một phông trên máy");
            foreach (var refH in new[] { 1080, 768 })
                foreach (var zoom in new[] { 1f, 2f })
                {
                    int w = refH * 16 / 9, h = refH;
                    Func<Stage> make = () =>
                    {
                        var s = new Stage(); s.Resize(w, h); s.RefH = refH; s.SetBoard("oli"); s.InkColor = Color.Black;
                        if (zoom != 1) s.View.ZoomAt(new PointF(100, 100), zoom);
                        return s;
                    };
                    int[] ground;
                    using (var bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb))
                    {
                        using (var g = Graphics.FromImage(bmp)) make().Paint(g, new Rectangle(0, 0, w, h));
                        ground = Pixels(bmp);
                    }
                    foreach (var font in fonts)
                        foreach (var rows in new[] { 0.5f, 1f, 2f, 4f })
                        {
                            string at = font + " " + refH + " zoom " + zoom + " cỡ " + rows + ": ";
                            var sc = make();
                            sc.Caret = sc.SnapCaret(new PointF(refH * 0.3f, refH * 0.3f), font, 52 / zoom, rows);
                            sc.ShowTyping(TextRuns.BaselineLetters, font, 52 / zoom, rows);
                            var t = sc.TypingLine;
                            var box = sc.View.ToScreen(t.Bounds);
                            float rule = OliRule(refH, OliInkBottom(t));
                            int line = (int)Math.Ceiling(rule * zoom + sc.View.PanY - 0.5);   // the bold line's pixel row
                            sc.CommitTyping(); sc.StopTyping();
                            int[] got;
                            using (var bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb))
                            {
                                using (var g = Graphics.FromImage(bmp)) sc.Paint(g, new Rectangle(0, 0, w, h));
                                got = Pixels(bmp);
                            }
                            Func<int, int, int> diff = (x, y) =>
                            {
                                int a = got[y * w + x], b = ground[y * w + x];
                                return Math.Abs(((a >> 16) & 255) - ((b >> 16) & 255)) + Math.Abs(((a >> 8) & 255) - ((b >> 8) & 255)) + Math.Abs((a & 255) - (b & 255));
                            };
                            int bc = ground[line * w + w - 3];
                            Check(((bc >> 16) & 255) < 200 && (bc & 255) > 180, at + "hàng " + line + " là dòng đậm");
                            int x0 = Math.Max(0, (int)box.Left), x1 = Math.Min(w - 1, (int)box.Right), lowest = -1, under = 0;
                            for (int y = Math.Max(0, (int)box.Top); y < Math.Min(h, line + 12); y++)
                                for (int x = x0; x <= x1; x++)
                                    if (diff(x, y) > 12) { if (y >= line) under++; lowest = Math.Max(lowest, y); }
                            Check(lowest >= 0, at + "có mực");
                            Eq(0, under, at + "điểm mực trên/dưới dòng đậm");
                            Check(lowest == line - 1 || lowest == line - 2, at + "hàng mực thấp nhất " + lowest + ", dòng đậm ở hàng " + line);
                        }
                }
        });
        Run("YC-057 Vở ô li không viền trắng quanh chữ (dòng kẻ liền tới sát nét); bảng khác giữ viền", () =>
        {
            Func<string, int[][]> shot = board =>
            {
                var sc = new Stage(); sc.Resize(1920, 1080); sc.RefH = 1080; sc.SetBoard(board); sc.InkColor = Color.Black;
                int[] ground;
                using (var bmp = new Bitmap(1920, 1080, PixelFormat.Format32bppPArgb))
                {
                    using (var g = Graphics.FromImage(bmp)) sc.Paint(g, new Rectangle(0, 0, 1920, 1080));
                    ground = Pixels(bmp);
                }
                sc.Caret = sc.SnapCaret(new PointF(160, 160), "slant", 52, 2);
                sc.ShowTyping("xin chào các em học sinh", "slant", 52, 2);
                sc.CommitTyping();   // the owner's line …
                sc.ShowTyping("xin chào", "slant", 52, 2);
                sc.CommitTyping();   // two lines placed (the yellow box of the line being typed is not part of this)
                sc.StopTyping();
                using (var bmp = new Bitmap(1920, 1080, PixelFormat.Format32bppPArgb))
                {
                    using (var g = Graphics.FromImage(bmp)) sc.Paint(g, new Rectangle(0, 0, 1920, 1080));
                    Check(TextMark.Halo, board + ": vẽ xong trả lại viền cho lần sau");
                    return new[] { ground, Pixels(bmp) };
                }
            };
            Func<int, int> sum = c => ((c >> 16) & 255) + ((c >> 8) & 255) + (c & 255);
            var oli = shot("oli");
            int lighter = Enumerable.Range(0, oli[0].Length).Count(i => sum(oli[1][i]) > sum(oli[0][i]) + 6);
            Eq(0, lighter, "Vở ô li: điểm sáng hơn nền (viền trắng xoá dòng kẻ)");
            var grid = shot("grid");
            lighter = Enumerable.Range(0, grid[0].Length).Count(i => sum(grid[1][i]) > sum(grid[0][i]) + 6);
            Check(lighter > 50, "Giấy ô vuông: vẫn có viền trắng quanh chữ (" + lighter + " điểm)");
        });
        Run("YC-052 đổi nền giữa lúc gõ: ô li ↔ bảng xanh, dòng đang gõ theo nền mới, dòng đã đặt giữ nguyên", () =>
        {
            var sc = new Stage(); sc.Resize(1920, 1080); sc.RefH = 1080; sc.SetBoard("oli");
            sc.Caret = sc.SnapCaret(new PointF(400, 500), "tieuhoc", 52, 2);
            sc.ShowTyping("dòng một", "tieuhoc", 52, 2);
            sc.CommitTyping();
            var placed = sc.Current.Marks.OfType<TextMark>().Single();
            var was = placed.Pos;
            sc.ShowTyping("đang gõ", "tieuhoc", 52, 2);
            Near(2 * Paper.OliCell(1080) / (TextRuns.OliInk("tieuhoc")[0] + TextRuns.OliInk("tieuhoc")[1]), sc.TypingLine.Px, 0.01, "ô li 2: cỡ theo mực chữ x của Playwrite VN");
            Check(sc.TypingLine.Px > 54 && sc.TypingLine.Px < 60, "ô li 2: khoảng 56 px (" + sc.TypingLine.Px + ")");
            sc.SetBoard("green");
            sc.ShowTyping("đang gõ", "tieuhoc", 52, 2);
            Near(52, sc.TypingLine.Px, 0.01, "bảng xanh: cỡ thường");
            Check(sc.GuideLines().Count > 0, "bảng xanh có dòng kẻ mờ");
            sc.SetBoard("oli");
            sc.ShowTyping("đang gõ", "tieuhoc", 52, 2);
            float gap = OliGap(sc, sc.TypingLine);
            Check(gap >= 0 && gap <= 1, "về lại ô li: đứng trên dòng đậm (" + gap + " px)");
            Eq(was, sc.Current.Marks.OfType<TextMark>().Single().Pos, "dòng đã đặt không dời");
            sc.TypeLines = false;
            sc.ShowTyping("đang gõ", "tieuhoc", 52, 2);
            Near(52, sc.TypingLine.Px, 0.01, "tắt kẻ dòng: không theo ô li");
            Check(!sc.OliTyping, "tắt");
        });
        Run("YC-052 ngoài Vở ô li như cũ; đường kẻ mờ nằm đúng chân chữ của phông (không còn 1,18 em)", () =>
        {
            foreach (var font in new[] { "mali", "chalk", "tieuhoc" })
            {
                var sc = new Stage(); sc.Resize(1920, 1080); sc.RefH = 1080; sc.SetBoard("green");
                float px = 54;
                var c = sc.SnapCaret(new PointF(300, 400), font, px, 2);
                Eq(new PointF(300, sc.SnapToLine(400, px)), c, font + ": như SnapToLine");
                sc.Caret = c;
                sc.ShowTyping("Bà", font, px, 2);
                Near(px * 1.3, sc.TypingLine.LineStep, 1e-3, font + ": bước 1,3 em");
                float b = sc.TypingLine.Pos.Y + sc.TypingLine.Baseline;
                Check(sc.GuideLines().Any(y => Math.Abs(y - b) < 0.5), font + ": có đường mờ ở chân chữ " + b);
                Check(sc.TypingFrame.Bottom >= b, font + ": khung vàng chứa chân chữ");
            }
            var m = Text("a", 0, 0, 100);
            Check(Math.Abs(m.Baseline - 118) > 5, "Tròn tiểu học: chân chữ không ở 1,18 em (" + m.Baseline + ")");
        });
        Run("YC-054 phông trên máy: sys:Arial dùng được, phông đã gỡ về Tròn tiểu học, lọc phông biểu tượng, danh sách A→Z có tiếng Việt", () =>
        {
            Eq("Arial", Fonts.Family("sys:Arial").Name, "Arial");
            Check(Fonts.Available("sys:Arial"), "Arial có");
            Eq(Fonts.Family("mali").Name, Fonts.Family("sys:KhongCoPhongNay").Name, "phông không có → Tròn tiểu học");
            Check(!Fonts.Available("sys:KhongCoPhongNay"), "báo không có");
            Check(!Fonts.Available("sys:"), "tên rỗng");
            Eq("Arial", Catalog.FontName("sys:Arial"), "tên hiện");
            Eq("Chữ tiểu học", Catalog.FontName("tieuhoc"), "tên phông kèm");
            using (var f = Fonts.Get("sys:Arial", 40)) Eq("Arial", f.Name, "tạo phông");
            float w;
            using (var p = TextRuns.Build("Bà em đi chợ", "sys:Arial", 40, PointF.Empty, out w)) Check(p.PointCount > 50, "vẽ được chữ");
            Near(0.519, Fonts.XHeight(Fonts.Family("sys:Arial")), 0.03, "thân chữ Arial đo từ phông");
            Check(!Fonts.OffersText("Wingdings"), "Wingdings"); Check(!Fonts.OffersText("Wingdings 3"), "Wingdings 3");
            Check(!Fonts.OffersText("Segoe MDL2 Assets"), "MDL2"); Check(!Fonts.OffersText("@Malgun Gothic"), "@");
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var list = Fonts.Installed();
            long ms = sw.ElapsedMilliseconds;
            int total; using (var all = new System.Drawing.Text.InstalledFontCollection()) total = all.Families.Length;
            Console.WriteLine("         {0} phông trên máy, {1} viết được tiếng Việt, dựng danh sách {2} ms", total, list.Count, ms);
            Check(ms < 3000, "dựng danh sách " + ms + " ms");
            Check(list.Contains("Arial") && list.Contains("Times New Roman") && list.Contains("Segoe UI"), "có Arial, Times New Roman, Segoe UI");
            Check(!list.Any(n => n.StartsWith("Wingdings") || n == "Marlett" || n == "Webdings" || n.StartsWith("@")), "không có phông biểu tượng");
            for (int i = 1; i < list.Count; i++) Check(string.Compare(list[i - 1], list[i], StringComparison.CurrentCultureIgnoreCase) <= 0, "A→Z ở " + list[i]);
            Check(ReferenceEquals(list, Fonts.Installed()), "dựng một lần");
            // on «Vở ô li» an installed font is sized from its own x-height too
            var sc = new Stage(); sc.Resize(1920, 1080); sc.RefH = 1080; sc.SetBoard("oli");
            sc.Caret = sc.SnapCaret(new PointF(400, 500), "sys:Arial", 52, 2);
            sc.ShowTyping("Bà", "sys:Arial", 52, 2);
            var arial = TextRuns.OliInk("sys:Arial");
            Near(30, (arial[0] + arial[1]) * sc.TypingLine.Px, 0.01, "Arial thân chữ 2 ô li (đo mực)");
            float ag = OliGap(sc, sc.TypingLine);
            Check(ag >= 0 && ag <= 1, "Arial đứng trên dòng đậm (" + ag + " px)");
        });
        Run("YC-052 dòng chữ có bước riêng: phóng trang thì bước nhân theo", () =>
        {
            var t = Text("Bà", 0, 0, 60);
            t.LineStep = 120;
            t.Rescale(1.5f, PointF.Empty);
            Near(180, t.LineStep, 1e-3, "bước");
            var d = Text("Bà", 0, 0, 60);
            d.Rescale(2, PointF.Empty);
            Near(120 * 1.3, d.LineStep, 1e-3, "bước mặc định theo cỡ");
            float w;
            using (var p = TextRuns.Build("em", "tieuhoc", 60, PointF.Empty, out w))
                Eq(System.Drawing.Drawing2D.FillMode.Winding, p.FillMode, "chữ nối nét: chỗ chồng nét vẫn tô kín (không lốm đốm)");
        });
        Run("giữ chuột rồi buông ở bất cứ đâu (kể cả trên thanh công cụ): luôn báo đã buông", () =>
        {
            var seen = new List<GateEvent>();
            var gate = new ClickGate { Capturing = true, Holes = new[] { new RECT(0, 900, 1920, 1080) }, BypassProbe = () => false, Report = e => seen.Add(e) };
            Check(gate.Decide(Win32.Wm.LButtonDown, false, new POINT(500, 400)), "giữ nút trên bảng: không lọt xuống slide");
            Check(gate.Decide(Win32.Wm.LButtonUp, false, new POINT(600, 1000)), "buông trên thanh công cụ: vẫn là của Phấn Trắng");
            Eq(2, seen.Count, "số sự kiện");
            Eq(GateKind.Down, seen[0].Kind, "nhấn");
            Eq(GateKind.Up, seen[1].Kind, "buông");
        });
        Run("nhấn trên thanh công cụ rồi buông ngoài thanh: đi thẳng xuống Windows, không thành nét vẽ", () =>
        {
            var seen = new List<GateEvent>();
            var gate = new ClickGate { Capturing = true, Holes = new[] { new RECT(0, 900, 1920, 1080) }, BypassProbe = () => false, Report = e => seen.Add(e) };
            Check(!gate.Decide(Win32.Wm.LButtonDown, false, new POINT(600, 1000)), "nhấn trên thanh");
            Check(!gate.Decide(Win32.Wm.LButtonUp, false, new POINT(600, 300)), "buông ngoài thanh");
            Eq(0, seen.Count(e => e.Kind == GateKind.Down || e.Kind == GateKind.Up), "không có nhấn/buông nào cho bảng");
        });
        Run("giữ phím Alt: nhấn và buông đều đi xuống slide, báo đủ cặp", () =>
        {
            var seen = new List<GateEvent>();
            bool alt = true;
            var gate = new ClickGate { Capturing = true, BypassProbe = () => alt, Report = e => seen.Add(e) };
            Check(!gate.Decide(Win32.Wm.LButtonDown, false, new POINT(10, 10)), "nhấn");
            alt = false;   // Alt let go before the button: the release still belongs to the slide
            Check(!gate.Decide(Win32.Wm.LButtonUp, false, new POINT(10, 10)), "buông");
            Eq(GateKind.BypassUp, seen.Last().Kind, "báo buông");
        });
        Run("bộ bắt chuột dừng giữa lúc đang giữ (Windows gỡ hook, tắt app): tự báo đã buông", () =>
        {
            var seen = new List<GateEvent>();
            var gate = new ClickGate { Capturing = true, BypassProbe = () => false, Report = e => seen.Add(e) };
            gate.Decide(Win32.Wm.LButtonDown, false, new POINT(500, 400));
            gate.Decide(Win32.Wm.RButtonDown, false, new POINT(500, 400));
            gate.Stop();
            Eq(2, seen.Count(e => e.Kind == GateKind.Up), "báo buông cả hai nút");
            Check(!gate.Decide(Win32.Wm.LButtonUp, false, new POINT(500, 400)), "lần buông thật đến muộn không bị nuốt nữa");
        });
        Run("hai màn hình: nhấn ở màn hình không có bảng đi thẳng xuống Windows, không báo gì", () =>
        {
            var seen = new List<GateEvent>();
            var gate = new ClickGate { Capturing = true, CaptureArea = new RECT(1920, 0, 3200, 800), BypassProbe = () => false, Report = e => seen.Add(e) };
            Check(!gate.Decide(Win32.Wm.MouseMove, false, new POINT(500, 400)), "di chuột ngoài bảng");
            Check(!gate.Decide(Win32.Wm.LButtonDown, false, new POINT(500, 400)), "nhấn trái ngoài bảng");
            Check(!gate.Decide(Win32.Wm.LButtonUp, false, new POINT(500, 400)), "buông trái ngoài bảng");
            Check(!gate.Decide(Win32.Wm.RButtonDown, false, new POINT(1919, 0)), "nhấn phải sát mép bảng");
            Check(!gate.Decide(Win32.Wm.RButtonUp, false, new POINT(1919, 0)), "buông phải");
            Eq(0, seen.Count, "không báo sự kiện nào");
        });
        Run("hai màn hình: nhấn trên màn hình có bảng thì vẫn là nét vẽ", () =>
        {
            var seen = new List<GateEvent>();
            var gate = new ClickGate { Capturing = true, CaptureArea = new RECT(1920, 0, 3200, 800), BypassProbe = () => false, Report = e => seen.Add(e) };
            gate.Decide(Win32.Wm.MouseMove, false, new POINT(2000, 300));
            Check(gate.Decide(Win32.Wm.LButtonDown, false, new POINT(1920, 0)), "nhấn ở góc trên trái của bảng: giữ lại");
            Check(gate.Decide(Win32.Wm.LButtonUp, false, new POINT(2500, 799)), "buông trên bảng");
            Eq(GateKind.Move, seen[0].Kind, "di chuột trên bảng được báo");
            Eq(GateKind.Down, seen[1].Kind, "nhấn");
            Eq(GateKind.Up, seen[2].Kind, "buông");
        });
        Run("hai màn hình: nhấn trên bảng rồi kéo sang màn hình kia mới buông → vẫn báo buông, không lọt", () =>
        {
            var seen = new List<GateEvent>();
            var gate = new ClickGate { Capturing = true, CaptureArea = new RECT(1920, 0, 3200, 800), BypassProbe = () => false, Report = e => seen.Add(e) };
            Check(gate.Decide(Win32.Wm.LButtonDown, false, new POINT(2000, 300)), "nhấn trên bảng");
            gate.Decide(Win32.Wm.MouseMove, false, new POINT(1000, 300));
            Check(gate.Decide(Win32.Wm.LButtonUp, false, new POINT(1000, 300)), "buông ở màn hình kia vẫn là của bảng");
            Eq(GateKind.Move, seen[1].Kind, "đang giữ: vẫn báo di chuột ra ngoài để kết thúc nét");
            Eq(GateKind.Up, seen.Last().Kind, "báo buông");
            seen.Clear();
            gate.Decide(Win32.Wm.MouseMove, false, new POINT(1000, 310));
            Eq(0, seen.Count, "đã buông: di chuột ngoài bảng không báo nữa");
        });
        Run("hai màn hình: bảng ở màn hình bên trái (toạ độ âm)", () =>
        {
            var seen = new List<GateEvent>();
            var gate = new ClickGate { Capturing = true, CaptureArea = new RECT(-2560, -360, 0, 1080), BypassProbe = () => false, Report = e => seen.Add(e) };
            Check(gate.Decide(Win32.Wm.LButtonDown, false, new POINT(-1, -360)), "nhấn trên bảng (toạ độ âm)");
            Check(gate.Decide(Win32.Wm.LButtonUp, false, new POINT(-1, -360)), "buông");
            Check(!gate.Decide(Win32.Wm.LButtonDown, false, new POINT(0, 500)), "nhấn ở màn hình chính");
            Check(!gate.Decide(Win32.Wm.LButtonUp, false, new POINT(0, 500)), "buông");
            Eq(2, seen.Count, "chỉ cặp nhấn/buông trên bảng được báo");
        });
        Run("chưa đặt khung bảng (rỗng): chặn cả màn hình như trước", () =>
        {
            var gate = new ClickGate { Capturing = true, BypassProbe = () => false };
            Check(gate.CaptureArea.Width == 0, "mặc định rỗng");
            Check(gate.Decide(Win32.Wm.LButtonDown, false, new POINT(-3000, 5000)), "nhấn ở đâu cũng giữ");
            Check(gate.Decide(Win32.Wm.LButtonUp, false, new POINT(-3000, 5000)), "buông");
            Check(BoardScreen.Owns(new RECT(), 99999, -99999), "khung rỗng: của bảng");
            Check(BoardScreen.Owns(new RECT(0, 0, 1920, 1080), 1919, 1079), "góc dưới phải trong khung");
            Check(!BoardScreen.Owns(new RECT(0, 0, 1920, 1080), 1920, 500), "mép phải là của màn hình bên cạnh");
        });
        Run("bảng ở màn hình của thanh công cụ, không đi theo chuột", () =>
        {
            var main = new ScreenInfo { Bounds = new RECT(0, 0, 1920, 1080), Work = new RECT(0, 0, 1920, 1040), Scale = 1.5 };
            var proj = new ScreenInfo { Bounds = new RECT(1920, 0, 3200, 800), Work = new RECT(1920, 0, 3200, 800), Scale = 1 };
            Check(BoardScreen.Choose(true, proj, main).Bounds.SameAs(proj.Bounds), "chuột ở màn hình chính, thanh ở máy chiếu: bảng ở máy chiếu");
            Eq(1.0, BoardScreen.Choose(true, proj, main).Scale, "tỉ lệ DPI theo màn hình của thanh");
            Check(BoardScreen.Choose(true, main, proj).Bounds.SameAs(main.Bounds), "ngược lại");
            Check(BoardScreen.Choose(false, proj, main).Bounds.SameAs(main.Bounds), "thanh chưa có màn hình: theo chuột");
            Check(BoardScreen.Choose(true, new ScreenInfo(), main).Bounds.SameAs(main.Bounds), "màn hình của thanh rỗng: theo chuột");
        });
        Run("nhấn giả lập (phần mềm khác gửi) không bị giữ lại", () =>
        {
            var seen = new List<GateEvent>();
            var gate = new ClickGate { Capturing = true, BypassProbe = () => false, Report = e => seen.Add(e) };
            Check(!gate.Decide(Win32.Wm.LButtonDown, true, new POINT(500, 400)), "nhấn giả lập");
            Check(!gate.Decide(Win32.Wm.LButtonUp, true, new POINT(500, 400)), "buông giả lập");
            Eq(0, seen.Count, "không báo gì");
        });
        Run("lưới an toàn: Windows làm mất tin buông chuột → tự kết thúc sau chốc lát", () =>
        {
            var g = new HoldGuard();
            g.RawDown(0, 10.00); g.Pressed(0, 10.01);
            Check(!g.Stuck(0, 11), "còn giữ thật: không đụng tới");
            g.RawUp(0, 12.0);
            Check(!g.Stuck(0, 12.1), "cho bộ bắt chuột kịp báo trước");
            Check(g.Stuck(0, 12.0 + HoldGuard.Grace), "quá hạn: coi như đã buông");
            g.Released(0);
            Check(!g.Stuck(0, 20), "đã buông thì thôi");
        });
        Run("lưới an toàn: bấm rất nhanh (tin buông thô đến trước tin nhấn) vẫn đúng", () =>
        {
            var g = new HoldGuard();
            g.RawDown(0, 5.00); g.RawUp(0, 5.02); g.Pressed(0, 5.03);
            Check(!g.Stuck(0, 5.1), "chờ bộ bắt chuột");
            Check(g.Stuck(0, 5.4), "rồi mới tự buông");
        });
        Run("lưới an toàn: bút cảm ứng/màn chạm (không có tin thô) không bị cắt nét", () =>
        {
            var g = new HoldGuard();
            g.RawDown(0, 1.0); g.RawUp(0, 1.1);   // an old mouse click
            g.Pressed(0, 30.0);                  // a pen press: raw input says nothing
            Check(!g.Stuck(0, 60), "nét bút dài vẫn giữ");
            g.RawDown(1, 40); g.RawUp(1, 40.1);
            Check(!g.Stuck(0, 60), "nút phải không ảnh hưởng nút trái");
        });
        Console.WriteLine("\nLớp học: danh sách, gọi tên, chia nhóm, thi đua, đếm ngược");
        Run("nhập từng dòng: bỏ dòng trống, số thứ tự, khoảng trắng thừa", () =>
        {
            var n = ClassRoster.Clean(new[] { "Danh sách lớp 6A", "1. Nguyễn Văn An", "","  2)  Trần   Thị Bình ", "3 - Lê Chi", "15", "\tPhạm Dũng" });
            Eq("Nguyễn Văn An|Trần Thị Bình|Lê Chi|Phạm Dũng", string.Join("|", n), "danh sách");
        });
        Run("đọc tệp .txt (UTF-8 và bảng mã Windows cũ) và .csv có cột Họ và tên", () =>
        {
            string txt = Path.Combine(Tmp, "lop.txt");
            File.WriteAllText(txt, "An\r\nBình\r\n\r\nChi\r\n", new UTF8Encoding(true));
            Eq(3, ClassRoster.FromFile(txt).Count, "txt UTF-8");
            string csv = Path.Combine(Tmp, "lop.csv");
            File.WriteAllText(csv, "STT,Họ và tên,Ngày sinh\r\n1,\"Nguyễn Văn An\",01/02/2014\r\n2,Trần Thị Bình,03/04/2014\r\n", new UTF8Encoding(false));
            Eq("Nguyễn Văn An|Trần Thị Bình", string.Join("|", ClassRoster.FromFile(csv)), "csv");
        });
        Run("đọc tệp Excel .xlsx: cột Họ đệm + Tên ghép lại, bỏ STT và ngày sinh", () =>
        {
            string f = Path.Combine(Tmp, "lop.xlsx");
            WriteXlsx(f, new[] { "Danh sách lớp 6A", "STT", "Họ đệm", "Tên", "Ngày sinh", "Nguyễn Văn", "An", "Trần Thị", "Bình" },
                "<row r=\"1\"><c r=\"A1\" t=\"s\"><v>0</v></c></row>" +
                "<row r=\"3\"><c r=\"A3\" t=\"s\"><v>1</v></c><c r=\"B3\" t=\"s\"><v>2</v></c><c r=\"C3\" t=\"s\"><v>3</v></c><c r=\"D3\" t=\"s\"><v>4</v></c></row>" +
                "<row r=\"4\"><c r=\"A4\"><v>1</v></c><c r=\"B4\" t=\"s\"><v>5</v></c><c r=\"C4\" t=\"s\"><v>6</v></c><c r=\"D4\"><v>41640</v></c></row>" +
                "<row r=\"5\"><c r=\"A5\"><v>2</v></c><c r=\"B5\" t=\"s\"><v>7</v></c><c r=\"C5\" t=\"inlineStr\"><is><t>Bình</t></is></c></row>");
            Eq("Nguyễn Văn An|Trần Thị Bình", string.Join("|", ClassRoster.FromFile(f)), "xlsx");
        });
        Run("Excel không có tiêu đề: lấy cột nhiều chữ nhất; tệp hỏng/.xls báo lỗi rõ ràng", () =>
        {
            var rows = new List<string[]> { new[] { "1", "Hoa", "8.5" }, new[] { "2", "Minh", "9" }, new[] { "3", "Lan", "7" } };
            Eq("Hoa|Minh|Lan", string.Join("|", ClassRoster.FromRows(rows)), "không tiêu đề");
            string bad = Path.Combine(Tmp, "hong.xlsx");
            File.WriteAllText(bad, "không phải excel");
            Throws<InvalidDataException>(() => ClassRoster.FromFile(bad), "xlsx hỏng");
            string xls = Path.Combine(Tmp, "cu.xls");
            File.WriteAllText(xls, "x");
            Throws<InvalidDataException>(() => ClassRoster.FromFile(xls), ".xls");
        });
        Run("gọi tên: ai cũng được gọi một lần trước khi gọi lại", () =>
        {
            var p = new NamePicker(new[] { "An", "Bình", "Chi", "Dũng", "Em" }, new Random(3));
            var first = Enumerable.Range(0, 5).Select(i => p.Next()).ToList();
            Eq(5, first.Distinct().Count(), "vòng 1 không trùng");
            Eq(0, p.Left, "hết lượt");
            Check(p.Next() != null, "tự sang vòng mới");
            Eq(4, p.Left, "vòng 2 còn 4");
            Check(new NamePicker(new string[0]).Next() == null, "danh sách rỗng");
        });
        Run("gọi tên: khe dừng đúng ở người được gọi; dải tên chỉ gồm các bạn còn chờ, không lặp liền nhau", () =>
        {
            var names = new[] { "An", "Bình", "Chi", "Dũng", "Em", "Giang" };
            for (int seed = 0; seed < 40; seed++)
            {
                var p = new NamePicker(names, new Random(seed));
                var called = new List<string>();
                for (int turn = 0; turn < names.Length + 2; turn++)
                {
                    List<string> reel;
                    string who = p.Spin(18, out reel);
                    Eq(who, reel[reel.Count - 1], "ô cuối là người được gọi");
                    Eq(1, reel.Count(n => n == who), "người được gọi chỉ hiện một lần, ở cuối");
                    // (a new round, or the end of a round with under two waiting, may roll past anyone else)
                    Check(p.Left < 2 || p.Left == names.Length - 1 || reel.Take(reel.Count - 1).All(n => !called.Contains(n)), "không quay qua bạn đã được gọi trong vòng");
                    for (int i = 1; i < reel.Count; i++) Check(reel[i] != reel[i - 1], "không lặp liền nhau");
                    Eq(who, p.Called[p.Called.Count - 1], "ghi nhận đúng người");
                    called = p.Called.ToList();
                }
            }
            List<string> one;
            Eq("An", new NamePicker(new[] { "An" }).Spin(18, out one), "lớp một bạn");
            Eq(1, one.Count, "chỉ một ô");
            List<string> none;
            Check(new NamePicker(new string[0]).Spin(18, out none) == null && none.Count == 0, "danh sách rỗng");
        });
        Run("chia nhóm: đủ người, các nhóm chênh nhau tối đa 1", () =>
        {
            var names = Enumerable.Range(1, 23).Select(i => "HS" + i).ToList();
            var g = Grouping.IntoGroups(names, 4, new Random(1));
            Eq(4, g.Count, "4 nhóm");
            Eq(23, g.Sum(x => x.Count), "đủ 23 người");
            Check(g.Max(x => x.Count) - g.Min(x => x.Count) <= 1, "đều nhau");
            Eq(23, g.SelectMany(x => x).Distinct().Count(), "không ai bị lặp");
            var s = Grouping.BySize(names, 5, new Random(2));
            Eq(5, s.Count, "nhóm 5 người → 5 nhóm (4-5 người)");
            Eq(3, Grouping.IntoGroups(names.Take(3).ToList(), 10, new Random(1)).Count, "không có nhóm rỗng");
        });
        Run("thi đua: cộng trừ điểm, hoàn tác, đội dẫn đầu (hoà thì cùng dẫn)", () =>
        {
            var c = Contest.Numbered(3, "Tổ");
            Eq("Tổ 1|Tổ 2|Tổ 3", string.Join("|", c.Teams), "tên đội");
            Eq(0, c.Leaders().Count, "chưa ai có điểm");
            c.Add(0, 1); c.Add(1, 2); c.Add(0, 1);
            Eq("0,1", string.Join(",", c.Leaders()), "hoà 2 điểm");
            c.Add(2, -1);
            Eq(-1, c.Scores[2], "điểm âm");
            Eq(2, c.Undo(), "hoàn tác bước cuối");
            Eq(0, c.Scores[2], "trả lại điểm");
            c.ResetScores();
            Check(!c.CanUndo && c.Scores.All(x => x == 0), "làm lại từ đầu");
        });
        Console.WriteLine("\nLớp học: khung dọc ở mép màn hình (YC-031)");
        Func<int, string, List<ClassInfo>> fakeClasses = (n, prefix) => Enumerable.Range(0, n)
            .Select(i => new ClassInfo { Id = "l" + i, Name = prefix + (6 + i / 4) + (char)('A' + i % 4), Count = 30 + i }).ToList();
        Run("bấm hoạt động, dụng cụ, đổi lớp, lớp mới, sửa danh sách: khung vẫn mở; chỉ «« (và nút vàng) thu khung, ô thu hoặc nút vàng mở lại", () =>
        {
            foreach (var id in new[] { "class:picker", "class:groups", "class:contest", "class:timer", "class:ruler", "class:compass",
                PanelLayout.ClassPrefix + "l2", PanelLayout.NewClass, PanelLayout.EditList, PanelLayout.AllClasses, null })
            {
                Check(PanelLayout.OpenAfter(true, id), "vẫn mở sau " + id);
                Check(!PanelLayout.OpenAfter(false, id), "vẫn thu sau " + id);
            }
            Check(!PanelLayout.OpenAfter(true, PanelLayout.Collapse), "«« thu khung");
            Check(PanelLayout.OpenAfter(false, PanelLayout.Expand), "ô thu mở khung");
            Check(PanelLayout.OpenAfter(false, "more:class") && !PanelLayout.OpenAfter(true, "more:class"), "nút vàng (cả phần ⌄) bật/tắt khung");
            Check(PanelLayout.OpenAfter(false, "class") && !PanelLayout.OpenAfter(true, "class"), "nút vàng bật/tắt khung");

            // the real window, pressed through its own messages, with the app's rule for what stays open
            bool open = true;
            string current = "l0";
            var classes = fakeClasses(3, "");
            var lit = new HashSet<string>();
            var pressed = new List<string>();
            var panel = new ClassPanel { State = () => new PanelState { Classes = classes, CurrentId = current, Open = open, Lit = lit.Contains } };
            panel.Pressed = id =>
            {
                pressed.Add(id);
                open = PanelLayout.OpenAfter(open, id);   // what TeacherApp.OnPanel does
                if (id.StartsWith(PanelLayout.ClassPrefix)) current = id.Substring(PanelLayout.ClassPrefix.Length);
                if (id.StartsWith("class:")) lit.Add(id.Substring(6));   // the card opens
                panel.Rebuild();
            };
            Settings.Dir = Path.Combine(Tmp, "khung-bam"); Directory.CreateDirectory(Settings.Dir); Settings.Load();   // no remembered place of the panel
            var screen = new ScreenInfo { Bounds = new RECT(0, 0, 1920, 1080), Work = new RECT(0, 0, 1920, 1032), Scale = 1 };
            panel.Follow(screen, new Rectangle(240, 950, 1440, 72));
            panel.Rebuild();
            var glass = (GlassWindow)typeof(ClassPanel).GetField("glass", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(panel);
            Action<string> press = id =>
            {
                var box = panel.ScreenBoxOf(id);
                Check(!box.IsEmpty, "có nút " + id);
                var origin = (Point)typeof(ClassPanel).GetField("at", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(panel);
                int x = box.X - origin.X + box.Width / 2, y = box.Y - origin.Y + box.Height / 2;
                var lp = new IntPtr((y << 16) | (x & 0xFFFF));
                Win32.SendMessage(glass.Handle, Win32.Wm.LButtonDown, IntPtr.Zero, lp);
                Win32.SendMessage(glass.Handle, Win32.Wm.LButtonUp, IntPtr.Zero, lp);
            };
            try
            {
                press("class:picker");
                Eq("class:picker", pressed.LastOrDefault(), "bấm trúng Gọi tên");
                Check(open && !panel.ScreenBoxOf("class:groups").IsEmpty, "Gọi tên mở thẻ, khung vẫn mở: Chia nhóm bấm được ngay");
                press(PanelLayout.ClassPrefix + "l2");
                Eq("l2", current, "đổi sang lớp thứ ba");
                Check(open, "đổi lớp: khung vẫn mở");
                press("class:ruler");
                Check(open && lit.Contains("ruler") && lit.Contains("picker"), "thước kẻ ra, khung vẫn mở, Gọi tên vẫn sáng");
                press(PanelLayout.Collapse);
                Check(!open, "«« thu khung");
                Check(panel.ScreenBoxOf("class:picker").IsEmpty && !panel.ScreenBoxOf(PanelLayout.Expand).IsEmpty, "chỉ còn ô thu");
                press(PanelLayout.Expand);
                Check(open && !panel.ScreenBoxOf("class:picker").IsEmpty, "bấm ô thu: khung mở lại");
            }
            finally { glass.DestroyHandle(); Settings.Dir = null; Settings.Load(); }
        });
        Console.WriteLine("\nMenu khay mở lại nhiều lần vẫn bấm được (YC-035)");
        Run("mở menu lần hai cùng cỡ chữ: phông đang dùng không bị giải phóng, đo chữ và thêm mục không lỗi", () =>
        {
            using (var menu = new System.Windows.Forms.ContextMenuStrip())
            {
                Font current = null;
                for (int opening = 1; opening <= 3; opening++)
                {
                    foreach (System.Windows.Forms.ToolStripItem old in menu.Items.Cast<System.Windows.Forms.ToolStripItem>().ToList()) { menu.Items.Remove(old); old.Dispose(); }
                    current = MenuFont.Use(menu, current, Fonts.Get("ui", 14));
                    Check(ReferenceEquals(current, menu.Font), "hàm trả về đúng phông menu đang dùng (lần " + opening + ")");
                    try
                    {
                        System.Windows.Forms.TextRenderer.MeasureText("Bắt đầu dạy", menu.Font);
                        menu.Items.Add("Bắt đầu dạy");
                        menu.Items.Add("Cài đặt…");
                        menu.PerformLayout();
                    }
                    catch (ArgumentException e) { throw new Exception("lần mở " + opening + ": " + e.Message); }
                }
                // a bigger screen scale: a new font, and the one before is freed
                var before = current;
                current = MenuFont.Use(menu, current, Fonts.Get("ui", 21));
                Check(!ReferenceEquals(before, current) && ReferenceEquals(current, menu.Font), "cỡ mới: phông mới");
                Near(21, menu.Font.Size, 0.01, "cỡ chữ mới");
            }
        });
        Run("tấm bảng, khung, thanh nâng lên mỗi giây không che menu đang mở: menu được đưa lại lên trên", () =>
        {
            using (var menu = new System.Windows.Forms.ContextMenuStrip { Opacity = 0 })
            {
                var board = new GlassWindow(true);
                try
                {
                    menu.Items.Add("Lớp 6C");
                    menu.Show(new Point(0, 0));
                    System.Windows.Forms.Application.DoEvents();
                    board.Raise();   // what Restack does every second
                    Func<int> menuAboveBoard = () =>
                    {
                        int order = 0, m = -1, b = -1;
                        Win32.EnumWindows((h, d) => { if (h == menu.Handle) m = order; if (h == board.Handle) b = order; order++; return true; }, IntPtr.Zero);
                        return m >= 0 && b >= 0 ? (m < b ? 1 : 0) : -1;
                    };
                    Eq(0, menuAboveBoard(), "tấm bảng vừa nâng lên đè menu");
                    ShellZones.RaiseOurMenus();
                    Eq(1, menuAboveBoard(), "menu lại ở trên tấm bảng");
                    menu.Close();
                }
                finally { board.DestroyHandle(); }
            }
        });
        Console.WriteLine("\nLớp học: menu đổi lớp trên thẻ bấm được khi bảng đang bật (YC-026)");
        Func<System.Windows.Forms.Control, bool> inZones = w =>
        {
            System.Windows.Forms.Application.DoEvents();
            RECT r;
            Win32.GetWindowRect(w.Handle, out r);
            return r.Width > 0 && ShellZones.Scan().Any(z => z.SameAs(r));
        };
        Run("menu «Lớp của tôi · … tên» trên thẻ là chỗ bấm xuyên (bóng đổ hay không, mờ hay không), kể cả khi không thẻ nào che nó", () =>
        {
            foreach (double opacity in new[] { 0.0, 1.0 })
                using (var menu = new System.Windows.Forms.ContextMenuStrip { Opacity = opacity })
                {
                    menu.Items.Add("Lớp của tôi  ·  3 tên");
                    menu.Items.Add("Lớp mới…");
                    menu.Show(new Point(0, 0));
                    bool there = inZones(menu);
                    menu.Close();
                    Check(there, "vùng của menu có trong danh sách (độ mờ " + opacity + ")");
                }
        });
        Run("cửa sổ thường của app (thẻ, tấm bảng) không tự thành chỗ bấm xuyên: thẻ được tính riêng", () =>
        {
            using (var f = new System.Windows.Forms.Form { ShowInTaskbar = false, FormBorderStyle = System.Windows.Forms.FormBorderStyle.None, StartPosition = System.Windows.Forms.FormStartPosition.Manual, Location = new Point(-20000, -20000), Size = new Size(50, 50), Opacity = 0 })
            {
                f.Show();
                bool there = inZones(f);
                f.Close();
                Check(!there, "cửa sổ thường không có trong danh sách");
            }
        });
        Console.WriteLine("\nLớp học: danh sách theo từng lớp");
        Action<string, Action> inClassFolder = (name, body) =>
        {
            string folder = Path.Combine(Tmp, "lop-" + name);
            Directory.CreateDirectory(folder);
            Settings.Dir = folder;
            try { Settings.Load(); body(); }
            finally { Settings.Dir = null; Settings.Load(); }
        };
        Run("danh sách cũ thành lớp «Lớp của tôi», không mất tên, tệp cũ giữ lại làm bản sao", () => inClassFolder("chuyen", () =>
        {
            File.WriteAllLines(ClassRoster.SavedPath, new[] { "Nguyễn Văn An", "Trần Thị Bình", "Lê Chi" }, new UTF8Encoding(false));
            var all = ClassBook.List();
            Eq(1, all.Count, "một lớp");
            Eq("Lớp của tôi", all[0].Name, "tên lớp");
            Eq("Nguyễn Văn An|Trần Thị Bình|Lê Chi", string.Join("|", ClassRoster.Load()), "đủ tên");
            Eq("Lớp của tôi", ClassBook.CurrentName, "lớp đang dạy");
            Check(!File.Exists(ClassRoster.SavedPath), "tệp cũ không còn ở chỗ cũ (không chuyển lần hai)");
            Eq("Nguyễn Văn An", File.ReadAllLines(ClassBook.BackupPath, Encoding.UTF8)[0], "bản sao tệp cũ");
            Check(File.Exists(Path.Combine(ClassBook.Folder, all[0].Id + ".txt")), "tệp của lớp trong thư mục lop");
            Settings.Load();
            Eq(all[0].Id, Settings.CurrentClass, "nhớ lớp đang dạy trong caidat.ini");
        }));
        Run("máy mới: chưa có lớp; lưu tên lần đầu thì có «Lớp của tôi»", () => inClassFolder("moi", () =>
        {
            Eq(0, ClassBook.List().Count, "chưa có lớp");
            Eq(null, ClassBook.CurrentName, "chưa có lớp đang dạy");
            Eq(0, ClassRoster.Load().Count, "danh sách rỗng");
            ClassRoster.Save(new[] { "An", "Bình" });
            Eq("Lớp của tôi", ClassBook.CurrentName, "lớp đầu tiên");
            Eq(2, ClassRoster.Load().Count, "đã lưu");
        }));
        Run("mỗi lớp một tệp UTF-8: lưu rồi đọc lại tên có dấu, đổi lớp đổi danh sách", () => inClassFolder("hai-lop", () =>
        {
            var a = ClassBook.Create("6A");
            ClassBook.SaveNames(new[] { "1. Nguyễn Thị Ánh Tuyết", "Đặng Quốc Hưng", "Phạm Ngọc Ẩn" });
            var b = ClassBook.Create("7C");
            Eq("7C", ClassBook.CurrentName, "lớp mới thành lớp đang dạy");
            ClassBook.SaveNames(new[] { "Võ Thị Ơn", "Lương Thế Vinh" });
            Check(ClassBook.Switch(a.Id), "đổi lớp");
            Eq("Nguyễn Thị Ánh Tuyết|Đặng Quốc Hưng|Phạm Ngọc Ẩn", string.Join("|", ClassRoster.Load()), "tên lớp 6A");
            ClassBook.Switch(b.Id);
            Eq("Võ Thị Ơn|Lương Thế Vinh", string.Join("|", ClassRoster.Load()), "tên lớp 7C");
            var raw = File.ReadAllBytes(Path.Combine(ClassBook.Folder, a.Id + ".txt"));
            Check(raw[0] != 0xEF, "UTF-8 không BOM");
            Check(File.ReadAllText(Path.Combine(ClassBook.Folder, a.Id + ".txt"), Encoding.UTF8).Contains("Đặng Quốc Hưng"), "tên có dấu trong tệp");
            Check(!ClassBook.Switch("../caidat"), "không đổi sang lớp không có");
            Check(!ClassBook.Switch("khong-co"), "không đổi sang lớp không có (2)");
            Eq("7C", ClassBook.CurrentName, "giữ lớp đang dạy");
            Settings.Load();
            Eq("7C", ClassBook.CurrentName, "nhớ lớp qua lần mở app sau");
            ClassBook.Create("10A"); ClassBook.Create("6B");
            Eq("6A|6B|7C|10A", string.Join("|", ClassBook.List().Select(c => c.Name)), "xếp 6A, 6B, 7C, 10A");
        }));
        Run("tên lớp lạ thành tên tệp an toàn; trùng tên, tên rỗng, quá 30 lớp bị chặn", () => inClassFolder("ten-la", () =>
        {
            Eq("lop-6a-b", ClassBook.SafeId("Lớp 6A/B"), "dấu và /");
            Eq("lop", ClassBook.SafeId("../.."), "đường dẫn");
            Eq("lop", ClassBook.SafeId("***"), "kí tự cấm");
            Eq("lop-con", ClassBook.SafeId("CON"), "tên thiết bị Windows");
            Eq("lop-com1", ClassBook.SafeId("com1"), "COM1");
            Check(ClassBook.SafeId(new string('x', 200)).Length <= 32, "tên dài");
            Eq("6A chuyên Toán", ClassBook.CleanName("  6A \r\n chuyên\tToán "), "một dòng");
            foreach (var bad in new[] { "../../x", "CON", "6A:*?\"<>|", "Lớp\\6A", "..", "a\u0000b" })
            {
                var c = ClassBook.Create(bad);
                string file = Path.Combine(ClassBook.Folder, c.Id + ".txt");
                Check(File.Exists(file), "tệp nằm trong thư mục lop: " + bad);
                Eq(Path.GetFullPath(ClassBook.Folder), Path.GetDirectoryName(Path.GetFullPath(file)), "không ra ngoài thư mục: " + bad);
            }
            Throws<InvalidDataException>(() => ClassBook.Create("   "), "tên rỗng");
            Throws<InvalidDataException>(() => ClassBook.Create("con"), "trùng tên (không phân biệt hoa thường)");
            ClassBook.Create("Lớp 6a"); ClassBook.Create("Lop-6A ");   // different names, the same file name: both kept
            Eq(3, ClassBook.List().Count(c => c.Id.StartsWith("lop-6a")), "tên tệp trùng thì thêm số");
            while (ClassBook.List().Count < ClassBook.MaxClasses) ClassBook.Create("Lớp " + ClassBook.List().Count);
            Throws<InvalidDataException>(() => ClassBook.Create("Lớp thừa"), "tối đa 30 lớp");
            Eq(new string('x', 30), ClassBook.CleanName(new string('x', 99)), "tên lớp tối đa 30 kí tự");
        }));
        Run("gọi tên theo lớp: đổi lớp rồi quay lại vẫn không gọi trùng trong buổi", () => inClassFolder("goi-ten", () =>
        {
            var a = ClassBook.Create("6A"); ClassBook.SaveNames(new[] { "An", "Bình", "Chi" });
            var b = ClassBook.Create("6B"); ClassBook.SaveNames(new[] { "Dũng", "Em" });
            ClassBook.Switch(a.Id);
            string first = ClassBook.Picker().Next();
            Check(new[] { "An", "Bình", "Chi" }.Contains(first), "gọi bạn lớp 6A");
            ClassBook.Switch(b.Id);
            Eq(2, ClassBook.Picker().Count, "lớp 6B có 2 bạn");
            Check(new[] { "Dũng", "Em" }.Contains(ClassBook.Picker().Next()), "gọi bạn lớp 6B");
            ClassBook.Switch(a.Id);
            var p = ClassBook.Picker();
            Eq(2, p.Left, "6A còn 2 bạn chưa gọi");
            Check(!new[] { p.Next(), p.Next() }.Contains(first), "không gọi lại bạn đã gọi");
            ClassBook.SaveNames(new[] { "An", "Bình", "Chi", "Giang" });
            Eq(4, ClassBook.Picker().Left, "danh sách mới thì gọi lại từ đầu");
        }));
        Run("chia nhóm theo lớp: nhớ nhóm lần trước, danh sách mới thì bỏ nhóm cũ", () => inClassFolder("nhom", () =>
        {
            var a = ClassBook.Create("6A");
            var names = new[] { "Nguyễn An", "Trần Bình", "Lê Chi", "Phạm Dũng", "Võ Em", "Lê Chi" };   // two pupils share a name
            ClassBook.SaveNames(names);
            var g = Grouping.IntoGroups(ClassRoster.Load(), 3, new Random(5));
            ClassBook.SaveGroups(g);
            var b = ClassBook.Create("6B"); ClassBook.SaveNames(new[] { "Hoa", "Minh" });
            Eq(0, ClassBook.Groups().Count, "lớp 6B chưa chia nhóm");
            ClassBook.Switch(a.Id);
            var back = ClassBook.Groups();
            Eq(string.Join(";", g.Select(x => string.Join(",", x))), string.Join(";", back.Select(x => string.Join(",", x))), "đúng nhóm cũ");
            Eq(6, back.Sum(x => x.Count), "đủ 6 bạn (kể cả hai bạn trùng tên)");
            ClassBook.SaveNames(names);
            Eq(3, ClassBook.Groups().Count, "lưu lại danh sách y hệt: giữ nhóm");
            ClassBook.SaveNames(names.Take(5).ToList());
            Eq(0, ClassBook.Groups().Count, "danh sách đổi: bỏ nhóm cũ");
        }));
        Run("thi đua theo lớp: giữ điểm từng lớp tới khi Làm mới", () => inClassFolder("thi-dua", () =>
        {
            var a = ClassBook.Create("6A");
            Eq(null, ClassBook.LoadContest(), "chưa có bảng điểm");
            var c = new Contest(new[] { "Nhóm 1", "Nhóm 2", "Nhóm | 3" });
            c.Add(0, 3); c.Add(2, -1);
            ClassBook.SaveContest(c);
            var b = ClassBook.Create("6B");
            Eq(null, ClassBook.LoadContest(), "lớp 6B bảng riêng");
            var d = Contest.Numbered(2, "Tổ"); d.Add(1, 7);
            ClassBook.SaveContest(d);
            ClassBook.Switch(a.Id);
            Settings.Load();
            var back = ClassBook.LoadContest();
            Eq("Nhóm 1|Nhóm 2|Nhóm | 3", string.Join("|", back.Teams), "tên đội");
            Eq("3,0,-1", string.Join(",", back.Scores), "điểm 6A");
            ClassBook.Switch(b.Id);
            Eq("0,7", string.Join(",", ClassBook.LoadContest().Scores), "điểm 6B");
            var e = ClassBook.LoadContest(); e.ResetScores(); ClassBook.SaveContest(e);
            Eq("0,0", string.Join(",", ClassBook.LoadContest().Scores), "Làm mới về 0");
            ClassBook.SaveNames(new[] { "Hoa" });
            Eq(2, ClassBook.LoadContest().Teams.Count, "sửa danh sách không mất bảng điểm");
        }));
        Run("thi đua: đổi sang 6C rồi về lớp cũ vẫn «Hoàn tác» được điểm vừa cộng (YC-028)", () => inClassFolder("thi-dua-hoan-tac", () =>
        {
            var a = ClassBook.Create("Lớp của tôi");
            var c = new Contest(new[] { "Tổ 1", "Tổ 2" });
            c.Add(0, 1); c.Add(1, 2);
            ClassBook.SaveContest(c);
            var six = ClassBook.Create("6C");
            Eq(null, ClassBook.LoadContest(), "6C bảng riêng");
            ClassBook.Switch(a.Id);
            var back = ClassBook.LoadContest();
            Eq("1,2", string.Join(",", back.Scores), "điểm lớp cũ còn nguyên");
            Check(back.CanUndo, "còn hoàn tác được");
            Eq(1, back.Undo(), "hoàn tác điểm cộng sau cùng (Tổ 2)");
            Eq("1,0", string.Join(",", back.Scores), "sau hoàn tác");
            ClassBook.SaveContest(back);
            ClassBook.Switch(six.Id); ClassBook.Switch(a.Id);
            Eq("1,0", string.Join(",", ClassBook.LoadContest().Scores), "bảng đã hoàn tác được nhớ");
            // the file changed outside (another copy, a restore): the file wins, without the old history
            var other = new Contest(new[] { "Tổ 1", "Tổ 2" }, new[] { 5, 5 });
            ClassBook.SaveContest(other);
            ClassBook.Switch(six.Id); ClassBook.Switch(a.Id);
            Eq("5,5", string.Join(",", ClassBook.LoadContest().Scores), "theo tệp khi tệp khác");
        }));
        Run("Gọi tên: đổi sang lớp khác rồi về, thẻ vẫn hiện tên vừa gọi của lớp đó (YC-029)", () => inClassFolder("goi-ten-giu", () =>
        {
            var a = ClassBook.Create("Lớp của tôi");
            ClassBook.SaveNames(new[] { "An", "Bình", "Chi", "Dũng" });
            var b = ClassBook.Create("6C");
            ClassBook.SaveNames(new[] { "Hoa", "Lan" });
            ClassBook.Switch(a.Id);
            var hidden = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            var type = typeof(ClassBook).Assembly.GetType("PhanTrang.PickerCard", true);
            Func<bool> noEdit = () => false;
            using (var card = (System.Windows.Forms.Form)Activator.CreateInstance(type, hidden, null, new object[] { 1.0, new Sounds(), noEdit }, null))
            {
                var nameField = type.GetField("name", hidden);
                Eq(null, nameField.GetValue(card), "chưa gọi ai");
                type.GetMethod("Pressed", hidden).Invoke(card, new object[] { "spin" });
                var called = (string)nameField.GetValue(card);
                Check(called != null, "đã gọi một bạn");
                ClassBook.Switch(b.Id);
                Eq(null, nameField.GetValue(card), "6C chưa gọi ai");
                ClassBook.Switch(a.Id);
                Eq(called, nameField.GetValue(card), "về lớp cũ: vẫn hiện bạn vừa gọi");
                type.GetMethod("Pressed", hidden).Invoke(card, new object[] { "again" });
                Eq(null, nameField.GetValue(card), "«Gọi lại» xoá tên");
                card.Close();
            }
        }));
        Run("«Lớp mới…» ở menu đổi lớp (thanh, thẻ) mở qua lối tạm dừng bảng; hộp tên thuộc cửa sổ đó (YC-029)", () => inClassFolder("lop-moi-hop", () =>
        {
            var type = typeof(ClassBook).Assembly.GetType("PhanTrang.ClassSwitcher", true);
            var guardField = type.GetField("OverBoard", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            Check(guardField != null, "có lối tạm dừng bảng");
            if (guardField == null) return;
            int paused = 0;
            System.Windows.Forms.IWin32Window dialogOwner = null;
            using (var pauseOwner = new System.Windows.Forms.Form { ShowInTaskbar = false, Opacity = 0, StartPosition = System.Windows.Forms.FormStartPosition.Manual, Location = new Point(-20000, -20000) })
            {
                pauseOwner.Show();
                Func<Func<System.Windows.Forms.IWin32Window, ClassInfo>, ClassInfo> guard = show => { paused++; return show(pauseOwner); };
                guardField.SetValue(null, guard);
                var closer = new System.Windows.Forms.Timer { Interval = 200 };
                closer.Tick += (s, e) =>
                {
                    foreach (var f in System.Windows.Forms.Application.OpenForms.Cast<System.Windows.Forms.Form>().ToList())
                        if (f.GetType().Name == "NameDialog") { dialogOwner = f.Owner; f.Close(); }
                };
                closer.Start();
                try
                {
                    using (var hiddenOwner = new System.Windows.Forms.Form())
                    {
                        var made = hiddenOwner.Handle;
                        Func<bool> noEdit = () => false;
                        var menu = (System.Windows.Forms.ContextMenuStrip)type.GetMethod("Menu").Invoke(null, new object[] { hiddenOwner, 1f, noEdit });
                        var add = menu.Items.Cast<System.Windows.Forms.ToolStripItem>().First(i => i.Text == "Lớp mới…");
                        add.PerformClick();
                        menu.Dispose();
                    }
                }
                finally { closer.Stop(); closer.Dispose(); guardField.SetValue(null, null); }
                Eq(1, paused, "bảng tạm dừng một lần");
                Check(dialogOwner == pauseOwner, "hộp tên thuộc cửa sổ của lối tạm dừng");
                Eq(0, ClassBook.List().Count, "huỷ thì không thêm lớp");
            }
        }));
        Run("đổi tên, xoá lớp: xoá lớp đang dạy thì sang lớp còn lại", () => inClassFolder("xoa", () =>
        {
            var a = ClassBook.Create("6A"); ClassBook.SaveNames(new[] { "An" });
            var b = ClassBook.Create("6B"); ClassBook.SaveNames(new[] { "Bình" });
            int changes = 0; Action count = () => changes++;
            ClassBook.Changed += count;
            try
            {
                ClassBook.Rename(b.Id, "6B chuyên");
                Eq("6B chuyên", ClassBook.CurrentName, "tên mới");
                Eq("Bình", ClassRoster.Load()[0], "đổi tên giữ danh sách");
                Throws<InvalidDataException>(() => ClassBook.Rename(b.Id, "6a"), "không đổi trùng tên lớp khác");
                ClassBook.Rename(b.Id, "6B CHUYÊN");   // its own name in other letters is fine
                ClassBook.Delete(b.Id);
                Check(!File.Exists(Path.Combine(ClassBook.Folder, b.Id + ".txt")), "tệp lớp bị xoá");
                Eq("6A", ClassBook.CurrentName, "sang lớp còn lại");
                Eq("An", ClassRoster.Load()[0], "danh sách lớp còn lại");
                ClassBook.Delete(a.Id);
                Eq(null, ClassBook.CurrentName, "hết lớp");
                Eq(0, ClassRoster.Load().Count, "danh sách rỗng");
                ClassBook.Delete("../caidat");
                Check(File.Exists(Path.Combine(Settings.Dir, "caidat.ini")), "không xoá tệp ngoài thư mục lop");
                Check(changes >= 4, "báo cho các thẻ đang mở (" + changes + ")");
            }
            finally { ClassBook.Changed -= count; }
        }));
        Run("tệp lớp hỏng hay bị sửa tay: nhóm sai thì bỏ, dòng lạ thì bỏ qua", () =>
        {
            var d = ClassData.Parse(new[] { "#lop=6A", "#nhom=0,1", "#nhom=1,2", "#doi=x|Tổ 1", "#doi=4|Tổ 2", "#la=1", "An", "Bình", "Chi" });
            Eq("6A", d.Name, "tên lớp");
            Eq(3, d.Names.Count, "tên học sinh");
            Eq(0, d.Groups.Count, "một bạn hai nhóm: bỏ nhóm");
            Eq(0, d.Teams.Count, "một đội không thành bảng điểm");
            var e = ClassData.Parse(new[] { "#nhom=0,9", "An", "#doi=99999|A", "#doi=-3|B" });
            Eq(0, e.Groups.Count, "nhóm trỏ ra ngoài danh sách");
            Eq("9999,-3", string.Join(",", e.Scores), "điểm trong giới hạn");
            Eq(0, ClassData.Parse(new[] { "#lop=x", "#An" }).Names.Count, "dòng # không thành tên");
            string json = Usage.Payload("id", "1", "store", "10", new Dictionary<string, int> { { "class.add", 1 }, { "class.switch", 1 }, { "class.rename", 1 }, { "class.delete", 1 }, { "class.import", 1 } });
            foreach (var key in new[] { "class.add", "class.switch", "class.rename", "class.delete", "class.import" }) Check(json.Contains("\"" + key + "\":1"), key + " qua được bộ lọc");
        });
        Run("đếm ngược: tạm dừng, chạy tiếp, thêm giờ, hết giờ", () =>
        {
            var t = new Countdown(60);
            t.Start(100);
            Near(50, t.Remaining(110), 1e-9, "sau 10 giây");
            t.Pause(110);
            Near(50, t.Remaining(500), 1e-9, "dừng thì không trôi");
            t.Start(500);
            t.AddTime(30, 505);
            Near(75, t.Remaining(505), 1e-9, "thêm 30 giây");
            Check(t.Ended(600), "hết giờ");
            Eq("01:15", Countdown.Format(74.2), "hiển thị làm tròn lên");
            Eq("00:00", Countdown.Format(-3), "không âm");
            t.Reset();
            Check(!t.Running, "đặt lại");
        });
        Run("vẽ sát mép thước kẻ: nét chạy thẳng theo mép, kể cả khi thước xoay", () =>
        {
            var ruler = new GeoTool("ruler", new PointF(100, 100), 50);
            var p = new PointF(500, 140);
            Check(ruler.Snap(new PointF(300, 90), ref p, 26), "bắt đầu cách mép 10px");
            Near(90, p.Y, 0.01, "đi song song mép trên");
            Near(500, p.X, 0.01, "giữ vị trí dọc theo mép");
            var far = new PointF(500, 140);
            Check(!ruler.Snap(new PointF(300, 30), ref far, 26), "xa mép: vẽ tự do");
            ruler.Angle = 30;
            var q = new PointF(400, 400);
            var start = new PointF(100 + 200 * (float)Math.Cos(Math.PI / 6), 100 + 200 * (float)Math.Sin(Math.PI / 6));
            Check(ruler.Snap(start, ref q, 26), "thước xoay 30°");
            Near(30, Math.Atan2(q.Y - start.Y, q.X - start.X) * 180 / Math.PI, 0.01, "nét theo góc 30°");
            ruler.Dispose();
        });
        Run("ê-ke: vẽ dọc cạnh góc vuông và cạnh huyền", () =>
        {
            var sq = new GeoTool("set45", new PointF(0, 0), 50);   // legs along +x and up (-y), 500 px
            var p = new PointF(-5, -300);
            Check(sq.Snap(new PointF(-8, -100), ref p, 26), "cạnh đứng");
            Near(-8, p.X, 0.01, "thẳng đứng");
            var h = new PointF(400, -400);
            Check(sq.Snap(new PointF(255, -255), ref h, 26), "cạnh huyền");
            Near(0, h.X + h.Y, 0.01, "chéo 45°");
            sq.Dispose();
        });
        Console.WriteLine("\nSố liệu sử dụng ẩn danh");
        Run("gói tin chỉ có mã máy, phiên bản, kênh, Windows và số đếm", () =>
        {
            var n = new Dictionary<string, int> { { "tool.draw", 5 }, { "start", 1 }, { "export.pdf", 2 } };
            string json = Usage.Payload("0123456789abcdef0123456789abcdef", "1.3.0", "tai-ve", "10.0.26200.0", n);
            Eq("{\"id\":\"0123456789abcdef0123456789abcdef\",\"v\":\"1.3.0\",\"ch\":\"tai-ve\",\"os\":\"10.0.26200.0\",\"n\":{\"export.pdf\":2,\"start\":1,\"tool.draw\":5}}", json, "json");
            var parsed = new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>;
            Eq(5, parsed.Count, "đúng 5 trường");
        });
        Run("gói tin không mang được chữ tự do (tên, đường dẫn, dấu ngoặc kép)", () =>
        {
            var n = new Dictionary<string, int> { { "Nguyễn Văn An", 1 }, { "C:\\Users\\cô giáo\\bai.pdf", 1 }, { "x\",\"y", 1 }, { "tool.type", 0 }, { "class.picker", 3 } };
            string json = Usage.Payload("ab\"cd", "1.3\"}", "tai-ve", "10.0", n);
            Eq("{\"id\":\"abcd\",\"v\":\"1.3\",\"ch\":\"tai-ve\",\"os\":\"10.0\",\"n\":{\"class.picker\":3}}", json, "lọc sạch");
            Check(new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(json) != null, "vẫn là JSON hợp lệ");
        });
        Run("gói tin giới hạn số mục và số đếm", () =>
        {
            var n = Enumerable.Range(0, 100).ToDictionary(i => "k" + i, i => 999999999);
            string json = Usage.Payload("id", "1", "store", "10", n);
            Eq(Usage.MaxKeys, System.Text.RegularExpressions.Regex.Matches(json, "\"k\\d+\"").Count, "tối đa 60 mục");
            Check(!json.Contains("999999999") && json.Contains(":" + Usage.MaxCount), "số đếm bị chặn trên");
        });
        Run("đường thẳng giữ Shift: nấc 45°, hình vuông/tròn đều", () =>
        {
            var p = ShapeMark.Constrain("line", new PointF(0, 0), new PointF(100, 90));
            Near(p.X, p.Y, 0.01, "45°");
            var q = ShapeMark.Constrain("rect", new PointF(0, 0), new PointF(-40, 100));
            Near(-100, q.X, 0.01, "x"); Near(100, q.Y, 0.01, "y");
        });

        Console.WriteLine("\nThanh công cụ gọn");
        Func<bool, string, BarState> bar = (onBoard, tool) => new BarState
        {
            Tool = tool, OnBoard = onBoard, Board = onBoard ? "green" : "none", BoardLabel = onBoard ? "Bảng xanh" : "Bảng",
            PageLabel = "1 / 2", OnFirst = true, OnLast = false, Stamps = Catalog.Stamps.Select(s => s[0]).ToList(),
        };
        Func<List<ToolButton>, List<string>> buttonIds = row => row.Where(b => !b.Divider).Select(b => b.Id).ToList();
        Func<List<ToolButton>, int> counted = row => buttonIds(row).Count(id => id != "prev" && id != "page" && id != "next");
        Run("chế độ Viết: 12 nút trên bảng (không tính lật trang), ngoài bảng không hơn", () =>
        {
            var on = BarLayout.Bar(bar(true, "draw"));
            Eq("mode:mouse mode:point mode:write tool:type tool:draw tool:eraser color undo board prev page next class extra exit",
                string.Join(" ", buttonIds(on)), "các nút");
            Eq(12, counted(on), "trên bảng");
            Check(counted(BarLayout.Bar(bar(false, "type"))) <= 12, "ngoài bảng ≤ 12");
            Check(counted(BarLayout.Bar(bar(true, "mouse"))) <= 12, "chế độ Chuột ≤ 12");
        });
        Run("mọi nút của thanh đầy đủ vẫn tới được (qua ⌄ Vẽ tay hoặc «Thêm»)", () =>
        {
            foreach (bool onBoard in new[] { true, false })
            {
                var s = bar(onBoard, "draw");
                var reach = new HashSet<string>(buttonIds(BarLayout.Bar(s)));
                string count;
                foreach (var b in BarLayout.More(s).Where(b => !b.Divider)) reach.Add(BarLayout.Unwrap(b.Id, out count));
                foreach (var b in BarLayout.PenChoices(s)) reach.Add("tool:" + b.Id.Substring(4));
                reach.Add(BarLayout.GripPress(BarLayout.Bar(s)));   // Thu gọn: double-click the grip
                s.Full = true;
                var full = buttonIds(BarLayout.Bar(s));
                Check(full.Contains("tool:vanish") && full.Contains("class") && full.Contains("redo"), "thanh đầy đủ còn đủ nút");
                Eq(onBoard, full.Contains("tool:image"), "Ảnh chỉ trên bảng");
                foreach (var id in full) Check(reach.Contains(id), (onBoard ? "trên bảng" : "ngoài bảng") + " thiếu đường tới " + id);
            }
        });
        Run("nút Vẽ tay hiện kiểu nét đang dùng, hoặc kiểu dùng gần nhất", () =>
        {
            var pen = BarLayout.Bar(bar(true, "vanish")).First(b => b.Id != null && b.Id.StartsWith("tool:") && b.Split);
            Eq("tool:vanish", pen.Id, "id"); Eq("Vẽ tạm", pen.Label, "nhãn"); Eq("vanish", pen.Icon, "icon"); Check(pen.On, "đang chọn");
            var s = bar(true, "mouse"); s.Pen = "hl";
            pen = BarLayout.Bar(s).First(b => b.Id != null && b.Id.StartsWith("tool:") && b.Split);
            Eq("tool:hl", pen.Id, "nhớ Dạ quang"); Check(!pen.On, "không sáng khi đang ở Chuột");
            Eq("Bút Dạ quang Vẽ tạm", string.Join(" ", BarLayout.PenChoices(s).Select(b => b.Label)), "lựa chọn ⌄");
        });
        Run("«Thêm» sáng khi đang dùng Hình/Ảnh; Chấm bài hiện tab khi đang chấm", () =>
        {
            Check(BarLayout.Bar(bar(true, "shape")).First(b => b.Id == "extra").On, "Hình");
            Check(!BarLayout.Bar(bar(true, "draw")).First(b => b.Id == "extra").On, "Vẽ tay");
            Check(!buttonIds(BarLayout.Bar(bar(true, "draw"))).Contains("mode:grade"), "không chấm: không có tab");
            var grade = BarLayout.Bar(bar(true, "stamp"));
            Check(grade.Any(b => b.Id == "mode:grade" && b.On), "đang chấm: tab sáng");
            Check(grade.Any(b => b.Id != null && b.Id.StartsWith("stamp:")), "hàng dấu");
        });
        Run("bấm từ «Thêm»: đổi về nút thường và đếm more.<tên> hợp lệ", () =>
        {
            string count;
            Eq("tool:shape", BarLayout.Unwrap("x:tool:shape", out count), "Hình"); Eq("more.shape", count, "khoá");
            Eq("more:class", BarLayout.Unwrap("more:x:class", out count), "⌄ Lớp học"); Eq("more.class", count, "khoá");
            Eq("mode:grade", BarLayout.Unwrap("x:mode:grade", out count), "Chấm bài"); Eq("more.grade", count, "khoá");
            Eq("tool:draw", BarLayout.Unwrap("tool:draw", out count), "nút thường"); Eq(null, count, "không đếm");
            Eq("more:color", BarLayout.Unwrap("more:color", out count), "⌄ Màu"); Eq(null, count, "không đếm");
            var keys = BarLayout.More(bar(true, "draw")).Where(b => !b.Divider).Select(b => { string k; BarLayout.Unwrap(b.Id, out k); return k; }).ToList();
            Eq("more.grade more.shape more.image more.redo more.clear more.update", string.Join(" ", keys), "các khoá");
            string json = Usage.Payload("id", "1", "store", "10", keys.ToDictionary(k => k, k => 1));
            foreach (var k in keys) Check(json.Contains("\"" + k + "\":1"), k + " qua được bộ lọc khoá");
        });
        Run("hàng lựa chọn không có nút riêng mở phía trên nút cha có trên thanh", () =>
        {
            var main = buttonIds(BarLayout.Bar(bar(true, "draw")));
            foreach (var id in new[] { "tool:shape", "tool:image" })
                Check(main.Contains(BarLayout.ParentOf(id)), id + " → " + BarLayout.ParentOf(id));
            Eq(null, BarLayout.ParentOf("color"), "Màu có nút riêng");
        });
        Run("Cài đặt «Thanh công cụ»: Gọn mặc định (máy mới và tệp cài đặt cũ), Đầy đủ lưu lại được", () =>
        {
            string folder = Path.Combine(Tmp, "caidat-thanh"), ini = Path.Combine(folder, "caidat.ini");
            Directory.CreateDirectory(folder);
            Settings.Dir = folder;
            try
            {
                Settings.Load();
                Eq("compact", Settings.ToolbarLayout, "máy mới, chưa có tệp");

                // a caidat.ini written by a version without this setting
                File.WriteAllLines(ini, new[] { "toolbarLabels=0", "toolbarSize=l", "welcomeShown=1", "tool=draw" }, Encoding.UTF8);
                Settings.Load();
                Eq("compact", Settings.ToolbarLayout, "người cũ cập nhật");
                Eq("l", Settings.ToolbarSize, "cài đặt cũ còn nguyên");

                Settings.ToolbarLayout = "full";
                Check(File.ReadAllLines(ini).Contains("toolbarLayout=full"), "ghi vào caidat.ini");
                Settings.Load();
                Eq("full", Settings.ToolbarLayout, "đọc lại Đầy đủ");
                Eq("l", Settings.ToolbarSize, "không mất cài đặt khác");
                Settings.ToolbarLayout = "compact";
                Settings.Load();
                Eq("compact", Settings.ToolbarLayout, "đọc lại Gọn");

                File.WriteAllLines(ini, new[] { "toolbarLayout=dayDu" }, Encoding.UTF8);
                Settings.Load();
                Eq("compact", Settings.ToolbarLayout, "giá trị lạ về Gọn");

                string json = Usage.Payload("id", "1", "store", "10", new Dictionary<string, int> { { "bar.full", 1 }, { "bar.compact", 1 } });
                Check(json.Contains("\"bar.full\":1") && json.Contains("\"bar.compact\":1"), "khoá đếm bar.* qua được bộ lọc");
            }
            finally { Settings.Dir = null; Settings.Load(); }
        });
        Run("thanh vừa một hàng ở màn 1280 px (100 %), cả hàng «Thêm»", () =>
        {
            var s = bar(true, "vanish"); s.PageLabel = "12 / 12";
            s.BoardLabel = Catalog.Boards.Select(b => b[1]).OrderByDescending(l => l.Length).First();
            int room = 1280 - 24;
            int w = Toolbar.NaturalWidth(BarLayout.Bar(s), true);
            Check(w <= room, "thanh chính " + w + " px > " + room);
            Check(Toolbar.NaturalWidth(BarLayout.Bar(s), false) <= w, "không nhãn thì hẹp hơn");
            Check(Toolbar.NaturalWidth(BarLayout.More(s), true) <= room, "hàng «Thêm»");
            s.Full = true;
            Check(Toolbar.NaturalWidth(BarLayout.Bar(s), true) > w, "thanh gọn hẹp hơn thanh đầy đủ");
        });

        Console.WriteLine("\nLớp học trên thanh (YC-018)");
        Run("thanh Gọn: 12 nút có «Lớp học» vàng ngay trước «Thêm», không còn «Thu gọn»; «Thêm» không có Lớp học", () =>
        {
            foreach (var tool in new[] { "draw", "type", "mouse", "pointer", "stamp" })
                foreach (bool onBoard in new[] { true, false })
                {
                    var row = BarLayout.Bar(bar(onBoard, tool));
                    var ids = buttonIds(row);
                    string where = tool + (onBoard ? " trên bảng" : " ngoài bảng");
                    Check(!ids.Contains("collapse"), where + ": không có Thu gọn");
                    Eq(1, ids.Count(id => id == "class"), where + ": một nút Lớp học");
                    Check(row.First(b => b.Id == "class").Accent, where + ": nút vàng");
                    Eq(ids.IndexOf("class") + 1, ids.IndexOf("extra"), where + ": ngay trước Thêm");
                }
            Eq(12, counted(BarLayout.Bar(bar(true, "draw"))), "12 nút (không tính lật trang)");
            foreach (bool onBoard in new[] { true, false })
                Check(!BarLayout.More(bar(onBoard, "draw")).Any(b => b.Id != null && b.Id.Contains("class")), "«Thêm» không có Lớp học");
        });
        Run("nhãn «Lớp học» theo lớp đang dạy; nút vàng sáng khi khung Lớp học mở, chữ gợi ý theo khung (YC-031)", () =>
        {
            Eq("Lớp học", BarLayout.ClassLabel(null), "chưa có lớp");
            Eq("Lớp học", BarLayout.ClassLabel("  "), "tên trống");
            Eq("Lớp 6A", BarLayout.ClassLabel("6A"), "6A");
            Eq("Lớp của tôi", BarLayout.ClassLabel("Lớp của tôi"), "tên đã có chữ Lớp");
            Eq("lớp 7B", BarLayout.ClassLabel(" lớp 7B "), "chữ thường, bỏ cách");
            var s = bar(true, "draw");
            Eq("Lớp học", BarLayout.Bar(s).First(b => b.Id == "class").Label, "thanh: chưa có lớp");
            s.ClassName = "6C";
            var chip = BarLayout.Bar(s).First(b => b.Id == "class");
            Eq("Lớp 6C", chip.Label, "thanh: Lớp 6C");
            Check(!chip.On && chip.Tip.Contains("Mở khung Lớp học"), "khung thu: nút không sáng, gợi ý mở khung");
            s.PanelOpen = true;
            chip = BarLayout.Bar(s).First(b => b.Id == "class");
            Check(chip.On && chip.Tip.Contains("Thu khung Lớp học"), "khung mở: nút sáng, gợi ý thu khung");
            Check(chip.Split && chip.OpensMenu, "vẫn tách ⌄ như «Bảng»: cả nút một lần bấm");
            s.Full = true;
            var full = BarLayout.Bar(s).First(b => b.Id == "class");
            Check(full.Accent && full.Label == "Lớp 6C" && full.On, "thanh Đầy đủ: cùng nút vàng, cùng tên lớp, cùng sáng");
            s.Full = false;
            Check(Toolbar.NaturalWidth(BarLayout.Bar(s), true) <= 1280 - 24, "thanh Gọn có Lớp 6C vừa 1280 px");
        });
        Run("khung Lớp học: tiêu đề và ««, Đang dạy (lớp đang dạy được đánh dấu), Lớp mới, Sửa danh sách, 4 hoạt động 2×2, 5 dụng cụ; điểm ảnh nguyên ở mọi cỡ", () =>
        {
            foreach (double k in new[] { 0.8, 1.0, 1.25, 1.5, 1.875 })
            {
                string at = " k=" + k;
                var st = new PanelState { Classes = fakeClasses(3, ""), CurrentId = "l2", Open = true, Lit = id => id == "contest" || id == "set30" };
                Size size;
                var items = PanelLayout.Arrange(st, k, out size);
                Eq(PanelLayout.Width(k), size.Width, "rộng" + at);
                Check(size.Height < 1032 * k * 0.75, "không cao quá 3/4 màn" + at + ": " + size.Height);
                var whole = new Rectangle(Point.Empty, size);
                foreach (var it in items) Check(whole.Contains(it.Box), it.Kind + " " + it.Id + " trong khung" + at);
                var press = items.Where(i => i.Id != null).ToList();
                for (int a = 0; a < press.Count; a++)
                    for (int b = a + 1; b < press.Count; b++)
                        Check(!press[a].Box.IntersectsWith(press[b].Box), press[a].Id + " không chồng " + press[b].Id + at);
                Eq("ĐANG DẠY HOẠT ĐỘNG DỤNG CỤ", string.Join(" ", items.Where(i => i.Kind == "section").Select(i => i.Label)), "các mục" + at);
                Eq("Lớp học", items.First(i => i.Kind == "title").Label, "tiêu đề" + at);
                var title = items.First(i => i.Kind == "title").Box;
                Check(title.Contains(items.First(i => i.Id == PanelLayout.Collapse).Box), "«« trên tiêu đề" + at);
                var rows = items.Where(i => i.Kind == "class").ToList();
                Eq("6A 6B 6C", string.Join(" ", rows.Select(i => i.Label)), "các lớp" + at);
                Eq("32 tên", rows[2].Note, "sĩ số" + at);
                Check(rows[2].On && !rows[0].On && !rows[1].On, "lớp đang dạy được đánh dấu" + at);
                Check(rows.Last().Box.Bottom <= items.First(i => i.Id == PanelLayout.NewClass).Box.Top, "Lớp mới dưới danh sách" + at);
                Eq(items.First(i => i.Id == PanelLayout.NewClass).Box.Top, items.First(i => i.Id == PanelLayout.EditList).Box.Top, "Lớp mới, Sửa danh sách một hàng" + at);
                var acts = items.Where(i => i.Kind == "activity").ToList();
                Eq("class:picker class:groups class:contest class:timer", string.Join(" ", acts.Select(i => i.Id)), "hoạt động theo bản duyệt" + at);
                Check(acts.All(i => i.Box.Size == acts[0].Box.Size), "ô hoạt động bằng nhau" + at);
                Eq(acts[0].Box.Top, acts[1].Box.Top, "2 cột" + at); Eq(acts[0].Box.Left, acts[2].Box.Left, "2 hàng" + at);
                Check(acts[2].On && !acts[0].On, "Thi đua đang mở thì sáng" + at);
                var tools = items.Where(i => i.Kind == "instrument").ToList();
                Eq("class:ruler class:protractor class:set45 class:set30 class:compass", string.Join(" ", tools.Select(i => i.Id)), "dụng cụ" + at);
                Check(tools.All(i => i.Box.Size == tools[0].Box.Size && i.Box.Top == tools[0].Box.Top), "ô dụng cụ bằng nhau, một hàng" + at);
                Eq(acts[0].Box.Left, tools[0].Box.Left, "lề trái thẳng" + at);
                Eq(acts[1].Box.Right, tools[4].Box.Right, "lề phải thẳng" + at);
                Eq(size.Width - tools[4].Box.Right, tools[0].Box.Left, "lề hai bên bằng nhau" + at);
                Check(tools[3].On && tools[2].Note == "45°" && tools[3].Note == "30°", "ê-ke ghi góc, ê-ke 30° đang ra thì sáng" + at);
                Check(acts.Last().Box.Bottom < tools[0].Box.Top, "Dụng cụ dưới Hoạt động" + at);

                var tab = PanelLayout.Arrange(new PanelState { Open = false }, k, out size);
                Eq(1, tab.Count, "thu lại: một ô" + at);
                Eq(PanelLayout.Expand, tab[0].Id, "ô thu mở khung" + at);
                Eq(PanelLayout.TabSize(k), size, "cỡ ô thu" + at);
                Check(size.Width * 4 < PanelLayout.Width(k), "ô thu mảnh" + at);
            }
            Size none;
            var empty = PanelLayout.Arrange(new PanelState { Open = true }, 1, out none);
            Check(empty.Any(i => i.Kind == "empty" && i.Label == "Chưa có lớp"), "chưa có lớp");
            Check(empty.Any(i => i.Id == PanelLayout.NewClass), "chưa có lớp vẫn có «Lớp mới»");
        });
        Run("khung Lớp học: nhiều lớp thì hiện tối đa 6 dòng, luôn có lớp đang dạy, và «Tất cả n lớp…»", () =>
        {
            bool more;
            Eq(3, PanelLayout.Shown(fakeClasses(3, ""), "l0", out more).Count, "3 lớp"); Check(!more, "đủ chỗ");
            Eq(6, PanelLayout.Shown(fakeClasses(6, ""), "l5", out more).Count, "6 lớp"); Check(!more, "6 vẫn đủ chỗ");
            var many = fakeClasses(12, "");
            var shown = PanelLayout.Shown(many, "l9", out more);
            Check(more, "12 lớp: có «Tất cả»");
            Eq(5, shown.Count, "5 dòng và dòng «Tất cả»");
            Eq("l0 l1 l2 l3 l9", string.Join(" ", shown.Select(c => c.Id)), "các lớp đầu, lớp đang dạy thay dòng cuối");
            Eq("l0 l1 l2 l3 l4", string.Join(" ", PanelLayout.Shown(many, "l2", out more).Select(c => c.Id)), "lớp đang dạy ở đầu: giữ thứ tự");
            Size size;
            var items = PanelLayout.Arrange(new PanelState { Classes = many, CurrentId = "l9", Open = true }, 1, out size);
            Eq("Tất cả 12 lớp…", items.First(i => i.Id == PanelLayout.AllClasses).Label, "dòng «Tất cả»");
            Eq(PanelLayout.ClassPrefix + "l9", items.Where(i => i.Kind == "class").Last().Id, "đổi lớp bằng id");
            PanelLayout.Arrange(new PanelState { Classes = fakeClasses(30, ""), Open = true }, 1.5, out size);
            Check(size.Height <= 1032, "30 lớp, cỡ 1,5: vẫn vừa màn 1080p: " + size.Height);
        });
        Run("khung Lớp học: ở mép trái (hoặc phải) vùng làm việc, không đè lên thanh công cụ, theo màn hình của thanh, thu nhỏ khi không đủ cao", () =>
        {
            var work = new RECT(0, 0, 1920, 1032);
            int w = PanelLayout.Width(1), m = PanelLayout.Margin(true, 1);
            var p = PanelLayout.Place(work, new Size(w, 600), false, true, Rectangle.Empty, 1);
            Eq(m, p.X, "mép trái");
            Eq((1032 - 600) / 2, p.Y, "giữa chiều cao");
            Eq(1920 - m - w, PanelLayout.Place(work, new Size(w, 600), true, true, Rectangle.Empty, 1).X, "mép phải");
            var tab = PanelLayout.TabSize(1);
            Eq(0, PanelLayout.Place(work, tab, false, false, Rectangle.Empty, 1).X, "ô thu sát mép trái");
            Eq(1920 - tab.Width, PanelLayout.Place(work, tab, true, false, Rectangle.Empty, 1).X, "ô thu sát mép phải");
            // a bar 1400 px wide at the bottom reaches under the panel: the panel stays above it
            var wide = new Rectangle(260, 950, 1400, 72);
            p = PanelLayout.Place(work, new Size(w, 800), false, true, wide, 1);
            Check(p.Y + 800 <= wide.Top - 10, "trên thanh: " + p.Y);
            Eq(wide.Top - 10 - m, PanelLayout.Room(work, w, false, true, wide, 1), "chỗ còn lại trên thanh");
            var narrow = new Rectangle(700, 950, 520, 72);   // a narrow bar in the middle: not in the panel's column
            Eq(1032 - 2 * m, PanelLayout.Room(work, w, false, true, narrow, 1), "thanh giữa không ảnh hưởng");
            Eq((1032 - 800) / 2, PanelLayout.Place(work, new Size(w, 800), false, true, narrow, 1).Y, "thanh giữa: khung vẫn giữa chiều cao");
            var high = new Rectangle(0, 80, 1600, 72);   // the bar dragged to the top: the panel goes below it
            Check(PanelLayout.Place(work, new Size(w, 600), false, true, high, 1).Y >= high.Bottom + 10, "thanh ở trên: khung ở dưới");
            Near(0.9, PanelLayout.Fit(1.0, 1000, 900), 1e-9, "thu theo tỉ lệ");
            Eq(1.25, PanelLayout.Fit(1.25, 700, 900), "vừa thì giữ cỡ");
            Eq(0.5, PanelLayout.Fit(1.0, 4000, 100), "không nhỏ hơn một nửa");
            // the second monitor, left of the main one (negative coordinates), at 150 %
            var second = new RECT(-2880, 0, 0, 1620 - 72);
            p = PanelLayout.Place(second, new Size(PanelLayout.Width(1.5), 800), false, true, Rectangle.Empty, 1.5);
            Eq(-2880 + PanelLayout.Margin(true, 1.5), p.X, "màn hình thứ hai: mép trái của nó");
            Check(p.Y >= 0 && p.Y + 800 <= second.Bottom, "trong vùng làm việc màn thứ hai");
        });
        Run("khung Lớp học: nhớ mở/thu và bên màn hình trong caidat.ini (mặc định: thu, bên trái)", () => inClassFolder("khung", () =>
        {
            Check(!Settings.ClassPanelOpen, "mặc định thu (không che slide)");
            Eq("left", Settings.ClassPanelSide, "mặc định bên trái");
            Settings.ClassPanelOpen = true;
            Settings.ClassPanelSide = "right";
            Settings.Load();
            Check(Settings.ClassPanelOpen, "nhớ mở");
            Eq("right", Settings.ClassPanelSide, "nhớ bên phải");
            Settings.ClassPanelSide = "giua";
            Eq("left", Settings.ClassPanelSide, "giá trị lạ: bên trái");
        }));
        Console.WriteLine("\nLớp học: kéo khung tự do, sang phải, bám mép (YC-034)");
        Run("kéo khung: giữ cả khung trong vùng làm việc của màn hình dưới chuột", () =>
        {
            var work = new RECT(0, 0, 1920, 1032);
            var s = new Size(244, 600);
            Eq(new Point(300, 200), PanelLayout.ClampInto(work, new Point(300, 200), s), "giữa màn: để nguyên");
            Eq(new Point(0, 0), PanelLayout.ClampInto(work, new Point(-80, -50), s), "quá mép trái, trên");
            Eq(new Point(1920 - 244, 1032 - 600), PanelLayout.ClampInto(work, new Point(1900, 1000), s), "quá mép phải, dưới");
            var second = new RECT(-2880, 0, 0, 1548);   // a monitor left of the main one
            Eq(new Point(-2880, 100), PanelLayout.ClampInto(second, new Point(-3000, 100), s), "màn thứ hai: mép trái của nó");
        });
        Run("thả gần mép trái/phải (≤ 24 px) thì bám mép; chỗ khác thì nằm tự do, bên gần hơn là bên thu khung", () =>
        {
            var work = new RECT(0, 0, 1920, 1032);
            string side, place;
            Eq("left", PanelLayout.Snap(work, new Rectangle(20, 300, 244, 600), 1), "cách mép trái 20 px");
            Eq("right", PanelLayout.Snap(work, new Rectangle(1920 - 244 - 24, 300, 244, 600), 1), "cách mép phải 24 px");
            Eq(null, PanelLayout.Snap(work, new Rectangle(40, 300, 244, 600), 1), "cách mép trái 40 px: tự do");
            Eq("left", PanelLayout.Snap(work, new Rectangle(55, 300, 244, 600), 2.5), "cỡ 2,5: vùng bám 60 px");
            PanelLayout.Drop(work, new Rectangle(1910 - 244, 100, 244, 600), true, "", 1, out side, out place);
            Eq("right", side, "bám phải"); Eq("", place, "bám mép: không lưu chỗ");
            PanelLayout.Drop(work, new Rectangle(830, 216, 244, 600), true, "", 1, out side, out place);
            Eq("left", side, "giữa hơi lệch trái: thu về trái");
            Eq("0.4323,0.2093", place, "tự do: chỗ theo tỉ lệ vùng làm việc");
            PanelLayout.Drop(work, new Rectangle(1200, 216, 244, 600), true, "", 1, out side, out place);
            Eq("right", side, "nửa phải: thu về phải");
            // the folded tab: only its side (and the height of a floating panel) change
            PanelLayout.Drop(work, new Rectangle(1700, 400, 40, 104), false, "", 1, out side, out place);
            Eq("right", side, "ô thu kéo sang phải"); Eq("", place, "khung bám mép vẫn bám mép");
            PanelLayout.Drop(work, new Rectangle(100, 516, 40, 104), false, "0.5,0.1", 1, out side, out place);
            Eq("left", side, "ô thu kéo sang trái"); Eq("0.5,0.5", place, "khung tự do: giữ chiều ngang, theo chiều cao mới");
        });
        Run("thu khung về mép gần nhất: ô thu nằm sát mép đó, ở chiều cao của khung tự do; khung tự do tránh thanh công cụ", () =>
        {
            var screen = new ScreenInfo { Bounds = new RECT(0, 0, 1920, 1080), Work = new RECT(0, 0, 1920, 1032), Scale = 1 };
            var tab = PanelLayout.TabSize(1);
            var s = new Size(PanelLayout.Width(1), 600);
            var right = new PanelSpot { Screen = screen, Right = true };
            Eq(1920 - PanelLayout.Margin(true, 1) - s.Width, PanelLayout.Locate(right, s, true, Rectangle.Empty, 1).X, "bám phải, mở");
            Eq(1920 - tab.Width, PanelLayout.Locate(right, tab, false, Rectangle.Empty, 1).X, "bám phải, thu: ô sát mép phải");
            var free = new PanelSpot { Screen = screen, Floating = true, Fx = 0.5, Fy = 0.25, Right = true };
            Eq(new Point(960, 258), PanelLayout.Locate(free, s, true, Rectangle.Empty, 1), "tự do: đúng chỗ đã thả");
            Eq(new Point(1920 - tab.Width, 258), PanelLayout.Locate(free, tab, false, Rectangle.Empty, 1), "tự do, thu: ô ở mép phải, cùng chiều cao");
            free.Right = false;
            Eq(new Point(0, 258), PanelLayout.Locate(free, tab, false, Rectangle.Empty, 1), "gần trái: ô ở mép trái");
            var low = new PanelSpot { Screen = screen, Floating = true, Fx = 0.4, Fy = 0.5, Right = false };
            var tray = new Rectangle(240, 950, 1440, 72);
            var p = PanelLayout.Locate(low, s, true, tray, 1);
            Check(p.Y + s.Height <= tray.Top - 10, "khung tự do không đè thanh: " + p.Y);
            var edge = new PanelSpot { Screen = screen, Floating = true, Fx = 1, Fy = 1 };
            p = PanelLayout.Locate(edge, s, true, Rectangle.Empty, 1);
            Check(p.X + s.Width <= 1920 && p.Y + s.Height <= 1032, "chỗ ở góc: vẫn cả khung trong màn");
        });
        Run("nhớ chỗ khung: màn hình còn (đổi độ phân giải) giữ chỗ theo tỉ lệ; màn hình đã rút về bám trái trên màn của thanh", () =>
        {
            var main = new ScreenInfo { Bounds = new RECT(0, 0, 1920, 1080), Work = new RECT(0, 0, 1920, 1032), Scale = 1 };
            var side2 = new ScreenInfo { Bounds = new RECT(1920, 0, 4480, 1440), Work = new RECT(1920, 0, 4480, 1392), Scale = 1.25 };
            var both = new List<ScreenInfo> { main, side2 };
            Func<int, int, ScreenInfo> at = (x, y) => BarPlace.Nearest(both, x, y);
            var r = PanelLayout.Resolve("", "", "left", main, at);
            Check(!r.Floating && !r.Right && !r.Fallback && r.Screen.Bounds.SameAs(main.Bounds), "chưa kéo: bám trái trên màn của thanh");
            r = PanelLayout.Resolve(BarPlace.Key(side2.Bounds), "0.25,0.5", "right", main, at);
            Check(r.Floating && r.Right && r.Screen.Bounds.SameAs(side2.Bounds), "màn thứ hai, tự do");
            Eq(0.25, r.Fx, "giữ tỉ lệ ngang"); Eq(0.5, r.Fy, "giữ tỉ lệ dọc");
            Eq(new Point(1920 + 640, 696), PanelLayout.Locate(r, new Size(300, 600), true, Rectangle.Empty, 1.25), "chỗ trên màn thứ hai");
            // the same monitor at another resolution: still found (its middle is inside), the place follows as fractions
            r = PanelLayout.Resolve(BarPlace.Key(new RECT(1920, 0, 3840, 1080)), "0.25,0.5", "right", main, at);
            Check(r.Floating && r.Screen.Bounds.SameAs(side2.Bounds), "đổi độ phân giải: vẫn màn đó");
            // unplugged: the remembered middle is on no monitor any more
            var only = new List<ScreenInfo> { main };
            r = PanelLayout.Resolve(BarPlace.Key(side2.Bounds), "0.25,0.5", "right", main, (x, y) => BarPlace.Nearest(only, x, y));
            Check(r.Fallback && !r.Floating && !r.Right && r.Screen.Bounds.SameAs(main.Bounds), "màn đã rút: bám trái trên màn của thanh");
            r = PanelLayout.Resolve("hỏng", "abc", "right", main, at);
            Check(!r.Floating && r.Right && r.Screen.Bounds.SameAs(main.Bounds), "giá trị hỏng: bám mép đã chọn trên màn của thanh");
            double fx, fy;
            Check(!PanelLayout.TryPlace("1.5,0.2", out fx, out fy) && !PanelLayout.TryPlace("0.2", out fx, out fy) && !PanelLayout.TryPlace("NaN,0", out fx, out fy), "chỗ ngoài khoảng 0–1: bỏ");
        });
        Run("chỗ khung, màn hình của khung lưu trong caidat.ini", () => inClassFolder("khung-cho", () =>
        {
            Eq("", Settings.ClassPanelPlace, "mặc định bám mép");
            Eq("", Settings.ClassPanelScreen, "mặc định màn của thanh");
            Settings.ClassPanelPlace = "0.3,0.2";
            Settings.ClassPanelScreen = "1920,0,4480,1440";
            Settings.Load();
            Eq("0.3,0.2", Settings.ClassPanelPlace, "nhớ chỗ");
            Eq("1920,0,4480,1440", Settings.ClassPanelScreen, "nhớ màn hình");
        }));
        Run("huy hiệu đếm ngược trên «Lớp học»: mm:ss khi đang đếm, không có khi không đếm", () =>
        {
            Eq(null, BarLayout.Badge(-1), "không đếm");
            Eq("00:00", BarLayout.Badge(0), "hết giờ");
            Eq("00:59", BarLayout.Badge(58.3), "làm tròn lên");
            Eq("05:00", BarLayout.Badge(300), "5 phút");
            Eq("99:59", BarLayout.Badge(99 * 60 + 59), "tối đa");
            Eq("99:59", BarLayout.Badge(1e6), "chặn trên");
            var s = bar(true, "draw");
            Eq(null, BarLayout.Bar(s).First(b => b.Id == "class").Badge, "mặc định: không có");
            s.TimerLeft = 75;
            Eq("01:15", BarLayout.Bar(s).First(b => b.Id == "class").Badge, "thanh Gọn");
            s.Full = true;
            Eq("01:15", BarLayout.Bar(s).First(b => b.Id == "class").Badge, "thanh Đầy đủ");
            var c = new Countdown(90);
            c.Start(10);
            Eq("01:20", BarLayout.Badge(c.Remaining(20)), "đang chạy: còn 80 giây");
        });
        Run("Thu gọn vẫn tới được: bấm đúp 6 chấm (thu gọn ↔ mở rộng), thanh Đầy đủ giữ nút", () =>
        {
            Eq("collapse", BarLayout.GripPress(BarLayout.Bar(bar(true, "draw"))), "thanh Gọn: thu gọn");
            var shut = bar(true, "draw"); shut.Collapsed = true;
            var collapsed = buttonIds(BarLayout.Bar(shut));
            Check(collapsed.Contains("expand") && !collapsed.Contains("class"), "thanh thu gọn: Mở rộng, không Lớp học");
            Eq("expand", BarLayout.GripPress(BarLayout.Bar(shut)), "đang thu gọn: mở rộng");
            var full = bar(true, "draw"); full.Full = true;
            Check(buttonIds(BarLayout.Bar(full)).Contains("collapse"), "thanh Đầy đủ còn nút Thu gọn");
            var tray = new Rectangle(100, 500, 900, 72);
            Check(BarPlace.OnGrip(tray, 28, 110, 530), "trên 6 chấm");
            Check(!BarPlace.OnGrip(tray, 28, 140, 530), "qua 6 chấm: nút");
            Check(!BarPlace.OnGrip(tray, 28, 110, 590), "ngoài thanh");
            var size = new Size(4, 4);
            Check(BarPlace.DoubleClick(1000, new Point(10, 10), 1300, new Point(11, 9), 500, size), "bấm đúp");
            Check(!BarPlace.DoubleClick(1000, new Point(10, 10), 1600, new Point(10, 10), 500, size), "quá chậm");
            Check(!BarPlace.DoubleClick(1000, new Point(10, 10), 1100, new Point(20, 10), 500, size), "lệch chỗ");
            Check(BarPlace.DoubleClick(int.MaxValue - 50, new Point(0, 0), unchecked(int.MinValue + 50), new Point(0, 0), 500, size), "qua mốc TickCount");
            string json = Usage.Payload("id", "1", "store", "10", new Dictionary<string, int> { { "bar.class", 1 } });
            Check(json.Contains("\"bar.class\":1"), "khoá đếm bar.class qua được bộ lọc");
        });

        // ---------------- zoom: the controls (Ctrl + wheel, − / % / +, the hand) ----------------

        Console.WriteLine("\nZoom bảng: điều khiển");
        Func<int, uint> wheelData = d => (uint)(ushort)(short)d << 16;
        Run("Ctrl+lăn trên bảng khi đang bắt chuột: giữ lại, báo Wheel(delta, điểm); còn lại đi xuống chương trình bên dưới", () =>
        {
            var seen = new List<GateEvent>();
            bool ctrl = true, shift = false, alt = false;
            var gate = new ClickGate
            {
                Capturing = true, WheelZooms = true, CaptureArea = new RECT(0, 0, 1920, 1080), Holes = new[] { new RECT(0, 900, 1920, 1080) },
                BypassProbe = () => alt, KeyProbe = vk => vk == Win32.Vk.Ctrl ? ctrl : vk == Win32.Vk.Shift && shift, Report = e => seen.Add(e),
            };
            Check(gate.Decide(ClickGate.WmMouseWheel, false, new POINT(500, 400), wheelData(120)), "Ctrl+lăn trên bảng");
            Eq(GateKind.Wheel, seen.Last().Kind, "loại"); Eq(120, seen.Last().Delta, "delta"); Eq(500, seen.Last().At.X, "x"); Check(seen.Last().Ctrl, "có Ctrl");
            Check(gate.Decide(ClickGate.WmMouseWheel, false, new POINT(500, 400), wheelData(-40)), "lăn nhỏ (bàn di) xuống");
            Eq(-40, seen.Last().Delta, "delta âm");
            Check(gate.Decide(ClickGate.WmMouseWheel, true, new POINT(500, 400), wheelData(120)), "bàn di bơm tin lăn: vẫn nhận");
            int n = seen.Count;
            Check(!gate.Decide(ClickGate.WmMouseWheel, false, new POINT(500, 1000), wheelData(120)), "trên thanh công cụ (lỗ)");
            Check(!gate.Decide(ClickGate.WmMouseWheel, false, new POINT(2500, 400), wheelData(120)), "màn hình kia");
            Check(!gate.Decide(ClickGate.WmMouseHWheel, false, new POINT(500, 400), wheelData(120)), "Ctrl + lăn ngang");
            alt = true; Check(!gate.Decide(ClickGate.WmMouseWheel, false, new POINT(500, 400), wheelData(120)), "đang giữ Alt"); alt = false;
            ctrl = false; Check(!gate.Decide(ClickGate.WmMouseWheel, false, new POINT(500, 400), wheelData(120)), "không Ctrl, chưa phóng to"); ctrl = true;
            gate.Capturing = false; Check(!gate.Decide(ClickGate.WmMouseWheel, false, new POINT(500, 400), wheelData(120)), "không bắt chuột (Chuột, hộp thoại)"); gate.Capturing = true;
            gate.WheelZooms = false; Check(!gate.Decide(ClickGate.WmMouseWheel, false, new POINT(500, 400), wheelData(120)), "không ở trang bảng (slide)"); gate.WheelZooms = true;
            Eq(n, seen.Count, "những lần đi xuống không báo gì");
            // zoomed in: the plain wheel and Shift + wheel move the page
            gate.WheelPans = true; ctrl = false;
            Check(gate.Decide(ClickGate.WmMouseWheel, false, new POINT(500, 400), wheelData(120)), "lăn thường khi đã phóng to");
            Check(!seen.Last().Ctrl, "không Ctrl");
            shift = true; Check(gate.Decide(ClickGate.WmMouseWheel, false, new POINT(500, 400), wheelData(-120)), "Shift+lăn"); Check(seen.Last().Shift, "có Shift");
            Check(gate.Decide(ClickGate.WmMouseHWheel, false, new POINT(500, 400), wheelData(120)), "lăn ngang"); Check(seen.Last().Sideways, "ngang");
            Check(!gate.Decide(ClickGate.WmMouseWheel, false, new POINT(2500, 400), wheelData(120)), "màn hình kia vẫn đi xuống");        });
        Run("Ctrl+lăn: một nấc nhân 1,25 quanh con trỏ, cộng dồn nấc nhỏ, giới hạn 100–400%", () =>
        {
            var v = new View(); v.SetSize(1280, 720);
            var z = new ZoomControl(() => v);
            var at = new PointF(900, 200);
            var under = v.ToPage(at);
            Check(z.Wheel(120, at), "lên một nấc");
            Near(1.25, v.Zoom, 1e-6, "×1,25");
            Near(under.X, v.ToPage(at).X, 1e-3, "điểm dưới con trỏ đứng yên x"); Near(under.Y, v.ToPage(at).Y, 1e-3, "y");
            Eq("125%", z.Label, "nhãn");
            Check(!z.Wheel(40, at) && !z.Wheel(40, at), "hai nấc nhỏ của bàn di chưa đủ một nấc");
            Check(z.Wheel(40, at), "nấc nhỏ thứ ba: đủ một nấc");
            Near(1.5625, v.Zoom, 1e-5, "×1,25 lần nữa");
            Check(z.Wheel(-240, at), "xuống hai nấc");
            Eq(1f, v.Zoom, "về đúng 100%");
            Check(v.IsIdentity, "không dịch ở 100%");
            Check(!z.Wheel(-120, at), "dưới 100%: không đổi");
            Check(z.Wheel(120 * 20, at), "lăn thật nhanh");
            Eq(View.MaxZoom, v.Zoom, "dừng ở 400%");
            Check(!z.Wheel(120, at), "trên 400%: không đổi");
            Eq(4f, ZoomControl.After(1, 7), "sau 7 nấc: 400%"); Eq(1f, ZoomControl.After(4, -7), "sau 7 nấc lùi: 100%");
            Near(1.953125, ZoomControl.After(1, 3), 1e-6, "3 nấc");
        });
        Run("nút − · % · +: chỉ trên bảng; − tắt ở 100%, + tắt ở 400%; % về 100%; tay kéo chỉ khi đã phóng to", () =>
        {
            Func<float, string, BarState> zoomed = (zm, tool) => { var s = bar(true, tool); s.Zoomable = true; s.Zoom = zm; return s; };
            Check(!buttonIds(BarLayout.Bar(bar(true, "draw"))).Any(id => id.StartsWith("zoom:")), "không trang zoom được: không có nút");
            Check(!buttonIds(BarLayout.Bar(bar(false, "draw"))).Any(id => id.StartsWith("zoom:")), "ngoài bảng: không có nút");
            var row = BarLayout.Bar(zoomed(1, "draw"));
            var ids = buttonIds(row);
            Eq("board prev page next zoom:out zoom:reset zoom:in class", string.Join(" ", ids.Skip(ids.IndexOf("board")).Take(8)), "sau nút trang, trước «Lớp học»");
            Check(row.First(b => b.Id == "zoom:out").Off, "− tắt ở 100%");
            Check(!row.First(b => b.Id == "zoom:in").Off, "+ bật");
            Eq("100%", row.First(b => b.Id == "zoom:reset").Label, "nhãn 100%");
            Check(!ids.Contains("tool:pan"), "100%: không có tay kéo");
            row = BarLayout.Bar(zoomed(1.5f, "draw"));
            Eq("150%", row.First(b => b.Id == "zoom:reset").Label, "nhãn 150%");
            Eq("100% · bấm để về cỡ thường", row.First(b => b.Id == "zoom:reset").Tip, "tip");
            Check(!row.First(b => b.Id == "zoom:out").Off && !row.First(b => b.Id == "zoom:in").Off, "giữa: bật cả hai");
            var hand = row.First(b => b.Id == "tool:pan");
            Eq("Kéo trang", hand.Tip, "tip tay kéo"); Check(!hand.On, "chưa cầm");
            Check(BarLayout.Bar(zoomed(1.5f, "pan")).First(b => b.Id == "tool:pan").On, "đang cầm tay kéo");
            Check(BarLayout.Bar(zoomed(4, "draw")).First(b => b.Id == "zoom:in").Off, "+ tắt ở 400%");
            var full = zoomed(2, "draw"); full.Full = true;
            Check(buttonIds(BarLayout.Bar(full)).Contains("zoom:reset"), "thanh Đầy đủ cũng có");
            var collapsed = zoomed(2, "draw"); collapsed.Collapsed = true;
            Check(!buttonIds(BarLayout.Bar(collapsed)).Any(id => id.StartsWith("zoom:")), "thu gọn: không có");
            // the zoom group is like the page buttons: the twelve buttons of the compact bar stay twelve
            Func<List<ToolButton>, int> tools = r => counted(r) - r.Count(b => b.Group == BarLayout.ZoomGroup);
            Eq(12, tools(BarLayout.Bar(zoomed(2, "draw"))), "vẫn 12 nút ngoài nhóm trang và nhóm zoom");
            var wide = zoomed(2.5f, "vanish"); wide.PageLabel = "12 / 12"; wide.BoardLabel = Catalog.Boards.Select(b => b[1]).OrderByDescending(l => l.Length).First();
            // the bar shrinks itself to fit a narrow screen; on the board with the zoom group that stays mild
            int w = Toolbar.NaturalWidth(BarLayout.Bar(wide), true), plain = Toolbar.NaturalWidth(BarLayout.Bar(bar(true, "vanish")), true);
            Check(w - plain <= 200, "nhóm zoom rộng " + (w - plain) + " px");
            Check(w <= 1440 - 24, "vừa màn 1440 px không phải thu nhỏ: " + w);
            Check((1280 - 24) / (double)w >= 0.88, "màn 1280 px: thu nhỏ không quá 12%: " + w);
        });
        Run("về 100%: nút %, đổi trang/bài mới/tắt bảng; cùng trang thì giữ", () =>
        {
            var v = new View(); v.SetSize(1280, 720);
            var z = new ZoomControl(() => v);
            object page1 = new object(), page2 = new object();
            z.Follow(page1);
            Check(!z.Reset(), "đang 100%: không có gì để làm");
            z.In(new PointF(640, 360)); z.Pan(-50, -30);
            Check(z.Zoomed, "đã phóng to");
            Check(!z.Follow(page1), "cùng trang (đổi màu bảng): giữ zoom");
            Check(z.Zoomed, "vẫn phóng to");
            Check(z.Follow(page2), "trang khác");
            Check(v.IsIdentity, "trang khác: về 100%, không dịch");
            z.In(new PointF(640, 360));
            Check(z.Follow(null), "tắt bảng"); Check(v.IsIdentity, "tắt bảng: về 100%");
            z.Follow(page1); z.In(new PointF(640, 360)); z.In(new PointF(640, 360));
            Check(z.Reset(), "bấm %"); Check(v.IsIdentity, "% về đúng 100%"); Eq("100%", z.Label, "nhãn");
            Check(!z.CanZoomOut && z.CanZoomIn, "− tắt, + bật");
        });
        Run("tay kéo và lăn thường dời trang đã phóng to (luôn phủ kín màn hình); ở 100% không dời", () =>
        {
            var v = new View(); v.SetSize(1280, 720);
            var z = new ZoomControl(() => v);
            Check(!z.Pan(-100, 0) && !z.WheelPan(-120, false, false), "100%: không dời");
            v.ZoomAt(PointF.Empty, 2);
            Check(z.Pan(-100, -60), "kéo tay");
            Near(-100, v.PanX, 1e-4, "x"); Near(-60, v.PanY, 1e-4, "y");
            Check(z.Pan(1e5f, 1e5f), "kéo quá"); Eq(0f, v.PanX, "mép trái"); Eq(0f, v.PanY, "mép trên");
            Check(!z.Pan(50, 50), "đã ở mép: không đổi");
            Check(z.WheelPan(-120, false, false), "lăn xuống một nấc");
            Near(-720 * ZoomControl.PanPerNotch, v.PanY, 1e-3, "trang lên 1/8 màn hình");
            Check(z.WheelPan(-120, false, true), "Shift+lăn"); Near(-720 * ZoomControl.PanPerNotch, v.PanX, 1e-3, "sang ngang");
            Check(z.WheelPan(120, true, false), "lăn ngang sang phải");
            Near(-2 * 720 * ZoomControl.PanPerNotch, v.PanX, 1e-3, "nhìn thêm bên phải");
            // the hand draws nothing: nothing in it touches the marks
            var sc = new Stage(); sc.RefH = 360; sc.Resize(640, 360); sc.SetBoard("green");
            var zs = new ZoomControl(() => sc.View) { BeforeChange = sc.EndAll };
            zs.In(new PointF(320, 180)); zs.Pan(-30, -20); sc.EndAll();
            Eq(0, sc.Current.Marks.Count, "thả tay kéo: không có nét nào");
        });

        // ---------------- zoom: two fingers on a touch screen ----------------
        Console.WriteLine("\nZoom bảng: chụm hai ngón");
        Run("chụm ngón: zoom liên tục, điểm giữa hai ngón đứng yên, kẹp 100–400%, không bị chặn khi đang giữ chuột", () =>
        {
            var v = new View(); v.SetSize(1280, 720);
            int before = 0;
            var z = new ZoomControl(() => v) { Busy = () => true, BeforeChange = () => before++ };
            var at = new PointF(400, 300);
            Check(!z.Pinch(1, at), "hệ số 1: không đổi");
            Eq(0, before, "không đổi thì không kết thúc nét");
            var page = v.ToPage(at);
            Check(z.Pinch(1.37f, at), "giãn ×1,37 (đang giữ ngón thứ nhất vẫn zoom)");
            Near(1.37, v.Zoom, 1e-5, "zoom liên tục, không theo nấc");
            Near(page.X, v.ToPage(at).X, 1e-3, "điểm giữa đứng yên (x)"); Near(page.Y, v.ToPage(at).Y, 1e-3, "(y)");
            Eq(1, before, "kết thúc nét dở trước khi đổi");
            Check(z.Pinch(0.9f, at), "chụm lại một chút");
            Near(1.37 * 0.9, v.Zoom, 1e-5, "×0,9");
            Near(page.X, v.ToPage(at).X, 1e-3, "vẫn đứng yên");
            z.Pinch(100, at); Eq(View.MaxZoom, v.Zoom, "kẹp 400%");
            Check(!z.Pinch(2, at), "đã 400%: không đổi");
            z.Pinch(0.001f, at); Eq(View.MinZoom, v.Zoom, "kẹp 100%");
            Check(v.IsIdentity, "về 100% thì không dịch");
            Check(!z.Pinch(float.NaN, at) && !z.Pinch(0, at) && !z.Pinch(-2, at) && !z.Pinch(float.PositiveInfinity, at), "hệ số hỏng: không đổi");
            // fingers moving while spreading: the page point that was between them follows them
            var from = new PointF(600, 400);
            var p0 = v.ToPage(from);
            Check(z.Pinch(2, new PointF(650, 380), 50, -20), "giãn và dời");
            Near(2, v.Zoom, 1e-5, "×2");
            Near(p0.X, v.ToPage(new PointF(650, 380)).X, 1e-3, "điểm cũ theo ngón (x)"); Near(p0.Y, v.ToPage(new PointF(650, 380)).Y, 1e-3, "(y)");
            Check(z.Pinch(1, at, -30, 0), "chỉ dời hai ngón");
            Check(new ZoomControl(() => null).Pinch(2, at) == false, "không có trang: không gì");
        });
        Run("chụm ngón: PinchTracker giãn 100→200 = ×2, chụm = ×0,5, vùng chết, dời, không cộng dồn, chuỗi lộn", () =>
        {
            Func<TouchKind, bool, bool, int, int, int, TouchGesture> g = (k, first, last, d, x, y) =>
                new TouchGesture { Kind = k, First = first, Last = last, Distance = d, At = new POINT(x, y) };
            var t = new PinchTracker();
            Check(!t.Feed(g(TouchKind.Begin, false, false, 0, 500, 500)).Began, "GID_BEGIN (một ngón chạm) chưa phải chụm");
            Check(!t.Active, "chưa chụm");
            var s = t.Feed(g(TouchKind.Zoom, true, false, 100, 500, 500));
            Check(s.Began && !s.Changed && t.Active, "bắt đầu zoom: chỉ ghi điểm xuất phát");
            double total = 1;
            foreach (var d in new[] { 103, 150, 180, 200 }) { s = t.Feed(g(TouchKind.Zoom, false, false, d, 500, 500)); total *= s.Scale; Check(!s.Began, "không bắt đầu lại"); }
            Near(2, total, 1e-5, "giãn 100→200 = ×2");
            Eq(0f, s.Dx, "điểm giữa không dời");
            s = t.Feed(g(TouchKind.Zoom, false, true, 200, 500, 500));
            Check(!s.Changed && !s.Ended, "GF_END của zoom: chưa nhấc ngón");
            s = t.Feed(g(TouchKind.End, false, false, 0, 500, 500));
            Check(s.Ended && !t.Active, "GID_END: hết chụm");
            // pinching in
            t.Feed(g(TouchKind.Zoom, true, false, 400, 300, 300)); total = 1;
            foreach (var d in new[] { 300, 200 }) total *= t.Feed(g(TouchKind.Zoom, false, false, d, 300, 300)).Scale;
            Near(0.5, total, 1e-5, "chụm 400→200 = ×0,5");
            t.Feed(g(TouchKind.End, false, false, 0, 0, 0));
            // the dead zone: a shaking hand changes nothing
            t.Feed(g(TouchKind.Zoom, true, false, 300, 300, 300));
            foreach (var d in new[] { 305, 296, 308 }) Check(!t.Feed(g(TouchKind.Zoom, false, false, d, 302, 298)).Changed, "tay run " + d);
            t.Feed(g(TouchKind.End, false, false, 0, 0, 0));
            // two fingers moving
            t.Feed(g(TouchKind.Pan, true, false, 120, 500, 500));
            Check(!t.Feed(g(TouchKind.Pan, false, false, 120, 503, 502)).Changed, "dời 3 px: trong vùng chết");
            s = t.Feed(g(TouchKind.Pan, false, false, 300, 540, 470));
            Check(s.Changed && s.Scale == 1, "dời hai ngón không zoom (dù khoảng cách đổi)");
            Eq(40f, s.Dx, "dx tính từ chỗ bắt đầu"); Eq(-30f, s.Dy, "dy");
            s = t.Feed(g(TouchKind.Pan, false, false, 120, 550, 470));
            Eq(10f, s.Dx, "tiếp theo: chỉ phần mới"); Eq(0f, s.Dy, "dy 0");
            t.Feed(g(TouchKind.End, false, false, 0, 0, 0));
            // End then a new Begin: nothing carries over
            t.Feed(g(TouchKind.Zoom, true, false, 100, 0, 0)); t.Feed(g(TouchKind.Zoom, false, false, 200, 0, 0)); t.Feed(g(TouchKind.End, false, false, 0, 0, 0));
            s = t.Feed(g(TouchKind.Zoom, true, false, 400, 0, 0));
            Check(!s.Changed && s.Began, "lượt mới bắt đầu từ đầu");
            Eq(1f, t.Feed(g(TouchKind.Zoom, false, false, 402, 0, 0)).Scale, "không cộng dồn lượt trước");
            // within one pinch, a move after a zoom starts from its own first message
            t.Feed(g(TouchKind.Zoom, false, true, 402, 0, 0));
            s = t.Feed(g(TouchKind.Pan, true, false, 402, 900, 900));
            Check(!s.Changed && !s.Began, "chuyển sang dời: không nhảy");
            t.Reset();
            // out of order: a zoom without its first message, an end without a pinch
            var u = new PinchTracker();
            Check(!u.Feed(g(TouchKind.End, false, false, 0, 0, 0)).Ended, "GID_END lẻ: không gì");
            Check(!u.Feed(g(TouchKind.Zoom, false, false, 250, 10, 10)).Changed, "zoom thiếu GF_BEGIN: chỉ lấy làm mốc");
            Check(!u.Feed(g(TouchKind.Zoom, false, false, 0, 10, 10)).Changed, "khoảng cách 0: không chia cho 0");
            Check(!u.Feed(g(TouchKind.Other, true, false, 999, 10, 10)).Changed, "cử chỉ khác (xoay): bỏ qua");
        });
        Run("chụm ngón: nét vừa chạm (mới, ngắn) bị bỏ khi ngón thứ hai xuống, không vào hoàn tác; nét dài/cũ giữ", () =>
        {
            Check(TouchRules.DropFresh(0, 0), "vừa chạm, chưa đi");
            Check(TouchRules.DropFresh(0.29, 23.9f), "ngay dưới ngưỡng");
            Check(!TouchRules.DropFresh(TouchRules.FreshSeconds, 0), "0,3 s: giữ");
            Check(!TouchRules.DropFresh(0.1, TouchRules.FreshLengthPx), "24 px: giữ");
            Check(!TouchRules.DropFresh(-1, 0), "đồng hồ lùi: giữ");
            var sc = new Stage(); sc.RefH = 360; sc.Resize(640, 360); sc.SetBoard("green");
            sc.BeginStroke(new PointF(50, 50), false); sc.ExtendStroke(new PointF(150, 50)); sc.EndAll();   // an earlier line
            sc.BeginStroke(new PointF(100, 100), false); sc.ExtendStroke(new PointF(104, 101));
            Check(sc.DropFreshStroke(Clock.Now + 0.05), "nét 4 px, 0,05 s: bỏ");
            Eq(1, sc.Current.Marks.Count, "chỉ còn nét trước");
            Check(!sc.IsDrawing, "không còn nét dở");
            Check(sc.CanUndo, "nét trước vẫn hoàn tác được"); sc.Undo(); Eq(0, sc.Current.Marks.Count, "hoàn tác một lần: xoá nét trước (không phải nét đã bỏ)");
            sc.Redo(); Eq(1, sc.Current.Marks.Count, "làm lại"); Check(!sc.CanRedo, "không có nét đã bỏ để làm lại");
            sc.BeginStroke(new PointF(100, 100), false); sc.ExtendStroke(new PointF(200, 100));
            Check(!sc.DropFreshStroke(Clock.Now + 0.05), "nét dài 100 px: giữ"); sc.EndAll();
            sc.BeginStroke(new PointF(300, 300), false);
            Check(!sc.DropFreshStroke(Clock.Now + 1), "nét đã vẽ 1 s: giữ"); sc.EndAll();
            Eq(3, sc.Current.Marks.Count, "hai nét được giữ");
            Check(!sc.DropFreshStroke(Clock.Now), "không có nét dở: không gì");
            // zoomed in, the length that counts is on the screen
            sc.View.ZoomAt(new PointF(320, 180), 4);
            sc.BeginStroke(new PointF(100, 100), false); sc.ExtendStroke(new PointF(107, 100));
            Check(!sc.DropFreshStroke(Clock.Now + 0.05), "7 px trên trang = 28 px trên màn hình ở 400%: giữ");
            sc.EndAll();
            // a vanishing line (never in undo) goes too
            sc.BeginStroke(new PointF(10, 10), false, true);
            int n = sc.Current.Marks.Count;
            Check(sc.DropFreshStroke(Clock.Now), "nét tự mờ vừa chạm: bỏ"); Eq(n - 1, sc.Current.Marks.Count, "đã gỡ");
        });
        Run("chụm ngón: lớp vẽ nhận chạm chỉ khi (bảng hoặc đứng hình) ∧ không Chuột ∧ không bypass (bảng chân lý)", () =>
        {
            for (int i = 0; i < 64; i++)
            {
                bool on = (i & 1) != 0, multi = (i & 32) != 0, opaque = (i & 2) != 0, mouse = (i & 4) != 0, bypass = (i & 8) != 0, hole = (i & 16) != 0;
                Eq(multi && on && opaque && !mouse && !bypass && !hole, TouchRules.TakesTouch(multi, on, opaque, mouse, bypass, hole),
                    "đa chạm=" + multi + " bật=" + on + " đục=" + opaque + " chuột=" + mouse + " bypass=" + bypass + " lỗ=" + hole);
            }
            var sc = new Stage(); sc.RefH = 360; sc.Resize(640, 360);
            Check(!sc.Book.Zoomable, "màn hình thật (trong suốt): không nhận chạm");
            sc.SetBoard("green"); Check(sc.Book.Zoomable, "trang bảng: đục");
            sc.SetBoard("none"); sc.Freeze(new Bitmap(640, 360)); Check(sc.Book.Zoomable, "đứng hình: đục");
            sc.Unfreeze();
            const int ex = 0x80000 | 0x8 | 0x80 | 0x8000000 | 0x20;
            Eq(ex & ~0x20, TouchRules.ClickThrough(ex, false), "bỏ WS_EX_TRANSPARENT, giữ phần còn lại");
            Eq(ex, TouchRules.ClickThrough(ex & ~0x20, true), "trả lại WS_EX_TRANSPARENT");
            Check(TouchRules.MultiTouch(0xC1) && !TouchRules.MultiTouch(0x80) && !TouchRules.MultiTouch(0x40) && !TouchRules.MultiTouch(0), "SM_DIGITIZER: đa điểm và sẵn sàng");
        });
        Run("chụm ngón: cửa sổ lớp vẽ thật bật/tắt WS_EX_TRANSPARENT; GESTUREINFO đúng cỡ; giải mã WM_GESTURE", () =>
        {
            var layer = new ScreenLayer();
            Check((layer.ExStyle & 0x20) != 0, "mặc định xuyên suốt");
            Check((layer.ExStyle & 0x80000) != 0, "vẫn là cửa sổ layered");
            layer.TakeTouch(true);
            Check(layer.TakesTouch && (layer.ExStyle & 0x20) == 0, "nhận chạm: bỏ WS_EX_TRANSPARENT");
            Check((layer.ExStyle & 0x80000) != 0 && (layer.ExStyle & 0x8000000) != 0, "giữ layered, không lấy focus");
            layer.TakeTouch(false);
            Check(!layer.TakesTouch && (layer.ExStyle & 0x20) != 0, "tắt bảng/tắt app: trả lại WS_EX_TRANSPARENT");
            Eq(IntPtr.Size == 8 ? 56 : 48, System.Runtime.InteropServices.Marshal.SizeOf(typeof(GESTUREINFO)), "cỡ GESTUREINFO");
            Eq(12, System.Runtime.InteropServices.Marshal.SizeOf(typeof(GESTURECONFIG)), "cỡ GESTURECONFIG");
            Eq(0x119, Win32.Wm.Gesture, "WM_GESTURE"); Eq(0x11A, Win32.Wm.GestureNotify, "WM_GESTURENOTIFY");
            var info = new GESTUREINFO { dwID = 3, dwFlags = 1, ullArguments = 0x0000000700000123UL, ptsLocation = new POINTS { X = -1500, Y = 200 } };
            var d = TouchGesture.From(info);
            Check(d.Kind == TouchKind.Zoom && d.First && !d.Last, "GID_ZOOM + GF_BEGIN");
            Eq(0x123, d.Distance, "khoảng cách: 32 bit thấp");
            Eq(-1500, d.At.X, "toạ độ âm (màn hình bên trái)"); Eq(200, d.At.Y, "y");
            info.dwID = 4; info.dwFlags = 4; d = TouchGesture.From(info);
            Check(d.Kind == TouchKind.Pan && d.Last && !d.First, "GID_PAN + GF_END");
            info.dwID = 2; Eq(TouchKind.End, TouchGesture.From(info).Kind, "GID_END");
            info.dwID = 1; Eq(TouchKind.Begin, TouchGesture.From(info).Kind, "GID_BEGIN");
            info.dwID = 5; Eq(TouchKind.Other, TouchGesture.From(info).Kind, "xoay: khác");
            var cfg = TouchRules.Config();
            var pan = cfg.First(c => c.dwID == 4);
            Check(pan.dwWant == 1 && (pan.dwBlock & 6) == 6 && (pan.dwBlock & 0x10) != 0, "dời: chỉ hai ngón, không quán tính");
            Check(cfg.First(c => c.dwID == 3).dwWant == 1, "zoom bật");
            Check(cfg.Where(c => c.dwID == 5 || c.dwID == 6 || c.dwID == 7).All(c => c.dwWant == 0 && c.dwBlock == 1), "xoay, chạm hai ngón, nhấn-chạm: tắt");
            Check(System.Text.RegularExpressions.Regex.IsMatch("zoom.pinch", @"^[a-z0-9][a-z0-9.\-]{0,39}$"), "khoá đếm hợp lệ");
        });
        Run("đổi zoom khi đang giữ chuột vẽ: bỏ qua; nét dở được kết thúc trước khi đổi", () =>
        {
            var sc = new Stage(); sc.RefH = 360; sc.Resize(640, 360); sc.SetBoard("green");
            bool held = true;
            var z = new ZoomControl(() => sc.View) { Busy = () => held, BeforeChange = sc.EndAll };
            sc.BeginStroke(sc.ToPage(new PointF(100, 100)), false);
            sc.ExtendStroke(sc.ToPage(new PointF(160, 120)));
            int before = sc.View.Version;
            Check(!z.Wheel(120, new PointF(160, 120)) && !z.In(new PointF(320, 180)) && !z.Pan(-10, 0), "giữ chuột: không đổi");
            Eq(before, sc.View.Version, "phép nhìn không đổi giữa nét");
            Check(sc.IsDrawing, "nét vẫn đang vẽ");
            Check(!z.Wheel(120, new PointF(160, 120)), "nấc lăn lúc giữ không dồn lại");
            held = false;
            Check(!z.Wheel(60, new PointF(160, 120)), "nửa nấc sau khi buông: chưa đủ (nấc lúc giữ đã bỏ)");
            // a line left half drawn (the release was lost) is finished where it was before the view moves
            Check(z.In(new PointF(320, 180)), "buông rồi: phóng to được");
            Check(!sc.IsDrawing, "nét dở đã kết thúc trước khi đổi");
            var pen = (PenMark)sc.Current.Marks.Single();
            Near(160, pen.Pts.Last().X, 1e-3, "nét giữ nguyên chỗ trên trang");
        });
        Run("đổi Gọn ↔ Đầy đủ khi hàng «Thêm» đang mở: hàng đóng lại, hàng con dời lên nút của nó", () =>
        {
            var compact = BarLayout.Bar(bar(true, "draw"));
            var fullState = bar(true, "draw"); fullState.Full = true;
            var full = BarLayout.Bar(fullState);
            Eq("extra", Toolbar.OwnerIn("extra", compact, BarLayout.ParentOf), "Gọn: «Thêm» mở trên nút của nó");
            Eq(null, Toolbar.OwnerIn("extra", full, BarLayout.ParentOf), "Đầy đủ: không còn nút «Thêm» → đóng");
            Eq("extra", Toolbar.OwnerIn("tool:shape", compact, BarLayout.ParentOf), "Gọn: Hình mở trên «Thêm»");
            Eq("tool:shape", Toolbar.OwnerIn("tool:shape", full, BarLayout.ParentOf), "Đầy đủ: Hình dời lên nút Hình");
            Eq("class", Toolbar.OwnerIn("class", full, BarLayout.ParentOf), "Đầy đủ: Lớp học");
            Eq("class", Toolbar.OwnerIn("class", compact, BarLayout.ParentOf), "Gọn: Lớp học có nút riêng");
            var shut = bar(true, "draw"); shut.Collapsed = true;
            Eq(null, Toolbar.OwnerIn("class", BarLayout.Bar(shut), BarLayout.ParentOf), "thu gọn: hàng Lớp học đóng");
            Eq(null, Toolbar.OwnerIn("color", BarLayout.Bar(bar(true, "pointer")), BarLayout.ParentOf), "chế độ Chỉ không có Màu → đóng");
        });
        Run("zoom: khoá đếm zoom.wheel, zoom.button, zoom.pan qua được bộ lọc", () =>
        {
            var keys = new[] { "zoom.wheel", "zoom.button", "zoom.pan", "tool.pan" };
            string json = Usage.Payload("id", "1", "store", "10", keys.ToDictionary(k => k, k => 1));
            foreach (var k in keys) Check(json.Contains("\"" + k + "\":1"), k + " qua được bộ lọc khoá");
        });

        // ---------------- «Cập nhật»: the Microsoft Store ----------------

        Console.WriteLine("\nCập nhật từ Microsoft Store");
        Run("«Thêm» kết thúc bằng Cập nhật, trên bảng và ngoài bảng; bấm thì về nút update và đếm more.update", () =>
        {
            foreach (bool onBoard in new[] { true, false })
            {
                var row = BarLayout.More(bar(onBoard, "draw"));
                var last = row.Last();
                Eq("x:update", last.Id, "nút cuối");
                Eq("Cập nhật", last.Label, "nhãn");
                Eq("update", last.Icon, "icon");
                Check(!last.Off && !last.OpensMenu, "bấm được, không mở hàng con");
                Check(row[row.Count - 2].Divider, "có vạch ngăn trước Cập nhật");
            }
            Eq("Chấm bài Hình Ảnh Làm lại Xoá bảng Cập nhật", string.Join(" ", BarLayout.More(bar(true, "draw")).Where(b => !b.Divider).Select(b => b.Label)), "hàng «Thêm» trên bảng");
            Eq("Chấm bài Hình Làm lại Xoá bảng Cập nhật", string.Join(" ", BarLayout.More(bar(false, "draw")).Where(b => !b.Divider).Select(b => b.Label)), "hàng «Thêm» ngoài bảng");
            string count;
            Eq("update", BarLayout.Unwrap("x:update", out count), "id thường"); Eq("more.update", count, "khoá");
            Eq(12, counted(BarLayout.Bar(bar(true, "draw"))), "thanh chính vẫn 12 nút");
        });
        Run("cập nhật: khoá đếm update.* qua được bộ lọc", () =>
        {
            var keys = new[] { StoreUpdate.CountCheck, StoreUpdate.CountInstall, StoreUpdate.CountStore, "more.update" };
            Eq("update.check update.install update.store", string.Join(" ", keys.Take(3)), "tên khoá");
            string json = Usage.Payload("id", "1", "store", "10", keys.ToDictionary(k => k, k => 1));
            foreach (var k in keys) Check(json.Contains("\"" + k + "\":1"), k + " qua được bộ lọc khoá");
        });
        Run("cập nhật: có gói Store mới hỏi Store trong app; trang dự phòng đúng mã sản phẩm", () =>
        {
            Check(StoreUpdate.AskStore(true), "có package identity: hỏi Store");
            Check(!StoreUpdate.AskStore(false), "không đóng gói: mở trang Store");
            Eq("9N4CWVRK45FF", StoreUpdate.ProductId, "mã sản phẩm");
            Eq("ms-windows-store://pdp/?ProductId=9N4CWVRK45FF", StoreUpdate.Pages[0], "mở ứng dụng Store trước");
            Eq("https://apps.microsoft.com/detail/9N4CWVRK45FF", StoreUpdate.Pages[1], "rồi trang web");
            Eq(2, StoreUpdate.Pages.Length, "hai chỗ");
        });
        Func<FakeStore, FakeUpdateUi, List<string>, UpdateOutcome> runUpdate = (st, u, counts) => new StoreUpdate(st, u, counts.Add).RunAsync().Result;
        Run("cập nhật: bản không đóng gói không đụng API Store, mở Store", () =>
        {
            var st = new FakeStore { Identity = false }; var u = new FakeUpdateUi(); var counts = new List<string>();
            Eq(UpdateOutcome.OpenedStore, runUpdate(st, u, counts), "kết quả");
            Eq(0, st.Asked + st.Installs, "không gọi API Store");
            Eq(StoreUpdate.StoreAddress, string.Join(" ", u.Opened), "mở ứng dụng Store");
            Eq("update.check update.store", string.Join(" ", counts), "đếm");
            Eq(null, StoreUpdate.Message(UpdateOutcome.OpenedStore, "1.3.1"), "trang Store tự nói");
        });
        Run("cập nhật: bản thật chạy ngoài gói (như trong test) đi đường mở Store", () =>
        {
            var real = StoreUpdate.Real();
            Check(!real.HasIdentity, "tiến trình test không có package identity");
            var u = new FakeUpdateUi(); var counts = new List<string>();
            Eq(UpdateOutcome.OpenedStore, new StoreUpdate(real, u, counts.Add).RunAsync().Result, "kết quả");
            Eq(0, u.Statuses.Count, "không báo «đang kiểm tra»");
        });
        Run("cập nhật: không có ứng dụng Store thì mở trang web; không mở được gì thì báo lỗi", () =>
        {
            var u = new FakeUpdateUi { Fail = { StoreUpdate.StoreAddress } };
            Eq(UpdateOutcome.OpenedStore, runUpdate(new FakeStore { Identity = false }, u, new List<string>()), "trang web");
            Eq(StoreUpdate.WebAddress, u.Opened.Single(), "đã mở trang web");
            u = new FakeUpdateUi { Fail = { StoreUpdate.StoreAddress, StoreUpdate.WebAddress }, Throws = true };
            Eq(UpdateOutcome.NoStore, runUpdate(new FakeStore { Identity = false }, u, new List<string>()), "không mở được (ném lỗi)");
            Check(StoreUpdate.Message(UpdateOutcome.NoStore, "1.3.1").Contains("Thư viện › Nhận bản cập nhật"), "lời báo lỗi chỉ đường");
        });
        Run("cập nhật: đã là bản mới nhất thì báo, không mở gì", () =>
        {
            var st = new FakeStore { Identity = true, Updates = 0 }; var u = new FakeUpdateUi(); var counts = new List<string>();
            Eq(UpdateOutcome.Latest, runUpdate(st, u, counts), "kết quả");
            Eq(StoreUpdate.Checking, u.Statuses.Single(), "báo đang kiểm tra");
            Eq(0, u.Opened.Count + u.Asked + st.Installs, "không mở, không hỏi, không cài");
            Eq("update.check", string.Join(" ", counts), "đếm");
            Check(StoreUpdate.Message(UpdateOutcome.Latest, "1.3.1").Contains("1.3.1"), "lời báo có phiên bản");
        });
        Run("cập nhật: Store lỗi khi kiểm tra thì mở trang Store", () =>
        {
            var st = new FakeStore { Identity = true, CheckThrows = true }; var u = new FakeUpdateUi(); var counts = new List<string>();
            Eq(UpdateOutcome.OpenedStore, runUpdate(st, u, counts), "kết quả");
            Eq(StoreUpdate.StoreAddress, u.Opened.Single(), "mở Store");
            Eq("update.check update.store", string.Join(" ", counts), "đếm");
        });
        Run("cập nhật: có bản mới, thầy cô không đồng ý thì không cài", () =>
        {
            var st = new FakeStore { Identity = true, Updates = 1 }; var u = new FakeUpdateUi { Yes = false };
            Eq(UpdateOutcome.Declined, runUpdate(st, u, new List<string>()), "kết quả");
            Eq(1, u.Asked, "đã hỏi"); Eq(0, st.Installs + u.Owners, "không cài, không mở cửa sổ chủ");
            Eq(null, StoreUpdate.Message(UpdateOutcome.Declined, "1.3.1"), "không cần báo thêm");
        });
        Run("cập nhật: đồng ý thì Store tải và cài; bảng trả lại ngay khi bắt đầu tải", () =>
        {
            var st = new FakeStore { Identity = true, Updates = 2, Result = InstallResult.Completed }; var u = new FakeUpdateUi(); var counts = new List<string>();
            Eq(UpdateOutcome.Installed, runUpdate(st, u, counts), "kết quả");
            Eq(1, st.Installs, "cài một lần");
            Eq(u.Handle, st.Owner, "hộp thoại Store có cửa sổ chủ");
            Eq(0, u.OwnersAtStart, "bắt đầu tải: đã trả bảng cho thầy cô");
            Eq(0, u.Owners, "cửa sổ chủ đã đóng");
            Eq(StoreUpdate.Checking + " | " + StoreUpdate.Downloading, string.Join(" | ", u.Statuses), "báo kiểm tra rồi đang tải");
            Check(StoreUpdate.Downloading.Contains("tự đóng") && StoreUpdate.Question.Contains("mở lại"), "nói trước việc app đóng và mở lại");
            Eq("update.check update.install", string.Join(" ", counts), "đếm");
            Check(StoreUpdate.Message(UpdateOutcome.Installed, "1.3.1").Contains("mở lại"), "báo mở lại");
        });
        Run("cập nhật: huỷ trong Store, Store báo lỗi, hoặc ném lỗi khi cài", () =>
        {
            var st = new FakeStore { Identity = true, Updates = 1, Result = InstallResult.Canceled }; var u = new FakeUpdateUi();
            Eq(UpdateOutcome.Declined, runUpdate(st, u, new List<string>()), "huỷ");
            Eq(0, u.Opened.Count, "huỷ: không mở Store");
            st = new FakeStore { Identity = true, Updates = 1, Result = InstallResult.Failed }; u = new FakeUpdateUi();
            Eq(UpdateOutcome.OpenedStore, runUpdate(st, u, new List<string>()), "Store báo lỗi: mở trang Store");
            st = new FakeStore { Identity = true, Updates = 1, InstallThrows = true }; u = new FakeUpdateUi();
            Eq(UpdateOutcome.OpenedStore, runUpdate(st, u, new List<string>()), "ném lỗi: mở trang Store");
            Eq(0, u.Owners, "ném lỗi: cửa sổ chủ vẫn đóng, bảng dùng lại được");
        });

        // ---------------- zoom: the view (page → screen) ----------------

        Run("phép nhìn: trang → màn hình → trang về đúng chỗ, mọi zoom và dịch", () =>
        {
            var v = new View(); v.SetSize(1920, 1080);
            Check(v.IsIdentity, "mới tạo là 100%");
            foreach (var z in new[] { 1f, 1.25f, 2f, 3.7f, 4f })
            {
                v.Reset(); v.ZoomAt(new PointF(700, 400), z); v.PanBy(-123.5f, 77.25f);
                foreach (var p in new[] { new PointF(0, 0), new PointF(960, 540), new PointF(1919, 1079), new PointF(13.3f, 1000.7f) })
                {
                    var back = v.ToScreen(v.ToPage(p));
                    Near(p.X, back.X, 1e-3, "x ở zoom " + z); Near(p.Y, back.Y, 1e-3, "y ở zoom " + z);
                }
                var r = new RectangleF(100, 200, 300, 50);
                var s = v.ToScreen(r);
                Near(r.Width * v.Zoom, s.Width, 1e-3, "khung rộng theo zoom");
                var rb = v.ToPage(s);
                Near(r.X, rb.X, 1e-3, "khung x"); Near(r.Height, rb.Height, 1e-3, "khung cao");
            }
        });
        Run("phép nhìn: ZoomAt giữ điểm dưới con trỏ, kẹp 100–400%", () =>
        {
            var v = new View(); v.SetSize(1920, 1080);
            var at = new PointF(1500, 300);
            var page = v.ToPage(at);
            v.ZoomAt(at, 2);
            Near(2, v.Zoom, 1e-6, "zoom 2");
            Near(at.X, v.ToScreen(page).X, 1e-3, "x đứng yên"); Near(at.Y, v.ToScreen(page).Y, 1e-3, "y đứng yên");
            var at2 = new PointF(400, 900); var page2 = v.ToPage(at2);
            v.ZoomAt(at2, 1.5f);
            Near(at2.X, v.ToScreen(page2).X, 1e-3, "lần hai x"); Near(at2.Y, v.ToScreen(page2).Y, 1e-3, "lần hai y");
            v.ZoomAt(at, 100);
            Eq(View.MaxZoom, v.Zoom, "không quá 400%");
            v.ZoomAt(at, 0.001f);
            Eq(View.MinZoom, v.Zoom, "không dưới 100%");
            Check(v.IsIdentity, "về 100% thì không còn dịch");
            int ver = v.Version; v.ZoomAt(at, 0.5f); Eq(ver, v.Version, "đã ở 100%: không đổi gì");
        });
        Run("phép nhìn: kéo trang không để lộ chỗ trống", () =>
        {
            var v = new View(); v.SetSize(1600, 900);
            v.PanBy(50, 50);
            Check(v.IsIdentity, "100%: không kéo được");
            v.ZoomAt(new PointF(800, 450), 3);
            foreach (var d in new[] { new PointF(1e5f, 1e5f), new PointF(-1e5f, -1e5f), new PointF(-1e5f, 1e5f), new PointF(37, -12) })
            {
                v.PanBy(d.X, d.Y);
                var tl = v.ToPage(new PointF(0, 0)); var br = v.ToPage(new PointF(1600, 900));
                Check(tl.X >= -1e-3 && tl.Y >= -1e-3, "góc trên trái trong trang");
                Check(br.X <= 1600 + 1e-3 && br.Y <= 900 + 1e-3, "góc dưới phải trong trang");
            }
            v.PanBy(1e5f, 1e5f);
            Eq(0f, v.PanX, "sát mép trái"); Eq(0f, v.PanY, "sát mép trên");
            v.PanBy(-1e5f, -1e5f);
            Near(1600 - 1600 * 3, v.PanX, 1e-2, "sát mép phải"); Near(900 - 900 * 3, v.PanY, 1e-2, "sát mép dưới");
            v.SetSize(1920, 1080);
            Check(v.IsIdentity, "đổi cỡ màn hình: về 100%");
        });

        Func<Bitmap, int, int, Color> pixel = (b, x, y) => b.GetPixel(x, y);
        Func<Stage, Bitmap> paint = sc =>
        {
            sc.Frame(5, 5, 0.016, Clock.Now);
            var b = new Bitmap(sc.W, sc.H, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(b)) sc.Paint(g, new Rectangle(0, 0, sc.W, sc.H));
            return b;
        };
        Func<Bitmap, Bitmap, bool> same = (a, b) =>
        {
            if (a.Width != b.Width || a.Height != b.Height) return false;
            for (int y = 0; y < a.Height; y++) for (int x = 0; x < a.Width; x++) if (a.GetPixel(x, y) != b.GetPixel(x, y)) return false;
            return true;
        };
        Func<string, Stage> zoomStage = board =>
        {
            var sc = new Stage(); sc.RefH = 360; sc.Resize(640, 360); sc.SetBoard(board); sc.Look.Hidden = true;
            sc.BeginStroke(new PointF(100, 100), false);
            for (int i = 1; i <= 30; i++) sc.ExtendStroke(new PointF(100 + i * 10, 100));
            sc.EndAll();
            sc.AddStamp("sao", new PointF(450, 250));
            foreach (var m in sc.Current.Marks) { m.Start = -1000; m.Done = -1000; }
            return sc;
        };
        Run("vẽ ở 100%: giống từng điểm ảnh cách vẽ cũ (giấy + nét, không phép biến đổi)", () =>
        {
            foreach (var board in new[] { "green", "oli", "grid" })
            {
                var sc = zoomStage(board);
                using (var got = paint(sc))
                using (var want = Paper.Make(board, 640, 360, 360))
                {
                    using (var g = Graphics.FromImage(want))
                    {
                        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                        g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.Bilinear;
                        g.SetClip(new Rectangle(0, 0, 640, 360));
                        foreach (var m in sc.Current.Marks) m.Draw(g, 1e9);
                    }
                    Check(same(want, got), "bảng " + board);
                }
                // zoomed in and back: the same picture again
                using (var before = paint(sc))
                {
                    sc.View.ZoomAt(new PointF(300, 200), 2.5f); sc.View.PanBy(-40, 30);
                    using (var zoomed = paint(sc)) Check(!same(before, zoomed), "zoom thì hình khác");
                    sc.View.Reset();
                    using (var after = paint(sc)) Check(same(before, after), "về 100%: như cũ, bảng " + board);
                }
            }
        });
        Run("zoom 2, dịch (−100, −50): nét nằm ở trang × 2 + dịch, giấy kẻ vẫn 1 điểm ảnh", () =>
        {
            var sc = zoomStage("grid");
            sc.View.ZoomAt(PointF.Empty, 2); sc.View.PanBy(-100, -50);
            Near(-100, sc.View.PanX, 1e-4, "dịch x"); Near(-50, sc.View.PanY, 1e-4, "dịch y");
            var ink = sc.Ink;
            var on = sc.ToScreen(new PointF(250, 100));
            Near(400, on.X, 1e-3, "x màn hình"); Near(150, on.Y, 1e-3, "y màn hình");
            using (var b = paint(sc))
            {
                var c = pixel(b, 400, 150);
                Check(Math.Abs(c.R - ink.R) + Math.Abs(c.G - ink.G) + Math.Abs(c.B - ink.B) < 60, "điểm giữa nét có màu mực: " + c);
                var old = pixel(b, 250, 100); Check(old.G > 150, "chỗ nét ở 100% giờ là giấy: " + old);
                // nét dày gấp đôi trên màn hình: đo bề dày ở cột x=400
                int thick = 0; for (int y = 120; y < 180; y++) { var q = pixel(b, 400, y); if (q.R > 120 && q.G < 130) thick++; }
                Near(sc.InkWidth * 2, thick, 3, "bề dày nét × 2");
                // ruled lines on a column between two vertical lines: every run is at most 2 px thick
                int x0 = (int)sc.ToScreen(new PointF(67.5f, 0)).X;   // middle of a square (cells are 15 px): away from vertical lines
                int run = 0, runs = 0, widest = 0;
                for (int y = 0; y < 360; y++)
                {
                    bool line = pixel(b, x0, y) != Color.FromArgb(255, 252, 253, 255);
                    if (line) { run++; widest = Math.Max(widest, run); } else { if (run > 0) runs++; run = 0; }
                }
                Check(widest <= 2, "nét kẻ dày " + widest + " px (cần ≤ 2)");
                Check(runs >= 6, "có các dòng kẻ: " + runs);
            }
        });
        Run("vùng vẽ lại: trang → màn hình qua phép nhìn; đổi phép nhìn = vẽ lại tất cả", () =>
        {
            var sc = zoomStage("white");
            sc.Frame(5, 5, 0.016, Clock.Now);
            sc.View.ZoomAt(PointF.Empty, 2); sc.View.PanBy(-100, -50);
            Eq(new Rectangle(0, 0, 640, 360), sc.Frame(5, 5, 0.016, Clock.Now), "đổi zoom: cả màn hình");
            Check(sc.Frame(5, 5, 0.016, Clock.Now).IsEmpty, "không đổi gì: không vẽ");
            sc.AddStamp("tim", new PointF(120, 80));
            var stamp = sc.Current.Marks.Last();
            var want = sc.View.ToScreen(stamp.Bounds);
            var got = sc.Frame(5, 5, 0.016, Clock.Now);
            Check(got.Contains(Rectangle.Intersect(Rectangle.Round(want), new Rectangle(0, 0, 640, 360))), "vùng vẽ lại chứa dấu trên màn hình");
            Check(got.Width < 640, "chỉ một phần màn hình");
            Near(want.Width, stamp.Bounds.Width * 2, 1e-3, "dấu to gấp đôi trên màn hình");
            // the screen sheet (ink over a slide) is never zoomed
            sc.SetBoard("none");
            Eq(new PointF(30, 40), sc.ToPage(new PointF(30, 40)), "lớp màn hình: trang = màn hình");
        });
        Run("zoom không đổi nét trên trang", () =>
        {
            var sc = zoomStage("oli");
            var pen = (PenMark)sc.BoardPages[0].Marks[0];
            float w0 = pen.Width;
            sc.View.ZoomAt(new PointF(320, 180), 3); sc.View.PanBy(-70, 45);
            using (paint(sc)) { }
            Near(100, pen.Pts[0].X, 0.5, "nét ở toạ độ trang"); Near(100, pen.Pts[0].Y, 0.5, "y");
            Near(w0, pen.Width, 1e-5, "bề rộng nét giữ nguyên");
        });

        // ---- tools through the zoom (YC-009) ----
        Func<string, float, float, float, Stage> atZoom = (board, z, px, py) =>
        {
            var sc = new Stage(); sc.RefH = 360; sc.Resize(640, 360); sc.SetBoard(board); sc.Look.Hidden = true;
            sc.View.ZoomAt(PointF.Empty, z); sc.View.PanBy(px, py);
            return sc;
        };
        Run("vẽ ở zoom 2, dịch (−80, −40): nét nằm dưới con trỏ, mảnh như thường trên màn hình; về 100% vẫn đúng chỗ", () =>
        {
            Check(Stage.NewMarksKeepScreenSize, "mặc định: nét mới giữ cỡ màn hình");
            var sc = atZoom("green", 2, -80, -40);
            Near(-80, sc.View.PanX, 1e-4, "dịch x"); Near(2, sc.PageZoom, 1e-6, "zoom");
            var s0 = new PointF(300, 200); var s1 = new PointF(400, 260);
            sc.BeginStroke(sc.ToPage(s0), false);
            sc.ExtendStroke(sc.ToPage(s1));
            sc.EndAll();
            var pen = (PenMark)sc.Current.Marks.Single();
            Near(190, pen.Pts[0].X, 1e-3, "trang x = (300 + 80) / 2"); Near(120, pen.Pts[0].Y, 1e-3, "trang y = (200 + 40) / 2");
            var back = sc.ToScreen(pen.Pts[1]);
            Near(400, back.X, 1e-3, "nằm dưới con trỏ x"); Near(260, back.Y, 1e-3, "y");
            Near(sc.InkWidth / 2, pen.Width, 1e-5, "độ dày trên trang = InkWidth / z");
            sc.BeginShape("rect", sc.ToPage(new PointF(100, 100)), sc.ToPage(new PointF(200, 150))); sc.EndAll();
            var shape = sc.Current.Marks.OfType<ShapeMark>().Single();
            Near(sc.InkWidth / 2, shape.Width, 1e-5, "hình: InkWidth / z"); Near(90, shape.P0.X, 1e-3, "hình ở toạ độ trang");
            sc.AddStamp("sao", sc.ToPage(new PointF(500, 300)));
            var stamp = sc.Current.Marks.OfType<StampMark>().Single();
            Near(360 * 0.085 / 2, stamp.Size, 1e-3, "dấu: cỡ / z");
            Near(500, sc.ToScreen(stamp.Center).X, 1e-3, "dấu dưới con trỏ");
            // back to 100 %: the marks stay on the page where they were, the line is now half as thick on screen
            sc.View.Reset();
            Near(190, pen.Pts[0].X, 1e-6, "về 100%: nét không dời"); Near(120, sc.ToScreen(pen.Pts[0]).Y, 1e-6, "màn hình = trang");
            Near(sc.InkWidth / 2, pen.Width, 1e-5, "độ dày giữ nguyên trên trang");
            // at 100 % new marks are exactly as before
            Eq(1f, sc.NewMarkScale, "100%: hệ số đúng 1");
            sc.BeginStroke(new PointF(10, 10), false); sc.ExtendStroke(new PointF(40, 10)); sc.EndAll();
            Eq(sc.InkWidth, ((PenMark)sc.Current.Marks.Last()).Width, "100%: độ dày y như cũ");
            // the screen sheet (ink over a slide) is never zoomed
            var sc2 = atZoom("green", 2, -80, -40); sc2.SetBoard("none");
            Eq(1f, sc2.NewMarkScale, "lớp màn hình: không đổi cỡ");
        });
        Run("khăn lau ở zoom 2: vòng lau cỡ màn hình, trên trang bán kính r / z", () =>
        {
            Func<float, Stage> make = z =>
            {
                var sc = atZoom("white", z, 0, 0);
                sc.View.Reset();
                foreach (var y in new[] { 100f, 140f }) { sc.BeginStroke(new PointF(50, y), false); sc.ExtendStroke(new PointF(250, y)); sc.EndAll(); }
                sc.View.ZoomAt(PointF.Empty, z);
                sc.Look.EraserRadius = 20;   // screen pixels
                return sc;
            };
            var a = make(2);
            a.EraseAt(a.ToPage(a.ToScreen(new PointF(150, 115)))); a.EndAll();
            Eq(2, a.Current.Marks.Count, "z=2: cách nét 15 trên trang > 20/2 + nửa nét: không xoá");
            a.EraseAt(new PointF(150, 108)); a.EndAll();
            Eq(1, a.Current.Marks.Count, "z=2: cách 8: xoá đúng nét trên");
            Near(140, ((PenMark)a.Current.Marks[0]).Pts[0].Y, 1e-6, "còn nét dưới");
            a.Undo();
            Eq(2, a.Current.Marks.Count, "Hoàn tác lấy lại nét đã lau");
            var b = make(1);
            b.EraseAt(new PointF(150, 115)); b.EndAll();
            Eq(1, b.Current.Marks.Count, "100%: cách 15 < 20: xoá như cũ");
        });
        Run("ảnh ở zoom 2: đặt vừa màn hình, núm xoay và góc bấm theo cỡ màn hình", () =>
        {
            var sc = atZoom("white", 2, 0, 0);
            var im = PictureMark.FromBytes(Png(400, 300));
            sc.Pictures.Begin(im, sc.ToPage(new PointF(200, 180)));
            sc.Pictures.Drop(sc.ToPage(new PointF(200, 180)));
            Near(100, im.Center.X, 1e-3, "tâm ở toạ độ trang"); Near(90, im.Center.Y, 1e-3, "y");
            Near(144, im.Size.Width, 0.5, "vừa 55% × 60% màn hình: 108 cao trên trang → 216 trên màn hình");
            // knob: Stem (28 px) above the top edge on screen = 14 page units
            float top = im.Center.Y - im.Size.Height / 2;
            sc.Pictures.Grab(new PointF(100, top - 14)); Eq("rotate", sc.Pictures.Grip, "núm xoay cỡ màn hình");
            sc.Pictures.Drag(new PointF(100 + 50, 90), false);
            Near(90, im.Angle, 0.5, "kéo núm sang phải: xoay 90°");
            sc.Pictures.Release(); sc.Undo();
            Near(0, im.Angle, 1e-3, "Hoàn tác xoay");
            sc.Pictures.Choose(im);
            sc.Pictures.Grab(new PointF(100, top - 28)); Check(sc.Pictures.Grip != "rotate", "chỗ núm ở 100% không còn là núm khi zoom 2");
            sc.Pictures.Release();
            sc.Pictures.Choose(im);
            sc.Pictures.Grab(new PointF(im.Center.X + im.Size.Width / 2 + 4, im.Center.Y + im.Size.Height / 2 + 4));
            Eq("scale", sc.Pictures.Grip, "góc: lệch (4, 4) trang = 11 điểm ảnh, trong tầm 9 × 1,6");
            sc.Pictures.Release();
            // at 100 % the knob is where it always was (28 page = screen pixels above the edge)
            sc.View.Reset();
            sc.Pictures.Choose(im);
            sc.Pictures.Grab(new PointF(100, top - 28)); Eq("rotate", sc.Pictures.Grip, "100%: núm như cũ");
            sc.Pictures.Release();
        });
        Run("gõ chữ ở zoom 2: dòng chữ ở chỗ bấm trên trang, cỡ chữ / z, dòng sau xuống đúng một dòng", () =>
        {
            var sc = atZoom("green", 2, -80, -40);
            float px = 40 * sc.NewMarkScale;   // what the app passes: TypingPx = screen size × NewMarkScale
            var click = sc.ToPage(new PointF(300, 200));
            float y = sc.SnapToLine(click.Y, px);
            float step = px * 1.3f;
            Check(y <= click.Y + 1e-3 && click.Y - y < step, "dòng kẻ ngay trên chỗ bấm (trang)");
            sc.Caret = new PointF(click.X, y);
            sc.ShowTyping("Chữ nhỏ", "mali", px);
            sc.CommitTyping();
            var line = sc.Current.Marks.OfType<TextMark>().Single();
            Near(20, line.Px, 1e-4, "cỡ chữ trên trang = 40 / 2");
            Near(190, line.Pos.X, 1e-3, "đầu dòng ở chỗ bấm"); Near(300, sc.ToScreen(line.Pos).X, 1e-3, "trên màn hình dưới con trỏ");
            Near(y + line.LineHeight, sc.Caret.Y, 1e-3, "con trỏ gõ xuống một dòng trên trang");
            sc.StopTyping();
        });
        Run("nét vẽ ở zoom: lưu ở toạ độ trang, không đổi khi về 100 %; Vẽ tạm vẫn mờ đi", () =>
        {
            var sc = atZoom("oli", 3, -200, -100);
            sc.BeginStroke(sc.ToPage(new PointF(100, 100)), false);
            for (int i = 1; i <= 20; i++) sc.ExtendStroke(sc.ToPage(new PointF(100 + i * 10, 120)));
            sc.EndAll();
            sc.AddStamp("tim", sc.ToPage(new PointF(400, 200)));
            sc.View.Reset();
            var pen = (PenMark)sc.BoardPages[0].Marks[0];
            Near(sc.InkWidth / 3, pen.Width, 0.05, "nét mảnh như lúc vẽ ở zoom 3");
            Near((100 + 200) / 3f, pen.Pts[0].X, 0.5, "toạ độ trang");
            // a "Vẽ tạm" line drawn while zoomed fades and goes as usual
            var t = atZoom("green", 2, 0, 0);
            t.VanishAfter = 0.1;
            t.BeginStroke(t.ToPage(new PointF(50, 50)), false, true); t.ExtendStroke(t.ToPage(new PointF(90, 50))); t.EndAll();
            Eq(1, t.Current.Marks.Count, "Vẽ tạm có trên trang");
            foreach (var m in t.Current.Marks) m.Done = Clock.Now - 5;
            t.Frame(5, 5, 0.016, Clock.Now);
            Eq(0, t.Current.Marks.Count, "Vẽ tạm đã mờ hết");
        });

        // ---- the frozen screen (YC-012) ----
        // a made-up picture of the screen: 8 x 8 blocks of different colours, opaque
        Func<int, int, Bitmap> fakeShot = (w, h) =>
        {
            var b = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) b.SetPixel(x, y, Color.FromArgb(255, (x / 8 * 23) % 256, (y / 8 * 41) % 256, 90));
            return b;
        };
        Func<Stage> screenStage = () => { var sc = new Stage(); sc.RefH = 90; sc.Resize(160, 90); sc.Look.Hidden = true; return sc; };
        Run("phóng màn hình: trang đứng hình là tấm riêng; nét cũ mang theo; thoát thì bỏ ảnh, nét về màn hình thật (YC-042), không vào bài/tự lưu/xuất", () =>
        {
            var sc = screenStage();
            sc.SetBoard("green"); sc.BeginStroke(new PointF(10, 10), false); sc.ExtendStroke(new PointF(60, 10)); sc.EndAll(); sc.SetBoard("none");
            sc.BeginStroke(new PointF(20, 80), false); sc.ExtendStroke(new PointF(70, 80)); sc.EndAll();
            var onScreen = sc.Book.Screen.Marks.Single();
            var shot = fakeShot(160, 90);
            sc.Freeze(shot);
            var frozen = sc.Book.Frozen;
            Check(frozen != null && ReferenceEquals(frozen, sc.Current), "đang vẽ trên trang đứng hình");
            Check(sc.Book.Zoomable && !sc.Book.OnBoard, "zoom được, không phải bảng");
            Check(ReferenceEquals(shot, frozen.Backdrop), "ảnh đúng cỡ giữ nguyên");
            Check(frozen.Marks.Contains(onScreen), "nét đã viết trên màn hình hiện trên ảnh");
            Eq(1, sc.Book.Pages.Count, "trang bài không thêm"); Check(!sc.Book.Pages.Contains(frozen), "không nằm trong trang bài");
            Check(!sc.CanUndo, "lịch sử của trang đứng hình bắt đầu trống");
            sc.View.ZoomAt(PointF.Empty, 2);
            sc.BeginStroke(sc.ToPage(new PointF(40, 40)), false); sc.ExtendStroke(sc.ToPage(new PointF(100, 40))); sc.EndAll();
            var drawn = (PenMark)frozen.Marks.Last();
            Near(20, drawn.Pts[0].X, 1e-3, "nét ở toạ độ ảnh"); Near(sc.InkWidth / 2, drawn.Width, 1e-5, "nét mới giữ cỡ màn hình (InkWidth / z)");
            sc.AddStamp("sao", sc.ToPage(new PointF(120, 60)));
            // the board's pages hold only the board's own marks
            Eq(1, sc.BoardPages.Count, "trang bảng: một trang"); Eq(1, sc.BoardPages[0].Marks.Count, "trang bảng: chỉ nét của bảng");
            Check(sc.Book.Pages.All(p => !p.Marks.Contains(drawn)), "nét trên ảnh không vào bài");
            // out: the live screen at 100 %, the picture's memory back, its marks gone
            Check(sc.Unfreeze(), "thoát phóng");
            Check(sc.Book.Frozen == null && ReferenceEquals(sc.Current, sc.Book.Screen), "về lớp màn hình");
            Check(sc.View.IsIdentity && sc.PageZoom == 1 && sc.NewMarkScale == 1, "về 100%");
            Throws<ArgumentException>(() => { var gone = shot.Width; }, "ảnh chụp đã giải phóng");
            Eq(3, sc.Book.Screen.Marks.Count, "nét cũ + nét và dấu vẽ lúc phóng"); Check(sc.Book.Screen.Marks.Contains(onScreen) && sc.Book.Screen.Marks.Contains(drawn), "nét vẽ lúc phóng ở lại (YC-042)");
            Check(sc.Book.Pages.All(p => !p.Marks.Contains(drawn)), "vẫn không vào bài");
            Check(!sc.Unfreeze(), "thoát lần nữa: không có gì");
            using (var b = paint(sc)) Eq(0, (int)pixel(b, 150, 5).A, "màn hình thật: chỗ không vẽ lại trong suốt");
        });
        Run("phóng màn hình: 100% trùng từng điểm ảnh; zoom 2 phóng đúng chỗ; nét dính vào ảnh khi kéo", () =>
        {
            var sc = screenStage();
            using (var want = fakeShot(160, 90))
            {
                sc.Freeze(fakeShot(160, 90));
                using (var got = paint(sc)) Check(same(want, got), "100%: khung hình giống hệt ảnh chụp");
                sc.View.ZoomAt(PointF.Empty, 2); sc.View.PanBy(-40, -20);
                using (var got = paint(sc))
                {
                    foreach (var p in new[] { new Point(52, 36), new Point(30, 12), new Point(90, 50), new Point(21, 44) })
                    {
                        var s = sc.ToScreen(new PointF(p.X, p.Y));
                        Eq(want.GetPixel(p.X, p.Y), got.GetPixel((int)s.X, (int)s.Y), "điểm ảnh " + p + " ở zoom 2");
                    }
                    Check(got.GetPixel(0, 0).A == 255 && got.GetPixel(159, 89).A == 255, "mép không trong suốt");
                }
                sc.BeginStroke(sc.ToPage(new PointF(60, 50)), false); sc.ExtendStroke(sc.ToPage(new PointF(120, 50))); sc.EndAll();
                foreach (var m in sc.Current.Marks) { m.Start = -1000; m.Done = -1000; }
                var pen = (PenMark)sc.Current.Marks.Single();
                var under = pen.Pts[0];   // the picture point under the start of the line
                sc.View.PanBy(30, 10);
                var s0 = sc.ToScreen(under);
                Near(90, s0.X, 1e-3, "kéo: nét đi theo ảnh x"); Near(60, s0.Y, 1e-3, "y");
                using (var got = paint(sc))
                {
                    var c = got.GetPixel((int)s0.X + 10, (int)s0.Y);
                    var ink = sc.Ink;
                    Check(Math.Abs(c.R - ink.R) + Math.Abs(c.G - ink.G) + Math.Abs(c.B - ink.B) < 60, "nét vẽ ở chỗ mới: " + c);
                    var q = sc.ToScreen(new PointF(60, 20));
                    Eq(want.GetPixel(60, 20), got.GetPixel((int)q.X, (int)q.Y), "ảnh cũng dời đúng chừng ấy");
                }
            }
        });
        Run("phóng màn hình: ảnh khác cỡ được co vừa; mở bảng, đổi màn hình, mở bài, tắt app thì tự thoát; nét không mờ dần", () =>
        {
            var sc = screenStage();
            sc.Freeze(fakeShot(320, 180));
            Eq(160, sc.Book.Frozen.Backdrop.Width, "co vừa rộng"); Eq(90, sc.Book.Frozen.Backdrop.Height, "cao");
            sc.BeginStroke(new PointF(10, 10), false); sc.ExtendStroke(new PointF(50, 10)); sc.EndAll();
            foreach (var m in sc.Current.Marks) { m.Start = -1000; m.Done = -1000; }
            sc.Frame(5, 5, 0.016, Clock.Now);
            Eq(1, sc.Current.Marks.Count, "trên ảnh nét không tự mờ");
            sc.View.ZoomAt(new PointF(80, 45), 3);
            sc.SetBoard("green");
            Check(sc.Book.Frozen == null && sc.Book.OnBoard && sc.View.IsIdentity, "mở bảng: thoát phóng, bảng ở 100%");
            Eq(0, sc.Current.Marks.Count, "bảng không nhận nét của ảnh"); Eq(1, sc.Book.Screen.Marks.Count, "nét của ảnh chờ trên lớp màn hình (YC-042)");
            sc.SetBoard("none");
            sc.Freeze(fakeShot(160, 90)); sc.Resize(200, 100, true);
            Check(sc.Book.Frozen == null, "đổi cỡ màn hình: thoát");
            sc.Freeze(fakeShot(200, 100)); sc.LoadPages(new List<Sheet> { new Sheet() }, "green");
            Check(sc.Book.Frozen == null, "mở bài: thoát");
            sc.SetBoard("none"); sc.Freeze(fakeShot(200, 100)); sc.ClearScreen();
            Check(sc.Book.Frozen == null, "tắt app (xoá lớp màn hình): thoát");
        });
        // YC-042: going back to 100 % (−, %, the wheel, two fingers) or leaving with Esc / «Thoát phóng» keeps the ink
        foreach (var way in new[] { "−", "%", "lăn chuột", "Esc" })
        {
            string how = way;
            Run("YC-042: phóng màn hình, vẽ, về 100% bằng " + how + ": nét ở lại trên màn hình thật, đúng từng điểm ảnh", () =>
            {
                var sc = screenStage();
                sc.BeginStroke(new PointF(20, 80), false); sc.ExtendStroke(new PointF(70, 80)); sc.EndAll();
                var before = sc.Book.Screen.Marks.Single();
                var shot = fakeShot(160, 90);
                using (var want = fakeShot(160, 90))
                {
                    sc.Freeze(shot);
                    var zs = new ZoomControl(() => sc.View) { BeforeChange = sc.EndAll };
                    var mid = new PointF(80, 45);
                    if (how == "lăn chuột") Check(zs.Wheel(2 * ZoomControl.Notch, new PointF(50, 30)), "lăn lên: phóng");
                    else { Check(zs.In(mid), "+"); zs.In(mid); }
                    Check(zs.Zoomed, "đang phóng");
                    float z = sc.PageZoom;
                    sc.BeginStroke(sc.ToPage(new PointF(30, 40)), false); sc.ExtendStroke(sc.ToPage(new PointF(110, 40))); sc.EndAll();
                    sc.AddStamp("sao", sc.ToPage(new PointF(120, 60)));
                    var drawn = (PenMark)sc.Current.Marks[1];
                    var pts = drawn.Pts.ToArray();
                    foreach (var m in sc.Current.Marks) { m.Start = -1000; m.Done = -1000; }
                    Bitmap seen = null;
                    if (how == "−") { int n = 0; while (zs.Zoomed && n++ < 50) zs.Out(mid); }
                    else if (how == "%") Check(zs.Reset(), "%: về 100%");
                    else if (how == "lăn chuột") { int n = 0; while (zs.Zoomed && n++ < 50) zs.Wheel(-ZoomControl.Notch, new PointF(50, 30)); }
                    if (how != "Esc")
                    {
                        Check(!zs.Zoomed && sc.Book.Frozen != null, "100%, ảnh còn (App thoát ngay sau đó)");
                        seen = paint(sc);   // what the class saw on the picture at 100 %
                    }
                    Check(sc.Unfreeze(), "thoát phóng (App: Zoomed() / Esc / «Thoát phóng»)");
                    Check(sc.Book.Frozen == null && ReferenceEquals(sc.Current, sc.Book.Screen) && sc.View.IsIdentity, "về màn hình thật ở 100%");
                    Throws<ArgumentException>(() => { var gone = shot.Width; }, "ảnh chụp đã giải phóng");
                    Eq(3, sc.Book.Screen.Marks.Count, "nét cũ + nét và dấu vẽ lúc phóng");
                    Check(sc.Book.Screen.Marks.Contains(before) && sc.Book.Screen.Marks.Contains(drawn), "giữ cả nét cũ lẫn nét mới");
                    for (int i = 0; i < pts.Length; i++) Eq(pts[i], drawn.Pts[i], "toạ độ nét không đổi (ảnh = màn hình ở 100%)");
                    Near(sc.InkWidth / z, drawn.Width, 1e-4, "độ dày như thấy ở 100%");
                    using (var live = paint(sc))
                    {
                        var ink = sc.Ink;
                        var p = new PointF((pts[0].X + pts[pts.Length - 1].X) / 2, pts[0].Y);
                        var c = live.GetPixel((int)p.X, (int)p.Y);
                        Check(c.A > 200 && Math.Abs(c.R - ink.R) + Math.Abs(c.G - ink.G) + Math.Abs(c.B - ink.B) < 60, "nét ở đúng chỗ trên màn hình thật: " + c);
                        Eq(0, (int)live.GetPixel(150, 5).A, "chỗ không vẽ vẫn trong suốt");
                        if (seen != null)
                            using (seen)
                            {
                                // the live ink layer over the real screen (= the picture) looks like the picture did at 100 %
                                int inked = 0, off = 0;
                                for (int y = 0; y < 90; y++) for (int x = 0; x < 160; x++)
                                {
                                    var a = seen.GetPixel(x, y); var b0 = want.GetPixel(x, y); var l = live.GetPixel(x, y);
                                    float k = l.A / 255f;
                                    int r = (int)Math.Round(l.R * k + b0.R * (1 - k)), g = (int)Math.Round(l.G * k + b0.G * (1 - k)), bl = (int)Math.Round(l.B * k + b0.B * (1 - k));
                                    if (Math.Abs(a.R - b0.R) + Math.Abs(a.G - b0.G) + Math.Abs(a.B - b0.B) > 24) inked++;
                                    if (Math.Abs(a.R - r) + Math.Abs(a.G - g) + Math.Abs(a.B - bl) > 24) off++;
                                }
                                Check(inked > 50, "có nét trên ảnh: " + inked);
                                Check(off * 50 <= inked, "lớp vẽ chồng lên màn hình giống ảnh lúc 100%: lệch " + off + " / " + inked + " điểm ảnh");
                            }
                    }
                    // one Ctrl+Z takes back what the zoom added; Ctrl+Y puts it back
                    Check(sc.CanUndo, "hoàn tác được");
                    sc.Undo();
                    Check(sc.Book.Screen.Marks.SequenceEqual(new Mark[] { before }), "Ctrl+Z: về như trước khi phóng");
                    sc.Redo();
                    Eq(3, sc.Book.Screen.Marks.Count, "Ctrl+Y: nét lúc phóng trở lại");
                }
            });
        }
        Run("YC-042: nét «Vẽ tạm» vẽ lúc phóng vẫn mờ dần sau khi về màn hình thật; nét xoá lúc phóng không quay lại", () =>
        {
            var sc = screenStage();
            sc.VanishAfter = 0.1;
            sc.BeginStroke(new PointF(20, 80), false); sc.ExtendStroke(new PointF(70, 80)); sc.EndAll();
            var old = sc.Book.Screen.Marks.Single();
            sc.Freeze(fakeShot(160, 90));
            var zs = new ZoomControl(() => sc.View) { BeforeChange = sc.EndAll };
            zs.In(new PointF(80, 45));
            sc.BeginStroke(sc.ToPage(new PointF(30, 40)), false, true); sc.ExtendStroke(sc.ToPage(new PointF(110, 40))); sc.EndAll();
            var temp = sc.Current.Marks.Last();
            Check(temp.Temporary, "nét Vẽ tạm");
            sc.Current.Remove(new[] { old });   // erased while zoomed
            zs.Reset(); sc.Unfreeze();
            Check(sc.Book.Screen.Marks.SequenceEqual(new[] { temp }), "chỉ còn nét Vẽ tạm; nét đã xoá không quay lại");
            temp.Done = Clock.Now - 5;
            sc.Frame(5, 5, 0.016, Clock.Now);
            Eq(0, sc.Book.Screen.Marks.Count, "Vẽ tạm đã mờ hết như nét thường trên màn hình");
        });
        Run("YC-042: phóng trang bảng, vẽ, bấm % về 100%: nét ở đúng toạ độ trang và đúng chỗ trên màn hình", () =>
        {
            var sc = new Stage(); sc.RefH = 90; sc.Resize(160, 90); sc.Look.Hidden = true; sc.SetBoard("green");
            var zs = new ZoomControl(() => sc.View) { BeforeChange = sc.EndAll };
            zs.In(new PointF(40, 30)); zs.In(new PointF(40, 30));
            var page = sc.ToPage(new PointF(30, 40));
            var page2 = sc.ToPage(new PointF(110, 40));
            sc.BeginStroke(page, false); sc.ExtendStroke(page2); sc.EndAll();
            foreach (var m in sc.Current.Marks) { m.Start = -1000; m.Done = -1000; }
            Check(zs.Reset(), "%: về 100%");
            var pen = (PenMark)sc.Current.Marks.Single();
            Eq(page, pen.Pts[0], "toạ độ trang giữ nguyên");
            Check(sc.View.IsIdentity, "100%: màn hình = trang");
            using (var b = paint(sc))
            {
                var c = b.GetPixel((int)((page.X + page2.X) / 2), (int)page.Y);
                var ink = sc.Ink;
                Check(Math.Abs(c.R - ink.R) + Math.Abs(c.G - ink.G) + Math.Abs(c.B - ink.B) < 60, "nét hiện ở toạ độ trang: " + c);
            }
        });
        Run("nút zoom ngoài bảng (Gọn và Đầy đủ): + là «Phóng màn hình»; đứng hình có tay kéo và «Thoát phóng»; thu gọn thì không", () =>
        {
            Func<bool, float, bool, BarState> screenBar = (full, zm, frozen) => { var s = bar(false, "draw"); s.Zoomable = true; s.Zoom = zm; s.Frozen = frozen; s.Full = full; return s; };
            foreach (var full in new[] { false, true })
            {
                var row = BarLayout.Bar(screenBar(full, 1, false));
                var ids = buttonIds(row);
                Eq("board zoom:out zoom:reset zoom:in", string.Join(" ", ids.Skip(ids.IndexOf("board")).Take(4)), "ngay sau nút Bảng" + (full ? " (Đầy đủ)" : ""));
                var plus = row.First(b => b.Id == "zoom:in");
                Eq("Phóng màn hình", plus.Label, "nhãn +"); Eq("Chụp lại màn hình đang chiếu để phóng to và khoanh vẽ", plus.Tip, "tip +"); Check(!plus.Off, "+ bật");
                Check(row.First(b => b.Id == "zoom:out").Off, "− tắt ở màn hình thật");
                Check(!ids.Contains("tool:pan") && !ids.Contains("zoom:exit"), "chưa phóng: không tay kéo, không Thoát phóng");
                row = BarLayout.Bar(screenBar(full, 2, true));
                ids = buttonIds(row);
                Check(ids.Contains("tool:pan") && ids.Contains("zoom:exit"), "đứng hình: tay kéo + Thoát phóng");
                Eq("Thoát phóng", row.First(b => b.Id == "zoom:exit").Label, "nhãn");
                Eq("100% · bấm để thoát phóng", row.First(b => b.Id == "zoom:reset").Tip, "% = thoát");
                Eq("Phóng to", row.First(b => b.Id == "zoom:in").Label, "đứng hình: + phóng tiếp");
                Check(row.Where(b => b.Id != null && (b.Id.StartsWith("zoom:") || b.Id == "tool:pan")).All(b => b.Group == BarLayout.ZoomGroup), "cùng nhóm zoom");
            }
            var collapsed = screenBar(false, 2, true); collapsed.Collapsed = true;
            Check(!buttonIds(BarLayout.Bar(collapsed)).Any(id => id.StartsWith("zoom:")), "thu gọn: không có");
            // the compact bar on the screen keeps its tools, and with the zoom group it still fits like on the board
            Func<List<ToolButton>, int> tools = r => counted(r) - r.Count(b => b.Group == BarLayout.ZoomGroup);
            Check(tools(BarLayout.Bar(screenBar(false, 2, true))) <= 12, "không thêm nút công cụ");
            var wide = screenBar(false, 2.5f, true); wide.Tool = "vanish"; wide.Pen = "vanish";
            int w = Toolbar.NaturalWidth(BarLayout.Bar(wide), true);
            Check(w <= 1440 - 24, "vừa màn 1440 px: " + w);
            Check((1280 - 24) / (double)w >= 0.88, "màn 1280 px: thu nhỏ không quá 12%: " + w);
        });
        Run("đứng hình: phím bấm xuyên (Alt) không cho chuột, lăn xuống chỗ bị che; Ctrl+lăn: chỉ phóng khi đủ một nấc", () =>
        {
            var seen = new List<GateEvent>();
            var gate = new ClickGate { Capturing = true, WheelZooms = true, BypassProbe = () => true, KeyProbe = vk => vk == Win32.Vk.Ctrl, Report = e => seen.Add(e) };
            Check(!gate.Decide(Win32.Wm.LButtonDown, false, new POINT(10, 10)), "chưa đứng hình: Alt cho bấm xuyên");
            gate.Decide(Win32.Wm.LButtonUp, false, new POINT(10, 10));
            Check(!gate.Decide(ClickGate.WmMouseWheel, false, new POINT(10, 10), 120u << 16), "chưa đứng hình: giữ Alt thì lăn đi xuống");
            gate.NoBypass = true;
            Check(gate.Decide(Win32.Wm.LButtonDown, false, new POINT(10, 10)), "đứng hình: Alt không cho xuyên, phấn nhận");
            Eq(GateKind.Down, seen.Last().Kind, "báo nhấn");
            Check(gate.Decide(Win32.Wm.LButtonUp, false, new POINT(10, 10)), "buông");
            Check(gate.Decide(ClickGate.WmMouseWheel, false, new POINT(10, 10), 120u << 16), "đứng hình: Ctrl+lăn vẫn của Phấn Trắng khi giữ Alt");
            // the live screen asks for whole notches first, so a touchpad's small turn freezes nothing
            var v = new View(); v.SetSize(160, 90);
            var z = new ZoomControl(() => v);
            Eq(0, z.Gather(40), "1/3 nấc"); Eq(0, z.Gather(40), "2/3 nấc"); Eq(1, z.Gather(40), "đủ một nấc");
            Eq(0, z.Gather(-30), "lùi nhỏ"); Eq(-1, z.Gather(-90), "đủ một nấc lùi");
            bool busy = true; z.Busy = () => busy;
            Eq(0, z.Gather(240), "đang vẽ: bỏ qua");
            busy = false;
            Check(z.ZoomBy(1, new PointF(80, 45)), "phóng một nấc"); Near(1.25, v.Zoom, 1e-6, "×1,25");
            Check(!z.ZoomBy(0, new PointF(80, 45)), "không nấc: không đổi");
        });



        // ---- toolbar on its own monitor (YC-003) ----
        Func<int, int, int, int, double, ScreenInfo> mon = (l, t, r, b, sc) => new ScreenInfo { Bounds = new RECT(l, t, r, b), Work = new RECT(l, t, r, b - 40), Scale = sc };
        var mainMon = mon(0, 0, 1920, 1080, 1);              // the main monitor (at 0,0)
        var leftMon = mon(-2560, -360, 0, 1080, 1.5);        // a projector left of and higher than the main one, 150 %
        var rightMon = mon(1920, 0, 3200, 800, 1);
        var three = new[] { mainMon, leftMon, rightMon };
        Func<int, int, ScreenInfo> at3 = (x, y) => BarPlace.Nearest(three, x, y);
        Run("thanh công cụ: khoá màn hình lưu và đọc lại được (cả toạ độ âm)", () =>
        {
            Eq("-2560,-360,0,1080", BarPlace.Key(leftMon.Bounds), "khoá");
            RECT r;
            Check(BarPlace.TryParse(BarPlace.Key(leftMon.Bounds), out r) && r.SameAs(leftMon.Bounds), "đọc lại khoá âm");
            Check(BarPlace.TryParse(" 1920, 0, 3200 ,800", out r) && r.SameAs(rightMon.Bounds), "có dấu cách");
            foreach (var bad in new[] { null, "", "1,2,3", "a,b,c,d", "10,0,5,100", "0,0,100,0" })
                Check(!BarPlace.TryParse(bad, out r), "khoá hỏng: " + bad);
        });
        Run("thanh công cụ: thả ở đâu thì thuộc màn hình đó (Nearest như MonitorFromPoint)", () =>
        {
            Check(at3(2500, 400).Bounds.SameAs(rightMon.Bounds), "giữa màn hình phải");
            Check(at3(-1000, -200).Bounds.SameAs(leftMon.Bounds), "màn hình trái, toạ độ âm");
            Check(at3(-1, 0).Bounds.SameAs(leftMon.Bounds), "mép ranh giới trái");
            Check(at3(0, 0).Bounds.SameAs(mainMon.Bounds), "gốc toạ độ = màn hình chính");
            Check(at3(2500, 900).Bounds.SameAs(rightMon.Bounds), "dưới màn hình phải thấp hơn: gần nhất");
        });
        Run("thanh công cụ: màn hình đã lưu còn cắm thì về đúng màn hình đó, tháo thì về màn hình chính", () =>
        {
            Check(BarPlace.Find(leftMon.Bounds, at3).Bounds.SameAs(leftMon.Bounds), "còn cắm");
            Check(BarPlace.Find(rightMon.Bounds, at3).Bounds.SameAs(rightMon.Bounds), "còn cắm (phải)");
            var two = new[] { mainMon, rightMon };   // the projector was unplugged
            Func<int, int, ScreenInfo> at2 = (x, y) => BarPlace.Nearest(two, x, y);
            Check(BarPlace.Find(leftMon.Bounds, at2).Bounds.SameAs(mainMon.Bounds), "đã tháo → màn hình chính");
            Check(!BarPlace.SavedOn(BarPlace.Key(leftMon.Bounds), mainMon.Bounds), "vị trí của màn hình đã tháo không áp lên màn hình chính (giữa-đáy)");
            // the main monitor itself unplugged and another one became main (now at 0,0)
            var only = new[] { mon(0, 0, 1280, 720, 1) };
            Check(BarPlace.Find(rightMon.Bounds, (x, y) => BarPlace.Nearest(only, x, y)).Bounds.SameAs(only[0].Bounds), "chỉ còn một màn hình");
            // the same monitor at another resolution keeps the bar and its saved place
            var bigger = mon(1920, 0, 4480, 1440, 1.25);
            var res = new[] { mainMon, leftMon, bigger };
            Check(BarPlace.Find(rightMon.Bounds, (x, y) => BarPlace.Nearest(res, x, y)).Bounds.SameAs(bigger.Bounds), "đổi độ phân giải: vẫn màn hình đó");
            Check(BarPlace.SavedOn(BarPlace.Key(rightMon.Bounds), bigger.Bounds), "đổi độ phân giải: giữ vị trí");
            Check(BarPlace.SavedOn("", mainMon.Bounds) && BarPlace.SavedOn(null, leftMon.Bounds), "cài đặt cũ chưa có khoá: giữ vị trí");
        });
        Run("thanh công cụ: kéo qua ranh giới không bị kẹp ở mép màn hình cũ", () =>
        {
            // a bar 900 px wide whose tray fills the buffer, dragged from the main monitor to the left one
            int w = 900, start = 500, dx = -1600;
            int onMain = BarPlace.Clamp(start + dx, mainMon.Work.Left, mainMon.Work.Right, 0, w);
            Eq(4, onMain, "cách cũ (kẹp trong màn hình cũ)");
            int onLeft = BarPlace.Clamp(start + dx, leftMon.Work.Left, leftMon.Work.Right, 0, w);
            Eq(-1100, onLeft, "theo con trỏ sang màn hình trái");
            Eq(-2556, BarPlace.Clamp(-9000, leftMon.Work.Left, leftMon.Work.Right, 0, w), "mép trái màn hình âm");
            Eq(-4 - w, BarPlace.Clamp(5000, leftMon.Work.Left, leftMon.Work.Right, 0, w), "mép phải màn hình âm");
        });
        Run("thanh công cụ: DPI khác nhau, tay cầm vẫn dưới con trỏ và vị trí lưu nằm trong màn hình", () =>
        {
            // grabbed 300 px right of the bar's left edge at 100 %; dropped on the 150 % monitor the bar is 1.5× wider
            Eq(-1000 - 450, BarPlace.Regrip(-1000, -1300, 1, 1.5), "tay cầm giữ đúng tỉ lệ");
            Eq(-1300, BarPlace.Regrip(-1000, -1300, 1, 1), "cùng DPI: không đổi");
            Eq(-1300, BarPlace.Regrip(-1000, -1300, 0, 1.5), "k cũ hỏng: không đổi");
            Near(-0.25, BarPlace.Ratio(-640, 2560), 1e-9, "tỉ lệ dịch");
            Near(1, BarPlace.Ratio(9000, 2560), 1e-9, "tỉ lệ kẹp ≤ 1");
            Near(0, BarPlace.Ratio(10, 0), 1e-9, "vùng rỗng");
            Check(!BarPlace.Same(leftMon, mon(-2560, -360, 0, 1080, 1)), "cùng khung khác DPI là khác");
            Check(BarPlace.Same(leftMon, mon(-2560, -360, 0, 1080, 1.5)), "giống hệt");
        });
        Console.WriteLine("\nÂm thanh (YC-020)");
        Run("chỉ còn tiếng có nghĩa: tách, chuông, ting, cộng điểm; không còn tiếng chạm", () =>
        {
            string folder = Path.Combine(Tmp, "caidat-tieng");
            Directory.CreateDirectory(folder);
            Settings.Dir = folder;
            var heard = new List<string>();
            Action<string> listen = n => heard.Add(n);
            Sounds.Played += listen;
            try
            {
                Settings.Load();
                Check(Settings.Sound, "mặc định bật");
                var s = new Sounds();
                s.StampSound(); s.Bell(); s.Ting(); s.Point();
                Eq("stamp bell ting point", string.Join(" ", heard), "các tiếng");
                Check(typeof(Sounds).GetMethod("Tap") == null, "không còn hàm tiếng chạm");
                heard.Clear();
                Settings.Sound = false;
                s.StampSound(); s.Bell(); s.Ting(); s.Point();
                Eq(0, heard.Count, "tắt công tắc: im hết");
                Settings.Load();
                Check(!Settings.Sound, "khoá ini sound vẫn lưu được");
                Check(!Sounds.SettingTitle.Contains("cộc") && !Sounds.SettingNote.Contains("cộc"), "chữ hàng cài đặt không còn “cộc”");
                Eq("Tiếng khi đóng dấu, hết giờ, gọi tên", Sounds.SettingTitle, "nhãn");
            }
            finally { Sounds.Played -= listen; Settings.Dir = null; Settings.Load(); }
        });
        Console.WriteLine("\nLiên kết Bảng Đen (YC-015)");
        Run("địa chỉ: đúng trang, utm_source=app, utm_medium theo chỗ bấm, không mã máy", () =>
        {
            Eq("https://phantrang.org/tao-slide/?utm_source=app&utm_medium=chao", BangDen.Address("bangden", "chao"), "chào");
            Eq("https://phantrang.org/tao-slide/huong-dan/?utm_source=app&utm_medium=gioi-thieu", BangDen.Address("huongdan", "gioi-thieu"), "giới thiệu");
            Eq("https://phantrang.org/tao-slide/cap-len-lop/?utm_source=app&utm_medium=khay", BangDen.Address("caplenlop", "khay"), "khay");
            Eq("https://phantrang.org/tao-slide/?utm_source=app&utm_medium=khay", BangDen.Address("x\"; rm", "C:\\Users\\cô"), "lạ → trang chủ, khay");
            foreach (var p in BangDen.Pages)
                foreach (var place in BangDen.Places)
                {
                    string url = BangDen.Address(p[0], place);
                    Check(System.Text.RegularExpressions.Regex.IsMatch(url, "^[a-z0-9._/:?=&-]+$"), "chỉ ký tự an toàn: " + url);
                    Check(!url.Contains(Settings.DeviceId.Length > 0 ? Settings.DeviceId : "\u0001") && !url.Contains("v="), "không mã máy, không phiên bản");
                }
            Eq("Bảng Đen dùng hằng ngày", BangDen.CardTitle, "tiêu đề thẻ");
            Eq("Mở Bảng Đen: bài giảng, giáo án, đề", BangDen.TrayText, "dòng khay");
            Eq("Mở Bảng Đen|Cách dùng hằng ngày|Cặp lên lớp", string.Join("|", BangDen.Pages.Select(p => p[1])), "ba liên kết");
        });
        Run("bấm liên kết: đếm link.* một lần, mở đúng địa chỉ; lỗi trình duyệt không ném", () =>
        {
            var asked = new List<string>(); var opened = new List<string>();
            Action<string> listen = key => asked.Add(key);
            var launch = BangDen.Launch;
            Usage.Asked += listen;
            try
            {
                BangDen.Launch = url => opened.Add(url);
                Check(BangDen.Open("bangden", "khay"), "mở được");
                Check(BangDen.Open("caplenlop", "chao"), "mở được 2");
                Eq("link.bangden link.caplenlop", string.Join(" ", asked), "khoá đếm");
                Eq(BangDen.Address("caplenlop", "chao"), opened[1], "địa chỉ");
                BangDen.Launch = url => { throw new System.ComponentModel.Win32Exception(2); };
                Check(!BangDen.Open("huongdan", "gioi-thieu"), "không có trình duyệt: báo false");
                Eq("link.huongdan", asked.Last(), "vẫn đếm");
                string json = Usage.Payload("id", "1", "store", "10", BangDen.Pages.ToDictionary(p => BangDen.CountKey(p[0]), p => 1));
                foreach (var p in BangDen.Pages) Check(json.Contains("\"link." + p[0] + "\":1"), p[0] + " qua bộ lọc khoá");
            }
            finally { Usage.Asked -= listen; BangDen.Launch = launch; }
        });
        Console.WriteLine("\nKhoá đếm mới, gộp «Vẽ tạm» (YC-016)");
        Run("nút trên thanh → khoá đếm: hoàn tác, làm lại, xoá, màu, lật trang, mở «Thêm»", () =>
        {
            Eq("undo", BarLayout.PressKey("undo", null), "undo"); Eq("redo", BarLayout.PressKey("redo", null), "redo");
            Eq("clear", BarLayout.PressKey("clear", null), "clear");
            Eq("color", BarLayout.PressKey("color:blue", null), "chọn màu"); Eq(null, BarLayout.PressKey("more:color", null), "mở ⌄ Màu không đếm");
            Eq("page.prev", BarLayout.PressKey("prev", null), "trước"); Eq("page.next", BarLayout.PressKey("next", null), "sau");
            Eq("more.open", BarLayout.PressKey("more:extra", null), "mở Thêm"); Eq(null, BarLayout.PressKey("more:extra", "extra"), "đóng Thêm không đếm");
            Eq(null, BarLayout.PressKey("tool:draw", null), "nút khác"); Eq(null, BarLayout.PressKey(null, null), "null");
            string count;
            Eq("redo", BarLayout.PressKey(BarLayout.Unwrap("x:redo", out count), null), "Làm lại từ «Thêm» cũng đếm redo");
        });
        Func<List<string>> allKeys = () =>
        {
            var keys = new List<string> { "on", "start", "image.add", "bar.compact", "bar.full", "bar.class",
                "zoom.screen", "zoom.wheel", "zoom.pan", "zoom.button", "zoom.pinch", StoreUpdate.CountCheck, StoreUpdate.CountInstall, StoreUpdate.CountStore,
                "class.switch", "class.rename", "class.delete", "class.import", "class.add",
                "undo", "redo", "clear", "color", "page.next", "page.prev", "more.open", "settings.try", "settings.open", "guide.open" };
            keys.AddRange(new[] { "mouse", "pointer", "type", "draw", "vanish", "hl", "shape", "eraser", "image", "stamp", "pan" }.Select(t => "tool." + t));
            keys.AddRange(Catalog.Boards.Select(b => b[0]).Where(b => b != "none").Select(b => "board." + b));
            keys.AddRange(BarLayout.ClassTools.Concat(BarLayout.Instruments).Select(t => "class." + t[0]));
            foreach (bool onBoard in new[] { true, false })
                keys.AddRange(BarLayout.More(new BarState { Tool = "draw", OnBoard = onBoard, Board = onBoard ? "green" : "none", BoardLabel = "Bảng", PageLabel = "1 / 1", Stamps = new List<string>() })
                    .Where(b => !b.Divider).Select(b => { string k; BarLayout.Unwrap(b.Id, out k); return k; }));
            keys.AddRange(BangDen.Pages.Select(p => BangDen.CountKey(p[0])));
            return keys.Distinct().ToList();
        };
        Run("ngân sách khoá: mỗi gói ≤ 60 khoá, khoá thừa sang gói sau, không mất khoá nào", () =>
        {
            var keys = allKeys();
            foreach (var key in keys) Check(Usage.ValidKey(key), "khoá hợp lệ: " + key);
            Check(keys.Count <= Usage.MaxPending, "tổng số khoá của app (" + keys.Count + ") ≤ số khoá giữ được giữa hai lần gửi");
            var pending = keys.ToDictionary(k => k, k => 2);
            var sent = new List<string>();
            while (pending.Count > 0)
            {
                var batch = Usage.TakeBatch(pending);
                Check(batch.Count > 0 && batch.Count <= Usage.MaxKeys, "gói ≤ 60");
                string json = Usage.Payload("id", "1", "store", "10", batch);
                foreach (var k in batch.Keys) Check(json.Contains("\"" + k + "\":2"), k + " có trong gói");
                sent.AddRange(batch.Keys);
            }
            Eq(keys.Count, sent.Distinct().Count(), "mọi khoá đều được gửi");
            Eq(keys.Count, sent.Count, "không gửi trùng");
        });
        Func<string[], string> fadeFolder = lines =>
        {
            string folder = Path.Combine(Tmp, "caidat-mo-" + Guid.NewGuid().ToString("N").Substring(0, 6));
            Directory.CreateDirectory(folder);
            if (lines != null) File.WriteAllLines(Path.Combine(folder, "caidat.ini"), lines, Encoding.UTF8);
            Settings.Dir = folder;
            Settings.Load();
            return Path.Combine(folder, "caidat.ini");
        };
        Run("tệp cài đặt cũ fade=3 → Vẽ tạm 3 giây, Viết mở Vẽ tạm, báo một lần; chạy lại không đổi", () =>
        {
            try
            {
                string ini = fadeFolder(new[] { "fade=3", "writeTool=draw", "sound=0" });
                Near(3, Settings.VanishSeconds, 1e-9, "vanish"); Eq("vanish", Settings.WriteTool, "công cụ viết");
                var text = File.ReadAllLines(ini);
                Check(!text.Any(l => l.StartsWith("fade=")) && text.Contains("fadeMerged=1"), "bỏ fade, ghi cờ");
                Check(!Settings.Sound, "cài đặt khác giữ nguyên");
                string notice = Settings.FadeNotice;
                Check(notice != null && notice.Contains("3 giây") && notice.Contains("Vẽ tạm"), "thông báo: " + notice);
                Settings.FadeNoticeShown();
                Settings.Load();
                Eq(null, Settings.FadeNotice, "chỉ báo một lần");
                string before = File.ReadAllText(ini);
                Settings.Load();
                Eq(before, File.ReadAllText(ini), "chạy lần hai không đổi gì");
            }
            finally { Settings.Dir = null; Settings.Load(); }
        });
        Run("gộp «Mờ sau n giây»: fade=0, giá trị lạ, fade=7/10, vanish thầy cô đã chọn thắng, máy mới", () =>
        {
            try
            {
                string ini = fadeFolder(new[] { "fade=0", "writeTool=draw" });
                Eq("draw", Settings.WriteTool, "fade=0: không đổi công cụ"); Eq(null, Settings.FadeNotice, "fade=0: không báo");
                Check(!File.ReadAllLines(ini).Any(l => l.StartsWith("fade=")), "fade=0: bỏ khoá");
                fadeFolder(new[] { "fade=abc" });
                Eq("type", Settings.WriteTool, "lạ: mặc định"); Eq(null, Settings.FadeNotice, "lạ: không báo"); Near(2, Settings.VanishSeconds, 1e-9, "lạ: vanish mặc định");
                fadeFolder(new[] { "fade=7" }); Near(5, Settings.VanishSeconds, 1e-9, "7 → 5");
                fadeFolder(new[] { "fade=10" }); Near(5, Settings.VanishSeconds, 1e-9, "10 → 5");
                fadeFolder(new[] { "fade=1" }); Near(1, Settings.VanishSeconds, 1e-9, "1 → 1");
                fadeFolder(new[] { "fade=5", "vanish=1" });
                Near(1, Settings.VanishSeconds, 1e-9, "vanish đã chọn thắng"); Eq("vanish", Settings.WriteTool, "vẫn đặt Vẽ tạm");
                Check(Settings.FadeNotice.Contains("1 giây"), "thông báo nói đúng số giây đang dùng");
                ini = fadeFolder(null);
                Check(!File.Exists(ini), "máy mới: không ghi tệp"); Eq(null, Settings.FadeNotice, "máy mới: không báo");
            }
            finally { Settings.Dir = null; Settings.Load(); }
        });
        Run("nét thường trên màn hình giữ đến khi xoá; chỉ nét Vẽ tạm tự mất", () =>
        {
            var sc = new Stage(); sc.Resize(800, 450); sc.RefH = 450;
            sc.VanishAfter = 1;
            double now = Clock.Now;
            var keep = Stroke(5, 10, 10); keep.Done = now - 100;
            var gone = Stroke(5, 40, 40); gone.Temporary = true; gone.Done = now - 100;
            sc.Current.Marks.Add(keep); sc.Current.Marks.Add(gone);
            sc.Frame(0, 0, 0.01, now);
            Check(sc.Current.Marks.Contains(keep), "nét thường còn");
            Check(!sc.Current.Marks.Contains(gone), "nét Vẽ tạm đã mất");
            Check(!sc.IsSettling || sc.Look.Moving(Clock.Now), "không còn gì đang mờ dần");
            Check(typeof(Stage).GetField("FadeAfter") == null, "Stage không còn FadeAfter");
        });
        Console.WriteLine("\nCài đặt gọn: 3 trang (YC-021)");
        Run("3 trang Cơ bản · Nâng cao · Giới thiệu; hàng đúng thứ tự; Đặt lại ở cuối Nâng cao", () =>
        {
            Eq("basic advanced about", string.Join(" ", SettingsPages.Pages.Select(p => p[0])), "trang");
            Eq("Cơ bản|Nâng cao|Giới thiệu", string.Join("|", SettingsPages.Pages.Select(p => p[1])), "tên trang");
            Eq("launch layout barSize pointer pointerSize sound interactKey toggleKey stats", string.Join(" ", SettingsPages.BasicRows.Select(r => r[0])), "Cơ bản");
            Eq("toolbarAlways toolbarScreens labels dim shadow typeLines vanish stamps boardKey clearKey interactKeeps quickButton autoUpdate places reset",
                string.Join(" ", SettingsPages.AdvancedRows.Select(r => r[0])), "Nâng cao");
            Eq("reset", SettingsPages.AdvancedRows.Last()[0], "Đặt lại cuối Nâng cao");
            Eq(0, SettingsPages.RowsOf(SettingsPages.About).Length, "Giới thiệu không có hàng cài đặt");
            Eq(Sounds.SettingTitle, SettingsPages.Title("sound"), "hàng tiếng theo YC-020");
            var titles = SettingsPages.BasicRows.Concat(SettingsPages.AdvancedRows).Select(r => r[1]).ToList();
            foreach (var gone in new[] { "Màu mực", "Bảng mặc định", "Độ dày nét", "Kiểu chữ", "Cỡ chữ", "Nét trên slide", "Bài giảng", "Hoàn tác" })
                Check(!titles.Any(t => t.StartsWith(gone)), "đã bỏ hàng " + gone);
            Check(SettingsPages.BasicRows.Length <= 9, "Cơ bản ≤ 9 hàng (8 của thiết kế + cỡ con trỏ)");
        });
        Action<string, Action<System.Windows.Forms.Form, Type, System.Windows.Forms.Panel>> inSettingsWindow = (name, body) =>
        {
            string folder = Path.Combine(Tmp, name);
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "caidat.ini"), "usageStats=0\r\nwelcomeShown=1\r\n", Encoding.UTF8);
            Settings.Dir = folder;
            try
            {
                Settings.Load();
                var hidden = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
                var type = typeof(ClassBook).Assembly.GetType("PhanTrang.SettingsWindow", true);
                var app = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(ClassBook).Assembly.GetType("PhanTrang.TeacherApp", true));
                using (var win = (System.Windows.Forms.Form)Activator.CreateInstance(type, hidden, null, new[] { app }, null))
                {
                    win.StartPosition = System.Windows.Forms.FormStartPosition.Manual;
                    win.Location = new Point(-20000, -20000);
                    win.ShowInTaskbar = false;
                    win.Show();
                    body(win, type, (System.Windows.Forms.Panel)type.GetField("body", hidden).GetValue(win));
                    win.Close();
                }
            }
            finally { Settings.Dir = null; Settings.Load(); }
        };
        Console.WriteLine("\nCài đặt đúng bản thiết kế 27/11 (YC-032)");
        Run("thanh bên đúng 3 trang; mỗi hàng chỉ một dòng giải thích ở cỡ mặc định; đúng chữ của thiết kế", () => inSettingsWindow("yc032-hang", (win, type, body) =>
        {
            var hidden = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            var rail = (System.Collections.IList)type.GetField("railItems", hidden).GetValue(win);
            Eq(3, rail.Count, "thanh bên có 3 mục");
            Eq("Cơ bản|Nâng cao|Giới thiệu", string.Join("|", rail.Cast<System.Windows.Forms.Control>().Select(c => c.Text)), "tên 3 mục");
            foreach (var page in new[] { SettingsPages.Basic, SettingsPages.Advanced, SettingsPages.About })
            {
                type.GetMethod("ShowPage").Invoke(win, new object[] { page });
                var flow = body.Controls[0];
                var cards = flow.Controls.Cast<System.Windows.Forms.Control>().Where(c => c.GetType().Name == "SettingsCard").ToList();
                Eq(1, cards.Count, page + ": một khối hàng, không có tiêu đề nhóm hay ghi chú xen giữa");
                var lines = (List<string>)cards[0].GetType().GetMethod("Rows").Invoke(cards[0], null);
                var over = (List<string>)cards[0].GetType().GetMethod("Overflowing").Invoke(cards[0], null);
                Check(over.Count == 0, page + ": chữ tràn quá một dòng: " + string.Join(" / ", over));
                Eq(SettingsPages.RowsOf(page).Length == 0 ? 3 : SettingsPages.RowsOf(page).Length, lines.Count, page + ": số hàng");
                Eq(page == SettingsPages.Basic, ((System.Windows.Forms.Control)type.GetField("tryColumn", hidden).GetValue(win)).Visible, page + ": «Thử ngay» chỉ ở Cơ bản");
            }
            foreach (var r in SettingsPages.BasicRows.Concat(SettingsPages.AdvancedRows))
                Check(r[3].IndexOf('\n') < 0 && r[3].Count(ch => ch == '.') <= 1, r[0] + ": giải thích một câu ngắn");
            Eq("Gọn: nút ít dùng nằm trong Thêm", SettingsPages.Help("layout"), "chữ thiết kế: Thanh công cụ");
            Eq("Hình và cỡ con trỏ cả lớp nhìn theo", SettingsPages.Help("pointer"), "chữ thiết kế: Con trỏ Chỉ");
            Eq(null, SettingsPages.Help("toggleKey"), "phím tắt không còn đoạn hướng dẫn dài");
            Eq("Những thứ thầy cô hay đổi. Mở đầu ở trang này.", SettingsPages.Subtitle(SettingsPages.Basic), "dòng dưới tiêu đề Cơ bản");
        }));
        Run("màn 1024 px: cửa sổ không rộng hơn màn hình, «Thử ngay» hẹp lại, mỗi hàng vẫn một dòng giải thích (YC-038)", () => inSettingsWindow("yc038-1024", (win, type, body) =>
        {
            var hidden = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            float k = (float)type.GetField("k", hidden).GetValue(win);
            Func<double, int> px = v => (int)Math.Round(v * k);
            Func<int, int> colW = w => (int)type.GetMethod("TryColumnWidth").Invoke(null, new object[] { w, k });
            var tryColumn = (System.Windows.Forms.Control)type.GetField("tryColumn", hidden).GetValue(win);
            var heading = (System.Windows.Forms.Control)type.GetField("tryHeading", hidden).GetValue(win);
            // the design: 300 px when the window has room, 188 px at 1024 (pure rule, any screen — CI's is 1024×768)
            Eq(px(300), colW(px(1120)), "màn rộng: «Thử ngay» giữ 300 px như thiết kế");
            Eq(px(188), colW(px(1008)), "cửa sổ 1008 (màn 1024): «Thử ngay» 188 px");
            Eq(colW(win.ClientSize.Width), tryColumn.Width, "cột theo đúng bề rộng cửa sổ thật");
            type.GetMethod("FitScreen", hidden).Invoke(win, new object[] { new Rectangle(0, 0, px(1024), px(728)) });   // màn 1024×768, trừ thanh tác vụ
            Check(win.Width <= px(1024) && win.Height <= px(728), "cửa sổ " + win.Size + " nằm trong màn 1024×728");
            Check(tryColumn.Width >= px(180) && tryColumn.Width < px(300), "«Thử ngay» hẹp lại: " + tryColumn.Width);
            using (var f = Ui.Caption(k))
                Check(heading.Height - px(28) >= Ui.Measure((string)type.GetField("TryHint", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null), f, heading.Width, true).Height, "lời dưới «Thử ngay» không bị cắt");
            foreach (var page in new[] { SettingsPages.Basic, SettingsPages.Advanced, SettingsPages.About })
            {
                type.GetMethod("ShowPage").Invoke(win, new object[] { page });
                var card = body.Controls[0].Controls.Cast<System.Windows.Forms.Control>().First(c => c.GetType().Name == "SettingsCard");
                var over = (List<string>)card.GetType().GetMethod("Overflowing").Invoke(card, null);
                Check(over.Count == 0, page + " ở 1024 px: chữ tràn quá một dòng: " + string.Join(" / ", over));
            }
            win.Width = px(1180);   // Windows keeps a window inside a small screen (CI), so compare with the width it really got
            Eq(colW(win.ClientSize.Width), tryColumn.Width, "kéo rộng lại: «Thử ngay» theo bề rộng mới");
        }));
        Run("không kéo lên vô hạn: đổi trang khi đang cuộn vẫn mở ở đầu, vùng cuộn đúng bằng nội dung", () => inSettingsWindow("yc032-cuon", (win, type, body) =>
        {
            var show = type.GetMethod("ShowPage");
            for (int round = 0; round < 6; round++)
                foreach (var page in new[] { SettingsPages.Advanced, SettingsPages.Basic, SettingsPages.Advanced, SettingsPages.About })
                {
                    body.AutoScrollPosition = new Point(0, 100000);   // kéo xuống tận cuối rồi đổi trang (và Đặt lại toàn bộ cũng dựng lại trang)
                    show.Invoke(win, new object[] { page });
                    var flow = body.Controls[0];
                    Eq(0, body.AutoScrollPosition.Y, page + ": mở ở đầu trang");
                    Eq((int)Math.Round(22 * (float)type.GetField("k", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(win)), flow.Top, page + ": không có khoảng trống phía trên");
                    Check(body.DisplayRectangle.Height <= Math.Max(body.ClientSize.Height, flow.Bottom + 2), page + ": vùng cuộn " + body.DisplayRectangle.Height + " ≤ nội dung " + flow.Bottom);
                }
        }));
        Run("id trang cũ (--page=pointer…) vẫn mở đúng trang mới", () =>
        {
            foreach (var pair in new[] { "general basic", "pointer basic", "keys basic", "lesson basic", "board advanced", "grade advanced", "about about",
                "basic basic", "advanced advanced", "lạ basic" })
            {
                var w = pair.Split(' ');
                Eq(w[1], SettingsPages.Resolve(w[0]), "--page=" + w[0]);
            }
            Eq("basic", SettingsPages.Resolve(null), "không có id");
        });
        Run("không mất khoá ini nào: mọi cài đặt có chỗ sửa, tệp cũ đọc lại đủ giá trị", () =>
        {
            var editable = new HashSet<string>(SettingsPages.BasicRows.Concat(SettingsPages.AdvancedRows).SelectMany(r => r[2].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)));
            foreach (var key in SettingsPages.ElsewhereKeys) Check(editable.Add(key), key + " không trùng hàng Cài đặt");
            foreach (var key in new[] { "pointer", "pointerSize", "shadow", "penWidth", "ink", "board", "textFont", "textSize", "vanish", "quickButton", "sound",
                "toolbarAlways", "toolbarLabels", "interactKey", "interactKeeps", "toolbarLayout", "toolbarSize", "toolbarDim", "toolbarX", "toolbarY", "toolbarScreen",
                "typeX", "typeY", "typeSize", "typeLines", "stamps", "usageStats", "key.toggle", "key.board", "key.clear" })
                Check(editable.Contains(key), "khoá " + key + " sửa được ở Cài đặt, thanh hoặc khung gõ");
            string folder = Path.Combine(Tmp, "caidat-cu-7trang");
            Directory.CreateDirectory(folder);
            File.WriteAllLines(Path.Combine(folder, "caidat.ini"), new[] { "ink=blue", "board=black", "penWidth=thick", "textFont=brush", "textSize=l", "pointer=laser",
                "stamps=diem10,sao", "vanish=3", "toolbarDim=0.55", "sound=0", "key.board=" + Settings.BoardKey.Stored }, Encoding.UTF8);
            Settings.Dir = folder;
            try
            {
                Settings.Load();
                Eq("blue", Settings.InkChoice, "mực"); Eq("black", Settings.BoardKind, "bảng"); Eq("thick", Settings.PenWidth, "nét");
                Eq("brush", Settings.TextFont, "phông"); Eq("l", Settings.TextSize, "cỡ chữ"); Eq("laser", Settings.Pointer, "con trỏ");
                Eq("diem10,sao", string.Join(",", Settings.Stamps), "dấu"); Near(3, Settings.VanishSeconds, 1e-9, "vẽ tạm");
                Near(0.55, Settings.ToolbarDim, 1e-9, "mờ thanh"); Check(!Settings.Sound, "tiếng");
            }
            finally { Settings.Dir = null; Settings.Load(); }
        });
        Console.WriteLine("\nNút thanh công cụ nét, thẳng hàng (YC-023)");
        Run("mọi nút có nhãn: icon trên nhãn cùng cột, nhãn cùng một dòng, ⌄ ở phần riêng giữa chiều cao nút như «Bảng», toàn số nguyên, nằm trong nút", () =>
        {
            var rows = new List<List<ToolButton>>();
            foreach (bool full in new[] { false, true })
                foreach (var tool in new[] { "mouse", "pointer", "draw", "hl", "shape", "stamp" })
                    foreach (bool onBoard in new[] { false, true })
                    {
                        var st = new BarState { Full = full, Tool = tool, Pen = "draw", InkHex = "FFFFFF", OnBoard = onBoard, Board = onBoard ? "green" : "none",
                            ClassName = full ? "6A" : null, TimerLeft = full ? 125 : -1, Stamps = new[] { "diem10", "sao" }, StampKind = "diem10" };
                        rows.Add(BarLayout.Bar(st));
                        rows.Add(BarLayout.More(st));
                        rows.Add(BarLayout.PenChoices(st));
                    }
            using (var scratch = new Bitmap(1, 1))
            using (var g = Graphics.FromImage(scratch))
                foreach (double k in new[] { 0.8, 1.0, 1.25, 1.5, 1.875 })
                    using (var small = Fonts.Get("uiSemi", (float)Math.Max(11, Math.Round(12 * k))))
                    using (var inline = Fonts.Get("uiSemi", (float)Math.Round(14 * k)))
                        foreach (var row in rows)
                        {
                            int btnH = (int)Math.Round(56 * k), x = 10, labelY = -1;
                            foreach (var b in row)
                            {
                                int w = Toolbar.WidthAt(b, k, true, g, inline);
                                var r = new Rectangle(x, 8, w, btnH);
                                x += w + 2;
                                if (b.Divider) continue;
                                var font = b.Inline ? inline : small;
                                int labelW = (int)Math.Ceiling(g.MeasureString(b.Label ?? "", font, PointF.Empty, StringFormat.GenericTypographic).Width);
                                int lineH = Toolbar.LineHeight(font);
                                var p = Toolbar.Arrange(b, r, k, true, labelW, lineH);
                                string who = "«" + b.Label + "» k=" + k;
                                if (b.Icon == "page" || b.TextOnly) { Check(r.Contains(p.Label), who + ": chữ trong nút"); continue; }
                                Check(p.Icon.Width % 2 == 0 || b.Inline, who + ": icon cỡ chẵn");
                                Check(r.Contains(p.Icon), who + ": icon trong nút");
                                if (b.Split)
                                {
                                    // one ⌄ rule for every button (YC-030), as on «Bảng»: a part of the same width, the ⌄ in the
                                    // middle of the button's whole height, inside the tint; icon and label in one column left of the line
                                    Eq(Toolbar.ChevronAt(new ToolButton { Group = "board", Split = true }, k), p.Chevron.Width, who + ": phần ⌄ rộng như ở «Bảng»");
                                    Eq(r.Y + r.Height / 2, p.ChevronMid.Y, who + ": ⌄ giữa chiều cao nút");
                                    if (!b.Inline)
                                    {
                                        Check(Toolbar.InSection(b), who + ": có phần ⌄ riêng");
                                        int edge = b.Group == null ? Toolbar.FillInset(k) : 0;
                                        Eq(r.Right - edge, p.Chevron.Right, who + ": phần ⌄ trong nền");
                                        Check(p.Label.Right + Toolbar.ChevronGap(k) <= p.Chevron.Left && p.Label.Left >= r.Left + edge + Toolbar.ChevronGap(k), who + ": nhãn bên trái vạch, cách vạch và mép nền ≥ 4 px");
                                        Check(Math.Abs((p.Icon.X + p.Icon.Width / 2) - (p.Label.X + p.Label.Width / 2)) <= 1, who + ": icon và nhãn cùng cột");
                                    }
                                    int half = Toolbar.ChevronHalf(k);
                                    Check(p.ChevronMid.X - half >= p.Chevron.Left && p.ChevronMid.X + half <= p.Chevron.Right, who + ": ⌄ trong phần ⌄");
                                    Check(p.Icon.Right <= p.ChevronMid.X - half, who + ": icon không chạm ⌄");
                                    Check(2 * half >= Math.Round(10 * k), who + ": ⌄ đủ rộng");
                                    int gap = Math.Max(4, (int)Math.Round(4 * k)), reach = Toolbar.ChevronReach(k);
                                    Eq(gap, Toolbar.ChevronGap(k), who + ": khoảng trống quanh ⌄");
                                    int markL = p.ChevronMid.X - reach, markR = p.ChevronMid.X + reach;
                                    Check(markL - p.Chevron.Left >= gap, who + ": ⌄ cách vạch ngăn ≥ " + gap + " px");
                                    Check(p.Chevron.Right - markR >= gap, who + ": ⌄ cách mép nút ≥ " + gap + " px");
                                    Check(markL - p.Icon.Right >= gap, who + ": ⌄ cách icon ≥ " + gap + " px (" + (markL - p.Icon.Right) + ")");
                                    if (!p.Label.IsEmpty)
                                    {
                                        bool under = p.Label.Right > markL - gap && p.Label.Left < markR + gap;
                                        if (under) Check(p.Label.Top - (p.ChevronMid.Y + reach / 2) >= gap, who + ": nhãn dưới ⌄ cách ≥ " + gap + " px");
                                        else Check(p.Label.Right + gap <= markL, who + ": nhãn cách ⌄ ≥ " + gap + " px");
                                    }
                                }
                                if (b.Inline)
                                {
                                    Eq(r.Y + (r.Height - lineH) / 2, p.Label.Y, who + ": chữ cạnh icon ở giữa nút");
                                    Check(p.Label.Left >= p.Icon.Right && p.Label.Right <= (b.Split ? p.Chevron.Left : r.Right), who + ": chữ cạnh icon trong nút");
                                    continue;
                                }
                                if (b.IconOnly) { Eq(r.Y + (r.Height - p.Icon.Height) / 2, p.Icon.Y, who + ": icon ở giữa"); continue; }
                                Check(!p.LabelCut, who + ": nhãn không bị cắt «…»");
                                Check(Rectangle.Inflate(r, (int)Math.Round(2 * k), 0).Contains(p.Label), who + ": nhãn trong nút");
                                Check(p.Label.Bottom <= r.Bottom, who + ": nhãn không chạm đáy nút");
                                Eq((int)Math.Round(2 * k), p.Label.Top - p.Icon.Bottom, who + ": khoảng icon–nhãn");
                                if (labelY < 0) labelY = p.Label.Y; else Eq(labelY, p.Label.Y, who + ": nhãn cùng dòng với cả hàng");
                                int iconMid = p.Icon.X + p.Icon.Width / 2, labelMid = p.Label.X + p.Label.Width / 2;
                                bool column = Math.Abs(iconMid - labelMid) <= 1, even = Math.Abs((p.Label.Left - r.Left) - (r.Right - p.Label.Right)) <= 1;
                                Check(column || even, who + ": nhãn cùng cột với icon (" + iconMid + " / " + labelMid + ") hoặc cách hai mép nút bằng nhau");
                                if (!b.Split) Check(column, who + ": nút không ⌄: icon và nhãn cùng cột");
                            }
                        }
        });
        Run("nút chỉ icon / chỉ chữ (trang, phóng to, Kéo trang): icon và nét vẽ ở giữa nút, lệch ≤ 1 px, ở 80–150 %", () =>
        {
            var states = new[]
            {
                new BarState { InkHex = "FFFFFF", Tool = "draw", Zoomable = true, Zoom = 2 },
                new BarState { InkHex = "FFFFFF", Tool = "pan", Zoomable = true, Zoom = 2, Frozen = true },
                new BarState { InkHex = "FFFFFF", Tool = "pan", Zoomable = true, Zoom = 1.5f, OnBoard = true, Board = "green", OnFirst = false, OnLast = false },
                new BarState { InkHex = "FFFFFF", Tool = "draw", Zoomable = true, Zoom = 4, OnBoard = true, Board = "green", HasInk = true },
            };
            var zoomRow = BarLayout.ZoomButtons(states[1]);
            int narrow = zoomRow.First(b => b.Id == "zoom:out").Width;
            foreach (var id in new[] { "zoom:in", "tool:pan" }) Eq(narrow, zoomRow.First(b => b.Id == id).Width, id + ": cùng bề rộng với «Thu nhỏ» (nhịp đều trong nhóm)");
            int checkedIcons = 0;
            using (var scratch = new Bitmap(1, 1))
            using (var g = Graphics.FromImage(scratch))
                foreach (double k in new[] { 0.8, 1.0, 1.25, 1.5 })
                    using (var bold = Fonts.Get("uiBold", (float)Math.Round(15 * k)))
                        foreach (var st in states)
                        {
                            int btnH = (int)Math.Round(56 * k), x = 11;
                            foreach (var b in BarLayout.Bar(st))
                            {
                                int w = b.Divider ? 1 : Toolbar.WidthAt(b, k, true, g, bold);
                                var r = new Rectangle(x, 9, w, btnH);
                                x += w + 3;
                                if (b.Divider || !(b.IconOnly || b.TextOnly || b.Icon == "page")) continue;
                                string who = "«" + b.Label + "» k=" + k;
                                double midX = r.X + r.Width / 2.0, midY = r.Y + r.Height / 2.0;
                                if (b.TextOnly || b.Icon == "page")
                                {
                                    int labelW = (int)Math.Ceiling(g.MeasureString(b.Label ?? "", bold, PointF.Empty, StringFormat.GenericTypographic).Width);
                                    var t = Toolbar.Arrange(b, r, k, true, labelW, Toolbar.LineHeight(bold));
                                    Check(Math.Abs(t.Label.X + t.Label.Width / 2.0 - midX) <= 1, who + ": chữ giữa nút theo chiều ngang");
                                    Check(Math.Abs(t.Label.Y + t.Label.Height / 2.0 - midY) <= 1, who + ": chữ giữa nút theo chiều dọc");
                                    continue;
                                }
                                var p = Toolbar.Arrange(b, r, k, true, 0, 16);
                                Check(p.Icon.Width % 2 == 0 && p.Icon.Width == p.Icon.Height, who + ": ô icon vuông, cỡ chẵn");
                                Check(Math.Abs(p.Icon.X + p.Icon.Width / 2.0 - midX) <= 1 && Math.Abs(p.Icon.Y + p.Icon.Height / 2.0 - midY) <= 1, who + ": ô icon ở giữa nút");
                                Check(p.Icon.Left - r.Left >= 2 && r.Right - p.Icon.Right >= 2, who + ": ô icon cách hai mép nút");
                                // what is actually drawn: the ink of the icon, measured on a picture of the button
                                using (var pic = new Bitmap(r.Right + 4, r.Bottom + 4))
                                using (var pg = Graphics.FromImage(pic))
                                {
                                    pg.Clear(Color.White);
                                    ToolIcons.Draw(pg, b.Icon, p.Icon, Color.Black, false);
                                    int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1;
                                    for (int py = r.Top; py < r.Bottom; py++)
                                        for (int px = r.Left; px < r.Right; px++)
                                            if (Dark(pic.GetPixel(px, py))) { x0 = Math.Min(x0, px); x1 = Math.Max(x1, px); y0 = Math.Min(y0, py); y1 = Math.Max(y1, py); }
                                    Check(x1 >= 0, who + ": có nét vẽ");
                                    double inkX = (x0 + x1 + 1) / 2.0, inkY = (y0 + y1 + 1) / 2.0;
                                    Check(Math.Abs(inkX - midX) <= 1, who + ": nét icon giữa nút theo chiều ngang (" + inkX + " / " + midX + ")");
                                    Check(Math.Abs(inkY - midY) <= 1, who + ": nét icon giữa nút theo chiều dọc (" + inkY + " / " + midY + ")");
                                    // the zoom row at 100 % and 150 % (even boxes in even buttons): exactly in the middle
                                    if ((b.Icon == "hand" || b.Icon.StartsWith("zoom")) && (k == 1.0 || k == 1.5))
                                        Check(Math.Abs(inkX - midX) <= 0.5 && Math.Abs(inkY - midY) <= 0.5, who + ": nét icon đúng giữa nút (" + inkX + "," + inkY + " / " + midX + "," + midY + ")");
                                    if (b.Icon == "hand" || b.Icon.StartsWith("zoom"))
                                        Check(x1 - x0 + 1 >= 0.7 * p.Icon.Width && y1 - y0 + 1 >= 0.7 * p.Icon.Height, who + ": icon đủ lớn trong ô (" + (x1 - x0 + 1) + "×" + (y1 - y0 + 1) + ")");
                                }
                                checkedIcons++;
                            }
                        }
            Check(checkedIcons >= 40, "đã đo đủ nút chỉ icon: " + checkedIcons);
        });
        Run("khối tô nền đứng riêng: giữa hai nền (nhóm, Bảng, Lớp học, nút đang chọn/di chuột) luôn có khe ≥ 6 px ở 100 %, ở 80–150 % (YC-027)", () =>
        {
            Func<BarState> plain = () => new BarState { InkHex = "FFFFFF", Tool = "draw" };
            var states = new List<BarState>
            {
                plain(),
                new BarState { InkHex = "FFFFFF", Tool = "draw", Zoomable = true, Zoom = 2 },
                new BarState { InkHex = "FFFFFF", Tool = "pan", Zoomable = true, Zoom = 2, Frozen = true },
                new BarState { InkHex = "FFFFFF", Tool = "draw", Zoomable = true, Zoom = 2, OnBoard = true, Board = "green", OnFirst = false, HasInk = true },
                new BarState { InkHex = "FFFFFF", Tool = "draw", Full = true, ClassName = "6A", TimerLeft = 125, OnBoard = true, Board = "green" },
            };
            var rows = new List<List<ToolButton>>();
            foreach (var st in states) { rows.Add(BarLayout.Bar(st)); rows.Add(BarLayout.More(st)); rows.Add(BarLayout.PenChoices(st)); }
            int pairs = 0;
            using (var scratch = new Bitmap(1, 1))
            using (var g = Graphics.FromImage(scratch))
                foreach (double k in new[] { 0.8, 1.0, 1.25, 1.5 })
                    using (var inline = Fonts.Get("uiSemi", (float)Math.Round(14 * k)))
                    {
                        int gap = Toolbar.PillGap(k);
                        Check(gap >= Math.Round(6 * k) - 0.01 || gap >= 4, "khe đủ rộng k=" + k);
                        foreach (var row in rows)
                        {
                            var widths = row.Select(b => Toolbar.WidthAt(b, k, true, g, inline)).ToList();
                            var at = Toolbar.Places(row, widths, k);
                            // the filled backgrounds of the row, left to right: a group's pill, or one lone button's tint
                            var fills = new List<Tuple<int, int, string>>();
                            for (int i = 0; i < row.Count; i++)
                            {
                                var b = row[i];
                                if (i > 0) Check(at[i] >= at[i - 1] + widths[i - 1], "nút không chồng nhau k=" + k);
                                if (b.Divider) continue;
                                if (b.Group != null && i > 0 && row[i - 1].Group == b.Group)
                                {
                                    var last = fills[fills.Count - 1];
                                    fills[fills.Count - 1] = Tuple.Create(last.Item1, at[i] + widths[i] + Toolbar.GroupPad(k), b.Group);
                                    continue;
                                }
                                fills.Add(b.Group != null
                                    ? Tuple.Create(at[i] - Toolbar.GroupPad(k), at[i] + widths[i] + Toolbar.GroupPad(k), b.Group)
                                    : Tuple.Create(at[i] + Toolbar.FillInset(k), at[i] + widths[i] - Toolbar.FillInset(k), (string)null));
                            }
                            for (int i = 1; i < fills.Count; i++, pairs++)
                                Check(fills[i].Item1 - fills[i - 1].Item2 >= gap, "khe giữa hai nền k=" + k + " (" + (fills[i - 1].Item3 ?? "nút") + " | " + (fills[i].Item3 ?? "nút") + "): "
                                    + (fills[i].Item1 - fills[i - 1].Item2) + " px, cần ≥ " + gap);
                        }
                    }
            Check(pairs > 200, "đã đo đủ cặp nền: " + pairs);
            // the room for the gaps comes from the tints, not from a wider bar: Gọn still fits 1440 px with the zoom group
            var wide = new BarState { InkHex = "FFFFFF", Tool = "vanish", Pen = "vanish", Zoomable = true, Zoom = 2.5f, Frozen = true };
            Check(Toolbar.NaturalWidth(BarLayout.Bar(wide), true) <= 1440 - 24, "Gọn + nhóm phóng vừa 1440 px: " + Toolbar.NaturalWidth(BarLayout.Bar(wide), true));
        });
        Run("«Kéo trang» vẽ bàn tay mở: bốn ngón thẳng đứng và ngón cái, giữ nét 2 px rõ (cạnh ngón trên điểm ảnh nguyên)", () =>
        {
            foreach (int size in new[] { 20, 24, 30, 36 })
            {
                float u = size / 24f;
                var r = new Rectangle(7, 5, size, size);
                using (var hand = ToolIcons.Hand(r, u))
                {
                    var b = hand.GetBounds();
                    Check(b.Width > 0.75 * size && b.Height > 0.75 * size, "bàn tay đủ lớn ở ô " + size);
                    Check(r.Contains(Rectangle.Round(b)), "bàn tay nằm trong ô " + size);
                    // the finger sides: vertical segments on whole pixels, at least five (four fingers share their sides)
                    var pts = hand.PathPoints;
                    var types = hand.PathTypes;
                    var xs = new HashSet<float>();
                    for (int i = 1; i < pts.Length; i++)
                        if ((types[i] & 0x7) == 1 && Math.Abs(pts[i].X - pts[i - 1].X) < 0.01 && Math.Abs(pts[i].Y - pts[i - 1].Y) > 2 * u)
                        {
                            Check(Math.Abs(pts[i].X - Math.Round(pts[i].X)) < 0.01, "cạnh ngón trên điểm ảnh nguyên ở ô " + size);
                            xs.Add(pts[i].X);
                        }
                    Check(xs.Count >= 5, "đủ cạnh ngón (4 ngón) ở ô " + size + ": " + xs.Count);
                }
            }
        });
        Run("--bar-shot: thanh vẽ thẳng ra ảnh ở 100 %, 125 %, 150 %, có hàng «Thêm» mở", () =>
        {
            int baseW = 1;
            foreach (double k in new[] { 1.0, 1.25, 1.5 })
            {
                var st = new BarState { InkHex = "FFFFFF", Tool = "draw" };
                var shotBar = new Toolbar { MainButtons = () => BarLayout.Bar(st), ChoiceButtons = id => BarLayout.More(st) };
                using (var one = shotBar.Picture(k, null))
                using (var two = shotBar.Picture(k, "extra", "tool:draw", true))
                {
                    Check(one.Width > 300 && one.Height > 40, "có ảnh thanh k=" + k + ": " + one.Width + "×" + one.Height);
                    Check(two.Height > one.Height + 40 * k, "hàng «Thêm» ở trên k=" + k);
                    if (k == 1.0) baseW = one.Width; else Near(k, one.Width / (double)baseW, 0.06, "ảnh to theo tỉ lệ " + k);
                }
            }
        });
        Run("--panel-shot: khung Lớp học vẽ thẳng ra ảnh ở 100 %, 125 %, 150 % (mở và thu), to theo tỉ lệ", () =>
        {
            int baseW = 1, baseH = 1;
            var shotClasses = new List<ClassInfo> { new ClassInfo { Id = "a", Name = "Lớp 6A", Count = 40 }, new ClassInfo { Id = "c", Name = "Lớp 6C", Count = 38 } };
            foreach (double k in new[] { 1.0, 1.25, 1.5 })
            {
                var shotPanel = new ClassPanel();
                using (var open = shotPanel.Picture(k, new PanelState { Classes = shotClasses, CurrentId = "c", Open = true }, "class:groups"))
                using (var tab = shotPanel.Picture(k, new PanelState { Classes = shotClasses, CurrentId = "c", Open = false }))
                {
                    double f = Settings.ToolbarSizeFactor;   // sized like the toolbar (Cài đặt › cỡ thanh)
                    Eq(PanelLayout.Width(k * f) + 2 * (int)Math.Round(16 * k * f), open.Width, "rộng như bố cục k=" + k);
                    Check(open.Height > 400 * k * f, "có ảnh khung k=" + k + ": " + open.Width + "×" + open.Height);
                    Check(tab.Width * 3 < open.Width && tab.Height * 3 < open.Height, "ô thu nhỏ hơn nhiều k=" + k);
                    // the paper of the panel, not the board, at the middle of its first activity tile's left edge region
                    var paper = open.GetPixel(open.Width / 2, open.Height / 2);
                    Check(!Dark(paper), "khung sáng màu giấy k=" + k);
                    Check(Dark(open.GetPixel(2, 2)), "nền bảng xanh quanh khung k=" + k);
                    if (k == 1.0) { baseW = open.Width; baseH = open.Height; }
                    else { Near(k, open.Width / (double)baseW, 0.06, "rộng theo tỉ lệ " + k); Near(k, open.Height / (double)baseH, 0.06, "cao theo tỉ lệ " + k); }
                }
            }
        });
        Run("con trỏ trên thanh công cụ: cửa sổ đặc tự đặt mũi tên, cửa sổ xuyên thấu để yên", () =>
        {
            var solid = new GlassWindow(false);
            var through = new GlassWindow(true);
            try
            {
                var hit = new IntPtr(Win32.HitClient | (Win32.Wm.MouseMove << 16));
                Eq(1L, (long)Win32.SendMessage(solid.Handle, Win32.Wm.SetCursor, solid.Handle, hit), "cửa sổ đặc trả lời WM_SETCURSOR");
                Eq(0L, (long)Win32.SendMessage(through.Handle, Win32.Wm.SetCursor, through.Handle, hit), "cửa sổ xuyên thấu để DefWindowProc lo");
            }
            finally { solid.DestroyHandle(); through.DestroyHandle(); }
        });
        Console.WriteLine("\nTự cập nhật từ Microsoft Store (YC-036)");
        Func<FakeAutoStore, FakeAutoUi, bool, List<string>, AutoUpdater> auto = (st, u, on, counts) => new AutoUpdater(st, u, () => on, counts.Add, 0);
        Action<AutoUpdater, double, double> ticks = (a, from, to) => { for (double t = from; t <= to; t += AutoUpdater.TickSeconds) a.Tick(t).Wait(); };
        var noticeType = typeof(ClassBook).Assembly.GetType("PhanTrang.UpdateNotice", true);
        var anyCtor = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        Run("không hỏi Store lúc khởi động; hỏi sau 90 giây rồi mỗi 6 giờ; không có bản mới thì im lặng", () =>
        {
            var st = new FakeAutoStore(); var u = new FakeAutoUi(); var counts = new List<string>();
            var a = auto(st, u, true, counts);
            ticks(a, 0, 60);
            Eq(0, st.Checks, "chưa hỏi trong lúc mở app");
            ticks(a, 90, 120);
            Eq(1, st.Checks, "hỏi một lần sau 90 giây");
            ticks(a, 150, 3 * 3600);
            Eq(1, st.Checks, "không hỏi lại trước 6 giờ");
            ticks(a, 90 + AutoUpdater.Every, 90 + AutoUpdater.Every + 30);
            Eq(2, st.Checks, "hỏi lại sau 6 giờ");
            Eq(0, u.Shown.Count, "không có bản mới: không báo");
            Eq(AutoUpdater.CountCheck + " " + AutoUpdater.CountCheck, string.Join(" ", counts), "chỉ đếm lần kiểm tra");
            Check(!a.InstallsOnQuit, "không có gì để cài khi tắt");
        });
        Run("không phải bản Store (exe rời) hoặc đã tắt «Tự cập nhật»: không hỏi Store, không báo, không cài", () =>
        {
            foreach (bool store in new[] { false, true })
            {
                var st = new FakeAutoStore { Identity = store, Updates = 1 }; var u = new FakeAutoUi(); var counts = new List<string>();
                var a = auto(st, u, !store, counts);   // exe rời: cài đặt bật; bản Store: cài đặt tắt
                ticks(a, 0, 2 * AutoUpdater.Every);
                Eq(0, st.Checks, (store ? "đã tắt" : "exe rời") + ": không hỏi Store");
                Eq(0, u.Shown.Count + counts.Count, "không báo, không đếm");
                Check(!a.PrepareQuit(), "không cài khi tắt");
                a.OnQuit().Wait();
                Eq(0, st.SilentInstalls + st.Installs, "không cài gì");
            }
        });
        Run("có bản mới: tải ngầm (nếu Windows cho), báo khi rảnh, «Cài khi tắt app» thì cài ngầm lúc thoát", () =>
        {
            var st = new FakeAutoStore { Updates = 1 }; var u = new FakeAutoUi(); var counts = new List<string>();
            var a = auto(st, u, true, counts);
            u.Busy = true;
            ticks(a, 90, 1800);
            Eq(1, st.SilentDownloads, "tải ngầm ngay khi thấy");
            Check(a.Downloaded, "đã tải");
            Eq(0, u.Shown.Count, "đang dạy (bật bảng, đang viết…): không báo");
            u.Busy = false;
            a.Tick(1830).Wait();
            Eq(0, u.Shown.Count, "chờ thêm một nhịp yên");
            a.Tick(1860).Wait();
            Eq("thường", string.Join(",", u.Shown), "báo một lần, loại thường");
            Eq(AutoUpdater.Phase.Asked, a.State, "đang hỏi");
            a.Answer(false, 1870).Wait();
            Eq(1, u.Hidden, "ẩn thông báo sau khi chọn");
            Eq(AutoUpdater.Phase.Later, a.State, "chờ tắt app");
            ticks(a, 1900, 1900 + 2 * AutoUpdater.Every);
            Eq(1, u.Shown.Count, "bản thường: không nhắc lại");
            Eq(0, st.Installs + st.SilentInstalls, "không tự cài giữa giờ");
            Check(a.PrepareQuit(), "thoát: sẽ cài");
            a.OnQuit().Wait();
            Eq(1, st.SilentInstalls, "cài ngầm khi thoát");
            Eq(0, st.Installs, "không cần hộp Store");
            Eq(0, u.Owners, "không mở cửa sổ nào");
            Eq(string.Join(" ", new[] { AutoUpdater.CountCheck, AutoUpdater.CountFound, AutoUpdater.CountLater, AutoUpdater.CountInstall }), string.Join(" ", counts), "đếm usage");
        });
        Run("thông báo không chen vào giờ dạy: bật Phấn Trắng thì ẩn, không trả lời thì tự ẩn; vẫn cài ngầm khi thoát", () =>
        {
            var st = new FakeAutoStore { Updates = 1 }; var u = new FakeAutoUi(); var counts = new List<string>();
            var a = auto(st, u, true, counts);
            ticks(a, 90, 150);
            Eq(1, u.Shown.Count, "báo khi rảnh");
            u.Busy = true;
            a.Tick(180).Wait();
            Eq(1, u.Hidden, "bật bảng: ẩn ngay");
            u.Busy = false;
            ticks(a, 210, 210 + AutoUpdater.Every - 60);
            Eq(1, u.Shown.Count, "không hiện lại ngay sau đó");
            ticks(a, 210 + AutoUpdater.Every, 210 + AutoUpdater.Every + 90);
            Eq(2, u.Shown.Count, "nhắc lại sau 6 giờ");
            ticks(a, 210 + AutoUpdater.Every + 120, 210 + AutoUpdater.Every + 400);
            Eq(2, u.Hidden, "không trả lời: tự ẩn");
            Check(a.PrepareQuit(), "không chọn gì vẫn cài ngầm khi thoát");
            a.OnQuit().Wait();
            Eq(1, st.SilentInstalls, "cài ngầm");
            Check(!counts.Contains(AutoUpdater.CountLater), "không bấm thì không đếm later");
        });
        Run("Windows không có tải ngầm (trước 1803 hoặc Store tắt tự cập nhật): chỉ cài khi thầy cô đồng ý, bằng hộp của Store", () =>
        {
            foreach (bool chooseLater in new[] { false, true })
            {
                var st = new FakeAutoStore { Updates = 1, Silent = false }; var u = new FakeAutoUi(); var counts = new List<string>();
                var a = auto(st, u, true, counts);
                ticks(a, 90, 150);
                Eq(0, st.SilentDownloads, "không tải ngầm");
                Eq(1, u.Shown.Count, "vẫn báo");
                if (chooseLater) a.Answer(false, 160).Wait();
                Eq(chooseLater, a.PrepareQuit(), "thoát: chỉ cài khi đã chọn «Cài khi tắt app»");
                a.OnQuit().Wait();
                Eq(0, st.SilentInstalls, "không cài ngầm");
                Eq(chooseLater ? 1 : 0, st.Installs, "hộp Store khi thoát");
                Eq(0, u.Owners, "trả lại cửa sổ chủ");
            }
        });
        Run("«Cài ngay»: hộp Store, cửa sổ chủ trả lại khi bắt đầu tải; huỷ hoặc lỗi thì quay về «cài khi tắt»", () =>
        {
            var st = new FakeAutoStore { Updates = 1 }; var u = new FakeAutoUi(); var counts = new List<string>();
            var a = auto(st, u, true, counts);
            ticks(a, 90, 150);
            a.Answer(true, 160).Wait();
            Eq(1, st.Installs, "hỏi Store cài");
            Eq(u.Handle, st.Owner, "hộp Store có cửa sổ chủ");
            Eq(0, u.Owners, "trả lại bảng");
            Eq(AutoUpdater.Phase.Installing, a.State, "Windows sẽ đóng app để cài");
            Check(counts.Contains(AutoUpdater.CountInstall), "đếm install");
            st = new FakeAutoStore { Updates = 1, Result = InstallResult.Canceled }; u = new FakeAutoUi(); counts = new List<string>();
            a = auto(st, u, true, counts);
            ticks(a, 90, 150);
            a.Answer(true, 160).Wait();
            Eq(AutoUpdater.Phase.Later, a.State, "huỷ: cài khi tắt");
            st.InstallThrows = true;
            a = auto(st, u, true, counts);
            ticks(a, 90, 150);
            a.Answer(true, 160).Wait();
            Eq(AutoUpdater.Phase.Later, a.State, "Store lỗi: không đổ app, cài khi tắt");
            Eq(0, u.Owners, "trả lại bảng cả khi lỗi");
        });
        Run("bản bắt buộc: báo «Cài ngay» trước, vẫn không ép giữa giờ, nhắc lại sau 6 giờ", () =>
        {
            var st = new FakeAutoStore { Updates = 2, Mandatory = true }; var u = new FakeAutoUi(); var counts = new List<string>();
            var a = auto(st, u, true, counts);
            u.Busy = true;
            ticks(a, 90, 4 * 3600);
            Eq(0, u.Shown.Count + st.Installs + st.SilentInstalls, "đang dạy: không báo, không cài");
            u.Busy = false;
            ticks(a, 4 * 3600 + 30, 4 * 3600 + 60);
            Eq("bắt buộc", string.Join(",", u.Shown), "báo bắt buộc");
            a.Answer(false, 4 * 3600 + 70).Wait();
            ticks(a, 4 * 3600 + 100, 4 * 3600 + 100 + AutoUpdater.Every + 90);
            Eq(2, u.Shown.Count, "bắt buộc: nhắc lại sau 6 giờ");
            Eq(0, st.Installs + st.SilentInstalls, "không tự cài");
            using (var f = (System.Windows.Forms.Form)Activator.CreateInstance(noticeType, anyCtor, null, new object[] { true, 1f }, null))
            {
                Eq(AutoUpdater.NowButton, ((System.Windows.Forms.Control)noticeType.GetField("First").GetValue(f)).Text, "bắt buộc: «Cài ngay» đứng trước");
                Eq(AutoUpdater.MandatoryTitle, (string)noticeType.GetProperty("TitleText").GetValue(f, null), "tiêu đề bắt buộc");
            }
            using (var f = (System.Windows.Forms.Form)Activator.CreateInstance(noticeType, anyCtor, null, new object[] { false, 1f }, null))
                Eq(AutoUpdater.LaterButton, ((System.Windows.Forms.Control)noticeType.GetField("First").GetValue(f)).Text, "thường: «Cài khi tắt app» đứng trước");
        });
        Run("lỗi mạng khi hỏi Store: không báo gì, thử lại sau 1 giờ; tải ngầm lỗi vẫn báo", () =>
        {
            var st = new FakeAutoStore { Updates = 1, CheckThrows = true }; var u = new FakeAutoUi(); var counts = new List<string>();
            var a = auto(st, u, true, counts);
            ticks(a, 90, 90 + AutoUpdater.RetryAfter - 30);
            Eq(1, st.Checks, "một lần");
            Eq(0, u.Shown.Count, "không báo lỗi cho thầy cô");
            st.CheckThrows = false; st.DownloadThrows = true;
            ticks(a, 90 + AutoUpdater.RetryAfter, 90 + AutoUpdater.RetryAfter + 90);
            Eq(2, st.Checks, "thử lại sau 1 giờ");
            Check(!a.Downloaded, "tải ngầm lỗi");
            Eq(1, u.Shown.Count, "vẫn báo có bản mới");
        });
        Run("hàng «Tự cập nhật» ở Nâng cao: bật sẵn, lưu caidat.ini; khoá usage hợp lệ", () =>
        {
            Eq("Tự cập nhật", SettingsPages.Title("autoUpdate"), "tên hàng");
            Eq("Tải bản mới ngầm, cài khi tắt app", SettingsPages.Help("autoUpdate"), "một dòng giải thích");
            string folder = Path.Combine(Tmp, "tu-cap-nhat");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "caidat.ini"), "usageStats=0\r\n", Encoding.UTF8);
            Settings.Dir = folder;
            try
            {
                Settings.Load();
                Check(Settings.AutoUpdate, "mặc định bật");
                Settings.AutoUpdate = false;
                Check(File.ReadAllText(Path.Combine(folder, "caidat.ini")).Contains("autoUpdate=0"), "ghi vào caidat.ini");
                Settings.Load();
                Check(!Settings.AutoUpdate, "đọc lại");
            }
            finally { Settings.Dir = null; Settings.Load(); }
            foreach (var key in new[] { AutoUpdater.CountCheck, AutoUpdater.CountFound, AutoUpdater.CountInstall, AutoUpdater.CountLater })
                Check(Usage.ValidKey(key), "khoá usage hợp lệ: " + key);
        });

        Console.WriteLine("\nChữ không mất phần dưới (ạ ợ ụ g y) ở phần cập nhật và Cài đặt (YC-036)");
        var tallTexts = new[] { StoreUpdate.Checking, "Phấn Trắng 1.3.1", "Miễn phí, không quảng cáo", "Thanh công cụ, Lớp học, phóng to, hai màn hình", "Kiểm tra bản mới",
            AutoUpdater.Title, AutoUpdater.MandatoryTitle, AutoUpdater.LaterButton, AutoUpdater.NowButton, "ạ ợ ụ g y Ặ Ẫ" };
        Run("chiều cao một dòng lấy từ số đo của phông (GDI), đủ cho chữ cao nhất ở 80 %, 100 %, 125 %, 150 %", () =>
        {
            foreach (float k in new[] { 0.8f, 1f, 1.25f, 1.5f })
                foreach (var font in new[] { Ui.ItemTitle(k), Ui.Caption(k), Ui.Body(k), Ui.Button(k), Fonts.Get("uiBold", 22 * k) })
                    using (font)
                        foreach (var s in tallTexts)
                            Check(Ui.LineHeight(font) >= Ui.Measure(s, font).Height, "«" + s + "» ở k=" + k + ", " + font.Size + "px: dòng " + Ui.LineHeight(font) + " < chữ " + Ui.Measure(s, font).Height);
        });
        Run("viên «Cập nhật: …» trên thanh công cụ đủ cao cho chữ (cỡ nhỏ đến 150 %)", () =>
        {
            using (var bmp = new Bitmap(1, 1))
            using (var g = Graphics.FromImage(bmp))
                foreach (double k in new[] { 0.8, 1, 1.25, 1.5 })
                    foreach (bool bold in new[] { true, false })
                        using (var f = Fonts.Get(bold ? "uiSemi" : "ui", (float)Math.Round(13 * k)))
                            foreach (var s in new[] { "Cập nhật: " + StoreUpdate.Checking, StoreUpdate.Downloading })
                            {
                                var size = g.MeasureString(s, f, PointF.Empty, StringFormat.GenericTypographic);
                                Check(Math.Max(size.Height, f.GetHeight(g)) <= Math.Round(32 * k), "k=" + k + ": chữ cao " + size.Height + " trong viên " + Math.Round(32 * k));
                            }
        });
        Run("thông báo bản mới: ô tiêu đề và lời ≥ chiều cao chữ đo được, nút nằm trong khung, ở mọi cỡ", () =>
        {
            foreach (float k in new[] { 0.8f, 1f, 1.25f, 1.5f })
                foreach (bool mandatory in new[] { false, true })
                    using (var f = (System.Windows.Forms.Form)Activator.CreateInstance(noticeType, anyCtor, null, new object[] { mandatory, k }, null))
                    {
                        var title = (Rectangle)noticeType.GetField("TitleRect").GetValue(f);
                        var body = (Rectangle)noticeType.GetField("BodyRect").GetValue(f);
                        using (var tf = Ui.ItemTitle(k)) using (var bf = Ui.Body(k))
                        {
                            string tt = (string)noticeType.GetProperty("TitleText").GetValue(f, null), bt = (string)noticeType.GetProperty("BodyText").GetValue(f, null);
                            Check(title.Height >= Ui.Measure(tt, tf, title.Width, true).Height && title.Height >= Ui.LineHeight(tf), "tiêu đề đủ cao ở k=" + k);
                            Check(body.Height >= Ui.Measure(bt, bf, body.Width, true).Height && body.Height >= Ui.LineHeight(bf), "lời đủ cao ở k=" + k);
                        }
                        foreach (var name in new[] { "First", "Second" })
                        {
                            var b = (System.Windows.Forms.Control)noticeType.GetField(name).GetValue(f);
                            Check(f.ClientRectangle.Contains(b.Bounds), name + " nằm trong khung ở k=" + k);
                            Check(b.Top >= body.Bottom, name + " dưới lời");
                            using (var bf = Ui.Button(k)) Check(b.Height >= Ui.LineHeight(bf), "nút đủ cao cho chữ");
                        }
                    }
        });
        Run("Cài đặt (Giới thiệu, Cơ bản, Nâng cao): không hàng nào cắt mất phần dưới chữ, cả ở 125 % và 150 %", () => inSettingsWindow("yc036-chu", (win, type, body) =>
        {
            foreach (var page in new[] { SettingsPages.About, SettingsPages.Basic, SettingsPages.Advanced })
            {
                type.GetMethod("ShowPage").Invoke(win, new object[] { page });
                var card = body.Controls[0].Controls.Cast<System.Windows.Forms.Control>().First(c => c.GetType().Name == "SettingsCard");
                var cut = (List<string>)card.GetType().GetMethod("Clipped").Invoke(card, null);
                Check(cut.Count == 0, page + ": chữ bị cắt: " + string.Join(" / ", cut));
            }
            var cardType = typeof(ClassBook).Assembly.GetType("PhanTrang.SettingsCard", true);
            foreach (float k in new[] { 1.25f, 1.5f })
                using (var c = (System.Windows.Forms.Control)Activator.CreateInstance(cardType, anyCtor, null, new object[] { (int)(700 * k), k }, null))
                {
                    foreach (var s in tallTexts) cardType.GetMethod("AddRow").Invoke(c, new object[] { s, "Miễn phí, không quảng cáo · ạ ợ ụ g y", new System.Windows.Forms.Label { Width = 40, Height = 10 }, null, null });
                    var cut = (List<string>)cardType.GetMethod("Clipped").Invoke(c, null);
                    Check(cut.Count == 0, "k=" + k + ": " + string.Join(" / ", cut));
                }
        }));
        // ---- pixel checks: the lowest inked pixel of every text with a mark below (ụ ạ ợ ệ ộ ị…) is strictly inside its box ----
        const string dotBelow = "ạặậẹệịọộợụựỵẠẶẬẸỆỊỌỘỢỤỰỴgjpqy";
        Func<string, bool> hasLow = s => s != null && s.Any(ch => dotBelow.IndexOf(ch) >= 0);
        // draws 's' with Ui.Text in 'box' and without any clipping; both must be the same picture, and the ink must end
        // at least one clear row above the box's bottom
        Func<string, Font, Size, System.Windows.Forms.TextFormatFlags, string> inkInside = (s, font, box, flags) =>
        {
            int pad = box.Height * 2 + 8;
            var at = new Rectangle(4, pad, box.Width, box.Height);
            using (var clipped = new Bitmap(box.Width + 8, box.Height + 2 * pad))
            using (var free = new Bitmap(box.Width + 8, box.Height + 2 * pad))
            {
                using (var g = Graphics.FromImage(clipped)) { g.Clear(Color.White); Ui.Text(g, s, font, Color.Black, at, flags); }
                using (var g = Graphics.FromImage(free)) { g.Clear(Color.White); System.Windows.Forms.TextRenderer.DrawText(g, s, font, at, Color.Black, flags | System.Windows.Forms.TextFormatFlags.NoPrefix | System.Windows.Forms.TextFormatFlags.NoPadding | System.Windows.Forms.TextFormatFlags.NoClipping); }
                int low = Ui.LowestInk(free, new Rectangle(0, 0, free.Width, free.Height), Color.White);
                if (low < 0) return "«" + s + "»: không thấy chữ";
                if (low >= at.Bottom - 1) return "«" + s + "» " + font.Size + "px: nét thấp nhất ở hàng " + (low - at.Top) + ", ô cao " + at.Height;
                for (int y = 0; y < free.Height; y++)
                    for (int x = 0; x < free.Width; x++)
                        if (clipped.GetPixel(x, y) != free.GetPixel(x, y)) return "«" + s + "» " + font.Size + "px: bị cắt ở hàng " + (y - at.Top);
                return null;
            }
        };
        var single = System.Windows.Forms.TextFormatFlags.SingleLine | System.Windows.Forms.TextFormatFlags.EndEllipsis;
        Func<float, string[][]> aboutRows = k => new[] { new[] { "Phấn Trắng 1.3.1", "Miễn phí, không quảng cáo" }, new[] { "Hướng dẫn", "Thanh công cụ, Lớp học, phóng to, hai màn hình" },
            new[] { "Thư mục cài đặt", @"C:\Program Files\WindowsApps\PhanTrang" } };
        // a settings card with the page's real rows at scale k, drawn off screen; returns the problems found
        Func<string, string[][], float, List<string>> checkCard = (page, rows, k) =>
        {
            var bad = new List<string>();
            var cardType = typeof(ClassBook).Assembly.GetType("PhanTrang.SettingsCard", true);
            using (var c = (System.Windows.Forms.Control)Activator.CreateInstance(cardType, anyCtor, null, new object[] { (int)Math.Round(720 * k), k }, null))
            {
                foreach (var r in rows) cardType.GetMethod("AddRow").Invoke(c, new object[] { r[0], r[1], new System.Windows.Forms.Label { Width = (int)(150 * k), Height = (int)(32 * k) }, null, null });
                var boxes = (List<object[]>)cardType.GetMethod("TextBoxes").Invoke(c, null);
                using (var bmp = new Bitmap(c.Width, c.Height))
                {
                    c.DrawToBitmap(bmp, new Rectangle(0, 0, c.Width, c.Height));
                    using (var tf = Ui.ItemTitle(k)) using (var df = Ui.Caption(k))
                        foreach (var b in boxes)
                        {
                            string s = (string)b[0]; var rect = (Rectangle)b[2]; int top = (int)b[3], h = (int)b[4], w = (int)b[5];
                            if (!hasLow(s)) continue;
                            var problem = inkInside(s, (bool)b[1] ? tf : df, rect.Size, single);
                            if (problem != null) bad.Add(page + " k=" + k + ": " + problem);
                            // in the card itself: at least 6 px (scaled) of clear row under the lowest ink
                            int low = Ui.LowestInk(bmp, new Rectangle(0, top + 1, w, h - 1), Theme.Cream);
                            if (low > top + h - 1 - (int)Math.Round(6 * k)) bad.Add(page + " k=" + k + ": «" + s + "» sát đáy hàng (" + (top + h - 1 - low) + " px)");
                        }
                }
            }
            return bad;
        };
        Run("Cài đặt ở 80 %, 100 %, 125 %, 150 %: nét thấp nhất của chữ có dấu dưới (ụ ạ ợ ệ ộ ị) nằm hẳn trong ô, cách đáy hàng ≥ 6 px (soát điểm ảnh)", () =>
        {
            var bad = new List<string>();
            foreach (float k in new[] { 0.8f, 1f, 1.25f, 1.5f })
            {
                bad.AddRange(checkCard("Cơ bản", SettingsPages.BasicRows.Select(r => new[] { r[1], r[3] }).ToArray(), k));
                bad.AddRange(checkCard("Nâng cao", SettingsPages.AdvancedRows.Select(r => new[] { r[1], r[3] }).ToArray(), k));
                bad.AddRange(checkCard("Giới thiệu", aboutRows(k), k));
                using (var f = Fonts.Get("ui", 12.5f * k))
                    foreach (var s in new[] { "Đang chọn: Thước kẻ", "Đang chọn: Bút dạ quang" })
                    {
                        var p = inkInside(s, f, new Size((int)(400 * k), Ui.LineHeight(f)), System.Windows.Forms.TextFormatFlags.Left);
                        if (p != null) bad.Add("Đang chọn k=" + k + ": " + p);
                    }
                // a box sized by hand too short (as Font.Height was) is grown by Ui.Text, never cut
                using (var f = Ui.ItemTitle(k))
                    using (var bmp = new Bitmap((int)(400 * k), 200))
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.Clear(Color.White);
                        Ui.Text(g, "Cỡ thanh công cụ", f, Color.Black, new Rectangle(0, 50, bmp.Width, f.Height), single);
                        int low = Ui.LowestInk(bmp, new Rectangle(0, 0, bmp.Width, 200), Color.White);
                        int want = 50 + Ui.InkBottom("Cỡ thanh công cụ", f);
                        if (low != want) bad.Add("Ui.Text k=" + k + ": ô thấp vẫn cắt dấu dưới ụ (" + low + " ≠ " + want + ")");
                    }
            }
            Check(bad.Count == 0, string.Join(" | ", bad.Take(6)));
        });
        Run("cửa sổ Cài đặt thật (mọi trang): không chữ nào sát đáy hàng", () => inSettingsWindow("yc036-diem-anh", (win, type, body) =>
        {
            var bad = new List<string>();
            float k = (float)type.GetField("k", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(win);
            foreach (var page in new[] { SettingsPages.Basic, SettingsPages.Advanced, SettingsPages.About })
            {
                type.GetMethod("ShowPage").Invoke(win, new object[] { page });
                var card = body.Controls[0].Controls.Cast<System.Windows.Forms.Control>().First(c => c.GetType().Name == "SettingsCard");
                var boxes = (List<object[]>)card.GetType().GetMethod("TextBoxes").Invoke(card, null);
                using (var bmp = new Bitmap(card.Width, card.Height))
                {
                    card.DrawToBitmap(bmp, new Rectangle(0, 0, card.Width, card.Height));
                    foreach (var b in boxes)
                    {
                        int top = (int)b[3], h = (int)b[4], w = (int)b[5];
                        int low = Ui.LowestInk(bmp, new Rectangle(0, top + 1, w, h - 1), Theme.Cream);
                        if (low > top + h - 1 - (int)Math.Round(6 * k)) bad.Add(page + ": «" + b[0] + "»");
                    }
                }
            }
            Check(bad.Count == 0, string.Join(" | ", bad));
        }));
        Run("thông báo bản mới: chữ có dấu dưới nằm hẳn trong ô ở mọi cỡ (soát điểm ảnh)", () =>
        {
            var bad = new List<string>();
            foreach (float k in new[] { 0.8f, 1f, 1.25f, 1.5f })
                foreach (bool mandatory in new[] { false, true })
                    using (var f = (System.Windows.Forms.Form)Activator.CreateInstance(noticeType, anyCtor, null, new object[] { mandatory, k }, null))
                    using (var tf = Ui.ItemTitle(k)) using (var bf = Ui.Body(k))
                    {
                        var p1 = inkInside((string)noticeType.GetProperty("TitleText").GetValue(f, null), tf, ((Rectangle)noticeType.GetField("TitleRect").GetValue(f)).Size, System.Windows.Forms.TextFormatFlags.WordBreak);
                        var p2 = inkInside((string)noticeType.GetProperty("BodyText").GetValue(f, null), bf, ((Rectangle)noticeType.GetField("BodyRect").GetValue(f)).Size, System.Windows.Forms.TextFormatFlags.WordBreak);
                        foreach (var p in new[] { p1, p2 }) if (p != null) bad.Add("k=" + k + ": " + p);
                    }
            Check(bad.Count == 0, string.Join(" | ", bad));
        });
        Console.WriteLine("\nMỗi màn hình một bảng: lõi (YC-039)");
        var scrMain = new ScreenInfo { Bounds = new RECT(0, 0, 1920, 1080), Work = new RECT(0, 0, 1920, 1040), Scale = 1 };
        var scrRight = new ScreenInfo { Bounds = new RECT(1920, 0, 3200, 800), Work = new RECT(1920, 0, 3200, 800), Scale = 1 };
        var scrLeft = new ScreenInfo { Bounds = new RECT(-2560, -360, 0, 1080), Work = new RECT(-2560, -360, 0, 1040), Scale = 1.5 };
        Func<string, Func<MonitorBoard>> bareBoards = tool => () => MonitorBoard.Bare(new ToolState { Tool = tool });
        // the app's own steps for a press, a move and a release (TeacherApp.Pressed / Frame / Released)
        Func<BoardSet, int, int, MonitorBoard> pressAt = (set, x, y) =>
        {
            var b = set.At(x, y);
            if (b == null) return null;
            var sc = b.ToLayer(new POINT(x, y));
            set.BeginPress(b, sc);
            b.PressTool(sc);
            return b;
        };
        Action<BoardSet, int, int> moveTo = (set, x, y) =>
        {
            if (set.LeftOff(x, y) != null) return;
            var h = set.Held;
            if (h != null && !h.PinchHold) h.DragTo(h.ToLayer(new POINT(x, y)), false, null);
        };
        Func<BoardSet, MonitorBoard> releaseLeft = set => set.Release();
        Run("BoardSet.Plan: một màn; hai màn «each»; ba màn có toạ độ âm; hai màn «one» chỉ màn của thanh", () =>
        {
            var one = BoardSet.Plan(new[] { scrMain }, true, scrMain);
            Eq(1, one.Count, "một màn: một bảng");
            var two = BoardSet.Plan(new[] { scrRight, scrMain }, true, scrRight);
            Eq(2, two.Count, "hai màn: hai bảng");
            Check(two[0].Bounds.SameAs(scrMain.Bounds), "màn chính (chứa 0,0) đứng đầu");
            var threeScr = BoardSet.Plan(new[] { scrRight, scrLeft, scrMain, scrMain }, true, scrMain);
            Eq(3, threeScr.Count, "ba màn, màn trùng chỉ tính một lần");
            Check(threeScr[0].Bounds.SameAs(scrMain.Bounds) && threeScr[1].Bounds.SameAs(scrLeft.Bounds) && threeScr[2].Bounds.SameAs(scrRight.Bounds), "chính trước, rồi trái sang phải");
            var singleScr = BoardSet.Plan(new[] { scrMain, scrRight }, false, scrRight);
            Eq(1, singleScr.Count, "«one»: một bảng");
            Check(singleScr[0].Bounds.SameAs(scrRight.Bounds), "«one»: ở màn của thanh");
            Check(BoardSet.Plan(new[] { scrRight, scrMain }, false, new ScreenInfo())[0].Bounds.SameAs(scrMain.Bounds), "thanh chưa có màn: màn chính");
            Eq(0, BoardSet.Plan(new[] { new ScreenInfo() }, true, new ScreenInfo()).Count, "màn rỗng không có bảng");
        });
        Run("BoardSet.At: đúng mép (mép phải thuộc màn bên cạnh), ngoài mọi màn → null", () =>
        {
            var set = new BoardSet(bareBoards("draw"));
            set.Arrange(new[] { scrLeft, scrMain, scrRight }, true, scrMain);
            Eq(3, set.All.Count, "ba bảng");
            Check(set.At(1919, 500).Monitor.SameAs(scrMain.Bounds), "x=1919 còn ở màn chính");
            Check(set.At(1920, 500).Monitor.SameAs(scrRight.Bounds), "x=1920 là màn phải");
            Check(set.At(-1, -360).Monitor.SameAs(scrLeft.Bounds), "toạ độ âm: màn trái");
            Check(set.At(0, 0).Monitor.SameAs(scrMain.Bounds), "x=0 là màn chính, không phải màn trái");
            Check(set.At(2500, 900) == null, "dưới màn phải (thấp hơn): không có bảng");
            Check(set.At(5000, 10) == null, "ngoài mọi màn");
            Eq(1, BoardSet.IndexAt(new[] { scrMain, scrRight }, 1920, 0), "IndexAt mép phải");
            Eq(-1, BoardSet.IndexAt(new[] { scrMain, scrRight }, 3200, 0), "IndexAt ngoài");
            Check(set.Main.Monitor.SameAs(scrMain.Bounds), "bảng của thanh = màn của thanh");
        });
        Run("định tuyến: nhấn-kéo ở màn 2 → nét chỉ ở Stage 2; Hoàn tác màn 2 chỉ gỡ nét đó", () =>
        {
            var set = new BoardSet(bareBoards("draw"));
            set.Arrange(new[] { scrMain, scrRight }, true, scrMain);
            MonitorBoard b1 = set.At(100, 100), b2 = set.At(2000, 100);
            Check(b1 != null && b2 != null && b1 != b2, "hai bảng khác nhau");
            pressAt(set, 300, 300); moveTo(set, 340, 330); moveTo(set, 400, 380); releaseLeft(set);
            Eq(1, b1.Stage.Current.Marks.Count, "nét ở màn 1");
            Check(pressAt(set, 2000, 200) == b2, "nhấn ở màn 2 về bảng 2");
            Check(set.Held == b2 && b2.LeftHeld && !b1.LeftHeld, "đang giữ ở bảng 2");
            moveTo(set, 2050, 240); moveTo(set, 2100, 300);
            Check(b2.Stage.IsDrawing && !b1.Stage.IsDrawing, "chỉ bảng 2 đang vẽ");
            Check(releaseLeft(set) == b2, "buông kết thúc ở bảng 2");
            Eq(1, b2.Stage.Current.Marks.Count, "nét ở Stage 2");
            Eq(1, b1.Stage.Current.Marks.Count, "Stage 1 không thêm nét");
            var pts = ((PenMark)b2.Stage.Current.Marks[0]).Pts;
            Check(pts[0].X < 200 && pts[0].X >= 0, "nét theo toạ độ của màn 2 (bắt đầu từ mép trái của nó)");
            b2.Stage.Undo();
            Eq(0, b2.Stage.Current.Marks.Count, "Hoàn tác màn 2 gỡ nét");
            Eq(1, b1.Stage.Current.Marks.Count, "nét màn 1 còn nguyên");
            Check(b1.Stage.CanUndo && !b2.Stage.CanUndo, "lịch sử Hoàn tác riêng");
        });
        Run("trạng thái riêng: đổi màu/độ dày màn 1 → Stage 1 xanh, Stage 2 vẫn đỏ", () =>
        {
            var set = new BoardSet(bareBoards("draw"));
            set.Arrange(new[] { scrMain, scrRight }, true, scrMain);
            MonitorBoard b1 = set.At(10, 10), b2 = set.At(2000, 10);
            b1.ApplyTools(); b2.ApplyTools();
            Eq(Catalog.Hex("C62828"), b2.Stage.InkColor, "mặc định đỏ");
            b1.Tools.Ink = "blue"; b1.Tools.PenWidth = "thick";
            b1.ApplyTools(); b2.ApplyTools();
            Eq(Catalog.Hex("1E5AA8"), b1.Stage.InkColor, "màn 1 xanh");
            Eq(Catalog.Hex("C62828"), b2.Stage.InkColor, "màn 2 vẫn đỏ");
            Check(b1.Stage.WidthFactor != b2.Stage.WidthFactor || Catalog.WidthFactorOf("thick") == Catalog.WidthFactorOf("medium"), "độ dày riêng");
            Check(b1.Tools != b2.Tools, "mỗi bảng một ToolState");
        });
        Run("bộ bắt chuột: màn 1 Chuột, màn 2 Viết → chỉ khung màn 2; nhấn màn 1 đi xuống Windows, màn 2 bị giữ", () =>
        {
            var set = new BoardSet(bareBoards("draw"));
            set.Arrange(new[] { scrMain, scrRight }, true, scrMain);
            MonitorBoard b1 = set.At(10, 10), b2 = set.At(2000, 10);
            b1.Tools.Tool = "mouse";
            var plan = BoardSet.CapturePlan(set.All);
            Eq(1, plan.Length, "một khung");
            Check(plan[0].Bounds.SameAs(scrRight.Bounds), "khung của màn 2");
            var seen = new List<GateEvent>();
            var gate = new ClickGate { Capturing = true, CaptureAreas = plan, BypassProbe = () => false, Report = e => seen.Add(e) };
            Check(!gate.Decide(Win32.Wm.LButtonDown, false, new POINT(500, 500)), "nhấn ở màn 1 (Chuột) đi xuống Windows");
            Check(!gate.Decide(Win32.Wm.LButtonUp, false, new POINT(500, 500)), "buông ở màn 1");
            Check(!gate.Decide(Win32.Wm.MouseMove, false, new POINT(500, 500)) && seen.Count == 0, "di chuột ở màn 1 không báo");
            Check(gate.Decide(Win32.Wm.LButtonDown, false, new POINT(2500, 300)), "nhấn ở màn 2 (Viết) bị giữ");
            Check(gate.Decide(Win32.Wm.LButtonUp, false, new POINT(2500, 300)), "buông ở màn 2");
            b2.Tools.Tool = "mouse";
            Eq(0, BoardSet.CapturePlan(set.All).Length, "cả hai Chuột: không khung nào (app thôi bắt chuột)");
            b1.Tools.Tool = "pointer";
            Check(BoardSet.CapturePlan(set.All)[0].Bounds.SameAs(scrMain.Bounds), "màn 1 Chỉ: khung màn 1");
        });
        Run("bộ bắt chuột: màn Chuột vẫn bắt khi đang đặt ảnh hoặc đứng hình; lăn chuột theo màn dưới chuột", () =>
        {
            var set = new BoardSet(bareBoards("mouse"));
            set.Arrange(new[] { scrMain, scrRight }, true, scrMain);
            MonitorBoard b1 = set.At(10, 10), b2 = set.At(2000, 10);
            Eq(0, BoardSet.CapturePlan(set.All).Length, "cả hai Chuột");
            b2.Stage.Pictures.Begin(PictureMark.FromBytes(Png(40, 30)), new PointF(100, 100));
            Check(BoardSet.CapturePlan(set.All).Length == 1 && BoardSet.CapturePlan(set.All)[0].Bounds.SameAs(scrRight.Bounds), "đang đặt ảnh ở màn 2: bắt ở màn 2");
            b2.Stage.Pictures.Cancel();
            b1.Stage.Freeze(new Bitmap(1920, 1080));
            var plan = BoardSet.CapturePlan(set.All);
            Check(plan.Length == 1 && plan[0].Bounds.SameAs(scrMain.Bounds) && plan[0].NoBypass, "đứng hình màn 1: bắt ở màn 1, không cho phím bấm xuyên");
            b1.Stage.Unfreeze();
            // wheel: board 1 zoomed in on a board page, board 2 not
            b1.Tools.Tool = "draw"; b2.Tools.Tool = "draw";
            b1.Stage.SetBoard("green"); b2.Stage.SetBoard("green");
            Check(b1.Zoom.In(new PointF(960, 540)), "phóng màn 1");
            plan = BoardSet.CapturePlan(set.All);
            Check(plan[0].Pans && !plan[1].Pans, "chỉ màn 1 được lăn để dời trang");
            bool ctrl = false;
            var gate = new ClickGate { Capturing = true, WheelZooms = true, WheelPans = true, CaptureAreas = plan, BypassProbe = () => false, KeyProbe = vk => ctrl && vk == Win32.Vk.Ctrl, Report = e => { } };
            Check(gate.Decide(ClickGate.WmMouseWheel, false, new POINT(500, 400), 120u << 16), "lăn thường ở màn 1 (đã phóng): của Phấn Trắng");
            Check(!gate.Decide(ClickGate.WmMouseWheel, false, new POINT(2500, 400), 120u << 16), "lăn thường ở màn 2 (100%): đi xuống Windows");
            ctrl = true;
            Check(gate.Decide(ClickGate.WmMouseWheel, false, new POINT(2500, 400), 120u << 16), "Ctrl+lăn ở màn 2: phóng màn 2");
            Check(!gate.Decide(ClickGate.WmMouseWheel, false, new POINT(5000, 400), 120u << 16), "ngoài mọi màn: đi xuống");
        });
        Run("kéo nét từ màn 2 sang màn 1 → nét kết thúc, không kẹt «đang giữ»", () =>
        {
            var set = new BoardSet(bareBoards("draw"));
            set.Arrange(new[] { scrMain, scrRight }, true, scrMain);
            MonitorBoard b1 = set.At(10, 10), b2 = set.At(2000, 10);
            pressAt(set, 2300, 400); moveTo(set, 2250, 420); moveTo(set, 2000, 420);
            Check(b2.Stage.IsDrawing, "đang vẽ ở màn 2");
            moveTo(set, 1900, 420);
            Check(set.Held == null && !b2.LeftHeld && !b2.Stage.IsDrawing, "ra khỏi màn 2: nét kết thúc, hết giữ");
            moveTo(set, 1500, 420);
            Eq(0, b1.Stage.Current.Marks.Count, "không vẽ sang màn 1");
            Check(releaseLeft(set) == null, "buông sau đó: không còn gì để kết thúc");
            Eq(1, b2.Stage.Current.Marks.Count, "nét ở màn 2 giữ nguyên");
            Check(pressAt(set, 500, 500) == b1 && set.Held == b1, "nhấn lại ở màn 1 bình thường");
            releaseLeft(set);
        });
        Run("chế độ «one»: chỉ một bảng, theo thanh sang màn khác vẫn là bảng đó (giữ trang)", () =>
        {
            var set = new BoardSet(bareBoards("draw"));
            var first = set.Main;
            var ch = set.Arrange(new[] { scrMain }, false, scrMain);
            Eq(1, set.All.Count, "một bảng");
            Check(ch.Moved.Contains(first) && first.Monitor.SameAs(scrMain.Bounds), "đặt lên màn của thanh");
            first.Stage.SetBoard("green");
            pressAt(set, 300, 300); moveTo(set, 360, 360); releaseLeft(set);
            Eq(1, first.Stage.Current.Marks.Count, "một nét trên trang bảng");
            var left = new List<MonitorBoard>();
            ch = set.Arrange(new[] { scrRight }, false, scrRight, b => left.Add(b));
            Check(set.Main == first && set.All.Count == 1, "vẫn một bảng, cùng đối tượng");
            Check(left.Contains(first) && first.Monitor.SameAs(scrRight.Bounds), "báo rời màn cũ rồi phủ màn mới");
            Eq(1, first.Stage.Current.Marks.Count, "nét trang bảng còn");
            Check(set.At(500, 500) == null && set.At(2000, 10) == first, "màn cũ thành chuột thường");
            Eq(1, BoardSet.CapturePlan(set.All).Length, "một khung bắt chuột");
            ch = set.Arrange(new[] { scrRight }, false, scrRight);
            Eq(0, ch.Moved.Count + ch.Added.Count + ch.Gone.Count, "không đổi gì thì không làm gì");
        });
        Run("chế độ «each»: màn tháo ra thì bảng được giữ, cắm lại cùng chỗ → cùng Stage, nét còn", () =>
        {
            var set = new BoardSet(bareBoards("draw"));
            set.Arrange(new[] { scrMain, scrRight }, true, scrMain);
            var b2 = set.At(2000, 10);
            b2.Show();
            pressAt(set, 2000, 100); moveTo(set, 2100, 200); releaseLeft(set);
            var ch = set.Arrange(new[] { scrMain }, true, scrMain);
            Check(ch.Gone.Contains(b2) && !b2.Visible && set.All.Count == 1, "màn 2 tháo: bảng 2 ẩn, còn một bảng");
            ch = set.Arrange(new[] { scrMain, scrRight }, true, scrMain);
            Check(ch.Added.Contains(b2) && set.At(2000, 10) == b2, "cắm lại: đúng bảng cũ");
            Eq(1, b2.Stage.Current.Marks.Count, "nét còn");
        });
        Run("chế độ «each»: bảng đang dùng (một màn) ở lại màn của thanh; Main theo thanh", () =>
        {
            var set = new BoardSet(bareBoards("draw"));
            var first = set.Main;
            set.Arrange(new[] { scrRight }, false, scrRight);
            set.Arrange(new[] { scrMain, scrRight }, true, scrRight);
            Check(set.At(2000, 10) == first && set.Main == first, "bảng cũ ở màn của thanh (màn phải)");
            set.Arrange(new[] { scrMain, scrRight }, true, scrMain);
            Check(set.Main == set.At(10, 10) && set.Main != first, "thanh sang màn chính: Main là bảng màn chính");
        });
        Run("ClickGate.CaptureAreas: rỗng hay một khung rỗng = cả desktop như cũ; CaptureArea đặt một khung", () =>
        {
            var gate = new ClickGate { Capturing = true, BypassProbe = () => false, Report = e => { } };
            gate.CaptureAreas = new GateArea[0];
            Check(gate.Decide(Win32.Wm.LButtonDown, false, new POINT(-9000, 9000)), "mảng rỗng: cả desktop");
            gate.Decide(Win32.Wm.LButtonUp, false, new POINT(-9000, 9000));
            gate.CaptureAreas = new[] { new GateArea(new RECT(), true, true) };
            Check(gate.Decide(Win32.Wm.LButtonDown, false, new POINT(9000, 9000)), "một khung rỗng: cả desktop");
            gate.Decide(Win32.Wm.LButtonUp, false, new POINT(9000, 9000));
            gate.CaptureArea = new RECT(0, 0, 100, 100);
            Eq(1, gate.CaptureAreas.Length, "một khung");
            Check(gate.CaptureArea.SameAs(new RECT(0, 0, 100, 100)), "đọc lại khung");
            Check(!gate.Decide(Win32.Wm.LButtonDown, false, new POINT(100, 50)), "ngoài khung");
            gate.CaptureAreas = new[] { new GateArea(new RECT(0, 0, 100, 100), true, false), new GateArea(new RECT(100, 0, 200, 100), true, false) };
            Check(gate.Decide(Win32.Wm.LButtonDown, false, new POINT(150, 50)), "khung thứ hai");
            Check(gate.Decide(Win32.Wm.LButtonUp, false, new POINT(250, 50)), "buông ngoài vẫn của bảng (đã giữ)");
        });
        Run("ToolState: bảng mới theo lựa chọn đã lưu; đổi trên bảng nào thì lưu làm mặc định; đổi từ ngoài chỉ vào bảng được chỉ", () =>
        {
            string folder = Path.Combine(Tmp, "yc039-tools");
            Directory.CreateDirectory(folder);
            Settings.Dir = folder;
            try
            {
                Settings.Load();
                Eq("each", Settings.ToolbarScreens, "mặc định «each» từ YC-040");
                Check(Settings.EachScreen, "each"); Settings.ToolbarScreens = "one"; Check(!Settings.EachScreen, "one");
                Settings.ToolbarScreens = "each"; Check(Settings.EachScreen, "each");
                Settings.ToolbarScreens = "lung tung"; Eq("each", Settings.ToolbarScreens, "giá trị lạ: mặc định each");
                Settings.InkChoice = "white"; Settings.Tool = "hl";
                var a = ToolState.FromSettings();
                Eq("white", a.Ink, "bảng mới: màu đã lưu"); Eq("hl", a.Tool, "bảng mới: công cụ đã lưu");
                var b = a.Copy();
                b.Ink = "blue"; b.Tool = "shape"; b.WriteTool = "shape";
                b.SaveAsDefault();
                Eq("blue", Settings.InkChoice, "đổi trên bảng: lưu làm mặc định");
                Eq("shape", Settings.Tool, "công cụ lưu");
                Eq("white", a.Ink, "bảng kia không đổi");
                var before = ToolState.FromSettings();
                Settings.Pointer = "laser";   // from Cài đặt
                var target = a.Copy();
                Check(ToolState.Carry(before, ToolState.FromSettings(), target), "có thay đổi");
                Eq("laser", target.Pointer, "đổi từ ngoài vào bảng được chỉ");
                Eq("white", target.Ink, "chỉ thứ đã đổi");
                Check(!ToolState.Carry(before, before, target), "không đổi gì");
            }
            finally { Settings.Dir = null; Settings.Load(); }
        });
        Run("Win32.Screens: không rỗng, màn chính đứng đầu, toạ độ thật", () =>
        {
            var list = Win32.Screens();
            Check(list.Count >= 1, "ít nhất một màn");
            Check(list.All(s => s.Bounds.Width > 0 && s.Bounds.Height > 0 && s.Scale > 0), "khung và DPI hợp lệ");
            Check(list[0].Bounds.Contains(0, 0), "màn chính đầu tiên");
            var found = Win32.ScreensFound();
            Eq(list.Count, found.Count, "ScreensFound cùng số màn (YC-043)");
            Check(found.All(s => s.Device != null && s.Device.Length > 0 && s.Device.Length < 32 && s.Device.StartsWith(@"\\.\")), "mỗi màn có tên (MONITORINFOEX): " + string.Join(" ", found.Select(s => s.Device)));
            Check(BoardSet.Order(list.AsEnumerable().Reverse()).Select(s => BarPlace.Key(s.Bounds)).SequenceEqual(list.Select(s => BarPlace.Key(s.Bounds))), "thứ tự ổn định");
        });
        Run("MonitorBoard có lớp kính thật: phủ màn, giữ trang khi đổi màn, chạm báo kèm bảng", () =>
        {
            var b = new MonitorBoard(new ScreenLayer(), new ToolState { Tool = "draw" });
            Check(b.Layer != null && b.Stage == b.Layer.Stage, "Stage của lớp");
            b.Cover(scrRight);
            Check(b.Monitor.SameAs(scrRight.Bounds) && b.Stage.W == 1280 && b.Stage.H == 800, "phủ màn 2");
            Check(b.ToLayer(new POINT(1930, 10)) == new PointF(10, 10), "toạ độ lớp theo màn");
            Check(b.Owns(1920, 0) && !b.Owns(1919, 0), "mép trái thuộc bảng");
            b.Stage.SetBoard("green");
            b.Stage.AddStamp("diem10", new PointF(100, 100));
            b.Cover(scrMain);
            Eq(1, b.Stage.Current.Marks.Count, "đổi màn: trang bảng còn");
        });

        Console.WriteLine("\nMỗi màn hình một thanh công cụ (YC-040)");
        // two made-up monitors, each with its own board («each», the main one first)
        Func<BoardSet> twoBoards = () =>
        {
            var set = new BoardSet(() => MonitorBoard.Bare(new ToolState { Tool = "pointer", WriteTool = "draw" }));
            set.Arrange(new[] { scrMain, scrRight }, true, scrMain);
            return set;
        };
        // what the app does with a press on the bar of board b (TeacherApp.Do), as far as the board itself goes
        Action<MonitorBoard, string> pressOn = (b, id) =>
        {
            int colon = id.IndexOf(':');
            string kind = colon < 0 ? id : id.Substring(0, colon), arg = colon < 0 ? "" : id.Substring(colon + 1);
            string tool = BarPress.ToolFor(kind, arg, b.Tools, b.Stage.Book.OnBoard);
            BarPress.Choose(kind, arg, b.Tools);
            if (tool != null) { if (BarPress.WritingTools.Contains(tool)) b.Tools.WriteTool = tool; b.Tools.Tool = tool; }
            if (kind == "board") b.Stage.SetBoard(BarPress.BoardAfter(b, arg, "green"));
            BarPress.OnPages(b, id);
        };
        // each board gets its own toolbar, wired as TeacherApp.GiveBar does
        Func<MonitorBoard, Toolbar> barOf = b =>
        {
            var shared = new BarState { Stamps = Settings.Stamps };
            b.Bar = new Toolbar { MainButtons = () => BarLayout.Bar(BarLayout.Of(b, shared)), Pressed = id => pressOn(b, id) };
            return b.Bar;
        };
        Run("Bấm trên thanh 1 chỉ đổi bảng 1: «Viết», «Xoá hết», «Hoàn tác»; «Bảng» trên thanh 2 chỉ mở bảng 2", () =>
        {
            var set = twoBoards();
            MonitorBoard b1 = set.At(10, 10), b2 = set.At(2000, 10);
            Check(b1 != b2, "hai bảng");
            Toolbar bar1 = barOf(b1), bar2 = barOf(b2);
            bar1.Pressed("mode:write");
            Eq("draw", b1.Tools.Tool, "màn 1: Viết lấy lại Vẽ tay");
            Eq("pointer", b2.Tools.Tool, "màn 2 không đổi");
            bar2.Pressed("board");
            Check(b2.Stage.Book.OnBoard && !b1.Stage.Book.OnBoard, "Bảng chỉ mở ở màn 2");
            b1.Stage.AddStamp("diem10", new PointF(100, 100));
            b2.Stage.AddStamp("diem10", new PointF(100, 100));
            bar1.Pressed("clear");
            Check(!b1.Stage.HasInk && b2.Stage.HasInk, "Xoá hết chỉ màn 1");
            bar1.Pressed("undo");
            Check(b1.Stage.HasInk, "Hoàn tác màn 1 lấy lại");
            Eq(1, b2.Stage.Current.Marks.Count, "màn 2 giữ nguyên");
            bar2.Pressed("color:yellow");
            Eq("yellow", b2.Tools.Ink, "màu màn 2"); Eq("red", b1.Tools.Ink, "màu màn 1 giữ");
            Eq("draw", b2.Tools.Tool, "chọn màu ở Chỉ: cầm bút viết");
        });
        Run("BarPress.ToolFor: Viết lấy công cụ viết của bảng đó (không Ảnh ngoài bảng); bút đang cầm → Chuột; tay lần nữa; màu ở Chuột", () =>
        {
            var t = new ToolState { Tool = "pointer", WriteTool = "image" };
            Eq("type", BarPress.ToolFor("mode", "write", t, false), "Ảnh ngoài bảng → Gõ chữ");
            Eq("image", BarPress.ToolFor("mode", "write", t, true), "trên bảng: Ảnh");
            Eq("mouse", BarPress.ToolFor("mode", "mouse", t, true), "Chuột");
            Eq("stamp", BarPress.ToolFor("mode", "grade", t, true), "Chấm bài");
            t.Tool = "hl";
            Eq("mouse", BarPress.ToolFor("tool", "hl", t, true), "bút đang cầm: đặt xuống");
            Eq("draw", BarPress.ToolFor("tool", "draw", t, true), "bút khác");
            Eq("hl", BarPress.ToolFor("pen", "hl", t, true), "⌄ Vẽ tay: luôn cầm bút đó");
            t.Tool = "pan"; t.ToolBeforePan = "eraser";
            Eq("eraser", BarPress.ToolFor("tool", "pan", t, true), "tay lần nữa: trả công cụ cũ");
            t.Tool = "mouse"; t.WriteTool = "vanish";
            Eq("vanish", BarPress.ToolFor("color", "blue", t, true), "màu ở Chuột: cầm bút viết");
            t.Tool = "draw";
            Check(BarPress.ToolFor("color", "blue", t, true) == null && BarPress.ToolFor("width", "thin", t, true) == null, "màu, độ dày khi đang viết: giữ công cụ");
            Check(BarPress.Choose("width", "thin", t) && t.PenWidth == "thin" && !BarPress.Choose("undo", "", t), "Choose");
        });
        Run("Thanh của màn 2 hiện trạng thái màn 2: số trang, %, Hoàn tác, màu, thu gọn", () =>
        {
            var set = twoBoards();
            MonitorBoard b1 = set.At(10, 10), b2 = set.At(2000, 10);
            b1.Tools.Tool = "draw"; b2.Tools.Tool = "draw";   // «Viết»: the colour button shows
            b2.Tools.Ink = "yellow";
            b2.Stage.SetBoard("green");
            b2.Stage.AddStamp("diem10", new PointF(50, 50));
            b2.Stage.NextPage();
            b2.Stage.AddStamp("diem10", new PointF(50, 50));
            b2.Zoom.In(new PointF(100, 100));
            Func<MonitorBoard, List<ToolButton>> buttons = b => barOf(b).MainButtons();
            var row2 = buttons(b2);
            var row1 = buttons(b1);
            Eq("2 / 2", row2.First(x => x.Id == "page").Label, "trang màn 2");
            Check(!row1.Any(x => x.Id == "page"), "màn 1 không mở bảng: không có số trang");
            Eq("125%", row2.First(x => x.Id == "zoom:reset").Label, "% màn 2");
            Eq("100%", row1.First(x => x.Id == "zoom:reset").Label, "% màn 1");
            Check(!row2.First(x => x.Id == "undo").Off && row1.First(x => x.Id == "undo").Off, "Hoàn tác sáng ở màn 2, tắt ở màn 1");
            string yellow = Catalog.Inks.First(c => c[0] == "yellow")[2], red = Catalog.Inks.First(c => c[0] == "red")[2];
            Eq("color:" + yellow, row2.First(x => x.Id == "color").Icon, "màu màn 2");
            Eq("color:" + red, row1.First(x => x.Id == "color").Icon, "màu màn 1");
            b2.Collapsed = true;
            Check(buttons(b2).Any(x => x.Id == "expand") && !buttons(b1).Any(x => x.Id == "expand"), "thu gọn chỉ thanh màn 2");
        });
        Action<string, Action> withSettings = (name, body) =>
        {
            string folder = Path.Combine(Tmp, name);
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            Directory.CreateDirectory(folder);
            Settings.Dir = folder;
            try { Settings.Load(); body(); }
            finally { Settings.Dir = null; Settings.Load(); }
        };
        string key1 = BarPlace.Key(scrMain.Bounds), key2 = BarPlace.Key(scrRight.Bounds);
        Run("Vị trí thanh theo từng màn: lưu thanh màn 2, tải lại đúng chỗ; màn 1 không bị kéo theo; Đặt lại vị trí xoá hết", () =>
        {
            withSettings("yc040-place", () =>
            {
                double x, y;
                Check(!Settings.BarShiftOn(key2, out x, out y) && x == 0 && y == 0, "chưa lưu");
                Settings.SetBarShiftOn(key2, 0.1, -0.2);
                Settings.Load();
                Check(Settings.BarShiftOn(key2, out x, out y), "đọc lại sau khi tải");
                Near(0.1, x, 1e-9, "x"); Near(-0.2, y, 1e-9, "y");
                Check(!Settings.BarShiftOn(key1, out x, out y), "màn 1 không có");
                // a real bar pinned to a wide monitor 2: bottom centre, then moved by the saved shift
                var wide = new ScreenInfo { Bounds = new RECT(1920, 0, 4480, 1440), Work = new RECT(1920, 0, 4480, 1400), Scale = 1 };
                string keyW = BarPlace.Key(wide.Bounds);
                var tb = new Toolbar { MainButtons = () => BarLayout.Bar(new BarState { InkHex = Catalog.Inks[0][2] }) };
                tb.Pin(wide);
                Check(tb.Pinned && tb.Monitor.Bounds.SameAs(wide.Bounds), "ghim vào màn 2");
                var home = tb.ScreenTray;
                Near(wide.Work.Left + wide.Work.Width / 2.0, home.Left + home.Width / 2.0, 2, "giữa màn 2");
                Settings.SetBarShiftOn(keyW, 0.1, 0);
                tb.ReloadPlace();
                Near(home.Left + 256, tb.ScreenTray.Left, 1, "dời 10 % bề rộng màn 2");
                var again = new Toolbar { MainButtons = () => BarLayout.Bar(new BarState { InkHex = Catalog.Inks[0][2] }) };
                again.Pin(wide);
                Eq(tb.ScreenTray.Left, again.ScreenTray.Left, "thanh mới của màn 2 (lần bật sau) đúng chỗ đã lưu");
                Settings.SetBarShiftOn(keyW, 1, -1);
                tb.ReloadPlace();
                var far = tb.ScreenTray;
                Check(far.Right <= wide.Work.Right && far.Top >= wide.Work.Top && far.Left >= wide.Work.Left, "kẹp trong màn 2: " + far);
                Settings.ResetPlaces();
                Check(!Settings.BarShiftOn(key2, out x, out y) && !Settings.BarShiftOn(keyW, out x, out y), "Đặt lại vị trí: thanh mọi màn về chỗ thường");
            });
        });
        Run("Khoá cũ toolbarScreen/X/Y chuyển vào khoá của màn đó, chỉ một lần; cài đặt cũ không có màn → màn chính", () =>
        {
            withSettings("yc040-move", () =>
            {
                Settings.ToolbarScreen = key2; Settings.ToolbarShiftX = 0.25; Settings.ToolbarShiftY = -0.1;
                Settings.MoveOldBarPlace(key1);
                double x, y;
                Check(Settings.BarShiftOn(key2, out x, out y), "màn 2 nhận chỗ cũ");
                Near(0.25, x, 1e-9, "x"); Near(-0.1, y, 1e-9, "y");
                Check(!Settings.BarShiftOn(key1, out x, out y), "màn chính không");
                Settings.ToolbarShiftX = 0.5;   // the single bar moved again later («one» mode)
                Settings.Load();
                Settings.MoveOldBarPlace(key1);
                Settings.BarShiftOn(key2, out x, out y);
                Near(0.25, x, 1e-9, "chỉ một lần, cả sau khi tải lại");
                Eq("0.5", Settings.ToolbarShiftX.ToString(System.Globalization.CultureInfo.InvariantCulture), "khoá cũ giữ cho chế độ «one»");
            });
            withSettings("yc040-move-old", () =>
            {
                Settings.ToolbarShiftX = -0.3;   // from before monitors were remembered: no toolbarScreen
                Settings.SetBarShiftOn(key2, 0.4, 0);
                Settings.MoveOldBarPlace(key1);
                double x, y;
                Check(Settings.BarShiftOn(key1, out x, out y), "về màn chính"); Near(-0.3, x, 1e-9, "x màn chính");
                Settings.BarShiftOn(key2, out x, out y); Near(0.4, x, 1e-9, "màn đã có chỗ riêng giữ nguyên");
            });
            withSettings("yc040-move-none", () =>
            {
                Settings.MoveOldBarPlace(key1);
                double x, y;
                Check(!Settings.BarShiftOn(key1, out x, out y), "chưa từng kéo: không tạo khoá");
            });
        });
        Run("Kéo thanh: «each» kẹp trong màn của nó, «one» theo màn dưới chuột (BarPlace.DragArea)", () =>
        {
            Check(BarPlace.DragArea(true, scrMain, scrRight).SameAs(scrMain.Work), "each: màn của thanh");
            Check(BarPlace.DragArea(false, scrMain, scrRight).SameAs(scrRight.Work), "one: màn dưới chuột (YC-003)");
            // the drag itself: a position held 4 px inside that area
            var area = BarPlace.DragArea(true, scrMain, scrRight);
            Eq(area.Right - 400 - 4, BarPlace.Clamp(5000, area.Left, area.Right, 0, 400), "không lọt sang màn 2");
        });
        Run("Đứng hình màn 2 (ảnh giả): chỉ chụp màn 2, chỉ Stage 2 đứng; Esc khi chuột ở màn 2 → thoát đứng hình màn 2, ở màn 1 → tắt", () =>
        {
            var set = twoBoards();
            MonitorBoard b1 = set.At(10, 10), b2 = set.At(2000, 10);
            var grabbed = new List<RECT>();
            var keep = ScreenCapture.Grab;
            ScreenCapture.Grab = r => { grabbed.Add(r); return ScreenCapture.Opaque(new Bitmap(r.Width, r.Height), r.Width, r.Height); };
            try
            {
                Check(b2.TakeStill(), "đứng hình màn 2");
                Eq(1, grabbed.Count, "chụp một lần");
                Check(grabbed[0].SameAs(scrRight.Bounds), "chụp đúng màn 2");
                Check(b2.Stage.Book.Frozen != null && b1.Stage.Book.Frozen == null, "chỉ Stage 2 đứng hình");
                Eq("unfreeze", set.At(2000, 10).EscapeStep(false), "Esc ở màn 2: thoát đứng hình");
                Eq("off", set.At(10, 10).EscapeStep(false), "Esc ở màn 1 (không còn gì để lùi): tắt cả");
                Eq("choices", set.At(2000, 10).EscapeStep(true), "hàng lựa chọn mở: đóng trước");
                b1.Stage.SetBoard("green");
                Check(!b1.TakeStill() && grabbed.Count == 1, "bảng đang mở: không chụp");
            }
            finally { ScreenCapture.Grab = keep; }
        });
        Run("Phóng riêng từng màn: màn 1 phóng, màn 2 100 %; Ctrl+lăn ở màn 2 không đổi % màn 1", () =>
        {
            var set = twoBoards();
            MonitorBoard b1 = set.At(10, 10), b2 = set.At(2000, 10);
            b1.Stage.SetBoard("green"); b2.Stage.SetBoard("green");
            for (int i = 0; i < 3; i++) b1.Zoom.In(new PointF(960, 540));
            float z1 = b1.Zoom.Zoom;
            Check(z1 > 1.9f && b2.Zoom.Zoom == 1, "màn 1 ~195 %, màn 2 100 %: " + z1);
            var under = set.At(2500, 300);
            Check(under == b2, "chuột ở màn 2");
            Check(under.Zoom.Wheel(120, under.ToLayer(new POINT(2500, 300))), "Ctrl+lăn ở màn 2 phóng");
            Eq(z1, b1.Zoom.Zoom, "màn 1 giữ %");
            Check(b2.Zoom.Zoomed, "màn 2 phóng");
        });
        Run("Gõ chữ: cỡ chữ theo chiều cao màn (1080 và 2160); khung gõ nằm trong vùng làm việc của màn được chọn", () =>
        {
            var low = MonitorBoard.Bare(null);
            low.Cover(scrMain);
            var tall = MonitorBoard.Bare(null);
            tall.Cover(new ScreenInfo { Bounds = new RECT(1920, 0, 5760, 2160), Work = new RECT(1920, 0, 5760, 2100), Scale = 1.5 });
            Near(2.0, tall.TypingScreenPx / low.TypingScreenPx, 1e-4, "4K gấp đôi");
            Near(Catalog.TextSizeFraction * 1080, low.TypingScreenPx, 1e-3, "1080p");
            var size = new Size(600, 200);
            foreach (var s in new[] { scrMain, scrRight, scrLeft })
            {
                var w = s.Work;
                var at = BarPlace.TypingPanel(w, size, 0.5, 0.5, w.Bottom - 80, w.Bottom - 10, 0, 0, 10, 8);
                Check(at.X >= w.Left && at.X + size.Width <= w.Right && at.Y >= w.Top && at.Y + size.Height <= w.Bottom, "chỗ đã lưu trong màn " + BarPlace.Key(s.Bounds));
                Eq(w.Left + (int)Math.Round(0.5 * w.Width), at.X, "theo tỉ lệ của màn đó");
                var beside = BarPlace.TypingPanel(w, size, -1, -1, w.Bottom - 80, w.Bottom - 10, w.Top, w.Top + 50, 10, 8);
                Eq(w.Bottom - 80 - 200 - 10, beside.Y, "chưa lưu: ngay trên thanh của màn đó");
                Check(beside.X >= w.Left && beside.X + size.Width <= w.Right, "giữa màn đó");
            }
        });
        Run("Khung Lớp học: một khung, theo thanh màn chính; thanh màn 2 thu gọn không kéo theo; kéo sang màn 2 thì tránh thanh màn 2", () =>
        {
            var set = twoBoards();
            MonitorBoard b1 = set.At(10, 10), b2 = set.At(2000, 10);
            Check(set.Main == b1 && set.Main.Monitor.SameAs(scrMain.Bounds), "bảng chính ở màn chính");
            Func<int, int, ScreenInfo> at = (x, y) => BarPlace.Nearest(new[] { scrMain, scrRight }, x, y);
            Check(set.PanelBoard("", at) == null, "chưa kéo khung: theo bảng chính");
            b2.Collapsed = true;
            Check(set.Main == b1 && !b1.Collapsed, "thu gọn thanh màn 2: khung vẫn theo màn chính");
            Check(set.PanelBoard(key2, at) == b2, "khung ở màn 2: tránh thanh màn 2");
            Check(set.PanelBoard("5000,0,6000,800", at) == null, "màn đã tháo: về bảng chính");
            // «one»: the single board, whichever monitor the panel is on
            var lone = new BoardSet(() => MonitorBoard.Bare(null));
            lone.Arrange(new[] { scrRight }, false, scrRight);
            Check(lone.PanelBoard(key1, at) == null && lone.PanelBoard(key2, at) == lone.Main, "«one»: chỉ bảng của thanh");
        });
        Run("Chế độ nhớ riêng từng màn: laptop Chuột, máy chiếu Viết; khoá lạ bỏ qua", () =>
        {
            withSettings("yc040-mode", () =>
            {
                Check(Settings.ScreenTool(key1) == null, "chưa có");
                Settings.SetScreenTool(key1, "mouse");
                Settings.SetScreenTool(key2, "draw");
                Settings.SetScreenTool(key2, "lung tung");
                Settings.Load();
                Eq("mouse", Settings.ScreenTool(key1), "màn 1 Chuột");
                Eq("draw", Settings.ScreenTool(key2), "màn 2 vẫn Vẽ tay (giá trị lạ không ghi)");
                Check(Settings.ScreenTool(BarPlace.Key(scrLeft.Bounds)) == null, "màn khác chưa có");
            });
        });
        Run("Chế độ «one»: một bảng, một thanh như 1.4.0 (thanh không ghim, kéo sang màn dưới chuột)", () =>
        {
            var set = new BoardSet(() => MonitorBoard.Bare(null));
            set.Arrange(new[] { scrMain, scrRight }, false, scrRight);
            Eq(1, set.All.Count, "một bảng");
            Check(!set.Each && set.Main.Monitor.SameAs(scrRight.Bounds), "bảng ở màn của thanh");
            var tb = new Toolbar { MainButtons = () => BarLayout.Bar(new BarState { InkHex = Catalog.Inks[0][2] }) };
            Check(!tb.Pinned, "thanh mới không ghim");
            tb.Pin(scrMain);
            tb.Unpin();
            Check(!tb.Pinned, "bỏ ghim khi về «one»");
        });
        DrawFast();

        Console.WriteLine("\nCắm/tháo màn hình khi đang bật (YC-043)");
        var dMain = new ScreenInfo { Bounds = new RECT(0, 0, 1920, 1080), Work = new RECT(0, 0, 1920, 1040), Scale = 1, Device = @"\\.\DISPLAY1" };
        var dProj = new ScreenInfo { Bounds = new RECT(1920, 0, 3200, 800), Work = new RECT(1920, 0, 3200, 800), Scale = 1, Device = @"\\.\DISPLAY2" };
        // what TeacherApp.LookAtScreens does with a list of monitors found now: nothing when it is the same or empty
        Func<BoardSet, List<ScreenInfo>[], ScreenInfo[], Action<MonitorBoard>, BoardSet.Changes> look = (set, now, found, leaving) =>
        {
            var list = BoardSet.Order(found);
            if (!BoardSet.ScreensChanged(now[0], list)) return null;
            now[0] = list;
            return set.Arrange(list, true, list[0], leaving);
        };
        Func<MonitorBoard, PointF, PointF, int> drawLine = (b, a, z) =>
        {
            b.Stage.BeginStroke(a, false);
            b.Stage.ExtendStroke(z);
            b.Stage.EndAll();
            return b.Stage.Current.Marks.Count;
        };
        Run("BoardSet.ScreensChanged: giống hệt → không; rỗng/chỉ màn cỡ 0 (Win+P đang đổi) → không; thêm/bớt, đổi độ phân giải, vùng làm việc, DPI, tên màn → có", () =>
        {
            var two = new List<ScreenInfo> { dMain, dProj };
            Check(!BoardSet.ScreensChanged(two, new[] { dMain, dProj }), "giống hệt");
            Check(!BoardSet.ScreensChanged(two, new ScreenInfo[0]), "rỗng: bỏ qua lần này");
            Check(!BoardSet.ScreensChanged(two, null), "null: bỏ qua");
            Check(!BoardSet.ScreensChanged(two, new[] { new ScreenInfo() }), "chỉ màn cỡ 0: bỏ qua");
            Check(BoardSet.ScreensChanged(two, new[] { dMain }), "tháo màn 2");
            Check(BoardSet.ScreensChanged(new List<ScreenInfo> { dMain }, two), "cắm màn 2");
            var lowRes = dMain; lowRes.Bounds = new RECT(0, 0, 1280, 720); lowRes.Work = new RECT(0, 0, 1280, 680);
            Check(BoardSet.ScreensChanged(two, new[] { lowRes, dProj }), "đổi độ phân giải");
            var taskbar = dMain; taskbar.Work = new RECT(0, 40, 1920, 1080);
            Check(BoardSet.ScreensChanged(two, new[] { taskbar, dProj }), "thanh tác vụ dời chỗ");
            var dpi = dProj; dpi.Scale = 1.5;
            Check(BoardSet.ScreensChanged(two, new[] { dMain, dpi }), "đổi DPI");
            var other = dProj; other.Device = @"\\.\DISPLAY3";
            Check(BoardSet.ScreensChanged(two, new[] { dMain, other }), "máy chiếu khác cắm đúng chỗ cũ");
            Check(BoardSet.ScreensChanged(null, two), "chưa có danh sách");
        });
        Run("Cắm máy chiếu khi đang bật: màn mới có bảng mới; tháo ra: bảng ẩn nhưng giữ; cắm lại: cùng Stage, nét còn; danh sách rỗng không đổi gì", () =>
        {
            var set = new BoardSet(bareBoards("draw"));
            var now = new[] { new List<ScreenInfo>() };
            look(set, now, new[] { dMain }, null);
            var b1 = set.Main;
            Eq(1, set.All.Count, "lúc bật: một màn, một bảng");
            Eq(1, drawLine(b1, new PointF(10, 10), new PointF(200, 200)), "nét màn 1");
            var ch = look(set, now, new[] { dProj, dMain }, null);
            Check(ch != null && ch.Added.Count == 1 && ch.Gone.Count == 0 && ch.Moved.Count == 1, "cắm màn 2: thêm một bảng (đặt lên màn 2)");
            var b2 = ch.Added[0];
            Check(b2 != b1 && set.At(2000, 10) == b2 && set.Main == b1 && !ch.Moved.Contains(b1), "bảng mới ở màn 2; bảng màn 1 không động tới");
            b2.Show();
            b2.Stage.SetBoard("green");
            Eq(1, drawLine(b2, new PointF(10, 10), new PointF(300, 100)), "nét trên trang bảng màn 2");
            var stage2 = b2.Stage;
            Check(look(set, now, new ScreenInfo[0], null) == null && set.All.Count == 2, "danh sách rỗng một khoảnh khắc: không đổi gì");
            Check(look(set, now, new[] { dMain, dProj }, null) == null, "giống hệt: không làm gì");
            ch = look(set, now, new[] { dMain }, null);
            Check(ch.Gone.Contains(b2) && !b2.Visible && set.All.Count == 1 && set.At(2000, 10) == null, "tháo màn 2: bảng 2 ẩn, bỏ khỏi danh sách dùng");
            Check(set.Main == b1 && b1.Stage.Current.Marks.Count == 1, "màn 1 nguyên");
            ch = look(set, now, new[] { dMain, dProj }, null);
            Check(ch.Added.Count == 1 && ch.Added[0] == b2 && b2.Stage == stage2, "cắm lại: đúng bảng cũ, cùng Stage");
            Check(ch.Moved.Count == 0, "cùng chỗ: không phủ lại");
            Eq("green", b2.Stage.Board, "trang bảng còn mở");
            Eq(1, b2.Stage.Current.Marks.Count, "nét còn");
        });
        Run("Màn cắm lại ở chỗ khác hay độ phân giải khác (cùng tên màn) → lấy lại bảng của nó; máy chiếu khác cắm đúng chỗ cũ → bảng ở chỗ đó", () =>
        {
            var set = new BoardSet(bareBoards("draw"));
            var now = new[] { new List<ScreenInfo>() };
            look(set, now, new[] { dMain, dProj }, null);
            var b2 = set.At(2000, 10);
            b2.Stage.SetBoard("green");
            drawLine(b2, new PointF(10, 10), new PointF(100, 100));
            look(set, now, new[] { dMain }, null);
            var leftSide = dProj; leftSide.Bounds = new RECT(-1280, 0, 0, 1024); leftSide.Work = leftSide.Bounds;
            var ch = look(set, now, new[] { dMain, leftSide }, null);
            Check(ch.Added.Contains(b2) && ch.Moved.Contains(b2) && set.At(-10, 10) == b2, "cùng tên màn, đặt bên trái, 1280×1024: bảng 2 cũ");
            Eq(1, b2.Stage.Current.Marks.Count, "nét còn");
            look(set, now, new[] { dMain }, null);
            var other = leftSide; other.Device = @"\\.\DISPLAY3";
            ch = look(set, now, new[] { dMain, other }, null);
            Check(ch.Added.Count == 1 && ch.Added[0] == b2, "máy chiếu khác đúng chỗ cũ của bảng 2: bảng 2");
        });
        Run("Đổi độ phân giải / xoay cùng màn: cùng bảng, phủ lại (Cover), trang và nét còn; không có tên màn: theo góc trên-trái", () =>
        {
            var set = new BoardSet(bareBoards("draw"));
            var now = new[] { new List<ScreenInfo>() };
            look(set, now, new[] { dMain, dProj }, null);
            MonitorBoard b1 = set.Main, b2 = set.At(2000, 10);
            b1.Stage.SetBoard("green");
            drawLine(b1, new PointF(10, 10), new PointF(300, 300));
            var left = new List<MonitorBoard>();
            var low = dMain; low.Bounds = new RECT(0, 0, 1280, 720); low.Work = new RECT(0, 0, 1280, 680);
            var ch = look(set, now, new[] { low, dProj }, b => left.Add(b));
            Check(ch.Added.Count == 0 && ch.Gone.Count == 0 && ch.Moved.Count == 1 && ch.Moved[0] == b1, "chỉ bảng 1 phủ lại");
            Check(left.Contains(b1) && !left.Contains(b2), "báo rời màn cũ (kết thúc nét, thoát đứng hình) cho bảng 1");
            Check(b1.Monitor.SameAs(low.Bounds) && set.Main == b1 && set.At(2000, 10) == b2, "bảng 1 phủ 1280×720, vẫn là bảng chính");
            Eq("green", b1.Stage.Board, "trang bảng còn");
            Eq(1, b1.Stage.Current.Marks.Count, "nét còn");
            var turned = dProj; turned.Bounds = new RECT(1280, 0, 2080, 1280); turned.Work = turned.Bounds;
            ch = look(set, now, new[] { low, turned }, null);
            Check(ch.Moved.Count == 1 && ch.Moved[0] == b2 && ch.Added.Count == 0, "màn 2 xoay và dời: cùng bảng 2");

            var plain = new BoardSet(bareBoards("draw"));
            var pnow = new[] { new List<ScreenInfo>() };
            look(plain, pnow, new[] { scrMain }, null);
            var p1 = plain.Main;
            p1.Stage.SetBoard("green");
            drawLine(p1, new PointF(10, 10), new PointF(50, 50));
            var smaller = scrMain; smaller.Bounds = new RECT(0, 0, 1366, 768);
            ch = look(plain, pnow, new[] { smaller }, null);
            Check(ch.Moved.Count == 1 && ch.Moved[0] == p1 && ch.Added.Count == 0, "không tên màn, cùng góc (0, 0): cùng bảng");
            Eq(1, p1.Stage.Current.Marks.Count, "nét còn");
        });
        Run("Win+P: Mở rộng → Nhân bản → Mở rộng; Chỉ màn hình thứ hai → Mở rộng: mỗi màn lấy lại bảng của nó", () =>
        {
            var set = new BoardSet(bareBoards("draw"));
            var now = new[] { new List<ScreenInfo>() };
            look(set, now, new[] { dMain, dProj }, null);
            MonitorBoard b1 = set.Main, b2 = set.At(2000, 10);
            b1.Stage.SetBoard("green"); b2.Stage.SetBoard("white");   // ink on the live screen goes with a new resolution (YC-005); board pages stay
            drawLine(b1, new PointF(10, 10), new PointF(100, 10));
            drawLine(b2, new PointF(10, 10), new PointF(10, 100));
            drawLine(b2, new PointF(20, 10), new PointF(20, 100));
            // Duplicate: Windows names one monitor, often at the projector's resolution
            var clone = dMain; clone.Bounds = new RECT(0, 0, 1024, 768); clone.Work = new RECT(0, 0, 1024, 728);
            var ch = look(set, now, new[] { clone }, null);
            Check(set.All.Count == 1 && set.Main == b1 && ch.Gone.Contains(b2) && ch.Moved.Contains(b1), "Nhân bản: một bảng (màn 1, phủ lại), bảng 2 giữ");
            ch = look(set, now, new[] { dMain, dProj }, null);
            Check(set.Main == b1 && set.At(2000, 10) == b2 && ch.Added.Contains(b2), "Mở rộng lại: bảng 1 ở màn 1, bảng 2 ở màn 2");
            Eq(1, b1.Stage.Current.Marks.Count, "nét màn 1 còn");
            Eq(2, b2.Stage.Current.Marks.Count, "nét màn 2 còn");
            // Second screen only: the projector alone becomes the main monitor, at (0, 0) and the laptop's size
            var only2 = dProj; only2.Bounds = new RECT(0, 0, 1920, 1080); only2.Work = only2.Bounds;
            ch = look(set, now, new[] { only2 }, null);
            Check(set.All.Count == 1 && set.Main == b2 && ch.Gone.Contains(b1), "Chỉ màn hình thứ hai: bảng 2 (theo tên màn), không phải bảng 1 cùng toạ độ");
            ch = look(set, now, new[] { dMain, dProj }, null);
            Check(set.Main == b1 && set.At(2000, 10) == b2, "Mở rộng lại: đúng chỗ");
            Eq(1, b1.Stage.Current.Marks.Count, "nét màn 1 còn");
            Eq(2, b2.Stage.Current.Marks.Count, "nét màn 2 còn");
        });
        Run("Tháo màn khi đang giữ chuột vẽ ở đó: nét kết thúc, LeftHeld hết, nhả chuột sau không lỗi; nhấn màn kia bình thường", () =>
        {
            var set = new BoardSet(bareBoards("draw"));
            var now = new[] { new List<ScreenInfo>() };
            look(set, now, new[] { dMain, dProj }, null);
            var b2 = set.At(2000, 10);
            Check(pressAt(set, 2000, 100) == b2, "nhấn ở màn 2");
            moveTo(set, 2100, 200);
            Check(b2.Stage.IsDrawing && b2.LeftHeld && set.Held == b2, "đang vẽ ở màn 2");
            var left = new List<MonitorBoard>();
            look(set, now, new[] { dMain }, b => left.Add(b));
            Check(left.Contains(b2), "báo rời màn");
            Check(!b2.LeftHeld && set.Held == null && !b2.Stage.IsDrawing, "không kẹt: hết giữ, hết vẽ");
            Eq(1, b2.Stage.Current.Marks.Count, "nét đã vẽ được giữ lại");
            Check(releaseLeft(set) == null, "nhả chuột sau đó: không bảng nào");
            moveTo(set, 2200, 300);
            Eq(1, b2.Stage.Current.Marks.Count, "rê tiếp không vẽ thêm");
            Check(pressAt(set, 300, 300) == set.Main, "nhấn màn 1");
            moveTo(set, 400, 400);
            Check(releaseLeft(set) == set.Main && set.Main.Stage.Current.Marks.Count == 1, "vẽ ở màn 1 bình thường");
        });
        Run("Tháo màn đang đứng hình: thoát đứng hình, ảnh chụp được giải phóng; cắm lại: màn sống, không đứng", () =>
        {
            var set = new BoardSet(bareBoards("pointer"));
            var now = new[] { new List<ScreenInfo>() };
            look(set, now, new[] { dMain, dProj }, null);
            var b2 = set.At(2000, 10);
            var keep = ScreenCapture.Grab;
            ScreenCapture.Grab = r => ScreenCapture.Opaque(new Bitmap(r.Width, r.Height), r.Width, r.Height);
            try
            {
                Check(b2.TakeStill(), "đứng hình màn 2");
                var shot = b2.Stage.Book.Frozen.Backdrop;
                // TeacherApp.LeaveMonitor → ExitFreeze → Stage.Unfreeze
                look(set, now, new[] { dMain }, b => b.Stage.Unfreeze());
                Check(b2.Stage.Book.Frozen == null, "hết đứng hình");
                bool freed;
                try { var w = shot.Width; freed = w < 0; } catch (ArgumentException) { freed = true; }
                Check(freed, "ảnh chụp đã giải phóng");
                look(set, now, new[] { dMain, dProj }, b => b.Stage.Unfreeze());
                Check(set.At(2000, 10) == b2 && b2.Stage.Book.Frozen == null, "cắm lại: bảng 2, màn sống");
            }
            finally { ScreenCapture.Grab = keep; }
        });
        Run("Chế độ «one» không đổi: một bảng theo thanh, màn có tên cũng vậy", () =>
        {
            var set = new BoardSet(bareBoards("draw"));
            var first = set.Main;
            set.Arrange(new[] { dMain, dProj }, false, dProj);
            Check(set.All.Count == 1 && set.Main == first && first.Monitor.SameAs(dProj.Bounds), "một bảng, ở màn của thanh");
            set.Arrange(new[] { dMain }, false, dMain);
            Check(set.All.Count == 1 && set.Main == first && first.Monitor.SameAs(dMain.Bounds), "màn của thanh mất: cùng bảng về màn chính");
        });
        Console.WriteLine("\nCài đặt «Thanh công cụ»: mỗi màn hình một thanh / chỉ một màn hình (YC-041)");
        Run("Nâng cao: hàng «Thanh công cụ» ngay sau «Luôn hiện thanh công cụ», hai lựa chọn each/one, một dòng giải thích; Đặt lại vị trí gồm khoá theo màn", () =>
        {
            var ids = SettingsPages.AdvancedRows.Select(r => r[0]).ToList();
            Eq(ids.IndexOf("toolbarAlways") + 1, ids.IndexOf("toolbarScreens"), "ngay sau toolbarAlways");
            Eq("reset", ids.Last(), "Đặt lại toàn bộ vẫn cuối");
            Eq("Nhiều màn hình", SettingsPages.Title("toolbarScreens"), "tiêu đề");
            Eq("toolbarScreens", SettingsPages.AdvancedRows.First(r => r[0] == "toolbarScreens")[2], "khoá ini");
            Eq("each|one", string.Join("|", SettingsPages.ScreensChoices.Select(c => c[0])), "giá trị");
            Eq("Mỗi màn hình một thanh|Chỉ một màn hình", string.Join("|", SettingsPages.ScreensChoices.Select(c => c[1])), "nhãn đã duyệt");
            string help = SettingsPages.Help("toolbarScreens");
            Check(help != null && help.IndexOf('\n') < 0 && help.Count(ch => ch == '.') <= 1, "một dòng giải thích: " + help);
            Check(SettingsPages.AdvancedRows.First(r => r[0] == "places")[2].Split(' ').Contains("toolbar.*"), "Đặt lại vị trí liệt kê khoá toolbar.<màn>");
        });
        Run("toolbarScreens: mặc định each, lạ → each, Đặt lại toàn bộ → each; Đặt lại vị trí xoá mọi toolbar.<màn> mà giữ chế độ", () =>
        {
            withSettings("yc041-mac-dinh", () =>
            {
                Eq("each", Settings.ToolbarScreens, "máy mới");
                Settings.ToolbarScreens = "one"; Eq("one", Settings.ToolbarScreens, "chọn Chỉ một màn hình");
                Settings.ToolbarScreens = "hai"; Eq("each", Settings.ToolbarScreens, "giá trị lạ");
                Settings.ToolbarScreens = "one";
                Settings.SetBarShiftOn(key1, 0.2, -0.1); Settings.SetBarShiftOn(key2, -0.3, 0);
                Settings.ToolbarShiftX = 0.4; Settings.ToolbarScreen = key2;
                Settings.ResetPlaces();
                double x, y;
                Check(!Settings.BarShiftOn(key1, out x, out y) && !Settings.BarShiftOn(key2, out x, out y), "thanh mọi màn về chỗ thường");
                Near(0, Settings.ToolbarShiftX, 1e-9, "thanh một màn về chỗ thường"); Eq("", Settings.ToolbarScreen, "màn của thanh một màn");
                Eq("one", Settings.ToolbarScreens, "Đặt lại vị trí không đổi chế độ");
                Settings.ResetAll();
                Eq("each", Settings.ToolbarScreens, "Đặt lại toàn bộ: mỗi màn hình một thanh");
            });
        });
        Run("Cài đặt › Nâng cao ở 1366 và 1024 px: hàng «Thanh công cụ» một dòng; bấm «Chỉ một màn hình» lưu one, bấm lại lưu each", () => inSettingsWindow("yc041-hang", (win, type, body) =>
        {
            var hidden = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            float k = (float)type.GetField("k", hidden).GetValue(win);
            foreach (int w in new[] { 1366, 1024 })
            {
                type.GetMethod("FitScreen", hidden).Invoke(win, new object[] { new Rectangle(0, 0, (int)Math.Round(w * k), (int)Math.Round(728 * k)) });
                type.GetMethod("ShowPage").Invoke(win, new object[] { SettingsPages.Advanced });
                var card = body.Controls[0].Controls.Cast<System.Windows.Forms.Control>().First(c => c.GetType().Name == "SettingsCard");
                var lines = (List<string>)card.GetType().GetMethod("Rows").Invoke(card, null);
                Check(lines.Contains("Nhiều màn hình | " + SettingsPages.Help("toolbarScreens")), w + " px: có hàng");
                var over = (List<string>)card.GetType().GetMethod("Overflowing").Invoke(card, null);
                Check(over.Count == 0, w + " px: chữ tràn: " + string.Join(" / ", over));
                Func<System.Windows.Forms.Control, IEnumerable<System.Windows.Forms.Control>> all = null;
                all = c => new[] { c }.Concat(c.Controls.Cast<System.Windows.Forms.Control>().SelectMany(x => all(x)));
                var pick = all(card).First(c => c.GetType().Name == "SegmentedPick" && ((string[])c.GetType().GetField("labels", hidden).GetValue(c)).Contains("Chỉ một màn hình"));
                var inCard = card.RectangleToClient(pick.RectangleToScreen(pick.ClientRectangle));
                Check(inCard.Left >= 0 && inCard.Right <= card.Width, w + " px: hai lựa chọn nằm trong khối: " + inCard);
                Eq(0, (int)pick.GetType().GetProperty("Selected").GetValue(pick, null), "đang chọn Mỗi màn hình một thanh");
                pick.GetType().GetMethod("Pick", hidden).Invoke(pick, new object[] { 1 });
                Eq("one", Settings.ToolbarScreens, w + " px: chọn Chỉ một màn hình");
                pick.GetType().GetMethod("Pick", hidden).Invoke(pick, new object[] { 0 });
                Eq("each", Settings.ToolbarScreens, w + " px: chọn lại Mỗi màn hình một thanh");
            }
        }));
        Run("Gợi ý một lần «Mỗi màn hình có thanh riêng»: 1 màn → không; ≥ 2 màn lần đầu → trên thanh màn không chính; đã gợi ý → không lặp; chế độ one → không", () =>
        {
            var one = new BoardSet(bareBoards("pointer"));
            one.Arrange(new[] { scrMain }, true, scrMain);
            Eq(null, BoardSet.ScreensHintBoard(one.All, one.Main, one.Each, 0), "một màn");
            var set = new BoardSet(bareBoards("pointer"));
            set.Arrange(new[] { scrRight, scrMain }, true, scrMain);
            var tip = BoardSet.ScreensHintBoard(set.All, set.Main, set.Each, 0);
            Check(tip != null && tip != set.Main && tip.Monitor.SameAs(scrRight.Bounds), "hai màn: thanh màn phụ");
            Eq(null, BoardSet.ScreensHintBoard(set.All, set.Main, set.Each, 1), "đã gợi ý");
            set.Arrange(new[] { scrRight, scrMain }, false, scrMain);
            Eq(null, BoardSet.ScreensHintBoard(set.All, set.Main, set.Each, 0), "Chỉ một màn hình");
            withSettings("yc041-goi-y", () =>
            {
                Eq(0, Settings.HintSeen("screens"), "máy mới / bản cũ: chưa gợi ý");
                Settings.MarkHint("screens");
                Settings.Load();
                Eq(1, Settings.HintSeen("screens"), "ghi vào caidat.ini: lần bật sau không lặp");
            });
            Eq("Mỗi màn hình có thanh riêng · Cài đặt › Nâng cao để đổi", string.Join(" · ", BoardSet.ScreensTip.Select(p => p[0] + " " + p[1])), "chữ gợi ý");
        });
        Run("Đổi each → one khi đang bật: còn đúng một bảng (bảng đầu, ở màn của thanh), bảng kia cất đi giữ trang; one → each: bảng cũ quay lại", () =>
        {
            var set = new BoardSet(bareBoards("draw"));
            set.Arrange(new[] { scrMain, scrRight }, true, scrMain);
            var first = set.First;
            var other = set.All.First(b => b != first);
            Check(first.Monitor.SameAs(scrMain.Bounds) && other.Monitor.SameAs(scrRight.Bounds), "hai màn, hai bảng");
            other.Stage.SetBoard("green");
            other.Stage.AddStamp("diem10", new PointF(100, 100));
            // what ScreensModeChanged does: the single bar stays on the first board's monitor
            var ch = set.Arrange(new[] { scrMain, scrRight }, false, first.Screen);
            Eq(1, set.All.Count, "một bảng");
            Check(set.Main == first && first.Monitor.SameAs(scrMain.Bounds), "bảng đầu, không dời màn");
            Check(ch.Gone.Contains(other) && !other.Visible && ch.Moved.Count == 0, "bảng màn 2 cất đi (thanh của nó ẩn theo Gone)");
            Check(set.Made.Contains(other), "còn giữ bảng màn 2");
            ch = set.Arrange(new[] { scrMain, scrRight }, true, scrMain);
            Eq(2, set.All.Count, "lại hai bảng");
            Check(ch.Added.Contains(other) && set.At(2000, 10) == other, "màn 2 lấy lại bảng của nó");
            Eq(1, other.Stage.Current.Marks.Count, "trang bảng màn 2 còn dấu");
            // the first board was on the projector: «one» keeps it there (no move, no ink lost)
            var set2 = new BoardSet(bareBoards("draw"));
            set2.Arrange(new[] { scrRight }, true, scrRight);
            set2.Arrange(new[] { scrMain, scrRight }, true, scrMain);
            Check(set2.First.Monitor.SameAs(scrRight.Bounds), "bảng đầu ở máy chiếu");
            ch = set2.Arrange(new[] { scrMain, scrRight }, false, set2.First.Screen);
            Check(set2.All.Count == 1 && set2.Main == set2.First && ch.Moved.Count == 0 && set2.First.Monitor.SameAs(scrRight.Bounds), "Chỉ một: ở lại máy chiếu");
        });
        Run("Hướng dẫn › Bắt đầu: mục «Nhiều màn hình» tả mỗi màn một thanh, không còn «Màn hình không có thanh dùng chuột bình thường»", () =>
        {
            var guide = typeof(ClassBook).Assembly.GetType("PhanTrang.GuideWindow", true);
            var blocks = ((System.Collections.IEnumerable)guide.GetMethod("Content", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { "start" })).Cast<object>().ToList();
            Func<object, string, string> field = (o, n) => (string)o.GetType().GetField(n).GetValue(o);
            string text = string.Join("\n", blocks.Select(b => field(b, "Text") + " " + field(b, "Desc")));
            Check(text.Contains("Nhiều màn hình") && text.Contains("Mỗi màn hình có một thanh"), "có mục mới");
            Check(text.Contains("Cài đặt › Nâng cao › Nhiều màn hình") && text.Contains("Chuột trên thanh của laptop"), "chỉ chỗ đổi và Chuột ở laptop");
            Check(!text.Contains("Màn hình không có thanh dùng chuột bình thường") && !text.Contains("Hai màn hình"), "bỏ chữ cũ");
        });
        PanFast();
        Smooth();
        PaceTests();
        MemoryTests();
        try { Directory.Delete(Tmp, true); } catch { }
        Console.WriteLine("\n" + pass + " đạt, " + fail + " lỗi");
        foreach (var f in failures) Console.WriteLine("  - " + f);
        return fail == 0 ? 0 : 1;
    }

    // ---------------- YC-046 / YC-050 / YC-049: every mouse point, a calm frame rate, memory given back ----------------

    static void Smooth()
    {
        Console.WriteLine("\nViết nhanh không gãy nét (YC-046)");
        var screen = new ScreenInfo { Bounds = new RECT(0, 0, 1920, 1080), Work = new RECT(0, 0, 1920, 1040), Scale = 1 };
        var right = new ScreenInfo { Bounds = new RECT(1920, 0, 3200, 800), Work = new RECT(1920, 0, 3200, 800), Scale = 1 };
        Func<double, POINT> circle = a => new POINT((int)Math.Round(960 + 200 * Math.Cos(a)), (int)Math.Round(540 + 200 * Math.Sin(a)));
        // the app's own steps (TeacherApp.Pressed, then Frame / Released → FollowMoves) on boards without windows
        Func<BoardSet, POINT, MonitorBoard> press = (set, p) =>
        {
            var b = set.At(p.X, p.Y);
            var sc = b.ToLayer(p);
            set.BeginPress(b, sc);
            b.PressTool(sc);
            return b;
        };
        var buf = new POINT[MoveQueue.Size];
        Func<BoardSet, ClickGate, int, MonitorBoard> frame = (set, gate, id) =>
        {
            int n = gate.Moves.Take(id, buf);
            return set.FollowMoves(buf, n, (x, y) => screen.Bounds.Contains(x, y) || right.Bounds.Contains(x, y), (b, q, newest) => b.DragTo(b.ToLayer(q), false, null));
        };

        Run("YC-046 100 điểm vòng tròn trong một khung → nét có ≥ 95 điểm, cách vòng tròn ≤ 1 px", () =>
        {
            var seen = new List<GateEvent>();
            var gate = new ClickGate { Capturing = true, CaptureArea = screen.Bounds, BypassProbe = () => false, Report = e => seen.Add(e) };
            var set = new BoardSet(() => MonitorBoard.Bare(new ToolState { Tool = "draw" }));
            set.Arrange(new[] { screen }, true, screen);
            var start = circle(0);
            Check(gate.Decide(Win32.Wm.LButtonDown, false, start), "nhấn giữ lại");
            int id = seen.Last().Press;
            var b = press(set, start);
            for (int i = 1; i <= 100; i++) gate.Decide(Win32.Wm.MouseMove, false, circle(i * 2 * Math.PI / 100));
            Check(frame(set, gate, id) == null, "nét không bị cắt");
            var pen = b.Stage.Current.Marks.OfType<PenMark>().Single();
            Check(pen.Pts.Count >= 95, "nét có " + pen.Pts.Count + " điểm (trước YC-046: một điểm mỗi khung)");
            double worst = pen.Pts.Max(q => Math.Abs(Math.Sqrt((q.X - 960) * (q.X - 960) + (q.Y - 540) * (q.Y - 540)) - 200));
            Check(worst <= 1, "xa vòng tròn nhất " + worst.ToString("0.00") + " px");
            gate.Decide(Win32.Wm.LButtonUp, false, start);
            Eq(0, gate.Moves.Take(id, buf), "đã lấy hết");
        });

        Run("YC-046 hàng đợi: tràn thì giữ điểm mới nhất, không ném lỗi; điểm của lần nhấn cũ không vào nét mới", () =>
        {
            var q = new MoveQueue();
            for (int i = 0; i < 300; i++) q.Put(7, new POINT(i, -i));
            int n = q.Take(7, buf);
            Eq(MoveQueue.Size, n, "giữ đủ một vòng");
            Eq(299, buf[n - 1].X, "điểm cuối là điểm mới nhất");
            Eq(-299, buf[n - 1].Y, "toạ độ âm giữ nguyên");
            Eq(300 - MoveQueue.Size, buf[0].X, "bỏ những điểm cũ nhất");
            Eq(300L - MoveQueue.Size, q.Dropped, "đếm điểm bỏ");
            q.Put(7, new POINT(1, 1)); q.Put(8, new POINT(2, 2));
            n = q.Take(8, buf);
            Check(n == 1 && buf[0].X == 2, "chỉ điểm của lần nhấn đang giữ");
            q.Put(8, new POINT(3, 3)); q.Skip();
            Eq(0, q.Take(8, buf), "Skip: bỏ điểm đang chờ");
            q.Put(9, new POINT(-32768, 32767));
            n = q.Take(9, buf);
            Check(n == 1 && buf[0].X == -32768 && buf[0].Y == 32767, "biên toạ độ");
        });

        Run("YC-046 cổng chuột: chỉ ghi điểm khi giữ nút trái đã giữ lại (không khi nhấn xuyên, không khi chưa nhấn)", () =>
        {
            var seen = new List<GateEvent>();
            bool alt = false;
            var gate = new ClickGate { Capturing = true, CaptureArea = screen.Bounds, BypassProbe = () => alt, Report = e => seen.Add(e) };
            gate.Decide(Win32.Wm.MouseMove, false, new POINT(10, 10));
            Eq(0, gate.Moves.Take(seen.Count > 0 ? seen.Last().Press : 0, buf), "chưa nhấn: không ghi");
            alt = true;
            Check(!gate.Decide(Win32.Wm.LButtonDown, false, new POINT(20, 20)), "nhấn xuyên (Alt)");
            gate.Decide(Win32.Wm.MouseMove, false, new POINT(30, 30));
            gate.Decide(Win32.Wm.LButtonUp, false, new POINT(30, 30));
            Eq(0, gate.Moves.Take(seen.Last().Press, buf), "nhấn xuyên: không ghi");
            alt = false;
            gate.Decide(Win32.Wm.RButtonDown, false, new POINT(20, 20));
            gate.Decide(Win32.Wm.MouseMove, false, new POINT(40, 40));
            gate.Decide(Win32.Wm.RButtonUp, false, new POINT(40, 40));
            Eq(0, gate.Moves.Take(seen.Last().Press, buf), "nút phải: không ghi");
            gate.Decide(Win32.Wm.LButtonDown, false, new POINT(50, 50));
            int id = seen.Last().Press;
            gate.Decide(Win32.Wm.MouseMove, false, new POINT(60, 60));
            gate.Decide(Win32.Wm.MouseMove, false, new POINT(2500, 60));   // off the board: still the press's
            gate.Decide(Win32.Wm.LButtonUp, false, new POINT(2500, 60));
            gate.Decide(Win32.Wm.MouseMove, false, new POINT(70, 70));
            Eq(2, gate.Moves.Take(id, buf), "nhấn giữ: hai điểm, kể cả ra ngoài bảng; sau khi buông không ghi");
        });

        Run("YC-046 hai màn: điểm đi vào bảng nơi nhấn; sang màn kia thì nét dừng ở đó; ra ngoài mép màn hình thì men theo mép", () =>
        {
            var seen = new List<GateEvent>();
            var gate = new ClickGate { Capturing = true, BypassProbe = () => false, Report = e => seen.Add(e) };
            var set = new BoardSet(() => MonitorBoard.Bare(new ToolState { Tool = "draw" }));
            set.Arrange(new[] { screen, right }, true, screen);
            gate.CaptureAreas = BoardSet.CapturePlan(set.All);
            var b2 = set.At(2000, 100);
            gate.Decide(Win32.Wm.LButtonDown, false, new POINT(2000, 100));
            int id = seen.Last().Press;
            press(set, new POINT(2000, 100));
            foreach (var p in new[] { new POINT(2050, 120), new POINT(2100, 140), new POINT(2150, 900), new POINT(2200, 160), new POINT(1800, 160), new POINT(1700, 170) })
                gate.Decide(Win32.Wm.MouseMove, false, p);
            var ended = frame(set, gate, id);
            Check(ended == b2, "nét kết thúc khi sang màn 1");
            Check(set.Held == null, "không còn giữ");
            var pen = b2.Stage.Current.Marks.OfType<PenMark>().Single();
            Check(pen.Pts.Any(q => q.Y == 799), "điểm dưới mép màn 2 (ngoài màn hình) men theo mép: " + string.Join(" ", pen.Pts.Select(q => q.X + "," + q.Y)));
            Check(pen.Pts.Last().X == 280, "điểm cuối là điểm trước khi rời màn 2");
            Eq(0, set.At(100, 100).Stage.Current.Marks.Count, "màn 1 không có nét");
        });

        Run("YC-046 64 điểm một khung ≤ 1 ms (lấy hàng đợi + thêm vào nét, 1080p)", () =>
        {
            var gate = new ClickGate { Capturing = true, CaptureArea = screen.Bounds, BypassProbe = () => false, Report = e => { } };
            var set = new BoardSet(() => MonitorBoard.Bare(new ToolState { Tool = "draw" }));
            set.Arrange(new[] { screen }, true, screen);
            var times = new List<double>();
            for (int round = 0; round < 20; round++)
            {
                gate.Decide(Win32.Wm.LButtonDown, false, circle(0));
                var b = press(set, circle(0));
                for (int f = 0; f < 5; f++)
                {
                    for (int i = 0; i < 64; i++) gate.Moves.Put(round + 1, circle((f * 64 + i) * 0.02));
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    frame(set, gate, round + 1);
                    times.Add(sw.Elapsed.TotalMilliseconds);
                }
                gate.Decide(Win32.Wm.LButtonUp, false, circle(0));
                set.Release();
            }
            times.Sort();
            double median = times[times.Count / 2];
            Console.WriteLine("         64 điểm: trung vị " + median.ToString("0.000") + " ms, chậm nhất " + times.Last().ToString("0.000") + " ms");
            Check(median <= 1, "trung vị " + median.ToString("0.000") + " ms");
        });
    }

    /// <summary>
    /// The app's frame loop (TeacherApp.MoveFrame / Frame / the frame timer) on a fake clock, 0.1 ms steps: 'move(t)'
    /// says whether the mouse moves at t, 'busy(t)' whether something moves by itself. Returns the frame times.
    /// </summary>
    static List<double> PaceRun(FramePacer pacer, FineTimer fine, double from, double to, Func<double, bool> move, Func<double, bool> busy)
    {
        var frames = new List<double>();
        double armed = from + FramePacer.BusyMs / 1000.0;
        double lastMove = double.NegativeInfinity;
        Action<double> frame = t =>
        {
            frames.Add(t);
            bool b = t - lastMove < 0.5 || busy(t);
            pacer.Drawn(t, b);
            fine.Want(pacer.WantsFineTimer(t));
            armed = t + pacer.Interval(t, false, double.PositiveInfinity) / 1000.0;
        };
        for (long k = (long)Math.Round(from * 10000); k < (long)Math.Round(to * 10000); k++)
        {
            double t = k / 10000.0;
            if (move(t))
            {
                lastMove = t;
                if (pacer.MoveDue(t)) { frame(t); continue; }
                armed = Math.Min(armed, t + Math.Max(10, pacer.WaitMs(t)) / 1000.0);   // SetTimer waits at least 10 ms
            }
            if (t >= armed - 1e-9) frame(t);
        }
        return frames;
    }

    static void PaceTests()
    {
        Console.WriteLine("\nNhịp khung hình: tối đa 60 khung/giây, ngủ khi rảnh (YC-050)");
        Func<double, bool> never = t => false;
        Run("YC-050 1000 lần rê chuột trong 1 s → ≤ 62 khung; khung cách nhau ≥ 16 ms; điểm cuối vẫn được vẽ", () =>
        {
            var pacer = new FramePacer();
            var fine = new FineTimer { Begin = ms => 0, End = ms => 0 };
            var frames = PaceRun(pacer, fine, 0, 1.2, t => t < 1 && Math.Round(t * 10000) % 10 == 0, never);
            int inSecond = frames.Count(t => t < 1);
            Check(inSecond <= 62 && inSecond >= 50, inSecond + " khung trong giây rê chuột");
            double minGap = Enumerable.Range(1, frames.Count - 1).Where(i => frames[i] < 1).Select(i => frames[i] - frames[i - 1]).Min();
            Check(minGap >= 0.016 - 1e-9, "hai khung gần nhất cách " + (minGap * 1000).ToString("0.0") + " ms");
            Check(frames.Any(t => t >= 0.999 && t <= 0.999 + 0.035), "khung sau lần rê cuối (0,999 s) trong ≤ 35 ms");
        });

        Run("YC-050 rảnh ≥ 2 s: ≤ 5 lần thức/giây; quét cửa sổ ≤ 2 lần/giây (≤ 10 khi đang rê); rê lại → khung ngay", () =>
        {
            var pacer = new FramePacer();
            var fine = new FineTimer { Begin = ms => 0, End = ms => 0 };
            var frames = PaceRun(pacer, fine, 0, 10, t => t < 0.5 && Math.Round(t * 10000) % 10 == 0, never);
            int idle = frames.Count(t => t >= 3 && t < 10);
            Check(idle <= 5 * 7, (idle / 7.0).ToString("0.0") + " lần thức/giây khi rảnh");
            Check(frames.Count(t => t >= 0.6 && t < 2.4) >= 20, "2 s đầu sau khi dừng vẫn thức đủ để làm mịn ảnh phóng (YC-048: 0,15 s)");
            Check(frames.Where(t => t >= 3).Zip(frames.Where(t => t >= 3).Skip(1), (a, b) => b - a).Max() <= 1.0, "rảnh vẫn thức ít nhất mỗi giây (bộ bắt chuột, nút kẹt, kiểm màn YC-043)");
            Eq(FramePacer.ScanIdle, pacer.ScanEvery(9.9), "rảnh: quét cửa sổ mỗi 0,5 s");
            Check(1 / pacer.ScanEvery(9.9) <= 2, "≤ 2 lần/giây");
            pacer.Drawn(10, true);
            Eq(FramePacer.ScanBusy, pacer.ScanEvery(10), "đang rê: mỗi 0,1 s");
            double worst = 0;
            foreach (double back in new[] { 5.0, 5.0371, 5.1033, 5.1999 })   // wherever between two idle ticks
            {
                var pz = new FramePacer();
                var f2 = PaceRun(pz, fine, 0, 6, t => (t < 0.3 && Math.Round(t * 10000) % 10 == 0) || Math.Abs(t - back) < 1e-7, never);
                worst = Math.Max(worst, f2.First(t => t >= back - 1e-9) - back);
            }
            Check(worst <= 0.0165, "rê lại sau khi rảnh: khung đầu sau " + (worst * 1000).ToString("0.0") + " ms (≤ 16 ms)");
        });

        Run("YC-050 timeBeginPeriod(1) chỉ khi bận, trả sau 2 s rảnh; mỗi lần gọi có cặp trả", () =>
        {
            int begun = 0, ended = 0;
            var pacer = new FramePacer();
            var fine = new FineTimer { Begin = ms => { Eq(1u, ms, "1 ms"); begun++; return 0; }, End = ms => { Eq(1u, ms, "1 ms"); ended++; return 0; } };
            PaceRun(pacer, fine, 0, 1, t => t < 0.2 && Math.Round(t * 10000) % 10 == 0, never);
            Check(fine.Held && begun == 1 && ended == 0, "đang bận: giữ một lần");
            PaceRun(pacer, fine, 1, 3, never, never);
            Check(!fine.Held && begun == 1 && ended == 1, "2 s rảnh: đã trả");
            PaceRun(pacer, fine, 3, 4, t => t < 3.1 && Math.Round(t * 10000) % 10 == 0, never);
            Check(fine.Held && begun == 2, "rê lại: giữ lại");
            fine.Want(false); fine.Want(false);
            Eq(begun, ended, "tắt: số lần gọi = số lần trả");
            Eq(fine.Begins, fine.Ends, "đếm trong FineTimer");
            var settle = new FramePacer();
            PaceRun(settle, fine, 0, 6, never, t => t < 4);   // Vẽ tạm fading, a bar sliding: busy without the mouse
            Check(settle.Interval(3.9, false, double.PositiveInfinity) <= FramePacer.SettleMs, "đang mờ dần: vẫn khung dày");
        });

        Run("YC-050 hẹn giờ: thanh ẩn đúng lúc, con trỏ gõ chữ nhấp nháy đều khi rảnh", () =>
        {
            var pacer = new FramePacer();
            pacer.Drawn(0, true);
            Eq(FramePacer.IdleMs, pacer.Interval(10, false, double.PositiveInfinity), "rảnh: 200 ms");
            Eq(FramePacer.SettleMs, pacer.Interval(10, true, double.PositiveInfinity), "đang gõ chữ: 50 ms");
            Eq(40, pacer.Interval(10, false, 10.04), "thanh ẩn sau 40 ms: thức đúng lúc đó");
            Eq(FramePacer.BusyMs, pacer.Interval(10, false, 10.001), "không dày hơn một khung");
        });

        Run("YC-050 cổng chuột: khi bật, rê chuột ở mọi nơi đều đánh thức khung (cả màn Chuột), nhấn ở đó vẫn đi xuống Windows", () =>
        {
            var seen = new List<GateEvent>();
            var gate = new ClickGate { Capturing = true, CaptureArea = new RECT(1920, 0, 3200, 800), BypassProbe = () => false, Report = e => seen.Add(e), ReportAllMoves = true };
            Check(!gate.Decide(Win32.Wm.MouseMove, false, new POINT(500, 400)), "di chuột ngoài bảng không bị giữ");
            Check(!gate.Decide(Win32.Wm.LButtonDown, false, new POINT(500, 400)), "nhấn ngoài bảng đi xuống Windows");
            Check(!gate.Decide(Win32.Wm.LButtonUp, false, new POINT(500, 400)), "buông");
            Eq(1, seen.Count, "chỉ báo di chuột");
            Eq(GateKind.Move, seen[0].Kind, "di chuột");
        });
    }

    static void MemoryTests()
    {
        Console.WriteLine("\nBộ nhớ: trả bộ đệm lớn khi tắt (YC-049)");
        // far off every monitor, so the real windows never show on the screen running the tests
        Func<int, int, RECT> away = (w, h) => new RECT(-30000, -30000, -30000 + w, -30000 + h);
        Action<Stage> line = s => { s.BeginStroke(new PointF(100, 100), false); s.ExtendStroke(new PointF(300, 200)); s.ExtendStroke(new PointF(500, 120)); s.EndAll(); };

        foreach (var size in new[] { new Size(1920, 1080), new Size(3840, 2160) })
        {
            long one = 4L * size.Width * size.Height;
            Run("YC-049 " + size.Height + "p: bật trên bảng ≤ 2 bộ đệm; màn có nét ≤ 2; tắt = 0; bật lại nét và trang còn nguyên", () =>
            {
                var layer = new ScreenLayer();
                try
                {
                    var s = layer.Stage;
                    layer.Cover(away(size.Width, size.Height));
                    Eq(0L, layer.Bytes, "chưa hiện: chưa cấp bộ đệm");
                    layer.Show();
                    layer.Frame(50, 50, 0.01, Clock.Now);
                    Eq(one, layer.Bytes, "màn sống trống: một bộ đệm lớp");
                    line(s);
                    layer.Frame(60, 60, 0.01, Clock.Now);
                    Check(layer.Bytes <= 2 * one, "màn có nét: " + layer.Bytes / 1048576.0 + " MB ≤ 2 bộ đệm");
                    s.SetBoard("green");
                    line(s);
                    layer.Frame(70, 70, 0.01, Clock.Now);
                    Check(layer.Bytes <= 2 * one, "trên bảng: " + layer.Bytes / 1048576.0 + " MB ≤ 2 bộ đệm");
                    int marks = s.Current.Marks.Count;
                    layer.Hide();
                    Eq(0L, layer.Bytes, "tắt (ẩn lớp): 0 byte");
                    Eq(marks, s.Current.Marks.Count, "nét trên trang bảng còn");
                    Eq("green", s.Board, "vẫn ở trang bảng");
                    layer.Show();
                    layer.Frame(80, 80, 0.01, Clock.Now);
                    Check(layer.Bytes > 0 && layer.Bytes <= 2 * one, "bật lại: cấp lại");
                    using (var check = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb))
                    {
                        using (var g = Graphics.FromImage(check)) s.Paint(g, new Rectangle(0, 0, size.Width, size.Height));
                        Check(check.GetPixel(300, 200).A > 0, "nét vẽ lại được sau khi bật lại");
                    }
                    layer.Hide();
                    layer.Cover(away(size.Width / 2, size.Height / 2));
                    Eq(0L, layer.Bytes, "đổi độ phân giải khi đang ẩn: không cấp");
                }
                finally { layer.Hide(); }
            });
        }

        Run("YC-049 rút màn hình: bảng giữ lại không giữ bộ đệm (4 màn 1080p: 4 → 1), trang và nét còn; cắm lại cấp lại", () =>
        {
            var screens = Enumerable.Range(0, 4).Select(i => new ScreenInfo { Bounds = new RECT(-30000 + 1920 * i, -30000, -28080 + 1920 * i, -28920), Work = new RECT(-30000 + 1920 * i, -30000, -28080 + 1920 * i, -28920), Scale = 1 }).ToList();
            var made = new List<MonitorBoard>();
            var set = new BoardSet(() => { var b = new MonitorBoard(new ScreenLayer(), new ToolState { Tool = "draw" }); made.Add(b); return b; });
            try
            {
                set.Arrange(screens, true, screens[0]);
                foreach (var b in set.All) { b.Show(); b.Stage.SetBoard("grid"); line(b.Stage); b.Layer.Frame(10, 10, 0.01, Clock.Now); }
                long all = set.All.Sum(b => b.Layer.Bytes);
                Check(all <= 4 * 2 * 4L * 1920 * 1080, "4 màn trên bảng: " + (all / 1048576) + " MB");
                set.Arrange(screens.Take(1).ToList(), true, screens[0]);
                foreach (var b in set.All) b.Show();
                Eq(1, set.All.Count, "còn một bảng");
                var kept = made.Where(b => !set.All.Contains(b)).ToList();
                Eq(3, kept.Count, "ba bảng giữ lại");
                Check(kept.All(b => b.Layer.Bytes == 0), "bảng của màn đã rút: 0 byte");
                Check(kept.All(b => b.Stage.Board == "grid" && b.Stage.Current.Marks.Count == 1), "trang bảng và nét còn");
                set.Arrange(screens, true, screens[0]);
                foreach (var b in set.All) { b.Show(); b.Layer.Frame(10, 10, 0.01, Clock.Now); }
                Check(set.All.All(b => b.Layer.Bytes > 0 && b.Stage.Current.Marks.Count == 1), "cắm lại: bảng cũ quay về, cấp lại bộ đệm, nét còn");
            }
            finally { foreach (var b in made) b.Hide(); }
        });

        Run("YC-049 khung Lớp học: vẽ lại 30 lần không tạo phông mới; đổi cỡ thì trả phông cũ", () =>
        {
            Settings.Dir = Path.Combine(Tmp, "phong-khung"); Directory.CreateDirectory(Settings.Dir); Settings.Load();
            var classes = new List<ClassInfo>();
            var panel = new ClassPanel { State = () => new PanelState { Classes = classes, CurrentId = null, Open = true, Lit = id => false } };
            var screen = new ScreenInfo { Bounds = new RECT(0, 0, 1920, 1080), Work = new RECT(0, 0, 1920, 1032), Scale = 1 };
            panel.Follow(screen, new Rectangle(240, 950, 1440, 72));
            panel.Rebuild();
            int first = panel.FontsMade;
            Check(first > 0, "lần đầu tạo " + first + " phông");
            for (int i = 0; i < 30; i++) panel.Rebuild();
            Eq(first, panel.FontsMade, "vẽ lại 30 lần: không phông mới");
            var cache = new FontCache();
            var f1 = cache.Get("ui", 14);
            Check(ReferenceEquals(f1, cache.Get("ui", 14)), "cùng cỡ: cùng phông");
            cache.Get("uiBold", 14);
            Eq(2, cache.Count, "hai phông");
            cache.Clear();
            Eq(0, cache.Count, "trả hết");
            bool gone = false;
            try { var x = f1.Height; } catch (ArgumentException) { gone = true; }
            Check(gone, "phông cũ đã giải phóng");
        });
    }

    // ---------------- YC-045 / YC-044: drawing fast, looking exactly the same ----------------

    static int[] Pixels(Bitmap b)
    {
        var data = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        try
        {
            var px = new int[b.Width * b.Height];
            for (int y = 0; y < b.Height; y++) System.Runtime.InteropServices.Marshal.Copy(data.Scan0 + y * data.Stride, px, y * b.Width, b.Width);
            return px;
        }
        finally { b.UnlockBits(data); }
    }

    /// <summary>
    /// Null when the two pictures are the same; tolerated: anti-aliasing noise (each channel off by ≤ 2) on ≤ 0.1 % of
    /// the pixels. Otherwise says how they differ.
    /// </summary>
    static string Unlike(Bitmap want, Bitmap got)
    {
        if (want.Width != got.Width || want.Height != got.Height) return "cỡ khác";
        int[] a = Pixels(want), b = Pixels(got);
        int n = 0, worst = 0, at = -1;
        for (int i = 0; i < a.Length; i++)
        {
            if (a[i] == b[i]) continue;
            n++;
            if (at < 0) at = i;
            for (int s = 0; s < 32; s += 8) worst = Math.Max(worst, Math.Abs(((a[i] >> s) & 255) - ((b[i] >> s) & 255)));
        }
        if (n == 0 || (n * 1000L <= a.Length && worst <= 2)) return null;
        return n + " điểm ảnh khác (" + (100.0 * n / a.Length).ToString("0.000") + " %), lệch tối đa " + worst + ", điểm đầu (" + at % want.Width + ", " + at / want.Width + ")";
    }

    /// <summary>
    /// How the canvas looks drawn the plain way, every time from nothing (as before YC-044): the ground (board paper,
    /// the frozen screen or nothing), then every mark in order through the view.
    /// </summary>
    static Bitmap Reference(Stage s, double now)
    {
        float z = s.PageZoom;
        var pan = z != 1 ? new PointF(s.View.PanX, s.View.PanY) : PointF.Empty;
        var b = s.Book.OnBoard ? Paper.Make(s.Board, s.W, s.H, s.RefH, z, pan) : new Bitmap(s.W, s.H, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(b))
        {
            var f = s.Book.Frozen;
            if (f != null)
            {
                var seen = z != 1 ? s.View.ToPage(new RectangleF(0, 0, s.W, s.H)) : new RectangleF(0, 0, s.W, s.H);
                using (var ia = new ImageAttributes())
                {
                    ia.SetWrapMode(System.Drawing.Drawing2D.WrapMode.TileFlipXY);
                    g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                    g.InterpolationMode = z != 1 ? System.Drawing.Drawing2D.InterpolationMode.Bilinear : System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                    g.PixelOffsetMode = z != 1 ? System.Drawing.Drawing2D.PixelOffsetMode.Half : System.Drawing.Drawing2D.PixelOffsetMode.None;
                    if (z != 1) g.DrawImage(f.Backdrop, new Rectangle(0, 0, s.W, s.H), seen.X, seen.Y, seen.Width, seen.Height, GraphicsUnit.Pixel, ia);
                    else g.DrawImage(f.Backdrop, new Rectangle(0, 0, s.W, s.H), new Rectangle(0, 0, s.W, s.H), GraphicsUnit.Pixel);
                }
            }
            g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceOver;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.Bilinear;
            g.SetClip(new Rectangle(0, 0, s.W, s.H));
            if (z != 1) { g.TranslateTransform(s.View.PanX, s.View.PanY); g.ScaleTransform(z, z); }
            TextMark.Halo = !s.PlainRulings;   // as the stage draws them: no white edge on «Vở ô li» (YC-057)
            try { foreach (var m in s.Current.Marks) m.Draw(g, now); }
            finally { TextMark.Halo = true; }
        }
        return b;
    }

    /// <summary>A canvas painted the way the app does it: only the area each frame says changed.</summary>
    sealed class LiveCanvas : IDisposable
    {
        public readonly Bitmap Bmp;
        readonly Graphics g;
        readonly Stage s;
        public long Area;   // pixels repainted by the last frame
        public LiveCanvas(Stage s) { this.s = s; Bmp = new Bitmap(s.W, s.H, PixelFormat.Format32bppPArgb); g = Graphics.FromImage(Bmp); Step(); }
        public Rectangle Step()
        {
            var r = s.Frame(-1000, -1000, 0.016, Clock.Now);
            Area = (long)r.Width * r.Height;
            if (!r.IsEmpty) s.Paint(g, r);
            return r;
        }
        public void Dispose() { g.Dispose(); Bmp.Dispose(); }
    }

    /// <summary>A sheet with 'n' settled lines scattered over it (seeded, so every run is the same).</summary>
    static void Scatter(Stage s, int n, int seed)
    {
        var rnd = new Random(seed);
        for (int i = 0; i < n; i++)
        {
            var m = new PenMark { Color = i % 3 == 0 ? Color.Gold : Color.Red, Width = s.InkWidth, Highlighter = i % 7 == 3, Start = 0, Done = 0 };
            float x = (float)rnd.NextDouble() * s.W, y = (float)rnd.NextDouble() * s.H;
            for (int k = 0; k < 12; k++) { x += (float)(rnd.NextDouble() - 0.5) * 30 + 4; y += (float)(rnd.NextDouble() - 0.5) * 30; m.Add(new PointF(x, y)); }
            s.Current.Marks.Add(m);
        }
    }

    /// <summary>A stage of w x h with the pointer hidden (its sprite is not what these tests look at).</summary>
    static Stage Canvas(int w, int h, string board)
    {
        var s = new Stage { VanishAfter = 0.05 };
        s.RefH = h;
        s.Resize(w, h);
        if (board != null) s.SetBoard(board);
        s.Look.Hidden = true;
        return s;
    }

    /// <summary>The zig-zag a test line follows: point i of n.</summary>
    static PointF Zig(Stage s, int i, int n)
    {
        return new PointF(s.W * (0.1f + 0.8f * i / n), s.H * (0.5f + 0.3f * (float)Math.Sin(i * 0.45)) + (i % 2) * 9);
    }

    static void DrawFast()
    {
        Console.WriteLine("\nVẽ nhanh (YC-045, YC-044): chỉ vẽ lại phần đổi, hình y hệt");

        Run("YC-045 PenMark.TailBounds: thêm một điểm chỉ đổi điểm ảnh trong khung đuôi (bút thường và bút tô sáng)", () =>
        {
            foreach (bool hl in new[] { false, true })
            {
                var line = new PenMark { Color = Color.Red, Width = 6, Highlighter = hl, Done = 0 };
                var rnd = new Random(11);
                PointF p = new PointF(60, 150);
                Func<Bitmap> draw = () =>
                {
                    var b = new Bitmap(420, 300, PixelFormat.Format32bppPArgb);
                    using (var g = Graphics.FromImage(b))
                    {
                        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                        g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                        line.Draw(g, 0);
                    }
                    return b;
                };
                line.Add(p);
                for (int i = 1; i < 50; i++)
                {
                    var tailBefore = line.TailBounds(2);
                    using (var before = draw())
                    {
                        // sharp turns and uneven steps: where a spline bulges most
                        p = new PointF(p.X + 2 + (float)rnd.NextDouble() * 12, (float)(150 + (rnd.NextDouble() - 0.5) * 200));
                        line.Add(p);
                        var tail = RectangleF.Union(tailBefore, line.TailBounds(3));
                        using (var after = draw())
                        {
                            int[] a = Pixels(before), c = Pixels(after);
                            for (int k = 0; k < a.Length; k++)
                                if (a[k] != c[k] && !tail.Contains(k % 420 + 0.5f, k / 420 + 0.5f))
                                    throw new Exception((hl ? "bút tô sáng" : "bút") + ", điểm " + i + ": điểm ảnh (" + k % 420 + ", " + k / 420 + ") đổi mà nằm ngoài khung đuôi " + tail);
                        }
                    }
                }
                Check(line.TailBounds(3).Width < line.Bounds.Width / 3, "khung đuôi nhỏ hơn hẳn khung cả nét");
            }
        });

        Run("YC-045 nét dài vẽ trong một vùng nhỏ chỉ lấy các đoạn chạm vùng: điểm ảnh trong vùng y hệt vẽ cả nét (100% và phóng 2×, bút và bút tô sáng)", () =>
        {
            var rnd = new Random(23);
            foreach (float zoom in new[] { 1f, 2f })
                foreach (bool hl in new[] { false, true })
                {
                    var pen = new PenMark { Color = Color.Red, Width = 6, Highlighter = hl, Done = 0 };
                    float x = 20, y = 150;
                    for (int i = 0; i < 160; i++) { x += 2.5f + (float)rnd.NextDouble() * 4; y = Math.Max(10, Math.Min(290, y + (float)(rnd.NextDouble() - 0.5) * 60)); pen.Add(new PointF(x % 600, y)); }
                    Action<Graphics> view = g =>
                    {
                        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                        g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                        if (zoom != 1) { g.TranslateTransform(-150, -80); g.ScaleTransform(zoom, zoom); }
                    };
                    using (var all = new Bitmap(640, 320, PixelFormat.Format32bppPArgb))
                    {
                        using (var g = Graphics.FromImage(all)) { view(g); pen.Draw(g, 0); }
                        int[] a = Pixels(all);
                        for (int n = 0; n < 12; n++)
                        {
                            var clip = new Rectangle(rnd.Next(0, 560), rnd.Next(0, 260), rnd.Next(20, 90), rnd.Next(20, 70));
                            using (var cut = new Bitmap(640, 320, PixelFormat.Format32bppPArgb))
                            {
                                using (var g = Graphics.FromImage(cut)) { g.SetClip(clip); view(g); pen.Draw(g, 0); }
                                int[] c = Pixels(cut);
                                for (int yy = clip.Top; yy < clip.Bottom; yy++)
                                    for (int xx = clip.Left; xx < clip.Right; xx++)
                                        if (a[yy * 640 + xx] != c[yy * 640 + xx])
                                            throw new Exception("zoom " + zoom + (hl ? ", bút tô sáng" : "") + ": điểm (" + xx + ", " + yy + ") trong vùng " + clip + " khác");
                            }
                        }
                    }
                }
        });

        Run("YC-045 nét đang vẽ: vẽ lại từng khung chỉ phần đổi = vẽ lại toàn màn (màn trong suốt, bảng xanh, vở ô li phóng 2×)", () =>
        {
            foreach (var board in new[] { null, "green", "oli" })
            {
                var s = Canvas(640, 360, board);
                Scatter(s, 30, 5);
                if (board == "oli") { s.View.ZoomAt(new PointF(320, 180), 2f); s.View.PanBy(-30, 20); }
                using (var live = new LiveCanvas(s))
                {
                    s.BeginStroke(s.ToPage(Zig(s, 0, 50)), board == "oli");
                    for (int i = 1; i <= 50; i++)
                    {
                        s.ExtendStroke(s.ToPage(Zig(s, i, 50)));
                        live.Step();
                        if (i == 25)
                            using (var want = Reference(s, Clock.Now)) { var d = Unlike(want, live.Bmp); if (d != null) throw new Exception((board ?? "màn") + ", giữa nét: " + d); }
                    }
                    s.EndAll();
                    live.Step();
                    using (var want = Reference(s, Clock.Now)) { var d = Unlike(want, live.Bmp); if (d != null) throw new Exception((board ?? "màn") + ", hết nét: " + d); }
                }
            }
        });

        Run("YC-045 vùng vẽ lại mỗi khung khi viết một nét dài ở 1080p ≤ 2 % màn (không tính viên phấn)", () =>
        {
            var s = Canvas(1920, 1080, null);
            using (var live = new LiveCanvas(s))
            {
                s.BeginStroke(Zig(s, 0, 240), false);
                live.Step();
                long most = 0;
                for (int i = 1; i <= 240; i++) { s.ExtendStroke(Zig(s, i, 240)); live.Step(); most = Math.Max(most, live.Area); }
                s.EndAll();
                Check(most <= 1920 * 1080 / 50, "khung lớn nhất " + (100.0 * most / (1920 * 1080)).ToString("0.00") + " % màn");
            }
        });

        Run("YC-045 đo: 1080p, 200 nét sẵn, nét 240 lần rê: khung cuối nét không chậm hơn khung đầu (≤ 2,5 lần)", () =>
        {
            var s = Canvas(1920, 1080, null);
            s.Look.Hidden = false;
            Scatter(s, 200, 7);
            var times = new List<double>();
            using (var live = new LiveCanvas(s))
            using (var g = Graphics.FromImage(live.Bmp))
            {
                s.BeginStroke(Zig(s, 0, 240), false);
                var sw = new System.Diagnostics.Stopwatch();
                for (int i = 1; i <= 240; i++)
                {
                    var p = Zig(s, i, 240);
                    sw.Restart();
                    s.ExtendStroke(p);
                    var r = s.Frame(p.X, p.Y, 0.008, Clock.Now);
                    if (!r.IsEmpty) s.Paint(g, r);
                    times.Add(sw.Elapsed.TotalMilliseconds);
                }
                s.EndAll();
            }
            double first = times.Take(24).Average(), last = times.Skip(216).Average();
            Console.WriteLine("         khung đầu nét " + first.ToString("0.00") + " ms, cuối nét " + last.ToString("0.00") + " ms");
            Check(last <= Math.Max(2.5 * first, first + 2), "cuối nét " + last.ToString("0.00") + " ms, đầu nét " + first.ToString("0.00") + " ms");
        });

        // YC-044: after every kind of change, the canvas painted frame by frame (through the ink picture) is the
        // canvas drawn the plain way from nothing
        Action<Stage, LiveCanvas, string> alike = (s, live, what) =>
        {
            live.Step();
            using (var want = Reference(s, Clock.Now)) { var d = Unlike(want, live.Bmp); if (d != null) throw new Exception(what + ": " + d); }
        };
        Action<Stage, PointF, int, bool> stroke = (s, at, seed, temporary) =>
        {
            var rnd = new Random(seed);
            s.BeginStroke(at, false, temporary);
            for (int k = 1; k <= 14; k++) s.ExtendStroke(new PointF(at.X + k * 9, at.Y + (float)(rnd.NextDouble() - 0.5) * 40));
            s.EndAll();
        };

        foreach (var board in new[] { null, "green", "oli" })
        {
            string where = board == null ? "màn hình" : "bảng " + board;
            Run("YC-044 " + where + ": thêm nét, tem, tẩy, hoàn tác, làm lại, xoá hết — từng khung y hệt vẽ lại từ đầu", () =>
            {
                var s = Canvas(480, 300, board);
                Scatter(s, 40, 3);
                using (var live = new LiveCanvas(s))
                {
                    alike(s, live, "lúc đầu");
                    stroke(s, new PointF(60, 80), 1, false); alike(s, live, "thêm nét");
                    s.AddStamp("totlam", new PointF(240, 150)); live.Step();   // popping: its size follows the clock
                    foreach (var m in s.Current.Marks.OfType<StampMark>()) m.Start = -1000;
                    s.Invalidate(); alike(s, live, "tem đã đứng");
                    var target = s.Current.Marks.OfType<PenMark>().First();
                    s.EraseAt(target.Pts[target.Pts.Count / 2]); alike(s, live, "đang tẩy");
                    s.EndAll(); alike(s, live, "tẩy xong");
                    s.Undo(); alike(s, live, "hoàn tác tẩy (nét quay lại, lên trên cùng)");
                    s.Undo(); alike(s, live, "hoàn tác tem");
                    s.Redo(); alike(s, live, "làm lại tem");
                    s.ClearInk(); alike(s, live, "xoá hết");
                    if (board == null) Eq(0L, s.InkBytes, "màn hình trống: không giữ ảnh đệm");
                    else Eq(4L * 480 * 300, s.InkBytes, "trên bảng: một ảnh đệm cỡ màn (thay cho ảnh nền giấy)");
                    s.Undo(); alike(s, live, "hoàn tác xoá hết");
                }
            });
        }

        Run("YC-044 thêm một nét chỉ vẽ nét đó vào ảnh đệm; tẩy một nét chỉ vẽ lại các nét quanh chỗ tẩy", () =>
        {
            var s = Canvas(640, 360, "green");
            var counted = new List<CountedPen>();
            for (int i = 0; i < 30; i++)
            {
                var m = new CountedPen { Color = Color.White, Width = 5, Start = 0, Done = 0 };
                m.Add(new PointF(20 + (i % 6) * 100, 30 + (i / 6) * 65)); m.Add(new PointF(70 + (i % 6) * 100, 50 + (i / 6) * 65));
                s.Current.Add(m);
                counted.Add(m);
            }
            using (var live = new LiveCanvas(s))
            {
                Check(counted.All(m => m.Draws == 1), "lần đầu: mỗi nét vẽ một lần");
                stroke(s, new PointF(300, 330), 4, false);
                live.Step(); live.Step();
                Check(counted.All(m => m.Draws == 1), "thêm nét: nét cũ không vẽ lại (" + counted.Sum(m => m.Draws) + " lần)");
                s.EraseAt(new PointF(45, 40));
                s.EndAll();
                live.Step();
                Check(counted.Where(m => m.Pts[0].X > 300).All(m => m.Draws == 1), "nét xa chỗ tẩy không vẽ lại");
                using (var want = Reference(s, Clock.Now)) { var d = Unlike(want, live.Bmp); if (d != null) throw new Exception(d); }
            }
        });

        Run("YC-044 «Vẽ tạm»: nét mờ dần nằm trên ảnh đệm, mất hẳn thì ảnh y hệt; nét thường vẽ sau nó vẫn đúng thứ tự", () =>
        {
            var s = Canvas(480, 300, "green");
            Scatter(s, 25, 8);
            using (var live = new LiveCanvas(s))
            {
                stroke(s, new PointF(80, 120), 2, true);
                stroke(s, new PointF(90, 125), 6, false);   // drawn over the fading one
                alike(s, live, "vừa vẽ");
                System.Threading.Thread.Sleep(250);
                live.Step();
                Check(s.Current.Marks.Any(m => m.Temporary && m.Alpha < 1 && m.Alpha > 0), "đang mờ");
                alike(s, live, "đang mờ");
                System.Threading.Thread.Sleep(600);
                alike(s, live, "mất hẳn");
                Check(!s.Current.Marks.Any(m => m.Temporary), "nét tạm đã đi");
            }
        });

        Run("YC-044 bảng: đổi trang, đổi nền, phóng 2× và kéo, đổi cỡ màn — y hệt vẽ lại từ đầu", () =>
        {
            var s = Canvas(480, 300, "green");
            Scatter(s, 30, 9);
            using (var live = new LiveCanvas(s))
            {
                s.NextPage(); alike(s, live, "sang trang mới (trống)");
                stroke(s, new PointF(100, 100), 3, false); alike(s, live, "nét ở trang 2");
                s.PrevPage(); alike(s, live, "về trang 1");
                s.SetBoard("grid"); alike(s, live, "đổi nền ô vuông");
                s.View.ZoomAt(new PointF(200, 150), 2f); alike(s, live, "phóng 2×");
                stroke(s, s.ToPage(new PointF(150, 200)), 5, false); alike(s, live, "vẽ khi phóng");
                s.View.PanBy(-25, 10); alike(s, live, "kéo trang");
                s.Undo(); alike(s, live, "hoàn tác khi phóng");
                s.View.Reset(); alike(s, live, "về 100%");
            }
            s.Resize(400, 250, true);
            using (var live = new LiveCanvas(s)) alike(s, live, "đổi cỡ màn");
        });

        Run("YC-044 đứng hình (100% và 2×), vẽ lên, thoát (YC-042): y hệt vẽ lại từ đầu", () =>
        {
            var s = Canvas(480, 300, null);
            Scatter(s, 20, 12);
            using (var live = new LiveCanvas(s))
            {
                var shot = new Bitmap(480, 300, PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(shot)) { g.Clear(Color.SteelBlue); g.FillEllipse(Brushes.Orange, 100, 50, 260, 180); }
                s.Freeze(shot); alike(s, live, "đứng hình 100%");
                stroke(s, new PointF(50, 60), 7, false); alike(s, live, "vẽ lên ảnh đứng");
                // YC-048: right after a zoom the frozen screen is enlarged quickly, then properly once the view rests
                s.View.ZoomAt(new PointF(240, 150), 2f); live.Step();
                Check(s.InkRough, "vừa phóng: ảnh nhanh (chưa làm mịn)");
                System.Threading.Thread.Sleep((int)(s.SharpenAfter * 1000) + 30);
                alike(s, live, "phóng 2×, đã dừng");
                Check(!s.InkRough, "dừng: đã làm mịn");
                stroke(s, s.ToPage(new PointF(300, 100)), 8, false); alike(s, live, "vẽ khi phóng");
                s.Unfreeze(); alike(s, live, "thoát: nét về màn hình thật");
            }
        });

        Run("YC-044 gõ chữ (dòng kẻ dưới mọi nét): vẽ từng khung = vẽ lại toàn màn; gõ xong thì y hệt vẽ lại từ đầu", () =>
        {
            var s = Canvas(480, 300, "oli");
            Scatter(s, 25, 13);
            using (var live = new LiveCanvas(s))
            {
                s.ShowTyping("Bài 1", "mali", 30);
                live.Step();
                s.ShowTyping("Bài 1: x²", "mali", 30);
                live.Step();
                using (var full = new Bitmap(480, 300, PixelFormat.Format32bppPArgb))
                {
                    using (var g = Graphics.FromImage(full)) s.Paint(g, new Rectangle(0, 0, 480, 300));
                    var d = Unlike(full, live.Bmp); if (d != null) throw new Exception("đang gõ: " + d);
                }
                s.CommitTyping();
                s.StopTyping();
                alike(s, live, "gõ xong");
            }
        });

        Run("YC-044 ảnh chèn: lưu PArgb; kéo, xoay, hoàn tác — y hệt vẽ lại từ đầu", () =>
        {
            byte[] png;
            using (var src = new Bitmap(200, 120, PixelFormat.Format32bppArgb))
            using (var ms = new MemoryStream())
            {
                using (var g = Graphics.FromImage(src)) { g.Clear(Color.Beige); g.FillEllipse(Brushes.Navy, 20, 10, 160, 100); }
                src.Save(ms, ImageFormat.Png);
                png = ms.ToArray();
            }
            var pic = PictureMark.FromBytes(png);
            Eq(PixelFormat.Format32bppPArgb, pic.Img.PixelFormat, "ảnh chèn");
            var s = Canvas(480, 300, "green");
            Scatter(s, 20, 14);
            using (var live = new LiveCanvas(s))
            {
                s.Pictures.Begin(pic, new PointF(200, 150)); alike(s, live, "đang đặt ảnh");
                s.Pictures.Drop(new PointF(220, 150));
                foreach (var m in s.Current.Marks) m.Start = Math.Min(m.Start, -1000);
                s.Pictures.Choose(null);
                alike(s, live, "đặt xong");
                stroke(s, new PointF(150, 140), 15, false); alike(s, live, "nét trên ảnh");
                s.Pictures.Choose(pic);
                s.Pictures.Grab(pic.Center);
                s.Pictures.Drag(new PointF(pic.Center.X + 40, pic.Center.Y - 20), false);
                s.Pictures.Choose(null); alike(s, live, "đang kéo ảnh (nằm dưới nét)");
                s.Pictures.Choose(pic); s.Pictures.Release();
                s.Pictures.Turn(180); s.Pictures.Choose(null); alike(s, live, "xoay 180° (khung bao không đổi)");
                s.Undo(); alike(s, live, "hoàn tác xoay");
                s.Undo(); alike(s, live, "hoàn tác kéo");
            }
        });

        Run("YC-044 ẩn lớp vẽ trả lại ảnh đệm; hiện lại vẽ y hệt", () =>
        {
            var s = Canvas(480, 300, null);
            Scatter(s, 20, 16);
            using (var live = new LiveCanvas(s))
            {
                Eq(4L * 480 * 300, s.InkBytes, "màn có nét: một ảnh đệm");
                s.ReleaseInk();
                Eq(0L, s.InkBytes, "đã trả");
                s.Reset(); alike(s, live, "vẽ lại sau khi trả");
            }
        });

        Run("YC-044 đo: trang 2000 nét ở 1080p, rê phấn không vẽ ≤ 3 lần trang trống (cùng máy)", () =>
        {
            Func<int, double> hover = n =>
            {
                var s = Canvas(1920, 1080, "green");
                s.Look.Hidden = false;
                Scatter(s, n, 21);
                using (var live = new LiveCanvas(s))
                using (var g = Graphics.FromImage(live.Bmp))
                {
                    int x = 400;
                    var sw = new System.Diagnostics.Stopwatch();
                    for (int i = 0; i < 60; i++)
                    {
                        if (i == 10) sw.Start();
                        x += 3;
                        var r = s.Frame(x, 600, 0.01, Clock.Now);
                        if (!r.IsEmpty) s.Paint(g, r);
                    }
                    return sw.Elapsed.TotalMilliseconds / 50;
                }
            };
            double empty = hover(0), full = hover(2000);
            Console.WriteLine("         rê phấn: trang trống " + empty.ToString("0.00") + " ms, 2000 nét " + full.ToString("0.00") + " ms");
            Check(full <= Math.Max(3 * empty, empty + 2), "2000 nét " + full.ToString("0.00") + " ms, trang trống " + empty.ToString("0.00") + " ms");
        });
    }

    static void PanFast()
    {
        Console.WriteLine("\nPhóng/kéo mượt, viên phấn rẻ (YC-048, YC-047)");

        Action<Stage, LiveCanvas, string> alike = (s, live, what) =>
        {
            live.Step();
            using (var want = Reference(s, Clock.Now))
            {
                var d = Unlike(want, live.Bmp);
                // the frozen screen, enlarged smoothly, is moved by whole pixels instead of enlarged again: GDI+ rounds
                // its smoothing a little differently where the picture starts, by ≤ 2 of 255 on a few pixels (the ticket allows 0.5 %)
                if (d != null && s.Book.Frozen != null)
                {
                    int[] a = Pixels(want), b = Pixels(live.Bmp);
                    int n = 0, worst = 0;
                    for (int i = 0; i < a.Length; i++)
                        if (a[i] != b[i]) { n++; for (int k = 0; k < 32; k += 8) worst = Math.Max(worst, Math.Abs(((a[i] >> k) & 255) - ((b[i] >> k) & 255))); }
                    if (n * 200L <= a.Length && worst <= 2) d = null;
                }
                if (d != null) throw new Exception(what + ": " + d);
            }
        };
        Func<int, int, Bitmap> shot = (w, h) =>
        {
            var b = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(b))
            {
                g.Clear(Color.SteelBlue);
                using (var grad = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0, 0, w, h), Color.White, Color.DarkOrange, 30f)) g.FillEllipse(grad, w / 6, h / 6, w * 2 / 3, h * 2 / 3);
                for (int i = 0; i < 12; i++) g.FillRectangle(i % 2 == 0 ? Brushes.Black : Brushes.Gold, 10 + i * w / 13, h / 9 + (i % 3) * 7, w / 30, h / 40 + i);
            }
            return b;
        };
        var moves = new[] { new PointF(-3, 0), new PointF(4, 0), new PointF(0, -5), new PointF(0, 6), new PointF(-7, 3), new PointF(9, -4), new PointF(-60, 0), new PointF(0, 45) };

        foreach (var board in new[] { null, "green", "oli", "grid" })
        {
            string where = board == null ? "màn đứng hình" : "bảng " + board;
            Run("YC-048 " + where + " phóng 2×: kéo từng điểm ảnh (ngang, dọc, chéo, xa) — từng khung y hệt vẽ lại từ đầu", () =>
            {
                var s = Canvas(480, 300, board);
                if (board == null) s.Freeze(shot(480, 300));
                Scatter(s, 30, 31);
                s.View.ZoomAt(new PointF(230, 140), 2f);
                using (var live = new LiveCanvas(s))
                {
                    if (board == null) { System.Threading.Thread.Sleep((int)(s.SharpenAfter * 1000) + 30); live.Step(); }
                    alike(s, live, "phóng 2×");
                    long bytes = s.InkBytes;
                    foreach (var d in moves)
                    {
                        s.View.PanBy(d.X, d.Y);
                        alike(s, live, "kéo " + d);
                        Check(!s.InkRough, "kéo trọn điểm ảnh: không cần vẽ lại khi dừng");
                    }
                    // a jump of more than half the screen draws it all again: the frozen screen quickly, properly at rest
                    Action<string> far = what =>
                    {
                        live.Step();
                        if (board != null) Check(!s.InkRough, what + ": bảng vẽ đúng ngay");
                        if (s.InkRough) System.Threading.Thread.Sleep((int)(s.SharpenAfter * 1000) + 30);
                        alike(s, live, what);
                    };
                    s.View.PanBy(-1e5f, -1e5f); far("kéo tới góc");
                    s.View.PanBy(1e5f, 1e5f); far("kéo về góc kia");
                    Eq(bytes, s.InkBytes, "vẫn một ảnh đệm");
                }
            });
        }

        Run("YC-048 kéo không trọn điểm ảnh (lăn chuột, chạm): ảnh nhanh khi đang kéo, dừng thì y hệt vẽ lại từ đầu", () =>
        {
            foreach (var board in new[] { null, "green" })
            {
                var s = Canvas(480, 300, board);
                if (board == null) s.Freeze(shot(480, 300));
                Scatter(s, 25, 32);
                s.View.ZoomAt(new PointF(200, 150), 2.5f);
                using (var live = new LiveCanvas(s))
                {
                    System.Threading.Thread.Sleep((int)(s.SharpenAfter * 1000) + 30);
                    alike(s, live, "phóng 2,5×");
                    s.View.PanBy(-10.4f, 7.3f); live.Step();
                    Check(s.InkRough, "đang kéo nửa điểm ảnh: ảnh nhanh");
                    s.View.PanBy(-3.3f, 0); live.Step();
                    System.Threading.Thread.Sleep((int)(s.SharpenAfter * 1000) + 30);
                    alike(s, live, (board ?? "đứng hình") + ": dừng");
                    Check(!s.InkRough, "dừng: đã vẽ lại đúng");
                }
            }
        });

        Run("YC-048 kéo chỉ vẽ dải mới lộ ra: nét xa mép không vẽ lại; bảng phóng thì đúng lúc", () =>
        {
            var s = Canvas(640, 360, "green");
            var counted = new List<CountedPen>();
            for (int i = 0; i < 30; i++)
            {
                var m = new CountedPen { Color = Color.White, Width = 5, Start = 0, Done = 0 };
                m.Add(new PointF(20 + (i % 6) * 100, 30 + (i / 6) * 65)); m.Add(new PointF(70 + (i % 6) * 100, 50 + (i / 6) * 65));
                s.Current.Add(m);
                counted.Add(m);
            }
            s.View.ZoomAt(new PointF(320, 180), 2f);
            using (var live = new LiveCanvas(s))
            {
                Check(!s.InkRough, "bảng: phóng xong là đúng ngay");
                foreach (var m in counted) m.Draws = 0;
                for (int i = 0; i < 10; i++) { s.View.PanBy(-4, 0); live.Step(); }
                var seen = s.View.ToPage(new RectangleF(0, 0, 640, 360));
                Check(counted.Where(m => m.Bounds.Right < seen.Right - 30).All(m => m.Draws == 0), "nét không chạm dải mới: không vẽ lại (" + counted.Sum(m => m.Draws) + " lần)");
                using (var want = Reference(s, Clock.Now)) { var d = Unlike(want, live.Bmp); if (d != null) throw new Exception(d); }
            }
        });

        Run("YC-048 phóng (đổi tỉ lệ) màn đứng hình: khung nhanh, dừng 150 ms thì làm mịn một lần; vẽ khi đang nhanh vẫn đúng", () =>
        {
            var s = Canvas(480, 300, null);
            s.Freeze(shot(480, 300));
            Scatter(s, 20, 33);
            using (var live = new LiveCanvas(s))
            {
                s.View.ZoomAt(new PointF(100, 80), 1.5f); live.Step();
                Check(s.InkRough, "vừa phóng: nhanh");
                s.View.ZoomAt(new PointF(100, 80), 1.5f); live.Step();
                s.View.PanBy(-12, 5); live.Step();
                var rnd = new Random(4);
                var at = s.ToPage(new PointF(200, 200));
                s.BeginStroke(at, false);
                for (int k = 1; k <= 10; k++) s.ExtendStroke(new PointF(at.X + k * 5, at.Y + (float)(rnd.NextDouble() - 0.5) * 20));
                s.EndAll();
                live.Step();
                var r = live.Step();
                Check(s.InkRough, "chưa dừng đủ lâu: chưa làm mịn");
                System.Threading.Thread.Sleep((int)(s.SharpenAfter * 1000) + 30);
                r = live.Step();
                Eq(new Rectangle(0, 0, 480, 300), r, "dừng: một khung vẽ lại cả màn");
                Check(!s.InkRough, "đã làm mịn");
                using (var want = Reference(s, Clock.Now)) { var d = Unlike(want, live.Bmp); if (d != null) throw new Exception(d); }
                Eq(Rectangle.Empty, live.Step(), "rồi thôi, không vẽ lại nữa");
            }
        });

        Run("YC-048 đo: khung kéo màn đứng hình 2× (1080p, 200 nét) ≤ 1/4 khung vẽ lại cả ảnh; không cấp phát > 1 MB mỗi khung", () =>
        {
            var s = Canvas(1920, 1080, null);
            s.Look.Hidden = false;
            s.Freeze(shot(1920, 1080));
            Scatter(s, 200, 34);
            s.View.ZoomAt(new PointF(960, 540), 2f);
            using (var live = new LiveCanvas(s))
            using (var g = Graphics.FromImage(live.Bmp))
            {
                System.Threading.Thread.Sleep((int)(s.SharpenAfter * 1000) + 30);
                live.Step();
                var sw = System.Diagnostics.Stopwatch.StartNew();
                s.SharpenAfter = 0;   // each zoom step drawn properly at once: what every pan frame cost before YC-048
                for (int i = 0; i < 4; i++) { s.View.ZoomAt(new PointF(960, 540), i % 2 == 0 ? 1.01f : 1 / 1.01f); live.Step(); }
                double whole = sw.Elapsed.TotalMilliseconds / 4;
                s.SharpenAfter = 0.15;
                AppDomain.MonitoringIsEnabled = true;
                long a0 = AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize;
                sw.Restart();
                for (int i = 0; i < 30; i++) { s.View.PanBy(i % 2 == 0 ? -4 : 4, i % 3 == 0 ? 3 : 0); var r = s.Frame(900, 500, 0.01, Clock.Now); if (!r.IsEmpty) s.Paint(g, r); }
                double pan = sw.Elapsed.TotalMilliseconds / 30;
                long perFrame = (AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize - a0) / 30;
                Console.WriteLine("         đứng hình 2×: kéo " + pan.ToString("0.00") + " ms/khung, vẽ lại cả ảnh " + whole.ToString("0.00") + " ms, cấp phát " + (perFrame / 1024) + " KB/khung");
                Check(pan * 4 <= whole, "kéo " + pan.ToString("0.00") + " ms, cả ảnh " + whole.ToString("0.00") + " ms");
                Check(perFrame < 1 << 20, "cấp phát " + perFrame + " byte mỗi khung");
            }
        });

        Run("YC-047 viên phấn chép nguyên cỡ: đầu phấn đúng điểm chuột (1080 và 2160, nhấn và không nhấn)", () =>
        {
            foreach (int h in new[] { 1080, 2160 })
                foreach (string kind in new[] { "chalk", "pen", "ruler" })
                    foreach (bool pressed in new[] { false, true })
                    {
                        var s = new Stage();
                        s.RefH = h;
                        s.Resize(h * 16 / 9 / 4, h / 4);   // a small canvas; the pointer keeps its full size (RefH)
                        s.Look.Kind = kind; s.Look.Shadow = false;
                        if (pressed) s.Look.Press();
                        int x = 37, y = 41;
                        s.Frame(x, y, 0, Clock.Now);
                        using (var b = new Bitmap(s.W, s.H, PixelFormat.Format32bppPArgb))
                        {
                            using (var g = Graphics.FromImage(b)) s.Paint(g, new Rectangle(0, 0, s.W, s.H));
                            // the point: the solid pixel furthest along the pointer's axis (it trails down-right at 40°)
                            double c = Math.Cos(Pointers.Angle * Math.PI / 180), sn = Math.Sin(Pointers.Angle * Math.PI / 180);
                            double best = double.MaxValue, across = 0;
                            for (int px = 0; px < s.W; px++)
                                for (int py = 0; py < s.H; py++)
                                {
                                    if (b.GetPixel(px, py).A <= 128) continue;
                                    double dx = px + 0.5 - x, dy = py + 0.5 - y, along = dx * c + dy * sn;
                                    if (along < best) { best = along; across = -dx * sn + dy * c; }
                                }
                            int len = (int)Math.Round(0.13 * h * 0.85 / 4) * 4;
                            string what = h + " " + kind + (pressed ? " nhấn" : "") + ": đầu cách chuột " + best.ToString("0.0") + " px dọc, " + across.ToString("0.0") + " px ngang";
                            // the chalk's worn point is rounded: it reaches ~2 % of its length past the exact point
                            Check(best >= -(0.02 * len + 1.5) && best <= 1.5, what);
                            Check(Math.Abs(across) <= 3, what);
                        }
                        var sp = Pointers.Get(kind, (int)Math.Round(0.13 * h * 0.85 / 4) * 4);
                        Check(sp.Tip.X == Math.Floor(sp.Tip.X) && sp.Tip.Y == Math.Floor(sp.Tip.Y), "đầu nằm trọn một điểm ảnh");
                    }
        });

        Run("YC-047 viên phấn: từng khung (rê, nhấn, nhả, bóng, tẩy) y hệt vẽ lại cả màn; bộ đệm ảnh có giới hạn", () =>
        {
            foreach (var kind in new[] { "chalk", "ruler" })
            {
                var s = Canvas(640, 360, "green");
                s.Look.Hidden = false; s.Look.Kind = kind;
                Scatter(s, 20, 35);
                using (var live = new LiveCanvas(s))
                using (var g = Graphics.FromImage(live.Bmp))
                {
                    for (int i = 0; i < 40; i++)
                    {
                        if (i == 10) s.Look.Press();
                        if (i == 20) s.Look.Reset();
                        if (i == 30) s.Look.EraserRadius = 18;
                        var r = s.Frame(100 + i * 9, 120 + (i % 5) * 7, 0.012, Clock.Now);
                        if (!r.IsEmpty) s.Paint(g, r);
                        using (var full = new Bitmap(640, 360, PixelFormat.Format32bppPArgb))
                        {
                            using (var gf = Graphics.FromImage(full)) s.Paint(gf, new Rectangle(0, 0, 640, 360));
                            var d = Unlike(full, live.Bmp); if (d != null) throw new Exception(kind + " khung " + i + ": " + d);
                        }
                    }
                }
            }
            foreach (int len in new[] { 40, 60, 80, 100, 120, 140, 160, 180 })
                foreach (var kind in new[] { "chalk", "pen" })
                {
                    var sp = Pointers.Get(kind, len);
                    for (int lv = 0; lv <= Pointers.PressLevels + 2; lv++) sp.Pressed(lv);
                }
            Check(Pointers.CachedImages <= Pointers.MaxSprites * (2 + Pointers.PressLevels), "ảnh trong bộ đệm: " + Pointers.CachedImages);
            Check(Pointers.Squash(Pointers.PressLevels) < 0.94f && Pointers.Squash(0) == 1, "nhấn hết: nhỏ đi 7 %");
        });

        Run("YC-047 đo: rê viên phấn ở 4K không chậm hơn rê đèn laser quá 1 ms; tẩy cũng vậy", () =>
        {
            Func<string, float, double> hover = (kind, eraser) =>
            {
                var s = Canvas(3840, 2160, null);
                s.Look.Hidden = false; s.Look.Kind = kind; s.Look.EraserRadius = eraser;
                using (var live = new LiveCanvas(s))
                using (var g = Graphics.FromImage(live.Bmp))
                {
                    int x = 400;
                    var sw = new System.Diagnostics.Stopwatch();
                    for (int i = 0; i < 60; i++)
                    {
                        if (i == 10) sw.Start();
                        x += 3;
                        var r = s.Frame(x, 600, 0.01, Clock.Now);
                        if (!r.IsEmpty) s.Paint(g, r);
                    }
                    return sw.Elapsed.TotalMilliseconds / 50;
                }
            };
            double laser = hover("laser", 0), chalk = hover("chalk", 0), ruler = hover("ruler", 0), wipe = hover("chalk", 60);
            Console.WriteLine("         4K rê: laser " + laser.ToString("0.00") + " ms, phấn " + chalk.ToString("0.00") + " ms, thước " + ruler.ToString("0.00") + " ms, tẩy " + wipe.ToString("0.00") + " ms");
            Check(chalk <= laser + 1, "phấn " + chalk.ToString("0.00") + " ms");
            Check(wipe <= laser + 1.5, "tẩy " + wipe.ToString("0.00") + " ms");
            Check(ruler <= laser + 3, "thước " + ruler.ToString("0.00") + " ms");
        });
    }
}

/// <summary>A pen line that counts how often it is drawn (the ink picture must not draw settled lines again).</summary>
sealed class CountedPen : PenMark
{
    public int Draws;
    public override void Draw(Graphics g, double now) { Draws++; base.Draw(g, now); }
}

/// <summary>The Microsoft Store for the «Cập nhật» tests: answers at once, never really asks the Store.</summary>
sealed class FakeStore : IStoreUpdater
{
    public bool Identity = true, CheckThrows, InstallThrows;
    public int Updates, Asked, Installs;
    public InstallResult Result = InstallResult.Completed;
    public IntPtr Owner;
    public bool HasIdentity { get { return Identity; } }
    public System.Threading.Tasks.Task<int> CountUpdatesAsync()
    {
        Asked++;
        if (CheckThrows) throw new InvalidOperationException("Store không trả lời");
        return System.Threading.Tasks.Task.FromResult(Updates);
    }
    public System.Threading.Tasks.Task<InstallResult> InstallAsync(IntPtr owner, Action started)
    {
        Installs++; Owner = owner;
        if (InstallThrows) throw new System.Runtime.InteropServices.COMException("Store lỗi", unchecked((int)0x80004005));
        started();
        return System.Threading.Tasks.Task.FromResult(Result);
    }
}

/// <summary>What «Cập nhật» shows, recorded instead of shown.</summary>
sealed class FakeUpdateUi : IUpdateUi
{
    public readonly List<string> Statuses = new List<string>(), Opened = new List<string>();
    public readonly HashSet<string> Fail = new HashSet<string>();
    public bool Yes = true, Throws;
    public int Asked, Owners, OwnersAtStart = -1;
    public readonly IntPtr Handle = new IntPtr(4242);
    public void Status(string text) { Statuses.Add(text); if (text == StoreUpdate.Downloading) OwnersAtStart = Owners; }
    public bool Confirm(string text) { Asked++; return Yes; }
    public IntPtr BeginOwner() { Owners++; return Handle; }
    public void EndOwner() { if (Owners > 0) Owners--; }
    public bool Open(string address)
    {
        if (Fail.Contains(address)) { if (Throws) throw new System.ComponentModel.Win32Exception(2); return false; }
        Opened.Add(address);
        return true;
    }
}

/// <summary>The Microsoft Store for the «Tự cập nhật» tests: answers at once, never really asks the Store.</summary>
sealed class FakeAutoStore : IStoreAutoUpdater
{
    public bool Identity = true, Silent = true, Mandatory, CheckThrows, DownloadThrows, InstallThrows;
    public int Updates, Checks, SilentDownloads, SilentInstalls, Installs;
    public InstallResult Result = InstallResult.Completed;
    public IntPtr Owner;
    public bool HasIdentity { get { return Identity; } }
    public System.Threading.Tasks.Task<StoreCheck> CheckAsync()
    {
        Checks++;
        if (CheckThrows) throw new System.Net.WebException("không có mạng");
        return System.Threading.Tasks.Task.FromResult(new StoreCheck { Count = Updates, Mandatory = Mandatory });
    }
    public bool CanSilent() { return Silent; }
    public System.Threading.Tasks.Task<bool> SilentDownloadAsync()
    {
        SilentDownloads++;
        if (DownloadThrows) throw new System.Runtime.InteropServices.COMException("Store lỗi", unchecked((int)0x80004005));
        return System.Threading.Tasks.Task.FromResult(true);
    }
    public System.Threading.Tasks.Task<bool> SilentInstallAsync() { SilentInstalls++; return System.Threading.Tasks.Task.FromResult(true); }
    public System.Threading.Tasks.Task<InstallResult> InstallAsync(IntPtr owner, Action started)
    {
        Installs++; Owner = owner;
        if (InstallThrows) throw new System.Runtime.InteropServices.COMException("Store lỗi", unchecked((int)0x80004005));
        started();
        return System.Threading.Tasks.Task.FromResult(Result);
    }
}

/// <summary>What «Tự cập nhật» shows, recorded instead of shown.</summary>
sealed class FakeAutoUi : IAutoUpdateUi
{
    public bool Busy { get; set; }
    public readonly List<string> Shown = new List<string>();
    public int Hidden, Owners;
    public readonly IntPtr Handle = new IntPtr(4343);
    public void ShowNotice(bool mandatory) { Shown.Add(mandatory ? "bắt buộc" : "thường"); }
    public void HideNotice() { Hidden++; }
    public IntPtr BeginOwner() { Owners++; return Handle; }
    public void EndOwner() { if (Owners > 0) Owners--; }
}
