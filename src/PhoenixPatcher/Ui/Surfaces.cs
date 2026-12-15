using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using PhoenixPatcher.Core;

namespace PhoenixPatcher.Ui
{
    /// <summary>
    /// A surface with a soft radius. Corners are painted in the window colour,
    /// so cards sit on the black base without a visible square edge.
    /// </summary>
    internal sealed class CardPanel : Panel
    {
        public CardPanel()
        {
            SetStyle(
                ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw,
                true);
            BackColor = Theme.Base;
            Fill = Theme.Surface;
            BorderColor = Theme.Line;
            Radius = 12;
        }

        public Color Fill { get; set; }

        public Color BorderColor { get; set; }

        public int Radius { get; set; }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            var bounds = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            Theme.FillRounded(e.Graphics, bounds, Radius, Fill);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var bounds = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            Theme.StrokeRounded(e.Graphics, bounds, Radius, BorderColor);
        }
    }

    /// <summary>Hairline progress track: ember on graphite, nothing else.</summary>
    internal sealed class Meter : Control
    {
        private int _value;
        private bool _active;

        public Meter()
        {
            SetStyle(
                ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw,
                true);
            BackColor = Theme.Base;
        }

        public int Value
        {
            get { return _value; }
            set
            {
                int clamped = Math.Max(0, Math.Min(100, value));
                if (_value == clamped) return;
                _value = clamped;
                Invalidate();
            }
        }

        public bool Active
        {
            get { return _active; }
            set
            {
                if (_active == value) return;
                _active = value;
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);

            float h = Height;
            var track = new RectangleF(0f, 0f, Width, h);
            Theme.FillRounded(g, track, h / 2f, Theme.LineSoft);

            float fraction = Active ? _value / 100f : 0f;
            if (fraction <= 0f) return;

            var fill = new RectangleF(0f, 0f, Math.Max(Width * fraction, h), h);
            using (var brush = new LinearGradientBrush(
                new RectangleF(0, 0, Math.Max(Width, 1), Math.Max(h, 1)),
                Theme.EmberDeep, Theme.EmberHot, LinearGradientMode.Horizontal))
            {
                using (GraphicsPath path = Theme.Rounded(fill, h / 2f))
                    g.FillPath(brush, path);
            }
        }
    }

    /// <summary>
    /// Window chrome: the mark, the wordmark, and the ember rule that closes
    /// the header. The whole strip is the drag handle.
    /// </summary>
    internal sealed class HeaderBar : Control
    {
        public HeaderBar()
        {
            SetStyle(
                ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw,
                true);
            BackColor = Theme.Base;
        }

        /// <summary>Operator-supplied logo; the drawn phoenix is the fallback.</summary>
        public Image Logo { get; set; }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(Theme.Base);

            int pad = Theme.Scale(this, 22);
            int badge = Theme.Scale(this, 38);
            int top = (Height - badge) / 2;
            var badgeBox = new RectangleF(pad, top, badge, badge);

            float markRight = badgeBox.Right;
            if (Logo != null)
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                // A wide wordmark gets to use more width instead of shrinking to
                // nothing; a square mark still fits the badge height exactly.
                float maxWidth = badge * 1.6f;
                float scale = Math.Min(maxWidth / Logo.Width, badge / (float)Logo.Height);
                float logoWidth = Logo.Width * scale;
                float logoHeight = Logo.Height * scale;
                var target = new RectangleF(
                    badgeBox.X,
                    badgeBox.Y + (badge - logoHeight) / 2f,
                    logoWidth, logoHeight);
                g.DrawImage(Logo, target);
                markRight = target.Right;
            }
            else
            {
                PhoenixMark.DrawBadge(g, badgeBox);
            }

            int x = (int)markRight + Theme.Scale(this, 14);
            Font title = Theme.Ui(12.5f, FontStyle.Bold);
            Font subtitle = Theme.Ui(8.25f);

            // GDI text, like the buttons: DrawString drops to grey antialiasing
            // and the wordmark would be the softest thing in the window.
            Size first = TextRenderer.MeasureText(g, "Phoenix", title, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, "Phoenix", title,
                new Rectangle(x, Theme.Scale(this, 14), first.Width + 2, Theme.Scale(this, 20)),
                Theme.Text, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPadding);

            // The word gap is set by hand: a trailing space would be trimmed by
            // the measuring call and the two words would collide.
            int second = x + first.Width + Theme.Scale(this, 5);
            TextRenderer.DrawText(g, "Patcher", title,
                new Rectangle(second, Theme.Scale(this, 14), Width - second, Theme.Scale(this, 20)),
                Theme.Dim, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPadding);

            TextRenderer.DrawText(g, "Rust client for Discord  ·  v" + AppInfo.Version, subtitle,
                new Rectangle(x + 1, Theme.Scale(this, 35), Width - x, Theme.Scale(this, 15)),
                Theme.Faint, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPadding);

            using (var pen = new Pen(Theme.Line, 1f))
                g.DrawLine(pen, 0, Height - 1, Width, Height - 1);
        }
    }
}
