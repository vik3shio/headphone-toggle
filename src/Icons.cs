using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace HeadphoneToggle
{
    // Drawn in code so they stay sharp at every size and need no special font.
    public static class Icons
    {
        public static void Draw(Graphics g, Role role, RectangleF box, Color color)
        {
            GraphicsState saved = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TranslateTransform(box.X, box.Y);
            g.ScaleTransform(box.Width / 24f, box.Height / 24f);
            using (Brush fill = new SolidBrush(color))
            using (Pen line = new Pen(color, 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                if (role == Role.Headphones)
                {
                    g.DrawArc(line, 3.6f, 3.4f, 16.8f, 17.2f, 180, 180);
                    g.DrawLine(line, 3.6f, 12f, 3.6f, 15f);
                    g.DrawLine(line, 20.4f, 12f, 20.4f, 15f);
                    FillRound(g, fill, new RectangleF(2.5f, 13f, 5.4f, 8f), 2f);
                    FillRound(g, fill, new RectangleF(16.1f, 13f, 5.4f, 8f), 2f);
                }
                else
                {
                    g.FillPolygon(fill, new[]
                    {
                        new PointF(2.5f, 9f), new PointF(6.5f, 9f), new PointF(12f, 4f),
                        new PointF(12f, 20f), new PointF(6.5f, 15f), new PointF(2.5f, 15f)
                    });
                    if (role == Role.Speakers)
                    {
                        g.DrawArc(line, 10.5f, 8f, 6f, 8f, -55, 110);
                        g.DrawArc(line, 9f, 4.5f, 12f, 15f, -55, 110);
                    }
                    else
                    {
                        g.DrawLine(line, 15.5f, 9.5f, 20.5f, 14.5f);
                        g.DrawLine(line, 20.5f, 9.5f, 15.5f, 14.5f);
                    }
                }
            }
            g.Restore(saved);
        }

        public static Bitmap Render(Role role, int size, Color color)
        {
            Bitmap bmp = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(bmp)) Draw(g, role, new RectangleF(0, 0, size, size), color);
            return bmp;
        }

        static void FillRound(Graphics g, Brush b, RectangleF r, float radius)
        {
            using (GraphicsPath p = Round(r, radius)) g.FillPath(b, p);
        }

        public static GraphicsPath Round(RectangleF r, float radius)
        {
            float d = radius * 2;
            GraphicsPath p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }
}
