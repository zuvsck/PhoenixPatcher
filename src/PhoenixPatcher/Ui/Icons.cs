using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace PhoenixPatcher.Ui
{
    internal enum Glyph
    {
        Download,
        Undo,
        Shield,
        Refresh,
        Folder,
        Minimize,
        Close,
        Chevron,
        Check,
        Dot,
        Discord,
    }

    /// <summary>
    /// Stroked icons on a 24-unit grid, in the Font Awesome solid idiom: one
    /// consistent weight, round joins, no fills except where a mark needs mass.
    /// Drawn rather than typed so the window needs no font installed.
    /// </summary>
    internal static class Icons
    {
        public static void Draw(Graphics g, Glyph glyph, RectangleF box, Color color, float weight = 2f)
        {
            GraphicsState state = g.Save();
            SmoothingMode smoothing = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform(box.X, box.Y);
            g.ScaleTransform(box.Width / 24f, box.Height / 24f);

            using (var pen = new Pen(color, weight))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;

                switch (glyph)
                {
                    case Glyph.Download: Download(g, pen); break;
                    case Glyph.Undo: Undo(g, pen); break;
                    case Glyph.Shield: Shield(g, pen); break;
                    case Glyph.Refresh: Refresh(g, pen); break;
                    case Glyph.Folder: Folder(g, pen); break;
                    case Glyph.Minimize: Minimize(g, pen); break;
                    case Glyph.Close: Close(g, pen); break;
                    case Glyph.Chevron: Chevron(g, pen); break;
                    case Glyph.Check: Check(g, pen); break;
                    case Glyph.Dot: Dot(g, pen); break;
                    case Glyph.Discord: Discord(g, color); break;
                }
            }

            g.SmoothingMode = smoothing;
            g.Restore(state);
        }

        private static void Download(Graphics g, Pen pen)
        {
            g.DrawLine(pen, 12f, 3f, 12f, 14.5f);
            g.DrawLines(pen, new[] { new PointF(7.5f, 10f), new PointF(12f, 14.5f), new PointF(16.5f, 10f) });
            g.DrawLines(pen, new[]
            {
                new PointF(4f, 15.5f), new PointF(4f, 19.5f), new PointF(20f, 19.5f), new PointF(20f, 15.5f),
            });
        }

        private static void Undo(Graphics g, Pen pen)
        {
            // A rotate-left arc collapses into an unreadable hook at 15 px, so
            // Revert carries a straight arrow like Install does.
            g.DrawLine(pen, 20f, 12f, 4.5f, 12f);
            g.DrawLines(pen, new[]
            {
                new PointF(9.5f, 6.6f), new PointF(4.1f, 12f), new PointF(9.5f, 17.4f),
            });
        }

        private static void Shield(Graphics g, Pen pen)
        {
            using (GraphicsPath path = ShieldPath())
                g.DrawPath(pen, path);
            g.DrawLines(pen, new[] { new PointF(8.6f, 12f), new PointF(11.2f, 14.6f), new PointF(15.6f, 9.4f) });
        }

        private static GraphicsPath ShieldPath()
        {
            var path = new GraphicsPath();
            path.AddLines(new[]
            {
                new PointF(12f, 2.6f), new PointF(20f, 5.8f), new PointF(20f, 11.8f),
            });
            path.AddBezier(20f, 11.8f, 20f, 17f, 16.4f, 20.3f, 12f, 21.8f);
            path.AddBezier(12f, 21.8f, 7.6f, 20.3f, 4f, 17f, 4f, 11.8f);
            path.AddLine(4f, 11.8f, 4f, 5.8f);
            path.CloseFigure();
            return path;
        }

        private static void Refresh(Graphics g, Pen pen)
        {
            g.DrawArc(pen, 4.5f, 4.5f, 15f, 15f, -35f, 130f);
            g.DrawArc(pen, 4.5f, 4.5f, 15f, 15f, 145f, 130f);
            g.DrawLines(pen, new[] { new PointF(19.2f, 3.6f), new PointF(19.4f, 9.4f), new PointF(13.6f, 9f) });
            g.DrawLines(pen, new[] { new PointF(4.8f, 20.4f), new PointF(4.6f, 14.6f), new PointF(10.4f, 15f) });
        }

        private static void Folder(Graphics g, Pen pen)
        {
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddLines(new[]
                {
                    new PointF(3.5f, 18.5f), new PointF(3.5f, 6.5f), new PointF(9.2f, 6.5f),
                    new PointF(11.2f, 9f), new PointF(20.5f, 9f), new PointF(20.5f, 18.5f),
                });
                path.CloseFigure();
                g.DrawPath(pen, path);
            }
        }

        private static void Minimize(Graphics g, Pen pen)
        {
            g.DrawLine(pen, 5.5f, 12f, 18.5f, 12f);
        }

        private static void Close(Graphics g, Pen pen)
        {
            g.DrawLine(pen, 6.5f, 6.5f, 17.5f, 17.5f);
            g.DrawLine(pen, 17.5f, 6.5f, 6.5f, 17.5f);
        }

        private static void Chevron(Graphics g, Pen pen)
        {
            g.DrawLines(pen, new[] { new PointF(7f, 10f), new PointF(12f, 15f), new PointF(17f, 10f) });
        }

        private static void Check(Graphics g, Pen pen)
        {
            g.DrawLines(pen, new[] { new PointF(5f, 12.5f), new PointF(10f, 17.5f), new PointF(19f, 6.5f) });
        }

        private static void Dot(Graphics g, Pen pen)
        {
            using (var brush = new SolidBrush(pen.Color))
            {
                g.FillEllipse(brush, 8f, 8f, 8f, 8f);
            }
        }

        private static void Discord(Graphics g, Color color)
        {
            using (var brush = new SolidBrush(color))
                g.FillPath(brush, DiscordPath.Value);
        }

        /// <summary>
        /// The Discord mark is a filled logo, not a stroked icon, so it keeps the
        /// official geometry (simple-icons, CC0) instead of being traced by eye.
        /// Path data is pre-converted to cubics: elliptical arcs would need a
        /// second parser and the mark does not gain anything from them.
        /// </summary>
        private static GraphicsPath BuildDiscord()
        {
            var path = new GraphicsPath(FillMode.Alternate);
            string[] tokens = DiscordGeometry.Split(' ');
            PointF current = PointF.Empty;
            int index = 0;

            while (index < tokens.Length)
            {
                string command = tokens[index++];

                if (command == "Z")
                {
                    path.CloseFigure();
                    continue;
                }

                if (command == "M")
                {
                    current = Pair(tokens, index);
                    index += 2;
                    path.StartFigure();
                }
                else if (command == "L")
                {
                    PointF next = Pair(tokens, index);
                    index += 2;
                    path.AddLine(current, next);
                    current = next;
                }
                else if (command == "C")
                {
                    PointF first = Pair(tokens, index);
                    PointF second = Pair(tokens, index + 2);
                    PointF next = Pair(tokens, index + 4);
                    index += 6;
                    path.AddBezier(current, first, second, next);
                    current = next;
                }
                else
                {
                    throw new FormatException("Unsupported path command: " + command);
                }
            }

            // The mark is 24 wide but only ~18 tall; pull it in a touch so the
            // wings do not sit right on the edge of the glyph box.
            using (var matrix = new Matrix())
            {
                matrix.Translate(-12f, -12f, MatrixOrder.Append);
                matrix.Scale(0.94f, 0.94f, MatrixOrder.Append);
                matrix.Translate(12f, 12f, MatrixOrder.Append);
                path.Transform(matrix);
            }

            return path;
        }

        private static PointF Pair(string[] tokens, int index)
        {
            return new PointF(
                float.Parse(tokens[index], CultureInfo.InvariantCulture),
                float.Parse(tokens[index + 1], CultureInfo.InvariantCulture));
        }

        private static readonly Lazy<GraphicsPath> DiscordPath =
            new Lazy<GraphicsPath>(BuildDiscord);

        private const string DiscordGeometry =
            "M 20.317 4.370 C 18.761 3.656 17.119 3.146 15.432 2.855 C 15.400 2.849 15.369 2.864 15.353 " +
            "2.892 C 15.142 3.267 14.909 3.756 14.745 4.141 C 12.900 3.865 11.065 3.865 9.258 4.141 C " +
            "9.095 3.748 8.852 3.267 8.641 2.892 C 8.625 2.864 8.593 2.850 8.562 2.855 C 6.875 3.146 " +
            "5.233 3.655 3.677 4.370 C 3.664 4.375 3.652 4.385 3.645 4.397 C 0.533 9.046 -0.319 13.580 " +
            "0.099 18.058 C 0.102 18.080 0.113 18.100 0.130 18.114 C 2.183 19.622 4.172 20.537 6.123 " +
            "21.143 C 6.154 21.153 6.188 21.142 6.208 21.116 C 6.669 20.485 7.081 19.820 7.433 19.122 C " +
            "7.443 19.102 7.444 19.080 7.436 19.059 C 7.428 19.039 7.412 19.023 7.392 19.016 C 6.739 " +
            "18.768 6.118 18.466 5.520 18.124 C 5.498 18.110 5.483 18.087 5.482 18.062 C 5.480 18.036 " +
            "5.492 18.011 5.512 17.996 C 5.638 17.902 5.764 17.804 5.884 17.704 C 5.906 17.686 5.936 " +
            "17.682 5.962 17.694 C 9.889 19.487 14.142 19.487 18.023 17.694 C 18.049 17.682 18.079 17.685 " +
            "18.101 17.703 C 18.222 17.802 18.347 17.902 18.474 17.996 C 18.495 18.011 18.506 18.036 " +
            "18.505 18.061 C 18.504 18.087 18.490 18.110 18.468 18.123 C 17.869 18.473 17.243 18.771 " +
            "16.595 19.015 C 16.574 19.023 16.558 19.039 16.550 19.059 C 16.543 19.079 16.544 19.102 " +
            "16.554 19.122 C 16.914 19.820 17.326 20.484 17.779 21.115 C 17.798 21.141 17.832 21.153 " +
            "17.863 21.143 C 19.824 20.537 21.813 19.621 23.865 18.114 C 23.883 18.101 23.895 18.081 " +
            "23.897 18.059 C 24.397 12.882 23.059 8.385 20.348 4.398 C 20.342 4.385 20.330 4.375 20.317 " +
            "4.370 Z M 8.020 15.331 C 6.837 15.331 5.863 14.245 5.863 12.912 C 5.863 11.579 6.819 10.493 " +
            "8.020 10.493 C 9.231 10.493 10.196 11.589 10.177 12.912 C 10.177 14.246 9.221 15.331 8.020 " +
            "15.331 Z M 15.995 15.331 C 14.812 15.331 13.838 14.245 13.838 12.912 C 13.838 11.579 14.793 " +
            "10.493 15.995 10.493 C 17.206 10.493 18.171 11.589 18.152 12.912 C 18.152 14.246 17.206 " +
            "15.331 15.995 15.331 Z";
    }
}
