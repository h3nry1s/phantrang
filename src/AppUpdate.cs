using System;
using System.Drawing;
using System.Diagnostics;
using System.Windows.Forms;

namespace PhanTrang
{
    /// <summary>«Cập nhật» (in the «Thêm» row and Cài đặt › Giới thiệu): get the Store's newer version from inside the app.</summary>
    sealed partial class TeacherApp
    {
        bool updating;

        /// <summary>Checks the Microsoft Store for a newer Phấn Trắng and installs it, or opens its Store page. Never blocks drawing.</summary>
        public async void CheckForUpdate()
        {
            if (updating) return;   // one check at a time; a second press while the Store answers does nothing
            updating = true;
            try
            {
                var outcome = await new StoreUpdate(StoreUpdate.Real(), new UpdateUi(this), Usage.Count).RunAsync();
                string text = StoreUpdate.Message(outcome, VersionText);
                if (text != null) Say(text, outcome == UpdateOutcome.NoStore);
            }
            catch (Exception e) { Log.Write("cập nhật: " + e); }   // RunAsync does not throw; an async void must never take the app down
            finally { updating = false; }
        }

        static string VersionText
        {
            get
            {
                var v = typeof(TeacherApp).Assembly.GetName().Version;
                return v.Major + "." + v.Minor + (v.Build > 0 ? "." + v.Build : "");
            }
        }

        /// <summary>«Cập nhật» shown through the app: tips above the toolbar, questions over the board.</summary>
        sealed class UpdateUi : IUpdateUi
        {
            readonly TeacherApp app;
            Form owner;

            public UpdateUi(TeacherApp app) { this.app = app; }

            public void Status(string text) { app.toolbar.Coach(new[] { new[] { "Cập nhật:", text } }); }

            public bool Confirm(string text)
            {
                return app.OverBoard(o => MessageBox.Show(o, text, "Phấn Trắng", MessageBoxButtons.OKCancel, MessageBoxIcon.Question)) == DialogResult.OK;
            }

            public IntPtr BeginOwner()
            {
                // like the open/save dialogs: a tiny window above the board, and the mouse goes to the Store's dialog
                app.dialogOpen = true;
                app.UpdateInput();
                if (app.on) app.Frame();
                owner = new Form { ShowInTaskbar = false, TopMost = true, FormBorderStyle = FormBorderStyle.None, Size = new Size(1, 1), StartPosition = FormStartPosition.Manual, Opacity = 0 };
                owner.Location = new Point(app.work.Left + app.work.Width / 2, app.work.Top + app.work.Height / 4);
                owner.Show();
                return owner.Handle;
            }

            public void EndOwner()
            {
                if (owner == null) return;   // already given back (the download started)
                owner.Close(); owner.Dispose(); owner = null;
                app.dialogOpen = false;
                app.UpdateInput();
                if (app.on) { app.Frame(); app.Restack(); }
            }

            public bool Open(string address)
            {
                Process.Start(address);
                return true;
            }
        }
    }
}
