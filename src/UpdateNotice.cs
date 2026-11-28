using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PhanTrang
{
    /// <summary>
    /// «Tự cập nhật»'s small notice at the bottom right of the screen: title, one or two lines, «Cài khi tắt app» and
    /// «Cài ngay» (for a mandatory update «Cài ngay» comes first). Never takes the focus from the slide.
    /// Every text height comes from the font's own measure (descenders and marks such as ạ ợ ụ are never cut).
    /// </summary>
    sealed class UpdateNotice : Form
    {
        public const int BaseWidth = 380;
        readonly float k;
        readonly bool mandatory;
        public readonly RoundButton First, Second;
        /// <summary>Where the title and the body are drawn (the tests compare them with the font's line height).</summary>
        public Rectangle TitleRect, BodyRect;

        public event Action<bool> Answered;   // true = «Cài ngay»

        public string TitleText { get { return mandatory ? AutoUpdater.MandatoryTitle : AutoUpdater.Title; } }
        public string BodyText { get { return mandatory ? AutoUpdater.MandatoryBody : AutoUpdater.Body; } }

        public UpdateNotice(bool mandatory, float k)
        {
            this.k = k;
            this.mandatory = mandatory;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.White;
            Text = "Phấn Trắng";
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);

            // mandatory: «Cài ngay» first and green; otherwise the quiet choice first
            First = new RoundButton(mandatory ? AutoUpdater.NowButton : AutoUpdater.LaterButton, RoundButton.Kind.Primary, k);
            Second = new RoundButton(mandatory ? AutoUpdater.LaterButton : AutoUpdater.NowButton, RoundButton.Kind.Secondary, k);
            First.Click += (s, e) => Answer(mandatory);
            Second.Click += (s, e) => Answer(!mandatory);
            Controls.Add(First);
            Controls.Add(Second);
            DoLayout();
        }

        int S(float v) { return (int)Math.Round(v * k); }

        void DoLayout()
        {
            int w = S(BaseWidth), pad = S(18), textW = w - 2 * pad;
            using (var tf = Ui.ItemTitle(k))
            using (var bf = Ui.Body(k))
            {
                int th = LineHeight(TitleText, tf, textW), bh = LineHeight(BodyText, bf, textW);
                TitleRect = new Rectangle(pad, pad, textW, th);
                BodyRect = new Rectangle(pad, TitleRect.Bottom + S(4), textW, bh);
            }
            int y = BodyRect.Bottom + S(14);
            First.Location = new Point(pad, y);
            Second.Location = new Point(First.Right + S(8), y);
            ClientSize = new Size(w, y + First.Height + pad);
        }

        /// <summary>The height a text needs at this width: GDI's own measure (all lines, the font's full line height).</summary>
        public static int LineHeight(string text, Font f, int width)
        {
            return Math.Max(Ui.Measure(text, f, width, true).Height + Ui.Extra(f), Ui.LineHeight(f));
        }

        void Answer(bool now)
        {
            var a = Answered;
            if (a != null) a(now);
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var p = base.CreateParams;
                p.ExStyle |= Win32.Ws.ExToolWindow | Win32.Ws.ExTopmost | Win32.Ws.ExNoActivate;
                return p;
            }
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Ui.RoundWindow(Handle); }

        /// <summary>Bottom right of the work area of the screen 'screen'.</summary>
        public void Place(Rectangle work)
        {
            Location = new Point(work.Right - Width - S(16), work.Bottom - Height - S(16));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.White);
            using (var pen = new Pen(Theme.LineStrong, 1)) g.DrawRectangle(pen, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
            using (var bar = new SolidBrush(mandatory ? Theme.Red : Theme.Green)) g.FillRectangle(bar, 0, 0, S(5), ClientSize.Height);
            using (var tf = Ui.ItemTitle(k))
            using (var bf = Ui.Body(k))
            {
                Ui.Text(g, TitleText, tf, Theme.Ink, TitleRect, TextFormatFlags.WordBreak);
                Ui.Text(g, BodyText, bf, Theme.Dim, BodyRect, TextFormatFlags.WordBreak);
            }
        }

        /// <summary>The notice drawn into a bitmap, never shown (for the screenshots and the tests).</summary>
        public static Bitmap Picture(bool mandatory, float k)
        {
            using (var n = new UpdateNotice(mandatory, k))
            {
                n.Location = new Point(-20000, -20000);   // off every screen; shown without taking the focus
                n.Show();
                var bmp = new Bitmap(n.Width, n.Height);
                n.DrawToBitmap(bmp, new Rectangle(0, 0, n.Width, n.Height));
                n.Close();
                return bmp;
            }
        }
    }
}
