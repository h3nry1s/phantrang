using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace PhanTrang
{
    /// <summary>
    /// Links to Bảng Đen on phantrang.org (lessons, lesson plans and tests to download), opened only when the teacher
    /// clicks one. The address carries a fixed mark of where it was clicked (utm_source=app, utm_medium=&lt;place&gt;) and
    /// nothing else: no device id, no version. Each click counts "link.&lt;page&gt;" when anonymous counting is on.
    /// </summary>
    public static class BangDen
    {
        public const string Site = "https://phantrang.org";
        public const string CardTitle = "Bảng Đen dùng hằng ngày";
        public const string CardBody = "Bài giảng, giáo án và đề kiểm tra theo sách Kết nối tri thức, lớp 1–12. Chọn bài, sửa ngay trên trang, tải về PowerPoint hoặc Word.";
        public const string TrayText = "Mở Bảng Đen: bài giảng, giáo án, đề";
        public const string FailedText = "Không mở được trình duyệt. Thầy cô mở phantrang.org bằng tay nhé.";

        /// <summary>The pages: id (also the count key "link.&lt;id&gt;"), the words of the link, the path on the site.</summary>
        public static readonly string[][] Pages =
        {
            new[] { "bangden", "Mở Bảng Đen", "/tao-slide/" },
            new[] { "huongdan", "Cách dùng hằng ngày", "/tao-slide/huong-dan/" },
            new[] { "caplenlop", "Cặp lên lớp", "/tao-slide/cap-len-lop/" },
        };

        /// <summary>Where a link can be clicked: the welcome window, Settings › Giới thiệu, the tray menu, the guide.</summary>
        public static readonly string[] Places = { "chao", "gioi-thieu", "khay", "huong-dan" };

        /// <summary>Opens the address; replaced in the tests.</summary>
        public static Action<string> Launch = url => Process.Start(url);   // the shell opens the default browser

        /// <summary>The full address of a page clicked at a place. An unknown page is the home page, an unknown place "khay".</summary>
        public static string Address(string page, string place)
        {
            var p = Pages.FirstOrDefault(x => x[0] == page) ?? Pages[0];
            string medium = Places.Contains(place) ? place : "khay";
            return Site + p[2] + "?utm_source=app&utm_medium=" + medium;
        }

        public static string CountKey(string page) { return "link." + (Pages.FirstOrDefault(x => x[0] == page) ?? Pages[0])[0]; }

        /// <summary>Counts the click and opens the page. False when no browser could be opened (logged, never thrown).</summary>
        public static bool Open(string page, string place)
        {
            Usage.Count(CountKey(page));
            try { Launch(Address(page, place)); return true; }
            catch (Exception ex) { Log.Write("mở Bảng Đen: " + ex.Message); return false; }
        }
    }

    /// <summary>The short «Bảng Đen dùng hằng ngày» card: a title, two sentences and the three links.</summary>
    class BangDenCard : Panel
    {
        readonly float k;

        int S(double v) { return (int)Math.Round(v * k); }

        public BangDenCard(string place, int width, float k, Color behind)
        {
            this.k = k;
            Width = width;
            BackColor = behind;
            DoubleBuffered = true;
            int pad = S(16), inner = width - 2 * pad;
            var title = new Label { Text = BangDen.CardTitle, UseMnemonic = false, AutoSize = true, Font = Ui.ItemTitle(k), ForeColor = Theme.Ink, BackColor = Theme.GreenSoft, Location = new Point(pad, S(12)) };
            var body = new Label { Text = BangDen.CardBody, UseMnemonic = false, AutoSize = true, MaximumSize = new Size(inner, 0), Font = Ui.Caption(k), ForeColor = Theme.Dim, BackColor = Theme.GreenSoft };
            body.Location = new Point(pad, title.Top + title.PreferredHeight + S(4));
            var links = new FlowLayoutPanel { AutoSize = true, WrapContents = true, MaximumSize = new Size(inner, 0), BackColor = Theme.GreenSoft, Margin = Padding.Empty, Padding = Padding.Empty };
            links.Location = new Point(pad - S(3), body.Top + body.PreferredSize.Height + S(8));
            foreach (var p in BangDen.Pages)
            {
                string id = p[0];
                var link = new LinkLabel { Text = p[1] + "  ›", AutoSize = true, Font = id == "bangden" ? Fonts.Get("uiSemi", 14 * k) : Ui.Body(k), LinkColor = Theme.Green, ActiveLinkColor = Theme.Green,
                    LinkBehavior = LinkBehavior.HoverUnderline, UseMnemonic = false, BackColor = Theme.GreenSoft, Margin = new Padding(0, 0, S(18), 0) };
                link.LinkClicked += (s, e) =>
                {
                    if (!BangDen.Open(id, place)) MessageBox.Show(FindForm(), BangDen.FailedText, "Phấn Trắng", MessageBoxButtons.OK, MessageBoxIcon.Information);
                };
                links.Controls.Add(link);
            }
            Controls.Add(title);
            Controls.Add(body);
            Controls.Add(links);
            Height = links.Top + links.PreferredSize.Height + S(12);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = Ui.Box(new Rectangle(0, 0, Width - 1, Height - 1), S(12), true))
            {
                using (var b = new SolidBrush(Theme.GreenSoft)) g.FillPath(b, p);
                using (var pen = new Pen(Theme.Line, 1)) g.DrawPath(pen, p);
            }
        }
    }
}
