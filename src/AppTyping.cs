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

        // ---- typing ----

        void OpenTyping()
        {
            if (!on) return;
            if (typePanel == null || typePanel.IsDisposed)
            {
                double size = Settings.TypePanelSize;
                typePanel = new TypePanel(Math.Min(screenScale * size, (work.Width - 16) / (double)TypePanel.PanelW), size);   // never wider than the screen
                typePanel.TextTyped += text => Stage.ShowTyping(text, Settings.TextFont, TypingPx);
                typePanel.LookChanged += () => Stage.ShowTyping(typePanel.Typed, Settings.TextFont, TypingPx);
                typePanel.Commit += () => { Stage.CommitTyping(); typePanel.ClearText(); Refresh(); };
                typePanel.RemoveLast += () => { Stage.RemoveLastLine(); Refresh(); };
                typePanel.CloseRequested += () => SetTool("pointer");
                typePanel.Moved += RememberTypePanelPlace;
                typePanel.Resized += factor =>
                {
                    RememberTypePanelPlace();
                    Settings.TypePanelSize = Math.Max(0.6, Math.Min(1.5, typePanel.SizeSetting * factor));
                    Post(RebuildTypePanel);   // not from inside the panel's own event
                };
            }
            Stage.ShowTyping(typePanel.Typed, Settings.TextFont, TypingPx);
            // the panel keeps clear of the line being typed, where it shows on screen
            var caret = Stage.ToScreen(Stage.Caret);
            int caretTop = layer.Monitor.Top + (int)caret.Y;
            typePanel.Open(work, toolbar.ScreenTop, toolbar.ScreenBottom, caretTop, caretTop + (int)(TypingScreenPx * 1.3f));
            UpdateInput();
            Frame();
        }

        void RememberTypePanelPlace()
        {
            if (typePanel == null || typePanel.IsDisposed || work.Width <= 0 || work.Height <= 0) return;
            Settings.TypePanelX = Math.Max(0, (typePanel.Left - work.Left) / (double)work.Width);
            Settings.TypePanelY = Math.Max(0, (typePanel.Top - work.Top) / (double)work.Height);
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
            if (!wasOpen || !on || Settings.Tool != "type") return;
            OpenTyping();
            if (typePanel != null) { typePanel.SetText(text); Stage.ShowTyping(text, Settings.TextFont, TypingPx); }
        }

        /// <summary>Hides the typing panel; a line typed but not yet put down goes onto the page.</summary>
        void CloseTyping()
        {
            if (typePanel != null && !typePanel.IsDisposed)
            {
                if (typePanel.Typed.Trim().Length > 0) Stage.CommitTyping();
                typePanel.ClearText();
                typePanel.Hide();
            }
            Stage.StopTyping();
            UpdateInput();
            if (on) Frame();
        }

        void RefreshTyping()
        {
            if (typePanel != null && typePanel.Visible) Stage.ShowTyping(typePanel.Typed, Settings.TextFont, TypingPx);
        }

        // ---- dialogs over the board ----

        /// <summary>
        /// Shows a dialog above the board. Meanwhile the Windows pointer is back and clicks are not captured.
        /// The invisible owner keeps the dialog on the monitor in use and above the topmost layer.
        /// </summary>
        T OverBoard<T>(Func<IWin32Window, T> show)
        {
            dialogOpen = true;
            UpdateInput();
            if (on) Frame();
            using (var owner = new Form { ShowInTaskbar = false, TopMost = true, FormBorderStyle = FormBorderStyle.None, Size = new Size(1, 1), StartPosition = FormStartPosition.Manual, Opacity = 0 })
            {
                owner.Location = new Point(work.Left + work.Width / 2, work.Top + work.Height / 4);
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

        /// <summary>Picks a picture; it then follows the pointer on the board until the teacher clicks where it goes.</summary>
        public void AddImage()
        {
            string path = OverBoard(o =>
            {
                using (var d = new OpenFileDialog { Filter = "Ảnh (*.png; *.jpg; *.jpeg; *.bmp; *.gif)|*.png;*.jpg;*.jpeg;*.bmp;*.gif", Title = "Thêm ảnh vào trang", InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures) })
                    return d.ShowDialog(o) == DialogResult.OK ? d.FileName : null;
            });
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
            if (!Stage.Book.OnBoard) SetBoard(Stage.Book.PageBoard ?? Settings.BoardKind);   // pictures go on the board only
            CloseTyping();
            Usage.Count("image.add");
            Stage.Pictures.Begin(picture, Stage.ToPage(ToLayer(Win32.CursorPos())));
            UpdateInput();
            toolbar.Coach(new[] { new[] { "Bấm", "vào chỗ muốn đặt ảnh" }, new[] { "Esc", "để thôi" } });
            Refresh();
        }
    }
}
