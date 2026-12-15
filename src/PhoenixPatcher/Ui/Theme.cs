using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace PhoenixPatcher.Ui
{
    /// <summary>
    /// Colour and type tokens for the whole window. The base is forge black,
    /// the single accent is ember red - the one bold note in an otherwise
    /// quiet, technical surface.
    /// </summary>
    internal static class Theme
    {
        public static readonly Color Base = Color.FromArgb(0x07, 0x07, 0x09);
        public static readonly Color Surface = Color.FromArgb(0x0D, 0x0D, 0x11);
        public static readonly Color Terminal = Color.FromArgb(0x0A, 0x0A, 0x0D);
        public static readonly Color Raised = Color.FromArgb(0x13, 0x13, 0x19);
        public static readonly Color Hover = Color.FromArgb(0x1B, 0x1B, 0x23);
        public static readonly Color Line = Color.FromArgb(0x23, 0x23, 0x2C);
        public static readonly Color LineSoft = Color.FromArgb(0x19, 0x19, 0x21);

        public static readonly Color Text = Color.FromArgb(0xEC, 0xEC, 0xF1);
        public static readonly Color Dim = Color.FromArgb(0x9C, 0x9C, 0xA8);
        public static readonly Color Faint = Color.FromArgb(0x76, 0x76, 0x82);

        public static readonly Color Ember = Color.FromArgb(0xE0, 0x1E, 0x37);
        public static readonly Color EmberHot = Color.FromArgb(0xFF, 0x45, 0x57);
        public static readonly Color EmberDeep = Color.FromArgb(0x9E, 0x12, 0x22);
        public static readonly Color Amber = Color.FromArgb(0xE0, 0x9A, 0x2E);

        private static readonly Dictionary<string, Font> FontCache = new Dictionary<string, Font>();
        private static string _monoFamily;

        public static Font Ui(float size, FontStyle style = FontStyle.Regular)
        {
            return Cached("ui", size, style);
        }

        public static Font Mono(float size, FontStyle style = FontStyle.Regular)
        {
            return Cached("mono", size, style);
        }

        private static Font Cached(string kind, float size, FontStyle style)
        {
            string key = kind + "|" + size + "|" + (int)style;
            Font font;
            if (FontCache.TryGetValue(key, out font)) return font;

            if (kind == "ui")
            {
                // Segoe UI Semibold is the weight that reads as a title without
                // turning into a different typeface.
                string family = style == FontStyle.Bold ? "Segoe UI Semibold" : "Segoe UI";
                font = new Font(family, size, FontStyle.Regular, GraphicsUnit.Point);
            }
            else
            {
                font = new Font(MonoFamily, size, style, GraphicsUnit.Point);
            }

            FontCache[key] = font;
            return font;
        }

        private static string MonoFamily
        {
            get
            {
                if (_monoFamily != null) return _monoFamily;
                _monoFamily = "Consolas";
                using (var installed = new InstalledFontCollection())
                {
                    foreach (FontFamily family in installed.Families)
                    {
                        if (!string.Equals(family.Name, "Cascadia Mono", StringComparison.OrdinalIgnoreCase))
                            continue;
                        _monoFamily = "Cascadia Mono";
                        break;
                    }
                }
                return _monoFamily;
            }
        }

        public static int Scale(Control control, double value)
        {
            return (int)Math.Round(value * control.DeviceDpi / 96.0);
        }

        public static float ScaleF(Control control, double value)
        {
            return (float)(value * control.DeviceDpi / 96.0);
        }

        public static GraphicsPath Rounded(RectangleF rect, float radius)
        {
            var path = new GraphicsPath();
            float d = Math.Min(radius * 2f, Math.Min(rect.Width, rect.Height));
            if (d <= 0.5f)
            {
                path.AddRectangle(rect);
                return path;
            }
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void FillRounded(Graphics g, RectangleF rect, float radius, Color color)
        {
            using (GraphicsPath path = Rounded(rect, radius))
            using (var brush = new SolidBrush(color))
                g.FillPath(brush, path);
        }

        public static void StrokeRounded(Graphics g, RectangleF rect, float radius, Color color, float width = 1f)
        {
            using (GraphicsPath path = Rounded(rect, radius))
            using (var pen = new Pen(color, width))
                g.DrawPath(pen, path);
        }

        public static string Ellipsis(Graphics g, string text, Font font, float maxWidth)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            if (g.MeasureString(text, font).Width <= maxWidth) return text;
            const string tail = "...";
            int low = 0;
            int high = text.Length;
            while (low < high)
            {
                int mid = (low + high + 1) / 2;
                if (g.MeasureString(text.Substring(0, mid) + tail, font).Width <= maxWidth) low = mid;
                else high = mid - 1;
            }
            return text.Substring(0, low).TrimEnd() + tail;
        }
    }
}
