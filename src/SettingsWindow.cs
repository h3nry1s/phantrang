using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace PhanTrang
{
    /// <summary>Settings: the pages on the left (Cơ bản · Nâng cao · Giới thiệu, see <see cref="SettingsPages"/>), the chosen page in the middle, "Thử ngay" on the right of «Cơ bản».</summary>
    class SettingsWindow : Form
    {
        /// <summary>One section: id, title in the sidebar, icon, and the method that fills it.</summary>
        sealed class Section
        {
            public string Id, Title, Icon;
            public Action<PageBuilder> Fill;
        }

        /// <summary>Adds the parts of a page top to bottom. Rows added one after another share one card until the next heading.</summary>
        sealed class PageBuilder
        {
            readonly FlowLayoutPanel flow;
            readonly float k;
            readonly string icon;
            SettingsCard card;
            public readonly int Width;

            public PageBuilder(FlowLayoutPanel flow, float k, int width, string icon) { this.flow = flow; this.k = k; Width = width; this.icon = icon; }

            int Px(double v) { return (int)Math.Round(v * k); }

            public void Add(Control c) { card = null; flow.Controls.Add(c); }

            public void Title(string text, string sub) { Add(new PageHeader(icon, text, sub, Width, k) { Margin = new Padding(0, 0, 0, Px(6)) }); }

            public void Heading(string text)
            {
                Add(new Label { Text = text.ToUpperInvariant(), UseMnemonic = false, Font = Ui.Section(k), ForeColor = Theme.Green, AutoSize = true, Margin = new Padding(Px(4), Px(22), 0, Px(8)) });
            }

            public void Note(string text)
            {
                Add(new Label { Text = text, UseMnemonic = false, Font = Ui.Caption(k), ForeColor = Theme.Dim, AutoSize = true, MaximumSize = new Size(Width - Px(8), 0), Margin = new Padding(Px(4), Px(4), 0, Px(6)) });
            }

            public void Row(string title, string desc, Control control)
            {
                if (card == null)
                {
                    card = new SettingsCard(Width, k) { Margin = new Padding(0, 0, 0, Px(4)) };
                    flow.Controls.Add(card);
                }
                card.AddRow(title, desc, control);
            }
        }

        readonly TeacherApp app;
        readonly Panel sidebar = new Panel(), body = new Panel();
        readonly TryPanel tryIt;
        Panel tryColumn;
        readonly List<RoundButton> sectionButtons = new List<RoundButton>();
        readonly List<Section> sections;
        readonly Dictionary<string, Action<PageBuilder>> rows;
        readonly float k;
        string current = SettingsPages.Basic;

        public SettingsWindow(TeacherApp app)
        {
            this.app = app;
            k = DeviceDpi / 96f;
            var fills = new Dictionary<string, Action<PageBuilder>> { { SettingsPages.Basic, BasicPage }, { SettingsPages.Advanced, AdvancedPage }, { SettingsPages.About, About } };
            sections = SettingsPages.Pages.Select(s => new Section { Id = s[0], Title = s[1], Icon = s[2], Fill = fills[s[0]] }).ToList();
            rows = Rows();

            Text = "Phấn Trắng – Cài đặt";
            AutoScaleMode = AutoScaleMode.None;
            Font = Ui.Body(k);
            BackColor = Theme.Cream;
            ForeColor = Theme.Ink;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(Px(1180), Px(760));
            MinimumSize = new Size(Px(980), Px(620));
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch (ArgumentException) { }

            tryIt = new TryPanel(app) { Dock = DockStyle.Fill };
            body.Dock = DockStyle.Fill;
            body.AutoScroll = true;
            body.BackColor = Theme.Cream;
            body.Padding = new Padding(Px(30), Px(24), Px(20), Px(24));
            Controls.Add(body);
            Controls.Add(tryColumn = TryColumn());
            Controls.Add(Sidebar());
            ShowPage(current);
            FormClosed += (s, e) => tryIt.Shutdown();
            HandleCreated += (s, e) => Ui.PaperCaption(Handle);
        }

        int Px(double v) { return (int)Math.Round(v * k); }
        int ColumnWidth { get { return Px(540); } }

        RoundButton Button(string text, bool primary)
        {
            return new RoundButton(text, primary ? RoundButton.Kind.Primary : RoundButton.Kind.Secondary, k) { Margin = new Padding(0, 0, Px(8), 0) };
        }

        string OnOffLabel { get { return app.IsActive ? "Tắt Phấn Trắng" : "Bật cho cả màn hình"; } }

        /// <summary>The right column of «Cơ bản»: a heading and the try-it page in a thin frame.</summary>
        Panel TryColumn()
        {
            var column = new Panel { Dock = DockStyle.Right, Width = Px(360), Padding = new Padding(Px(4), Px(22), Px(22), Px(22)), BackColor = Theme.Cream };
            var heading = new Panel { Dock = DockStyle.Top, Height = Px(58), BackColor = Theme.Cream };
            heading.Paint += (s, e) =>
            {
                using (var f = Fonts.Get("uiBold", Px(16))) Ui.Text(e.Graphics, "Thử ngay", f, Theme.Ink, new Rectangle(0, Px(2), heading.Width, Px(24)), TextFormatFlags.Left);
                using (var f = Ui.Caption(k)) Ui.Text(e.Graphics, "Rê chuột, bấm để chạm, kéo để vẽ.", f, Theme.Dim, new Rectangle(0, Px(28), heading.Width, Px(20)), TextFormatFlags.Left);
            };
            var frame = new Panel { Dock = DockStyle.Fill, Padding = new Padding(1), BackColor = Theme.Line };
            frame.Controls.Add(tryIt);
            column.Controls.Add(frame);
            column.Controls.Add(heading);
            return column;
        }

        /// <summary>The left column: the mark, the pages, the on/off button (on every page), and a tip about its shortcut.</summary>
        Panel Sidebar()
        {
            sidebar.Dock = DockStyle.Left;
            sidebar.Width = Px(232);
            sidebar.BackColor = Theme.Sidebar;
            sidebar.Padding = new Padding(Px(14), Px(18), Px(14), Px(14));

            var brand = new Panel { Dock = DockStyle.Top, Height = Px(64), BackColor = sidebar.BackColor };
            brand.Paint += (s, e) =>
            {
                Draw.Logo(e.Graphics, new RectangleF(Px(4), Px(6), Px(36), Px(36)));
                using (var f = Fonts.Get("uiBold", Px(18)))
                    Ui.Text(e.Graphics, "Phấn Trắng", f, Theme.Green, new Rectangle(Px(48), Px(6), brand.Width - Px(48), Px(36)), TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            };

            var list = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = sidebar.BackColor };
            foreach (var section in sections)
            {
                string id = section.Id;
                var b = new RoundButton(section.Title, RoundButton.Kind.Nav, k) { Width = Px(208), Margin = new Padding(0, 0, 0, Px(4)), Tag = id, Icon = section.Icon, BackColor = sidebar.BackColor };
                b.Click += (s, e) => ShowPage(id);
                sectionButtons.Add(b);
                list.Controls.Add(b);
            }

            var power = Button(OnOffLabel, true);
            power.Dock = DockStyle.Fill;
            power.BackColor = sidebar.BackColor;
            power.Click += (s, e) => app.ToggleFromSettings();
            Action follow = () => { if (!IsDisposed) power.Text = OnOffLabel; };
            app.ActiveChanged += follow;
            FormClosed += (s, e) => app.ActiveChanged -= follow;
            var powerRow = new Panel { Dock = DockStyle.Bottom, Height = Px(64), Padding = new Padding(0, Px(6), 0, Px(10)), BackColor = sidebar.BackColor };
            powerRow.Controls.Add(power);

            var tip = new Panel { Dock = DockStyle.Bottom, Height = Px(110), BackColor = sidebar.BackColor };
            tip.Paint += (s, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var shape = Draw.Round(new RectangleF(0, 0, tip.Width - 1, tip.Height - 1), Px(14))) using (var green = new SolidBrush(Theme.Green)) g.FillPath(green, shape);
                using (var f = Fonts.Get("mali", Px(15))) Ui.Text(g, "Mẹo nhỏ", f, Theme.Yellow, new Rectangle(Px(14), Px(10), tip.Width - Px(28), Px(24)), TextFormatFlags.Left);
                using (var f = Ui.Caption(k))
                    Ui.Text(g, "Nhấn " + Settings.ToggleKey.Display + " để bật hoặc tắt Phấn Trắng ở bất cứ đâu.", f, Color.FromArgb(217, 230, 223),
                        new Rectangle(Px(14), Px(38), tip.Width - Px(28), Px(66)), TextFormatFlags.WordBreak);
            };

            sidebar.Controls.Add(list);
            sidebar.Controls.Add(powerRow);
            sidebar.Controls.Add(tip);
            sidebar.Controls.Add(brand);
            return sidebar;
        }

        /// <summary>Shows a page; the ids of earlier versions (pointer, keys, board…) open the page that has those rows now.</summary>
        public void ShowPage(string id)
        {
            string want = SettingsPages.Resolve(id);
            var section = sections.First(s => s.Id == want);
            current = section.Id;
            foreach (var b in sectionButtons) { b.Selected = (string)b.Tag == current; b.Invalidate(); }
            if (tryColumn != null) tryColumn.Visible = current == SettingsPages.Basic;   // «Thử ngay» belongs to the pointer on «Cơ bản»
            body.SuspendLayout();
            foreach (var old in body.Controls.Cast<Control>().ToList()) old.Dispose();
            body.Controls.Clear();
            var flow = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Location = new Point(Px(30), Px(24)), BackColor = Theme.Cream,
            };
            body.Controls.Add(flow);
            section.Fill(new PageBuilder(flow, k, ColumnWidth, section.Icon));
            body.ResumeLayout();
        }

        // ---- controls for rows ----

        ToggleSwitch Switch(bool value, Action<bool> set) { var s = new ToggleSwitch(value, k); s.Toggled += set; return s; }

        Control Pick(string[] labels, int selected, Action<int> set) { return new SelectBox(labels, selected, set, k); }

        /// <summary>A drop-down of numeric choices, matching the stored value to the nearest one.</summary>
        Control PickNumber(double[] values, string[] labels, double now, int fallback, Action<double> set)
        {
            int i = Array.FindIndex(values, v => Math.Abs(v - now) < 0.01);
            return Pick(labels, i < 0 ? fallback : i, j => set(values[j]));
        }

        Control ShortcutField(KeyCombo now, Action<KeyCombo> save)
        {
            var box = new ShortcutBox(now, app) { Width = Px(200), Font = Ui.Body(k) };
            box.Changed += combo => { save(combo); app.ApplyShortcuts(); };
            return new FieldHost(box, k);
        }

        LinkLabel Link(string text, Action open)
        {
            var link = new LinkLabel { Text = text, AutoSize = true, Font = Ui.Body(k), Margin = new Padding(Px(4), Px(2), 0, Px(6)), LinkColor = Theme.Green, ActiveLinkColor = Theme.Green, LinkBehavior = LinkBehavior.HoverUnderline, UseMnemonic = false };
            link.LinkClicked += (s, e) => open();
            return link;
        }

        const string KeyHelp = "Bấm vào ô rồi nhấn tổ hợp phím mới, có kèm Ctrl, Alt, Shift hoặc Win. Nhấn Backspace để bỏ phím tắt.";

        // ---- pages ----

        void BasicPage(PageBuilder p)
        {
            p.Title("Cơ bản", "Những thứ thầy cô hay đổi. Màu mực, loại bảng, nét và kiểu chữ chỉnh ngay trên thanh công cụ khi dạy.");
            foreach (var r in SettingsPages.BasicRows) rows[r[0]](p);
        }

        void AdvancedPage(PageBuilder p)
        {
            p.Title("Nâng cao", "Ít khi cần đổi.");
            foreach (var r in SettingsPages.AdvancedRows) rows[r[0]](p);
        }

        /// <summary>How each row of <see cref="SettingsPages"/> is built.</summary>
        Dictionary<string, Action<PageBuilder>> Rows()
        {
            Func<string, string> T = SettingsPages.Title;
            var d = new Dictionary<string, Action<PageBuilder>>();

            // ---- Cơ bản ----
            d["launch"] = p =>
            {
                if (Settings.Packaged)
                {
                    // a Store copy starts with Windows through its startup task, which only Windows Settings can switch on
                    var open = Button("Mở cài đặt Windows", false);
                    open.Click += (s, e) =>
                    {
                        try { Process.Start("ms-settings:startupapps"); }
                        catch (Exception ex) { Log.Write("mở cài đặt khởi động: " + ex.Message); }
                    };
                    p.Row(T("launch"), "Bật “Phấn Trắng” trong Cài đặt Windows › Ứng dụng › Khởi động.", open);
                }
                else p.Row(T("launch"), "Phấn Trắng chờ sẵn ở khay hệ thống mỗi khi bật máy.", Switch(Settings.LaunchAtLogin, v => Settings.LaunchAtLogin = v));
            };
            var layouts = new[] { "compact", "full" };
            d["layout"] = p => p.Row(T("layout"), "Gọn: các nút ít dùng nằm trong nút Thêm.", Pick(new[] { "Gọn", "Đầy đủ" }, Math.Max(0, Array.IndexOf(layouts, Settings.ToolbarLayout)), i =>
            {
                if (layouts[i] != Settings.ToolbarLayout) Usage.Count("bar." + layouts[i]);
                Settings.ToolbarLayout = layouts[i];   // Settings.Changed rebuilds the bar at once
            }));
            var barSizes = new[] { "s", "m", "l", "xl" };
            d["barSize"] = p => p.Row(T("barSize"), null, Pick(new[] { "Nhỏ", "Vừa", "Lớn", "Rất lớn" }, Array.IndexOf(barSizes, Settings.ToolbarSize), i => Settings.ToolbarSize = barSizes[i]));
            d["pointer"] = p =>
            {
                p.Heading(T("pointer"));
                p.Note("Hình và cỡ cả lớp nhìn theo trên màn chiếu. Thử ngay ở cột bên phải.");
                p.Add(new ChoiceGrid(ChoiceGrid.Look.Tiles, Catalog.Pointers, id => Settings.Pointer == id, id => Settings.Pointer = id, k, p.Width, 4, 112,
                    (g, r, id) => Pointers.DrawIcon(g, id, r)));
                Func<string, double> size = id => double.Parse(id, CultureInfo.InvariantCulture);
                p.Add(new ChoiceGrid(ChoiceGrid.Look.Strip, Catalog.PointerSizes, id => Math.Abs(Settings.PointerSize - size(id)) < 0.005, id => Settings.PointerSize = size(id), k, p.Width));
                p.Heading("Khác");
            };
            d["sound"] = p => p.Row(Sounds.SettingTitle, Sounds.SettingNote, Switch(Settings.Sound, v => { Settings.Sound = v; if (v) app.Sounds.StampSound(); }));
            var keys = new[] { "alt", "ctrl", "shift", "off" };
            d["interactKey"] = p => p.Row(T("interactKey"), "Dùng để chuyển slide, mở video như bình thường.", Pick(new[] { "Alt", "Ctrl", "Shift", "Tắt" }, Array.IndexOf(keys, Settings.InteractKey), i => Settings.InteractKey = keys[i]));
            d["toggleKey"] = p => p.Row(T("toggleKey"), KeyHelp, ShortcutField(Settings.ToggleKey, c => Settings.ToggleKey = c));
            d["stats"] = p =>
            {
                p.Row(T("stats"), "Chỉ đếm số máy dùng Phấn Trắng và số lần dùng mỗi công cụ, để biết nên cải thiện gì. Không gửi tên, danh sách lớp, nội dung bài hay tên tệp. Không có mạng thì không gửi gì.", Switch(Settings.UsageStats, v => Settings.UsageStats = v));
                p.Add(Link("Xem chính sách quyền riêng tư", () => { try { Process.Start("https://phantrang.org/quyen-rieng-tu.html"); } catch (Exception ex) { Log.Write("mở chính sách: " + ex.Message); } }));
            };

            // ---- Nâng cao ----
            d["toolbarAlways"] = p => p.Row(T("toolbarAlways"), "Tắt thì thanh ẩn đi khi không dùng; đưa chuột tới chỗ thanh để hiện lại.", Switch(Settings.ToolbarAlways, v => Settings.ToolbarAlways = v));
            d["labels"] = p => p.Row(T("labels"), "Tắt để thanh công cụ gọn hơn.", Switch(Settings.ToolbarLabels, v => Settings.ToolbarLabels = v));
            d["dim"] = p => p.Row(T("dim"), "Thanh công cụ mờ đi để không che nét, buông chuột là hiện lại.", PickNumber(new[] { 0.0, 0.15, 0.3, 0.55 },
                new[] { "Ẩn hẳn", "Rất mờ", "Mờ", "Hơi mờ" }, Settings.ToolbarDim, 2, v => Settings.ToolbarDim = v));
            d["places"] = p =>
            {
                var resetPlace = Button("Đặt lại vị trí", false);
                resetPlace.Click += (s, e) => Settings.ResetPlaces();
                p.Row(T("places"), "Kéo thanh bằng 6 chấm ở đầu thanh, sang cả màn hình khác; kéo khung gõ chữ ở chỗ trống, đổi cỡ ở góc dưới bên phải. Đặt lại để đưa cả hai về chỗ ban đầu.", resetPlace);
            };
            d["quickButton"] = p => p.Row(T("quickButton"), "Khi Phấn Trắng đang tắt, một nút tròn nằm ở góc dưới bên phải. Bấm để bật, kéo để dời chỗ.", Switch(Settings.QuickButton, v => Settings.QuickButton = v));
            d["shadow"] = p => p.Row(T("shadow"), "Giúp viên phấn nổi lên trên slide nhiều chữ.", Switch(Settings.Shadow, v => Settings.Shadow = v));
            d["typeLines"] = p => p.Row(T("typeLines"), "Hiện các dòng kẻ mờ ngang bảng; bấm vào dòng nào thì chữ nằm ngay ngắn trên dòng đó.", Switch(Settings.TypeLines, v => Settings.TypeLines = v));
            d["vanish"] = p => p.Row(T("vanish"), "Nét vẽ bằng công cụ “Vẽ tạm” tự biến mất, không cần lau.", PickNumber(Settings.VanishChoices,
                new[] { "Mất sau 1 giây", "Mất sau 2 giây", "Mất sau 3 giây", "Mất sau 5 giây" }, Settings.VanishSeconds, 1, v => Settings.VanishSeconds = v));
            d["stamps"] = p =>
            {
                p.Heading(T("stamps"));
                p.Note("Chọn những dấu hiện trên thanh công cụ ở chế độ Chấm bài. Bấm vào dấu để bật hoặc tắt; cần giữ ít nhất một dấu.");
                Action<string> flip = id =>
                {
                    var on = Settings.Stamps;
                    if (!on.Contains(id)) on.Add(id);
                    else if (on.Count > 1) on.Remove(id);   // at least one stamp stays
                    Settings.Stamps = on;
                };
                p.Add(new ChoiceGrid(ChoiceGrid.Look.Tiles, Catalog.Stamps, id => Settings.Stamps.Contains(id), flip, k, p.Width, 3, 112,
                    (g, r, id) => StampMark.DrawAt(g, id, new PointF(r.X + r.Width / 2f, r.Y + r.Height / 2f), id == "totlam" ? Math.Min(r.Height * 0.62f, r.Width * 0.36f) : r.Height * 0.95f, 1)).Several());
                p.Heading("Bấm vào slide và phím tắt");
            };
            d["interactKeeps"] = p => p.Row(T("interactKeeps"), "Con trỏ lúc đang giữ phím để bấm vào slide.",
                Pick(new[] { "Hiện con trỏ chuột", "Vẫn giữ viên phấn" }, Settings.InteractKeepsPointer ? 1 : 0, i => Settings.InteractKeepsPointer = i == 1));
            d["boardKey"] = p => p.Row(T("boardKey"), KeyHelp, ShortcutField(Settings.BoardKey, c => Settings.BoardKey = c));
            d["clearKey"] = p => p.Row(T("clearKey"), null, ShortcutField(Settings.ClearKey, c => Settings.ClearKey = c));
            d["reset"] = p =>
            {
                var reset = Button(T("reset") + "…", false);
                reset.Margin = new Padding(0, Px(28), 0, 0);
                reset.Click += (s, e) =>
                {
                    if (MessageBox.Show(this, "Mọi lựa chọn sẽ trở về mặc định. Tuỳ chọn mở cùng Windows giữ nguyên.", "Đặt lại cài đặt?",
                            MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
                    Settings.ResetAll();
                    app.ApplyShortcuts();
                    ShowPage(current);
                };
                p.Add(reset);
                p.Note("Phím tắt khác (Hoàn tác, phóng to, Esc…) xem trong Hướng dẫn › Phím tắt.");
            };
            return d;
        }

        static string VersionText
        {
            get
            {
                var v = typeof(SettingsWindow).Assembly.GetName().Version;
                return v.Major + "." + v.Minor + (v.Build > 0 ? "." + v.Build : "");
            }
        }

        void About(PageBuilder p)
        {
            p.Title("Giới thiệu", null);
            var hero = new Panel { Width = p.Width, Height = Px(120), Margin = new Padding(0, 0, 0, Px(12)) };
            hero.Paint += (s, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                using (var board = new SolidBrush(Theme.Board)) g.FillRectangle(board, 0, 0, hero.Width, hero.Height);
                using (var wood = new Pen(Theme.Frame, Px(8))) g.DrawRectangle(wood, Px(4), Px(4), hero.Width - Px(8), hero.Height - Px(8));
                Draw.Logo(g, new RectangleF(Px(24), Px(28), Px(64), Px(64)));
                using (var f = Fonts.Get("mali", Px(30))) using (var chalk = new SolidBrush(Theme.Chalk)) g.DrawString("Phấn Trắng", f, chalk, Px(104), Px(26));
                using (var f = Fonts.Get("ui", Px(13))) using (var yellow = new SolidBrush(Theme.Yellow)) g.DrawString("Bảng xanh trên mọi màn hình · phiên bản " + VersionText, f, yellow, Px(106), Px(74));
            };
            p.Add(hero);
            p.Note("Bộ công cụ giảng dạy cho thầy cô: chỉ bảng bằng viên phấn, gõ chữ như viết tay lên bảng xanh hay vở ô li, vẽ hình, chấm bài bằng Điểm 10 và Hoa điểm tốt.");
            p.Note("Phát triển bởi Viên Thế Hưng. Mã nguồn mở theo giấy phép MIT.");
            var mail = new LinkLabel { Text = "Góp ý, đề xuất chỉnh sửa: vienhung.work@gmail.com", AutoSize = true, Font = Ui.Body(k), Margin = new Padding(Px(4), Px(2), 0, Px(6)), LinkColor = Theme.Green, ActiveLinkColor = Theme.Green, LinkBehavior = LinkBehavior.HoverUnderline, UseMnemonic = false };
            mail.LinkArea = new LinkArea(mail.Text.IndexOf("vienhung"), "vienhung.work@gmail.com".Length);
            mail.LinkClicked += (s, e) =>
            {
                try { Process.Start("mailto:vienhung.work@gmail.com?subject=" + Uri.EscapeDataString("Góp ý Phấn Trắng " + VersionText)); }
                catch (Exception ex) { Log.Write("mở thư góp ý: " + ex.Message); }
            };
            p.Add(mail);
            const string check = "Kiểm tra bản mới trên Microsoft Store";
            var update = new LinkLabel { Text = "Phiên bản " + VersionText + " · " + check, AutoSize = true, Font = Ui.Body(k), Margin = new Padding(Px(4), Px(2), 0, Px(6)), LinkColor = Theme.Green, ActiveLinkColor = Theme.Green, LinkBehavior = LinkBehavior.HoverUnderline, UseMnemonic = false };
            update.LinkArea = new LinkArea(update.Text.Length - check.Length, check.Length);
            update.LinkClicked += (s, e) => app.CheckForUpdate();   // the same as «Thêm» › Cập nhật; never throws
            p.Add(update);
            p.Add(new BangDenCard("gioi-thieu", p.Width, k, Theme.Cream) { Margin = new Padding(0, Px(10), 0, Px(10)) });
            p.Note("Phông chữ đi kèm (Be Vietnam Pro, Mali, Patrick Hand, Dancing Script, Charm) dùng giấy phép SIL Open Font License, xem thư mục assets\\fonts.");
            var folder = new LinkLabel { Text = "Mở thư mục cài đặt", AutoSize = true, Font = Ui.Body(k), Margin = new Padding(0, Px(8), 0, 0), LinkColor = Theme.Green, ActiveLinkColor = Theme.Green, LinkBehavior = LinkBehavior.HoverUnderline };
            folder.LinkClicked += (s, e) =>
            {
                try { Directory.CreateDirectory(Settings.Dir); Process.Start(Settings.Dir); }
                catch (Exception ex) { Log.Write("mở thư mục cài đặt: " + ex.Message); }
            };
            p.Add(folder);
            var guide = Button("Hướng dẫn sử dụng", true);
            guide.Margin = new Padding(0, Px(16), 0, 0);
            guide.Click += (s, e) => app.ShowGuide();
            p.Add(guide);
        }
    }
}
