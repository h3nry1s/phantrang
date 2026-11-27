using System;
using System.Linq;

namespace PhanTrang
{
    /// <summary>
    /// What the Settings window shows: three pages (Cơ bản · Nâng cao · Giới thiệu) and, for the first two, their rows in
    /// order (id, title, the caidat.ini keys the row changes). The window builds each page from these lists, the tests read them.
    /// Ink colour, default board, pen width, typing font and size are changed on the bar or in the typing panel only
    /// (<see cref="ElsewhereKeys"/>); no ini key was removed.
    /// </summary>
    public static class SettingsPages
    {
        public const string Basic = "basic", Advanced = "advanced", About = "about";

        /// <summary>id, title in the sidebar, icon.</summary>
        public static readonly string[][] Pages =
        {
            new[] { Basic, "Cơ bản", "gear" },
            new[] { Advanced, "Nâng cao", "keyboard" },
            new[] { About, "Giới thiệu", "info" },
        };

        /// <summary>The rows of «Cơ bản», the page Settings opens on; «Thử ngay» is shown beside this page only.</summary>
        public static readonly string[][] BasicRows =
        {
            new[] { "launch", "Mở cùng Windows", "" },                              // the Run key, or Windows Settings for a Store copy
            new[] { "layout", "Thanh công cụ", "toolbarLayout" },
            new[] { "barSize", "Cỡ thanh công cụ", "toolbarSize" },
            new[] { "pointer", "Con trỏ Chỉ", "pointer pointerSize" },
            new[] { "sound", Sounds.SettingTitle, "sound" },
            new[] { "interactKey", "Giữ phím này rồi bấm vào slide", "interactKey" },
            new[] { "toggleKey", "Phím bật / tắt Phấn Trắng", "key.toggle" },
            new[] { "stats", "Gửi số liệu sử dụng ẩn danh", "usageStats" },
        };

        /// <summary>The rows of «Nâng cao»; «Đặt lại toàn bộ cài đặt» stays last.</summary>
        public static readonly string[][] AdvancedRows =
        {
            new[] { "toolbarAlways", "Luôn hiện thanh công cụ", "toolbarAlways" },
            new[] { "labels", "Chữ dưới mỗi nút", "toolbarLabels" },
            new[] { "dim", "Khi đang viết, vẽ", "toolbarDim" },
            new[] { "places", "Vị trí thanh công cụ và khung gõ chữ", "toolbarX toolbarY toolbarScreen typeX typeY typeSize" },
            new[] { "quickButton", "Nút bật nhanh ở góc màn hình", "quickButton" },
            new[] { "shadow", "Đổ bóng dưới con trỏ", "shadow" },
            new[] { "typeLines", "Kẻ dòng khi gõ chữ", "typeLines" },
            new[] { "vanish", "Vẽ tạm", "vanish" },
            new[] { "stamps", "Dấu ở chế độ Chấm bài", "stamps" },
            new[] { "interactKeeps", "Khi đang giữ phím", "interactKeeps" },
            new[] { "boardKey", "Phím mở / đóng bảng", "key.board" },
            new[] { "clearKey", "Phím xoá hết nét", "key.clear" },
            new[] { "reset", "Đặt lại toàn bộ cài đặt", "" },
        };

        /// <summary>Settings no longer in this window: changed where they are used (bar «Màu», «Bảng ⌄», typing panel).</summary>
        public static readonly string[] ElsewhereKeys = { "ink", "board", "penWidth", "textFont", "textSize" };

        public static string[][] RowsOf(string page)
        {
            return page == Basic ? BasicRows : page == Advanced ? AdvancedRows : new string[0][];
        }

        public static string Title(string row)
        {
            var r = BasicRows.Concat(AdvancedRows).FirstOrDefault(x => x[0] == row);
            if (r == null) throw new ArgumentException("không có hàng " + row);
            return r[1];
        }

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
