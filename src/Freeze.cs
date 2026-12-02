using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace PhanTrang
{
    /// <summary>
    /// A still picture of the screen being taught on, taken when the teacher zooms in off the board: it is shown in
    /// place of the live screen, can be zoomed, moved and written on like a board page, and is thrown away when the
    /// zoom ends; what was written on it goes onto the live screen (<see cref="SheetBook.Unfreeze"/>). It is never
    /// one of the board's pages.
    /// </summary>
    public sealed class FrozenSheet : Sheet, IDisposable
    {
        Bitmap backdrop;

        /// <summary>The picture of the screen, exactly the canvas size (32 bpp premultiplied, opaque).</summary>
        public Bitmap Backdrop { get { return backdrop; } }

        public FrozenSheet(Bitmap shot) { backdrop = shot; }

        public void Dispose()
        {
            if (backdrop != null) backdrop.Dispose();
            backdrop = null;
            Clear();
        }
    }

    /// <summary>
    /// Takes the picture of one monitor. <see cref="Grab"/> can be replaced (the self-tests give a made-up picture).
    /// The picture is read from the screen without CAPTUREBLT; Phấn Trắng's own layered windows (the ink layer, the
    /// toolbar) are hidden first anyway, because whether a capture without CAPTUREBLT shows layered windows depends on
    /// the Windows version.
    /// </summary>
    public static class ScreenCapture
    {
        /// <summary>The monitor area (desktop pixels; may be negative) → a new bitmap of exactly that size.</summary>
        public static Func<RECT, Bitmap> Grab = FromScreen;

        [DllImport("dwmapi.dll")]
        static extern int DwmFlush();

        /// <summary>Waits until the desktop has been composed again (so a window just hidden is gone from it).</summary>
        public static void Settle()
        {
            try { DwmFlush(); DwmFlush(); }
            catch (Exception) { System.Threading.Thread.Sleep(40); }   // no desktop composition: give it two frames
        }

        /// <summary>The real screen. The process is per-monitor DPI aware, so the area and the pixels are both physical pixels.</summary>
        public static Bitmap FromScreen(RECT m)
        {
            int w = Math.Max(1, m.Width), h = Math.Max(1, m.Height);
            using (var raw = new Bitmap(w, h, PixelFormat.Format32bppRgb))
            {
                using (var g = Graphics.FromImage(raw)) g.CopyFromScreen(m.Left, m.Top, 0, 0, new Size(w, h), CopyPixelOperation.SourceCopy);
                return Opaque(raw, w, h);
            }
        }

        /// <summary>A 32 bpp premultiplied copy of 'src' of exactly w x h (scaled if its size differs), fully opaque.</summary>
        public static Bitmap Opaque(Image src, int w, int h)
        {
            var b = new Bitmap(Math.Max(1, w), Math.Max(1, h), PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(b))
            {
                g.Clear(Color.Black);
                g.CompositingMode = CompositingMode.SourceOver;
                bool same = src.Width == b.Width && src.Height == b.Height;
                g.InterpolationMode = same ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = same ? PixelOffsetMode.None : PixelOffsetMode.Half;
                using (var ia = new ImageAttributes())
                {
                    ia.SetWrapMode(WrapMode.TileFlipXY);
                    g.DrawImage(src, new Rectangle(0, 0, b.Width, b.Height), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, ia);
                }
            }
            return b;
        }
    }
}
