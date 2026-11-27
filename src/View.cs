using System;
using System.Drawing;

namespace PhanTrang
{
    /// <summary>
    /// How a board page is looked at: marks live in page coordinates (the page is as big as the screen) and are shown
    /// at screen = page × Zoom + (PanX, PanY). The page always covers the whole screen: Zoom is never below 1 and
    /// the pan is kept so no edge of the page comes into view. Version changes on every real change, so a painter
    /// can tell that everything must be drawn again.
    /// </summary>
    public sealed class View
    {
        public const float MinZoom = 1;
        public const float MaxZoom = 4;

        float zoom = 1, panX, panY;
        int w = 1, h = 1;

        public float Zoom { get { return zoom; } }
        public float PanX { get { return panX; } }
        public float PanY { get { return panY; } }
        public int W { get { return w; } }
        public int H { get { return h; } }
        /// <summary>Goes up by one on every change of zoom or pan.</summary>
        public int Version { get; private set; }
        /// <summary>Zoom 1, no pan: page and screen coordinates are the same.</summary>
        public bool IsIdentity { get { return zoom == 1 && panX == 0 && panY == 0; } }

        /// <summary>The screen (and page) size. Changing it goes back to 100 %.</summary>
        public void SetSize(int width, int height)
        {
            width = Math.Max(1, width); height = Math.Max(1, height);
            if (width == w && height == h) return;
            w = width; h = height;
            Reset();
        }

        public void Reset() { Set(1, 0, 0); }

        public PointF ToScreen(PointF p) { return new PointF(p.X * zoom + panX, p.Y * zoom + panY); }

        public RectangleF ToScreen(RectangleF r)
        {
            return new RectangleF(r.X * zoom + panX, r.Y * zoom + panY, r.Width * zoom, r.Height * zoom);
        }

        public PointF ToPage(PointF s) { return new PointF((s.X - panX) / zoom, (s.Y - panY) / zoom); }

        public RectangleF ToPage(RectangleF r)
        {
            return new RectangleF((r.X - panX) / zoom, (r.Y - panY) / zoom, r.Width / zoom, r.Height / zoom);
        }

        /// <summary>Multiplies the zoom by factor (kept within MinZoom..MaxZoom); the page point under 'screen' stays there.</summary>
        public void ZoomAt(PointF screen, float factor)
        {
            if (!(factor > 0)) return;
            var page = ToPage(screen);
            float z = Clamp(zoom * factor, MinZoom, MaxZoom);
            Set(z, screen.X - page.X * z, screen.Y - page.Y * z);
        }

        /// <summary>Moves the page by (dx, dy) screen pixels, as far as it still covers the screen.</summary>
        public void PanBy(float dx, float dy) { Set(zoom, panX + dx, panY + dy); }

        void Set(float z, float x, float y)
        {
            z = Clamp(z, MinZoom, MaxZoom);
            x = Clamp(x, w - w * z, 0);
            y = Clamp(y, h - h * z, 0);
            if (z == zoom && x == panX && y == panY) return;
            zoom = z; panX = x; panY = y;
            Version++;
        }

        static float Clamp(float v, float lo, float hi) { return v < lo ? lo : v > hi ? hi : v; }
    }
}
