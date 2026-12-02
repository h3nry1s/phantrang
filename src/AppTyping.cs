using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace PhanTrang
{
    /// <summary>Typing, dialogs over the board, and pictures.</summary>
    sealed partial class TeacherApp
    {
        TypePanel typePanel;
        MonitorBoard typeBoard;   // the board being typed on

        /// <summary>The board the typing panel writes on: where «Gõ chữ» last clicked, else the toolbar's.</summary>
        MonitorBoard TypeBoard { get { var b = typeBoard; return b != null && boards.All.Contains(b) ? b : Main; } }

        // ---- typing ----

        void OpenTyping() { OpenTyping(TypeBoard); }

        /// <summary>Opens the typing panel for board 'b'; a line half typed on another board is put down there first.</summary>
        void OpenTyping(MonitorBoard b)
        {
            if (!on) return;
            var was = TypeBoard;
            if (was != b)
            {
                if (typePanel != null && !typePanel.IsDisposed && typePanel.Typed.Trim().Length > 0) { was.Stage.CommitTyping(); typePanel.ClearText(); }
                was.Stage.StopTyping();
            }
            typeBoard = b;
            // one panel for all monitors (there is one keyboard), drawn for the DPI of the monitor typed on
            var tw = TypeWork;
            double size = Settings.TypePanelSize, scale = Math.Min(TypeScale * size, (tw.Width - 16) / (double)TypePanel.PanelW);   // never wider than the screen
            if (typePanel != null && !typePanel.IsDisposed && Math.Abs(scale - typePanelScale) > 0.01 && typePanel.Typed.Length == 0)
            {
                typePanel.Hide();
                typePanel.Dispose();
                typePanel = null;
            }
            if (typePanel == null || typePanel.IsDisposed)
            {
                typePanelScale = scale;
                typePanel = new TypePanel(scale, size);
                typePanel.TextTyped += text => ShowLine(TypeBoard.Stage, text);
                typePanel.LookChanged += () => ShowLine(TypeBoard.Stage, typePanel.Typed);
                typePanel.Commit += () => { TypeBoard.Stage.CommitTyping(); typePanel.ClearText(); Refresh(); };
                typePanel.RemoveLast += () => { TypeBoard.Stage.RemoveLastLine(); Refresh(); };
                typePanel.CloseRequested += () => SetTool(TypeBoard, "pointer");
                typePanel.Moved += RememberTypePanelPlace;
                typePanel.Resized += factor =>
                {
                    RememberTypePanelPlace();
                    Settings.TypePanelSize = Math.Max(0.6, Math.Min(1.5, typePanel.SizeSetting * factor));
                    Post(RebuildTypePanel);   // not from inside the panel's own event
                };
            }
            var st = b.Stage;
            ShowLine(st, typePanel.Typed);
            // the panel keeps clear of the line being typed, where it shows on screen
            var caret = st.ToScreen(st.Caret);
            int caretTop = b.Monitor.Top + (int)caret.Y, caretBottom = caretTop + (int)(TypingScreenPx * 1.3f);
            if (st.TypingFrame.Height > 0) caretBottom = Math.Max(caretBottom, b.Monitor.Top + (int)st.ToScreen(st.TypingFrame).Bottom);   // tall fonts, ô li sizes
            typePanel.Open(tw, b.Bar.ScreenTop, b.Bar.ScreenBottom, caretTop, caretBottom);   // on that board's monitor, clear of its bar
            UpdateInput();
            Frame();
        }

        /// <summary>Shows the line being typed on 'st' in the chosen font and size (on «Vở ô li»: its ô li size, YC-052).</summary>
        void ShowLine(Stage st, string text)
        {
            st.ShowTyping(text, Settings.TextFont, TypingPx, Catalog.OliRows);
            if (typePanel != null && !typePanel.IsDisposed) typePanel.SetOli(st.OliTyping);
        }

        double typePanelScale;

        /// <summary>The work area of the monitor typed on (the typing panel stays inside it; its place is kept as fractions of it).</summary>
        RECT TypeWork { get { var w = TypeBoard.Screen.Work; return w.Width > 0 && w.Height > 0 ? w : work; } }
        double TypeScale { get { var s = TypeBoard.Screen.Scale; return s > 0 ? s : screenScale; } }

        void RememberTypePanelPlace()
        {
            var w = TypeWork;
            if (typePanel == null || typePanel.IsDisposed || w.Width <= 0 || w.Height <= 0) return;
            Settings.TypePanelX = Math.Max(0, (typePanel.Left - w.Left) / (double)w.Width);
            Settings.TypePanelY = Math.Max(0, (typePanel.Top - w.Top) / (double)w.Height);
        }

        /// <summary>Builds the typing panel again at the size now chosen, keeping what was typed.</summary>
        void RebuildTypePanel()
        {
            if (typePanel == null || typePanel.IsDisposed) return;
            bool wasOpen = typePanel.Visible;
            string text = typePanel.Typed;
            var old = typePanel;
            typePanel = null;
            old.Hide();
            old.Dispose();
            if (!wasOpen || !on || TypeBoard.Tools.Tool != "type") return;
            OpenTyping();
            if (typePanel != null) { typePanel.SetText(text); ShowLine(TypeBoard.Stage, text); }
        }

        /// <summary>Hides the typing panel; a line typed but not yet put down goes onto the page.</summary>
        void CloseTyping() { CloseTyping(TypeBoard); }

        /// <summary>The same for board 'b' (the one typed on, even when its monitor has just gone away: YC-043).</summary>
        void CloseTyping(MonitorBoard b)
        {
            var st = b.Stage;
            if (typePanel != null && !typePanel.IsDisposed)
            {
                if (typePanel.Typed.Trim().Length > 0) st.CommitTyping();
                typePanel.ClearText();
                typePanel.Hide();
            }
            st.StopTyping();
            UpdateInput();
            if (on) Frame();
        }

        void RefreshTyping()
        {
            if (typePanel != null && typePanel.Visible) ShowLine(TypeBoard.Stage, typePanel.Typed);
        }

        // ---- dialogs over the board ----

        /// <summary>
        /// Shows a dialog above the board. Meanwhile the Windows pointer is back and clicks are not captured.
        /// The invisible owner keeps the dialog on the monitor in use and above the topmost ink layers.
        /// </summary>
        T OverBoard<T>(Func<IWin32Window, T> show) { return OverBoard(show, work); }

        /// <summary>A dialog over the board, on the monitor of the work area 'area'.</summary>
        T OverBoard<T>(Func<IWin32Window, T> show, RECT area)
        {
            dialogOpen = true;
            UpdateInput();
            if (on) Frame();
            using (var owner = new Form { ShowInTaskbar = false, TopMost = true, FormBorderStyle = FormBorderStyle.None, Size = new Size(1, 1), StartPosition = FormStartPosition.Manual, Opacity = 0 })
            {
                owner.Location = new Point(area.Left + area.Width / 2, area.Top + area.Height / 4);
                owner.Show();
                try { return show(owner); }
                finally
                {
                    owner.Close();
                    dialogOpen = false;
                    UpdateInput();
                    if (on) { Frame(); Restack(); }
                }
            }
        }

        void Say(string text, bool problem = false)
        {
            OverBoard(o => MessageBox.Show(o, text, "Phấn Trắng", MessageBoxButtons.OK, problem ? MessageBoxIcon.Warning : MessageBoxIcon.Information));
        }

        void MinimizeSettings() { if (settingsWin != null && !settingsWin.IsDisposed) settingsWin.WindowState = FormWindowState.Minimized; }

        /// <summary>Picks a picture for the main board (Cài đặt, the tray).</summary>
        public void AddImage() { AddImage(null); }

        /// <summary>
        /// Picks a picture for board 'b' (the board of the bar where «Ảnh» was pressed; null: the main one); it then
        /// follows the pointer on that board until the teacher clicks where it goes.
        /// </summary>
        void AddImage(MonitorBoard b)
        {
            var area = b != null && b.Screen.Work.Width > 0 ? b.Screen.Work : work;
            string path = OverBoard(o =>
            {
                using (var d = new OpenFileDialog { Filter = "Ảnh (*.png; *.jpg; *.jpeg; *.bmp; *.gif)|*.png;*.jpg;*.jpeg;*.bmp;*.gif", Title = "Thêm ảnh vào trang", InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures) })
                    return d.ShowDialog(o) == DialogResult.OK ? d.FileName : null;
            }, area);
            if (path == null) return;
            PictureMark picture;
            try
            {
                if (new FileInfo(path).Length > PictureMark.MaxFileBytes) { Say("Ảnh này lớn quá (trên 30 MB). Thầy cô chọn ảnh nhỏ hơn nhé.", true); return; }
                picture = PictureMark.FromBytes(File.ReadAllBytes(path));
            }
            catch (InvalidDataException e) { Say(e.Message, true); return; }
            catch (Exception e) { Log.Write("thêm ảnh: " + e); Say("Không mở được ảnh này.", true); return; }
            MinimizeSettings();
            if (!on) TurnOn();
            if (!on) return;
            if (b == null || !boards.All.Contains(b)) b = Main;
            var st = b.Stage;
            if (!st.Book.OnBoard) SetBoard(b, st.Book.PageBoard ?? Settings.BoardKind);   // pictures go on the board only
            if (b == TypeBoard) CloseTyping();
            Usage.Count("image.add");
            st.Pictures.Begin(picture, st.ToPage(b.ToLayer(Win32.CursorPos())));
            UpdateInput();
            b.Bar.Coach(new[] { new[] { "Bấm", "vào chỗ muốn đặt ảnh" }, new[] { "Esc", "để thôi" } });
            Refresh();
        }
    }
}
