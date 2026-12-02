using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;

namespace PhanTrang
{
    /// <summary>Colours of the Phấn Trắng look: chalkboard green, chalk, cream paper, purple ink, red pen.</summary>
    public static class Theme
    {
        public static readonly Color Paper = Color.FromArgb(251, 248, 239);
        public static readonly Color Cream = Color.FromArgb(246, 242, 231);
        public static readonly Color Sidebar = Color.FromArgb(239, 233, 218);
        public static readonly Color Line = Color.FromArgb(227, 218, 196);
        public static readonly Color LineStrong = Color.FromArgb(207, 197, 172);
        public static readonly Color Hover = Color.FromArgb(230, 222, 200);
        public static readonly Color Tray = Color.FromArgb(239, 233, 218);
        public static readonly Color Green = Color.FromArgb(30, 74, 59);
        public static readonly Color GreenSoft = Color.FromArgb(227, 239, 232);
        public static readonly Color Board = Color.FromArgb(36, 83, 63);
        public static readonly Color Ink = Color.FromArgb(31, 29, 25);
        public static readonly Color Text = Color.FromArgb(62, 58, 49);
        public static readonly Color Dim = Color.FromArgb(107, 100, 85);
        public static readonly Color Red = Color.FromArgb(198, 40, 40);
        public static readonly Color Purple = Color.FromArgb(90, 62, 158);
        public static readonly Color Yellow = Color.FromArgb(242, 194, 48);
        public static readonly Color Chalk = Color.FromArgb(244, 241, 230);
        public static readonly Color Wood = Color.FromArgb(217, 169, 91);
        public static readonly Color WoodDark = Color.FromArgb(138, 95, 36);
        public static readonly Color Frame = Color.FromArgb(110, 82, 52);
    }

    /// <summary>The bundled OFL fonts (assets\fonts). Each file is its own collection so a face is never mixed up.</summary>
    public static class Fonts
    {
        static readonly Dictionary<string, FontFamily> families = new Dictionary<string, FontFamily>();
        static readonly List<PrivateFontCollection> keep = new List<PrivateFontCollection>();
        static bool loaded;

        static readonly string[][] Files =
        {
            new[] { "ui", "BeVietnamPro-Regular.ttf" },
            new[] { "uiSemi", "BeVietnamPro-SemiBold.ttf" },
            new[] { "uiBold", "BeVietnamPro-Bold.ttf" },
            new[] { "chalk", "PatrickHand-Regular.ttf" },
            new[] { "mali", "Mali-SemiBold.ttf" },
            new[] { "slant", "DancingScript.ttf" },
            new[] { "brush", "Charm-Bold.ttf" },
            new[] { "print", "BeVietnamPro-Bold.ttf" },
            new[] { "tieuhoc", "PlaywriteVN-Regular.ttf" },   // Playwrite Việt Nam: the primary-school model letters (YC-051)
            new[] { "andika", "Andika-Regular.ttf" },         // Andika: clear print letters for young readers (unmodified: reserved name)
        };

        [System.Runtime.InteropServices.DllImport("gdi32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern int AddFontResourceEx(string path, uint flags, IntPtr reserved);

        public static void Load()
        {
            if (loaded) return;
            loaded = true;
            string dir = Path.Combine(Catalog.AssetsDir, "fonts");
            foreach (var f in Files)
            {
                try
                {
                    string path = Path.Combine(dir, f[1]);
                    if (!File.Exists(path)) continue;
                    // GDI (text boxes, combo boxes, menus) sees the font only through AddFontResourceEx;
                    // GDI+ (everything we paint) through the private collection.
                    AddFontResourceEx(path, 0x10 /* FR_PRIVATE */, IntPtr.Zero);
                    var c = new PrivateFontCollection();
                    c.AddFontFile(path);
                    keep.Add(c);
                    families[f[0]] = c.Families[0];
                }
                catch { }
            }
        }

        public static FontFamily Family(string id)
        {
            Load();
            FontFamily f;
            if (families.TryGetValue(id, out f)) return f;
            if (IsInstalledId(id))
            {
                // a font the teacher installed on this computer (YC-054): used, never copied; gone → the default font
                if (!installedFamilies.TryGetValue(id, out f))
                {
                    try { f = new FontFamily(id.Substring(SysPrefix.Length)); } catch (ArgumentException) { f = null; }
                    installedFamilies[id] = f;
                }
                if (f != null) return f;
                if (families.TryGetValue("mali", out f)) return f;
            }
            return new FontFamily(id == "slant" || id == "brush" ? "Segoe Script" : "Segoe UI");
        }

        // ---- fonts installed on this computer (YC-054, owner 02/12: like Word, use only what the teacher installed) ----

        /// <summary>Prefix of the id of an installed font: "sys:Times New Roman".</summary>
        public const string SysPrefix = "sys:";
        public static bool IsInstalledId(string id) { return id != null && id.StartsWith(SysPrefix, StringComparison.Ordinal) && id.Length > SysPrefix.Length; }
        public static string InstalledId(string familyName) { return SysPrefix + familyName; }
        static readonly Dictionary<string, FontFamily> installedFamilies = new Dictionary<string, FontFamily>();

        /// <summary>True when the id's font can be drawn here: a bundled font, or an installed one still present.</summary>
        public static bool Available(string id)
        {
            Load();
            if (families.ContainsKey(id)) return true;
            if (!IsInstalledId(id)) return false;
            Family(id);
            FontFamily f;
            return installedFamilies.TryGetValue(id, out f) && f != null;
        }

        /// <summary>Letters a font must have to be offered for Vietnamese writing.</summary>
        public const string VietnameseSample = "ăâđêôơưạảấầẩẫậắằẳẵặẹẻẽếềểễệỉịọỏốồổỗộớờởỡợụủứừửữựỳỵỷỹ";

        /// <summary>Icon and symbol fonts that have letters in name only.</summary>
        static readonly string[] NotForText = { "Segoe MDL2 Assets", "Segoe Fluent Icons", "Marlett", "Webdings", "Symbol", "Segoe UI Emoji", "Segoe UI Symbol", "MT Extra", "HoloLens MDL2 Assets", "Segoe Boot Semilight" };

        static List<string> installed;
        static readonly object installedLock = new object();

        /// <summary>
        /// The families installed on this computer that can write Vietnamese, A → Z (built once: ~0.3 s for 136 families
        /// on the dev machine, see the test; <see cref="PrepareInstalled"/> builds it in the background when typing starts).
        /// Icon fonts (Wingdings, Segoe MDL2 …) and vertical "@" faces are left out.
        /// </summary>
        public static List<string> Installed()
        {
            lock (installedLock)
            {
                if (installed != null) return installed;
                var list = new List<string>();
                try
                {
                    using (var all = new InstalledFontCollection())
                        foreach (var fam in all.Families)
                        {
                            string name = fam.Name;
                            if (!OffersText(name)) continue;
                            bool ok = true;
                            try
                            {
                                if (!fam.IsStyleAvailable(FontStyle.Regular) && !fam.IsStyleAvailable(FontStyle.Bold) && !fam.IsStyleAvailable(FontStyle.Italic)) ok = false;
                                else
                                {
                                    var have = RangesOf(fam);   // not the shared cache: this may run off the UI thread
                                    foreach (char c in VietnameseSample) if (!InRanges(have, c)) { ok = false; break; }
                                }
                            }
                            catch { ok = false; }
                            if (ok) list.Add(name);
                        }
                }
                catch { }
                list.Sort(StringComparer.CurrentCultureIgnoreCase);
                installed = list;
                return list;
            }
        }

        /// <summary>True once <see cref="Installed"/> is built (the font list opens without waiting).</summary>
        public static bool InstalledReady { get { return installed != null; } }

        /// <summary>Builds <see cref="Installed"/> on a background thread, once.</summary>
        public static void PrepareInstalled()
        {
            if (installed != null) return;
            System.Threading.ThreadPool.QueueUserWorkItem(_ => { try { Installed(); } catch { } });
        }

        /// <summary>False for the icon fonts and vertical faces, which are never offered.</summary>
        public static bool OffersText(string name)
        {
            if (string.IsNullOrEmpty(name) || name.StartsWith("@")) return false;
            if (name.StartsWith("Wingdings", StringComparison.OrdinalIgnoreCase)) return false;
            return Array.IndexOf(NotForText, name) < 0;
        }

        public static FontStyle StyleFor(FontFamily f)
        {
            if (f.IsStyleAvailable(FontStyle.Regular)) return FontStyle.Regular;
            if (f.IsStyleAvailable(FontStyle.Bold)) return FontStyle.Bold;
            return FontStyle.Italic;
        }

        /// <summary>A font in pixel units. Callers dispose it.</summary>
        public static Font Get(string id, float px)
        {
            var fam = Family(id);
            // The Bold file shares the family name of the Regular one; GDI (window text) only picks it when asked for Bold.
            var style = (id == "uiBold" || id == "print") && fam.IsStyleAvailable(FontStyle.Bold) ? FontStyle.Bold : StyleFor(fam);
            return new Font(fam, px, style, GraphicsUnit.Pixel);
        }

        // ---- glyph coverage, so maths symbols missing from a handwriting font fall back to a symbol font ----

        [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern uint GetFontUnicodeRanges(IntPtr hdc, IntPtr glyphset);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);

        static readonly Dictionary<string, List<int[]>> ranges = new Dictionary<string, List<int[]>>();

        /// <summary>True when the family has a glyph for c (asked from GDI once per family).</summary>
        public static bool Covers(FontFamily fam, char c)
        {
            if (c < 0x80 || char.IsWhiteSpace(c) || char.IsSurrogate(c)) return true;
            List<int[]> list;
            if (!ranges.TryGetValue(fam.Name, out list)) ranges[fam.Name] = list = RangesOf(fam);
            return InRanges(list, c);
        }

        static bool InRanges(List<int[]> list, char c)
        {
            if (list.Count == 0) return true;   // unknown: trust the font
            foreach (var r in list) if (c >= r[0] && c <= r[1]) return true;
            return false;
        }

        /// <summary>The characters the family has, as GDI reports them (no shared state: safe off the UI thread).</summary>
        static List<int[]> RangesOf(FontFamily fam)
        {
            var list = new List<int[]>();
            try
            {
                using (var f = new Font(fam, 32, StyleFor(fam), GraphicsUnit.Pixel))
                {
                    IntPtr dc = CreateCompatibleDC(IntPtr.Zero), hf = f.ToHfont(), old = SelectObject(dc, hf);
                    uint size = GetFontUnicodeRanges(dc, IntPtr.Zero);
                    if (size > 0)
                    {
                        IntPtr buf = System.Runtime.InteropServices.Marshal.AllocHGlobal((int)size);
                        GetFontUnicodeRanges(dc, buf);
                        int count = System.Runtime.InteropServices.Marshal.ReadInt32(buf, 12);
                        for (int i = 0; i < count; i++)
                        {
                            int low = (ushort)System.Runtime.InteropServices.Marshal.ReadInt16(buf, 16 + i * 4);
                            int n = (ushort)System.Runtime.InteropServices.Marshal.ReadInt16(buf, 18 + i * 4);
                            list.Add(new[] { low, low + n - 1 });
                        }
                        System.Runtime.InteropServices.Marshal.FreeHGlobal(buf);
                    }
                    SelectObject(dc, old);
                    DeleteObject(hf);
                    DeleteDC(dc);
                }
            }
            catch { }
            return list;
        }

        [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern uint GetFontData(IntPtr hdc, uint table, uint offset, byte[] buffer, uint length);
        static readonly Dictionary<string, float> xHeights = new Dictionary<string, float>();

        /// <summary>
        /// The height of the small letters (x, a, o …) as a share of the font size: the font's own figure
        /// (OS/2 sxHeight) or, when it has none, measured on the letter x. Used to write on «Vở ô li» (YC-052).
        /// </summary>
        public static float XHeight(FontFamily fam)
        {
            float v;
            if (xHeights.TryGetValue(fam.Name, out v)) return v;
            v = 0;
            var style = StyleFor(fam);
            try
            {
                using (var f = new Font(fam, 64, style, GraphicsUnit.Pixel))
                {
                    IntPtr dc = CreateCompatibleDC(IntPtr.Zero), hf = f.ToHfont(), old = SelectObject(dc, hf);
                    try
                    {
                        const uint Os2 = 0x322F534F;   // "OS/2", as GDI wants the tag
                        uint n = GetFontData(dc, Os2, 0, null, 0);
                        if (n != 0xFFFFFFFF && n >= 88)
                        {
                            var b = new byte[n];
                            GetFontData(dc, Os2, 0, b, n);
                            int version = (b[0] << 8) | b[1], sx = (short)((b[86] << 8) | b[87]);
                            if (version >= 2 && sx > 0) v = sx / (float)fam.GetEmHeight(style);
                        }
                    }
                    finally { SelectObject(dc, old); DeleteObject(hf); DeleteDC(dc); }
                }
            }
            catch { }
            if (v < 0.2f || v > 0.9f) v = MeasuredXHeight(fam, style);
            xHeights[fam.Name] = v;
            return v;
        }

        static float MeasuredXHeight(FontFamily fam, FontStyle style)
        {
            try
            {
                using (var p = new System.Drawing.Drawing2D.GraphicsPath())
                {
                    p.AddString("x", fam, (int)style, 1000, PointF.Empty, StringFormat.GenericTypographic);
                    var r = p.GetBounds();
                    float baseLine = 1000f * fam.GetCellAscent(style) / fam.GetEmHeight(style), h = (baseLine - r.Top) / 1000f;
                    if (h >= 0.2f && h <= 0.9f) return h;
                }
            }
            catch { }
            return 0.5f;
        }

        static FontFamily[] fallbacks;
        /// <summary>Symbol fonts that ship with Windows, tried in order for characters the main font lacks.</summary>
        public static FontFamily[] Fallbacks
        {
            get
            {
                if (fallbacks == null)
                {
                    var list = new List<FontFamily>();
                    foreach (var n in new[] { "Segoe UI Symbol", "Cambria Math", "Segoe UI" })
                        try { list.Add(new FontFamily(n)); } catch { }
                    fallbacks = list.ToArray();
                }
                return fallbacks;
            }
        }
    }

    public static class Catalog
    {
        public static readonly string[][] Pointers =
        {
            new[] { "chalk", "Viên phấn" }, new[] { "ruler", "Thước gỗ" }, new[] { "pen", "Bút mực tím" }, new[] { "laser", "Chấm laser" },
        };

        public static readonly string[][] Inks =
        {
            new[] { "red", "Bút đỏ", "C62828" }, new[] { "white", "Phấn trắng", "F4F1E6" }, new[] { "yellow", "Phấn vàng", "F2C230" },
            new[] { "purple", "Mực tím", "5A3E9E" }, new[] { "blue", "Xanh dương", "1E5AA8" }, new[] { "pink", "Phấn hồng", "F08080" },
            new[] { "black", "Mực đen", "22201C" },
        };

        public static readonly string[][] Shapes =
        {
            new[] { "line", "Đường thẳng" }, new[] { "arrow", "Mũi tên" }, new[] { "rect", "Khung" }, new[] { "ellipse", "Hình tròn" },
        };

        public static readonly string[][] Stamps =
        {
            new[] { "diem10", "Điểm 10" }, new[] { "hoa", "Hoa điểm tốt" }, new[] { "totlam", "Tốt lắm!" },
            new[] { "dung", "Đúng" }, new[] { "sai", "Sai" }, new[] { "sao", "Ngôi sao" },
        };

        public static readonly string[][] Widths =
        {
            new[] { "thin", "Nét mảnh", "0.6" }, new[] { "medium", "Nét vừa", "1" }, new[] { "thick", "Nét đậm", "1.7" },
        };

        public static readonly string[][] Boards =
        {
            new[] { "none", "Tắt bảng" }, new[] { "green", "Bảng xanh" }, new[] { "black", "Bảng đen" }, new[] { "white", "Bảng trắng" },
            new[] { "oli", "Vở ô li" }, new[] { "grid", "Giấy ô vuông" }, new[] { "lines", "Giấy kẻ dòng" },
        };

        /// <summary>Fonts for typing: id, name, group ("tieuhoc" = for primary school, listed first; "khac" = the others).</summary>
        public static readonly string[][] TextFonts =
        {
            new[] { "tieuhoc", "Chữ tiểu học", "tieuhoc" }, new[] { "andika", "Chữ in cho bé", "tieuhoc" }, new[] { "mali", "Tròn tiểu học", "tieuhoc" },
            new[] { "chalk", "Chữ phấn", "khac" }, new[] { "slant", "Nét nghiêng", "khac" }, new[] { "brush", "Bút lông", "khac" }, new[] { "print", "Chữ in rõ", "khac" },
        };

        /// <summary>Text height as a fraction of the screen height.</summary>
        public static readonly string[][] TextSizes =
        {
            new[] { "s", "Nhỏ", "0.034" }, new[] { "m", "Vừa", "0.048" }, new[] { "l", "To", "0.064" }, new[] { "xl", "Rất to", "0.085" },
        };

        /// <summary>
        /// The sizes on «Vở ô li» (YC-052, YC-057): id = how many ô li the small letters are tall, the name in the size list,
        /// the short name in the size box. 1 and 2 ô li are the two sizes of the model letters (cỡ nhỏ, cỡ vừa).
        /// </summary>
        public static readonly string[][] OliSizes =
        {
            new[] { "0.5", "½ ô li", "½ ô li" }, new[] { "1", "1 ô li · cỡ nhỏ", "1 ô li" }, new[] { "2", "2 ô li · cỡ vừa", "2 ô li" }, new[] { "4", "4 ô li", "4 ô li" },
        };

        public static bool IsOliSize(string id) { return Find(OliSizes, id) != null; }

        /// <summary>The ô li size for a size chosen before there was one of its own: Nhỏ 1, Vừa 2, To 2 (it was 3 ô li, gone), Rất to 4.</summary>
        public static string OliSizeFrom(string textSize) { return textSize == "s" ? "1" : textSize == "xl" ? "4" : "2"; }

        /// <summary>How many ô li tall the small letters of an ô li size are (2 if unknown).</summary>
        public static float OliRowsOf(string oliSize)
        {
            return IsOliSize(oliSize) ? float.Parse(oliSize, System.Globalization.CultureInfo.InvariantCulture) : 2;
        }
        public static float OliRows { get { return OliRowsOf(Settings.OliSize); } }

        /// <summary>The ô li size's name: in the size box «2 ô li», in the list «2 ô li · cỡ vừa».</summary>
        public static string OliSizeLabel(string oliSize, bool longForm)
        {
            var row = Find(OliSizes, oliSize) ?? Find(OliSizes, "2");
            return longForm ? row[1] : row[2];
        }

        public static readonly string[][] PointerSizes =
        {
            new[] { "0.09", "Nhỏ" }, new[] { "0.13", "Vừa" }, new[] { "0.17", "Lớn" }, new[] { "0.21", "Rất lớn" },
        };

        /// <summary>The entry of 'list' whose id (first column) is 'id', or null.</summary>
        static string[] Find(string[][] list, string id) { return Array.Find(list, row => row[0] == id); }

        /// <summary>The display name for an id, or the id itself if unknown.</summary>
        public static string Label(string[][] list, string id) { var row = Find(list, id); return row != null ? row[1] : id; }

        /// <summary>The name shown for a typing font: «Chữ tiểu học», or an installed font's own name (YC-054).</summary>
        public static string FontName(string id) { return Fonts.IsInstalledId(id) ? id.Substring(Fonts.SysPrefix.Length) : Label(TextFonts, id); }

        /// <summary>Third column of the entry for 'id' as a number, or 'fallback'.</summary>
        static double Third(string[][] list, string id, double fallback)
        {
            var row = Find(list, id);
            double v;
            return row != null && double.TryParse(row[2], NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : fallback;
        }

        /// <summary>"RRGGBB" to an opaque colour.</summary>
        public static Color Hex(string rgb)
        {
            int v = int.Parse(rgb, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return Color.FromArgb((v >> 16) & 0xFF, (v >> 8) & 0xFF, v & 0xFF);
        }

        public static Color InkColor { get { return InkColorOf(Settings.InkChoice); } }
        public static Color InkColorOf(string choice) { return Hex((Find(Inks, choice) ?? Inks[0])[2]); }

        /// <summary>Chalkboards: dark ink would not show on them.</summary>
        public static bool IsDarkBoard(string board) { return board == "green" || board == "black"; }

        /// <summary>Ink that stays readable: dark ink turns to chalk on a dark board, chalk turns dark on paper.</summary>
        public static Color Readable(Color c, string board)
        {
            int brightness = (c.R * 299 + c.G * 587 + c.B * 114) / 1000;   // perceived lightness, 0–255
            if (IsDarkBoard(board)) return brightness < 70 ? Theme.Chalk : c;
            return board != "none" && brightness > 225 ? Theme.Ink : c;
        }

        public static double WidthFactor { get { return WidthFactorOf(Settings.PenWidth); } }
        public static double WidthFactorOf(string width) { return Third(Widths, width, 1); }

        public static double TextSizeFraction { get { return Third(TextSizes, Settings.TextSize, 0.048); } }

        /// <summary>The assets folder next to the exe (or one level up, when running from a build folder).</summary>
        public static string AssetsDir
        {
            get
            {
                // tools that draw with the app's code from outside it (Store screenshots, tests) say where the assets are
                string given = Environment.GetEnvironmentVariable("PHANTRANG_ASSETS");
                if (!string.IsNullOrEmpty(given) && Directory.Exists(given)) return Path.GetFullPath(given);
                string home = Path.GetDirectoryName(System.Windows.Forms.Application.ExecutablePath);
                string beside = Path.Combine(home, "assets"), above = Path.GetFullPath(Path.Combine(home, "..", "assets"));
                return Directory.Exists(beside) || !Directory.Exists(above) ? beside : above;
            }
        }
    }
}
