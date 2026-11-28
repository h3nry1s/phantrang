using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace PhanTrang
{
    /// <summary>The "Lớp học" tools: countdown, calling names, groups, team points and the geometry instruments.</summary>
    sealed partial class TeacherApp
    {
        /// <summary>Our floating windows: the Windows pointer comes back over them, clicks reach them, and they stay above the board.</summary>
        IEnumerable<Form> Floating
        {
            get
            {
                foreach (var f in new Form[] { settingsWin, typePanel, welcome }) if (f != null) yield return f;
                foreach (var c in cards.ToList()) yield return c;
            }
        }

        static readonly string[][] ClassTools = BarLayout.ClassTools;
        static readonly string[][] Instruments = BarLayout.Instruments;

        /// <summary>An activity whose card is open, or an instrument that is out (lit in the «Lớp học» panel).</summary>
        bool ClassToolOut(string id) { return cards.Any(c => c.Tag as string == id) || (Instruments.Any(t => t[0] == id) && geo.Has(id)); }

        // ---- the «Lớp học» panel at the screen side (YC-031; it replaces the row that opened above the bar) ----

        /// <summary>What the panel shows right now.</summary>
        PanelState PanelNow()
        {
            return new PanelState
            {
                Classes = Classes(), CurrentId = CurrentClassId, Lit = ClassToolOut,
                Open = Settings.ClassPanelOpen, Right = Settings.ClassPanelSide == "right",
            };
        }

        /// <summary>The bar and the panel show the class tools again (a card opened or closed, an instrument, another class).</summary>
        void RefreshClassUi()
        {
            toolbar.Rebuild();
            if (panel.Active) panel.Rebuild();
        }

        /// <summary>Opens the panel or folds it into its tab; remembered for the next lesson.</summary>
        void SetPanelOpen(bool open)
        {
            if (open && !Settings.ClassPanelOpen) Usage.Count("bar.class");
            Settings.ClassPanelOpen = open;
            RefreshClassUi();
        }

        /// <summary>
        /// A press in the panel. Only «« (and the tab) fold or open it: after an activity, an instrument, another class,
        /// «Lớp mới» or «Sửa danh sách» it stays as it is until the teacher folds it (owner, YC-031 b).
        /// </summary>
        void OnPanel(string id)
        {
            if (id == null) return;
            bool open = Settings.ClassPanelOpen, next = PanelLayout.OpenAfter(open, id);
            if (next != open) { SetPanelOpen(next); return; }
            if (id.StartsWith(PanelLayout.ClassPrefix, StringComparison.Ordinal)) { SwitchClass(id.Substring(PanelLayout.ClassPrefix.Length)); return; }   // open cards follow (YC-028)
            switch (id)
            {
                case PanelLayout.NewClass: AddClass(); return;
                case PanelLayout.EditList: EditRoster(); return;
                case PanelLayout.AllClasses: ShowClassMenuBeside(panel.ScreenBoxOf(id)); return;
            }
            if (id.StartsWith("class:", StringComparison.Ordinal)) { toolbar.CloseChoices(); ClassTool(id.Substring(6)); }
        }

        /// <summary>«+ Lớp mới» of the panel: the name over a paused board (like the class menu, YC-029), then its list.</summary>
        void AddClass()
        {
            var made = OverBoard(o => ClassSwitcher.NewClass(o, (float)CardScale));
            if (made != null) EditRoster();
        }

        /// <summary>A "Lớp học" choice: open (or bring forward) a card, or put an instrument out / away.</summary>
        public void ClassTool(string id)
        {
            Usage.Count("class." + id);
            if (Instruments.Any(t => t[0] == id))
            {
                if (!on) TurnOn();
                if (!on) return;
                geo.Toggle(id, work, layer.Monitor.Height > 0 ? layer.Monitor.Height : 1080);
                Restack();
                return;
            }
            var open = cards.FirstOrDefault(c => c.Tag as string == id);
            if (open != null) { open.BringToFront(); Win32.SetWindowPos(open.Handle, Win32.Topmost, 0, 0, 0, 0, Win32.Swp.KeepPlace); return; }
            ClassCard card;
            double k = CardScale;
            switch (id)
            {
                case "timer": card = new TimerCard(k, Sounds); break;
                case "picker": card = new PickerCard(k, Sounds, EditRoster); break;
                case "groups": card = new GroupsCard(k, EditRoster, StartContest); break;
                case "contest": card = new ContestCard(k, Sounds, null, EditRoster); break;
                default: return;
            }
            ShowCard(card, id);
        }

        double CardScale
        {
            get
            {
                var s = on ? screenScale : Win32.ScreenAtCursor().Scale;
                return Math.Max(1, s);
            }
        }

        void ShowCard(ClassCard card, string id)
        {
            card.Tag = id;
            var area = on ? work : Win32.ScreenAtCursor().Work;
            // a little cascade so two cards do not sit exactly on each other
            int shift = cards.Count * (int)(28 * CardScale);
            card.Location = new Point(
                Math.Max(area.Left, Math.Min(area.Right - card.Width, area.Left + (area.Width - card.Width) / 2 + shift)),
                Math.Max(area.Top, Math.Min(area.Bottom - card.Height, area.Top + (area.Height - card.Height) / 3 + shift)));
            card.Closing2 += c => { cards.Remove(c); RefreshClassUi(); };
            cards.Add(card);
            card.Show();
            if (card is TimerCard) WatchCountdown();
            RefreshClassUi();
            if (on) { Restack(); Frame(); }
        }

        /// <summary>Groups become the teams of "Thi đua".</summary>
        void StartContest(IList<string> teams)
        {
            var open = cards.OfType<ContestCard>().FirstOrDefault();
            if (open != null) { open.UseTeams(teams); open.BringToFront(); return; }
            ShowCard(new ContestCard(CardScale, Sounds, teams, EditRoster), "contest");
        }

        /// <summary>The class list editor. True if the teacher saved a list.</summary>
        bool EditRoster()
        {
            bool saved = OverBoard(o =>
            {
                using (var w = new RosterWindow((float)CardScale)) { w.TopMost = true; return w.ShowDialog(o) == DialogResult.OK; }
            });
            if (saved) foreach (var p in cards.OfType<PickerCard>()) p.Reload();
            return saved;
        }

        ToolStripMenuItem ClassMenu()
        {
            var item = Entry("Lớp học", null, "class");
            item.DropDown.Renderer = menu.Renderer;
            item.DropDown.Font = menu.Font;
            foreach (var t in ClassTools) { string id = t[0]; item.DropDownItems.Add(Entry(t[1], () => ClassTool(id), id)); }
            item.DropDownItems.Add(new ToolStripSeparator());
            foreach (var t in Instruments) { string id = t[0]; item.DropDownItems.Add(Entry(t[2], () => ClassTool(id), t[1])); }
            item.DropDownItems.Add(new ToolStripSeparator());
            var current = Entry("Lớp đang dạy", null, "groups");
            current.DropDown.Renderer = menu.Renderer;
            current.DropDown.Font = menu.Font;
            current.DropDownItems.Add(new ToolStripMenuItem("…"));   // filled when it opens
            current.DropDownOpening += (s, e) =>
            {
                current.DropDownItems.Clear();
                string id = CurrentClassId;
                foreach (var c in Classes())
                {
                    string pick = c.Id;
                    var entry = Entry(c.Name, () => SwitchClass(pick));
                    entry.Checked = pick == id;
                    current.DropDownItems.Add(entry);
                }
                if (current.DropDownItems.Count == 0) current.DropDownItems.Add(new ToolStripMenuItem("Chưa có lớp") { Enabled = false });
            };
            item.DropDownItems.Add(current);
            item.DropDownItems.Add(Entry("Danh sách lớp…", () => EditRoster(), "picker"));
            return item;
        }

        // ---- the class being taught: for a class button on the bar (YC-018) ----

        /// <summary>The name of the class being taught ("6A"), or null when there is no class yet.</summary>
        public string CurrentClassName { get { return ClassBook.CurrentName; } }
        public string CurrentClassId { get { return ClassBook.CurrentId; } }

        /// <summary>The teacher's classes in natural order (6A, 6B, 10A).</summary>
        public IList<ClassInfo> Classes() { return ClassBook.List(); }

        /// <summary>Teach another class: open Gọi tên, Chia nhóm and Thi đua cards follow at once. False if there is no such class.</summary>
        public bool SwitchClass(string id)
        {
            bool ok = ClassBook.Switch(id);
            if (ok) Usage.Count("class.switch");
            return ok;
        }

        /// <summary>The class menu (classes, «Lớp mới…», «Sửa danh sách…») shown under a control, e.g. a bar button.</summary>
        public void ShowClassMenu(Control owner, Point at) { ClassSwitcher.Show(owner, at, (float)CardScale, EditRoster); }

        /// <summary>Raised when the class being taught, its name or its list changes (to update a label).</summary>
        public event Action ClassChanged { add { ClassBook.Changed += value; } remove { ClassBook.Changed -= value; } }

        // ---- the «Lớp học» button on the bar (YC-018): its class label, the countdown badge, the class picker ----

        bool classWatched;

        /// <summary>The class name for the bar; the first time, the bar starts following class changes.</summary>
        string ClassOnBar()
        {
            if (!classWatched)
            {
                classWatched = true;
                ClassChanged += () => { if (toolbar != null) RefreshClassUi(); };
            }
            return CurrentClassName;
        }

        /// <summary>Seconds left on a running countdown card (the least, if several), or -1.</summary>
        double TimerLeft
        {
            get
            {
                double left = -1;
                foreach (var t in cards.OfType<TimerCard>())
                {
                    double s = t.SecondsLeft;
                    if (s >= 0 && (left < 0 || s < left)) left = s;
                }
                return left;
            }
        }

        System.Windows.Forms.Timer badgeTicker;
        string badgeShown;

        /// <summary>While a countdown card is open, redraws the bar each time the badge's text changes (once a second while it runs).</summary>
        void WatchCountdown()
        {
            if (badgeTicker != null) return;
            badgeShown = BarLayout.Badge(TimerLeft);
            badgeTicker = new System.Windows.Forms.Timer { Interval = 250 };
            badgeTicker.Tick += (s, e) =>
            {
                bool open = cards.OfType<TimerCard>().Any();
                string now = open ? BarLayout.Badge(TimerLeft) : null;
                if (now != badgeShown) { badgeShown = now; toolbar.Rebuild(); }
                if (!open) { badgeTicker.Stop(); badgeTicker.Dispose(); badgeTicker = null; }
            };
            badgeTicker.Start();
        }

        /// <summary>The window the «Lớp mới…» dialog of the panel's class menu belongs to (never shown; the dialog is topmost itself).</summary>
        Form classMenuOwner;

        /// <summary>«Tất cả n lớp…» in the panel (more classes than it lists): the class menu beside it, the panel stays open.</summary>
        void ShowClassMenuBeside(Rectangle box)
        {
            if (box.IsEmpty) { var p = Cursor.Position; box = new Rectangle(p.X, p.Y, 1, 1); }
            if (classMenuOwner == null || classMenuOwner.IsDisposed)
                classMenuOwner = new Form { ShowInTaskbar = false, FormBorderStyle = FormBorderStyle.None, Size = new Size(1, 1), StartPosition = FormStartPosition.Manual, Opacity = 0 };
            var made = classMenuOwner.Handle;   // so the menu can be disposed through it once closed
            var area = Win32.ScreenAt(box.X, box.Y).Work;
            classMenuOwner.Location = new Point(area.Left + area.Width / 2, area.Top + area.Height / 3);
            var picker = ClassSwitcher.Menu(classMenuOwner, (float)CardScale, EditRoster);
            picker.Opened += (s, e) => MenuShown(true);
            picker.Closed += (s, e) =>
            {
                MenuShown(false);
                classMenuOwner.BeginInvoke(new Action(picker.Dispose));
            };
            bool right = Settings.ClassPanelSide == "right";
            picker.Show(new Point(right ? box.Left - 4 : box.Right + 4, box.Top), right ? ToolStripDropDownDirection.BelowLeft : ToolStripDropDownDirection.BelowRight);
        }
    }
}
