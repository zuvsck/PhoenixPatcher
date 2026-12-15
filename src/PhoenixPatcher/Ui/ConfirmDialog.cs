using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PhoenixPatcher.Ui
{
    /// <summary>
    /// A confirmation in the window's own clothes. The system dialog would drop
    /// a light grey box into a black window mid-flow.
    /// </summary>
    internal sealed class ConfirmDialog : Form
    {
        private readonly Label _title;
        private readonly Label _message;
        private readonly FlatButton _confirm;
        private readonly FlatButton _cancel;

        private ConfirmDialog(string title, string message, string confirmText)
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            BackColor = Theme.Line;
            Padding = new Padding(1);
            AutoScaleMode = AutoScaleMode.Dpi;
            KeyPreview = true;

            var body = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface };
            Controls.Add(body);

            _title = new Label
            {
                Text = title,
                ForeColor = Theme.Text,
                BackColor = Color.Transparent,
                Font = Theme.Ui(11.5f, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(20, 18),
            };

            _message = new Label
            {
                Text = message,
                ForeColor = Theme.Dim,
                BackColor = Color.Transparent,
                Font = Theme.Ui(9f),
                AutoSize = false,
                Location = new Point(20, 48),
            };

            _confirm = new FlatButton
            {
                Text = confirmText,
                Kind = ButtonKind.Accent,
                Size = new Size(120, 34),
                Font = Theme.Ui(9f),
            };
            _confirm.Click += (s, e) => { DialogResult = DialogResult.OK; Close(); };

            _cancel = new FlatButton
            {
                Text = "Cancel",
                Kind = ButtonKind.Ghost,
                Size = new Size(96, 34),
                Font = Theme.Ui(9f),
            };
            _cancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };

            body.Controls.Add(_title);
            body.Controls.Add(_message);
            body.Controls.Add(_confirm);
            body.Controls.Add(_cancel);

            AcceptButton = _confirm;
            CancelButton = _cancel;

            body.MouseDown += (s, e) => { if (e.Button == MouseButtons.Left) WindowDrag.Move(this); };
            _title.MouseDown += (s, e) => { if (e.Button == MouseButtons.Left) WindowDrag.Move(this); };

            KeyDown += (s, e) =>
            {
                if (e.KeyCode != Keys.Escape) return;
                DialogResult = DialogResult.Cancel;
                Close();
            };

            LayoutDialog();
        }

        private void LayoutDialog()
        {
            float s = DeviceDpi / 96f;
            ClientSize = new Size((int)(420 * s), (int)(186 * s));

            _title.Location = new Point((int)(22 * s), (int)(20 * s));
            _message.Location = new Point((int)(22 * s), (int)(52 * s));
            _message.Size = new Size(ClientSize.Width - (int)(44 * s), (int)(52 * s));

            _confirm.Size = new Size((int)(124 * s), (int)(34 * s));
            _cancel.Size = new Size((int)(96 * s), (int)(34 * s));
            int bottom = ClientSize.Height - (int)(20 * s) - _confirm.Height;
            _confirm.Location = new Point(ClientSize.Width - (int)(22 * s) - _confirm.Width, bottom);
            _cancel.Location = new Point(_confirm.Left - (int)(10 * s) - _cancel.Width, bottom);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams parameters = base.CreateParams;
                parameters.ClassStyle |= 0x20000; // CS_DROPSHADOW
                return parameters;
            }
        }

        public static bool Ask(IWin32Window owner, string title, string message, string confirmText)
        {
            using (var dialog = new ConfirmDialog(title, message, confirmText))
                return dialog.ShowDialog(owner) == DialogResult.OK;
        }
    }
}
