using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace PhanTrang
{
    /// <summary>
    /// The class list: the pupils' names, read from a text file, a CSV or an Excel sheet, or typed one per line.
    /// Kept only on this computer, one file per class (see <see cref="ClassBook"/>), never sent anywhere.
    /// </summary>
    public static class ClassRoster
    {
        public const int MaxNames = 300, MaxNameLength = 60;
        const long MaxFileBytes = 20L << 20;

        /// <summary>The single list of the versions before classes (%APPDATA%\PhanTrang\danh-sach-lop.txt); moved into the first class.</summary>
        public static string SavedPath { get { return Path.Combine(Settings.Dir, "danh-sach-lop.txt"); } }

        /// <summary>The names of the class being taught (empty if there is none yet).</summary>
        public static List<string> Load() { return ClassBook.Names(); }

        /// <summary>Saves the names into the class being taught (a first class «Lớp của tôi» is made if there is none).</summary>
        public static void Save(IList<string> names) { ClassBook.SaveNames(names); }

        /// <summary>One name per line: blank lines, numbering ("1.", "02)", "3 -") and repeated spaces are removed; duplicates stay (two pupils may share a name).</summary>
        public static List<string> Clean(IEnumerable<string> lines)
        {
            var list = new List<string>();
            if (lines == null) return list;
            foreach (var raw in lines)
            {
                if (raw == null) continue;
                string s = Regex.Replace(raw.Replace('\t', ' '), @"\s+", " ").Trim().Trim('﻿').TrimStart('#').Trim();   // '#' starts a note line in a class file
                s = Regex.Replace(s, @"^\d{1,3}\s*[\.\)\-:]?\s+", "");          // "1. An", "12) Bình", "3 - Chi"
                if (s.Length == 0 || Regex.IsMatch(s, @"^\d+$")) continue;
                string f = Fold(s);
                if (f.StartsWith("danh sach") || f == "stt" || f == "ho va ten" || f == "ho ten") continue;   // a heading, not a pupil
                if (s.Length > MaxNameLength) s = s.Substring(0, MaxNameLength).TrimEnd();
                list.Add(s);
                if (list.Count >= MaxNames) break;
            }
            return list;
        }

        /// <summary>Reads names from a .txt, .csv or .xlsx file. Problems become an InvalidDataException with a message for the teacher.</summary>
        public static List<string> FromFile(string path)
        {
            var info = new FileInfo(path);
            if (!info.Exists) throw new FileNotFoundException("Không tìm thấy tệp.", path);
            if (info.Length > MaxFileBytes) throw new InvalidDataException("Tệp quá lớn để là danh sách lớp.");
            string ext = info.Extension.ToLowerInvariant();
            List<string> names;
            if (ext == ".xlsx" || ext == ".xlsm") names = FromRows(ReadXlsx(path));
            else if (ext == ".xls") throw new InvalidDataException("Tệp .xls (Excel đời cũ) chưa đọc được. Thầy cô mở bằng Excel rồi lưu lại thành .xlsx, hoặc chép cột tên dán vào ô nhập.");
            else if (ext == ".csv") names = FromRows(ReadText(path).Select(SplitCsv).ToList());
            else names = Clean(ReadText(path));
            if (names.Count == 0) throw new InvalidDataException("Không thấy tên nào trong tệp này.");
            return names;
        }

        static List<string> ReadText(string path)
        {
            var bytes = File.ReadAllBytes(path);
            string text;
            try { text = new UTF8Encoding(false, true).GetString(bytes); }
            catch (DecoderFallbackException) { text = Encoding.Default.GetString(bytes); }   // an old file saved in the Windows code page
            return text.Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.None).ToList();
        }

        static string[] SplitCsv(string line)
        {
            var cells = new List<string>();
            var cur = new StringBuilder();
            bool quoted = false;
            char sep = line.Contains(';') && !line.Contains(',') ? ';' : ',';
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (quoted)
                {
                    if (c == '"' && i + 1 < line.Length && line[i + 1] == '"') { cur.Append('"'); i++; }
                    else if (c == '"') quoted = false;
                    else cur.Append(c);
                }
                else if (c == '"') quoted = true;
                else if (c == sep || c == '\t') { cells.Add(cur.ToString()); cur.Clear(); }
                else cur.Append(c);
            }
            cells.Add(cur.ToString());
            return cells.ToArray();
        }

        internal static string Fold(string s)
        {
            var d = (s ?? "").Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder();
            foreach (char c in d) if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c == 'đ' ? 'd' : c);
            return Regex.Replace(sb.ToString(), @"\s+", " ");
        }

        /// <summary>
        /// Picks the names out of a table, the way Vietnamese class lists are usually laid out: a header row with
        /// "Họ và tên" (or "Họ đệm" + "Tên" in two columns), "STT", dates of birth… Without a header, the column with
        /// the most text (not numbers or dates) is taken.
        /// </summary>
        public static List<string> FromRows(IList<string[]> rows)
        {
            rows = rows.Where(r => r != null && r.Any(c => !string.IsNullOrWhiteSpace(c))).ToList();
            if (rows.Count == 0) return new List<string>();
            int width = rows.Max(r => r.Length);
            Func<string[], int, string> at = (r, i) => i < r.Length && r[i] != null ? r[i].Trim() : "";

            // a header in the first rows: "họ và tên" / "họ tên" / "tên học sinh", or "họ (đệm)" and "tên" side by side
            for (int h = 0; h < Math.Min(8, rows.Count); h++)
            {
                var head = Enumerable.Range(0, width).Select(i => Fold(at(rows[h], i))).ToArray();
                int full = Array.FindIndex(head, c => c == "ho va ten" || c == "ho ten" || c == "ho va ten hoc sinh" || c == "ten hoc sinh" || c == "hoc sinh" || c == "ho va ten hs" || c == "name" || c == "full name");
                int first = Array.FindIndex(head, c => c == "ho" || c == "ho dem" || c == "ho va ten dem" || c == "ho va dem" || c == "ho lot");
                int last = Array.FindIndex(head, c => c == "ten");
                if (full < 0 && last >= 0 && first < 0) full = last;
                if (full < 0 && first < 0) continue;
                var body = rows.Skip(h + 1);
                var lines = first >= 0 && last >= 0
                    ? body.Select(r => (at(r, first) + " " + at(r, last)).Trim())
                    : body.Select(r => at(r, full));
                return Clean(lines.Where(LooksLikeName));
            }

            // no header: the column with the most name-like cells
            int best = -1, bestCount = 0;
            for (int i = 0; i < width; i++)
            {
                int n = rows.Count(r => LooksLikeName(at(r, i)));
                if (n > bestCount) { best = i; bestCount = n; }
            }
            return best < 0 ? new List<string>() : Clean(rows.Select(r => at(r, best)).Where(LooksLikeName));
        }

        static bool LooksLikeName(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return false;
            s = s.Trim();
            if (!s.Any(char.IsLetter)) return false;
            if (Regex.IsMatch(s, @"^\d+([\/\.\-]\d+)*$")) return false;   // numbers, dates
            string f = Fold(s);
            return f != "nam" && f != "nu" && f != "stt" && f != "lop" && !f.StartsWith("danh sach");
        }

        // ---------------- .xlsx ----------------

        /// <summary>The first worksheet of an .xlsx as rows of cell texts (shared strings, inline strings and numbers).</summary>
        public static List<string[]> ReadXlsx(string path)
        {
            try
            {
                using (var zip = ZipFile.OpenRead(path))
                {
                    XNamespace m = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
                    XNamespace rel = "http://schemas.openxmlformats.org/package/2006/relationships";
                    XNamespace r = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

                    var shared = new List<string>();
                    var sst = Xml(zip, "xl/sharedStrings.xml");
                    if (sst != null)
                        foreach (var si in sst.Root.Elements(m + "si"))
                            shared.Add(string.Concat(si.Descendants(m + "t").Select(t => (string)t)));

                    // the first sheet in workbook order (not necessarily sheet1.xml)
                    string sheetPath = "xl/worksheets/sheet1.xml";
                    var book = Xml(zip, "xl/workbook.xml");
                    var bookRels = Xml(zip, "xl/_rels/workbook.xml.rels");
                    if (book != null && bookRels != null)
                    {
                        var firstSheet = book.Root.Descendants(m + "sheet").FirstOrDefault();
                        string id = firstSheet == null ? null : (string)firstSheet.Attribute(r + "id");
                        var target = bookRels.Root.Elements(rel + "Relationship").FirstOrDefault(e => (string)e.Attribute("Id") == id);
                        if (target != null)
                        {
                            string t = ((string)target.Attribute("Target") ?? "").Replace('\\', '/');
                            sheetPath = t.StartsWith("/") ? t.TrimStart('/') : "xl/" + t;
                        }
                    }
                    var sheet = Xml(zip, sheetPath);
                    if (sheet == null) throw new InvalidDataException("Tệp Excel này không có trang tính nào.");

                    var rows = new List<string[]>();
                    foreach (var row in sheet.Root.Descendants(m + "row"))
                    {
                        var cells = new SortedDictionary<int, string>();
                        int next = 0;
                        foreach (var c in row.Elements(m + "c"))
                        {
                            int col = Column((string)c.Attribute("r"));
                            if (col < 0) col = next;
                            next = col + 1;
                            if (col > 200) continue;
                            string type = (string)c.Attribute("t"), v = (string)c.Element(m + "v");
                            string text;
                            if (type == "s") { int i; text = int.TryParse(v, out i) && i >= 0 && i < shared.Count ? shared[i] : ""; }
                            else if (type == "inlineStr") text = string.Concat(c.Descendants(m + "t").Select(t => (string)t));
                            else text = v ?? "";
                            cells[col] = text;
                        }
                        if (cells.Count == 0) continue;
                        var arr = new string[cells.Keys.Max() + 1];
                        foreach (var kv in cells) arr[kv.Key] = kv.Value;
                        rows.Add(arr);
                        if (rows.Count > 2000) break;
                    }
                    return rows;
                }
            }
            catch (InvalidDataException) { throw; }
            catch (Exception e)
            {
                throw new InvalidDataException("Không đọc được tệp Excel này. Thầy cô thử lưu lại bằng Excel thành .xlsx.", e);
            }
        }

        static int Column(string cellRef)
        {
            if (string.IsNullOrEmpty(cellRef)) return -1;
            int col = 0, i = 0;
            for (; i < cellRef.Length && char.IsLetter(cellRef[i]); i++) col = col * 26 + (char.ToUpperInvariant(cellRef[i]) - 'A' + 1);
            return i == 0 ? -1 : col - 1;
        }

        static XDocument Xml(ZipArchive zip, string name)
        {
            var e = zip.GetEntry(name);
            if (e == null) return null;
            using (var s = e.Open())
            using (var reader = XmlReader.Create(s, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }))
                return XDocument.Load(reader);
        }
    }

    /// <summary>A class as listed in the switcher: its file id (safe file name) and the name the teacher gave it.</summary>
    public sealed class ClassInfo
    {
        public string Id, Name;
        public int Count;
    }

    /// <summary>
    /// One class's file: its name, the pupils, the groups from the last "Chia nhóm" (as positions in the list)
    /// and the "Thi đua" board. Plain UTF-8 text, one name per line; lines starting with '#' carry the rest:
    ///   #lop=6A · #nhom=0,4,7 (one line per group) · #doi=12|Tổ 1 (points, then the team's name)
    /// </summary>
    public sealed class ClassData
    {
        public string Name = "";
        public List<string> Names = new List<string>();
        public List<List<int>> Groups = new List<List<int>>();
        public List<string> Teams = new List<string>();
        public List<int> Scores = new List<int>();

        public static ClassData Parse(IEnumerable<string> lines)
        {
            var d = new ClassData();
            var names = new List<string>();
            foreach (var raw in lines ?? Enumerable.Empty<string>())
            {
                string line = (raw ?? "").Trim('﻿', ' ', '\t');
                if (!line.StartsWith("#")) { names.Add(line); continue; }
                int eq = line.IndexOf('=');
                if (eq < 0) continue;
                string key = line.Substring(1, eq - 1).Trim(), value = line.Substring(eq + 1);
                if (key == "lop") d.Name = ClassBook.CleanName(value);
                else if (key == "nhom")
                {
                    var g = new List<int>();
                    foreach (var part in value.Split(','))
                    {
                        int i;
                        if (int.TryParse(part.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out i)) g.Add(i);
                    }
                    if (g.Count > 0 && d.Groups.Count < 50) d.Groups.Add(g);
                }
                else if (key == "doi" && d.Teams.Count < Contest.MaxTeams)
                {
                    int bar = value.IndexOf('|'), score;
                    if (bar < 0 || !int.TryParse(value.Substring(0, bar).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out score)) continue;
                    string team = value.Substring(bar + 1).Trim();
                    d.Teams.Add(team.Length == 0 ? "Đội " + (d.Teams.Count + 1) : team.Length > 40 ? team.Substring(0, 40) : team);
                    d.Scores.Add(Math.Max(-Contest.Limit, Math.Min(Contest.Limit, score)));
                }
            }
            d.Names = ClassRoster.Clean(names);
            if (!GroupsFit(d.Groups, d.Names.Count)) d.Groups.Clear();
            if (d.Teams.Count < 2) { d.Teams.Clear(); d.Scores.Clear(); }
            return d;
        }

        /// <summary>Every position is a pupil of the list and nobody is in two groups.</summary>
        static bool GroupsFit(List<List<int>> groups, int count)
        {
            var seen = new HashSet<int>();
            foreach (var g in groups) foreach (int i in g) if (i < 0 || i >= count || !seen.Add(i)) return false;
            return true;
        }

        public List<string> Lines()
        {
            var lines = new List<string> { "#lop=" + ClassBook.CleanName(Name) };
            foreach (var g in Groups) lines.Add("#nhom=" + string.Join(",", g.Select(i => i.ToString(CultureInfo.InvariantCulture))));
            for (int i = 0; i < Teams.Count && i < Scores.Count; i++)
                lines.Add("#doi=" + Scores[i].ToString(CultureInfo.InvariantCulture) + "|" + Regex.Replace(Teams[i] ?? "", @"[\r\n]+", " "));
            lines.AddRange(ClassRoster.Clean(Names));
            return lines;
        }

        /// <summary>The saved groups as names (empty if there are none).</summary>
        public List<List<string>> GroupNames() { return Groups.Select(g => g.Select(i => Names[i]).ToList()).ToList(); }

        /// <summary>Keeps groups of names as positions in the list (a name given twice takes the next unused place).</summary>
        public void SetGroups(IList<List<string>> groups)
        {
            Groups.Clear();
            if (groups == null) return;
            var used = new HashSet<int>();
            foreach (var g in groups)
            {
                var ids = new List<int>();
                foreach (var name in g)
                {
                    int at = -1;
                    for (int i = 0; i < Names.Count; i++) if (Names[i] == name && !used.Contains(i)) { at = i; break; }
                    if (at < 0) { Groups.Clear(); return; }   // not this class's list: nothing to keep
                    used.Add(at);
                    ids.Add(at);
                }
                Groups.Add(ids);
            }
        }
    }

    /// <summary>
    /// The teacher's classes (6A, 6B, 7C…): one UTF-8 file per class in %APPDATA%\PhanTrang\lop\, only on this
    /// computer, never sent. One class is "being taught" (remembered in the settings); Gọi tên, Chia nhóm and Thi đua
    /// use it. The list of earlier versions becomes the first class «Lớp của tôi» (the old file stays, renamed).
    /// </summary>
    public static class ClassBook
    {
        public const int MaxClasses = 30, MaxNameLength = 30;
        public const string FirstName = "Lớp của tôi";

        /// <summary>A class was added, renamed, deleted or switched to, or its names changed.</summary>
        public static event Action Changed;

        public static string Folder { get { return Path.Combine(Settings.Dir, "lop"); } }
        public static string BackupPath { get { return Path.Combine(Settings.Dir, "danh-sach-lop.cu.txt"); } }
        static string PathOf(string id) { return Path.Combine(Folder, id + ".txt"); }
        static readonly Regex IdRule = new Regex(@"^[a-z0-9][a-z0-9\-]{0,39}$");
        static readonly HashSet<string> Reserved = new HashSet<string> { "con", "prn", "aux", "nul", "com1", "com2", "com3", "com4", "com5", "com6", "com7", "com8", "com9", "lpt1", "lpt2", "lpt3", "lpt4", "lpt5", "lpt6", "lpt7", "lpt8", "lpt9" };
        static string checkedDir;

        static void Announce() { if (Changed != null) Changed(); }

        /// <summary>A class name as kept: one line, single spaces, at most 30 characters.</summary>
        public static string CleanName(string name)
        {
            string s = Regex.Replace(name ?? "", @"[\p{C}]", " ");
            s = Regex.Replace(s, @"\s+", " ").Trim().Trim('#').Trim();
            return s.Length > MaxNameLength ? s.Substring(0, MaxNameLength).TrimEnd() : s;
        }

        /// <summary>A safe file name for a class name: "Lớp 6A/B" → "lop-6a-b"; Windows device names and empty names get a prefix.</summary>
        public static string SafeId(string name)
        {
            string s = Regex.Replace(ClassRoster.Fold(name ?? ""), @"[^a-z0-9]+", "-").Trim('-');
            if (s.Length > 32) s = s.Substring(0, 32).Trim('-');
            if (s.Length == 0) s = "lop";
            if (Reserved.Contains(s)) s = "lop-" + s;
            return s;
        }

        static bool ValidId(string id) { return id != null && IdRule.IsMatch(id) && !Reserved.Contains(id); }

        /// <summary>Moves the list of earlier versions into a first class, once (when there are no class files yet).</summary>
        static void Ready()
        {
            string dir = Settings.Dir;
            if (checkedDir == dir) return;
            checkedDir = dir;
            try
            {
                if (Directory.Exists(Folder) && Directory.GetFiles(Folder, "*.txt").Length > 0) return;
                string old = ClassRoster.SavedPath;
                if (!File.Exists(old)) return;
                var names = ClassRoster.Clean(File.ReadAllLines(old, Encoding.UTF8));
                if (names.Count > 0)
                {
                    var d = new ClassData { Name = FirstName, Names = names };
                    string id = SafeId(FirstName);
                    Write(id, d);
                    Settings.CurrentClass = id;
                }
                string backup = BackupPath;
                for (int n = 2; File.Exists(backup); n++) backup = Path.Combine(Settings.Dir, "danh-sach-lop.cu" + n + ".txt");
                File.Move(old, backup);
            }
            catch (IOException e) { Log.Write("chuyển danh sách lớp cũ: " + e.Message); }
            catch (UnauthorizedAccessException e) { Log.Write("chuyển danh sách lớp cũ: " + e.Message); }
        }

        // the cards repaint often: files are read once until something is written
        static readonly Dictionary<string, string[]> fileCache = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        static List<ClassInfo> listCache;
        static string listDir;
        static void Forget() { fileCache.Clear(); listCache = null; }

        static ClassData Read(string id)
        {
            if (!ValidId(id)) return null;
            try
            {
                string p = PathOf(id);
                string[] lines;
                if (!fileCache.TryGetValue(p, out lines))
                {
                    if (!File.Exists(p)) return null;
                    fileCache[p] = lines = File.ReadAllLines(p, Encoding.UTF8);
                }
                var d = ClassData.Parse(lines);
                if (d.Name.Length == 0) d.Name = id;
                return d;
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        /// <summary>Through a temporary file, so a power cut never leaves half a list.</summary>
        static void Write(string id, ClassData d)
        {
            Forget();
            Directory.CreateDirectory(Folder);
            string p = PathOf(id), tmp = p + ".tmp";
            File.WriteAllLines(tmp, d.Lines(), new UTF8Encoding(false));
            if (File.Exists(p)) File.Replace(tmp, p, null);
            else File.Move(tmp, p);
        }

        /// <summary>All classes, in a natural order (6A, 6B, 10A).</summary>
        public static List<ClassInfo> List()
        {
            Ready();
            if (listCache != null && listDir == Settings.Dir) return listCache.ToList();
            var list = new List<ClassInfo>();
            try
            {
                if (!Directory.Exists(Folder)) return list;
                foreach (var f in Directory.GetFiles(Folder, "*.txt"))
                {
                    string id = Path.GetFileNameWithoutExtension(f);
                    var d = Read(id);
                    if (d != null) list.Add(new ClassInfo { Id = id, Name = d.Name, Count = d.Names.Count });
                    if (list.Count >= MaxClasses * 2) break;
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            listCache = list.OrderBy(c => NaturalKey(c.Name), StringComparer.Ordinal).ThenBy(c => c.Id, StringComparer.Ordinal).ToList();
            listDir = Settings.Dir;
            return listCache.ToList();
        }

        static string NaturalKey(string name)
        {
            return Regex.Replace(ClassRoster.Fold(name), @"\d+", m => m.Value.TrimStart('0').PadLeft(6, '0'));
        }

        /// <summary>The class being taught (the first one if the remembered one is gone); null if there is no class.</summary>
        public static ClassInfo Current
        {
            get
            {
                var all = List();
                if (all.Count == 0) return null;
                string id = Settings.CurrentClass;
                return all.FirstOrDefault(c => c.Id == id) ?? all[0];
            }
        }

        public static string CurrentId { get { var c = Current; return c == null ? null : c.Id; } }
        /// <summary>The name of the class being taught, or null.</summary>
        public static string CurrentName { get { var c = Current; return c == null ? null : c.Name; } }

        /// <summary>Teach another class. False if there is no such class.</summary>
        public static bool Switch(string id)
        {
            if (Read(id) == null) return false;
            bool changed = CurrentId != id;
            Settings.CurrentClass = id;
            if (changed) Announce();
            return true;
        }

        static string NameProblem(string name, string except)
        {
            if (name.Length == 0) return "Thầy cô gõ tên lớp, ví dụ 6A.";
            string f = ClassRoster.Fold(name);
            if (List().Any(c => c.Id != except && ClassRoster.Fold(c.Name) == f)) return "Đã có lớp «" + name + "».";
            return null;
        }

        /// <summary>A new, empty class, which becomes the class being taught. Problems become an InvalidDataException with a message for the teacher.</summary>
        public static ClassInfo Create(string name)
        {
            name = CleanName(name);
            string why = NameProblem(name, null);
            if (why != null) throw new InvalidDataException(why);
            if (List().Count >= MaxClasses) throw new InvalidDataException("Đã đủ " + MaxClasses + " lớp. Thầy cô xoá bớt lớp cũ trước.");
            string baseId = SafeId(name), id = baseId;
            for (int n = 2; File.Exists(PathOf(id)); n++) id = baseId + "-" + n;
            Write(id, new ClassData { Name = name });
            Settings.CurrentClass = id;
            Announce();
            return new ClassInfo { Id = id, Name = name };
        }

        /// <summary>Gives a class another name (its file keeps its name).</summary>
        public static void Rename(string id, string name)
        {
            var d = Read(id);
            if (d == null) throw new InvalidDataException("Không thấy lớp này.");
            name = CleanName(name);
            string why = NameProblem(name, id);
            if (why != null) throw new InvalidDataException(why);
            d.Name = name;
            Write(id, d);
            Announce();
        }

        /// <summary>Deletes a class and its list (the caller asks the teacher first). The first remaining class is taught next.</summary>
        public static void Delete(string id)
        {
            if (Read(id) == null) return;
            bool wasCurrent = CurrentId == id;
            Forget();
            File.Delete(PathOf(id));
            pickers.Remove(Settings.Dir + "|" + id);
            boards.Remove(Settings.Dir + "|" + id);
            if (wasCurrent) { var next = Current; Settings.CurrentClass = next == null ? "" : next.Id; }
            Announce();
        }

        /// <summary>A class's file (null if there is none). Without an id: the class being taught.</summary>
        public static ClassData Data(string id = null) { return Read(id ?? CurrentId); }

        /// <summary>The names of a class (the class being taught without an id).</summary>
        public static List<string> Names(string id = null) { var d = Data(id); return d == null ? new List<string>() : d.Names; }

        /// <summary>Saves the names of the class being taught (makes «Lớp của tôi» if there is no class). A new list drops the old groups.</summary>
        public static void SaveNames(IList<string> names, string id = null)
        {
            id = id ?? CurrentId;
            if (id == null) id = Create(FirstName).Id;
            var d = Read(id);
            if (d == null) throw new InvalidDataException("Không thấy lớp này.");
            var clean = ClassRoster.Clean(names);
            if (!clean.SequenceEqual(d.Names)) d.Groups.Clear();
            d.Names = clean;
            Write(id, d);
            Announce();
        }

        /// <summary>Keeps the groups of the last "Chia nhóm" for the class being taught.</summary>
        public static void SaveGroups(IList<List<string>> groups)
        {
            string id = CurrentId;
            var d = Read(id);
            if (d == null) return;
            d.SetGroups(groups);
            Write(id, d);
        }

        /// <summary>The groups kept for the class being taught (empty if none).</summary>
        public static List<List<string>> Groups() { var d = Data(); return d == null ? new List<List<string>>() : d.GroupNames(); }

        /// <summary>Keeps the "Thi đua" board of the class being taught (until the teacher presses «Làm mới»).</summary>
        public static void SaveContest(Contest contest)
        {
            string id = CurrentId;
            var d = Read(id);
            if (d == null || contest == null) return;
            d.Teams = contest.Teams.ToList();
            d.Scores = contest.Scores.ToList();
            Write(id, d);
            boards[Settings.Dir + "|" + id] = contest;
        }

        // each class's board while the app runs, so going to 6C and back keeps «Hoàn tác» of the points just given (YC-028)
        static readonly Dictionary<string, Contest> boards = new Dictionary<string, Contest>();

        /// <summary>The board kept for the class being taught; null if there is none. The same board as before a class switch, with its history, while the file still says the same.</summary>
        public static Contest LoadContest()
        {
            string id = CurrentId;
            var d = Read(id);
            if (d == null || d.Teams.Count < 2) return null;
            Contest kept;
            var fresh = new Contest(d.Teams, d.Scores);
            if (boards.TryGetValue(Settings.Dir + "|" + id, out kept) && kept.Teams.SequenceEqual(fresh.Teams) && kept.Scores.SequenceEqual(fresh.Scores)) return kept;
            return fresh;
        }

        static readonly Dictionary<string, NamePicker> pickers = new Dictionary<string, NamePicker>();

        /// <summary>
        /// The name picker of the class being taught. Each class keeps its own while the app runs, so going to 6B and
        /// back to 6A does not call a 6A pupil twice; a changed list starts afresh.
        /// </summary>
        public static NamePicker Picker()
        {
            string id = CurrentId;
            var names = Names(id);
            if (id == null) return new NamePicker(names);
            string key = Settings.Dir + "|" + id;
            NamePicker p;
            if (!pickers.TryGetValue(key, out p) || !p.All.SequenceEqual(names)) pickers[key] = p = new NamePicker(names);
            return p;
        }
    }

    /// <summary>Calls names at random. Everyone is called once before anyone is called again.</summary>
    public sealed class NamePicker
    {
        readonly List<string> names;
        readonly List<int> left = new List<int>();
        readonly Random rng;
        public readonly List<string> Called = new List<string>();

        public NamePicker(IEnumerable<string> names, Random rng = null)
        {
            this.names = (names ?? Enumerable.Empty<string>()).ToList();
            this.rng = rng ?? Fair.NewRandom();
            Reset();
        }

        public int Count { get { return names.Count; } }
        public int Left { get { return left.Count; } }
        public IList<string> All { get { return names; } }

        public void Reset() { left.Clear(); left.AddRange(Enumerable.Range(0, names.Count)); Called.Clear(); }

        /// <summary>The next name (a new round starts by itself when everyone has been called); null if the list is empty.</summary>
        public string Next()
        {
            if (names.Count == 0) return null;
            if (left.Count == 0) { left.AddRange(Enumerable.Range(0, names.Count)); Called.Clear(); }
            int i = rng.Next(left.Count);
            string name = names[left[i]];
            left.RemoveAt(i);
            Called.Add(name);
            return name;
        }

        /// <summary>
        /// One turn of the picker: draws the student called now and the reel of names that rolls past before it.
        /// The reel ends with the called student, exactly once, so the name the slot stops on is the one called.
        /// The names rolling past are students still waiting this round (never the called one), with no name
        /// twice in a row. Null (and an empty reel) if the list is empty.
        /// </summary>
        public string Spin(int length, out List<string> reel)
        {
            reel = new List<string>();
            string called = Next();
            if (called == null) return null;
            var pool = left.Select(i => names[i]).Where(n => n != called).Distinct().ToList();
            if (pool.Count < 2) pool = names.Where(n => n != called).Distinct().ToList();   // end of a round: anyone else may roll past
            for (int i = 0; i < length && pool.Count > 0; i++)
            {
                if (pool.Count == 1 && reel.Count > 0) break;   // a class of two: nothing else to show
                int j = rng.Next(pool.Count);
                if (reel.Count > 0 && pool[j] == reel[reel.Count - 1]) j = (j + 1 + rng.Next(pool.Count - 1)) % pool.Count;
                reel.Add(pool[j]);
            }
            reel.Add(called);
            return called;
        }
    }

    /// <summary>Random draws that do not depend on when a card was opened (Random() alone is seeded from the clock).</summary>
    public static class Fair
    {
        public static Random NewRandom()
        {
            var b = new byte[4];
            using (var r = System.Security.Cryptography.RandomNumberGenerator.Create()) r.GetBytes(b);
            return new Random(BitConverter.ToInt32(b, 0));
        }
    }

    public static class Grouping
    {
        /// <summary>Shuffles the names into 'groups' groups whose sizes differ by at most one.</summary>
        public static List<List<string>> IntoGroups(IList<string> names, int groups, Random rng)
        {
            var result = new List<List<string>>();
            if (names == null || names.Count == 0 || groups < 1) return result;
            groups = Math.Min(groups, names.Count);
            var order = names.OrderBy(n => rng.Next()).ToList();
            for (int g = 0; g < groups; g++) result.Add(new List<string>());
            for (int i = 0; i < order.Count; i++) result[i % groups].Add(order[i]);
            return result;
        }

        /// <summary>Groups of about 'size' pupils each (the last ones share out the rest instead of being left alone).</summary>
        public static List<List<string>> BySize(IList<string> names, int size, Random rng)
        {
            if (names == null || names.Count == 0 || size < 1) return new List<List<string>>();
            int groups = Math.Max(1, (int)Math.Round(names.Count / (double)size));
            return IntoGroups(names, groups, rng);
        }
    }

    /// <summary>Teams and their points for "Thi đua". Kept for the session (and in the settings folder) so a lesson can carry on.</summary>
    public sealed class Contest
    {
        public readonly List<string> Teams = new List<string>();
        public readonly List<int> Scores = new List<int>();
        readonly Stack<Tuple<int, int>> history = new Stack<Tuple<int, int>>();
        public const int MaxTeams = 8, Limit = 9999;

        public Contest(IEnumerable<string> teams)
        {
            foreach (var t in teams ?? Enumerable.Empty<string>())
            {
                if (Teams.Count >= MaxTeams) break;
                Teams.Add(string.IsNullOrWhiteSpace(t) ? "Đội " + (Teams.Count + 1) : t.Trim());
                Scores.Add(0);
            }
        }

        /// <summary>Teams with the points they already have (a class's saved board).</summary>
        public Contest(IList<string> teams, IList<int> scores) : this(teams)
        {
            for (int i = 0; i < Scores.Count && scores != null && i < scores.Count; i++) Scores[i] = Math.Max(-Limit, Math.Min(Limit, scores[i]));
        }

        public static Contest Numbered(int count, string word)
        {
            count = Math.Max(2, Math.Min(MaxTeams, count));
            return new Contest(Enumerable.Range(1, count).Select(i => word + " " + i));
        }

        public void Add(int team, int delta)
        {
            if (team < 0 || team >= Scores.Count || delta == 0) return;
            int before = Scores[team];
            Scores[team] = Math.Max(-Limit, Math.Min(Limit, before + delta));
            if (Scores[team] != before) history.Push(Tuple.Create(team, Scores[team] - before));
        }

        public bool CanUndo { get { return history.Count > 0; } }
        public int Undo()
        {
            if (history.Count == 0) return -1;
            var last = history.Pop();
            Scores[last.Item1] -= last.Item2;
            return last.Item1;
        }

        public void ResetScores() { for (int i = 0; i < Scores.Count; i++) Scores[i] = 0; history.Clear(); }

        /// <summary>Teams in the lead (more than one on a tie); empty while nobody has a point.</summary>
        public List<int> Leaders()
        {
            if (Scores.Count == 0) return new List<int>();
            int top = Scores.Max();
            if (top <= 0 && Scores.All(s => s == top)) return new List<int>();
            return Enumerable.Range(0, Scores.Count).Where(i => Scores[i] == top).ToList();
        }
    }

    /// <summary>A countdown that keeps time by the clock (pausing and resuming do not lose or gain time).</summary>
    public sealed class Countdown
    {
        double total, left, startedAt = -1;
        public const double MaxSeconds = 99 * 60 + 59;

        public Countdown(double seconds) { Set(seconds); }

        public double Total { get { return total; } }
        public bool Running { get { return startedAt >= 0; } }

        public void Set(double seconds)
        {
            total = left = Math.Max(1, Math.Min(MaxSeconds, seconds));
            startedAt = -1;
        }

        public double Remaining(double now) { return Running ? Math.Max(0, left - (now - startedAt)) : left; }
        public bool Ended(double now) { return Remaining(now) <= 0; }

        public void Start(double now) { if (!Running && left > 0) startedAt = now; }
        public void Pause(double now) { if (!Running) return; left = Remaining(now); startedAt = -1; }
        public void Reset() { left = total; startedAt = -1; }

        /// <summary>Adds (or with a negative value takes away) time, also while running.</summary>
        public void AddTime(double seconds, double now)
        {
            double r = Math.Max(0, Math.Min(MaxSeconds, Remaining(now) + seconds));
            if (Running) startedAt = now;
            left = r;
            total = Math.Max(total, r);
        }

        public static string Format(double seconds)
        {
            int s = (int)Math.Ceiling(Math.Max(0, seconds));
            return (s / 60).ToString("00", CultureInfo.InvariantCulture) + ":" + (s % 60).ToString("00", CultureInfo.InvariantCulture);
        }
    }
}
