using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PhoenixPatcher.Ui
{
    internal static class WindowDrag
    {
        private const int WmNcLButtonDown = 0xA1;
        private const int HtCaption = 0x2;

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr handle, int message, IntPtr wParam, IntPtr lParam);

        /// <summary>
        /// Hands the drag to the window manager so the window tracks the cursor
        /// exactly as a titled window would.
        /// </summary>
        public static void Move(Form form)
        {
            if (form == null) return;
            ReleaseCapture();
            SendMessage(form.Handle, WmNcLButtonDown, (IntPtr)HtCaption, IntPtr.Zero);
        }
    }

    /// <summary>
    /// The build selector: a field, not a combo box, so it can carry the
    /// version in mono and the channel in the quiet voice next to it.
    /// </summary>
    internal sealed class BuildPicker : Button
    {
        private bool _hot;

        public BuildPicker()
        {
            SetStyle(
                ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw,
                true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            BackColor = Theme.Base;
            Text = string.Empty;
            Cursor = Cursors.Hand;
        }

        public string Primary { get; set; }

        public string Secondary { get; set; }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hot = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hot = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(BackColor);

            var bounds = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            Theme.FillRounded(g, bounds, Theme.Scale(this, 9), Theme.Raised);
            Theme.StrokeRounded(g, bounds, Theme.Scale(this, 9),
                _hot ? Color.FromArgb(0x38, 0x38, 0x44) : Theme.Line);

            float pad = Theme.Scale(this, 14);
            float chevron = Theme.Scale(this, 14);
            Color ink = Enabled ? Theme.Text : Theme.Faint;

            float x = pad;
            if (!string.IsNullOrEmpty(Primary))
            {
                Font mono = Theme.Mono(10f);
                Size primary = TextRenderer.MeasureText(g, Primary, mono, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
                TextRenderer.DrawText(g, Primary, mono,
                    new Rectangle((int)x, 0, primary.Width + 2, Height), ink,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                x += primary.Width + Theme.Scale(this, 10);
            }

            if (!string.IsNullOrEmpty(Secondary))
            {
                Font ui = Theme.Ui(8.75f);
                float max = Width - x - chevron - pad * 2;
                string text = Theme.Ellipsis(g, Secondary, ui, max);
                Size secondary = TextRenderer.MeasureText(g, text, ui, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
                TextRenderer.DrawText(g, text, ui,
                    new Rectangle((int)x, 1, secondary.Width + 2, Height), Theme.Faint,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }

            Icons.Draw(g, Glyph.Chevron,
                new RectangleF(Width - pad - chevron, (Height - chevron) / 2f, chevron, chevron),
                _hot && Enabled ? Theme.EmberHot : Theme.Dim, 1.9f);
        }
    }

    /// <summary>Themed dropdown so a click on the picker never flashes a light menu.</summary>
    internal sealed class DarkMenuRenderer : ToolStripRenderer
    {
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            e.Graphics.Clear(Theme.Surface);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using (var pen = new Pen(Theme.Line))
                e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
        {
            e.Graphics.Clear(Theme.Surface);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            var bounds = new Rectangle(2, 0, e.Item.Width - 4, e.Item.Height);
            using (var brush = new SolidBrush(e.Item.Selected ? Theme.Hover : Theme.Surface))
                e.Graphics.FillRectangle(brush, bounds);
            if (!e.Item.Selected) return;
            using (var brush = new SolidBrush(Theme.Ember))
                e.Graphics.FillRectangle(brush, 0, 4, 2, e.Item.Height - 8);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled
                ? (e.Item.Selected ? Theme.Text : Color.FromArgb(0xB4, 0xB4, 0xBF))
                : Theme.Faint;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            using (var pen = new Pen(Theme.Line))
                e.Graphics.DrawLine(pen, 8, e.Item.Height / 2, e.Item.Width - 8, e.Item.Height / 2);
        }
    }
}
