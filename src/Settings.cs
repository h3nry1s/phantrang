using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PhanTrang
{
    /// <summary>A global shortcut: modifier flags (Win32.Mod) plus a key. A combo without a key means "none".</summary>
    public struct KeyCombo
    {
        public readonly uint Mods;
        public readonly Keys Key;

        public KeyCombo(uint mods, Keys key) { Mods = mods; Key = key; }

        public bool IsNone { get { return Key == Keys.None; } }

        /// <summary>Stored as "mods,virtual-key" (the format earlier versions wrote, so old settings still load).</summary>
        public string Stored { get { return Mods.ToString(CultureInfo.InvariantCulture) + "," + ((uint)Key).ToString(CultureInfo.InvariantCulture); } }

        public static KeyCombo FromStored(string text, KeyCombo fallback)
        {
            if (string.IsNullOrEmpty(text)) return fallback;
            int comma = text.IndexOf(',');
            uint mods, key;
            if (comma > 0 && uint.TryParse(text.Substring(0, comma), out mods) && uint.TryParse(text.Substring(comma + 1), out key))
                return new KeyCombo(mods, (Keys)key);
            return fallback;
        }

        /// <summary>How the shortcut reads in Vietnamese UI text, e.g. "Ctrl + Alt + P".</summary>
        public string Display
        {
            get
            {
                if (IsNone) return "Không có";
                var parts = new List<string>();
                if ((Mods & Win32.Mod.Ctrl) != 0) parts.Add("Ctrl");
                if ((Mods & Win32.Mod.Alt) != 0) parts.Add("Alt");
                if ((Mods & Win32.Mod.Shift) != 0) parts.Add("Shift");
                if ((Mods & Win32.Mod.Win) != 0) parts.Add("Win");
                string name = Key.ToString();
                if (Key >= Keys.D0 && Key <= Keys.D9) name = name.Substring(1);   // "D5" -> "5"
                parts.Add(name);
                return string.Join(" + ", parts.ToArray());
            }
        }
    }

    /// <summary>
    /// The teacher's choices, kept in %APPDATA%\PhanTrang\caidat.ini as "name=value" lines. Every change is written
    /// straight away (through a temporary file, so a power cut never leaves a half-written file) and announced
    /// with <see cref="Changed"/>.
    /// </summary>
    public static class Settings
    {
        static readonly Dictionary<string, string> store = new Dictionary<string, string>(StringComparer.Ordinal);
        public static event Action Changed;

        static string dir;
        /// <summary>The folder of caidat.ini and the app's other files (the self-tests point it at a temporary folder).</summary>
        public static string Dir { get { return dir ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PhanTrang"); } set { dir = value; } }
        static string IniPath { get { return Path.Combine(Dir, "caidat.ini"); } }

        public static void Load()
        {
            store.Clear();
            try
            {
                if (!File.Exists(IniPath)) return;
                foreach (var line in File.ReadAllLines(IniPath, Encoding.UTF8))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    store[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            MergeFade();
        }

        static void Write()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                string tmp = IniPath + ".tmp";
                File.WriteAllLines(tmp, store.Select(p => p.Key + "=" + p.Value).ToArray(), Encoding.UTF8);
                if (File.Exists(IniPath)) File.Replace(tmp, IniPath, null);
                else File.Move(tmp, IniPath);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        static void Put(string key, string value, bool announce = true)
        {
            string old;
            if (store.TryGetValue(key, out old) && old == value) return;
            store[key] = value;
            Write();
            if (announce && Changed != null) Changed();
        }

        static string Text(string key, string fallback) { string v; return store.TryGetValue(key, out v) ? v : fallback; }

        /// <summary>The stored value if it is one of 'allowed', otherwise the fallback.</summary>
        static string OneOf(string key, string fallback, IEnumerable<string> allowed) { string v = Text(key, fallback); return allowed.Contains(v) ? v : fallback; }

        static bool Flag(string key, bool fallback) { string v = Text(key, null); return v == null ? fallback : v == "1"; }
        static void SetFlag(string key, bool value) { Put(key, value ? "1" : "0"); }

        static double Number(string key, double fallback, double min, double max)
        {
            double d;
            if (!double.TryParse(Text(key, ""), NumberStyles.Float, CultureInfo.InvariantCulture, out d) || double.IsNaN(d)) return fallback;
            return Math.Max(min, Math.Min(max, d));
        }
        static void SetNumber(string key, double value) { Put(key, value.ToString(CultureInfo.InvariantCulture)); }

        // ---- pointer & tools ----

        /// <summary>chalk | ruler | pen | laser</summary>
        public static string Pointer { get { return OneOf("pointer", "chalk", Catalog.Pointers.Select(p => p[0])); } set { Put("pointer", value); } }
        public static double PointerSize { get { return Number("pointerSize", 0.13, 0.08, 0.22); } set { SetNumber("pointerSize", value); } }
        public static bool Shadow { get { return Flag("shadow", true); } set { SetFlag("shadow", value); } }
        /// <summary>mouse | pointer | type | shape | stamp | draw | vanish | hl | eraser | image</summary>
        public static string Tool { get { return Text("tool", "pointer"); } set { Put("tool", value); } }
        /// <summary>The last tool used in the "Viết" mode, picked up again when switching back to it.</summary>
        public static string WriteTool { get { return Text("writeTool", "type"); } set { Put("writeTool", value); } }
        public static string ShapeKind { get { return Text("shape", "arrow"); } set { Put("shape", value); } }
        public static string StampKind { get { return Text("stamp", "diem10"); } set { Put("stamp", value); } }
        public static string PenWidth { get { return Text("penWidth", "medium"); } set { Put("penWidth", value); } }
        public static string InkChoice { get { return Text("ink", "red"); } set { Put("ink", value); } }
        public static string BoardKind { get { return Text("board", "green"); } set { Put("board", value); } }
        public static string TextFont { get { return Text("textFont", "mali"); } set { Put("textFont", value); } }
        public static string TextSize { get { return Text("textSize", "m"); } set { Put("textSize", value); } }
        /// <summary>
        /// The size typed on «Vở ô li» (YC-057): small letters "0.5", "1", "2" or "4" ô li tall. Not chosen yet: from the size
        /// used before (Nhỏ 1, Vừa 2, To — 3 ô li then — 2, Rất to 4).
        /// </summary>
        public static string OliSize
        {
            get { string v = Text("oliSize", null); return v != null && Catalog.IsOliSize(v) ? v : Catalog.OliSizeFrom(TextSize); }
            set { Put("oliSize", value); }
        }

        /// <summary>The stamps shown in "Chấm bài", in catalogue order; all of them if none is chosen.</summary>
        public static List<string> Stamps
        {
            get
            {
                var chosen = Text("stamps", "").Split(',').Select(s => s.Trim()).ToList();
                var list = Catalog.Stamps.Select(s => s[0]).Where(chosen.Contains).ToList();
                return list.Count > 0 ? list : Catalog.Stamps.Select(s => s[0]).ToList();
            }
            set { Put("stamps", string.Join(",", value.ToArray())); }
        }

        // ---- timing ----

        /// <summary>Seconds before a "Vẽ tạm" line disappears.</summary>
        public static double VanishSeconds { get { return Number("vanish", 2, 0.5, 60); } set { SetNumber("vanish", value); } }
        /// <summary>The choices of «Vẽ tạm» in Settings.</summary>
        public static readonly double[] VanishChoices = { 1, 2, 3, 5 };

        /// <summary>
        /// Once, on loading a caidat.ini of an older version: the old «Nét trên slide: mờ sau n giây» (key "fade") becomes
        /// «Vẽ tạm». fade &gt; 0: "vanish" takes the nearest choice (unless the teacher had picked one), the Viết mode starts on
        /// Vẽ tạm, and a one-time notice is queued ("fadeNotice"). The key "fade" goes; "fadeMerged=1" marks it done.
        /// Nothing is written when there is no "fade" key (new computers, already merged).
        /// </summary>
        static void MergeFade()
        {
            string raw;
            if (!store.TryGetValue("fade", out raw)) return;
            store.Remove("fade");
            double fade;
            if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out fade) && fade > 0 && !double.IsNaN(fade) && !double.IsInfinity(fade))
            {
                if (!store.ContainsKey("vanish"))
                {
                    double best = VanishChoices.OrderBy(c => Math.Abs(c - fade)).ThenByDescending(c => c).First();
                    store["vanish"] = best.ToString(CultureInfo.InvariantCulture);
                }
                store["writeTool"] = "vanish";
                store["fadeNotice"] = "1";
            }
            store["fadeMerged"] = "1";
            Write();
        }

        /// <summary>The one-time notice after <see cref="MergeFade"/>, or null when there is none to show.</summary>
        public static string FadeNotice
        {
            get
            {
                if (Text("fadeNotice", null) != "1") return null;
                string n = VanishSeconds.ToString(CultureInfo.InvariantCulture);
                return "Từ bản này, nét tự mờ nằm ở nút Vẽ tạm (Viết › ⌄ cạnh Vẽ tay › Vẽ tạm). Thầy cô đã chọn cho nét trên slide tự mờ, "
                    + "nên Phấn Trắng đặt sẵn Vẽ tạm, nét mất sau " + n + " giây. Nét vẽ bằng Bút nay giữ đến khi xoá.";
            }
        }

        /// <summary>The notice was shown: never again.</summary>
        public static void FadeNoticeShown() { if (store.Remove("fadeNotice")) Write(); }

        // ---- look & behaviour ----

        /// <summary>The round quick-start button while Phấn Trắng is off.</summary>
        public static bool QuickButton { get { return Flag("quickButton", true); } set { SetFlag("quickButton", value); } }
        public static bool Sound { get { return Flag("sound", true); } set { SetFlag("sound", value); } }
        /// <summary>«Tự cập nhật»: a Store copy checks for, downloads and installs its updates by itself (YC-036).</summary>
        public static bool AutoUpdate { get { return Flag("autoUpdate", true); } set { SetFlag("autoUpdate", value); } }
        public static bool ToolbarAlways { get { return Flag("toolbarAlways", true); } set { SetFlag("toolbarAlways", value); } }
        public static bool ToolbarLabels { get { return Flag("toolbarLabels", true); } set { SetFlag("toolbarLabels", value); } }
        /// <summary>A "Thoát" button at the end of the toolbar that closes Phấn Trắng completely (tray icon too).</summary>
        public static bool WelcomeShown { get { return Flag("welcomeShown", false); } set { SetFlag("welcomeShown", value); } }

        /// <summary>The key held to click through to the slide: alt | ctrl | shift | off</summary>
        public static string InteractKey { get { return OneOf("interactKey", "alt", new[] { "alt", "ctrl", "shift", "off" }); } set { Put("interactKey", value); } }
        public static bool InteractKeepsPointer { get { return Flag("interactKeeps", false); } set { SetFlag("interactKeeps", value); } }

        public static int InteractVk
        {
            get
            {
                string k = InteractKey;
                return k == "off" ? 0 : k == "ctrl" ? Win32.Vk.Ctrl : k == "shift" ? Win32.Vk.Shift : Win32.Vk.Alt;
            }
        }

        /// <summary>"Alt", "Ctrl", "Shift", or null when click-through is off.</summary>
        public static string InteractName
        {
            get
            {
                string k = InteractKey;
                return k == "off" ? null : char.ToUpperInvariant(k[0]) + k.Substring(1);
            }
        }

        /// <summary>How many times the toolbar tip for a tool was shown (they stop after a few). Not announced: nothing to redraw.</summary>
        public static int HintSeen(string tool) { int n; return int.TryParse(Text("hint." + tool, "0"), out n) ? n : 0; }
        public static void MarkHint(string tool) { Put("hint." + tool, (HintSeen(tool) + 1).ToString(CultureInfo.InvariantCulture), false); }

        // ---- shortcuts ----

        public static KeyCombo ToggleKey { get { return KeyCombo.FromStored(Text("key.toggle", null), new KeyCombo(Win32.Mod.Ctrl | Win32.Mod.Alt, Keys.P)); } set { Put("key.toggle", value.Stored); } }
        public static KeyCombo BoardKey { get { return KeyCombo.FromStored(Text("key.board", null), new KeyCombo(Win32.Mod.Ctrl | Win32.Mod.Alt, Keys.B)); } set { Put("key.board", value.Stored); } }
        public static KeyCombo ClearKey { get { return KeyCombo.FromStored(Text("key.clear", null), new KeyCombo(Win32.Mod.Ctrl | Win32.Mod.Alt, Keys.X)); } set { Put("key.clear", value.Stored); } }

        // ---- exports ----

        /// <summary>The folder of the last PDF / picture export (empty = Documents). Not announced.</summary>

        // ---- toolbar and typing panel: size and place ----

        /// <summary>
        /// Toolbar layout: compact (the rarer tools under «Thêm») | full (every tool on the bar). Compact for everyone,
        /// also after an update from a version without this setting; the teacher picks full in Cài đặt › Cơ bản.
        /// </summary>
        public static string ToolbarLayout { get { return OneOf("toolbarLayout", "compact", new[] { "compact", "full" }); } set { Put("toolbarLayout", value); } }

        /// <summary>Toolbar size: s | m | l | xl.</summary>
        public static string ToolbarSize { get { return OneOf("toolbarSize", "m", new[] { "s", "m", "l", "xl" }); } set { Put("toolbarSize", value); } }
        public static double ToolbarSizeFactor
        {
            get { switch (ToolbarSize) { case "s": return 0.8; case "l": return 1.25; case "xl": return 1.5; default: return 1; } }
        }

        /// <summary>How visible the toolbar stays while the teacher draws: 0 = hidden, up to 0.8.</summary>
        public static double ToolbarDim { get { return Number("toolbarDim", 0.3, 0, 0.8); } set { SetNumber("toolbarDim", value); } }

        /// <summary>
        /// Where the teacher dragged the toolbar, as a shift from its usual place (bottom centre) in fractions of the
        /// work area, so it lands in the same spot on another screen. Written without announcing: nothing to rebuild.
        /// </summary>
        public static double ToolbarShiftX { get { return Number("toolbarX", 0, -1, 1); } set { Put("toolbarX", value.ToString("0.####", CultureInfo.InvariantCulture), false); } }
        public static double ToolbarShiftY { get { return Number("toolbarY", 0, -1, 0); } set { Put("toolbarY", value.ToString("0.####", CultureInfo.InvariantCulture), false); } }
        /// <summary>The monitor the toolbar was dropped on ("left,top,right,bottom", see BarPlace.Key); the shift above is for that monitor. Empty: the mouse's monitor.</summary>
        public static string ToolbarScreen { get { return Text("toolbarScreen", ""); } set { Put("toolbarScreen", value ?? "", false); } }

        /// <summary>
        /// Boards and toolbars over several monitors: each (every monitor has its own toolbar, board and tools, the
        /// default since YC-040) | one (one toolbar, the board on its monitor only, as in 1.4.0).
        /// </summary>
        public static string ToolbarScreens { get { return OneOf("toolbarScreens", "each", new[] { "each", "one" }); } set { Put("toolbarScreens", value); } }
        public static bool EachScreen { get { return ToolbarScreens == "each"; } }

        const string BarPlacePrefix = "toolbar.", ScreenToolPrefix = "screenTool.";

        /// <summary>
        /// Where the teacher dragged the toolbar of one monitor («each» mode), keyed by the monitor's area
        /// (<see cref="BarPlace.Key"/>): the shift from its usual place in fractions of the work area, like
        /// <see cref="ToolbarShiftX"/>/<see cref="ToolbarShiftY"/>. False (and 0, 0) when nothing was saved for it.
        /// </summary>
        public static bool BarShiftOn(string screenKey, out double x, out double y)
        {
            x = y = 0;
            string v = Text(BarPlacePrefix + screenKey, null);
            if (v == null) return false;
            var parts = v.Split(',');
            double a, b;
            if (parts.Length != 2
                || !double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out a) || double.IsNaN(a)
                || !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out b) || double.IsNaN(b)) return false;
            x = Math.Max(-1, Math.Min(1, a));
            y = Math.Max(-1, Math.Min(0, b));
            return true;
        }

        static string ShiftText(double x, double y)
        {
            return x.ToString("0.####", CultureInfo.InvariantCulture) + "," + y.ToString("0.####", CultureInfo.InvariantCulture);
        }

        /// <summary>Remembers the toolbar's place on one monitor (written without announcing: nothing to rebuild).</summary>
        public static void SetBarShiftOn(string screenKey, double x, double y) { Put(BarPlacePrefix + screenKey, ShiftText(x, y), false); }

        /// <summary>
        /// Once («toolbarPlaceMoved»): the place the single toolbar had (toolbarScreen/X/Y) becomes the place of the
        /// toolbar of that monitor (of the main one, 'mainKey', for settings from before monitors were remembered), so a
        /// bar the teacher had moved stays where it was. A monitor that already has its own place keeps it. The old
        /// keys stay for the «one» mode.
        /// </summary>
        public static void MoveOldBarPlace(string mainKey)
        {
            if (Flag("toolbarPlaceMoved", false)) return;
            store["toolbarPlaceMoved"] = "1";
            if (store.ContainsKey("toolbarX") || store.ContainsKey("toolbarY"))
            {
                RECT r;
                string key = BarPlace.TryParse(ToolbarScreen, out r) ? BarPlace.Key(r) : mainKey;
                if (!string.IsNullOrEmpty(key) && !store.ContainsKey(BarPlacePrefix + key)) store[BarPlacePrefix + key] = ShiftText(ToolbarShiftX, ToolbarShiftY);
            }
            Write();
        }

        static readonly string[] ToolIds = { "mouse", "pointer", "type", "shape", "stamp", "draw", "vanish", "hl", "eraser", "image" };

        /// <summary>
        /// The tool last in hand on one monitor («each» mode; owner 02/12: each monitor keeps its own mode, so a laptop
        /// left in Chuột under Presenter View starts in Chuột next time). Null when that monitor has none yet.
        /// </summary>
        public static string ScreenTool(string screenKey)
        {
            string v = Text(ScreenToolPrefix + screenKey, null);
            return v != null && ToolIds.Contains(v) ? v : null;
        }

        /// <summary>Remembers the tool of one monitor (not announced: the board already has it).</summary>
        public static void SetScreenTool(string screenKey, string tool)
        {
            if (tool != null && ToolIds.Contains(tool)) Put(ScreenToolPrefix + screenKey, tool, false);
        }

        /// <summary>
        /// The «Lớp học» panel (YC-031): open, or folded into its slim tab (the default, so nothing covers the slide until
        /// the teacher asks), and the side of the screen it docks at (left | right). Written without announcing: the app
        /// redraws the panel itself. No row in Cài đặt yet.
        /// </summary>
        public static bool ClassPanelOpen { get { return Flag("classPanel", false); } set { Put("classPanel", value ? "1" : "0", false); } }
        public static string ClassPanelSide { get { return OneOf("classPanelSide", "left", new[] { "left", "right" }); } set { Put("classPanelSide", value == "right" ? "right" : "left", false); } }
        /// <summary>
        /// Where the teacher dropped the panel (YC-034): "" docked at its side, else its top left corner as fractions of the
        /// work area ("0.3,0.2"), on the monitor kept in <see cref="ClassPanelScreen"/> ("" = the toolbar's).
        /// </summary>
        public static string ClassPanelPlace { get { return Text("classPanelPlace", ""); } set { Put("classPanelPlace", value ?? "", false); } }
        public static string ClassPanelScreen { get { return Text("classPanelScreen", ""); } set { Put("classPanelScreen", value ?? "", false); } }

        /// <summary>The typing panel's place (fraction of the work area for its top left corner; negative = automatic) and size.</summary>
        public static double TypePanelX { get { return Number("typeX", -1, -1, 1); } set { Put("typeX", value.ToString("0.####", CultureInfo.InvariantCulture), false); } }
        public static double TypePanelY { get { return Number("typeY", -1, -1, 1); } set { Put("typeY", value.ToString("0.####", CultureInfo.InvariantCulture), false); } }
        public static double TypePanelSize { get { return Number("typeSize", 1, 0.6, 1.5); } set { Put("typeSize", value.ToString("0.###", CultureInfo.InvariantCulture), false); } }

        // ---- anonymous usage counts (see Usage) ----

        /// <summary>Send anonymous usage counts. On by default; switching it off also forgets the random id.</summary>
        public static bool UsageStats
        {
            get { return Flag("usageStats", true); }
            set { SetFlag("usageStats", value); if (!value) Usage.Forget(); }
        }

        /// <summary>A random id made on this computer the first time counts are sent; tells computers apart, nothing more.</summary>
        public static string DeviceId { get { return Text("deviceId", ""); } set { Put("deviceId", value ?? "", false); } }

        public static string EnsureDeviceId()
        {
            string id = DeviceId;
            if (!System.Text.RegularExpressions.Regex.IsMatch(id, "^[0-9a-f]{32}$")) { id = Guid.NewGuid().ToString("N"); DeviceId = id; }
            return id;
        }

        // ---- classroom tools ----

        public static int TimerSeconds { get { return (int)Number("timerSeconds", 300, 1, 5999); } set { Put("timerSeconds", value.ToString(CultureInfo.InvariantCulture), false); } }
        public static int GroupCount { get { return (int)Number("groupCount", 4, 2, 12); } set { Put("groupCount", value.ToString(CultureInfo.InvariantCulture), false); } }
        public static int TeamCount { get { return (int)Number("teamCount", 4, 2, 8); } set { Put("teamCount", value.ToString(CultureInfo.InvariantCulture), false); } }
        /// <summary>The class being taught (its file id in the lop folder; see ClassBook).</summary>
        public static string CurrentClass { get { return Text("currentClass", ""); } set { Put("currentClass", value ?? "", false); } }

        /// <summary>Faint ruled lines across the screen while typing, and the next line snaps to them.</summary>
        public static bool TypeLines { get { return Flag("typeLines", true); } set { SetFlag("typeLines", value); } }
        /// <summary>The «Ký hiệu toán» row under the typing panel is shown (YC-053: hidden at first, remembered).</summary>
        public static bool TypeSymbols { get { return Flag("typeSymbols", false); } set { SetFlag("typeSymbols", value); } }

        public static void ResetPlaces()
        {
            foreach (var key in new[] { "toolbarX", "toolbarY", "toolbarScreen", "typeX", "typeY", "typeSize" }) store.Remove(key);
            foreach (var key in store.Keys.Where(k => k.StartsWith(BarPlacePrefix, StringComparison.Ordinal)).ToList()) store.Remove(key);   // every monitor's bar
            Write();
            if (Changed != null) Changed();
        }

        /// <summary>Back to the defaults. Start-with-Windows (kept by Windows) and the first-run flag stay as they are.</summary>
        public static void ResetAll()
        {
            string welcome;
            bool hadWelcome = store.TryGetValue("welcomeShown", out welcome);
            store.Clear();
            if (hadWelcome) store["welcomeShown"] = welcome;
            Write();
            if (Changed != null) Changed();
        }

        // ---- installed from the Microsoft Store (an MSIX package)? ----

        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern int GetCurrentPackageFullName(ref int length, StringBuilder name);

        static bool? packaged;

        /// <summary>
        /// True when running from an MSIX package. Such an app cannot add itself to HKCU\...\Run; it starts with Windows
        /// through the startup task in its manifest, which the teacher switches on in Windows Settings.
        /// </summary>
        public static bool Packaged
        {
            get
            {
                if (packaged == null)
                {
                    int length = 0;
                    try { packaged = GetCurrentPackageFullName(ref length, null) != 15700; }   // 15700 = APPMODEL_ERROR_NO_PACKAGE
                    catch (EntryPointNotFoundException) { packaged = false; }               // before Windows 8
                }
                return packaged.Value;
            }
        }

        // ---- start with Windows (a value under HKCU\...\Run; packaged copies use their startup task instead) ----

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", RunName = "PhanTrang";

        public static bool LaunchAtLogin
        {
            get
            {
                if (Packaged) return false;
                try { using (var run = Registry.CurrentUser.OpenSubKey(RunKey)) return run != null && run.GetValue(RunName) != null; }
                catch (System.Security.SecurityException) { return false; }
                catch (UnauthorizedAccessException) { return false; }
            }
            set
            {
                if (Packaged) return;
                try
                {
                    using (var run = Registry.CurrentUser.CreateSubKey(RunKey))
                    {
                        if (value) run.SetValue(RunName, "\"" + Application.ExecutablePath + "\"");
                        else run.DeleteValue(RunName, false);
                    }
                }
                catch (System.Security.SecurityException) { }
                catch (UnauthorizedAccessException) { }
                if (Changed != null) Changed();
            }
        }
    }
}
