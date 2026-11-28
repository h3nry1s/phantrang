using System;
using System.Linq;

namespace PhanTrang
{
    /// <summary>
    /// What the Settings window shows, as on the design the owner approved (27/11): three pages (Cơ bản · Nâng cao · Giới thiệu)
    /// and, for the first two, their rows in order (id, title, the caidat.ini keys the row changes, one short line of help or "").
    /// The window builds each page from these lists, the tests read them.
    /// Ink colour, default board, pen width, typing font and size are changed on the bar or in the typing panel only
    /// (<see cref="ElsewhereKeys"/>); no ini key was removed.
    /// </summary>
    public static class SettingsPages
    {
        public const string Basic = "basic", Advanced = "advanced", About = "about";

        /// <summary>id, title in the rail.</summary>
        public static readonly string[][] Pages =
        {
            new[] { Basic, "Cơ bản" },
            new[] { Advanced, "Nâng cao" },
            new[] { About, "Giới thiệu" },
        };

        /// <summary>The line under each page title.</summary>
        public static string Subtitle(string page)
        {
            return page == Basic ? "Những thứ thầy cô hay đổi. Mở đầu ở trang này." : page == Advanced ? "Ít khi cần đổi." : "Phiên bản, cập nhật, hướng dẫn.";
        }

        /// <summary>The rows of «Cơ bản», the page Settings opens on; «Thử ngay» is shown beside this page only.</summary>
        public static readonly string[][] BasicRows =
        {
            new[] { "launch", "Mở cùng Windows", "", "" },                          // the Run key, or Windows Settings for a Store copy
            new[] { "layout", "Thanh công cụ", "toolbarLayout", "Gọn: nút ít dùng nằm trong Thêm" },
            new[] { "barSize", "Cỡ thanh công cụ", "toolbarSize", "" },
            new[] { "pointer", "Con trỏ Chỉ", "pointer", "Hình và cỡ con trỏ cả lớp nhìn theo" },
            new[] { "pointerSize", "Cỡ con trỏ Chỉ", "pointerSize", "" },
            new[] { "sound", Sounds.SettingTitle, "sound", "" },
            new[] { "interactKey", "Giữ phím để bấm vào slide", "interactKey", "" },
            new[] { "toggleKey", "Phím bật / tắt Phấn Trắng", "key.toggle", "" },
            new[] { "stats", "Gửi số liệu ẩn danh", "usageStats", "Không gửi tên, bài hay nét vẽ." },   // + link «Xem chính sách»
        };

        /// <summary>The rows of «Nâng cao»; «Đặt lại toàn bộ cài đặt» stays last.</summary>
        public static readonly string[][] AdvancedRows =
        {
            new[] { "toolbarAlways", "Luôn hiện thanh công cụ", "toolbarAlways", "" },
            new[] { "labels", "Chữ dưới mỗi nút", "toolbarLabels", "" },
            new[] { "dim", "Thanh mờ khi đang viết", "toolbarDim", "" },
            new[] { "shadow", "Đổ bóng dưới con trỏ", "shadow", "" },
            new[] { "typeLines", "Kẻ dòng khi gõ chữ", "typeLines", "" },
            new[] { "vanish", "Vẽ tạm biến mất sau", "vanish", "" },
            new[] { "stamps", "Dấu hiện ở Chấm bài", "stamps", "" },                // help: how many are on («6 dấu»)
            new[] { "boardKey", "Phím mở / đóng bảng", "key.board", "" },
            new[] { "clearKey", "Phím xoá hết nét", "key.clear", "" },
            new[] { "interactKeeps", "Con trỏ khi giữ phím", "interactKeeps", "" },
            new[] { "quickButton", "Nút bật nhanh ở góc màn hình", "quickButton", "" },
            new[] { "autoUpdate", "Tự cập nhật", "autoUpdate", "Tải bản mới ngầm, cài khi tắt app" },   // only a Store copy (YC-036)
            new[] { "places", "Đặt lại vị trí thanh", "toolbarX toolbarY toolbarScreen typeX typeY typeSize", "" },
            new[] { "reset", "Đặt lại toàn bộ cài đặt", "", "Mở cùng Windows giữ nguyên" },
        };

        /// <summary>Settings no longer in this window: changed where they are used (bar «Màu», «Bảng ⌄», typing panel).</summary>
        public static readonly string[] ElsewhereKeys = { "ink", "board", "penWidth", "textFont", "textSize" };

        public static string[][] RowsOf(string page)
        {
            return page == Basic ? BasicRows : page == Advanced ? AdvancedRows : new string[0][];
        }

        static string[] Find(string row)
        {
            var r = BasicRows.Concat(AdvancedRows).FirstOrDefault(x => x[0] == row);
            if (r == null) throw new ArgumentException("không có hàng " + row);
            return r;
        }

        public static string Title(string row) { return Find(row)[1]; }

        /// <summary>The one line of help under a row's title, or null.</summary>
        public static string Help(string row) { string h = Find(row)[3]; return h.Length == 0 ? null : h; }

        /// <summary>
        /// The page for an id, also the seven of earlier versions (--page=pointer and the like still work):
        /// general, pointer, keys → Cơ bản; board, grade → Nâng cao; lesson (gone) → Cơ bản; about → Giới thiệu.
        /// Anything else → Cơ bản.
        /// </summary>
        public static string Resolve(string id)
        {
            switch (id)
            {
                case Basic: case Advanced: case About: return id;
                case "board": case "grade": return Advanced;
                default: return Basic;   // general, pointer, keys, lesson, unknown
            }
        }
    }
}
