using System;
using System.Collections.Generic;
using System.Linq;

namespace PhanTrang
{
    /// <summary>What the toolbar shows, read from the app at one moment (so the layout can be built and tested without a screen).</summary>
    public sealed class BarState
    {
        public string Tool = "mouse", Pen = "draw", ShapeKind = "arrow", InkHex = "#FFFFFF", Pointer = "chalk", StampKind = "";
        public IList<string> Stamps = new string[0];
        /// <summary>Thu gọn: only the modes and the switch.</summary>
        public bool Collapsed;
        /// <summary>The full bar, every tool showing (the compact one, with «Thêm», when false).</summary>
        public bool Full;
        public bool CanUndo, CanRedo, HasInk;
        public bool OnBoard, OnFirst = true, OnLast = true;
        public string Board = "none", BoardLabel = "Bảng", PageLabel = "1 / 1";
        /// <summary>" · Ctrl+…" after the tips, or "".</summary>
        public string BoardKey = "", ClearKey = "";
        /// <summary>
        /// The zoom group shows: − · % · +, and the hand while zoomed in. On the board it zooms the page; on the screen
        /// + takes a still picture of it first (<see cref="Frozen"/>).
        /// </summary>
        public bool Zoomable;
        public float Zoom = 1;
        /// <summary>The screen is a still picture being zoomed: «Thoát phóng» shows.</summary>
        public bool Frozen;
        /// <summary>The class being taught ("6A"), or null when there is no class yet: the «Lớp học» button names it.</summary>
        public string ClassName;
        /// <summary>Seconds left on a running countdown (a badge on «Lớp học»), or -1.</summary>
        public double TimerLeft = -1;
    }

    /// <summary>
    /// The toolbar's buttons. The compact bar keeps what is used every lesson (Chuột, Chỉ, Viết, Gõ chữ, Vẽ tay ▾, Khăn lau,
    /// Màu, Hoàn tác, Bảng, «Lớp học», «Thêm», Tắt); the rest is one or two clicks away under «Thêm». Thu gọn is a
    /// double-click on the grip (and the tray menu). Nothing is removed.
    /// </summary>
    public static class BarLayout
    {
        /// <summary>Ids of the buttons in the «Thêm» row start with this, so a use from there can be counted.</summary>
        public const string FromMore = "x:";

        public static readonly string[] Pens = { "draw", "hl", "vanish" };

        public static bool IsPen(string tool) { return tool == "draw" || tool == "vanish" || tool == "hl"; }

        /// <summary>Four modes: Chuột (normal mouse, ink stays), Chỉ, Viết, Chấm bài.</summary>
        public static string ModeOf(string tool)
        {
            switch (tool)
            {
                case "mouse": return "mouse";
                case "pointer": return "point";
                case "stamp": return "grade";
                default: return "write";
            }
        }

        static string PenLabel(string pen) { return pen == "hl" ? "Dạ quang" : pen == "vanish" ? "Vẽ tạm" : "Vẽ tay"; }

        static ToolButton Btn(string id, string icon, string label, bool on = false) { return new ToolButton { Id = id, Icon = icon, Label = label, On = on }; }

        static ToolButton Small(string id, string icon, string label, string tip, bool off = false)
        {
            return new ToolButton { Id = id, Icon = icon, Label = label, Tip = tip, IconOnly = true, Off = off };
        }

        static ToolButton Sized(ToolButton b, int width) { b.Width = width; return b; }

        /// <summary>The countdown and the three class activities of the «Lớp học» row: id, label, tip.</summary>
        public static readonly string[][] ClassTools =
        {
            new[] { "timer", "Đếm ngược", "Đồng hồ đếm ngược, hết giờ có chuông" },
            new[] { "picker", "Gọi tên", "Gọi tên ngẫu nhiên từ danh sách lớp" },
            new[] { "groups", "Chia nhóm", "Chia lớp thành nhóm ngẫu nhiên" },
            new[] { "contest", "Thi đua", "Bảng điểm thi đua giữa các tổ, nhóm" },
        };

        /// <summary>The geometry instruments of the «Lớp học» row: id, icon, label, tip.</summary>
        public static readonly string[][] Instruments =
        {
            new[] { "ruler", "ruler", "Thước kẻ", "Kéo để dời, núm vàng để xoay. Vẽ sát mép thước thành đường thẳng" },
            new[] { "protractor", "protractor", "Đo góc", "Thước đo góc: núm vàng để xoay" },
            new[] { "set45", "setsquare", "Ê-ke 45°", "Ê-ke vuông cân" },
            new[] { "set30", "setsquare", "Ê-ke 30°", "Ê-ke 30° – 60°" },
            new[] { "compass", "compass", "Com-pa", "Kéo đầu phấn để vẽ cung tròn, kéo chân để mở rộng" },
        };

        /// <summary>The first button of the «Lớp học» row: «Đang dạy · Lớp 6A ⌄», it opens the class menu.</summary>
        public const string ClassPick = "class:pick";

        /// <summary>
        /// The row that must stay open after a press of the bar (the toolbar closes its row on any choice), or null.
        /// «Đang dạy · Lớp 6A ⌄» only opens the class menu: the «Lớp học» row stays, so after picking 6C the teacher
        /// still has Gọi tên, Chia nhóm, Thi đua under the hand (YC-028).
        /// </summary>
        public static string RowToKeep(string pressed)
        {
            return pressed == "more:" + ClassPick ? "class" : null;
        }

        /// <summary>The «Lớp học» button's label: «Lớp 6A» (a name already starting with «Lớp» stays), «Lớp học» when there is no class.</summary>
        public static string ClassLabel(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "Lớp học";
            name = name.Trim().Normalize(System.Text.NormalizationForm.FormC);
            return name.StartsWith("Lớp", StringComparison.OrdinalIgnoreCase) ? name : "Lớp " + name;
        }

        /// <summary>The countdown badge, "04:59" (minutes up to 99); null when no countdown runs (negative seconds).</summary>
        public static string Badge(double seconds)
        {
            if (seconds < 0 || double.IsNaN(seconds)) return null;
            int s = Math.Max(0, (int)Math.Ceiling(Math.Min(seconds, 99 * 60 + 59) - 1e-6));
            return string.Format("{0:00}:{1:00}", s / 60, s % 60);
        }

        /// <summary>The chalk-yellow «Lớp học» button: the class being taught, ⌄, and the countdown badge while one runs.</summary>
        static ToolButton ClassButton(BarState s, int width)
        {
            return new ToolButton
            {
                Id = "class", Icon = "class", Label = ClassLabel(s.ClassName), OpensMenu = true, Split = true, Width = width, Accent = true,
                Badge = Badge(s.TimerLeft),
                Tip = (s.ClassName == null ? "" : "Đang dạy " + ClassLabel(s.ClassName) + " · ") + "Đếm ngược, gọi tên, chia nhóm, thi đua, thước kẻ, com-pa…",
            };
        }

        /// <summary>
        /// The «Lớp học» row: «Đang dạy · Lớp 6A ⌄» (the class menu), the four activities with big icons, then the five
        /// instruments. 'on' says which are out (an open card, an instrument on the screen), by id ("timer", "ruler").
        /// </summary>
        public static List<ToolButton> ClassRow(string className, Func<string, bool> on)
        {
            var row = new List<ToolButton>
            {
                new ToolButton
                {
                    Id = ClassPick, Icon = "picker", Label = "Đang dạy · " + (string.IsNullOrWhiteSpace(className) ? "Chưa có lớp" : ClassLabel(className)),
                    Inline = true, Split = true, OpensMenu = true, Tip = "Đổi lớp, thêm lớp, sửa danh sách tên",
                },
                ToolButton.Line(),
            };
            row.AddRange(ClassTools.Select(t => new ToolButton { Id = "class:" + t[0], Icon = t[0], Label = t[1], Tip = t[2], Width = 92, Big = true, On = on != null && on(t[0]) }));
            row.Add(ToolButton.Line());
            row.AddRange(Instruments.Select(t => new ToolButton { Id = "class:" + t[0], Icon = t[1], Label = t[2], Tip = t[3], Width = 80, On = on != null && on(t[0]) }));
            return row;
        }

        /// <summary>A double-click on the bar's grip: «Mở rộng» when the bar is collapsed, else «Thu gọn».</summary>
        public static string GripPress(IList<ToolButton> bar)
        {
            return bar != null && bar.Any(b => b.Id == "expand") ? "expand" : "collapse";
        }

        public static List<ToolButton> Bar(BarState s)
        {
            string tool = s.Tool, mode = ModeOf(tool);
            var row = new List<ToolButton>();
            foreach (var m in new[]
            {
                new[] { "mouse", "Chuột", "Chuột thường: bấm vào slide, nét vẽ vẫn giữ" },
                new[] { "point", "Chỉ", "Chỉ bảng bằng viên phấn" },
                new[] { "write", "Viết", "Gõ chữ, vẽ, tô dạ quang, vẽ hình" },
                new[] { "grade", "Chấm bài", "Đóng dấu Điểm 10, Hoa điểm tốt…" },
            })
            {
                // compact: Chấm bài lives under «Thêm», its tab shows only while it is in use
                if (m[0] == "grade" && !s.Full && mode != "grade") continue;
                row.Add(new ToolButton { Id = "mode:" + m[0], Icon = "mode:" + m[0], Label = m[1], Tip = mode == m[0] ? null : m[2], Inline = true, Group = "modes", On = mode == m[0] });
            }

            var power = Small("exit", "power", "Tắt Phấn Trắng", "Tắt Phấn Trắng · Esc");
            row.Add(ToolButton.Line());
            if (s.Collapsed)
            {
                row.Add(Small("expand", "expand", "Mở rộng", "Hiện đủ thanh công cụ"));
                row.Add(power);
                return row;
            }

            if (mode == "point")
                foreach (var p in Catalog.Pointers) { var b = Btn("look:" + p[0], "pointer:" + p[0], p[1], p[0] == s.Pointer); b.Width = 76; row.Add(b); }
            else if (mode == "grade")
            {
                foreach (var st in Catalog.Stamps.Where(st => s.Stamps.Contains(st[0])))
                {
                    var b = Btn("stamp:" + st[0], "stamp:" + st[0], st[1], st[0] == s.StampKind);
                    b.Width = st[0] == "totlam" || st[0] == "hoa" ? 96 : 78;
                    row.Add(b);
                }
            }
            else if (s.Full)
            {
                // the "Viết" tools (also shown, none selected, in Chuột mode: one click goes back to drawing)
                row.Add(Btn("tool:type", "type", "Gõ chữ", tool == "type"));
                row.Add(Btn("tool:draw", "draw", "Vẽ tay", tool == "draw"));
                row.Add(Btn("tool:vanish", "vanish", "Vẽ tạm", tool == "vanish"));
                row.Add(Btn("tool:hl", "hl", "Dạ quang", tool == "hl"));
                var shapes = Btn("tool:shape", "shape:" + s.ShapeKind, "Hình", tool == "shape"); shapes.Split = true; row.Add(shapes);
                row.Add(Btn("tool:eraser", "eraser", "Khăn lau", tool == "eraser"));
                if (s.OnBoard)   // pictures belong on the board, never on top of a slide
                    row.Add(new ToolButton { Id = "tool:image", Icon = "image", Label = "Ảnh", On = tool == "image", Split = true, Tip = "Chọn, kéo, xoay ảnh trên bảng" });
            }
            else
            {
                row.Add(Btn("tool:type", "type", "Gõ chữ", tool == "type"));
                // one button for the three pens: it shows the pen in hand (or the last one), ⌄ picks another
                string pen = IsPen(tool) ? tool : IsPen(s.Pen) ? s.Pen : "draw";
                var pens = Btn("tool:" + pen, pen, PenLabel(pen), tool == pen); pens.Split = true; row.Add(pens);
                row.Add(Btn("tool:eraser", "eraser", "Khăn lau", tool == "eraser"));
            }

            if (mode != "point")
            {
                row.Add(ToolButton.Line());
                row.Add(new ToolButton { Id = "color", Icon = "color:" + s.InkHex, Label = "Màu", Split = true, OpensMenu = true });
            }

            row.Add(ToolButton.Line());
            row.Add(Small("undo", "undo", "Hoàn tác", "Hoàn tác · Ctrl+Z", !s.CanUndo));
            if (s.Full)
            {
                row.Add(Small("redo", "redo", "Làm lại", "Làm lại · Ctrl+Y", !s.CanRedo));
                row.Add(Small("clear", "clear", "Xoá bảng", "Xoá hết nét (Hoàn tác để lấy lại)" + s.ClearKey, !s.HasInk));
                row.Add(ToolButton.Line());
                row.Add(ClassButton(s, 74));
            }

            row.Add(ToolButton.Line());
            row.Add(new ToolButton
            {
                Id = "board", Icon = "board:" + s.Board, Label = s.OnBoard ? s.BoardLabel : "Bảng",
                Inline = true, Split = true, Group = "board", Tip = (s.OnBoard ? "Tắt bảng" : "Mở bảng") + s.BoardKey,
            });
            if (s.OnBoard)
            {
                row.Add(new ToolButton { Id = "prev", Icon = "prev", Label = "Trang trước", Tip = "Trang trước", IconOnly = true, Group = "board", Off = s.OnFirst, Width = 36 });
                row.Add(new ToolButton { Id = "page", Icon = "page", Label = s.PageLabel, Group = "board", Width = 52 });
                row.Add(s.OnLast
                    ? new ToolButton { Id = "next", Icon = "plus", Label = "Trang mới", Tip = s.HasInk ? "Thêm trang mới" : "Viết lên trang này rồi mới thêm trang", IconOnly = true, Group = "board", Off = !s.HasInk, Width = 36 }
                    : new ToolButton { Id = "next", Icon = "next", Label = "Trang sau", Tip = "Trang sau", IconOnly = true, Group = "board", Width = 36 });
            }
            if (s.Zoomable) row.AddRange(ZoomButtons(s));

            if (!s.Full)
            {
                // «Lớp học» stands out on the compact bar, right before «Thêm» (its yellow sets it apart, no divider needed:
                // the bar still fits 1440 px with the zoom group); Thu gọn is a double-click on the grip
                row.Add(ClassButton(s, 74));
                // lit while one of its tools is in hand, so the tool in use is never hidden
                row.Add(new ToolButton { Id = "extra", Icon = "more", Label = "Thêm", OpensMenu = true, Split = true, On = tool == "shape" || tool == "image", Tip = "Hình, ảnh, chấm bài, làm lại…" });
                row.Add(ToolButton.Line());
                row.Add(power);
                return row;
            }

            row.Add(ToolButton.Line());
            row.Add(Small("collapse", "collapse", "Thu gọn", "Thu gọn thanh công cụ · bấm đúp 6 chấm"));
            row.Add(power);
            return row;
        }

        /// <summary>The group of the zoom buttons (like the page buttons, they steer what is shown and are not counted as tools).</summary>
        public const string ZoomGroup = "zoom";

        /// <summary>
        /// The zoom group, right after the page buttons (on the screen, after the board chip): − · 150% · + (− off at
        /// 100 %, + off at 400 %, the % back to 100 %), and «Kéo trang» (the hand) while zoomed in, for touch screens
        /// and pens that have no wheel. On the screen + freezes it first; back at 100 % (−, %, «Thoát phóng», Esc) the
        /// live screen returns and what was drawn on the picture is gone.
        /// </summary>
        public static List<ToolButton> ZoomButtons(BarState s)
        {
            bool zoomed = s.Zoom > View.MinZoom + 1e-4f;
            bool screen = !s.OnBoard && !s.Frozen;   // the live screen: + takes its picture
            // narrow buttons; no divider: the gap kept between filled backgrounds (Toolbar.Places) sets the tinted group off the green board chip
            var row = new List<ToolButton>
            {
                new ToolButton { Id = "zoom:out", Icon = "zoomout", Label = "Thu nhỏ", Tip = "Thu nhỏ · Ctrl+lăn chuột", IconOnly = true, Group = ZoomGroup, Off = !zoomed, Width = 32 },
                new ToolButton { Id = "zoom:reset", Icon = "percent", Label = ZoomControl.Percent(s.Zoom), Tip = !zoomed ? null : s.Frozen ? "100% · bấm để thoát phóng" : "100% · bấm để về cỡ thường", TextOnly = true, Group = ZoomGroup, Width = 52 },
                new ToolButton
                {
                    Id = "zoom:in", Icon = "zoomin", Label = screen ? "Phóng màn hình" : "Phóng to",
                    Tip = screen ? "Chụp lại màn hình đang chiếu để phóng to và khoanh vẽ" : "Phóng to · Ctrl+lăn chuột",
                    IconOnly = true, Group = ZoomGroup, Off = s.Zoom >= View.MaxZoom - 1e-4f, Width = 32,
                },
            };
            if (zoomed) row.Add(new ToolButton { Id = "tool:pan", Icon = "hand", Label = "Kéo trang", Tip = "Kéo trang", IconOnly = true, Group = ZoomGroup, On = s.Tool == "pan", Width = 32 });
            if (s.Frozen) row.Add(new ToolButton { Id = "zoom:exit", Icon = "zoomexit", Label = "Thoát phóng", Tip = "Về màn hình thật, bỏ nét đã vẽ · Esc", Group = ZoomGroup, Width = 84 });
            return row;
        }

        /// <summary>The «Thêm» row: Chấm bài · Hình ▸ · Ảnh ▸ (on the board) · Làm lại · Xoá bảng · Cập nhật («Lớp học» has its own button).</summary>
        public static List<ToolButton> More(BarState s)
        {
            string tool = s.Tool;
            var row = new List<ToolButton>
            {
                new ToolButton { Id = FromMore + "mode:grade", Icon = "mode:grade", Label = "Chấm bài", On = tool == "stamp", Width = 80, Tip = "Đóng dấu Điểm 10, Hoa điểm tốt…" },
                ToolButton.Line(),
                new ToolButton { Id = FromMore + "tool:shape", Icon = "shape:" + s.ShapeKind, Label = "Hình", On = tool == "shape", Split = true, Width = 84 },
            };
            if (s.OnBoard)   // pictures belong on the board, never on top of a slide
                row.Add(new ToolButton { Id = FromMore + "tool:image", Icon = "image", Label = "Ảnh", On = tool == "image", Split = true, Width = 84, Tip = "Chọn, kéo, xoay ảnh trên bảng" });
            row.Add(ToolButton.Line());
            row.Add(new ToolButton { Id = FromMore + "redo", Icon = "redo", Label = "Làm lại", Off = !s.CanRedo, Width = 76, Tip = "Làm lại · Ctrl+Y" });
            row.Add(new ToolButton { Id = FromMore + "clear", Icon = "clear", Label = "Xoá bảng", Off = !s.HasInk, Width = 80, Tip = "Xoá hết nét (Hoàn tác để lấy lại)" + s.ClearKey });
            row.Add(ToolButton.Line());
            row.Add(new ToolButton { Id = FromMore + "update", Icon = "update", Label = "Cập nhật", Width = 80, Tip = "Kiểm tra và cài bản mới của Phấn Trắng từ Microsoft Store" });
            return row;
        }

        /// <summary>The ⌄ of «Vẽ tay»: Bút, Dạ quang, Vẽ tạm.</summary>
        public static List<ToolButton> PenChoices(BarState s)
        {
            return new List<ToolButton>
            {
                Sized(Btn("pen:draw", "draw", "Bút", s.Tool == "draw"), 76),
                Sized(Btn("pen:hl", "hl", "Dạ quang", s.Tool == "hl"), 80),
                Sized(Btn("pen:vanish", "vanish", "Vẽ tạm", s.Tool == "vanish"), 76),
            };
        }

        /// <summary>The button a row of choices opens above when that row has no button of its own on the bar.</summary>
        public static string ParentOf(string choices)
        {
            switch (choices)
            {
                case "lesson": return "board";
                case "tool:shape":
                case "tool:image": return "extra";
                default: return null;
            }
        }

        /// <summary>
        /// A press from the «Thêm» row ("x:tool:shape", or "more:x:class" for its ⌄) becomes the ordinary one
        /// ("tool:shape", "more:class"); 'count' is then the usage key ("more.shape"), otherwise null.
        /// </summary>
        public static string Unwrap(string id, out string count)
        {
            count = null;
            if (id == null) return null;
            bool menu = id.StartsWith("more:", StringComparison.Ordinal);
            string rest = menu ? id.Substring(5) : id;
            if (!rest.StartsWith(FromMore, StringComparison.Ordinal)) return id;
            rest = rest.Substring(FromMore.Length);
            count = "more." + rest.Substring(rest.LastIndexOf(':') + 1);
            return menu ? "more:" + rest : rest;
        }

        /// <summary>
        /// The usage key of a press on the bar (after <see cref="Unwrap"/>): Hoàn tác, Làm lại, Xoá, a colour, page back or
        /// on, and «Thêm» being opened (not closed). Null for the rest. Only the bar's buttons count, not Ctrl+Z or the tray.
        /// </summary>
        public static string PressKey(string id, string openChoices)
        {
            if (id == null) return null;
            switch (id)
            {
                case "undo": return "undo";
                case "redo": return "redo";
                case "clear": return "clear";
                case "prev": return "page.prev";
                case "next": return "page.next";
                case "more:extra": return openChoices == "extra" ? null : "more.open";
            }
            return id.StartsWith("color:", StringComparison.Ordinal) ? "color" : null;
        }
    }

    /// <summary>The toolbar's buttons and what they do.</summary>
    sealed partial class TeacherApp
    {
        /// <summary>The tools of the "Viết" mode; the last one used is picked up again when the mode is chosen.</summary>
        static readonly string[] WritingTools = { "type", "draw", "vanish", "hl", "shape", "eraser", "image" };

        static string ModeOf(string tool) { return BarLayout.ModeOf(tool); }

        static bool IsPen(string tool) { return BarLayout.IsPen(tool); }

        static ToolButton Btn(string id, string icon, string label, bool on = false) { return new ToolButton { Id = id, Icon = icon, Label = label, On = on }; }

        /// <summary>The pen the "Vẽ tay" button shows when none is in hand: the last one used in this run.</summary>
        string penKind;
        string Pen { get { return penKind ?? (IsPen(Settings.WriteTool) ? Settings.WriteTool : "draw"); } }

        /// <summary>Compact bar (with «Thêm», the default) or the full one, as chosen in Cài đặt › Cơ bản.</summary>
        bool FullBar { get { return Settings.ToolbarLayout == "full"; } }

        static string WithKey(KeyCombo k) { return k.IsNone ? "" : " · " + k.Display.Replace(" + ", "+"); }

        string InkHex { get { var ink = Catalog.Inks.FirstOrDefault(c => c[0] == Settings.InkChoice) ?? Catalog.Inks[0]; return ink[2]; } }

        /// <summary>What the bar shows right now.</summary>
        BarState BarNow()
        {
            var book = Stage.Book;
            return new BarState
            {
                Tool = Settings.Tool, Pen = Pen, ShapeKind = Settings.ShapeKind, InkHex = InkHex,
                Pointer = Settings.Pointer, StampKind = Settings.StampKind, Stamps = Settings.Stamps,
                Collapsed = collapsed, Full = FullBar,
                CanUndo = Stage.CanUndo, CanRedo = Stage.CanRedo, HasInk = Stage.HasInk,
                OnBoard = book.OnBoard, Board = Stage.Board, BoardLabel = Catalog.Label(Catalog.Boards, Stage.Board),
                PageLabel = book.PageLabel, OnFirst = book.OnFirst, OnLast = book.OnLast,
                BoardKey = WithKey(Settings.BoardKey), ClearKey = WithKey(Settings.ClearKey),
                Zoomable = true, Zoom = book.Zoomable ? zoom.Zoom : 1, Frozen = book.Frozen != null,
                ClassName = ClassOnBar(), TimerLeft = TimerLeft,
            };
        }

        List<ToolButton> MainButtons() { return BarLayout.Bar(BarNow()); }

        static string BoardShortName(string id, string fallback)
        {
            switch (id)
            {
                case "green": return "Xanh";
                case "black": return "Đen";
                case "white": return "Trắng";
                case "oli": return "Ô li";
                case "grid": return "Ô vuông";
                case "lines": return "Kẻ dòng";
                default: return fallback;
            }
        }

        static ToolButton Sized(ToolButton b, int width) { b.Width = width; return b; }

        List<ToolButton> ChoiceButtons(string id)
        {
            switch (id)
            {
                case "extra": return BarLayout.More(BarNow());
                case "tool:draw":
                case "tool:hl":
                case "tool:vanish":
                    return BarLayout.PenChoices(BarNow());
                case "tool:shape":
                    return Catalog.Shapes.Select(s => Sized(Btn("shape:" + s[0], "shape:" + s[0], s[1], s[0] == Settings.ShapeKind), 92)).ToList();
                case "color":
                    var inks = Catalog.Inks.Select(c => Sized(Btn("color:" + c[0], "color:" + c[2], c[1], c[0] == Settings.InkChoice), 74)).ToList();
                    inks.Add(ToolButton.Line());
                    inks.AddRange(Catalog.Widths.Select(w => Sized(Btn("width:" + w[0], "width:" + w[0], w[1], w[0] == Settings.PenWidth), 70)));
                    return inks;
                case "board":
                    // the six boards; switching the board off is the chip itself, lessons have their own small row
                    var boards = Catalog.Boards.Skip(1).Select(b => Sized(Btn("board:" + b[0], "swatch:" + b[0], BoardShortName(b[0], b[1]), b[0] == Stage.Board), 72)).ToList();
                    boards.Add(ToolButton.Line());
                    boards.Add(new ToolButton { Id = "lesson", Icon = "newlesson", Label = "Bài giảng", Split = true, OpensMenu = true, Width = 96 });
                    return boards;
                case "tool:image":
                    bool chosen = Stage.Pictures.Chosen != null;
                    return new List<ToolButton>
                    {
                        new ToolButton { Id = "image:add", Icon = "addimage", Label = "Thêm ảnh", Width = 80 },
                        new ToolButton { Id = "image:left", Icon = "rotl", Label = "Xoay trái", Width = 80, Off = !chosen },
                        new ToolButton { Id = "image:right", Icon = "rotr", Label = "Xoay phải", Width = 80, Off = !chosen },
                        new ToolButton { Id = "image:delete", Icon = "clear", Label = "Xoá ảnh", Width = 76, Off = !chosen },
                    };
                case "class": return ClassChoices();
                case "lesson":
                    bool any = Stage.Book.HasLesson;
                    return new List<ToolButton>
                    {
                        new ToolButton { Id = "lesson:new", Icon = "newlesson", Label = "Bài mới", Width = 76 },
                        new ToolButton { Id = "image:add", Icon = "addimage", Label = "Thêm ảnh", Width = 80 },
                        new ToolButton { Id = "lesson:pdf", Icon = "pdf", Label = "Xuất PDF", Width = 76, Off = !any, Tip = "Cả bài giảng thành một tệp PDF để in hoặc gửi" },
                        new ToolButton { Id = "lesson:images", Icon = "image", Label = "Xuất ảnh", Width = 76, Off = !any },
                    };
            }
            return new List<ToolButton>();
        }

        void SetTool(string tool)
        {
            // on the frozen screen there is nothing to click through to: the plain mouse is the hand that moves the picture
            if (tool == "mouse" && Stage.Book.Frozen != null) tool = "pan";
            if (tool != Settings.Tool) Usage.Count("tool." + tool);
            if (tool == "pan" && Settings.Tool != "pan") toolBeforePan = Settings.Tool;
            if (WritingTools.Contains(tool)) Settings.WriteTool = tool;
            if (IsPen(tool)) penKind = tool;
            Settings.Tool = tool;
            if (tool == "type") OpenTyping(); else CloseTyping();
            UpdateInput();
        }

        void OnToolbar(string id)
        {
            string countKey;
            id = BarLayout.Unwrap(id, out countKey);   // a press from the «Thêm» row: counted, then handled like the bar's own button
            if (countKey != null) Usage.Count(countKey);
            string pressKey = BarLayout.PressKey(id, toolbar.OpenChoices);
            if (pressKey != null) Usage.Count(pressKey);
            string keepRow = BarLayout.RowToKeep(id);   // the toolbar closes its row on any choice; some presses keep it (YC-028)
            if (keepRow != null && toolbar.OpenChoices != keepRow) toolbar.ToggleChoices(keepRow);
            if (id == "more:" + BarLayout.ClassPick) { ShowClassPicker(); return; }   // «Đang dạy · Lớp 6A ⌄»: the class menu, the «Lớp học» row stays
            if (id == "more:class" && toolbar.OpenChoices != "class") Usage.Count("bar.class");   // the «Lớp học» row opens
            int colon = id.IndexOf(':');
            string kind = colon < 0 ? id : id.Substring(0, colon), arg = colon < 0 ? "" : id.Substring(colon + 1);
            if (kind == "more") { toolbar.ToggleChoices(arg); return; }
            string before = Settings.Tool;
            Do(kind, arg, id);
            if (Settings.Tool != before) Coach(Settings.Tool);
        }

        /// <summary>A one-line tip above the bar after switching tools, the first three times for each tool.</summary>
        void Coach(string tool)
        {
            string[][] tip;
            switch (tool)
            {
                case "mouse": tip = new[] { new[] { "Chuột thường:", "bấm vào slide như bình thường" }, new[] { "Viết hoặc Chỉ", "để dùng lại phấn" } }; break;
                case "pointer": tip = new[] { new[] { "Bấm", "để chạm cho cả lớp nhìn" }, new[] { "Giữ " + (Settings.InteractName ?? "Alt"), "để bấm vào slide" } }; break;
                case "type": tip = new[] { new[] { "Bấm", "vào chỗ muốn viết rồi gõ" }, new[] { "Enter", "xuống dòng" } }; break;
                case "draw":
                case "hl": tip = new[] { new[] { "Kéo", "để vẽ" }, new[] { "Bấm lại nút này", "để về chuột thường" } }; break;
                case "vanish": tip = new[] { new[] { "Kéo", "để vẽ, nét tự mất sau " + Settings.VanishSeconds + " giây" }, new[] { "Bấm lại nút này", "để về chuột thường" } }; break;
                case "shape": tip = new[] { new[] { "Kéo", "để vẽ hình" }, new[] { "Giữ Shift", "để vẽ thẳng hoặc vẽ đều" } }; break;
                case "eraser": tip = new[] { new[] { "Kéo", "qua nét cần lau" }, new[] { "Ctrl+Z", "để lấy lại" } }; break;
                case "image": tip = new[] { new[] { "Kéo ảnh", "để di chuyển" }, new[] { "Kéo nút tròn", "để xoay" }, new[] { "Kéo góc", "để phóng to" } }; break;
                case "stamp": tip = new[] { new[] { "Bấm", "vào bài để đóng dấu" }, new[] { "Chọn dấu", "ở thanh bên dưới" } }; break;
                case "pan": tip = new[] { new[] { "Kéo", "để dời trang" }, new[] { "Bấm số %", "để về 100%" } }; break;
                default: return;
            }
            if (Settings.HintSeen(tool) >= 3) return;
            Settings.MarkHint(tool);
            toolbar.Coach(tip);
        }

        void Do(string kind, string arg, string id)
        {
            switch (kind)
            {
                case "mode":
                    toolbar.CloseChoices();
                    if (arg == "mouse") SetTool("mouse");
                    else if (arg == "point") SetTool("pointer");
                    else if (arg == "grade") SetTool("stamp");
                    else
                    {
                        string w = WritingTools.Contains(Settings.WriteTool) ? Settings.WriteTool : "type";
                        if (w == "image" && !Stage.Book.OnBoard) w = "type";
                        SetTool(w);
                    }
                    return;
                case "tool":
                    toolbar.CloseChoices();
                    // the hand again: back to what was in hand before it
                    if (arg == "pan" && Settings.Tool == "pan") { SetTool(toolBeforePan ?? "pointer"); return; }
                    // clicking the pen already in hand puts it down: back to the normal mouse, the ink stays
                    SetTool(IsPen(arg) && Settings.Tool == arg ? "mouse" : arg);
                    if (arg == "image" && !Stage.Current.Marks.OfType<PictureMark>().Any()) AddImage();   // nothing to arrange yet: pick one
                    return;
                case "pen": if (IsPen(arg)) SetTool(arg); return;   // from the ⌄ of «Vẽ tay»: always takes that pen
                case "look": Settings.Pointer = arg; SetTool("pointer"); return;
                case "shape": Settings.ShapeKind = arg; SetTool("shape"); return;
                case "stamp": Settings.StampKind = arg; SetTool("stamp"); return;
                case "color":
                    Settings.InkChoice = arg;
                    if (Settings.Tool == "mouse" || Settings.Tool == "pointer") SetTool(Settings.WriteTool);
                    return;
                case "width": Settings.PenWidth = arg; return;
                case "board": if (arg.Length > 0) SetBoard(arg); else ToggleBoard(); return;
                case "image":
                    if (arg == "add") AddImage();
                    else
                    {
                        if (arg == "left") Stage.Pictures.Turn(-90);
                        else if (arg == "right") Stage.Pictures.Turn(90);
                        else if (arg == "delete") Stage.Pictures.Delete();
                        Refresh();
                    }
                    return;
                case "class": toolbar.CloseChoices(); ClassTool(arg); return;
                case "zoom": ZoomButton(arg); return;
                case "lesson":
                    if (arg == "new") NewLesson();
                    else if (arg == "pdf") ExportPdf();
                    else if (arg == "images") ExportImages();
                    return;
            }
            switch (id)
            {
                case "undo": Stage.Undo(); Refresh(); break;
                case "redo": Stage.Redo(); Refresh(); break;
                case "clear": ClearInk(); break;
                case "prev": Stage.PrevPage(); RefreshTyping(); Refresh(); break;
                case "next": Stage.NextPage(); RefreshTyping(); Refresh(); break;
                case "collapse": collapsed = true; CloseTyping(); Refresh(); break;
                case "expand": collapsed = false; if (Settings.Tool == "type") OpenTyping(); Refresh(); break;
                case "exit": TurnOff(); break;
                case "update": toolbar.CloseChoices(); CheckForUpdate(); break;
            }
        }

        /// <summary>Thu gọn / Mở rộng from the tray menu (on the bar: double-click its grip).</summary>
        void ToggleCollapse() { OnToolbar(collapsed ? "expand" : "collapse"); toolbar.Rebuild(); }

        void SetBoard(string kind)
        {
            if (kind != "none" && kind != Stage.Board) Usage.Count("board." + kind);
            ExitFreeze();   // the board replaces the frozen screen: its picture and marks go
            if (kind == "none" && Settings.Tool == "image") SetTool("pointer");
            if (kind != "none") Settings.BoardKind = kind;
            Stage.SetBoard(kind);
            RefreshTyping();
            Refresh();
        }

        void ToggleBoard()
        {
            if (!on) TurnOn();
            if (!on) return;
            SetBoard(Stage.Book.OnBoard ? "none" : (Stage.Book.PageBoard ?? Settings.BoardKind));
        }
    }
}
