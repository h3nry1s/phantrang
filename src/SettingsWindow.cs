using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace PhanTrang
{
    /// <summary>
    /// Settings as on the design approved 27/11: a rail with three pages (Cơ bản · Nâng cao · Giới thiệu, see <see cref="SettingsPages"/>),
    /// short rows with at most one line of help, and «Thử ngay» on the right of «Cơ bản» only.
    /// </summary>
    class SettingsWindow : Form
    {
        /// <summary>Adds the parts of a page top to bottom. Rows added one after another share one card.</summary>
        sealed class PageBuilder
        {
            readonly FlowLayoutPanel flow;
            readonly float k;
            public SettingsCard Card;
            public readonly int Width;

            public PageBuilder(FlowLayoutPanel flow, float k, int width) { this.flow = flow; this.k = k; Width = width; }

            int Px(double v) { return (int)Math.Round(v * k); }

            public void Add(Control c) { Card = null; flow.Controls.Add(c); }

            public void Title(string text, string sub) { Add(new PageHeader(text, sub, Width, k) { Margin = Padding.Empty }); }

            public void Row(string title, string desc, Control control, string link = null, Action open = null)
            {
                if (Card == null)
                {
                    Card = new SettingsCard(Width, k) { Margin = Padding.Empty };
                    flow.Controls.Add(Card);
                }
                Card.AddRow(title, desc, control, link, open);
            }
        }

        readonly TeacherApp app;
        readonly Panel sidebar = new Panel(), body = new Panel();
        readonly TryPanel tryIt;
        Panel tryColumn, tryHeading;
        FlowLayoutPanel page;
        readonly List<RailItem> railItems = new List<RailItem>();
        readonly Dictionary<string, Action<PageBuilder>> fills, rows;
        readonly float k;
        string current = SettingsPages.Basic;
        int builtFor = -1;

        public SettingsWindow(TeacherApp app)
        {
            this.app = app;
            k = DeviceDpi / 96f;
            fills = new Dictionary<string, Action<PageBuilder>> { { SettingsPages.Basic, BasicPage }, { SettingsPages.Advanced, AdvancedPage }, { SettingsPages.About, About } };
            rows = Rows();

            Text = "Phấn Trắng – Cài đặt";
            AutoScaleMode = AutoScaleMode.None;
            Font = Ui.Body(k);
            BackColor = Theme.Cream;
            ForeColor = Theme.Ink;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(Px(1120), Px(720));
            MinimumSize = new Size(Px(960), Px(560));
            FitScreen(Screen.FromPoint(Cursor.Position).WorkingArea);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch (ArgumentException) { }

            tryIt = new TryPanel(app) { Dock = DockStyle.Fill };
            body.Dock = DockStyle.Fill;
            body.AutoScroll = true;
            body.BackColor = Theme.Cream;
            Controls.Add(body);
            Controls.Add(tryColumn = TryColumn());
            Controls.Add(Sidebar());
            FitTryColumn();
            Resize += (s, e) => FitTryColumn();
            ShowPage(current);
            body.Resize += (s, e) => { if (Math.Abs(body.Width - builtFor) > 2) ShowPage(current); };   // rows span the page width
            FormClosed += (s, e) => tryIt.Shutdown();
            HandleCreated += (s, e) => Ui.PaperCaption(Handle);
        }

        int Px(double v) { return (int)Math.Round(v * k); }

        /// <summary>The width of the rows: the page less its margins and a scroll bar's room, so a scroll bar never moves them.</summary>
        int ColumnWidth { get { return Math.Max(Px(420), body.Width - Px(64) - SystemInformation.VerticalScrollBarWidth); } }

        const string TryHint = "Di chuột vào ô dưới để xem con trỏ Chỉ, cỡ thanh công cụ.";

        /// <summary>Never wider or taller than the screen's working area (a 1024 px projector, YC-038).</summary>
        void FitScreen(Rectangle area)
        {
            Size = new Size(Math.Min(Width, area.Width), Math.Min(Height, area.Height));
        }

        /// <summary>
        /// «Thử ngay» is 300 px when the window has room and shrinks down to 180 px on a narrow screen (1024 px leaves it 188 px),
        /// so the rows keep the width they need for one line of help (YC-038). Its hint wraps onto as many lines as it needs.
        /// </summary>
        public static int TryColumnWidth(int clientWidth, float k)
        {
            Func<int, int> px = v => (int)Math.Round(v * k);
            return Math.Max(px(180), Math.Min(px(300), clientWidth - px(220) - px(600)));
        }

        void FitTryColumn()
        {
            if (tryColumn == null) return;
            int w = TryColumnWidth(ClientSize.Width, k);
            if (tryColumn.Width != w) tryColumn.Width = w;
            using (var f = Ui.Caption(k))
            {
                int h = Math.Max(Px(72), Px(28) + Ui.Measure(TryHint, f, w - tryColumn.Padding.Horizontal, true).Height + Px(4));
                if (tryHeading.Height != h) tryHeading.Height = h;
            }
            tryHeading.Invalidate();
        }

        /// <summary>The right column of «Cơ bản»: green, a heading, one line on what to do, and the try-it board (YC-022).</summary>
        Panel TryColumn()
        {
            var column = new Panel { Dock = DockStyle.Right, Width = Px(300), Padding = new Padding(Px(18), Px(18), Px(18), Px(18)), BackColor = Theme.Board };
            var heading = tryHeading = new Panel { Dock = DockStyle.Top, Height = Px(72), BackColor = Theme.Board };
            heading.Paint += (s, e) =>
            {
                using (var f = Fonts.Get("uiBold", Px(16))) Ui.Text(e.Graphics, "Thử ngay", f, Theme.Chalk, new Rectangle(0, 0, heading.Width, Px(24)), TextFormatFlags.Left);
                using (var f = Ui.Caption(k))
                    Ui.Text(e.Graphics, TryHint, f, Color.FromArgb(201, 219, 209),
                        new Rectangle(0, Px(28), heading.Width, heading.Height - Px(28)), TextFormatFlags.Left | TextFormatFlags.WordBreak);
            };
            column.Controls.Add(tryIt);
            column.Controls.Add(heading);
            return column;
        }

        /// <summary>The left rail: the name, then the three pages.</summary>
        Panel Sidebar()
        {
            sidebar.Dock = DockStyle.Left;
            sidebar.Width = Px(220);
            sidebar.BackColor = Theme.Sidebar;
            sidebar.Padding = new Padding(Px(12), Px(16), Px(12), Px(14));

            var brand = new Panel { Dock = DockStyle.Top, Height = Px(52), BackColor = sidebar.BackColor };
            brand.Paint += (s, e) =>
            {
                Draw.Logo(e.Graphics, new RectangleF(Px(6), Px(4), Px(30), Px(30)));
                using (var f = Fonts.Get("uiBold", Px(17)))
                    Ui.Text(e.Graphics, "Phấn Trắng", f, Theme.Ink, new Rectangle(Px(44), Px(4), brand.Width - Px(44), Px(30)), TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            };

            var list = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = sidebar.BackColor };
            foreach (var p in SettingsPages.Pages)
            {
                string id = p[0];
                var item = new RailItem(p[1], k) { Width = Px(196), Margin = new Padding(0, 0, 0, Px(4)), Tag = id, BackColor = sidebar.BackColor };
                item.Click += (s, e) => ShowPage(id);
                railItems.Add(item);
                list.Controls.Add(item);
            }

            sidebar.Controls.Add(list);
            sidebar.Controls.Add(brand);
            return sidebar;
        }

        /// <summary>
        /// Shows a page; the ids of earlier versions (pointer, keys, board…) open the page that has those rows now.
        /// The page always starts at the top: the scroll position goes back to 0 before the new rows are placed,
        /// otherwise a page opened while scrolled lands lower and leaves an empty band above it that grows each time.
        /// </summary>
        public void ShowPage(string id)
        {
            current = SettingsPages.Resolve(id);
            foreach (var item in railItems) item.Selected = (string)item.Tag == current;
            if (tryColumn != null) tryColumn.Visible = current == SettingsPages.Basic;   // «Thử ngay» belongs to the pointer on «Cơ bản»
            body.SuspendLayout();
            foreach (var old in body.Controls.Cast<Control>().ToList()) old.Dispose();
            body.Controls.Clear();
            body.AutoScrollPosition = Point.Empty;
            body.AutoScrollMinSize = Size.Empty;
            builtFor = body.Width;
            page = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Location = new Point(Px(32), Px(22)), BackColor = Theme.Cream, Padding = new Padding(0, 0, 0, Px(22)), Margin = Padding.Empty,
            };
            body.Controls.Add(page);
            fills[current](new PageBuilder(page, k, ColumnWidth));
            body.ResumeLayout();
            body.AutoScrollPosition = Point.Empty;
        }

        // ---- controls for rows ----

        ToggleSwitch Switch(bool value, Action<bool> set) { var s = new ToggleSwitch(value, k) { Size = new Size(Px(44), Px(26)) }; s.Toggled += set; return s; }

        SegmentedPick Segments(string[] labels, int selected, Action<int> set) { return new SegmentedPick(labels, selected, set, k); }

        /// <summary>Segments for numeric choices, matching the stored value to the nearest one.</summary>
        SegmentedPick SegmentsNumber(double[] values, string[] labels, double now, int fallback, Action<double> set)
        {
            int i = Array.FindIndex(values, v => Math.Abs(v - now) < 0.01);
            return Segments(labels, i < 0 ? fallback : i, j => set(values[j]));
        }

        Control ShortcutField(KeyCombo now, Action<KeyCombo> save)
        {
            var box = new ShortcutBox(now, app) { Font = Fonts.Get("ui", 13.5f * k) };
            box.Changed += combo => { save(combo); app.ApplyShortcuts(); };
            var host = new FieldHost(box, k);
            host.Size = new Size(Px(140), Px(32));
            box.Width = host.Width - Px(20);
            box.Location = new Point(Px(10), (host.Height - box.Height) / 2);
            return host;
        }

        ChipButton Chip(string text, Action click) { var b = new ChipButton(text, k); b.Click += (s, e) => click(); return b; }

        static void Open(string target, string what)
        {
            try { Process.Start(target); }
            catch (Exception ex) { Log.Write("mở " + what + ": " + ex.Message); }
        }

        // ---- pages ----

        void BasicPage(PageBuilder p)
        {
            p.Title("Cơ bản", SettingsPages.Subtitle(SettingsPages.Basic));
            foreach (var r in SettingsPages.BasicRows) rows[r[0]](p);
        }

        void AdvancedPage(PageBuilder p)
        {
            p.Title("Nâng cao", SettingsPages.Subtitle(SettingsPages.Advanced));
            foreach (var r in SettingsPages.AdvancedRows) rows[r[0]](p);
        }

        /// <summary>How each row of <see cref="SettingsPages"/> is built.</summary>
        Dictionary<string, Action<PageBuilder>> Rows()
        {
            Func<string, string> T = SettingsPages.Title, H = SettingsPages.Help;
            var d = new Dictionary<string, Action<PageBuilder>>();

            // ---- Cơ bản ----
            d["launch"] = p =>
            {
                // a Store copy starts with Windows through its startup task, which only Windows Settings can switch on
                if (Settings.Packaged) p.Row(T("launch"), "Bật trong Cài đặt Windows › Khởi động", Chip("Mở", () => Open("ms-settings:startupapps", "cài đặt khởi động")));
                else p.Row(T("launch"), H("launch"), Switch(Settings.LaunchAtLogin, v => Settings.LaunchAtLogin = v));
            };
            var layouts = new[] { "compact", "full" };
            d["layout"] = p => p.Row(T("layout"), H("layout"), Segments(new[] { "Gọn", "Đầy đủ" }, Math.Max(0, Array.IndexOf(layouts, Settings.ToolbarLayout)), i =>
            {
                if (layouts[i] != Settings.ToolbarLayout) Usage.Count("bar." + layouts[i]);
                Settings.ToolbarLayout = layouts[i];   // Settings.Changed rebuilds the bar at once
            }));
            var barSizes = new[] { "s", "m", "l", "xl" };
            d["barSize"] = p => p.Row(T("barSize"), H("barSize"), Segments(new[] { "Nhỏ", "Vừa", "Lớn", "Rất lớn" }, Array.IndexOf(barSizes, Settings.ToolbarSize), i => Settings.ToolbarSize = barSizes[i]));
            var pointers = Catalog.Pointers.Select(x => x[0]).ToArray();
            d["pointer"] = p => p.Row(T("pointer"), H("pointer"), Segments(new[] { "Phấn", "Thước", "Bút", "Laser" }, Array.IndexOf(pointers, Settings.Pointer), i => Settings.Pointer = pointers[i]));
            Func<string, double> size = id => double.Parse(id, CultureInfo.InvariantCulture);
            d["pointerSize"] = p => p.Row(T("pointerSize"), H("pointerSize"), SegmentsNumber(Catalog.PointerSizes.Select(x => size(x[0])).ToArray(),
                Catalog.PointerSizes.Select(x => x[1]).ToArray(), Settings.PointerSize, 1, v => Settings.PointerSize = v));
            d["sound"] = p => p.Row(T("sound"), H("sound"), Switch(Settings.Sound, v => { Settings.Sound = v; if (v) app.Sounds.StampSound(); }));
            var keys = new[] { "alt", "ctrl", "shift", "off" };
            d["interactKey"] = p => p.Row(T("interactKey"), H("interactKey"), Segments(new[] { "Alt", "Ctrl", "Shift", "Tắt" }, Array.IndexOf(keys, Settings.InteractKey), i => Settings.InteractKey = keys[i]));
            d["toggleKey"] = p => p.Row(T("toggleKey"), H("toggleKey"), ShortcutField(Settings.ToggleKey, c => Settings.ToggleKey = c));
            d["stats"] = p => p.Row(T("stats"), H("stats"), Switch(Settings.UsageStats, v => Settings.UsageStats = v),
                "Xem chính sách", () => Open("https://phantrang.org/quyen-rieng-tu.html", "chính sách"));

            // ---- Nâng cao ----
            d["toolbarAlways"] = p => p.Row(T("toolbarAlways"), H("toolbarAlways"), Switch(Settings.ToolbarAlways, v => Settings.ToolbarAlways = v));
            var screenModes = SettingsPages.ScreensChoices.Select(c => c[0]).ToArray();
            d["toolbarScreens"] = p => p.Row(T("toolbarScreens"), H("toolbarScreens"), Segments(SettingsPages.ScreensChoices.Select(c => c[1]).ToArray(),
                Math.Max(0, Array.IndexOf(screenModes, Settings.ToolbarScreens)), i => Settings.ToolbarScreens = screenModes[i]));   // while on: the app arranges the bars at once
            d["labels"] = p => p.Row(T("labels"), H("labels"), Switch(Settings.ToolbarLabels, v => Settings.ToolbarLabels = v));
            d["dim"] = p => p.Row(T("dim"), H("dim"), SegmentsNumber(new[] { 0.0, 0.15, 0.3, 0.55 }, new[] { "Ẩn", "Rất mờ", "Mờ", "Hơi mờ" }, Settings.ToolbarDim, 2, v => Settings.ToolbarDim = v));
            d["shadow"] = p => p.Row(T("shadow"), H("shadow"), Switch(Settings.Shadow, v => Settings.Shadow = v));
            d["typeLines"] = p => p.Row(T("typeLines"), H("typeLines"), Switch(Settings.TypeLines, v => Settings.TypeLines = v));
            d["vanish"] = p => p.Row(T("vanish"), H("vanish"), SegmentsNumber(Settings.VanishChoices,
                Settings.VanishChoices.Select(s => s.ToString(CultureInfo.InvariantCulture) + " giây").ToArray(), Settings.VanishSeconds, 1, v => Settings.VanishSeconds = v));
            d["stamps"] = p =>
            {
                var choose = new ChipButton("Chọn…", k);
                p.Row(T("stamps"), StampCount(), choose);
                var card = p.Card;
                choose.Click += (s, e) => ChooseStamps(choose, () => card.SetDesc(choose, StampCount()));
            };
            d["boardKey"] = p => p.Row(T("boardKey"), H("boardKey"), ShortcutField(Settings.BoardKey, c => Settings.BoardKey = c));
            d["clearKey"] = p => p.Row(T("clearKey"), H("clearKey"), ShortcutField(Settings.ClearKey, c => Settings.ClearKey = c));
            d["interactKeeps"] = p => p.Row(T("interactKeeps"), H("interactKeeps"),
                Segments(new[] { "Chuột", "Viên phấn" }, Settings.InteractKeepsPointer ? 1 : 0, i => Settings.InteractKeepsPointer = i == 1));
            d["quickButton"] = p => p.Row(T("quickButton"), H("quickButton"), Switch(Settings.QuickButton, v => Settings.QuickButton = v));
            d["autoUpdate"] = p => p.Row(T("autoUpdate"), H("autoUpdate"), Switch(Settings.AutoUpdate, v => Settings.AutoUpdate = v));
            d["places"] = p => p.Row(T("places"), H("places"), Chip("Đặt lại", Settings.ResetPlaces));
            d["reset"] = p => p.Row(T("reset"), H("reset"), Chip("Đặt lại…", () =>
            {
                if (MessageBox.Show(this, "Mọi lựa chọn sẽ trở về mặc định. Tuỳ chọn mở cùng Windows giữ nguyên.", "Đặt lại cài đặt?",
                        MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
                Settings.ResetAll();
                app.ApplyShortcuts();
                ShowPage(current);
            }));
            return d;
        }

        static string StampCount() { return Settings.Stamps.Count + " dấu"; }

        /// <summary>«Chọn…» of «Dấu hiện ở Chấm bài»: the stamps as tiles in a small box under the button; at least one stays on.</summary>
        void ChooseStamps(Control under, Action changed)
        {
            Action<string> flip = id =>
            {
                var on = Settings.Stamps;
                if (!on.Contains(id)) on.Add(id);
                else if (on.Count > 1) on.Remove(id);   // at least one stamp stays
                Settings.Stamps = on;
                changed();
            };
            int width = Px(420);
            var grid = new ChoiceGrid(ChoiceGrid.Look.Tiles, Catalog.Stamps, id => Settings.Stamps.Contains(id), flip, k, width, 3, 104,
                (g, r, id) => StampMark.DrawAt(g, id, new PointF(r.X + r.Width / 2f, r.Y + r.Height / 2f), id == "totlam" ? Math.Min(r.Height * 0.62f, r.Width * 0.36f) : r.Height * 0.95f, 1)).Several();
            grid.Location = new Point(Px(14), Px(14));
            grid.Margin = Padding.Empty;
            var box = new Form
            {
                FormBorderStyle = FormBorderStyle.FixedToolWindow, Text = "Dấu hiện ở Chấm bài", ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
                BackColor = Theme.Cream, ClientSize = new Size(width + Px(28), grid.Height + Px(28)), MaximizeBox = false, MinimizeBox = false, KeyPreview = true,
            };
            box.Controls.Add(grid);
            var at = under.PointToScreen(new Point(under.Width, under.Height + Px(6)));
            var screen = Screen.FromControl(this).WorkingArea;
            box.Location = new Point(Math.Max(screen.Left, Math.Min(at.X - box.Width, screen.Right - box.Width)), Math.Max(screen.Top, Math.Min(at.Y, screen.Bottom - box.Height)));
            box.KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape || e.KeyCode == Keys.Enter) box.Close(); };
            box.Deactivate += (s, e) => box.Close();
            box.Show(this);
        }

        static string VersionText
        {
            get
            {
                var v = typeof(SettingsWindow).Assembly.GetName().Version;
                return v.Major + "." + v.Minor + (v.Build > 0 ? "." + v.Build : "");
            }
        }

        /// <summary>The settings folder as the teacher would type it (%APPDATA%\PhanTrang) when it is under AppData.</summary>
        static string FolderText
        {
            get
            {
                string dir = Settings.Dir ?? "", appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                return appData.Length > 0 && dir.StartsWith(appData, StringComparison.OrdinalIgnoreCase) ? "%APPDATA%" + dir.Substring(appData.Length) : dir;
            }
        }

        void About(PageBuilder p)
        {
            p.Title("Giới thiệu", SettingsPages.Subtitle(SettingsPages.About));
            p.Row("Phấn Trắng " + VersionText, "Miễn phí, không quảng cáo", Chip("Kiểm tra bản mới", app.CheckForUpdate));   // the same as «Thêm» › Cập nhật; never throws
            p.Row("Hướng dẫn", "Thanh công cụ, Lớp học, phóng to, nhiều màn hình", Chip("Mở", app.ShowGuide));
            p.Row("Thư mục cài đặt", FolderText, Chip("Mở", () =>
            {
                try { Directory.CreateDirectory(Settings.Dir); Process.Start(Settings.Dir); }
                catch (Exception ex) { Log.Write("mở thư mục cài đặt: " + ex.Message); }
            }));
            p.Add(new BangDenCard("gioi-thieu", p.Width, k, Theme.Cream) { Margin = new Padding(0, Px(12), 0, 0) });
        }
    }
}
