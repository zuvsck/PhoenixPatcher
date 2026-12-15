using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using PhoenixPatcher.Core;
using PhoenixPatcher.Ui;

namespace PhoenixPatcher
{
    internal sealed class MainForm : Form
    {
        private readonly PhoenixInstaller _installer = new PhoenixInstaller();
        private readonly List<PhoenixBuild> _buildIndex = new List<PhoenixBuild>();
        private List<DiscordInstall> _installs = new List<DiscordInstall>();

        private readonly Panel _frame;
        private readonly HeaderBar _header;
        private readonly FlatButton _minimize;
        private readonly FlatButton _close;
        private readonly Label _listLabel;
        private readonly CardPanel _listCard;
        private readonly InstallList _list;
        private readonly Label _buildLabel;
        private readonly BuildPicker _picker;
        private readonly FlatButton _browse;
        private readonly FlatButton _install;
        private readonly FlatButton _revert;
        private readonly FlatButton _reapply;
        private readonly FlatButton _refresh;
        private readonly FlatButton _discord;
        private readonly Label _logLabel;
        private readonly CardPanel _logCard;
        private readonly RichTextBox _log;
        private readonly Label _logHint;
        private readonly Meter _meter;
        private readonly Label _status;

        private bool _busy;
        private bool _laidOut;

        public MainForm()
        {
            Text = "Phoenix Patcher";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            BackColor = Theme.Line;
            Padding = new Padding(1);
            AutoScaleMode = AutoScaleMode.Dpi;
            DoubleBuffered = true;
            KeyPreview = true;
            Font = Theme.Ui(9f);

            try
            {
                Icon supplied = BrandAssets.LoadIcon();
                Icon = supplied ?? Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch (Exception)
            {
            }

            _frame = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Base };
            Controls.Add(_frame);

            _header = new HeaderBar { BackColor = Theme.Base };
            _header.Logo = BrandAssets.LoadLogo();

            _minimize = new FlatButton
            {
                Kind = ButtonKind.Icon,
                Glyph = Glyph.Minimize,
                GlyphSize = 15,
            };
            _minimize.Click += (s, e) => WindowState = FormWindowState.Minimized;

            _close = new FlatButton
            {
                Kind = ButtonKind.DangerIcon,
                Glyph = Glyph.Close,
                GlyphSize = 14,
            };
            _close.Click += (s, e) => Close();

            _listLabel = Section("Discord installations");
            _listCard = new CardPanel { Fill = Theme.Surface, BorderColor = Theme.Line };
            _list = new InstallList();
            _list.SelectionChanged += (s, e) => OnInstallChanged();
            _listCard.Controls.Add(_list);

            _buildLabel = Section("Phoenix build to install");
            _picker = new BuildPicker();
            _picker.Click += (s, e) => ShowBuildMenu();

            _browse = new FlatButton
            {
                Text = "Browse",
                Kind = ButtonKind.Ghost,
                Glyph = Glyph.Folder,
                GlyphSize = 15,
                Font = Theme.Ui(9.5f),
            };
            _browse.Click += (s, e) => BrowsePayload();

            _install = new FlatButton
            {
                Text = "Install",
                Kind = ButtonKind.Accent,
                Glyph = Glyph.Download,
                GlyphSize = 16,
                Font = Theme.Ui(9.5f, FontStyle.Bold),
            };
            _install.Click += async (s, e) => await ApplyAsync();
            _revert = new FlatButton
            {
                Text = "Revert",
                Kind = ButtonKind.Ghost,
                Glyph = Glyph.Undo,
                GlyphSize = 15,
                Font = Theme.Ui(9.5f),
            };
            _revert.Click += async (s, e) => await RevertAsync();

            _reapply = new FlatButton
            {
                Text = "Reapply bypass",
                Kind = ButtonKind.Ghost,
                Glyph = Glyph.Shield,
                GlyphSize = 15,
                Font = Theme.Ui(9.5f),
            };
            _reapply.Click += async (s, e) => await ReapplyAsync();

            _refresh = new FlatButton
            {
                Text = "Refresh",
                Kind = ButtonKind.Ghost,
                Glyph = Glyph.Refresh,
                GlyphSize = 15,
                Font = Theme.Ui(9.5f),
            };
            _refresh.Click += (s, e) => RefreshInstalls();

            _discord = new FlatButton
            {
                Text = "Community",
                Kind = ButtonKind.Ghost,
                Glyph = Glyph.Discord,
                GlyphSize = 17,
                Font = Theme.Ui(9.5f),
            };
            _discord.Click += (s, e) => OpenCommunity();

            _logLabel = Section("Log");
            _logCard = new CardPanel { Fill = Theme.Terminal, BorderColor = Theme.Line };
            _log = new RichTextBox
            {
                BorderStyle = BorderStyle.None,
                BackColor = Theme.Terminal,
                ForeColor = Theme.Dim,
                Font = Theme.Mono(8.75f),
                ReadOnly = true,
                WordWrap = false,
                ScrollBars = RichTextBoxScrollBars.None,
                DetectUrls = false,
                ShortcutsEnabled = true,
            };
            _logCard.Controls.Add(_log);

            _logHint = new Label
            {
                Text = "Log output appears here.",
                ForeColor = Theme.Faint,
                BackColor = Theme.Terminal,
                Font = Theme.Mono(8.5f),
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleCenter,
            };
            _logCard.Controls.Add(_logHint);
            _logHint.BringToFront();

            _meter = new Meter();
            _status = new Label
            {
                Text = "ready",
                ForeColor = Theme.Faint,
                BackColor = Theme.Base,
                Font = Theme.Mono(8.5f),
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleLeft,
            };

            _frame.Controls.Add(_header);
            _frame.Controls.Add(_minimize);
            _frame.Controls.Add(_close);
            _frame.Controls.Add(_listLabel);
            _frame.Controls.Add(_listCard);
            _frame.Controls.Add(_buildLabel);
            _frame.Controls.Add(_picker);
            _frame.Controls.Add(_browse);
            _frame.Controls.Add(_install);
            _frame.Controls.Add(_revert);
            _frame.Controls.Add(_reapply);
            _frame.Controls.Add(_discord);
            _frame.Controls.Add(_refresh);
            _frame.Controls.Add(_logLabel);
            _frame.Controls.Add(_logCard);
            _frame.Controls.Add(_meter);
            _frame.Controls.Add(_status);

            // Controls added first sit at the top of the z-order; the header has
            // to go behind the window buttons it shares a strip with.
            _header.SendToBack();

            _list.TabIndex = 0;
            _picker.TabIndex = 1;
            _browse.TabIndex = 2;
            _install.TabIndex = 3;
            _revert.TabIndex = 4;
            _reapply.TabIndex = 5;
            _refresh.TabIndex = 7;
            _discord.TabIndex = 6;
            _log.TabStop = false;
            _minimize.TabIndex = 7;
            _close.TabIndex = 8;

            _list.AccessibleName = "Discord installations";
            _picker.AccessibleName = "Phoenix build to install";
            _log.AccessibleName = "Log";

            _header.MouseDown += (s, e) => { if (e.Button == MouseButtons.Left) WindowDrag.Move(this); };
            _frame.Resize += (s, e) => LayoutUi();

            Load += (s, e) =>
            {
                FitToScreen();
                RefreshInstalls();
                _laidOut = true;
            };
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

        protected override void OnDpiChanged(DpiChangedEventArgs e)
        {
            base.OnDpiChanged(e);
            BeginInvoke(new Action(FitToScreen));
        }

        /// <summary>
        /// The window is fixed size, but that size is derived from the monitor
        /// it opens on: a share of the working area, clamped so the layout never
        /// collapses on a small screen or sprawls on a large one.
        /// </summary>
        private void FitToScreen()
        {
            Screen screen = Screen.FromControl(this);
            Rectangle area = screen.WorkingArea;
            float s = DeviceDpi / 96f;

            int width = (int)Math.Round(Math.Max(860 * s, Math.Min(1240 * s, area.Width * 0.46)));
            int height = (int)Math.Round(Math.Max(620 * s, Math.Min(940 * s, area.Height * 0.80)));

            width = Math.Min(width, area.Width - (int)(40 * s));
            height = Math.Min(height, area.Height - (int)(40 * s));

            ClientSize = new Size(width, height);
            Location = new Point(
                area.X + (area.Width - width) / 2,
                area.Y + (area.Height - height) / 2);

            LayoutUi();
        }

        private static Label Section(string text)
        {
            return new Label
            {
                Text = text,
                AutoSize = false,
                BackColor = Theme.Base,
                ForeColor = Theme.Dim,
                Font = Theme.Ui(8.5f, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleLeft,
            };
        }

        private void LayoutUi()
        {
            if (!_laidOut && ClientSize.Width == 0) return;

            int w = _frame.ClientSize.Width;
            int h = _frame.ClientSize.Height;
            if (w <= 0 || h <= 0) return;

            int gutter = Theme.Scale(this, w < Theme.Scale(this, 900) ? 18 : 24);
            int headerHeight = Theme.Scale(this, 64);
            int labelHeight = Theme.Scale(this, 16);
            int gapLabel = Theme.Scale(this, 8);

            _header.SetBounds(0, 0, w, headerHeight);

            int chromeWidth = Theme.Scale(this, 38);
            int chromeHeight = Theme.Scale(this, 28);
            int chromeTop = (headerHeight - chromeHeight) / 2;
            _close.SetBounds(w - gutter - chromeWidth, chromeTop, chromeWidth, chromeHeight);
            _minimize.SetBounds(_close.Left - chromeWidth - Theme.Scale(this, 4), chromeTop, chromeWidth, chromeHeight);

            int bottom = h - Theme.Scale(this, 18);
            int meterHeight = Theme.Scale(this, 3);
            int statusHeight = Theme.Scale(this, 18);
            _meter.SetBounds(gutter, bottom - meterHeight, w - gutter * 2, meterHeight);
            _status.SetBounds(gutter, bottom - meterHeight - Theme.Scale(this, 8) - statusHeight, w - gutter * 2, statusHeight);

            int logBottom = _status.Top - Theme.Scale(this, 12);

            int y = headerHeight + Theme.Scale(this, 18);
            _listLabel.SetBounds(gutter, y, w - gutter * 2, labelHeight);
            y += labelHeight + gapLabel;

            int actionsHeight = Theme.Scale(this, 42);
            int pickerHeight = Theme.Scale(this, 42);
            int fixedBelow = labelHeight + gapLabel + pickerHeight + Theme.Scale(this, 16)
                + actionsHeight + Theme.Scale(this, 18) + labelHeight + gapLabel;

            int available = logBottom - y - fixedBelow;
            int rowHeight = Math.Max(Theme.Scale(this, 48), _list.RowHeight);
            int rowsHeight = _installs.Count > 0
                ? _installs.Count * rowHeight + Theme.Scale(this, 12)
                : Theme.Scale(this, 96);
            int listMaxBySpace = available - Theme.Scale(this, 84);
            // The card hugs its rows instead of reserving empty space; the log
            // takes whatever is left.
            int listHeight = Math.Max(
                Theme.Scale(this, 96),
                Math.Min(Math.Min(Theme.Scale(this, 250), rowsHeight), listMaxBySpace));

            _listCard.SetBounds(gutter, y, w - gutter * 2, listHeight);
            _list.SetBounds(1, 1, _listCard.Width - 2, _listCard.Height - 2);
            y += listHeight + Theme.Scale(this, 18);

            _buildLabel.SetBounds(gutter, y, w - gutter * 2, labelHeight);
            y += labelHeight + gapLabel;

            int browseWidth = Theme.Scale(this, 108);
            _picker.SetBounds(gutter, y, w - gutter * 2 - browseWidth - Theme.Scale(this, 10), pickerHeight);
            _browse.SetBounds(_picker.Right + Theme.Scale(this, 10), y, browseWidth, pickerHeight);
            y += pickerHeight + Theme.Scale(this, 16);

            int installWidth = Theme.Scale(this, 138);
            int revertWidth = Theme.Scale(this, 118);
            int reapplyWidth = Theme.Scale(this, 168);
            int refreshWidth = Theme.Scale(this, 112);
            int discordWidth = Theme.Scale(this, 126);

            _install.SetBounds(gutter, y, installWidth, actionsHeight);
            _revert.SetBounds(_install.Right + Theme.Scale(this, 10), y, revertWidth, actionsHeight);
            _reapply.SetBounds(_revert.Right + Theme.Scale(this, 10), y, reapplyWidth, actionsHeight);
            _refresh.SetBounds(w - gutter - refreshWidth, y, refreshWidth, actionsHeight);
            _discord.SetBounds(_refresh.Left - Theme.Scale(this, 10) - discordWidth, y, discordWidth, actionsHeight);
            y += actionsHeight + Theme.Scale(this, 18);

            _logLabel.SetBounds(gutter, y, w - gutter * 2, labelHeight);
            y += labelHeight + gapLabel;

            _logCard.SetBounds(gutter, y, w - gutter * 2, Math.Max(Theme.Scale(this, 72), logBottom - y));
            int inset = Theme.Scale(this, 12);
            _log.SetBounds(inset, inset, Math.Max(0, _logCard.Width - inset * 2), Math.Max(0, _logCard.Height - inset * 2));
            _logHint.SetBounds(inset, inset, Math.Max(0, _logCard.Width - inset * 2), Math.Max(0, _logCard.Height - inset * 2));
        }

        private void OpenCommunity()
        {
            const string invite = "https://discord.gg/daafDFAV6x";
            try
            {
                Process.Start(new ProcessStartInfo(invite) { UseShellExecute = true });
                AppendLog("Opened the Discord invite: " + invite);
            }
            catch (Exception ex)
            {
                AppendLog("Could not open the Discord invite: " + ex.Message);
            }
        }

        private void RefreshInstalls()
        {
            DiscordInstall previous = _list.Selected;
            string preferred = previous != null ? previous.Def.Token : null;

            _installs = _installer.Detect(new Progress<string>(AppendLog));
            _list.SetItems(_installs, preferred);
            RebuildPayloads();
            UpdateButtons();
            LayoutUi();
        }

        private void RebuildPayloads()
        {
            PhoenixBuild previous = _picker.Tag as PhoenixBuild;

            _buildIndex.Clear();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (DiscordInstall install in _installs)
                foreach (PhoenixBuild build in install.Builds)
                    if (seen.Add(build.PayloadPath)) _buildIndex.Add(build);

            // A payload shipped beside the exe — a Data\ folder or a
            // Data-<version>.7z — is the bundle someone receives: offer it even
            // on a machine where no channel has ever received a Phoenix build.
            PhoenixBuild bundled = null;
            string bundledDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Data");
            if (Directory.Exists(bundledDir))
            {
                bundled = PhoenixInstaller.ReadBuild(
                    bundledDir, new Progress<string>(AppendLog));
                if (bundled != null && seen.Add(bundled.PayloadPath))
                {
                    bundled.Channel = "bundled";
                    _buildIndex.Add(bundled);
                }
            }

            if (bundled == null)
            {
                string[] archives = Directory.GetFiles(
                    AppDomain.CurrentDomain.BaseDirectory, "Data*.7z");
                foreach (string archive in archives)
                {
                    PhoenixBuild packed = PhoenixInstaller.ReadBuildFromArchive(archive);
                    if (packed == null || !seen.Add(packed.PayloadPath)) continue;
                    _buildIndex.Add(packed);
                    if (bundled == null || string.CompareOrdinal(packed.Version, bundled.Version) > 0)
                        bundled = packed;
                }
            }

            _buildIndex.Sort((a, b) => string.CompareOrdinal(b.Version, a.Version));

            PhoenixBuild preferred = previous;
            DiscordInstall selected = _list.Selected;
            // The build that travelled with the exe is the one the sender chose
            // and tested, so it wins over whatever this machine happens to have
            // installed. An explicit earlier pick still wins over both.
            if (preferred == null && bundled != null) preferred = bundled;
            if (preferred == null && selected != null && selected.ActiveBuild != null)
                preferred = selected.ActiveBuild;

            PhoenixBuild match = null;
            if (preferred != null)
            {
                foreach (PhoenixBuild build in _buildIndex)
                {
                    if (!string.Equals(build.PayloadPath, preferred.PayloadPath, StringComparison.OrdinalIgnoreCase))
                        continue;
                    match = build;
                    break;
                }
            }
            if (match == null && _buildIndex.Count > 0) match = _buildIndex[0];

            SelectBuild(match);
        }

        private void SelectBuild(PhoenixBuild build)
        {
            _picker.Tag = build;
            _picker.Primary = build != null ? build.Version : "No build found";
            _picker.Secondary = build != null ? build.Channel : "add a Phoenix folder with Browse";
            _picker.Invalidate();
            UpdateButtons();
        }

        private void OnInstallChanged()
        {
            DiscordInstall install = _list.Selected;
            if (install != null)
            {
                PhoenixBuild preferred = install.ActiveBuild
                    ?? (install.Builds.Count > 0 ? install.Builds[0] : null);
                if (preferred != null)
                {
                    foreach (PhoenixBuild build in _buildIndex)
                    {
                        if (!string.Equals(build.PayloadPath, preferred.PayloadPath, StringComparison.OrdinalIgnoreCase))
                            continue;
                        SelectBuild(build);
                        break;
                    }
                }
            }
            UpdateButtons();
        }

        private void ShowBuildMenu()
        {
            var menu = new ContextMenuStrip
            {
                Renderer = new DarkMenuRenderer(),
                ShowImageMargin = false,
                BackColor = Theme.Surface,
                ForeColor = Theme.Text,
                Font = Theme.Ui(9.5f),
                Padding = new Padding(0, 4, 0, 4),
            };

            if (_buildIndex.Count == 0)
            {
                menu.Items.Add(new ToolStripMenuItem("No Phoenix build found") { Enabled = false });
            }
            else
            {
                foreach (PhoenixBuild build in _buildIndex)
                {
                    var item = new ToolStripMenuItem(build.Version + "     " + build.Channel)
                    {
                        ToolTipText = build.PayloadPath,
                        Tag = build,
                    };
                    item.Click += (s, e) => SelectBuild((PhoenixBuild)((ToolStripMenuItem)s).Tag);
                    menu.Items.Add(item);
                }
            }

            menu.Closed += (s, e) => menu.Dispose();
            menu.Show(_picker, new Point(0, _picker.Height + Theme.Scale(this, 4)));
        }

        private void BrowsePayload()
        {
            using (var dialog = new FolderBrowserDialog())
            {
                dialog.Description = "Phoenix build folder (contains discord-packaging.json)";
                dialog.ShowNewFolderButton = false;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;

                PhoenixBuild build = PhoenixInstaller.ReadBuild(dialog.SelectedPath, new Progress<string>(AppendLog));
                if (build == null)
                {
                    AppendLog("warning: that folder has no valid discord-packaging.json");
                    _status.Text = "not a build";
                    return;
                }

                foreach (PhoenixBuild candidate in _buildIndex)
                {
                    if (!string.Equals(candidate.PayloadPath, build.PayloadPath, StringComparison.OrdinalIgnoreCase))
                        continue;
                    SelectBuild(candidate);
                    return;
                }

                _buildIndex.Insert(0, build);
                SelectBuild(build);
            }
        }

        private void UpdateButtons()
        {
            bool idle = !_busy;
            bool hasInstall = _list.Selected != null;
            bool hasBuild = _picker.Tag is PhoenixBuild;

            _install.Enabled = idle && hasInstall && hasBuild;
            _revert.Enabled = idle && hasInstall;
            _reapply.Enabled = idle && hasInstall;
            _refresh.Enabled = idle;
            _browse.Enabled = idle;
            _picker.Enabled = idle;
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            _meter.Active = busy;
            if (!busy) _meter.Value = 0;
            UseWaitCursor = busy;
            UpdateButtons();
        }

        private async System.Threading.Tasks.Task ApplyAsync()
        {
            DiscordInstall install = _list.Selected;
            var build = _picker.Tag as PhoenixBuild;
            if (install == null || build == null) return;

            var options = new ApplyOptions
            {
                Channel = install.Def.Token,
                PayloadPath = build.PayloadPath,
            };

            SetBusy(true);
            _meter.Value = 0;
            _status.Text = "installing";
            AppendLog(string.Empty);
            AppendLog("== " + install.DisplayName + "  <-  Phoenix " + build.Version);

            var log = new Progress<string>(AppendLog);
            var percent = new Progress<int>(value =>
            {
                _meter.Value = value;
                _status.Text = "installing  " + value + "%";
            });

            try
            {
                ApplyResult result = await System.Threading.Tasks.Task.Run(
                    () => _installer.Apply(options, log, percent));
                _status.Text = "installed";
                AppendLog(result.Message);
            }
            catch (Exception ex)
            {
                AppendLog("ERROR: " + ex.Message);
                _status.Text = "failed";
            }
            finally
            {
                SetBusy(false);
                RefreshInstalls();
            }
        }

        private async System.Threading.Tasks.Task RevertAsync()
        {
            DiscordInstall install = _list.Selected;
            if (install == null) return;

            bool confirmed = ConfirmDialog.Ask(
                this,
                "Revert to Electron",
                "Close " + install.DisplayName + " and switch it back to the Electron client?",
                "Revert");
            if (!confirmed) return;

            SetBusy(true);
            _status.Text = "reverting";
            var log = new Progress<string>(AppendLog);
            try
            {
                await System.Threading.Tasks.Task.Run(() => _installer.Revert(install.Def.Token, log, true));
                _status.Text = "reverted";
            }
            catch (Exception ex)
            {
                AppendLog("ERROR: " + ex.Message);
                _status.Text = "failed";
            }
            finally
            {
                SetBusy(false);
                RefreshInstalls();
            }
        }

        private async System.Threading.Tasks.Task ReapplyAsync()
        {
            DiscordInstall install = _list.Selected;
            if (install == null) return;

            PhoenixBuild build = install.ActiveBuild
                ?? (install.Builds.Count > 0 ? install.Builds[0] : null);
            if (build == null)
            {
                AppendLog("warning: " + install.DisplayName + " has no Phoenix build installed");
                _status.Text = "nothing to patch";
                return;
            }

            SetBusy(true);
            _status.Text = "applying bypass";
            var log = new Progress<string>(AppendLog);
            try
            {
                GatePatchResult result = await System.Threading.Tasks.Task.Run(
                    () => _installer.ApplyGateOnly(build, log));
                _status.Text = result.AlreadyPatched ? "already patched" : "bypass applied";
            }
            catch (Exception ex)
            {
                AppendLog("ERROR: " + ex.Message);
                _status.Text = "failed";
            }
            finally
            {
                SetBusy(false);
            }
        }

        private void AppendLog(string line)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                BeginInvoke(new Action<string>(AppendLog), line);
                return;
            }
            _log.AppendText(line + Environment.NewLine);
            _log.SelectionStart = _log.TextLength;
            _log.ScrollToCaret();
            if (_logHint.Visible) _logHint.Visible = false;
        }
    }
}
