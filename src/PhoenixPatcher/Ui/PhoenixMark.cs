using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PhoenixPatcher.Ui
{
    /// <summary>
    /// The phoenix mark: a rising bird built from six feathers and three tail
    /// flames, drawn inside a 64-unit box so it stays sharp at any size.
    ///
    /// The badge is the app icon; the bird alone is used where the red would
    /// fight the surface behind it.
    /// </summary>
    internal static class PhoenixMark
    {
        public static void DrawBadge(Graphics g, RectangleF box)
        {
            var previous = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            float radius = box.Width * 0.24f;
            using (GraphicsPath path = Theme.Rounded(box, radius))
            using (var brush = new LinearGradientBrush(
                new RectangleF(box.X, box.Y - box.Height * 0.2f, box.Width, box.Height * 1.4f),
                Theme.EmberHot,
                Theme.EmberDeep,
                LinearGradientMode.Vertical))
            {
                g.FillPath(brush, path);
            }

            float inset = box.Width * 0.17f;
            DrawBird(g, new RectangleF(
                box.X + inset, box.Y + inset, box.Width - inset * 2, box.Height - inset * 2),
                Color.White);

            g.SmoothingMode = previous;
        }

        public static void DrawBird(Graphics g, RectangleF box, Color color)
        {
            var previous = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var state = g.Save();
            g.TranslateTransform(box.X, box.Y);
            g.ScaleTransform(box.Width / 64f, box.Height / 64f);

            using (GraphicsPath body = BirdPath())
            using (var brush = new SolidBrush(color))
                g.FillPath(brush, body);

            g.Restore(state);
            g.SmoothingMode = previous;
        }

        private static GraphicsPath BirdPath()
        {
            var path = new GraphicsPath(FillMode.Winding);

            // Head, neck and flame-shaped body in one outline, with a beak.
            path.AddBezier(32f, 5f, 30.2f, 5f, 29f, 6.4f, 29f, 8.4f);
            path.AddBezier(29f, 8.4f, 29f, 10f, 30f, 11.4f, 31.4f, 12f);
            path.AddBezier(31.4f, 12f, 27f, 18f, 24f, 26f, 24f, 33f);
            path.AddBezier(24f, 33f, 24f, 42f, 27.5f, 48f, 32f, 54f);
            path.AddBezier(32f, 54f, 36.5f, 48f, 40f, 42f, 40f, 33f);
            path.AddBezier(40f, 33f, 40f, 26f, 37f, 18f, 32.6f, 12f);
            path.AddBezier(32.6f, 12f, 34f, 11.4f, 35f, 10f, 35f, 8.4f);
            path.AddBezier(35f, 8.4f, 35f, 6.4f, 33.8f, 5f, 32f, 5f);
            path.CloseFigure();

            path.AddPolygon(new[]
            {
                new PointF(34.4f, 7.2f), new PointF(41f, 9.2f), new PointF(34.4f, 11f),
            });

            // Wing blades, mirrored. Their crescent gap is what makes the mark
            // read as a bird and not as a flame.
            AddWing(path, 1);
            AddWing(path, -1);

            return path;
        }

        private static void AddWing(GraphicsPath path, int side)
        {
            float sx = 32f - side * 5f;
            float tipX = 32f - side * 29f;
            float edgeX = 32f - side * 8f;

            path.AddBezier(sx, 25f, 32f - side * 12f, 17f, 32f - side * 21f, 11f, tipX, 8f);
            path.AddBezier(tipX, 8f, 32f - side * 26f, 18f, 32f - side * 19f, 29f, edgeX, 35f);
            path.AddBezier(edgeX, 35f, 32f - side * 7.4f, 31.6f, 32f - side * 6.2f, 28.2f, sx, 25f);
            path.CloseFigure();
        }

        public static Icon ToIcon(int size)
        {
            using (var bitmap = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bitmap))
                {
                    g.Clear(Color.Transparent);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    DrawBadge(g, new RectangleF(0, 0, size, size));
                }
                return Icon.FromHandle(bitmap.GetHicon());
            }
        }
    }
}
