using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using PhoenixPatcher.Core;

namespace PhoenixPatcher.Ui
{
    /// <summary>
    /// The installation picker: one row per channel, two lines each. No column
    /// headers - rows describe themselves, and the selected row carries the
    /// only ember rail in the window.
    /// </summary>
    internal sealed class InstallList : Control
    {
        private readonly List<DiscordInstall> _items = new List<DiscordInstall>();
        private readonly ToolTip _tip = new ToolTip();
        private int _selected = -1;
        private int _hot = -1;

        public InstallList()
        {
            SetStyle(
                ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                ControlStyles.Selectable,
                true);
            BackColor = Theme.Surface;
            TabStop = true;
            _tip.InitialDelay = 600;
            _tip.ReshowDelay = 200;
        }

        public event EventHandler SelectionChanged;

        public DiscordInstall Selected
        {
            get { return _selected >= 0 && _selected < _items.Count ? _items[_selected] : null; }
        }

        public int RowHeight
        {
            get { return Theme.Scale(this, 58); }
        }

        public void SetItems(List<DiscordInstall> items, string preferredChannel)
        {
            _items.Clear();
            _items.AddRange(items);
            _selected = -1;

            for (int i = 0; i < _items.Count; i++)
            {
                if (string.IsNullOrEmpty(preferredChannel) ||
                    !string.Equals(_items[i].Def.Token, preferredChannel, StringComparison.OrdinalIgnoreCase))
                    continue;
                _selected = i;
                break;
            }
            if (_selected < 0 && _items.Count > 0) _selected = 0;
            if (_hot >= _items.Count) _hot = -1;

            Invalidate();
            RaiseSelection();
        }

        public void SelectChannel(string channel)
        {
            for (int i = 0; i < _items.Count; i++)
            {
                if (!string.Equals(_items[i].Def.Token, channel, StringComparison.OrdinalIgnoreCase)) continue;
                if (_selected == i) return;
                _selected = i;
                Invalidate();
                RaiseSelection();
                return;
            }
        }

        private void RaiseSelection()
        {
            EventHandler handler = SelectionChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        private int HitTest(Point point)
        {
            int row = point.Y / Math.Max(1, RowHeight);
            return row >= 0 && row < _items.Count ? row : -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int row = HitTest(e.Location);
            if (row != _hot)
            {
                _hot = row;
                Cursor = row >= 0 ? Cursors.Hand : Cursors.Default;
                if (row >= 0) _tip.SetToolTip(this, _items[row].Root);
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hot = -1;
            Cursor = Cursors.Default;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            int row = HitTest(e.Location);
            if (row >= 0 && row != _selected)
            {
                _selected = row;
                Invalidate();
                RaiseSelection();
            }
            base.OnMouseDown(e);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData)
            {
                case Keys.Up:
                case Keys.Down:
                case Keys.Home:
                case Keys.End:
                    return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (_items.Count > 0)
            {
                int next = _selected;
                if (e.KeyCode == Keys.Down) next = Math.Min(_items.Count - 1, _selected + 1);
                else if (e.KeyCode == Keys.Up) next = Math.Max(0, _selected - 1);
                else if (e.KeyCode == Keys.Home) next = 0;
                else if (e.KeyCode == Keys.End) next = _items.Count - 1;

                if (next != _selected && next >= 0)
                {
                    _selected = next;
                    Invalidate();
                    RaiseSelection();
                    e.Handled = true;
                }
            }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(BackColor);

            if (_items.Count == 0)
            {
                using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                using (var brush = new SolidBrush(Theme.Dim))
                    g.DrawString("No Discord installations found", Theme.Ui(9.5f), brush,
                        new RectangleF(0, 8, Width, Height - 16), format);
                return;
            }

            int rowHeight = RowHeight;
            int pad = Theme.Scale(this, 6);

            for (int i = 0; i < _items.Count; i++)
            {
                var row = new RectangleF(pad, i * rowHeight + pad / 2f, Width - pad * 2, rowHeight - pad);
                if (row.Bottom > Height) break;

                bool selected = i == _selected;
                if (selected)
                {
                    Theme.FillRounded(g, row, Theme.Scale(this, 8), Theme.Raised);
                    var rail = new RectangleF(
                        row.X + Theme.Scale(this, 1), row.Y + Theme.Scale(this, 10),
                        Theme.Scale(this, 2.5), row.Height - Theme.Scale(this, 20));
                    Theme.FillRounded(g, rail, rail.Width / 2f, Theme.Ember);
                }
                else if (i == _hot)
                {
                    Theme.FillRounded(g, row, Theme.Scale(this, 8), Theme.Hover);
                }

                DrawRow(g, _items[i], row, selected);
            }
        }

        private void DrawRow(Graphics g, DiscordInstall install, RectangleF row, bool selected)
        {
            float left = row.X + Theme.Scale(this, 14) + (selected ? Theme.Scale(this, 5) : 0);
            float top = row.Y + Theme.Scale(this, 8);

            Font titleFont = Theme.Ui(11f, FontStyle.Bold);
            TextRenderer.DrawText(g, install.DisplayName, titleFont,
                new Point((int)left, (int)top), Theme.Text, TextFormatFlags.NoPadding);

            string state;
            Color stateInk;
            Color stateFill;

            if (!install.SupportsPhoenix)
            {
                state = "Outdated launcher";
                stateInk = Theme.Amber;
                stateFill = Color.FromArgb(28, Theme.Amber);
            }
            else if (string.Equals(install.Distribution, "phoenix", StringComparison.OrdinalIgnoreCase))
            {
                state = "Phoenix";
                stateInk = Theme.EmberHot;
                stateFill = Color.FromArgb(30, Theme.Ember);
            }
            else
            {
                state = "Electron";
                stateInk = Theme.Dim;
                stateFill = Theme.Line;
            }

            Font pillFont = Theme.Ui(8.25f, FontStyle.Bold);
            Size pillText = TextRenderer.MeasureText(g, state, pillFont, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
            float pillHeight = Theme.Scale(this, 20);
            float pillWidth = pillText.Width + Theme.Scale(this, 18);
            var pill = new RectangleF(row.Right - Theme.Scale(this, 12) - pillWidth, row.Y + Theme.Scale(this, 7), pillWidth, pillHeight);
            Theme.FillRounded(g, pill, pillHeight / 2f, stateFill);
            TextRenderer.DrawText(g, state, pillFont,
                new Rectangle((int)pill.X, (int)pill.Y, (int)pill.Width, (int)pill.Height), stateInk,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            float pathTop = top + Theme.Scale(this, 21);
            float pathWidth = pill.X - left - Theme.Scale(this, 12);
            float x = left;

            Font mono = Theme.Mono(8.5f);
            if (install.ActiveBuild != null)
            {
                string version = install.ActiveBuild.Version;
                Size versionText = TextRenderer.MeasureText(g, version, mono, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
                TextRenderer.DrawText(g, version, mono,
                    new Point((int)x, (int)pathTop), Theme.Dim, TextFormatFlags.NoPadding);
                x += versionText.Width + Theme.Scale(this, 10);
            }

            TextRenderer.DrawText(g,
                Theme.Ellipsis(g, install.Root, mono, pathWidth - (x - left)), mono,
                new Point((int)x, (int)pathTop), Theme.Faint, TextFormatFlags.NoPadding);
        }
    }
}
