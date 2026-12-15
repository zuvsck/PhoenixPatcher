using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PhoenixPatcher.Ui
{
    internal enum ButtonKind
    {
        Accent,
        Ghost,
        Icon,
        DangerIcon,
    }

    /// <summary>
    /// A Button that paints itself: rounded surface, optional glyph, and the
    /// ember fill reserved for the one primary action on the window.
    /// </summary>
    internal sealed class FlatButton : Button
    {
        private bool _hot;
        private bool _down;

        public FlatButton()
        {
            SetStyle(
                ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                ControlStyles.SupportsTransparentBackColor,
                true);

            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            BackColor = Theme.Base;
            ForeColor = Theme.Text;
            Kind = ButtonKind.Ghost;
            GlyphSize = 16;
        }

        public ButtonKind Kind { get; set; }

        public Glyph? Glyph { get; set; }

        public int GlyphSize { get; set; }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hot = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hot = false;
            _down = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            _down = true;
            Invalidate();
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            _down = false;
            Invalidate();
            base.OnMouseUp(e);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            Invalidate();
            base.OnEnabledChanged(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            bool enabled = Enabled;
            RectangleF bounds = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            float radius = Math.Min(10f, Height / 2.2f);
            bool iconOnly = Kind == ButtonKind.Icon || Kind == ButtonKind.DangerIcon;

            Color fill;
            Color border;
            Color ink;

            if (Kind == ButtonKind.Accent)
            {
                fill = !enabled ? Color.FromArgb(0x2A, 0x12, 0x16) : _down ? Theme.EmberDeep : _hot ? Theme.EmberHot : Theme.Ember;
                border = fill;
                ink = enabled ? Color.White : Theme.Faint;
            }
            else if (Kind == ButtonKind.Ghost)
            {
                fill = !enabled ? Theme.Surface : _down ? Theme.Hover : _hot ? Color.FromArgb(0x18, 0x18, 0x20) : Theme.Raised;
                border = _hot && enabled ? Color.FromArgb(0x33, 0x33, 0x3F) : Theme.Line;
                ink = enabled ? Theme.Text : Theme.Faint;
            }
            else
            {
                fill = !enabled ? Color.Transparent
                    : Kind == ButtonKind.DangerIcon && _hot ? Theme.Ember
                    : _hot || _down ? Theme.Hover
                    : Color.Transparent;
                border = Color.Transparent;
                ink = !enabled ? Theme.Faint
                    : Kind == ButtonKind.DangerIcon && _hot ? Color.White
                    : _hot || _down ? Theme.Text
                    : Theme.Dim;
            }

            if (fill.A > 0)
            {
                Theme.FillRounded(g, bounds, radius, fill);
                if (border.A > 0 && border != fill)
                    Theme.StrokeRounded(g, bounds, radius, border);
            }

            if (Focused && ShowFocusCues)
                Theme.StrokeRounded(g, RectangleF.Inflate(bounds, -2f, -2f), radius - 2f,
                    Color.FromArgb(90, Theme.EmberHot), 1f);

            int glyphWidth = Glyph.HasValue ? Theme.Scale(this, GlyphSize) : 0;
            int gap = Glyph.HasValue && !string.IsNullOrEmpty(Text) && !iconOnly ? Theme.Scale(this, 9) : 0;

            if (iconOnly || string.IsNullOrEmpty(Text))
            {
                if (Glyph.HasValue)
                {
                    float size = Theme.ScaleF(this, GlyphSize);
                    var box = new RectangleF(
                        (Width - size) / 2f, (Height - size) / 2f, size, size);
                    Icons.Draw(g, Glyph.Value, box, ink, 1.9f);
                }
            }
            else
            {
                // GDI text, not DrawString: the button label is small and sits on
                // a solid fill, and ClearType is what keeps it as sharp as the
                // labels drawn by the rest of Windows.
                Size textSize = TextRenderer.MeasureText(
                    g, Text, Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
                int total = glyphWidth + gap + textSize.Width;
                int start = (Width - total) / 2;

                if (Glyph.HasValue)
                {
                    float size = Theme.ScaleF(this, GlyphSize);
                    Icons.Draw(g, Glyph.Value,
                        new RectangleF(start, (Height - size) / 2f, size, size), ink, 2f);
                }

                TextRenderer.DrawText(
                    g, Text, Font,
                    new Rectangle(start + glyphWidth + gap, 0, textSize.Width + 2, Height),
                    ink,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }
    }
}
